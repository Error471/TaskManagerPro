using CommunityToolkit.Mvvm.ComponentModel;
using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Resources;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.ViewModels;

/// <summary>
/// Fila del listado. Envuelve una instantánea inmutable (<see cref="ScheduledTaskInfo"/>) y nunca
/// un objeto COM. Las actualizaciones solo notifican las propiedades que han cambiado, de modo
/// que el refresco no reconstruye la interfaz.
/// </summary>
public sealed partial class TaskItemViewModel : ObservableObject
{
    private readonly MainViewModel _owner;
    private bool? _pendingEnabled;

    public TaskItemViewModel(MainViewModel owner, ScheduledTaskInfo info, TaskOrigin origin, bool isProtected, bool isSystem, bool isMarked)
    {
        _owner = owner;
        Info = info;
        Origin = origin;
        IsProtected = isProtected;
        IsSystemTask = isSystem;
        IsManuallyMarked = isMarked;
    }

    public MainViewModel Owner => _owner;
    public ScheduledTaskInfo Info { get; private set; }

    /// <summary>Sello de la última operación local; protege frente a instantáneas obsoletas.</summary>
    public long LastChangeStamp { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EnabledSwitch), nameof(CanToggle), nameof(CanRun), nameof(CanStop),
        nameof(CanEnable), nameof(CanDisable), nameof(CanDelete), nameof(StateText), nameof(StateKey))]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => _owner.OnItemCheckedChanged();

    public string Path => Info.Path;
    public string Name => Info.Name;
    public string Folder => Info.Folder;
    public string Description => Info.Description;
    public string Author => Info.Author;
    public bool IsHidden => Info.Hidden;

    public TaskOrigin Origin { get; private set; }
    public bool IsProtected { get; private set; }
    public bool IsSystemTask { get; private set; }
    public bool IsManuallyMarked { get; private set; }

    public string OriginText => Origin switch
    {
        TaskOrigin.Custom => Strings.Origin_Custom,
        TaskOrigin.Microsoft => Strings.Origin_Microsoft,
        TaskOrigin.ThirdParty => Strings.Origin_ThirdParty,
        _ => Strings.Origin_Unknown,
    };

    public string MarkCustomText => IsManuallyMarked ? "Quitar marca de personalizada" : "Marcar como personalizada";

    // ------------------------------------------------------------ estado

    public string StateKey => Info.State.ToString();

    public string StateText => Info.State switch
    {
        TaskRunState.Running => Strings.State_Running,
        TaskRunState.Ready => Strings.State_Ready,
        TaskRunState.Disabled => Strings.State_Disabled,
        TaskRunState.Queued => Strings.State_Queued,
        _ => Strings.State_Unknown,
    };

    public bool Enabled => Info.Enabled;

    /// <summary>Valor mostrado por el interruptor: durante la operación refleja lo solicitado.</summary>
    public bool EnabledSwitch
    {
        get => IsBusy && _pendingEnabled.HasValue ? _pendingEnabled.Value : Info.Enabled;
        set
        {
            if (value == EnabledSwitch) return;
            _ = _owner.ToggleEnabledAsync(this, value);
        }
    }

    public void BeginOperation(bool? pendingEnabled = null)
    {
        _pendingEnabled = pendingEnabled;
        IsBusy = true;
        OnPropertyChanged(nameof(EnabledSwitch));
    }

    public void EndOperation()
    {
        _pendingEnabled = null;
        IsBusy = false;
        OnPropertyChanged(nameof(EnabledSwitch));
    }

    /// <summary>Fuerza a la interfaz a releer el interruptor (restaura el estado anterior).</summary>
    public void RevertSwitch() => OnPropertyChanged(nameof(EnabledSwitch));

    public bool CanToggle => !IsBusy && !IsProtected;
    public bool CanRun => !IsBusy && !IsProtected && Info.Enabled;
    public bool CanStop => !IsBusy && !IsProtected && Info.State == TaskRunState.Running;
    public bool CanEnable => !IsBusy && !IsProtected && !Info.Enabled;
    public bool CanDisable => !IsBusy && !IsProtected && Info.Enabled;
    public bool CanDelete => !IsBusy && !IsProtected;

    public string ProtectionTooltip => IsProtected
        ? "Tarea de Microsoft o del sistema protegida: solo lectura."
        : IsSystemTask ? "Tarea del sistema (protección desactivada): las operaciones requieren confirmación adicional." : string.Empty;

    // ------------------------------------------------------------ fechas

    public DateTime? LastRunTime => Info.LastRunTime;
    public DateTime? NextRunTime => Info.Enabled ? Info.NextRunTime : null;

    public string LastRunText => Info.LastRunTime is { } d ? Formatting.FormatDateTime(d) : Strings.LastRun_Never;

    public string NextRunText
    {
        get
        {
            // Una tarea deshabilitada no se ejecutará aunque Windows conserve una fecha calculada.
            if (!Info.Enabled) return Strings.NextRun_Disabled;
            if (Info.NextRunTime is { } d) return Formatting.FormatDateTime(d);
            if (!Info.HasTimeBasedTrigger) return Strings.NextRun_NoSchedule;
            return Strings.NextRun_None;
        }
    }

    public bool HasNextRun => NextRunTime is not null;

    // ------------------------------------------------------------ resultado

    public ResultCodeInfo Result => ResultCodeInterpreter.Interpret(Info.LastTaskResult);

    public string ResultSeverity => Info.LastRunTime is null && Info.LastTaskResult is 0 or ResultCodes.SCHED_S_TASK_HAS_NOT_RUN
        ? nameof(Core.Models.ResultSeverity.None)
        : Result.Severity.ToString();

    public string ResultText => Info.LastRunTime is null && Info.LastTaskResult is 0 or ResultCodes.SCHED_S_TASK_HAS_NOT_RUN
        ? "Nunca ejecutada"
        : Result.ShortText;

    public string ResultTooltip => $"{Result.Description}{Environment.NewLine}Código: {Result.HexAndDecimal}" +
        (Result.SymbolicName.Length > 0 ? $" ({Result.SymbolicName})" : string.Empty);

    public bool HasProblem => !Info.NeverRun && ResultCodeInterpreter.IsProblem(Info.LastTaskResult);

    public string ActionSummary => Info.Actions.Count == 0
        ? "Sin acciones"
        : string.Join(Environment.NewLine, Info.Actions.Select(a => a.Summary));

    public string Tooltip =>
        $"{Info.Path}" +
        (Info.Description.Length > 0 ? Environment.NewLine + Info.Description : string.Empty) +
        Environment.NewLine + ActionSummary;

    // ------------------------------------------------------------ actualización

    private static readonly string[] InfoProperties =
    [
        nameof(Name), nameof(Folder), nameof(Description), nameof(Author), nameof(IsHidden), nameof(StateKey), nameof(StateText),
        nameof(Enabled), nameof(EnabledSwitch), nameof(LastRunTime), nameof(NextRunTime), nameof(LastRunText), nameof(NextRunText),
        nameof(HasNextRun), nameof(Result), nameof(ResultSeverity), nameof(ResultText), nameof(ResultTooltip), nameof(HasProblem),
        nameof(ActionSummary), nameof(Tooltip), nameof(CanToggle), nameof(CanRun), nameof(CanStop), nameof(CanEnable),
        nameof(CanDisable), nameof(CanDelete),
    ];

    /// <summary>Actualiza la fila. Devuelve true si cambió algo relevante.</summary>
    public bool Update(ScheduledTaskInfo info, TaskOrigin origin, bool isProtected, bool isSystem, bool isMarked)
    {
        bool infoChanged = !ReferenceEquals(info, Info) && info != Info;
        bool classChanged = origin != Origin || isProtected != IsProtected || isSystem != IsSystemTask || isMarked != IsManuallyMarked;
        if (!infoChanged && !classChanged) return false;

        Info = info;
        Origin = origin;
        IsProtected = isProtected;
        IsSystemTask = isSystem;
        IsManuallyMarked = isMarked;

        if (infoChanged)
            foreach (var p in InfoProperties) OnPropertyChanged(p);
        if (classChanged)
        {
            OnPropertyChanged(nameof(Origin));
            OnPropertyChanged(nameof(OriginText));
            OnPropertyChanged(nameof(IsProtected));
            OnPropertyChanged(nameof(IsSystemTask));
            OnPropertyChanged(nameof(IsManuallyMarked));
            OnPropertyChanged(nameof(MarkCustomText));
            OnPropertyChanged(nameof(ProtectionTooltip));
            OnPropertyChanged(nameof(CanToggle));
            OnPropertyChanged(nameof(CanRun));
            OnPropertyChanged(nameof(CanStop));
            OnPropertyChanged(nameof(CanEnable));
            OnPropertyChanged(nameof(CanDisable));
            OnPropertyChanged(nameof(CanDelete));
        }
        return infoChanged;
    }
}
