namespace TaskManagerPro.Core.Models;

/// <summary>
/// Instantánea inmutable de una tarea programada, independiente de los objetos COM.
/// Es lo que viaja del hilo del Programador de tareas a la interfaz.
/// </summary>
public sealed record ScheduledTaskInfo
{
    /// <summary>Ruta completa (identificador único), p. ej. <c>\Carpeta\Tarea</c>.</summary>
    public required string Path { get; init; }
    public required string Name { get; init; }
    /// <summary>Carpeta contenedora, p. ej. <c>\Microsoft\Windows\Defrag</c>.</summary>
    public required string Folder { get; init; }

    public TaskRunState State { get; init; }
    public bool Enabled { get; init; }
    public DateTime? LastRunTime { get; init; }
    public DateTime? NextRunTime { get; init; }
    public int LastTaskResult { get; init; }
    public int NumberOfMissedRuns { get; init; }

    public string Author { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
    public string Uri { get; init; } = string.Empty;
    public DateTime? RegistrationDate { get; init; }
    public bool Hidden { get; init; }
    public string UserId { get; init; } = string.Empty;

    /// <summary>Resumen de las acciones (programa + argumentos) para búsqueda.</summary>
    public IReadOnlyList<TaskActionInfo> Actions { get; init; } = [];

    /// <summary>Indica si alguno de los desencadenadores habilitados es temporal (tiene programación).</summary>
    public bool HasTimeBasedTrigger { get; init; }
    public int TriggerCount { get; init; }

    /// <summary>Hash del XML de la definición, para detectar modificaciones externas.</summary>
    public string DefinitionHash { get; init; } = string.Empty;

    /// <summary>true si la definición no pudo leerse completamente (permisos).</summary>
    public bool DefinitionUnavailable { get; init; }

    public bool NeverRun => LastRunTime is null || LastTaskResult == ResultCodes.SCHED_S_TASK_HAS_NOT_RUN;

    public static string GetFolder(string path)
    {
        int i = path.LastIndexOf('\\');
        return i <= 0 ? "\\" : path[..i];
    }
}

public sealed record TaskActionInfo(string Type, string Path, string Arguments, string WorkingDirectory)
{
    public string Summary => Type switch
    {
        "Exec" => string.IsNullOrEmpty(Arguments) ? Path : $"{Path} {Arguments}",
        _ => string.IsNullOrEmpty(Path) ? Type : $"{Type}: {Path}",
    };
}
