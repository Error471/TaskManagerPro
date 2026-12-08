namespace TaskManagerPro.Core.Models;

/// <summary>Códigos de estado (SCHED_S_*) y de error (SCHED_E_*) del Programador de tareas.</summary>
public static class ResultCodes
{
    public const int SCHED_S_TASK_READY = 0x00041300;
    public const int SCHED_S_TASK_RUNNING = 0x00041301;
    public const int SCHED_S_TASK_DISABLED = 0x00041302;
    public const int SCHED_S_TASK_HAS_NOT_RUN = 0x00041303;
    public const int SCHED_S_TASK_NO_MORE_RUNS = 0x00041304;
    public const int SCHED_S_TASK_NOT_SCHEDULED = 0x00041305;
    public const int SCHED_S_TASK_TERMINATED = 0x00041306;
    public const int SCHED_S_TASK_NO_VALID_TRIGGERS = 0x00041307;
    public const int SCHED_S_EVENT_TRIGGER = 0x00041308;
    public const int SCHED_S_SOME_TRIGGERS_FAILED = 0x0004131B;
    public const int SCHED_S_BATCH_LOGON_PROBLEM = 0x0004131C;
    public const int SCHED_S_TASK_QUEUED = 0x00041325;

    public const int SCHED_E_ALREADY_RUNNING = unchecked((int)0x8004131F);
    public const int SCHED_E_SERVICE_NOT_RUNNING = unchecked((int)0x80041315);
    public const int SCHED_E_TASK_DISABLED = unchecked((int)0x80041326);
    public const int SCHED_E_START_ON_DEMAND = unchecked((int)0x80041328);
}

/// <summary>Interpretación legible de un código de resultado.</summary>
public sealed record ResultCodeInfo(
    int Code,
    ResultCodeKind Kind,
    ResultSeverity Severity,
    string ShortText,
    string Description,
    string SymbolicName)
{
    /// <summary>Código original en hexadecimal (formato 0xXXXXXXXX).</summary>
    public string Hex => "0x" + ((uint)Code).ToString("X");

    /// <summary>Representación hexadecimal y decimal.</summary>
    public string HexAndDecimal => Code < 0
        ? $"{Hex} ({(uint)Code} / {Code})"
        : $"{Hex} ({Code})";
}
