namespace TaskManagerPro.Core.Models;

/// <summary>Datos recogidos por el asistente de creación de tareas.</summary>
public sealed class NewTaskRequest
{
    // Paso 1
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    /// <summary>Carpeta de destino, p. ej. <c>\</c> o <c>\MisTareas</c>.</summary>
    public string Folder { get; set; } = "\\";
    public string UserId { get; set; } = string.Empty;
    public LogonMode LogonMode { get; set; } = LogonMode.InteractiveOnly;
    public bool RunWithHighestPrivileges { get; set; }

    // Paso 2
    public List<NewTriggerSpec> Triggers { get; set; } = [];

    // Paso 3
    public NewActionSpec Action { get; set; } = new();

    // Paso 4
    public bool OnlyOnAcPower { get; set; } = true;
    public bool StopOnBattery { get; set; } = true;
    public bool WakeToRun { get; set; }
    public bool RequireNetwork { get; set; }
    public bool RunOnlyIfIdle { get; set; }
    public TimeSpan IdleDuration { get; set; } = TimeSpan.FromMinutes(10);

    // Paso 5
    public int RestartCount { get; set; }
    public TimeSpan RestartInterval { get; set; } = TimeSpan.FromMinutes(1);
    /// <summary>Tiempo máximo de ejecución; <see cref="TimeSpan.Zero"/> = sin límite.</summary>
    public TimeSpan ExecutionTimeLimit { get; set; } = TimeSpan.FromHours(72);
    public InstancesPolicy MultipleInstances { get; set; } = InstancesPolicy.IgnoreNew;
    public bool StartWhenAvailable { get; set; }
    public bool AllowDemandStart { get; set; } = true;
    public bool Enabled { get; set; } = true;

    public string FullPath => (Folder.TrimEnd('\\') + "\\" + Name.Trim());
}

public sealed class NewTriggerSpec
{
    public NewTriggerKind Kind { get; set; } = NewTriggerKind.Daily;
    public DateTime Start { get; set; } = DateTime.Today.AddHours(DateTime.Now.Hour + 1);
    public DateTime? End { get; set; }
    public short DaysInterval { get; set; } = 1;
    public short WeeksInterval { get; set; } = 1;
    public List<DayOfWeek> DaysOfWeek { get; set; } = [];
    public List<int> DaysOfMonth { get; set; } = [];
    /// <summary>Meses (1-12). Vacío = todos.</summary>
    public List<int> Months { get; set; } = [];
    /// <summary>Usuario para desencadenador al iniciar sesión; vacío = cualquier usuario.</summary>
    public string LogonUser { get; set; } = string.Empty;
    public TimeSpan? Delay { get; set; }
    public TimeSpan? RepetitionInterval { get; set; }
    /// <summary>Duración de la repetición; null = indefinidamente.</summary>
    public TimeSpan? RepetitionDuration { get; set; }
    public bool Enabled { get; set; } = true;
}

public sealed class NewActionSpec
{
    public ActionKind Kind { get; set; } = ActionKind.Executable;
    /// <summary>Archivo principal: ejecutable, script .bat/.cmd/.ps1/.py o programa.</summary>
    public string TargetPath { get; set; } = string.Empty;
    /// <summary>Intérprete (python.exe, powershell.exe/pwsh.exe). Solo para scripts.</summary>
    public string InterpreterPath { get; set; } = string.Empty;
    public string Arguments { get; set; } = string.Empty;
    public string WorkingDirectory { get; set; } = string.Empty;
}

/// <summary>Acción ya resuelta tal y como se registrará en el Programador de tareas.</summary>
public sealed record ResolvedAction(string Program, string Arguments, string WorkingDirectory);
