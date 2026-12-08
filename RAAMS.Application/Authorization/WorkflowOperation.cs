namespace RAAMS.Application.Authorization;

/// <summary>Identifies the business operation authorising a workflow transition.</summary>
public enum WorkflowOperation
{
    Edit = 1,
    Approve = 2,
    Reopen = 3
}
