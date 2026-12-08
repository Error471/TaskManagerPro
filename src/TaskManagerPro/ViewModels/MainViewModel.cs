using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Resources;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Services;
using TaskManagerPro.Views;

namespace TaskManagerPro.ViewModels;

public enum AppPage
{
    Tasks,
    Settings,
    About,
}

public sealed record Option<T>(T Value, string Label);

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ITaskSchedulerService _scheduler;
    private readonly TaskClassificationService _classifier;
    private readonly TaskProtectionService _protection;
    private readonly ISettingsService _settings;
    private readonly ILogService _log;
    private readonly IDialogService _dialogs;
    private readonly TaskHistoryService _history;

    private readonly Dictionary<string, TaskItemViewModel> _byPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly DispatcherTimer _searchDebounce;
    private readonly DispatcherTimer _autoRefresh;
    private readonly CancellationTokenSource _shutdown = new();

    private TaskFilterCriteria _criteria = TaskFilterCriteria.Default;
    private string[] _tokens = [];
    private bool _refreshRunning;
    private bool _refreshPending;
    private bool _initialLoadDone;
    private long _opCounter;
    private bool _syncingNav;
    private bool _suspendFilter;
    private bool _disposed;

    public MainViewModel(
        ITaskSchedulerService scheduler,
        TaskClassificationService classifier,
        TaskProtectionService protection,
        ISettingsService settings,
        ILogService log,
        IDialogService dialogs,
        NotificationService notifications,
        ThemeService theme,
        TaskHistoryService history)
    {
        _scheduler = scheduler;
        _classifier = classifier;
        _protection = protection;
        _settings = settings;
        _log = log;
        _dialogs = dialogs;
        _history = history;
        Notifications = notifications;
        Theme = theme;

        TasksView = (ListCollectionView)CollectionViewSource.GetDefaultView(Tasks);
        TasksView.Filter = FilterPredicate;
        TasksView.IsLiveFiltering = true;
        TasksView.IsLiveSorting = true;
        foreach (var p in LiveProperties)
        {
            TasksView.LiveFilteringProperties.Add(p);
            TasksView.LiveSortingProperties.Add(p);
        }

        _searchDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _searchDebounce.Tick += (_, _) =>
        {
            _searchDebounce.Stop();
            ApplyFilter();
        };

        _autoRefresh = new DispatcherTimer();
        _autoRefresh.Tick += async (_, _) => await RefreshCoreAsync(manual: false);

        Settings = new SettingsViewModel(settings, theme, dialogs, notifications, log);
        _settings.Changed += (_, _) => OnSettingsChanged();

        RestoreFilters();
    }

    private static readonly string[] LiveProperties =
    [
        nameof(TaskItemViewModel.Enabled), nameof(TaskItemViewModel.StateKey), nameof(TaskItemViewModel.Origin),
        nameof(TaskItemViewModel.LastRunTime), nameof(TaskItemViewModel.NextRunTime), nameof(TaskItemViewModel.ResultText),
        nameof(TaskItemViewModel.IsHidden), nameof(TaskItemViewModel.Name), nameof(TaskItemViewModel.Folder),
    ];

    // ================================================================== propiedades

    public ObservableCollection<TaskItemViewModel> Tasks { get; } = [];
    public ListCollectionView TasksView { get; }
    public SettingsViewModel Settings { get; }
    public NotificationService Notifications { get; }
    public ThemeService Theme { get; }

    public bool IsElevated => _scheduler.IsElevated;
    public string AdminText => IsElevated ? "Administrador" : "Sin privilegios de administrador";
    public string AdminTooltip => IsElevated
        ? "La aplicación se ejecuta con permisos de administrador. Algunas tareas pueden tener restricciones de seguridad propias."
        : "La aplicación no se ejecuta con permisos de administrador: muchas operaciones no estarán disponibles.";
    public string VersionText => "v" + AppInfo.Version;

    public IReadOnlyList<Option<TaskCategory>> CategoryOptions { get; } =
    [
        new(TaskCategory.All, Strings.Category_All),
        new(TaskCategory.Custom, Strings.Category_Custom),
        new(TaskCategory.Microsoft, Strings.Category_Microsoft),
        new(TaskCategory.ThirdParty, Strings.Category_ThirdParty),
        new(TaskCategory.Unclassified, Strings.Category_Unclassified),
        new(TaskCategory.Hidden, Strings.Category_Hidden),
    ];

    public IReadOnlyList<Option<TaskStatusFilter>> StatusOptions { get; } =
    [
        new(TaskStatusFilter.Any, Strings.Status_Any),
        new(TaskStatusFilter.Enabled, Strings.Status_Enabled),
        new(TaskStatusFilter.Disabled, Strings.Status_Disabled),
        new(TaskStatusFilter.Running, Strings.Status_Running),
        new(TaskStatusFilter.Ready, Strings.Status_Ready),
        new(TaskStatusFilter.Queued, Strings.Status_Queued),
        new(TaskStatusFilter.WithErrors, Strings.Status_WithErrors),
        new(TaskStatusFilter.NeverRun, Strings.Status_NeverRun),
    ];

    /// <summary>Opciones del control segmentado de estado (etiquetas cortas).</summary>
    public IReadOnlyList<Option<TaskStatusFilter>> StatusChipOptions { get; } =
    [
        new(TaskStatusFilter.Any, "Todas"),
        new(TaskStatusFilter.Enabled, "Habilitadas"),
        new(TaskStatusFilter.Disabled, "Deshabilitadas"),
        new(TaskStatusFilter.Running, "En ejecución"),
        new(TaskStatusFilter.Ready, "Preparadas"),
        new(TaskStatusFilter.Queued, "En cola"),
        new(TaskStatusFilter.WithErrors, "Con errores"),
        new(TaskStatusFilter.NeverRun, "Nunca ejecutadas"),
    ];

    [ObservableProperty] private TaskCategory _selectedCategory = TaskCategory.Custom;
    [ObservableProperty] private TaskStatusFilter _selectedStatus = TaskStatusFilter.Any;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private TaskItemViewModel? _selectedTask;
    [ObservableProperty] private bool _isRefreshing;
    [ObservableProperty] private bool _isLoading = true;
    [ObservableProperty] private string _lastUpdateText = "Cargando…";
    [ObservableProperty] private bool _isDataStale;
    [ObservableProperty] private string _staleMessage = string.Empty;
    [ObservableProperty] private AppPage _currentPage = AppPage.Tasks;
    [ObservableProperty] private string? _activeNav = "Custom";
    [ObservableProperty] private bool _isSidebarCollapsed;

    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _enabledCount;
    [ObservableProperty] private int _disabledCount;
    [ObservableProperty] private int _runningCount;
    [ObservableProperty] private int _errorCount;
    [ObservableProperty] private int _visibleCount;
    [ObservableProperty] private int _checkedCount;
    [ObservableProperty] private int _customCount;
    [ObservableProperty] private int _microsoftCount;
    [ObservableProperty] private int _thirdPartyCount;
    [ObservableProperty] private int _unknownCount;
    [ObservableProperty] private int _issueCount;
    [ObservableProperty] private string _issuesText = string.Empty;

    public bool HasActiveFilters =>
        SelectedCategory != TaskCategory.All || SelectedStatus != TaskStatusFilter.Any || !string.IsNullOrWhiteSpace(SearchText);

    public string EmptyText => IsLoading
        ? "Consultando el Programador de tareas…"
        : Tasks.Count == 0
            ? "No se encontraron tareas accesibles."
            : SelectedCategory == TaskCategory.Custom && CustomCount == 0 && string.IsNullOrWhiteSpace(SearchText)
                ? "No se han detectado tareas personalizadas. Cree una con «Nueva tarea», marque una existente como personalizada o consulte «Todas las tareas»."
                : "Ninguna tarea coincide con los filtros actuales.";

    public bool ShowStatistics => _settings.Current.ShowStatistics;
    public bool ShowSidebar => _settings.Current.ShowSidebar;
    public bool ShowLastUpdate => _settings.Current.ShowLastUpdate;
    public double FontScale => _settings.Current.FontScale;

    public double RowHeight => _settings.Current.Density switch
    {
        ListDensity.Compact => 32,
        ListDensity.Comfortable => 48,
        _ => 40,
    };

    public string SelectionText => CheckedCount == 1 ? "1 tarea seleccionada" : $"{CheckedCount} tareas seleccionadas";

    /// <summary>Título de la cabecera de la página de tareas según la categoría activa.</summary>
    public string PageTitle => SelectedCategory switch
    {
        TaskCategory.All => "Todas las tareas",
        TaskCategory.Custom => "Tareas personalizadas",
        TaskCategory.Microsoft => "Microsoft y Windows",
        TaskCategory.ThirdParty => "Aplicaciones de terceros",
        TaskCategory.Unclassified => "Sin clasificar",
        TaskCategory.Hidden => "Tareas ocultas",
        _ => "Tareas programadas",
    };

    public string PageDescription => SelectedCategory switch
    {
        TaskCategory.Custom => "Tareas creadas por usted o marcadas como personalizadas.",
        TaskCategory.Microsoft => "Tareas de Microsoft y del sistema. Protegidas mientras la protección esté activa.",
        TaskCategory.ThirdParty => "Tareas registradas por aplicaciones de otros fabricantes.",
        TaskCategory.Unclassified => "Tareas que no encajan en ninguna regla de clasificación.",
        TaskCategory.Hidden => "Tareas marcadas como ocultas en el Programador de tareas.",
        _ => "Todas las tareas del Programador de tareas de Windows accesibles con los permisos actuales.",
    };

    public bool IsAutoRefreshOn => _settings.Current.AutoRefreshSeconds > 0;

    public string AutoRefreshText => _settings.Current.AutoRefreshSeconds switch
    {
        <= 0 => "Actualización manual",
        < 60 => $"Actualización automática cada {_settings.Current.AutoRefreshSeconds} s",
        var s => $"Actualización automática cada {s / 60} min",
    };

    public string CountText => VisibleCount == TotalCount
        ? $"{TotalCount} tareas"
        : $"{VisibleCount} de {TotalCount} tareas";

    /// <summary>Solicitud a la vista para desplazar el listado hasta una tarea.</summary>
    public event EventHandler<TaskItemViewModel>? ScrollIntoViewRequested;

    // ================================================================== inicialización

    private void RestoreFilters()
    {
        var s = _settings.Current;
        _suspendFilter = true;
        if (!s.FirstRunCompleted)
        {
            SelectedCategory = TaskCategory.Custom;
        }
        else if (s.RememberFilters && s.Filters is { } f)
        {
            SelectedCategory = Enum.IsDefined(f.Category) ? f.Category : s.DefaultCategory;
            SelectedStatus = Enum.IsDefined(f.Status) ? f.Status : TaskStatusFilter.Any;
            SearchText = f.SearchText ?? string.Empty;
        }
        else
        {
            SelectedCategory = s.DefaultCategory;
        }
        IsSidebarCollapsed = s.SidebarCollapsed;
        _suspendFilter = false;
        ApplyFilter();
    }

    public async Task InitializeAsync()
    {
        await RefreshCoreAsync(manual: false);
        ConfigureAutoRefresh();
        if (!_settings.Current.FirstRunCompleted)
        {
            _settings.Current.FirstRunCompleted = true;
            TrySaveSettings();
        }
    }

    private void ConfigureAutoRefresh()
    {
        _autoRefresh.Stop();
        int seconds = _settings.Current.AutoRefreshSeconds;
        if (seconds > 0)
        {
            _autoRefresh.Interval = TimeSpan.FromSeconds(seconds);
            _autoRefresh.Start();
        }
    }

    private void OnSettingsChanged()
    {
        ConfigureAutoRefresh();
        foreach (var vm in Tasks) Reclassify(vm);
        OnPropertyChanged(nameof(ShowStatistics));
        OnPropertyChanged(nameof(ShowSidebar));
        OnPropertyChanged(nameof(ShowLastUpdate));
        OnPropertyChanged(nameof(RowHeight));
        OnPropertyChanged(nameof(FontScale));
        OnPropertyChanged(nameof(IsAutoRefreshOn));
        OnPropertyChanged(nameof(AutoRefreshText));
        ApplyFilter();
        UpdateStatistics();
    }

    private void Reclassify(TaskItemViewModel vm) =>
        vm.Update(vm.Info, _classifier.Classify(vm.Info), _protection.IsProtected(vm.Path, vm.Author),
            TaskProtectionService.IsSystemTask(vm.Path, vm.Author), _classifier.IsManuallyMarked(vm.Path));

    // ================================================================== filtros y navegación

    partial void OnSelectedCategoryChanged(TaskCategory value)
    {
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageDescription));
        ApplyFilter();
    }
    partial void OnSelectedStatusChanged(TaskStatusFilter value) => ApplyFilter();

    partial void OnSearchTextChanged(string value)
    {
        _searchDebounce.Stop();
        _searchDebounce.Start();
        OnPropertyChanged(nameof(HasActiveFilters));
    }

    partial void OnCheckedCountChanged(int value) => OnPropertyChanged(nameof(SelectionText));
    partial void OnVisibleCountChanged(int value) => OnPropertyChanged(nameof(CountText));
    partial void OnTotalCountChanged(int value) => OnPropertyChanged(nameof(CountText));
    partial void OnIsLoadingChanged(bool value) => OnPropertyChanged(nameof(EmptyText));
    partial void OnIsSidebarCollapsedChanged(bool value)
    {
        _settings.Current.SidebarCollapsed = value;
    }

    private bool FilterPredicate(object o) =>
        o is TaskItemViewModel vm && TaskFilter.Matches(vm.Info, vm.Origin, _criteria, _tokens);

    public void ApplyFilter()
    {
        if (_suspendFilter) return;
        _criteria = new TaskFilterCriteria(SelectedCategory, SelectedStatus, SearchText ?? string.Empty, _settings.Current.ShowHiddenTasks);
        _tokens = TaskFilter.Tokenize(SearchText);
        TasksView.Refresh();
        VisibleCount = TasksView.Count;
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(EmptyText));
        SyncNav();
    }

    private void SyncNav()
    {
        if (CurrentPage != AppPage.Tasks) return;
        string? nav = (SelectedCategory, SelectedStatus) switch
        {
            (TaskCategory.All, TaskStatusFilter.Running) => "Running",
            (TaskCategory.All, TaskStatusFilter.Disabled) => "Disabled",
            (TaskCategory.All or TaskCategory.Custom or TaskCategory.Microsoft or TaskCategory.ThirdParty or TaskCategory.Unclassified,
                TaskStatusFilter.Any) => SelectedCategory.ToString(),
            _ => null,
        };
        _syncingNav = true;
        ActiveNav = nav;
        _syncingNav = false;
    }

    partial void OnActiveNavChanged(string? value)
    {
        if (_syncingNav || value is null) return;
        switch (value)
        {
            case "Settings":
                CurrentPage = AppPage.Settings;
                return;
            case "About":
                CurrentPage = AppPage.About;
                return;
        }

        CurrentPage = AppPage.Tasks;
        _suspendFilter = true;
        switch (value)
        {
            case "Running":
                SelectedCategory = TaskCategory.All;
                SelectedStatus = TaskStatusFilter.Running;
                break;
            case "Disabled":
                SelectedCategory = TaskCategory.All;
                SelectedStatus = TaskStatusFilter.Disabled;
                break;
            default:
                if (Enum.TryParse<TaskCategory>(value, out var cat))
                {
                    SelectedCategory = cat;
                    SelectedStatus = TaskStatusFilter.Any;
                }
                break;
        }
        _suspendFilter = false;
        ApplyFilter();
    }

    partial void OnCurrentPageChanged(AppPage value)
    {
        if (value == AppPage.Tasks) SyncNav();
    }

    [RelayCommand]
    private void ClearFilters()
    {
        _suspendFilter = true;
        SelectedCategory = TaskCategory.All;
        SelectedStatus = TaskStatusFilter.Any;
        SearchText = string.Empty;
        _searchDebounce.Stop();
        _suspendFilter = false;
        ApplyFilter();
    }

    [RelayCommand]
    private void QuickFilter(string? key)
    {
        CurrentPage = AppPage.Tasks;
        _suspendFilter = true;
        SelectedCategory = TaskCategory.All;
        SelectedStatus = key switch
        {
            "Enabled" => TaskStatusFilter.Enabled,
            "Disabled" => TaskStatusFilter.Disabled,
            "Running" => TaskStatusFilter.Running,
            "Errors" => TaskStatusFilter.WithErrors,
            _ => TaskStatusFilter.Any,
        };
        _suspendFilter = false;
        ApplyFilter();
    }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarCollapsed = !IsSidebarCollapsed;

    [RelayCommand]
    private void Navigate(string? page) => ActiveNav = page;

    // ================================================================== refresco

    [RelayCommand]
    private Task RefreshAsync() => RefreshCoreAsync(manual: true);

    /// <summary>
    /// Consulta de nuevo el Programador de tareas. Nunca hay dos refrescos simultáneos; si llega
    /// una petición manual durante un refresco, se encadena uno más al terminar.
    /// </summary>
    public async Task RefreshCoreAsync(bool manual)
    {
        if (_disposed) return;
        if (_refreshRunning)
        {
            if (manual) _refreshPending = true;
            return;
        }

        _refreshRunning = true;
        IsRefreshing = true;
        long startStamp = _opCounter;
        bool wasStale = IsDataStale;
        try
        {
            var snapshot = await _scheduler.GetSnapshotAsync(_shutdown.Token);
            if (_disposed) return;
            ApplySnapshot(snapshot, startStamp, manual);
            LastUpdateText = snapshot.Timestamp.ToString("dd/MM/yyyy HH:mm:ss", Formatting.Spanish);
            IsDataStale = false;
            StaleMessage = string.Empty;
            if (manual) Notifications.Success(Strings.Notify_Refreshed);
        }
        catch (OperationCanceledException)
        {
            // Cierre de la aplicación.
        }
        catch (Exception ex)
        {
            var err = ErrorTranslator.Translate(ex, "Refresco del listado");
            _log.Error("Refresco", err.Message, ex);
            IsDataStale = true;
            StaleMessage = $"No se pudo actualizar el listado: {err.Message} Los datos mostrados pueden estar desactualizados.";
            if (manual || !wasStale) Notifications.Error("Error al actualizar: " + err.Message);
        }
        finally
        {
            _refreshRunning = false;
            IsRefreshing = false;
            IsLoading = false;
            OnPropertyChanged(nameof(EmptyText));
            if (_refreshPending && !_disposed)
            {
                _refreshPending = false;
                _ = RefreshCoreAsync(manual: false);
            }
        }
    }

    private void ApplySnapshot(TaskSnapshot snapshot, long startStamp, bool manual)
    {
        int added = 0, removed = 0, modified = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var newItems = new List<TaskItemViewModel>();

        foreach (var info in snapshot.Tasks)
        {
            seen.Add(info.Path);
            if (_byPath.TryGetValue(info.Path, out var vm))
            {
                // No se sobrescriben filas con operaciones en curso o más recientes que la instantánea.
                if (vm.IsBusy || vm.LastChangeStamp > startStamp) continue;
                if (_initialLoadDone && vm.Info.DefinitionHash != info.DefinitionHash && info.DefinitionHash != "00000000")
                    modified++;
                vm.Update(info, _classifier.Classify(info), _protection.IsProtected(info.Path, info.Author),
                    TaskProtectionService.IsSystemTask(info.Path, info.Author), _classifier.IsManuallyMarked(info.Path));
            }
            else
            {
                vm = CreateItem(info);
                _byPath[info.Path] = vm;
                newItems.Add(vm);
                added++;
            }
        }

        var toRemove = Tasks.Where(t => !seen.Contains(t.Path) && !t.IsBusy && t.LastChangeStamp <= startStamp).ToList();

        // Inserción incremental: la vista filtra/ordena cada elemento al añadirlo y el DataGrid
        // (virtualizado) solo genera las filas visibles. DeferRefresh no se usa porque el DataGrid
        // consulta la posición actual durante los cambios y la vista lo rechaza mientras está aplazada.
        foreach (var vm in newItems) Tasks.Add(vm);
        foreach (var vm in toRemove) RemoveItem(vm);
        removed = toRemove.Count;

        IssueCount = snapshot.Issues.Count;
        IssuesText = snapshot.Issues.Count == 0
            ? string.Empty
            : $"{snapshot.Issues.Count} elementos no accesibles por permisos o restricciones:{Environment.NewLine}" +
              string.Join(Environment.NewLine, snapshot.Issues.Take(25).Select(i => $"• {i.Path}: {i.Reason}")) +
              (snapshot.Issues.Count > 25 ? $"{Environment.NewLine}… y {snapshot.Issues.Count - 25} más" : string.Empty);

        UpdateStatistics();
        VisibleCount = TasksView.Count;

        if (_initialLoadDone && !manual && (added + removed + modified) > 0)
        {
            var parts = new List<string>();
            if (added > 0) parts.Add(added == 1 ? "1 tarea nueva" : $"{added} tareas nuevas");
            if (removed > 0) parts.Add(removed == 1 ? "1 eliminada" : $"{removed} eliminadas");
            if (modified > 0) parts.Add(modified == 1 ? "1 modificada" : $"{modified} modificadas");
            Notifications.Info("Cambios detectados en el Programador de tareas: " + string.Join(", ", parts) + ".");
        }
        if (!_initialLoadDone)
            _log.Info("Refresco", $"Carga inicial: {snapshot.Tasks.Count} tareas, {snapshot.Issues.Count} elementos inaccesibles, {snapshot.Duration.TotalMilliseconds:F0} ms.");
        _initialLoadDone = true;
    }

    private TaskItemViewModel CreateItem(ScheduledTaskInfo info) =>
        new(this, info, _classifier.Classify(info), _protection.IsProtected(info.Path, info.Author),
            TaskProtectionService.IsSystemTask(info.Path, info.Author), _classifier.IsManuallyMarked(info.Path));

    private void RemoveItem(TaskItemViewModel vm)
    {
        Tasks.Remove(vm);
        _byPath.Remove(vm.Path);
        if (SelectedTask == vm) SelectedTask = null;
        if (vm.IsChecked) OnItemCheckedChanged();
    }

    private void ApplyInfo(TaskItemViewModel vm, ScheduledTaskInfo info)
    {
        vm.Update(info, _classifier.Classify(info), _protection.IsProtected(info.Path, info.Author),
            TaskProtectionService.IsSystemTask(info.Path, info.Author), _classifier.IsManuallyMarked(info.Path));
        vm.LastChangeStamp = Interlocked.Increment(ref _opCounter);
        UpdateStatistics();
        VisibleCount = TasksView.Count;
    }

    private void UpdateStatistics()
    {
        bool showHidden = _settings.Current.ShowHiddenTasks;
        int total = 0, enabled = 0, disabled = 0, running = 0, errors = 0, custom = 0, ms = 0, third = 0, unknown = 0;
        foreach (var t in Tasks)
        {
            if (t.IsHidden && !showHidden) continue;
            total++;
            if (t.Enabled) enabled++; else disabled++;
            if (t.Info.State == TaskRunState.Running) running++;
            if (t.HasProblem) errors++;
            switch (t.Origin)
            {
                case TaskOrigin.Custom: custom++; break;
                case TaskOrigin.Microsoft: ms++; break;
                case TaskOrigin.ThirdParty: third++; break;
                default: unknown++; break;
            }
        }
        TotalCount = total;
        EnabledCount = enabled;
        DisabledCount = disabled;
        RunningCount = running;
        ErrorCount = errors;
        CustomCount = custom;
        MicrosoftCount = ms;
        ThirdPartyCount = third;
        UnknownCount = unknown;
        OnPropertyChanged(nameof(EmptyText));
    }

    public void OnItemCheckedChanged() => CheckedCount = Tasks.Count(t => t.IsChecked);

    // ================================================================== operaciones individuales

    private bool ConfirmSystemTask(TaskItemViewModel vm, string operation)
    {
        if (!_protection.RequiresExtraConfirmation(vm.Path, vm.Author)) return true;
        return _dialogs.Confirm(new DialogRequest
        {
            Title = "Operación sobre una tarea del sistema",
            Message = $"«{vm.Name}» es una tarea de Microsoft o del sistema ({vm.Path}).{Environment.NewLine}{Environment.NewLine}" +
                      $"Va a {operation} esta tarea con la protección del sistema desactivada. Modificar tareas del sistema puede " +
                      "afectar a la estabilidad, la seguridad o el funcionamiento de Windows.",
            PrimaryText = "Continuar",
            IsDanger = true,
            Icon = DialogIcon.Warning,
        });
    }

    private bool BlockIfProtected(TaskItemViewModel vm)
    {
        if (!vm.IsProtected) return false;
        Notifications.Warning($"{Strings.Notify_Protected}: {vm.Name}");
        return true;
    }

    private void ReportError(Exception ex, string context, TaskItemViewModel? vm = null)
    {
        var err = ErrorTranslator.Translate(ex, context);
        _log.Error("Operación", $"{context}: {err.Message}", ex);
        switch (ex)
        {
            case TaskProtectedException:
                Notifications.Warning(err.Message);
                return;
            case TaskNotFoundException:
                Notifications.Warning(err.Message);
                if (vm is not null) RemoveItem(vm);
                UpdateStatistics();
                return;
        }
        if (err.IsPermissionProblem) Notifications.Error(Strings.Notify_NoPermission);
        _dialogs.ShowError(err);
    }

    public async Task ToggleEnabledAsync(TaskItemViewModel vm, bool enable)
    {
        if (vm.IsBusy)
        {
            vm.RevertSwitch();
            return;
        }
        if (BlockIfProtected(vm) || !ConfirmSystemTask(vm, enable ? "habilitar" : "deshabilitar"))
        {
            vm.RevertSwitch();
            return;
        }
        if (!enable && _settings.Current.ConfirmSensitiveOperations && !vm.IsSystemTask &&
            !_dialogs.Confirm("Deshabilitar tarea",
                $"¿Deshabilitar «{vm.Name}»?{Environment.NewLine}{Environment.NewLine}Se conservarán sus desencadenadores, acciones y configuración. " +
                "Las instancias que estén en ejecución no se detendrán.", "Deshabilitar"))
        {
            vm.RevertSwitch();
            return;
        }

        vm.BeginOperation(enable);
        try
        {
            var info = await _scheduler.SetEnabledAsync(vm.Path, enable);
            ApplyInfo(vm, info);
            Notifications.Success(string.Format(Formatting.Spanish, enable ? Strings.Notify_Enabled : Strings.Notify_Disabled, vm.Name));
        }
        catch (Exception ex)
        {
            ReportError(ex, enable ? $"Habilitar «{vm.Path}»" : $"Deshabilitar «{vm.Path}»", vm);
        }
        finally
        {
            vm.EndOperation();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task EnableTaskAsync(TaskItemViewModel? vm) => vm is null ? Task.CompletedTask : ToggleEnabledAsync(vm, true);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task DisableTaskAsync(TaskItemViewModel? vm) => vm is null ? Task.CompletedTask : ToggleEnabledAsync(vm, false);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task RunTaskAsync(TaskItemViewModel? vm)
    {
        if (vm is null || vm.IsBusy || BlockIfProtected(vm)) return;
        if (!ConfirmSystemTask(vm, "ejecutar")) return;
        if (_settings.Current.ConfirmSensitiveOperations && !vm.IsSystemTask &&
            !_dialogs.Confirm("Ejecutar ahora",
                $"¿Ejecutar ahora «{vm.Name}»?{Environment.NewLine}{Environment.NewLine}Acción: {vm.ActionSummary}", "Ejecutar"))
            return;

        var previousLastRun = vm.Info.LastRunTime;
        vm.BeginOperation();
        RunRequestResult result;
        try
        {
            result = await _scheduler.RunAsync(vm.Path);
        }
        catch (Exception ex)
        {
            vm.EndOperation();
            ReportError(ex, $"Ejecutar «{vm.Path}»", vm);
            return;
        }

        try
        {
            if (!result.Accepted)
            {
                Notifications.Warning(result.Message);
                return;
            }
            Notifications.Info(string.Format(Formatting.Spanish, Strings.Notify_RunRequested, vm.Name) +
                               (result.StartedRunning ? " · La tarea se está ejecutando." : string.Empty));
            var info = await _scheduler.GetTaskAsync(vm.Path);
            if (info is not null) ApplyInfo(vm, info);
        }
        catch (Exception ex)
        {
            _log.Warn("Operación", $"No se pudo leer el estado tras ejecutar {vm.Path}.", ex);
        }
        finally
        {
            vm.EndOperation();
        }

        _ = FollowRunAsync(vm, previousLastRun, result.StartedRunning);
    }

    /// <summary>Sigue brevemente la ejecución para distinguir solicitud aceptada, inicio real y finalización.</summary>
    private async Task FollowRunAsync(TaskItemViewModel vm, DateTime? previousLastRun, bool alreadyReportedRunning)
    {
        bool reportedRunning = alreadyReportedRunning;
        foreach (int delay in new[] { 1000, 2000, 3000, 5000, 8000 })
        {
            try
            {
                await Task.Delay(delay, _shutdown.Token);
                if (vm.IsBusy || !_byPath.ContainsKey(vm.Path)) return;
                var info = await _scheduler.GetTaskAsync(vm.Path, _shutdown.Token);
                if (info is null) return;
                ApplyInfo(vm, info);

                if (info.State == TaskRunState.Running)
                {
                    if (!reportedRunning)
                    {
                        Notifications.Info($"La tarea «{vm.Name}» se está ejecutando.");
                        reportedRunning = true;
                    }
                    continue;
                }
                if (info.LastRunTime is { } last && (previousLastRun is null || last > previousLastRun))
                {
                    var r = ResultCodeInterpreter.Interpret(info.LastTaskResult);
                    var msg = $"La tarea «{vm.Name}» ha finalizado: {r.ShortText} ({r.Hex}).";
                    if (r.Severity is ResultSeverity.Error) Notifications.Error(msg);
                    else if (r.Severity is ResultSeverity.Warning) Notifications.Warning(msg);
                    else Notifications.Success(msg);
                    return;
                }
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                _log.Warn("Operación", $"Seguimiento de ejecución interrumpido: {vm.Path}", ex);
                return;
            }
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task StopTaskAsync(TaskItemViewModel? vm)
    {
        if (vm is null || vm.IsBusy || BlockIfProtected(vm)) return;
        if (!ConfirmSystemTask(vm, "detener")) return;
        if (!_dialogs.Confirm(new DialogRequest
            {
                Title = "Detener tarea",
                Message = $"Se solicitará a Windows que detenga las instancias en ejecución de «{vm.Name}».{Environment.NewLine}{Environment.NewLine}" +
                          "Interrumpir una tarea puede provocar pérdida de datos o dejar operaciones incompletas.",
                PrimaryText = "Detener",
                IsDanger = true,
                Icon = DialogIcon.Warning,
            }))
            return;

        vm.BeginOperation();
        try
        {
            var info = await _scheduler.StopAsync(vm.Path);
            if (info is null)
            {
                Notifications.Warning("La tarea ya no existe.");
                RemoveItem(vm);
                UpdateStatistics();
                return;
            }
            ApplyInfo(vm, info);
            if (info.State == TaskRunState.Running)
                Notifications.Info($"Windows ha recibido la solicitud de detención de «{vm.Name}»; la tarea todavía figura en ejecución.");
            else
                Notifications.Success(string.Format(Formatting.Spanish, Strings.Notify_Stopped, vm.Name));
        }
        catch (Exception ex)
        {
            ReportError(ex, $"Detener «{vm.Path}»", vm);
        }
        finally
        {
            vm.EndOperation();
        }
    }

    [RelayCommand(AllowConcurrentExecutions = true)]
    private async Task DeleteTaskAsync(TaskItemViewModel? vm)
    {
        if (vm is null || vm.IsBusy || BlockIfProtected(vm)) return;

        int instances = 0;
        try { instances = await _scheduler.GetRunningInstanceCountAsync(vm.Path); }
        catch (Exception ex) { _log.Warn("Operación", "No se pudo consultar el número de instancias.", ex); }

        var nl = Environment.NewLine;
        var req = new DialogRequest
        {
            Title = "Eliminar tarea",
            Message = $"Se eliminará del Programador de tareas de Windows la siguiente tarea:{nl}{nl}" +
                      $"Nombre: {vm.Name}{nl}Ruta: {vm.Path}{nl}{nl}Esta acción no se puede deshacer." +
                      (instances > 0
                          ? $"{nl}{nl}Atención: la tarea tiene {instances} instancia(s) en ejecución. No se detendrán salvo que lo indique a continuación."
                          : string.Empty) +
                      $"{nl}{nl}Una copia XML conserva la definición de la tarea, pero puede no incluir las credenciales ni todos los permisos necesarios para restaurarla.",
            PrimaryText = "Eliminar",
            IsDanger = true,
            Icon = DialogIcon.Danger,
            Check1Text = "Exportar el XML como copia de seguridad antes de eliminar",
            Check1 = true,
            Check2Text = instances > 0 ? "Detener las instancias en ejecución antes de eliminar" : null,
        };
        if (!_dialogs.Confirm(req)) return;
        if (!ConfirmSystemTask(vm, "eliminar")) return;

        vm.BeginOperation();
        try
        {
            if (req.Check1)
            {
                string? file = _dialogs.SaveFile(SafeFileName(vm.Name) + ".xml", "Definición de tarea (*.xml)|*.xml", "Copia de seguridad de la tarea");
                if (file is null)
                {
                    Notifications.Info("Eliminación cancelada: no se ha exportado la copia de seguridad.");
                    return;
                }
                await ExportXmlToAsync(vm.Path, file);
            }

            await _scheduler.DeleteAsync(vm.Path, req.Check2);
            RemoveItem(vm);
            UpdateStatistics();
            VisibleCount = TasksView.Count;
            Notifications.Success(string.Format(Formatting.Spanish, Strings.Notify_Deleted, vm.Name));
        }
        catch (Exception ex)
        {
            ReportError(ex, $"Eliminar «{vm.Path}»", vm);
        }
        finally
        {
            vm.EndOperation();
        }
    }

    [RelayCommand]
    private void ShowDetails(TaskItemViewModel? vm)
    {
        vm ??= SelectedTask;
        if (vm is null) return;
        var window = new TaskDetailsWindow(new TaskDetailsViewModel(vm.Path, vm.Origin, vm.IsProtected, vm.IsSystemTask, _scheduler, _history, _log))
        {
            Owner = Application.Current.MainWindow,
        };
        window.Show();
    }

    [RelayCommand]
    private void CopyName(TaskItemViewModel? vm)
    {
        if (vm is not null && ClipboardHelper.TrySetText(vm.Name)) Notifications.Info("Nombre copiado al portapapeles.");
    }

    [RelayCommand]
    private void CopyPath(TaskItemViewModel? vm)
    {
        if (vm is not null && ClipboardHelper.TrySetText(vm.Path)) Notifications.Info("Ruta copiada al portapapeles.");
    }

    [RelayCommand]
    private void CopyResultCode(TaskItemViewModel? vm)
    {
        if (vm is null) return;
        var r = vm.Result;
        if (ClipboardHelper.TrySetText($"{r.HexAndDecimal} - {r.Description}"))
            Notifications.Info($"Código de resultado copiado: {r.Hex}");
    }

    [RelayCommand]
    private async Task ExportXmlAsync(TaskItemViewModel? vm)
    {
        if (vm is null) return;
        string? file = _dialogs.SaveFile(SafeFileName(vm.Name) + ".xml", "Definición de tarea (*.xml)|*.xml", "Exportar XML de la tarea");
        if (file is null) return;
        try
        {
            await ExportXmlToAsync(vm.Path, file);
            Notifications.Success($"XML exportado: {Path.GetFileName(file)}");
        }
        catch (Exception ex)
        {
            ReportError(ex, $"Exportar XML de «{vm.Path}»", vm);
        }
    }

    private async Task ExportXmlToAsync(string taskPath, string file)
    {
        string xml = await _scheduler.GetXmlAsync(taskPath);
        // Mismo formato que la exportación del Programador de tareas (UTF-16 con BOM).
        await File.WriteAllTextAsync(file, xml, Encoding.Unicode);
        _log.Info("Operación", $"XML exportado: {taskPath}");
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var s = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return s.Length == 0 ? "tarea" : s;
    }

    [RelayCommand]
    private void ToggleCustomMark(TaskItemViewModel? vm)
    {
        if (vm is null) return;
        var list = _settings.Current.CustomTaskPaths;
        bool marked = list.RemoveAll(p => p.Equals(vm.Path, StringComparison.OrdinalIgnoreCase)) == 0;
        if (marked) list.Add(vm.Path);
        TrySaveSettings();
        Reclassify(vm);
        UpdateStatistics();
        VisibleCount = TasksView.Count;
        Settings.RaiseCountsChanged();
        _log.Info("Clasificación", $"{(marked ? "Marcada" : "Desmarcada")} como personalizada: {vm.Path}");
        Notifications.Info(marked
            ? $"«{vm.Name}» marcada como personalizada." + (vm.IsSystemTask ? " La protección de tareas del sistema se mantiene." : string.Empty)
            : $"Se ha quitado la marca de personalizada de «{vm.Name}».");
    }

    [RelayCommand]
    private void OpenTaskScheduler() => LaunchTaskScheduler();

    [RelayCommand]
    private void OpenInScheduler(TaskItemViewModel? vm)
    {
        if (vm is null) return;
        bool copied = ClipboardHelper.TrySetText(vm.Path);
        if (LaunchTaskScheduler() && copied)
            Notifications.Info($"Programador de tareas abierto. Ruta copiada al portapapeles: {vm.Path}");
    }

    private bool LaunchTaskScheduler()
    {
        try
        {
            // Mecanismo oficial: consola MMC con el complemento taskschd.msc.
            string msc = Path.Combine(Environment.SystemDirectory, "taskschd.msc");
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory, "mmc.exe"),
                Arguments = $"\"{msc}\"",
                UseShellExecute = true,
            });
            _log.Info("Operación", "Programador de tareas de Windows abierto.");
            return true;
        }
        catch (Exception ex)
        {
            ReportError(ex, "Abrir el Programador de tareas");
            return false;
        }
    }

    // ================================================================== selección y acciones masivas

    [RelayCommand]
    private void SelectAllVisible()
    {
        foreach (var vm in TasksView.Cast<TaskItemViewModel>()) vm.IsChecked = true;
    }

    [RelayCommand]
    private void DeselectAll()
    {
        foreach (var vm in Tasks.Where(t => t.IsChecked)) vm.IsChecked = false;
    }

    [RelayCommand]
    private Task EnableSelectedAsync() => BulkSetEnabledAsync(true);

    [RelayCommand]
    private Task DisableSelectedAsync() => BulkSetEnabledAsync(false);

    private async Task BulkSetEnabledAsync(bool enable)
    {
        var selected = Tasks.Where(t => t.IsChecked).ToList();
        if (selected.Count == 0)
        {
            Notifications.Info("No hay tareas seleccionadas. Marque las casillas de las tareas que desea modificar.");
            return;
        }

        string verb = enable ? "habilitar" : "deshabilitar";
        var already = selected.Where(t => t.Enabled == enable).ToList();
        var pending = selected.Except(already).ToList();
        var protectedOnes = pending.Where(t => t.IsProtected).ToList();
        var actionable = pending.Except(protectedOnes).ToList();
        var systemUnprotected = actionable.Where(t => _protection.RequiresExtraConfirmation(t.Path, t.Author)).ToList();
        var busy = actionable.Where(t => t.IsBusy).ToList();
        actionable = actionable.Except(busy).ToList();

        var nl = Environment.NewLine;
        var sb = new StringBuilder();
        sb.Append($"Resumen de la operación «{(enable ? "Habilitar" : "Deshabilitar")} seleccionadas»:{nl}{nl}");
        sb.Append($"• Tareas seleccionadas: {selected.Count}{nl}");
        sb.Append($"• Se van a {verb}: {actionable.Count}{nl}");
        if (already.Count > 0) sb.Append($"• Ya están {(enable ? "habilitadas" : "deshabilitadas")} (se omitirán): {already.Count}{nl}");
        if (protectedOnes.Count > 0) sb.Append($"• Protegidas del sistema (se omitirán): {protectedOnes.Count}{nl}");
        if (busy.Count > 0) sb.Append($"• Con otra operación en curso (se omitirán): {busy.Count}{nl}");
        if (systemUnprotected.Count > 0) sb.Append($"• Tareas del sistema sin protección: {systemUnprotected.Count}{nl}");
        if (!enable) sb.Append($"{nl}Las instancias en ejecución no se detendrán; desencadenadores y acciones se conservan.{nl}");
        if (actionable.Count > 0)
        {
            sb.Append($"{nl}Tareas:{nl}");
            foreach (var t in actionable.Take(12)) sb.Append($"  – {t.Path}{nl}");
            if (actionable.Count > 12) sb.Append($"  … y {actionable.Count - 12} más{nl}");
        }

        if (actionable.Count == 0)
        {
            _dialogs.ShowInfo("Nada que procesar", sb.ToString());
            return;
        }

        if (!_dialogs.Confirm(new DialogRequest
            {
                Title = enable ? "Habilitar tareas seleccionadas" : "Deshabilitar tareas seleccionadas",
                Message = sb.ToString(),
                PrimaryText = enable ? "Habilitar" : "Deshabilitar",
                Icon = DialogIcon.Question,
            }))
            return;

        if (systemUnprotected.Count > 0 && !_dialogs.Confirm(new DialogRequest
            {
                Title = "Tareas del sistema",
                Message = $"La selección incluye {systemUnprotected.Count} tareas de Microsoft o del sistema y la protección está desactivada.{nl}{nl}" +
                          "Modificarlas puede afectar a la estabilidad, la seguridad o el funcionamiento de Windows. ¿Desea continuar?",
                PrimaryText = "Continuar",
                IsDanger = true,
                Icon = DialogIcon.Warning,
            }))
            return;

        // Se envían todas las seleccionadas: el servicio vuelve a comprobar protección y estado
        // y genera el informe individualizado (procesadas, fallidas y omitidas con motivo).
        var paths = selected.Except(busy).Select(t => t.Path).ToList();
        foreach (var t in actionable) t.BeginOperation(enable);
        BulkOperationReport report;
        try
        {
            report = await _scheduler.SetEnabledBulkAsync(paths, enable);
        }
        catch (Exception ex)
        {
            foreach (var t in actionable) t.EndOperation();
            ReportError(ex, $"{(enable ? "Habilitar" : "Deshabilitar")} tareas seleccionadas");
            return;
        }

        foreach (var t in actionable)
        {
            t.EndOperation();
            t.LastChangeStamp = 0;
        }
        _log.Info("Operación masiva", $"{report.OperationName}: {report.Succeeded} correctas, {report.Failed} con error, {report.Skipped} omitidas.");
        await RefreshCoreAsync(manual: false);

        if (report.Failed > 0 || protectedOnes.Count > 0 || busy.Count > 0)
            _dialogs.ShowBulkReport(report);
        else
            Notifications.Success($"{report.Succeeded} tareas {(enable ? "habilitadas" : "deshabilitadas")} correctamente.");
    }

    // ================================================================== nueva tarea

    [RelayCommand]
    private async Task NewTaskAsync()
    {
        var vm = new NewTaskWizardViewModel(_scheduler, _dialogs, _log);
        var window = new NewTaskWizardWindow(vm) { Owner = Application.Current.MainWindow };
        if (window.ShowDialog() != true || vm.CreatedTask is not { } created) return;

        Notifications.Success(string.Format(Formatting.Spanish, Strings.Notify_Created, created.Name));
        await RefreshCoreAsync(manual: false);

        if (!_byPath.TryGetValue(created.Path, out var item))
        {
            item = CreateItem(created);
            _byPath[created.Path] = item;
            Tasks.Add(item);
            UpdateStatistics();
        }
        if (!TasksView.Contains(item))
        {
            // Se muestra en su categoría para que el usuario la vea seleccionada.
            _suspendFilter = true;
            SelectedCategory = TaskCategory.Custom;
            SelectedStatus = TaskStatusFilter.Any;
            SearchText = string.Empty;
            _suspendFilter = false;
            ApplyFilter();
        }
        CurrentPage = AppPage.Tasks;
        SelectedTask = item;
        ScrollIntoViewRequested?.Invoke(this, item);
    }

    // ================================================================== cierre

    public void SaveState()
    {
        var s = _settings.Current;
        s.Filters = s.RememberFilters
            ? new FilterState { Category = SelectedCategory, Status = SelectedStatus, SearchText = SearchText ?? string.Empty }
            : null;
        s.SidebarCollapsed = IsSidebarCollapsed;
    }

    public void TrySaveSettings()
    {
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            Notifications.Error("No se pudieron guardar las preferencias: " + ErrorTranslator.Translate(ex).Message);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _autoRefresh.Stop();
        _searchDebounce.Stop();
        // Se cancela, pero no se libera: puede haber continuaciones pendientes que consulten el token.
        _shutdown.Cancel();
    }
}
