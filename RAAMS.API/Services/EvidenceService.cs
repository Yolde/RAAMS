using System.Linq.Expressions;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using RAAMS.Application.Auditing;
using RAAMS.Application.Authorization;
using RAAMS.Application.Common;
using RAAMS.Application.Common.Exceptions;
using RAAMS.Application.Evidence;
using RAAMS.Application.Evidence.Validators;
using RAAMS.Application.Services;
using RAAMS.Domain.Entities.Evidence;
using RAAMS.Infrastructure.Data;

namespace RAAMS.API.Services;

public class EvidenceService(
    RaamsDbContext db,
    IRecordSecurityService recordSecurity,
    ICurrentUserService currentUser,
    IAuditContext auditContext,
    ILogger<EvidenceService> logger) : IEvidenceService
{
    private static readonly Expression<Func<EvidenceItem, EvidenceDto>> Projection = item => new EvidenceDto
    {
        Id = item.Id,
        ActionId = item.ActionId,
        AssessmentId = item.AssessmentId,
        FileName = item.FileName,
        ContentType = item.ContentType,
        SizeBytes = item.SizeBytes,
        Version = item.Version,
        UploadedByName = item.UploadedBy.DisplayName,
        UploadedAt = item.UploadedAt,
        SharePointUrl = item.SharePointUrl
    };

    private static bool HasRole(IEnumerable<string> roles, string role) =>
        roles.Any(value => string.Equals(value, role, StringComparison.OrdinalIgnoreCase));

    private async Task<Guid> ResolveUserIdAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not Guid subject)
            throw new ForbiddenException("A registered user is required to modify evidence.");
        var id = await db.Users.AsNoTracking().Where(user => user.EntraObjectId == subject)
            .Select(user => user.Id).SingleOrDefaultAsync(ct);
        if (id == Guid.Empty)
            throw new ForbiddenException("A registered user is required to modify evidence.");
        return id;
    }

    private async Task<Guid> ResolveReadUserIdAsync(CancellationToken ct)
    {
        if (currentUser.UserId is not Guid subject)
            return Guid.Empty;
        return await db.Users.IgnoreQueryFilters().AsNoTracking().Where(user => user.EntraObjectId == subject)
            .Select(user => user.Id).SingleOrDefaultAsync(ct);
    }

    private IQueryable<EvidenceItem> VisibleEvidence(string[] roles, Guid userId)
    {
        var activeEvidence = db.Evidence.IgnoreQueryFilters().AsNoTracking()
            .Where(item => !item.IsDeleted);
        if (HasRole(roles, "GRA"))
            return activeEvidence;

        var actionQuery = db.Actions.IgnoreQueryFilters().AsNoTracking()
            .Where(action => !action.IsDeleted && !action.Finding.IsDeleted &&
                             !action.Finding.Assessment.IsDeleted);
        var visibleActionIds = recordSecurity.ApplyActionFilter(actionQuery, roles, userId)
            .Select(action => action.Id);
        var assessmentQuery = db.Assessments.IgnoreQueryFilters().AsNoTracking()
            .Where(assessment => !assessment.IsDeleted);
        var visibleAssessmentIds = recordSecurity.ApplyAssessmentFilter(assessmentQuery, roles, userId)
            .Select(assessment => assessment.Id);
        var canViewAssessmentEvidence = HasRole(roles, "Auditee");

        return activeEvidence.Where(item =>
            (item.ActionId.HasValue && visibleActionIds.Contains(item.ActionId.Value)) ||
            (canViewAssessmentEvidence && item.AssessmentId.HasValue &&
             visibleAssessmentIds.Contains(item.AssessmentId.Value)));
    }

    public async Task<PaginatedResult<EvidenceDto>> ListAsync(Guid? actionId, int page, int pageSize, CancellationToken ct = default)
    {
        if (page < 1 || pageSize is < 1 or > 200 || (long)(page - 1) * pageSize > int.MaxValue)
            throw new ValidationException("Page must be positive and PageSize must be between 1 and 200.");
        var roles = currentUser.Roles.ToArray();
        var userId = await ResolveReadUserIdAsync(ct);
        var query = VisibleEvidence(roles, userId);
        if (actionId is Guid id)
            query = query.Where(item => item.ActionId == id);
        var count = await query.CountAsync(ct);
        var items = await query.OrderByDescending(item => item.UploadedAt).ThenBy(item => item.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).Select(Projection).ToListAsync(ct);
        return new PaginatedResult<EvidenceDto>(items, count, page, pageSize);
    }

    public async Task<EvidenceDto?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        var roles = currentUser.Roles.ToArray();
        var userId = await ResolveReadUserIdAsync(ct);
        return await VisibleEvidence(roles, userId).Where(item => item.Id == id)
            .Select(Projection).SingleOrDefaultAsync(ct);
    }

    public async Task<EvidenceFile?> GetFileContentAsync(Guid id, CancellationToken ct = default)
    {
        var roles = currentUser.Roles.ToArray();
        var userId = await ResolveReadUserIdAsync(ct);
        return await (
            from item in VisibleEvidence(roles, userId)
            join content in db.EvidenceContents.AsNoTracking() on item.Id equals content.EvidenceId
            where item.Id == id
            select new EvidenceFile(item.FileName, item.ContentType, content.Data)
        ).SingleOrDefaultAsync(ct);
    }

public async Task<EvidenceDto> CreateAsync(CreateEvidenceDto dto, CancellationToken ct = default)
{
    ArgumentNullException.ThrowIfNull(dto);
    if (dto.ActionId.HasValue == dto.AssessmentId.HasValue)
        throw new ArgumentException("Evidence must reference exactly one Action or Assessment");
    var roles = currentUser.Roles.ToArray();
    var gra = HasRole(roles, "GRA");
    if (dto.AssessmentId.HasValue && !gra)
        throw new ForbiddenException("Only GRA can upload assessment-level evidence.");
    await new CreateEvidenceValidator().ValidateAndThrowAsync(dto, ct);
    var userId = await ResolveUserIdAsync(ct);

    await using var transaction = db.Database.IsRelational()
        ? await db.Database.BeginTransactionAsync(ct)
        : null;
        
    // Lock the parent until commit so uploads through this service allocate versions serially.
    if (dto.ActionId is Guid actionId)
    {
        var action = db.Database.IsSqlServer()
            ? await db.Actions.FromSqlInterpolated(
                    $"SELECT * FROM dbo.Actions WITH (UPDLOCK, HOLDLOCK) WHERE Id = {actionId} AND IsDeleted = 0")
                .IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(ct)
            : await db.Actions.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Id == actionId && !a.IsDeleted)
                .FirstOrDefaultAsync(ct)
            ?? throw new ArgumentException("Action not found");

        var coordinatorId = await db.Findings.IgnoreQueryFilters().AsNoTracking()
            .Where(finding => finding.Id == action.FindingId && !finding.IsDeleted &&
                              !finding.Assessment.IsDeleted)
            .Select(finding => finding.Assessment.CoordinatorId).SingleOrDefaultAsync(ct);
        var assignedActionParty = HasRole(roles, "ActionParty") && action.ActionPartyId == userId;
        var assignedAuditee = HasRole(roles, "Auditee") && action.AuditeeId == userId;
        var responsibleCoordinator = HasRole(roles, "AssuranceCoordinator") && coordinatorId == userId;
        if (!gra && !assignedActionParty && !assignedAuditee && !responsibleCoordinator)
            throw new ForbiddenException("Only the assigned action party, auditee, responsible assurance coordinator or GRA can create action evidence.");
    }
    if (dto.AssessmentId is Guid assessmentId)
    {
        var assessment = db.Database.IsSqlServer()
            ? await db.Assessments.FromSqlInterpolated(
                    $"SELECT * FROM dbo.Assessments WITH (UPDLOCK, HOLDLOCK) WHERE Id = {assessmentId} AND IsDeleted = 0")
                .IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(ct)
            : await db.Assessments.IgnoreQueryFilters().AsNoTracking()
                .Where(a => a.Id == assessmentId && !a.IsDeleted)
                .FirstOrDefaultAsync(ct)
            ?? throw new ArgumentException("Assessment not found");
    }
    var versions = db.Evidence.IgnoreQueryFilters();
    versions = dto.ActionId is Guid parentActionId
        ? versions.Where(item => item.ActionId == parentActionId)
        : versions.Where(item => item.ActionId == null && item.AssessmentId == dto.AssessmentId);
    var maxVersion = await versions.MaxAsync(item => (int?)item.Version, ct) ?? 0;
    var version = checked(maxVersion + 1);
    var item = new EvidenceItem
    {
        Id = Guid.NewGuid(), ActionId = dto.ActionId, AssessmentId = dto.AssessmentId,
        FileName = dto.FileName, ContentType = dto.ContentType,
        SizeBytes = dto.SizeBytes, Version = version, UploadedById = userId, UploadedAt = DateTime.UtcNow
    };
    db.Evidence.Add(item);
    auditContext.SetReason($"Evidence uploaded: {item.FileName} (v{version})");
    await db.SaveChangesAsync(ct);
    
    if (transaction is not null)
        await transaction.CommitAsync(ct);
        
    logger.LogInformation("Created evidence {EvidenceId} for action {ActionId} and assessment {AssessmentId}",
        item.Id, dto.ActionId, dto.AssessmentId);
    return await GetByIdAsync(item.Id, ct)
        ?? throw new InvalidOperationException("The saved evidence could not be retrieved.");
}
    public async Task DeleteAsync(Guid id, CancellationToken ct = default)
    {
        await ResolveUserIdAsync(ct);
        var item = await db.Evidence.SingleOrDefaultAsync(evidence => evidence.Id == id && !evidence.IsDeleted, ct)
            ?? throw new ForbiddenException("Evidence not found or not visible to the current user.");
        if (!HasRole(currentUser.Roles, "GRA"))
            throw new ForbiddenException("Only GRA can delete evidence.");
        item.IsDeleted = true;
        auditContext.SetReason($"Evidence deleted: {item.FileName}");
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Deleted evidence {EvidenceId}", id);
    }
}