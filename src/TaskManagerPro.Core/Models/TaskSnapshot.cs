namespace TaskManagerPro.Core.Models;

/// <summary>Resultado de una enumeración completa del Programador de tareas.</summary>
public sealed class TaskSnapshot
{
    public required IReadOnlyList<ScheduledTaskInfo> Tasks { get; init; }

    /// <summary>Carpetas o tareas que no se pudieron leer, con el motivo.</summary>
    public required IReadOnlyList<AccessIssue> Issues { get; init; }

    public DateTime Timestamp { get; init; } = DateTime.Now;

    /// <summary>Sello de operación en el momento de iniciar la enumeración (coordinación con operaciones).</summary>
    public long StartStamp { get; init; }

    public TimeSpan Duration { get; init; }
}

public sealed record AccessIssue(string Path, string Reason, bool IsFolder);
