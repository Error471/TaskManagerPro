namespace TaskManagerPro.Core.Models;

public enum BulkItemOutcome
{
    Succeeded,
    Failed,
    Skipped,
}

public sealed record BulkItemResult(string Path, string Name, BulkItemOutcome Outcome, string Message);

/// <summary>Informe de una operación masiva, con el resultado individual de cada tarea.</summary>
public sealed class BulkOperationReport
{
    public required string OperationName { get; init; }
    public required IReadOnlyList<BulkItemResult> Items { get; init; }

    public int Succeeded => Items.Count(i => i.Outcome == BulkItemOutcome.Succeeded);
    public int Failed => Items.Count(i => i.Outcome == BulkItemOutcome.Failed);
    public int Skipped => Items.Count(i => i.Outcome == BulkItemOutcome.Skipped);
}

/// <summary>Resultado de una solicitud de ejecución manual.</summary>
public sealed record RunRequestResult(bool Accepted, bool StartedRunning, TaskRunState StateAfter, string Message);
