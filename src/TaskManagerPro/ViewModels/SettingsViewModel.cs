using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Resources;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Services;

namespace TaskManagerPro.ViewModels;

/// <summary>Pantalla de configuración. Los cambios se aplican y se guardan inmediatamente.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settings;
    private readonly ThemeService _theme;
    private readonly IDialogService _dialogs;
    private readonly NotificationService _notify;
    private readonly ILogService _log;
    private bool _loading;

    public SettingsViewModel(ISettingsService settings, ThemeService theme, IDialogService dialogs, NotificationService notify, ILogService log)
    {
        _settings = settings;
        _theme = theme;
        _dialogs = dialogs;
        _notify = notify;
        _log = log;
        LoadRules();
    }

    private AppSettings S => _settings.Current;

    public IReadOnlyList<Option<int>> RefreshOptions { get; } =
    [
        new(0, "Desactivado"), new(5, "Cada 5 segundos"), new(10, "Cada 10 segundos"),
        new(30, "Cada 30 segundos"), new(60, "Cada minuto"), new(300, "Cada 5 minutos"),
    ];

    public IReadOnlyList<Option<ListDensity>> DensityOptions { get; } =
    [
        new(ListDensity.Compact, "Compacta"), new(ListDensity.Normal, "Normal"), new(ListDensity.Comfortable, "Amplia"),
    ];

    public IReadOnlyList<Option<TaskCategory>> CategoryOptions { get; } =
    [
        new(TaskCategory.Custom, Strings.Category_Custom), new(TaskCategory.All, Strings.Category_All),
        new(TaskCategory.Microsoft, Strings.Category_Microsoft), new(TaskCategory.ThirdParty, Strings.Category_ThirdParty),
        new(TaskCategory.Unclassified, Strings.Category_Unclassified), new(TaskCategory.Hidden, Strings.Category_Hidden),
    ];

    public IReadOnlyList<Option<RuleField>> RuleFieldOptions { get; } =
    [
        new(RuleField.Path, "Ruta completa"), new(RuleField.Folder, "Carpeta"), new(RuleField.Name, "Nombre"),
        new(RuleField.Author, "Autor"), new(RuleField.Action, "Programa ejecutado"),
    ];

    public IReadOnlyList<Option<TaskOrigin>> OriginOptions { get; } =
    [
        new(TaskOrigin.Custom, Strings.Origin_Custom), new(TaskOrigin.ThirdParty, Strings.Origin_ThirdParty),
        new(TaskOrigin.Microsoft, Strings.Origin_Microsoft), new(TaskOrigin.Unknown, Strings.Origin_Unknown),
    ];

    public string SettingsPath => _settings.SettingsFilePath;
    public string LogsPath => _log.LogDirectory;

    private void Commit()
    {
        if (_loading) return;
        try
        {
            _settings.Save();
        }
        catch (Exception ex)
        {
            _notify.Error("No se pudieron guardar las preferencias: " + ErrorTranslator.Translate(ex).Message);
        }
        _settings.NotifyChanged();
    }

    // ------------------------------------------------------------ Apariencia

    public ThemePreference Theme
    {
        get => S.Theme;
        set
        {
            if (S.Theme == value) return;
            S.Theme = value;
            _theme.Apply(value);
            OnPropertyChanged();
            Commit();
        }
    }

    public double FontScale
    {
        get => S.FontScale;
        set
        {
            value = Math.Round(Math.Clamp(value, 0.9, 1.3), 2);
            if (Math.Abs(S.FontScale - value) < 0.001) return;
            S.FontScale = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(FontScaleText));
            Commit();
        }
    }

    public string FontScaleText => $"{S.FontScale * 100:F0} %";

    public ListDensity Density
    {
        get => S.Density;
        set { if (S.Density != value) { S.Density = value; OnPropertyChanged(); Commit(); } }
    }

    public bool ShowStatistics
    {
        get => S.ShowStatistics;
        set { if (S.ShowStatistics != value) { S.ShowStatistics = value; OnPropertyChanged(); Commit(); } }
    }

    public bool ShowSidebar
    {
        get => S.ShowSidebar;
        set { if (S.ShowSidebar != value) { S.ShowSidebar = value; OnPropertyChanged(); Commit(); } }
    }

    // ------------------------------------------------------------ Actualización

    public int AutoRefreshSeconds
    {
        get => S.AutoRefreshSeconds;
        set { if (S.AutoRefreshSeconds != value) { S.AutoRefreshSeconds = value; OnPropertyChanged(); OnPropertyChanged(nameof(AutoRefreshEnabled)); Commit(); } }
    }

    public bool AutoRefreshEnabled
    {
        get => S.AutoRefreshSeconds > 0;
        set
        {
            if (value == AutoRefreshEnabled) return;
            AutoRefreshSeconds = value ? 30 : 0;
        }
    }

    public bool ShowLastUpdate
    {
        get => S.ShowLastUpdate;
        set { if (S.ShowLastUpdate != value) { S.ShowLastUpdate = value; OnPropertyChanged(); Commit(); } }
    }

    // ------------------------------------------------------------ Tareas

    public TaskCategory DefaultCategory
    {
        get => S.DefaultCategory;
        set { if (S.DefaultCategory != value) { S.DefaultCategory = value; OnPropertyChanged(); Commit(); } }
    }

    public bool ShowHiddenTasks
    {
        get => S.ShowHiddenTasks;
        set { if (S.ShowHiddenTasks != value) { S.ShowHiddenTasks = value; OnPropertyChanged(); Commit(); } }
    }

    public bool ConfirmSensitiveOperations
    {
        get => S.ConfirmSensitiveOperations;
        set { if (S.ConfirmSensitiveOperations != value) { S.ConfirmSensitiveOperations = value; OnPropertyChanged(); Commit(); } }
    }

    public bool SystemProtectionEnabled
    {
        get => S.SystemProtectionEnabled;
        set
        {
            if (S.SystemProtectionEnabled == value) return;
            if (!value && !_dialogs.Confirm(new DialogRequest
                {
                    Title = "Desactivar la protección de tareas del sistema",
                    Message =
                        "Si desactiva la protección, podrá habilitar, deshabilitar, ejecutar, detener y eliminar tareas de Microsoft y de Windows.\n\n" +
                        "Modificar tareas del sistema puede provocar problemas de estabilidad, seguridad y funcionamiento de Windows " +
                        "(actualizaciones, mantenimiento, copias de seguridad, Defender, etc.).\n\n" +
                        "Cada operación sobre una tarea del sistema seguirá requiriendo una confirmación adicional. " +
                        "Los permisos propios de cada tarea se seguirán respetando.",
                    PrimaryText = "Desactivar protección",
                    IsDanger = true,
                    Icon = DialogIcon.Warning,
                }))
            {
                // Se restaura el interruptor.
                OnPropertyChanged();
                return;
            }
            S.SystemProtectionEnabled = value;
            _log.Warn("Configuración", value ? "Protección de tareas del sistema activada." : "Protección de tareas del sistema DESACTIVADA por el usuario.");
            OnPropertyChanged();
            Commit();
        }
    }

    public int CustomMarkedCount => S.CustomTaskPaths.Count;

    /// <summary>Notifica cambios en contadores derivados de la configuración (p. ej., tras marcar una tarea).</summary>
    public void RaiseCountsChanged() => OnPropertyChanged(nameof(CustomMarkedCount));

    [RelayCommand]
    private void ClearCustomMarks()
    {
        if (S.CustomTaskPaths.Count == 0) return;
        if (!_dialogs.Confirm("Quitar marcas", $"Se quitará la marca de personalizada de {S.CustomTaskPaths.Count} tareas. Las tareas no se modifican en Windows.", "Quitar marcas"))
            return;
        S.CustomTaskPaths.Clear();
        OnPropertyChanged(nameof(CustomMarkedCount));
        Commit();
    }

    // ------------------------------------------------------------ Reglas de clasificación

    public ObservableCollection<RuleViewModel> Rules { get; } = [];

    private void LoadRules()
    {
        foreach (var r in Rules) r.Changed -= OnRuleChanged;
        Rules.Clear();
        foreach (var r in S.ClassificationRules)
        {
            var vm = new RuleViewModel(r);
            vm.Changed += OnRuleChanged;
            Rules.Add(vm);
        }
    }

    private void OnRuleChanged(object? sender, EventArgs e) => Commit();

    [RelayCommand]
    private void AddRule()
    {
        var rule = new ClassificationRule { Field = RuleField.Folder, Pattern = "\\MisTareas*", Origin = TaskOrigin.Custom };
        S.ClassificationRules.Add(rule);
        var vm = new RuleViewModel(rule);
        vm.Changed += OnRuleChanged;
        Rules.Add(vm);
        Commit();
    }

    [RelayCommand]
    private void RemoveRule(RuleViewModel? vm)
    {
        if (vm is null) return;
        vm.Changed -= OnRuleChanged;
        Rules.Remove(vm);
        S.ClassificationRules.Remove(vm.Model);
        Commit();
    }

    // ------------------------------------------------------------ General

    public bool RememberWindow
    {
        get => S.RememberWindow;
        set { if (S.RememberWindow != value) { S.RememberWindow = value; OnPropertyChanged(); Commit(); } }
    }

    public bool RememberFilters
    {
        get => S.RememberFilters;
        set { if (S.RememberFilters != value) { S.RememberFilters = value; OnPropertyChanged(); Commit(); } }
    }

    public bool RememberSort
    {
        get => S.RememberSort;
        set { if (S.RememberSort != value) { S.RememberSort = value; OnPropertyChanged(); Commit(); } }
    }

    public bool RememberColumns
    {
        get => S.RememberColumns;
        set { if (S.RememberColumns != value) { S.RememberColumns = value; OnPropertyChanged(); Commit(); } }
    }

    /// <summary>Se produce tras restablecer las preferencias (la vista restaura columnas y ventana).</summary>
    public event EventHandler? PreferencesReset;

    [RelayCommand]
    private void ResetPreferences()
    {
        if (!_dialogs.Confirm("Restablecer preferencias",
                "Se restablecerán todas las preferencias a sus valores predeterminados: tema, columnas, filtros, reglas de clasificación, " +
                "tareas marcadas como personalizadas y opciones de seguridad (la protección del sistema volverá a activarse).\n\n" +
                "Las tareas programadas de Windows no se modifican.", "Restablecer", danger: true))
            return;

        _loading = true;
        try
        {
            _settings.Reset();
        }
        catch (Exception ex)
        {
            _notify.Error("No se pudieron restablecer las preferencias: " + ErrorTranslator.Translate(ex).Message);
        }
        finally
        {
            _loading = false;
        }
        _theme.Apply(S.Theme);
        LoadRules();
        OnPropertyChanged(string.Empty);
        PreferencesReset?.Invoke(this, EventArgs.Empty);
        _log.Info("Configuración", "Preferencias restablecidas a los valores predeterminados.");
        _notify.Success("Preferencias restablecidas.");
    }

    [RelayCommand]
    private void OpenSettingsFolder() => OpenFolder(_settings.SettingsDirectory);

    [RelayCommand]
    private void OpenLogsFolder() => OpenFolder(_log.LogDirectory);

    private void OpenFolder(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true, Verb = "open" });
        }
        catch (Exception ex)
        {
            _notify.Error("No se pudo abrir la carpeta: " + ErrorTranslator.Translate(ex).Message);
        }
    }
}

public sealed partial class RuleViewModel(ClassificationRule model) : ObservableObject
{
    public ClassificationRule Model { get; } = model;

    public event EventHandler? Changed;

    public bool Enabled
    {
        get => Model.Enabled;
        set { if (Model.Enabled != value) { Model.Enabled = value; OnPropertyChanged(); Changed?.Invoke(this, EventArgs.Empty); } }
    }

    public RuleField Field
    {
        get => Model.Field;
        set { if (Model.Field != value) { Model.Field = value; OnPropertyChanged(); Changed?.Invoke(this, EventArgs.Empty); } }
    }

    public string Pattern
    {
        get => Model.Pattern;
        set { if (Model.Pattern != value) { Model.Pattern = value ?? string.Empty; OnPropertyChanged(); Changed?.Invoke(this, EventArgs.Empty); } }
    }

    public TaskOrigin Origin
    {
        get => Model.Origin;
        set { if (Model.Origin != value) { Model.Origin = value; OnPropertyChanged(); Changed?.Invoke(this, EventArgs.Empty); } }
    }
}
