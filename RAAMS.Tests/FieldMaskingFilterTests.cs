using System.Security.Claims;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RAAMS.API.Filters;
using RAAMS.Application.Actions;
using RAAMS.Application.Assessments;
using RAAMS.Application.Findings;
using RAAMS.Application.Authorization;
using RAAMS.Application.Authorization.Attributes;
using RAAMS.Application.Common;
using RAAMS.API.Controllers;

namespace RAAMS.Tests;

public class FieldMaskingFilterTests
{
    [Maskable("Action")]
    private class MaskedController
    {
        public void Normal() { }
        [SkipFieldMasking] public void Skipped() { }
        [Maskable("User")] public void Override() { }
    }

    [SkipFieldMasking]
    [Maskable("Action")]
    private class SkippedController
    {
        public void Normal() { }
    }

    private class PlainController
    {
        public void Normal() { }
    }

    private class ExampleDto
    {
        [MaskableProperty("Secret")] public string? Secret { get; set; }
        [MaskableProperty("Number")] public int Number { get; set; }
        [MaskableProperty("Optional")] public int? Optional { get; set; }
        [MaskableProperty("Visible")] public string? Visible { get; set; }
        public string? Ordinary { get; set; }
    }

    private class ReadOnlyDto
    {
        [MaskableProperty("Secret")] public string Secret => "sensitive";
    }

    [Fact]
    public async Task MasksOnlyDeniedFieldsUsingRolesAndRequestCancellation()
    {
        var permission = new Mock<IFieldPermissionService>(MockBehavior.Strict);
        using var cancellation = new CancellationTokenSource();
        foreach (var field in new[] { "Secret", "Number", "Optional", "Visible" })
        {
            var allowed = field == "Visible";
            permission.Setup(p => p.GetAsync("Action", field,
                    It.Is<IEnumerable<string>>(r => r.SequenceEqual(new[] { "Reviewer" })), cancellation.Token))
                .ReturnsAsync(new FieldPermissionResult(allowed, false));
        }
        var dto = new ExampleDto { Secret = "secret", Number = 42, Optional = 7, Visible = "visible", Ordinary = "ordinary" };
        var result = new ObjectResult(dto);
        await RunAsync<MaskedController>(nameof(MaskedController.Normal), result, permission.Object, cancellation.Token);

        Assert.Null(dto.Secret);
        Assert.Equal(0, dto.Number);
        Assert.Null(dto.Optional);
        Assert.Equal("visible", dto.Visible);
        Assert.Equal("ordinary", dto.Ordinary);
        permission.VerifyAll();
    }

    [Fact]
    public async Task MaterializesLazyCollectionsAndCachesPermissionsPerField()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync("Action", It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        var enumerations = 0;
        IEnumerable<ExampleDto> Lazy()
        {
            enumerations++;
            yield return new ExampleDto { Secret = "first" };
            yield return new ExampleDto { Secret = "second" };
        }
        var result = new ObjectResult(Lazy()) { DeclaredType = typeof(IEnumerable<ExampleDto>) };
        await RunAsync<MaskedController>(nameof(MaskedController.Normal), result, permission.Object);

        Assert.Equal(1, enumerations);
        Assert.Null(result.DeclaredType);
        var values = Assert.IsType<List<object?>>(result.Value);
        Assert.All(values, value => Assert.Null(Assert.IsType<ExampleDto>(value).Secret));
        permission.Verify(p => p.GetAsync("Action", "Secret", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HonorsSkipAndActionOverride()
    {
        var permission = new Mock<IFieldPermissionService>(MockBehavior.Strict);
        var dto = new ExampleDto { Secret = "untouched" };
        await RunAsync<MaskedController>(nameof(MaskedController.Skipped), new ObjectResult(dto), permission.Object);
        await RunAsync<SkippedController>(nameof(SkippedController.Normal), new ObjectResult(dto), permission.Object);
        await RunAsync<PlainController>(nameof(PlainController.Normal), new ObjectResult(dto), permission.Object);
        Assert.Equal("untouched", dto.Secret);
        permission.Setup(p => p.GetAsync("User", It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        await RunAsync<MaskedController>(nameof(MaskedController.Override), new ObjectResult(dto), permission.Object);
        Assert.Null(dto.Secret);
    }

    [Fact]
    public async Task RejectsUnwritableDeniedProperty()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync<MaskedController>(nameof(MaskedController.Normal), new ObjectResult(new ReadOnlyDto()), permission.Object));
    }

    [Fact]
    public async Task MasksBusinessActionDtoUsingMovedAttributes()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync("Action", It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        var dto = new ActionDto
        {
            TargetDate = new DateOnly(2026, 12, 1),
            ActionTaken = "private",
            Status = "Open"
        };
        await RunAsync<MaskedController>(nameof(MaskedController.Normal), new ObjectResult(dto), permission.Object);
        Assert.Null(dto.TargetDate);
        Assert.Null(dto.ActionTaken);
        Assert.Null(dto.Status);
    }

    [Fact]
    public async Task MasksPaginatedActionsWithoutChangingEnvelope()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync("Action", It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        var page = new PaginatedResult<ActionDto>(
            [new ActionDto { TargetDate = new DateOnly(2027, 1, 1), Status = "Open", ActionTaken = "private" },
             new ActionDto { TargetDate = new DateOnly(2027, 1, 2), Status = "Submitted", ActionTaken = "private" }],
            11, 2, 2);
        var result = new ObjectResult(page) { DeclaredType = typeof(PaginatedResult<ActionDto>) };
        await RunAsync<ActionsController>(nameof(ActionsController.List), result, permission.Object);

        Assert.Same(page, result.Value);
        Assert.Equal(typeof(PaginatedResult<ActionDto>), result.DeclaredType);
        Assert.Equal(11, page.TotalCount);
        Assert.All(page.Items, dto =>
        {
            Assert.Null(dto.TargetDate);
            Assert.Null(dto.Status);
            Assert.Null(dto.ActionTaken);
        });
        permission.Verify(p => p.GetAsync("Action", "Status", It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task MasksMutationResultsOnActionsController()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync("Action", It.IsAny<string>(), It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));
        foreach (var method in new[] { nameof(ActionsController.Create), nameof(ActionsController.Update),
                     nameof(ActionsController.Submit), nameof(ActionsController.Approve),
                     nameof(ActionsController.Reject), nameof(ActionsController.Reopen) })
        {
            var dto = new ActionDto { TargetDate = new DateOnly(2027, 1, 1), Status = "Open", ActionTaken = "private" };
            await RunAsync<ActionsController>(method, new ObjectResult(dto), permission.Object);
            Assert.Null(dto.TargetDate);
            Assert.Null(dto.Status);
            Assert.Null(dto.ActionTaken);
        }
    }

    [Fact]
    public async Task MasksAssessmentFieldsAndNestedActionFieldsWithTheirOwnEntityRules()
    {
        var permission = new Mock<IFieldPermissionService>();
        permission.Setup(p => p.GetAsync(It.IsAny<string>(), It.IsAny<string>(),
                It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new FieldPermissionResult(false, false));

        var action = new ActionDto
        {
            TargetDate = new DateOnly(2027, 1, 1),
            ActionTaken = "completed",
            Status = "Open"
        };
        var finding = new FindingDto
        {
            AssessmentId = Guid.NewGuid(),
            AssessmentName = "Restricted assessment name",
            Description = "Finding description",
            RootCause = "Finding note root cause",
            Recommendation = "Finding note recommendation",
            Severity = "High",
            Actions = [action]
        };
        var assessment = new AssessmentDto
        {
            Name = "Restricted assessment",
            Findings = [finding]
        };

        await RunAsync<AssessmentsController>(nameof(AssessmentsController.GetById),
            new ObjectResult(assessment), permission.Object);

        Assert.Null(assessment.Name);
        Assert.Equal(Guid.Empty, finding.AssessmentId);
        Assert.Null(finding.AssessmentName);
        Assert.Null(finding.Description);
        Assert.Null(finding.RootCause);
        Assert.Null(finding.Recommendation);
        Assert.Null(finding.Severity);
        Assert.Null(action.TargetDate);
        Assert.Null(action.ActionTaken);
        Assert.Null(action.Status);
        permission.Verify(p => p.GetAsync("Assessment", "Name",
            It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);
        permission.Verify(p => p.GetAsync("Action", "TargetDate",
            It.IsAny<IEnumerable<string>>(), It.IsAny<CancellationToken>()), Times.Once);

        var directFinding = new FindingDto
        {
            Description = "Restricted description",
            RootCause = "Restricted root cause",
            Recommendation = "Restricted recommendation",
            Severity = "High"
        };
        await RunAsync<FindingsController>(nameof(FindingsController.GetById),
            new ObjectResult(directFinding), permission.Object);
        Assert.Null(directFinding.Description);
        Assert.Null(directFinding.RootCause);
        Assert.Null(directFinding.Recommendation);
        Assert.Null(directFinding.Severity);
    }

    private static async Task RunAsync<TController>(
        string method, IActionResult result, IFieldPermissionService permission, CancellationToken ct = default)
    {
        var services = new ServiceCollection().AddSingleton(permission).BuildServiceProvider();
        await using var disposableServices = services;
        var http = new DefaultHttpContext
        {
            RequestServices = services,
            RequestAborted = ct,
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("role", "Reviewer"), new Claim(ClaimTypes.Role, "reviewer")
            }, "test"))
        };
        var descriptor = new ControllerActionDescriptor
        {
            ControllerTypeInfo = typeof(TController).GetTypeInfo(),
            MethodInfo = typeof(TController).GetMethod(method)!
        };
        var actionContext = new ActionContext(http, new RouteData(), descriptor);
        var filters = new List<IFilterMetadata>();
        var executing = new ActionExecutingContext(actionContext, filters, new Dictionary<string, object?>(), new object());
        var executed = new ActionExecutedContext(actionContext, filters, new object()) { Result = result };
        await new FieldMaskingFilter(NullLogger<FieldMaskingFilter>.Instance)
            .OnActionExecutionAsync(executing, () => Task.FromResult(executed));
    }
}
