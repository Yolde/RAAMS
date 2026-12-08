using Microsoft.EntityFrameworkCore;
using Moq;
using RAAMS.API.Services;
using RAAMS.Application.Services;
using RAAMS.Application.Auditing;
using RAAMS.Domain.Entities.Actions;
using RAAMS.Domain.Entities.Assessments;
using RAAMS.Domain.Entities.Findings;
using RAAMS.Domain.Enums;
using RAAMS.Infrastructure.Data;
using RAAMS.Infrastructure.Auditing;
using Microsoft.Extensions.Logging.Abstractions;

namespace RAAMS.Tests;

public class RecordSecurityServiceTests
{
    [Fact]
    public void ActionFiltersHonorEachRoleAndCombineMultipleRoles()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actions = new[]
        {
            CreateAction(ActionStatus.Closed, other, other, other, other),
            CreateAction(ActionStatus.Reopened, other, other, other, other),
            CreateAction(ActionStatus.Open, user, other, other, other),
            CreateAction(ActionStatus.Submitted, other, user, other, other),
            CreateAction(ActionStatus.Approved, other, other, user, other),
            CreateAction(ActionStatus.Open, other, other, other, user),
            CreateAction(ActionStatus.Open, other, other, other, other, LineOfDefence.LOD2)
        }.AsQueryable();
        var service = new RecordSecurityService();

        Assert.Same(actions, service.ApplyActionFilter(actions, ["GRA"], user));
        Assert.Empty(service.ApplyActionFilter(actions, ["SuperAdmin"], user));
        Assert.Equal(2, service.ApplyActionFilter(actions, ["Reviewer"], user).Count());
        Assert.Equal(1, service.ApplyActionFilter(actions, ["Sponsor"], user).Count());
        Assert.Equal(1, service.ApplyActionFilter(actions, ["ActionParty"], user).Count());
        Assert.Equal(1, service.ApplyActionFilter(actions, ["Auditee"], user).Count());
        Assert.Equal(1, service.ApplyActionFilter(actions, ["AssuranceCoordinator"], user).Count());
        Assert.Equal(1, service.ApplyActionFilter(actions, ["LeadAuditor"], user).Count());
        Assert.Equal(4, service.ApplyActionFilter(actions, ["Reviewer", "ActionParty", "Auditee"], user).Count());
        Assert.Empty(service.ApplyActionFilter(actions, ["Unknown"], user));
        Assert.Empty(service.ApplyActionFilter(actions, [], user));
    }

    [Fact]
    public void AssessmentFiltersHonorAssignmentsAuditeeActionsAndSponsorLod2()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();
        var auditeeAssessment = new Assessment
        {
            LeadAuditorId = other,
            CoordinatorId = other,
            LineOfDefence = LineOfDefence.LOD1
        };
        var finding = new Finding { Assessment = auditeeAssessment };
        finding.Actions.Add(new ActionEntity { AuditeeId = user, IsDeleted = false });
        auditeeAssessment.Findings.Add(finding);

        var assessments = new[]
        {
            new Assessment { LeadAuditorId = user, CoordinatorId = other, LineOfDefence = LineOfDefence.LOD1 },
            new Assessment { LeadAuditorId = other, CoordinatorId = user, LineOfDefence = LineOfDefence.LOD1 },
            new Assessment { LeadAuditorId = other, CoordinatorId = other, LineOfDefence = LineOfDefence.LOD1 },
            new Assessment { LeadAuditorId = other, CoordinatorId = other, LineOfDefence = LineOfDefence.LOD2 },
            auditeeAssessment
        }.AsQueryable();
        var service = new RecordSecurityService();

        Assert.Same(assessments, service.ApplyAssessmentFilter(assessments, ["GRA"], user));
        Assert.Empty(service.ApplyAssessmentFilter(assessments, ["SuperAdmin"], user));
        Assert.Single(service.ApplyAssessmentFilter(assessments, ["LeadAuditor"], user));
        Assert.Single(service.ApplyAssessmentFilter(assessments, ["AssuranceCoordinator"], user));
        Assert.Single(service.ApplyAssessmentFilter(assessments, ["Auditee"], user));
        Assert.Single(service.ApplyAssessmentFilter(assessments, ["Sponsor"], user));
        Assert.Equal(2, service.ApplyAssessmentFilter(assessments, ["LeadAuditor", "AssuranceCoordinator"], user).Count());
        Assert.Empty(service.ApplyAssessmentFilter(assessments, ["ActionParty", "Reviewer"], user));
        Assert.Empty(service.ApplyAssessmentFilter(assessments, [], user));
    }

    [Fact]
    public void FiltersTranslateToSqlServerQueries()
    {
        var options = new DbContextOptionsBuilder<RaamsDbContext>()
            .UseSqlServer("Server=localhost;Database=RAAMS_ModelOnly;Integrated Security=true;TrustServerCertificate=true")
            .Options;
        using var db = new RaamsDbContext(options, Mock.Of<ICurrentUserService>(), Mock.Of<IAuditContext>(), NullLogger<AuditSaveChangesInterceptor>.Instance);
        var service = new RecordSecurityService();
        var user = Guid.NewGuid();
        var actionSql = service.ApplyActionFilter(db.Actions,
            ["Reviewer", "LeadAuditor", "ActionParty", "AssuranceCoordinator", "Auditee", "Sponsor"], user).ToQueryString();
        var assessmentSql = service.ApplyAssessmentFilter(db.Assessments,
            ["LeadAuditor", "AssuranceCoordinator", "Auditee", "Sponsor"], user).ToQueryString();
        Assert.Contains("LeadAuditorId", actionSql);
        Assert.Contains("ActionPartyId", actionSql);
        Assert.Contains("CoordinatorId", actionSql);
        Assert.Contains("AuditeeId", actionSql);
        Assert.Contains("LOD2", actionSql);
        Assert.Contains("Closed", actionSql);
        Assert.Contains("LeadAuditorId", assessmentSql);
        Assert.Contains("CoordinatorId", assessmentSql);
        Assert.Contains("AuditeeId", assessmentSql);
        Assert.Contains("LOD2", assessmentSql);
        Assert.Contains("WHERE", service.ApplyActionFilter(db.Actions, [], user).ToQueryString());
    }

    private static ActionEntity CreateAction(
        ActionStatus status, Guid actionPartyId, Guid auditeeId, Guid leadAuditorId,
        Guid coordinatorId, LineOfDefence lineOfDefence = LineOfDefence.LOD1)
    {
        var assessment = new Assessment
        {
            LeadAuditorId = leadAuditorId,
            CoordinatorId = coordinatorId,
            LineOfDefence = lineOfDefence
        };
        var finding = new Finding { Assessment = assessment };
        var action = new ActionEntity
        {
            Status = status,
            ActionPartyId = actionPartyId,
            AuditeeId = auditeeId,
            Finding = finding
        };
        finding.Actions.Add(action);
        assessment.Findings.Add(finding);
        return action;
    }
}
