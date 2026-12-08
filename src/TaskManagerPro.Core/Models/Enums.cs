namespace TaskManagerPro.Core.Models;

/// <summary>Procedencia estimada de una tarea programada.</summary>
public enum TaskOrigin
{
    /// <summary>Origen desconocido o sin clasificar.</summary>
    Unknown = 0,
    /// <summary>Tarea creada por el usuario (o marcada como personalizada).</summary>
    Custom = 1,
    /// <summary>Tarea de Microsoft o de Windows.</summary>
    Microsoft = 2,
    /// <summary>Tarea registrada por una aplicación de terceros.</summary>
    ThirdParty = 3,
}

/// <summary>Estado de ejecución de una tarea (independiente de si está habilitada).</summary>
public enum TaskRunState
{
    Unknown = 0,
    Disabled = 1,
    Queued = 2,
    Ready = 3,
    Running = 4,
}

/// <summary>Categoría seleccionable en el menú lateral / selector de categoría.</summary>
public enum TaskCategory
{
    All = 0,
    Custom = 1,
    Microsoft = 2,
    ThirdParty = 3,
    Unclassified = 4,
    Hidden = 5,
}

/// <summary>Filtro de estado combinable con la categoría y la búsqueda.</summary>
public enum TaskStatusFilter
{
    Any = 0,
    Enabled,
    Disabled,
    Running,
    Ready,
    Queued,
    WithErrors,
    NeverRun,
}

/// <summary>Gravedad semántica de un código de resultado.</summary>
public enum ResultSeverity
{
    /// <summary>Sin información (la tarea nunca se ha ejecutado, etc.).</summary>
    None = 0,
    Success,
    Informational,
    /// <summary>Código de salida distinto de cero devuelto por el programa: depende de la aplicación.</summary>
    Warning,
    Error,
}

/// <summary>Familia a la que pertenece un código de resultado.</summary>
public enum ResultCodeKind
{
    Success,
    SchedulerStatus,
    SchedulerError,
    WindowsError,
    NtStatus,
    ApplicationExitCode,
    Unknown,
}

/// <summary>Operaciones que modifican una tarea; se usan para la política de protección.</summary>
public enum TaskOperation
{
    Enable,
    Disable,
    Run,
    Stop,
    Delete,
    Modify,
}

/// <summary>Modalidad de inicio de sesión para tareas creadas desde la aplicación.</summary>
public enum LogonMode
{
    /// <summary>Ejecutar solo cuando el usuario haya iniciado sesión (token interactivo).</summary>
    InteractiveOnly = 0,
    /// <summary>Ejecutar tanto si el usuario inició sesión como si no (requiere contraseña).</summary>
    Password = 1,
    /// <summary>Ejecutar sin almacenar la contraseña (S4U, sin acceso a recursos de red).</summary>
    S4U = 2,
    /// <summary>Ejecutar como la cuenta SYSTEM.</summary>
    System = 3,
}

public enum NewTriggerKind
{
    Once,
    Daily,
    Weekly,
    Monthly,
    AtStartup,
    AtLogon,
    /// <summary>Repetir cada determinado intervalo a partir de una fecha.</summary>
    Interval,
}

public enum ActionKind
{
    Executable,
    Batch,
    Cmd,
    PowerShell,
    Python,
    Other,
}

public enum InstancesPolicy
{
    IgnoreNew = 0,
    Parallel = 1,
    Queue = 2,
    StopExisting = 3,
}

public enum ThemePreference
{
    System = 0,
    Light = 1,
    Dark = 2,
}

public enum ListDensity
{
    Compact = 0,
    Normal = 1,
    Comfortable = 2,
}

public enum RuleField
{
    Path,
    Folder,
    Name,
    Author,
    Action,
}
