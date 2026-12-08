using RAAMS.Application.Authorization;
using RAAMS.Domain.Entities.Actions;
using RAAMS.Domain.Entities.Assessments;
using RAAMS.Domain.Enums;

namespace RAAMS.API.Services;

public class RecordSecurityService : IRecordSecurityService
{
    public IQueryable<ActionEntity> ApplyActionFilter(IQueryable<ActionEntity> query, IEnumerable<string> userRoles, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(userRoles);
        var roles = userRoles.ToArray();

        if (HasRole(roles, "GRA"))
            return query;

        var reviewer = HasRole(roles, "Reviewer");
        var sponsor = HasRole(roles, "Sponsor");
        var actionParty = HasRole(roles, "ActionParty");
        var auditee = HasRole(roles, "Auditee");
        var coordinator = HasRole(roles, "AssuranceCoordinator");
        var leadAuditor = HasRole(roles, "LeadAuditor");

        return query.Where(action =>
            (reviewer && (action.Status == ActionStatus.Closed || action.Status == ActionStatus.Reopened)) ||
            (sponsor && action.Finding.Assessment.LineOfDefence == LineOfDefence.LOD2) ||
            (actionParty && action.ActionPartyId == userId) ||
            (auditee && action.AuditeeId == userId) ||
            (coordinator && action.Finding.Assessment.CoordinatorId == userId) ||
            (leadAuditor && action.Finding.Assessment.LeadAuditorId == userId));
    }

    public IQueryable<Assessment> ApplyAssessmentFilter(IQueryable<Assessment> query, IEnumerable<string> userRoles, Guid userId)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(userRoles);
        var roles = userRoles.ToArray();

        if (HasRole(roles, "GRA"))
            return query;

        var leadAuditor = HasRole(roles, "LeadAuditor");
        var coordinator = HasRole(roles, "AssuranceCoordinator");
        var auditee = HasRole(roles, "Auditee");
        var sponsor = HasRole(roles, "Sponsor");
        return query.Where(assessment =>
            (leadAuditor && assessment.LeadAuditorId == userId) ||
            (coordinator && assessment.CoordinatorId == userId) ||
            (auditee && assessment.Findings.Any(finding => !finding.IsDeleted &&
                finding.Actions.Any(action => !action.IsDeleted && action.AuditeeId == userId))) ||
            (sponsor && assessment.LineOfDefence == LineOfDefence.LOD2));
    }

    private static bool HasRole(IEnumerable<string> roles, string roleName) =>
        roles.Any(role => string.Equals(role, roleName, StringComparison.OrdinalIgnoreCase));
}
