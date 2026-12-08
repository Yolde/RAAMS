using RAAMS.Domain.Entities.Actions;
using RAAMS.Domain.Entities.Assessments;
using RAAMS.Domain.Entities.Findings;
using RAAMS.Domain.Entities.Roles;
using RAAMS.Domain.Entities.Users;
using RAAMS.Domain.Enums;
using RAAMS.Infrastructure.Data;

namespace RAAMS.Tests.Integration;

public sealed record TestData(Guid HarunId, Guid ApId, Guid AuId, Guid ReviewerId, Guid AssessmentId, Guid FindingId, Guid ActionId);

public static class TestSeeder
{
    public static async Task<TestData> SeedAsync(RaamsDbContext db)
    {
        var roleNames = new[] { "GRA", "LeadAuditor", "AssuranceCoordinator", "Auditee",
            "ActionParty", "Reviewer", "Sponsor", "SuperAdmin" };
        var roles = roleNames.ToDictionary(name => name, name => new Role { Id = Guid.NewGuid(), Name = name });
        db.Roles.AddRange(roles.Values);

        var names = new[]
        {
            "Assessment.View", "Assessment.Create", "Assessment.Edit", "Assessment.Submit",
            "Assessment.Approve", "Assessment.Cancel", "Assessment.Reopen",
            "Finding.View", "Finding.Create", "Finding.Edit", "Finding.Delete",
            "Action.View", "Action.Create", "Action.Edit", "Action.Submit", "Action.Approve",
            "Action.Reopen", "Action.Close", "Evidence.View", "Evidence.Upload", "Evidence.Delete",
            "Review.Create", "Reporting.View", "Administration.Users", "Administration.Security"
        };
        var modules = new Dictionary<string, string>
        {
            ["Assessment"] = "Assessments", ["Finding"] = "Findings", ["Action"] = "Actions",
            ["Evidence"] = "Evidence", ["Review"] = "Reviews", ["Reporting"] = "Reporting",
            ["Administration"] = "Administration"
        };
        var permissions = names.ToDictionary(name => name, name => new Permission
        {
            Id = Guid.NewGuid(), Name = name, Module = modules[name.Split('.')[0]]
        });
        db.Permissions.AddRange(permissions.Values);

        void Grant(string role, IEnumerable<string> grants)
        {
            foreach (var name in grants)
                db.RolePermissions.Add(new RolePermission { RoleId = roles[role].Id, PermissionId = permissions[name].Id });
        }
        Grant("GRA", names);
        Grant("SuperAdmin", names);
        Grant("ActionParty", ["Action.View", "Action.Edit", "Action.Submit", "Evidence.Upload", "Evidence.View", "Finding.View"]);
        Grant("Auditee", ["Assessment.View", "Assessment.Edit", "Finding.View", "Action.Approve", "Action.Close", "Action.Edit",
            "Action.View", "Evidence.View", "Evidence.Upload"]);
        Grant("Reviewer", ["Assessment.View", "Finding.View", "Action.View", "Action.Reopen", "Evidence.View", "Review.Create"]);
        Grant("LeadAuditor", ["Assessment.View", "Assessment.Edit",
            "Finding.View", "Finding.Create", "Finding.Edit", "Action.View", "Action.Edit", "Action.Create", "Evidence.View", "Reporting.View"]);
        Grant("AssuranceCoordinator", ["Assessment.View", "Assessment.Edit", "Finding.View",
            "Action.View", "Action.Edit", "Evidence.View", "Evidence.Upload", "Reporting.View"]);
        Grant("Sponsor", ["Assessment.View", "Finding.View", "Action.View", "Reporting.View"]);

        void Field(string role, string entity, string field, bool view, bool edit) =>
            db.FieldPermissions.Add(new FieldPermission
            {
                Id = Guid.NewGuid(), RoleId = roles[role].Id, EntityType = entity, FieldName = field,
                CanView = view, CanEdit = edit
            });

        // Keep integration-test field grants aligned with Database/Scripts/003_seed_rbac.sql.
        // L is stored as visible/non-editable in the current boolean model. ActionTaken
        // for AP/AU is editable because their role descriptions explicitly permit that operation.
        foreach (var rule in new[]
        {
            (Entity: "Assessment", Field: "AssessmentId", AP: "N", AU: "N", LA: "E", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "ReferenceNumber", AP: "N", AU: "N", LA: "E", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "Name", AP: "N", AU: "E", LA: "E", AC: "L", GRA: "N", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "Scope", AP: "N", AU: "E", LA: "E", AC: "L", GRA: "N", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "Function", AP: "N", AU: "E", LA: "L", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "L"),
            (Entity: "Assessment", Field: "LineOfDefence", AP: "N", AU: "E", LA: "L", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "L"),
            (Entity: "Assessment", Field: "Quarter", AP: "N", AU: "E", LA: "E", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "N"),
            (Entity: "Assessment", Field: "Year", AP: "N", AU: "E", LA: "E", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "N"),
            (Entity: "Assessment", Field: "LeadAuditorId", AP: "N", AU: "L", LA: "L", AC: "E", GRA: "L", Reviewer: "L", Sponsor: "N"),
            (Entity: "Assessment", Field: "CoordinatorId", AP: "N", AU: "N", LA: "L", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "Status", AP: "N", AU: "E", LA: "E", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "L"),
            (Entity: "Assessment", Field: "CompletionDate", AP: "N", AU: "N", LA: "L", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Assessment", Field: "CancellationReason", AP: "N", AU: "E", LA: "E", AC: "E", GRA: "L", Reviewer: "N", Sponsor: "N"),
            (Entity: "Assessment", Field: "Opinion", AP: "N", AU: "N", LA: "E", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "AssessmentId", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "AssessmentName", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "GMId", AP: "L", AU: "L", LA: "N", AC: "E", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "AssuranceCoordinatorId", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "LineOfDefence", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "Severity", AP: "L", AU: "L", LA: "E", AC: "L", GRA: "N", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "FindingShortDescription", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "FindingNote", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ReferenceNumber", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ActionPartyId", AP: "L", AU: "L", LA: "N", AC: "E", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "AuditeeId", AP: "L", AU: "L", LA: "N", AC: "E", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ActionDescription", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ActionRequired", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "Reportable", AP: "L", AU: "L", LA: "E", AC: "L", GRA: "N", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "TargetDate", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ActionTaken", AP: "E", AU: "E", LA: "N", AC: "E", GRA: "E", Reviewer: "L", Sponsor: "N"),
            (Entity: "Action", Field: "Status", AP: "L", AU: "E", LA: "E", AC: "E", GRA: "N", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "ClosedDate", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "E", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "PreviousTargetDate", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "Aging", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L"),
            (Entity: "Action", Field: "NumberOfTargetDateChanges", AP: "L", AU: "L", LA: "N", AC: "L", GRA: "L", Reviewer: "L", Sponsor: "L")
        })
        {
            void Add(string role, string code) =>
                Field(role, rule.Entity, rule.Field, code != "N", code == "E");
            Add("ActionParty", rule.AP);
            Add("Auditee", rule.AU);
            Add("LeadAuditor", rule.LA);
            Add("AssuranceCoordinator", rule.AC);
            Add("GRA", rule.GRA);
            Add("Reviewer", rule.Reviewer);
            Add("Sponsor", rule.Sponsor);
        }

        void Workflow(string role, string entity, string from, string to, bool edit = false, bool approve = false, bool reopen = false) =>
            db.WorkflowPermissions.Add(new WorkflowPermission
            {
                Id = Guid.NewGuid(), RoleId = roles[role].Id, EntityType = entity,
                CurrentStatus = from, TargetStatus = to, CanView = true, CanEdit = edit,
                CanApprove = approve, CanReopen = reopen
            });
        Workflow("ActionParty", "Action", "Open", "Submitted", edit: true);
        Workflow("Auditee", "Action", "Open", "Submitted");
        Workflow("Auditee", "Action", "Submitted", "Approved", approve: true);
        Workflow("Auditee", "Action", "Submitted", "Rejected", approve: true);
        Workflow("Auditee", "Action", "Approved", "Closed", approve: true);
        Workflow("Reviewer", "Action", "Closed", "Reopened", reopen: true);
        Workflow("GRA", "Action", "Closed", "Reopened", reopen: true);
        Workflow("ActionParty", "Action", "Reopened", "Submitted", edit: true);
        foreach (var (from, to) in new[] { ("Planned", "Started"), ("Started", "DraftReport"), ("DraftReport", "Completed") })
        {
            Workflow("LeadAuditor", "Assessment", from, to, edit: true);
            Workflow("AssuranceCoordinator", "Assessment", from, to, edit: true);
        }
        Workflow("LeadAuditor", "Assessment", "Planned", "Deferred", edit: true);
        Workflow("LeadAuditor", "Assessment", "Planned", "Cancelled", edit: true);
        Workflow("AssuranceCoordinator", "Assessment", "Planned", "Deferred", edit: true);
        Workflow("AssuranceCoordinator", "Assessment", "Planned", "Cancelled", edit: true);

        User User(string name, string email)
        {
            var id = Guid.NewGuid();
            return new User
            {
                Id = id, EntraObjectId = id, DisplayName = name, Email = email,
                Function = "Assurance", Department = "Test", IsActive = true
            };
        }
        var harun = User("Harun", "harun@example.invalid");
        var ap = User("AP User", "ap@example.invalid");
        var au = User("AU User", "au@example.invalid");
        var reviewer = User("Reviewer", "reviewer@example.invalid");
        db.Users.AddRange(harun, ap, au, reviewer);
        foreach (var (user, role) in new[] { (harun, "GRA"), (harun, "SuperAdmin"), (ap, "ActionParty"), (au, "Auditee"), (reviewer, "Reviewer") })
            db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = roles[role].Id, EffectiveFrom = DateTime.UtcNow.AddDays(-1) });

        var assessment = new Assessment
        {
            Id = Guid.NewGuid(), ReferenceNumber = "RA-2026-Q1-0001", Name = "Test assessment",
            Scope = "Integration testing", Function = "Assurance", Quarter = "Q1", Year = 2026,
            LeadAuditorId = harun.Id, CoordinatorId = harun.Id, LineOfDefence = LineOfDefence.LOD1,
            Opinion = AssessmentOpinion.NotRated, Status = AssessmentStatus.Planned
        };
        var finding = new Finding
        {
            Id = Guid.NewGuid(), AssessmentId = assessment.Id, ReferenceNumber = "F-0001",
            Description = "Test finding", RootCause = "Test root cause", Recommendation = "Test recommendation",
            Severity = FindingSeverity.High, Status = FindingStatus.Draft
        };
        var action = new ActionEntity
        {
            Id = Guid.NewGuid(), FindingId = finding.Id, ReferenceNumber = "A-0001",
            ActionDescription = "Test action", ActionRequired = "Complete test action",
            ActionPartyId = ap.Id, AuditeeId = au.Id, TargetDate = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(30)),
            Status = ActionStatus.Open
        };
        db.Assessments.Add(assessment);
        db.Findings.Add(finding);
        db.Actions.Add(action);
        await db.SaveChangesAsync();
        return new TestData(harun.Id, ap.Id, au.Id, reviewer.Id, assessment.Id, finding.Id, action.Id);
    }
}
