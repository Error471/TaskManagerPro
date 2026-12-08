namespace TaskManagerPro.Core.Models;

/// <summary>Detalle completo de una tarea, cargado bajo demanda.</summary>
public sealed class TaskDetails
{
    public required ScheduledTaskInfo Info { get; init; }
    public required string Xml { get; init; }

    // General
    public string Version { get; init; } = string.Empty;
    public string Documentation { get; init; } = string.Empty;
    public string SecurityDescriptor { get; init; } = string.Empty;
    public string PrincipalUserId { get; init; } = string.Empty;
    public string PrincipalGroupId { get; init; } = string.Empty;
    public string PrincipalDisplayName { get; init; } = string.Empty;
    public string LogonType { get; init; } = string.Empty;
    public string RunLevel { get; init; } = string.Empty;
    public IReadOnlyList<string> RequiredPrivileges { get; init; } = [];

    public IReadOnlyList<TriggerDetail> Triggers { get; init; } = [];
    public IReadOnlyList<ActionDetail> Actions { get; init; } = [];
    public IReadOnlyList<KeyValueItem> Conditions { get; init; } = [];
    public IReadOnlyList<KeyValueItem> Settings { get; init; } = [];

    public int RunningInstances { get; init; }
}

public sealed record KeyValueItem(string Key, string Value);

public sealed class TriggerDetail
{
    public required string Kind { get; init; }
    public required string Description { get; init; }
    public bool Enabled { get; init; } = true;
    public string Start { get; init; } = string.Empty;
    public string End { get; init; } = string.Empty;
    public string Repetition { get; init; } = string.Empty;
    public string Delay { get; init; } = string.Empty;
    public string ExecutionLimit { get; init; } = string.Empty;
    public IReadOnlyList<KeyValueItem> Extra { get; init; } = [];
}

public sealed class ActionDetail
{
    public required string Kind { get; init; }
    public string Program { get; init; } = string.Empty;
    public string Arguments { get; init; } = string.Empty;
    public string WorkingDirectory { get; init; } = string.Empty;
    public IReadOnlyList<KeyValueItem> Extra { get; init; } = [];
}

/// <summary>Evento del registro Microsoft-Windows-TaskScheduler/Operational.</summary>
public sealed record TaskHistoryEvent(
    DateTime? Time,
    int EventId,
    string Level,
    string Category,
    string Description,
    string ActivityId);

public sealed class TaskHistoryPage
{
    public required IReadOnlyList<TaskHistoryEvent> Events { get; init; }
    public bool HasMore { get; init; }
    /// <summary>Mensaje informativo cuando el historial no está disponible.</summary>
    public string? Unavailable { get; init; }
}
