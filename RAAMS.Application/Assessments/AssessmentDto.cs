using RAAMS.Application.Findings;
using RAAMS.Application.Authorization.Attributes;

namespace RAAMS.Application.Assessments;

public class AssessmentDto
{
    // Internal RAAMS key used to address assessment API resources; not the TeamMate business Assessment ID.
    public Guid Id { get; set; }
    [MaskableProperty("ReferenceNumber")]
    public string ReferenceNumber { get; set; } = null!;
    [MaskableProperty("Name")]
    public string Name { get; set; } = null!;
    [MaskableProperty("Scope")]
    public string Scope { get; set; } = null!;
    [MaskableProperty("Function")]
    public string Function { get; set; } = null!;
    [MaskableProperty("Quarter")]
    public string Quarter { get; set; } = null!;
    [MaskableProperty("Year")]
    public int Year { get; set; }
    [MaskableProperty("LineOfDefence")]
    public string LineOfDefence { get; set; } = null!;
    [MaskableProperty("Opinion")]
    public string Opinion { get; set; } = null!;
    [MaskableProperty("LeadAuditorId")]
    public Guid LeadAuditorId { get; set; }
    [MaskableProperty("LeadAuditorId")]
    public string LeadAuditorName { get; set; } = null!;
    [MaskableProperty("CoordinatorId")]
    public Guid CoordinatorId { get; set; }
    [MaskableProperty("CoordinatorId")]
    public string CoordinatorName { get; set; } = null!;
    [MaskableProperty("Status")]
    public string Status { get; set; } = null!;
    [MaskableProperty("CompletionDate")]
    public DateTime? CompletionDate { get; set; }
    [MaskableProperty("CancellationReason")]
    public string? CancellationReason { get; set; }
    public DateTime CreatedDate { get; set; }
    public DateTime ModifiedDate { get; set; }

    // ADDED:
    public List<FindingDto> Findings { get; set; } = new();
}