using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Resources;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.ViewModels;

/// <summary>Detalle de una tarea, cargado bajo demanda. El historial se consulta solo al abrir su pestaña.</summary>
public sealed partial class TaskDetailsViewModel : ObservableObject
{
    private const int HistoryPageSize = 100;
    private readonly ITaskSchedulerService _scheduler;
    private readonly TaskHistoryService _history;
    private readonly ILogService _log;
    private readonly TaskOrigin _origin;
    private readonly bool _isProtected;
    private readonly bool _isSystem;

    public TaskDetailsViewModel(string path, TaskOrigin origin, bool isProtected, bool isSystem,
        ITaskSchedulerService scheduler, TaskHistoryService history, ILogService log)
    {
        Path = path;
        _origin = origin;
        _isProtected = isProtected;
        _isSystem = isSystem;
        _scheduler = scheduler;
        _history = history;
        _log = log;
        Name = path[(path.LastIndexOf('\\') + 1)..];
    }

    public string Path { get; }
    public string Name { get; }
    public string WindowTitle => $"Detalles: {Name}";

    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] private string? _loadError;
    [ObservableProperty] private string _xml = string.Empty;
    [ObservableProperty] private string _resultText = string.Empty;
    [ObservableProperty] private string _resultDescription = string.Empty;
    [ObservableProperty] private string _resultCode = string.Empty;
    [ObservableProperty] private string _resultSeverity = "None";
    [ObservableProperty] private string _protectionText = string.Empty;

    public ObservableCollection<KeyValueItem> General { get; } = [];
    public ObservableCollection<TriggerDetail> Triggers { get; } = [];
    public ObservableCollection<ActionDetail> Actions { get; } = [];
    public ObservableCollection<KeyValueItem> Conditions { get; } = [];
    public ObservableCollection<KeyValueItem> SettingsItems { get; } = [];
    public ObservableCollection<TaskHistoryEvent> History { get; } = [];

    [ObservableProperty] private bool _isHistoryLoading;
    [ObservableProperty] private string? _historyNotice;
    [ObservableProperty] private bool _historyHasMore;
    private bool _historyLoaded;

    [RelayCommand]
    public async Task LoadAsync()
    {
        IsLoading = true;
        LoadError = null;
        try
        {
            var d = await _scheduler.GetDetailsAsync(Path);
            Fill(d);
        }
        catch (Exception ex)
        {
            var err = ErrorTranslator.Translate(ex, $"Detalles de «{Path}»");
            _log.Warn("Detalles", err.Message, ex);
            LoadError = err.Message;
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void Fill(TaskDetails d)
    {
        var i = d.Info;
        General.Clear();
        void Add(string k, string v) => General.Add(new KeyValueItem(k, string.IsNullOrWhiteSpace(v) ? "—" : v));

        string stateText = i.State switch
        {
            TaskRunState.Running => Strings.State_Running,
            TaskRunState.Ready => Strings.State_Ready,
            TaskRunState.Disabled => Strings.State_Disabled,
            TaskRunState.Queued => Strings.State_Queued,
            _ => Strings.State_Unknown,
        };

        Add("Nombre", i.Name);
        Add("Descripción", i.Description);
        Add("Autor", i.Author);
        Add("Ruta completa", i.Path);
        Add("Carpeta", i.Folder);
        Add("Fecha de registro", Formatting.FormatDateTime(i.RegistrationDate));
        Add("Clasificación", _origin switch
        {
            TaskOrigin.Custom => Strings.Origin_Custom,
            TaskOrigin.Microsoft => Strings.Origin_Microsoft,
            TaskOrigin.ThirdParty => Strings.Origin_ThirdParty,
            _ => Strings.Origin_Unknown,
        });
        Add("Habilitada", Formatting.YesNo(i.Enabled));
        Add("Estado de ejecución", stateText);
        Add("Instancias en ejecución", d.RunningInstances.ToString(Formatting.Spanish));
        Add("Última ejecución", i.LastRunTime is { } lr ? Formatting.FormatDateTime(lr) : Strings.LastRun_Never);
        Add("Próxima ejecución", i.NextRunTime is { } nr ? Formatting.FormatDateTime(nr)
            : !i.Enabled ? Strings.NextRun_Disabled : !i.HasTimeBasedTrigger ? Strings.NextRun_NoSchedule : Strings.NextRun_None);
        Add("Ejecuciones omitidas", i.NumberOfMissedRuns.ToString(Formatting.Spanish));
        Add("Usuario asociado", d.PrincipalUserId.Length > 0 ? d.PrincipalUserId : d.PrincipalGroupId.Length > 0 ? $"Grupo: {d.PrincipalGroupId}" : i.UserId);
        Add("Nivel de privilegios", d.RunLevel);
        Add("Tipo de inicio de sesión", d.LogonType);
        Add("Visibilidad", i.Hidden ? "Oculta" : "Visible");
        if (d.RequiredPrivileges.Count > 0) Add("Privilegios requeridos", string.Join(", ", d.RequiredPrivileges));
        Add("Configuración de seguridad", d.SecurityDescriptor.Length > 0 ? d.SecurityDescriptor : "Predeterminada (heredada de la carpeta)");
        if (i.Source.Length > 0) Add("Origen (Source)", i.Source);
        if (i.Uri.Length > 0) Add("URI", i.Uri);
        if (d.Documentation.Length > 0) Add("Documentación", d.Documentation);
        if (d.Version.Length > 0) Add("Versión del esquema", d.Version);

        ProtectionText = _isProtected
            ? "Tarea de Microsoft o del sistema protegida: se puede consultar, pero las operaciones que la modifican están bloqueadas."
            : _isSystem ? "Tarea del sistema con la protección desactivada: las operaciones requieren confirmación adicional." : string.Empty;

        var r = ResultCodeInterpreter.Interpret(i.LastTaskResult);
        bool never = i.LastRunTime is null;
        ResultText = never ? "Nunca ejecutada" : r.ShortText;
        ResultDescription = r.Description + KindExplanation(r.Kind);
        ResultCode = r.HexAndDecimal + (r.SymbolicName.Length > 0 ? $" · {r.SymbolicName}" : string.Empty);
        ResultSeverity = never ? "None" : r.Severity.ToString();

        Triggers.Clear();
        foreach (var t in d.Triggers) Triggers.Add(t);
        Actions.Clear();
        foreach (var a in d.Actions) Actions.Add(a);
        Conditions.Clear();
        foreach (var c in d.Conditions) Conditions.Add(c);
        SettingsItems.Clear();
        foreach (var s in d.Settings) SettingsItems.Add(s);
        Xml = d.Xml;
    }

    private static string KindExplanation(ResultCodeKind kind) => kind switch
    {
        ResultCodeKind.SchedulerStatus => " (Código de estado del Programador de tareas.)",
        ResultCodeKind.SchedulerError => " (Código de error del Programador de tareas.)",
        ResultCodeKind.WindowsError => " (Código de error de Windows.)",
        ResultCodeKind.NtStatus => " (Código de estado NTSTATUS del proceso.)",
        ResultCodeKind.ApplicationExitCode => " (Código de salida del programa ejecutado.)",
        _ => string.Empty,
    };

    [RelayCommand]
    public async Task LoadHistoryAsync()
    {
        if (_historyLoaded || IsHistoryLoading) return;
        _historyLoaded = true;
        await LoadHistoryPageAsync(0);
    }

    [RelayCommand]
    private async Task LoadMoreHistoryAsync() => await LoadHistoryPageAsync(History.Count);

    [RelayCommand]
    private async Task ReloadHistoryAsync()
    {
        History.Clear();
        HistoryNotice = null;
        _historyLoaded = true;
        await LoadHistoryPageAsync(0);
    }

    private async Task LoadHistoryPageAsync(int skip)
    {
        IsHistoryLoading = true;
        try
        {
            var page = await _history.GetPageAsync(Path, skip, HistoryPageSize);
            foreach (var e in page.Events) History.Add(e);
            HistoryHasMore = page.HasMore;
            HistoryNotice = page.Unavailable;
        }
        catch (Exception ex)
        {
            HistoryNotice = "No se pudo consultar el historial: " + ErrorTranslator.Translate(ex).Message;
            _log.Warn("Historial", HistoryNotice, ex);
        }
        finally
        {
            IsHistoryLoading = false;
        }
    }

    [RelayCommand]
    private void CopyXml() => ClipboardHelper.TrySetText(Xml);

    [RelayCommand]
    private void CopyResultCode() => ClipboardHelper.TrySetText($"{ResultCode} - {ResultDescription}");

    [RelayCommand]
    private void CopyPath() => ClipboardHelper.TrySetText(Path);
}
