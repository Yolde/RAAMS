using RAAMS.Application.Actions;
using RAAMS.Application.Authorization.Attributes;

namespace RAAMS.Application.Findings;

public class FindingDto
{
    public Guid Id { get; set; }
    [MaskableProperty("AssessmentId", "Action")]
    public Guid AssessmentId { get; set; }
    [MaskableProperty("AssessmentName", "Action")]
    public string AssessmentName { get; set; } = null!;
    public string ReferenceNumber { get; set; } = null!;
    [MaskableProperty("FindingShortDescription", "Action")]
    public string Description { get; set; } = null!;
    [MaskableProperty("FindingNote", "Action")]
    public string RootCause { get; set; } = null!;
    [MaskableProperty("FindingNote", "Action")]
    public string Recommendation { get; set; } = null!;
    [MaskableProperty("Severity", "Action")]
    public string Severity { get; set; } = null!;
    public string Status { get; set; } = null!;
    public DateTime CreatedDate { get; set; }
    public List<ActionDto> Actions { get; set; } = new();
}
