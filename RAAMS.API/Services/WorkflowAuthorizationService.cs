using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RAAMS.Application.Authorization;
using RAAMS.Infrastructure.Data;

namespace RAAMS.API.Services;

public class WorkflowAuthorizationService(
    RaamsDbContext dbContext,
    ILogger<WorkflowAuthorizationService> logger) : IWorkflowAuthorizationService
{
    public async Task<WorkflowTransitionResult> CanTransitionAsync(
        string entityType, string currentStatus, string targetStatus,
        IEnumerable<string> userRoles, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentStatus);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetStatus);
        ArgumentNullException.ThrowIfNull(userRoles);
        ct.ThrowIfCancellationRequested();

        var roles = userRoles
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var permissions = await dbContext.WorkflowPermissions.AsNoTracking()
            .Where(permission => permission.EntityType == entityType &&
                                 permission.CurrentStatus == currentStatus &&
                                 permission.TargetStatus == targetStatus &&
                                 roles.Contains(permission.Role.Name))
            .Select(permission => new
            {
                permission.CanEdit, permission.CanApprove, permission.CanReopen
            })
            .ToListAsync(ct);

        var requiredPermission = RequiredPermissionFor(targetStatus);
        var allowed = permissions.Any(permission => requiredPermission switch
        {
            WorkflowPermissionKind.Edit => permission.CanEdit,
            WorkflowPermissionKind.Approve => permission.CanApprove,
            WorkflowPermissionKind.Reopen => permission.CanReopen,
            _ => false
        });
        if (allowed)
            return new WorkflowTransitionResult(true);

        var reason = permissions.Count == 0
            ? "No workflow permission defined for this transition"
            : $"The transition requires the {requiredPermission} permission";
        logger.LogInformation("Workflow transition denied for {EntityType}: {CurrentStatus} to {TargetStatus}. {Reason}",
            entityType, currentStatus, targetStatus, reason);
        return new WorkflowTransitionResult(false, reason);
    }

    public async Task<IEnumerable<string>> GetAllowedNextStatusesAsync(
        string entityType, string currentStatus,
        IEnumerable<string> userRoles, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(entityType);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentStatus);
        ArgumentNullException.ThrowIfNull(userRoles);
        ct.ThrowIfCancellationRequested();

        var roles = userRoles
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        var permissions = await dbContext.WorkflowPermissions.AsNoTracking()
            .Where(permission => permission.EntityType == entityType &&
                                 permission.CurrentStatus == currentStatus &&
                                 roles.Contains(permission.Role.Name))
            .Select(permission => new
            {
                permission.TargetStatus, permission.CanEdit, permission.CanApprove, permission.CanReopen
            })
            .ToListAsync(ct);

        return permissions
            .Where(permission => RequiredPermissionFor(permission.TargetStatus) switch
            {
                WorkflowPermissionKind.Edit => permission.CanEdit,
                WorkflowPermissionKind.Approve => permission.CanApprove,
                WorkflowPermissionKind.Reopen => permission.CanReopen,
                _ => false
            })
            .Select(permission => permission.TargetStatus)
            .Distinct()
            .ToArray();
    }

    private static WorkflowPermissionKind RequiredPermissionFor(string targetStatus) =>
        targetStatus.Equals("Reopened", StringComparison.OrdinalIgnoreCase)
            ? WorkflowPermissionKind.Reopen
            : targetStatus.Equals("Approved", StringComparison.OrdinalIgnoreCase) ||
              targetStatus.Equals("Rejected", StringComparison.OrdinalIgnoreCase) ||
              targetStatus.Equals("Closed", StringComparison.OrdinalIgnoreCase)
                ? WorkflowPermissionKind.Approve
                : WorkflowPermissionKind.Edit;

    private enum WorkflowPermissionKind { Edit, Approve, Reopen }
}
