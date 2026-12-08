using RAAMS.Application.Authorization.Attributes;

namespace RAAMS.Application.Actions;

public class ActionDto
{
    [MaskableProperty("ActionPartyId", "Action")]
    public string ActionPartyName { get; set; } = null!;
    public Guid Id { get; set; }
    public Guid FindingId { get; set; }
    [MaskableProperty("AssessmentId", "Action")]
    public Guid AssessmentId { get; set; }
    [MaskableProperty("AssessmentName", "Action")]
    public string AssessmentName { get; set; } = null!;
    [MaskableProperty("LineOfDefence", "Action")]
    public string LineOfDefence { get; set; } = null!;
    [MaskableProperty("Severity", "Action")]
    public string Severity { get; set; } = null!;
    [MaskableProperty("FindingShortDescription", "Action")]
    public string FindingShortDescription { get; set; } = null!;
    [MaskableProperty("AssuranceCoordinatorId", "Action")]
    public Guid AssuranceCoordinatorId { get; set; }
    public string FindingReference { get; set; } = null!;
    [MaskableProperty("ReferenceNumber", "Action")]
    public string ReferenceNumber { get; set; } = null!;
    [MaskableProperty("Reportable", "Action")]
    public string Reportable { get; set; } = null!;
    [MaskableProperty("ActionDescription", "Action")]
    public string ActionDescription { get; set; } = null!;
    [MaskableProperty("ActionRequired", "Action")]
    public string ActionRequired { get; set; } = null!;
    [MaskableProperty("ActionPartyId", "Action")]
    public Guid ActionPartyId { get; set; }
    [MaskableProperty("AuditeeId", "Action")]
    public Guid AuditeeId { get; set; }
    [MaskableProperty("AuditeeId", "Action")]
    public string AuditeeName { get; set; } = null!;
    [MaskableProperty("TargetDate", "Action")]
    public DateOnly? TargetDate { get; set; }
    [MaskableProperty("ActionTaken", "Action")]
    public string? ActionTaken { get; set; }
    [MaskableProperty("Status", "Action")]
    public string? Status { get; set; }
    public DateTime? SubmittedDate { get; set; }
    public DateTime? ApprovedDate { get; set; }
    [MaskableProperty("ClosedDate", "Action")]
    public DateTime? ClosedDate { get; set; }
    public DateTime CreatedDate { get; set; }
}
