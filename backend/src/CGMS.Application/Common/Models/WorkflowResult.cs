namespace CGMS.Application.Common.Models;

public enum WorkflowOutcome
{
    Succeeded,
    Created,
    Invalid,
    Missing,
    Denied,
    Conflict,
    Retry
}

public sealed record WorkflowResult(WorkflowOutcome Outcome, object? Value = null, string? Error = null,
    string? Reference = null)
{
    public static WorkflowResult Success(object value) => new(WorkflowOutcome.Succeeded, value);
    public static WorkflowResult Created(object value, string? reference = null) => new(WorkflowOutcome.Created, value, Reference: reference);
    public static WorkflowResult Invalid(string error) => new(WorkflowOutcome.Invalid, Error: error);
    public static WorkflowResult Missing(string? error = null) => new(WorkflowOutcome.Missing, Error: error);
    public static WorkflowResult Denied() => new(WorkflowOutcome.Denied);
    public static WorkflowResult Conflict(string error) => new(WorkflowOutcome.Conflict, Error: error);
    public static WorkflowResult Retry(string error) => new(WorkflowOutcome.Retry, Error: error);
}
