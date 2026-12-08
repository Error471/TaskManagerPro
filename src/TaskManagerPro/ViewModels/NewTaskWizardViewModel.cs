using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Services;

namespace TaskManagerPro.ViewModels;

public sealed partial class SelectableItem<T>(T value, string label, bool isSelected = false) : ObservableObject
{
    public T Value { get; } = value;
    public string Label { get; } = label;

    [ObservableProperty]
    private bool _isSelected = isSelected;
}

public sealed record TriggerListItem(NewTriggerSpec Spec, string Description);

/// <summary>Asistente de creación de tareas en seis pasos.</summary>
public sealed partial class NewTaskWizardViewModel : ObservableObject
{
    private readonly ITaskSchedulerService _scheduler;
    private readonly IDialogService _dialogs;
    private readonly ILogService _log;
    private readonly string _currentUser;

    public NewTaskWizardViewModel(ITaskSchedulerService scheduler, IDialogService dialogs, ILogService log)
    {
        _scheduler = scheduler;
        _dialogs = dialogs;
        _log = log;
        using var id = WindowsIdentity.GetCurrent();
        _currentUser = id.Name;
        _userId = _currentUser;

        for (int d = 1; d <= 31; d++) MonthDays.Add(new SelectableItem<int>(d, d.ToString(CultureInfo.InvariantCulture)));
        MonthDays.Add(new SelectableItem<int>(32, "Último"));
        for (int m = 1; m <= 12; m++) Months.Add(new SelectableItem<int>(m, Formatting.Spanish.DateTimeFormat.GetAbbreviatedMonthName(m)));
        foreach (var d in new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday })
            WeekDays.Add(new SelectableItem<DayOfWeek>(d, Formatting.DayName(d), d == DateTime.Today.DayOfWeek));
        MonthDays[DateTime.Today.Day - 1].IsSelected = true;

        var start = DateTime.Now.AddMinutes(5);
        _trigStartDate = start.Date;
        _trigStartTime = start.ToString("HH:mm", CultureInfo.InvariantCulture);
        _trigEndDate = start.Date.AddMonths(1);
        RefreshInterpreters();
    }

    public string CurrentUser => _currentUser;

    public IReadOnlyList<string> StepTitles { get; } =
        ["Información general", "Desencadenadores", "Acción", "Condiciones", "Configuración avanzada", "Resumen"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFirstStep), nameof(IsLastStep), nameof(StepHeader))]
    private int _currentStep = 1;

    public bool IsFirstStep => CurrentStep == 1;
    public bool IsLastStep => CurrentStep == 6;
    public string StepHeader => $"Paso {CurrentStep} de 6 · {StepTitles[CurrentStep - 1]}";

    [ObservableProperty] private string _errorText = string.Empty;
    [ObservableProperty] private bool _isBusy;

    public ScheduledTaskInfo? CreatedTask { get; private set; }

    public event EventHandler<bool>? CloseRequested;

    // ================================================================ Paso 1

    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private string _folder = "\\";
    [ObservableProperty] private string _userId;
    [ObservableProperty] private LogonMode _logonMode = LogonMode.InteractiveOnly;
    [ObservableProperty] private bool _runWithHighestPrivileges;

    public ObservableCollection<string> Folders { get; } = ["\\"];

    public bool UserEditable => LogonMode is LogonMode.Password or LogonMode.S4U;

    partial void OnLogonModeChanged(LogonMode value)
    {
        OnPropertyChanged(nameof(UserEditable));
        if (value is LogonMode.InteractiveOnly) UserId = _currentUser;
        if (value is LogonMode.System) UserId = "SYSTEM";
        else if (UserId == "SYSTEM") UserId = _currentUser;
    }

    public async Task InitializeAsync()
    {
        try
        {
            var folders = await _scheduler.GetFoldersAsync();
            string current = Folder;
            Folders.Clear();
            foreach (var f in folders) Folders.Add(f);
            if (!Folders.Contains("\\")) Folders.Insert(0, "\\");
            // El ComboBox editable vacía su texto al cambiar la lista: se restaura el valor actual.
            Folder = string.Empty;
            Folder = string.IsNullOrWhiteSpace(current) ? "\\" : current;
        }
        catch (Exception ex)
        {
            _log.Warn("Asistente", "No se pudieron enumerar las carpetas.", ex);
        }
    }

    // ================================================================ Paso 2

    public ObservableCollection<TriggerListItem> Triggers { get; } = [];

    public IReadOnlyList<Option<NewTriggerKind>> TriggerKinds { get; } =
    [
        new(NewTriggerKind.Once, "Una vez"),
        new(NewTriggerKind.Daily, "Diariamente"),
        new(NewTriggerKind.Weekly, "Semanalmente"),
        new(NewTriggerKind.Monthly, "Mensualmente"),
        new(NewTriggerKind.AtStartup, "Al iniciar Windows"),
        new(NewTriggerKind.AtLogon, "Al iniciar sesión"),
        new(NewTriggerKind.Interval, "Repetir cada intervalo"),
    ];

    public IReadOnlyList<Option<int>> RepeatIntervals { get; } =
    [
        new(5, "5 minutos"), new(10, "10 minutos"), new(15, "15 minutos"), new(30, "30 minutos"),
        new(60, "1 hora"), new(120, "2 horas"), new(360, "6 horas"), new(720, "12 horas"),
    ];

    public IReadOnlyList<Option<int>> RepeatDurations { get; } =
    [
        new(0, "Indefinidamente"), new(30, "30 minutos"), new(60, "1 hora"), new(240, "4 horas"),
        new(720, "12 horas"), new(1440, "1 día"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartDate), nameof(ShowDaily), nameof(ShowWeekly), nameof(ShowMonthly),
        nameof(ShowLogonUser), nameof(ShowDelay), nameof(ShowRepeatToggle), nameof(ShowRepeatOptions), nameof(ShowEnd))]
    private NewTriggerKind _trigKind = NewTriggerKind.Daily;

    [ObservableProperty] private DateTime? _trigStartDate;
    [ObservableProperty] private string _trigStartTime;
    [ObservableProperty] private int _trigDaysInterval = 1;
    [ObservableProperty] private int _trigWeeksInterval = 1;
    [ObservableProperty] private string _trigLogonUser = string.Empty;
    [ObservableProperty] private int _trigDelayMinutes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRepeatOptions))]
    private bool _trigRepeat;

    [ObservableProperty] private int _trigRepeatMinutes = 60;
    [ObservableProperty] private int _trigRepeatDurationMinutes;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowEndDate))]
    private bool _trigHasEnd;

    [ObservableProperty] private DateTime? _trigEndDate;
    [ObservableProperty] private bool _trigEnabled = true;

    public ObservableCollection<SelectableItem<DayOfWeek>> WeekDays { get; } = [];
    public ObservableCollection<SelectableItem<int>> MonthDays { get; } = [];
    public ObservableCollection<SelectableItem<int>> Months { get; } = [];

    public bool ShowStartDate => TrigKind is not (NewTriggerKind.AtStartup or NewTriggerKind.AtLogon);
    public bool ShowDaily => TrigKind == NewTriggerKind.Daily;
    public bool ShowWeekly => TrigKind == NewTriggerKind.Weekly;
    public bool ShowMonthly => TrigKind == NewTriggerKind.Monthly;
    public bool ShowLogonUser => TrigKind == NewTriggerKind.AtLogon;
    public bool ShowDelay => TrigKind is NewTriggerKind.AtStartup or NewTriggerKind.AtLogon;
    public bool ShowRepeatToggle => TrigKind != NewTriggerKind.Interval;
    public bool ShowRepeatOptions => TrigKind == NewTriggerKind.Interval || TrigRepeat;
    public bool ShowEnd => ShowStartDate;
    public bool ShowEndDate => TrigHasEnd;

    [RelayCommand]
    private void AddTrigger()
    {
        ErrorText = string.Empty;
        DateTime start = DateTime.Now;
        if (ShowStartDate)
        {
            if (TrigStartDate is null)
            {
                ErrorText = "Indique la fecha de inicio del desencadenador.";
                return;
            }
            if (!TimeSpan.TryParseExact(TrigStartTime.Trim(), ["hh\\:mm", "h\\:mm", "hh\\:mm\\:ss"], CultureInfo.InvariantCulture, out var time)
                || time >= TimeSpan.FromDays(1))
            {
                ErrorText = "La hora de inicio debe tener el formato HH:mm (por ejemplo, 08:30).";
                return;
            }
            start = TrigStartDate.Value.Date + time;
        }

        var spec = new NewTriggerSpec
        {
            Kind = TrigKind,
            Start = start,
            DaysInterval = (short)Math.Clamp(TrigDaysInterval, 1, 365),
            WeeksInterval = (short)Math.Clamp(TrigWeeksInterval, 1, 52),
            DaysOfWeek = WeekDays.Where(d => d.IsSelected).Select(d => d.Value).ToList(),
            DaysOfMonth = MonthDays.Where(d => d.IsSelected).Select(d => d.Value).ToList(),
            Months = Months.Where(m => m.IsSelected).Select(m => m.Value).ToList(),
            LogonUser = TrigLogonUser.Trim(),
            Delay = ShowDelay && TrigDelayMinutes > 0 ? TimeSpan.FromMinutes(TrigDelayMinutes) : null,
            Enabled = TrigEnabled,
        };
        if (ShowRepeatOptions)
        {
            spec.RepetitionInterval = TimeSpan.FromMinutes(Math.Max(1, TrigRepeatMinutes));
            spec.RepetitionDuration = TrigRepeatDurationMinutes > 0 ? TimeSpan.FromMinutes(TrigRepeatDurationMinutes) : null;
        }
        if (ShowEnd && TrigHasEnd)
        {
            if (TrigEndDate is null)
            {
                ErrorText = "Indique la fecha de finalización o desactive la opción.";
                return;
            }
            spec.End = TrigEndDate.Value.Date.AddDays(1).AddSeconds(-1);
        }

        var probe = new NewTaskRequest { Triggers = [spec] };
        var errors = NewTaskValidator.Validate(probe, NewTaskValidator.StepTriggers);
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors.Select(e => e.Message.Replace("Desencadenador 1: ", string.Empty, StringComparison.Ordinal)));
            return;
        }
        Triggers.Add(new TriggerListItem(spec, Describe(spec)));
    }

    [RelayCommand]
    private void RemoveTrigger(TriggerListItem? item)
    {
        if (item is not null) Triggers.Remove(item);
    }

    private static string Describe(NewTriggerSpec s)
    {
        string at = s.Start.ToString("HH:mm", CultureInfo.InvariantCulture);
        string date = s.Start.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        string text = s.Kind switch
        {
            NewTriggerKind.Once => $"Una vez, el {date} a las {at}",
            NewTriggerKind.Daily => s.DaysInterval == 1 ? $"Todos los días a las {at}, desde el {date}" : $"Cada {s.DaysInterval} días a las {at}, desde el {date}",
            NewTriggerKind.Weekly => $"{(s.WeeksInterval == 1 ? "Todas las semanas" : $"Cada {s.WeeksInterval} semanas")}: {string.Join(", ", s.DaysOfWeek.Select(Formatting.DayName))} a las {at}",
            NewTriggerKind.Monthly => $"Mensualmente, días {string.Join(", ", s.DaysOfMonth.Order().Select(d => d == 32 ? "último" : d.ToString(CultureInfo.InvariantCulture)))}" +
                                      $" de {(s.Months.Count is 0 or 12 ? "todos los meses" : string.Join(", ", s.Months.Order().Select(Formatting.MonthName)))} a las {at}",
            NewTriggerKind.AtStartup => "Al iniciar Windows",
            NewTriggerKind.AtLogon => s.LogonUser.Length > 0 ? $"Al iniciar sesión {s.LogonUser}" : "Al iniciar sesión cualquier usuario",
            NewTriggerKind.Interval => $"Desde el {date} a las {at}",
            _ => s.Kind.ToString(),
        };
        if (s.Delay is { } d) text += $", con un retraso de {Formatting.FormatDuration(d)}";
        if (s.RepetitionInterval is { } ri)
            text += $"; repetir cada {Formatting.FormatDuration(ri)} {(s.RepetitionDuration is { } rd ? "durante " + Formatting.FormatDuration(rd) : "indefinidamente")}";
        if (s.End is { } e) text += $"; hasta el {e:dd/MM/yyyy}";
        if (!s.Enabled) text += " (deshabilitado)";
        return text;
    }

    // ================================================================ Paso 3

    public IReadOnlyList<Option<ActionKind>> ActionKinds { get; } =
    [
        new(ActionKind.Executable, "Ejecutable (.exe)"),
        new(ActionKind.Batch, "Archivo por lotes (.bat)"),
        new(ActionKind.Cmd, "Script de comandos (.cmd)"),
        new(ActionKind.PowerShell, "Script de PowerShell (.ps1)"),
        new(ActionKind.Python, "Script de Python (.py)"),
        new(ActionKind.Other, "Otro programa compatible"),
    ];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowInterpreter), nameof(InterpreterLabel), nameof(TargetLabel))]
    private ActionKind _actionKind = ActionKind.Executable;

    [ObservableProperty] private string _targetPath = string.Empty;
    [ObservableProperty] private string _interpreterPath = string.Empty;
    [ObservableProperty] private string _arguments = string.Empty;
    [ObservableProperty] private string _workingDirectory = string.Empty;
    [ObservableProperty] private string _commandPreview = string.Empty;
    [ObservableProperty] private string _interpreterHint = string.Empty;

    public ObservableCollection<string> Interpreters { get; } = [];

    public bool ShowInterpreter => ActionKind is ActionKind.PowerShell or ActionKind.Python;
    public string InterpreterLabel => ActionKind == ActionKind.Python ? "Intérprete de Python (python.exe)" : "Intérprete de PowerShell";
    public string TargetLabel => ActionKind switch
    {
        ActionKind.Executable => "Programa (.exe)",
        ActionKind.Batch => "Archivo .bat",
        ActionKind.Cmd => "Archivo .cmd",
        ActionKind.PowerShell => "Script .ps1",
        ActionKind.Python => "Script .py",
        _ => "Programa",
    };

    partial void OnActionKindChanged(ActionKind value)
    {
        RefreshInterpreters();
        UpdatePreview();
    }

    partial void OnTargetPathChanged(string value) => UpdatePreview();
    partial void OnInterpreterPathChanged(string value) => UpdatePreview();
    partial void OnArgumentsChanged(string value) => UpdatePreview();
    partial void OnWorkingDirectoryChanged(string value) => UpdatePreview();

    private void RefreshInterpreters()
    {
        Interpreters.Clear();
        InterpreterHint = string.Empty;
        if (ActionKind == ActionKind.PowerShell)
        {
            foreach (var c in InterpreterLocator.FindPowerShell()) Interpreters.Add(c.Path);
            InterpreterPath = Interpreters.FirstOrDefault() ?? string.Empty;
            InterpreterHint = "Se usa -NoProfile -NonInteractive -File. La directiva de ejecución del sistema no se modifica: si impide ejecutar el script, ajústela usted o firme el script.";
        }
        else if (ActionKind == ActionKind.Python)
        {
            foreach (var c in InterpreterLocator.FindPython()) Interpreters.Add(c.Path);
            InterpreterPath = Interpreters.FirstOrDefault() ?? string.Empty;
            InterpreterHint = Interpreters.Count == 0
                ? "No se ha detectado ninguna instalación de Python. Seleccione manualmente el archivo python.exe."
                : "Compruebe que el intérprete seleccionado es el que corresponde al script (entorno virtual, versión…).";
        }
        else
        {
            InterpreterPath = string.Empty;
        }
    }

    private void UpdatePreview()
    {
        if (TargetPath.Trim().Length == 0)
        {
            CommandPreview = string.Empty;
            return;
        }
        var a = ActionCommandBuilder.Build(BuildAction());
        CommandPreview = ActionCommandBuilder.Preview(a) + Environment.NewLine + "Directorio de trabajo: " + (a.WorkingDirectory.Length > 0 ? a.WorkingDirectory : "(predeterminado)");
    }

    private NewActionSpec BuildAction() => new()
    {
        Kind = ActionKind,
        TargetPath = TargetPath,
        InterpreterPath = InterpreterPath,
        Arguments = Arguments,
        WorkingDirectory = WorkingDirectory,
    };

    [RelayCommand]
    private void BrowseTarget()
    {
        string filter = ActionKind switch
        {
            ActionKind.Executable => "Ejecutables (*.exe;*.com)|*.exe;*.com",
            ActionKind.Batch => "Archivos por lotes (*.bat)|*.bat",
            ActionKind.Cmd => "Scripts de comandos (*.cmd)|*.cmd",
            ActionKind.PowerShell => "Scripts de PowerShell (*.ps1)|*.ps1",
            ActionKind.Python => "Scripts de Python (*.py;*.pyw)|*.py;*.pyw",
            _ => "Todos los archivos (*.*)|*.*",
        };
        string? initial = TargetPath.Length > 0 ? System.IO.Path.GetDirectoryName(TargetPath.Trim('"')) : null;
        var file = _dialogs.OpenFile(filter + "|Todos los archivos (*.*)|*.*", "Seleccionar " + TargetLabel.ToLowerInvariant(), initial);
        if (file is null) return;
        TargetPath = file;
        var detected = ActionCommandBuilder.DetectKind(file);
        if (detected != ActionKind.Other && detected != ActionKind) ActionKind = detected;
        if (WorkingDirectory.Length == 0) WorkingDirectory = System.IO.Path.GetDirectoryName(file) ?? string.Empty;
    }

    [RelayCommand]
    private void BrowseInterpreter()
    {
        string filter = ActionKind == ActionKind.Python
            ? "Intérprete de Python (python.exe;pythonw.exe;py.exe)|python.exe;pythonw.exe;py.exe|Ejecutables (*.exe)|*.exe"
            : "PowerShell (powershell.exe;pwsh.exe)|powershell.exe;pwsh.exe|Ejecutables (*.exe)|*.exe";
        var file = _dialogs.OpenFile(filter, "Seleccionar intérprete");
        if (file is null) return;
        if (!Interpreters.Contains(file)) Interpreters.Add(file);
        InterpreterPath = file;
    }

    [RelayCommand]
    private void BrowseWorkingDirectory()
    {
        var folder = _dialogs.OpenFolder("Seleccionar directorio de trabajo", WorkingDirectory);
        if (folder is not null) WorkingDirectory = folder;
    }

    // ================================================================ Paso 4

    [ObservableProperty] private bool _onlyOnAcPower = true;
    [ObservableProperty] private bool _stopOnBattery = true;
    [ObservableProperty] private bool _wakeToRun;
    [ObservableProperty] private bool _requireNetwork;
    [ObservableProperty] private bool _runOnlyIfIdle;
    [ObservableProperty] private int _idleMinutes = 10;

    // ================================================================ Paso 5

    [ObservableProperty] private int _restartCount;
    [ObservableProperty] private int _restartIntervalMinutes = 5;
    [ObservableProperty] private int _executionLimitMinutes = 72 * 60;
    [ObservableProperty] private InstancesPolicy _instancesPolicy = InstancesPolicy.IgnoreNew;
    [ObservableProperty] private bool _startWhenAvailable;
    [ObservableProperty] private bool _allowDemandStart = true;
    [ObservableProperty] private bool _enabledInitially = true;

    public IReadOnlyList<Option<int>> ExecutionLimits { get; } =
    [
        new(0, "Sin límite"), new(30, "30 minutos"), new(60, "1 hora"), new(120, "2 horas"), new(240, "4 horas"),
        new(480, "8 horas"), new(720, "12 horas"), new(1440, "1 día"), new(4320, "3 días (predeterminado)"),
    ];

    public IReadOnlyList<Option<InstancesPolicy>> InstancePolicies { get; } =
    [
        new(InstancesPolicy.IgnoreNew, "No iniciar una nueva instancia"),
        new(InstancesPolicy.Parallel, "Ejecutar una nueva instancia en paralelo"),
        new(InstancesPolicy.Queue, "Poner en cola una nueva instancia"),
        new(InstancesPolicy.StopExisting, "Detener la instancia existente"),
    ];

    // ================================================================ Paso 6

    [ObservableProperty] private string _summary = string.Empty;

    public NewTaskRequest BuildRequest() => new()
    {
        Name = Name.Trim(),
        Description = Description.Trim(),
        Folder = NewTaskValidator.NormalizeFolder(Folder),
        UserId = UserId.Trim(),
        LogonMode = LogonMode,
        RunWithHighestPrivileges = RunWithHighestPrivileges,
        Triggers = Triggers.Select(t => t.Spec).ToList(),
        Action = BuildAction(),
        OnlyOnAcPower = OnlyOnAcPower,
        StopOnBattery = StopOnBattery,
        WakeToRun = WakeToRun,
        RequireNetwork = RequireNetwork,
        RunOnlyIfIdle = RunOnlyIfIdle,
        IdleDuration = TimeSpan.FromMinutes(Math.Max(1, IdleMinutes)),
        RestartCount = Math.Max(0, RestartCount),
        RestartInterval = TimeSpan.FromMinutes(Math.Max(1, RestartIntervalMinutes)),
        ExecutionTimeLimit = TimeSpan.FromMinutes(ExecutionLimitMinutes),
        MultipleInstances = InstancesPolicy,
        StartWhenAvailable = StartWhenAvailable,
        AllowDemandStart = AllowDemandStart,
        Enabled = EnabledInitially,
    };

    private string BuildSummary(NewTaskRequest r)
    {
        var nl = Environment.NewLine;
        var sb = new StringBuilder();
        sb.Append($"Nombre: {r.Name}{nl}Ruta: {r.FullPath}{nl}");
        if (r.Description.Length > 0) sb.Append($"Descripción: {r.Description}{nl}");
        sb.Append($"Usuario: {(r.LogonMode == LogonMode.System ? "SYSTEM" : r.UserId)}{nl}");
        sb.Append("Inicio de sesión: " + r.LogonMode switch
        {
            LogonMode.InteractiveOnly => "solo cuando el usuario haya iniciado sesión",
            LogonMode.Password => "tanto si el usuario inició sesión como si no (se solicitará la contraseña)",
            LogonMode.S4U => "tanto si el usuario inició sesión como si no, sin almacenar contraseña (sin acceso a la red)",
            _ => "cuenta SYSTEM",
        } + nl);
        sb.Append($"Privilegios más altos: {Formatting.YesNo(r.RunWithHighestPrivileges)}{nl}{nl}");

        sb.Append($"Desencadenadores ({r.Triggers.Count}):{nl}");
        if (r.Triggers.Count == 0) sb.Append($"  – Ninguno: la tarea solo podrá ejecutarse manualmente.{nl}");
        foreach (var t in Triggers) sb.Append($"  – {t.Description}{nl}");

        var a = ActionCommandBuilder.Build(r.Action);
        sb.Append($"{nl}Acción:{nl}  Programa: {a.Program}{nl}");
        if (a.Arguments.Length > 0) sb.Append($"  Argumentos: {a.Arguments}{nl}");
        sb.Append($"  Directorio de trabajo: {(a.WorkingDirectory.Length > 0 ? a.WorkingDirectory : "(predeterminado)")}{nl}{nl}");

        sb.Append($"Condiciones:{nl}");
        sb.Append($"  Solo con alimentación de corriente: {Formatting.YesNo(r.OnlyOnAcPower)}");
        if (r.OnlyOnAcPower) sb.Append($" · Detener al pasar a batería: {Formatting.YesNo(r.StopOnBattery)}");
        sb.Append($"{nl}  Reactivar el equipo: {Formatting.YesNo(r.WakeToRun)}{nl}");
        sb.Append($"  Requiere red: {Formatting.YesNo(r.RequireNetwork)}{nl}");
        sb.Append($"  Solo si está inactivo: {Formatting.YesNo(r.RunOnlyIfIdle)}" + (r.RunOnlyIfIdle ? $" ({Formatting.FormatDuration(r.IdleDuration)})" : string.Empty) + nl + nl);

        sb.Append($"Configuración:{nl}");
        sb.Append($"  Reintentos: {(r.RestartCount > 0 ? $"{r.RestartCount}, cada {Formatting.FormatDuration(r.RestartInterval)}" : "no")}{nl}");
        sb.Append($"  Tiempo máximo: {(r.ExecutionTimeLimit == TimeSpan.Zero ? "sin límite" : Formatting.FormatDuration(r.ExecutionTimeLimit))}{nl}");
        sb.Append($"  Instancias simultáneas: {InstancePolicies.First(p => p.Value == r.MultipleInstances).Label}{nl}");
        sb.Append($"  Ejecutar si se omitió un inicio: {Formatting.YesNo(r.StartWhenAvailable)}{nl}");
        sb.Append($"  Permitir ejecución manual: {Formatting.YesNo(r.AllowDemandStart)}{nl}");
        sb.Append($"  Estado inicial: {(r.Enabled ? "habilitada" : "deshabilitada")}{nl}");
        return sb.ToString();
    }

    // ================================================================ Navegación

    [RelayCommand]
    private void Next()
    {
        ErrorText = string.Empty;
        var r = BuildRequest();
        var errors = NewTaskValidator.Validate(r, CurrentStep);
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors.Select(e => e.Message));
            return;
        }
        if (CurrentStep == NewTaskValidator.StepTriggers && Triggers.Count == 0 &&
            !_dialogs.Confirm("Sin desencadenadores",
                "No ha añadido ningún desencadenador. La tarea solo podrá ejecutarse manualmente.\n\n" +
                "Para añadir uno, configure el desencadenador y pulse «Añadir desencadenador». ¿Desea continuar sin desencadenadores?",
                "Continuar"))
            return;

        if (CurrentStep < 6) CurrentStep++;
        if (CurrentStep == 6) Summary = BuildSummary(r);
    }

    [RelayCommand]
    private void Back()
    {
        ErrorText = string.Empty;
        if (CurrentStep > 1) CurrentStep--;
    }

    [RelayCommand]
    private void GoToStep(string? step)
    {
        if (int.TryParse(step, out int s) && s >= 1 && s < CurrentStep)
        {
            ErrorText = string.Empty;
            CurrentStep = s;
        }
    }

    [RelayCommand]
    private void Cancel() => CloseRequested?.Invoke(this, false);

    [RelayCommand]
    private async Task CreateAsync()
    {
        ErrorText = string.Empty;
        var r = BuildRequest();
        var errors = NewTaskValidator.ValidateAll(r);
        if (errors.Count > 0)
        {
            ErrorText = string.Join(Environment.NewLine, errors.Select(e => e.Message));
            return;
        }

        IsBusy = true;
        string? password = null;
        try
        {
            bool overwrite = false;
            if (await _scheduler.TaskExistsAsync(r.FullPath))
            {
                if (!_dialogs.Confirm(new DialogRequest
                    {
                        Title = "La tarea ya existe",
                        Message = $"Ya existe una tarea con la ruta «{r.FullPath}».\n\n¿Desea reemplazarla por la nueva definición? La tarea existente se sobrescribirá.",
                        PrimaryText = "Reemplazar",
                        IsDanger = true,
                        Icon = DialogIcon.Warning,
                    }))
                    return;
                overwrite = true;
            }

            if (r.LogonMode == LogonMode.Password)
            {
                password = _dialogs.AskPassword(r.UserId);
                if (password is null) return;
            }

            CreatedTask = await _scheduler.CreateTaskAsync(r, password, overwrite);
            CloseRequested?.Invoke(this, true);
        }
        catch (Exception ex)
        {
            var err = ErrorTranslator.Translate(ex, $"Crear «{r.FullPath}»");
            _log.Error("Asistente", "No se pudo crear la tarea: " + err.Message, ex);
            ErrorText = err.Message;
        }
        finally
        {
            password = null;
            IsBusy = false;
        }
    }
}
