using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RAAMS.API.Services;
using RAAMS.Application.Authorization;
using RAAMS.Application.Auditing;
using RAAMS.Application.Services;
using RAAMS.Domain.Entities.Roles;
using RAAMS.Infrastructure.Data;
using RAAMS.Infrastructure.Auditing;

namespace RAAMS.Tests;

public class WorkflowAuthorizationServiceTests
{
    [Fact]
    public async Task EvaluatesPermissionsAndDistinctAllowedTargets()
    {
        var options = new DbContextOptionsBuilder<RaamsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new RaamsDbContext(options, Mock.Of<ICurrentUserService>(), Mock.Of<IAuditContext>(), NullLogger<AuditSaveChangesInterceptor>.Instance);
        var viewer = new Role { Id = Guid.NewGuid(), Name = "Viewer" };
        var editor = new Role { Id = Guid.NewGuid(), Name = "Editor" };
        var approver = new Role { Id = Guid.NewGuid(), Name = "Approver" };
        var reopener = new Role { Id = Guid.NewGuid(), Name = "Reopener" };
        var deleter = new Role { Id = Guid.NewGuid(), Name = "Deleter" };
        db.WorkflowPermissions.AddRange(
            Permission(viewer, "Submitted", canView: true),
            Permission(editor, "Submitted", canEdit: true),
            Permission(approver, "Submitted", canApprove: true),
            Permission(editor, "Deleted", canDelete: true),
            Permission(approver, "Approved", canApprove: true),
            Permission(reopener, "Reopened", canReopen: true),
            Permission(deleter, "Deleted", canDelete: true));
        await db.SaveChangesAsync();
        var service = new WorkflowAuthorizationService(db, NullLogger<WorkflowAuthorizationService>.Instance);

        Assert.Equal(new WorkflowTransitionResult(false, "No workflow permission defined for this transition"),
            await service.CanTransitionAsync("Action", "Open", "Unknown", WorkflowOperation.Edit, ["Viewer"]));
        Assert.Equal(new WorkflowTransitionResult(false, "The transition requires the Edit permission"),
            await service.CanTransitionAsync("Action", "Open", "Submitted", WorkflowOperation.Edit, ["Viewer"]));
        Assert.True((await service.CanTransitionAsync("Action", "Open", "Submitted", WorkflowOperation.Edit, ["Viewer", "Editor"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Action", "Open", "Submitted", WorkflowOperation.Edit, ["Approver"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Action", "Open", "Approved", WorkflowOperation.Approve, ["Editor"])).Allowed);
        Assert.True((await service.CanTransitionAsync("Action", "Open", "Approved", WorkflowOperation.Approve, ["Approver"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Action", "Open", "Reopened", WorkflowOperation.Reopen, ["Editor"])).Allowed);
        Assert.True((await service.CanTransitionAsync("Action", "Open", "Reopened", WorkflowOperation.Reopen, ["Reopener"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Action", "Open", "Deleted", WorkflowOperation.Edit, ["Deleter"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Assessment", "Open", "Submitted", WorkflowOperation.Edit, ["Editor"])).Allowed);
        var targets = (await service.GetAllowedNextStatusesAsync("Action", "Open", ["Viewer", "Editor", "Approver"])).Order().ToArray();
        Assert.Equal(new[] { "Approved", "Submitted" }, targets);
        Assert.Empty(await service.GetAllowedNextStatusesAsync("Action", "Open", ["Viewer"]));
        Assert.Empty(await service.GetAllowedNextStatusesAsync("Action", "Open", []));
    }

    [Fact]
    public async Task GRAAndSuperAdminMustHaveExplicitWorkflowPermissions()
    {
        var options = new DbContextOptionsBuilder<RaamsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new RaamsDbContext(options, Mock.Of<ICurrentUserService>(), Mock.Of<IAuditContext>(), NullLogger<AuditSaveChangesInterceptor>.Instance);
        var service = new WorkflowAuthorizationService(db, NullLogger<WorkflowAuthorizationService>.Instance);

        Assert.False((await service.CanTransitionAsync("Action", "Open", "Unconfigured", WorkflowOperation.Edit, ["gra"])).Allowed);
        Assert.False((await service.CanTransitionAsync("Action", "Open", "Unconfigured", WorkflowOperation.Edit, ["superadmin"])).Allowed);
        Assert.Empty(await service.GetAllowedNextStatusesAsync("Action", "Open", ["GRA"]));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.CanTransitionAsync("Action", "Open", "Submitted", WorkflowOperation.Edit, ["GRA"], cancelled.Token));
    }

    private static WorkflowPermission Permission(
        Role role, string target, bool canView = false, bool canEdit = false,
        bool canApprove = false, bool canReopen = false, bool canDelete = false) =>
        new()
        {
            Id = Guid.NewGuid(), Role = role, EntityType = "Action", CurrentStatus = "Open",
            TargetStatus = target, CanView = canView, CanEdit = canEdit,
            CanApprove = canApprove, CanReopen = canReopen, CanDelete = canDelete
        };
}
