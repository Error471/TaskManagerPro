namespace TaskManagerPro.Core.Models;

/// <summary>
/// Preferencias de la aplicación persistidas en %LOCALAPPDATA%\TaskManagerPro\settings.json.
/// Nunca contiene contraseñas ni credenciales.
/// </summary>
public sealed class AppSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    // Apariencia
    public ThemePreference Theme { get; set; } = ThemePreference.System;
    /// <summary>Escala del texto (1.0 = 100 %).</summary>
    public double FontScale { get; set; } = 1.0;
    public ListDensity Density { get; set; } = ListDensity.Normal;
    public bool ShowStatistics { get; set; } = true;
    public bool ShowSidebar { get; set; } = true;
    public bool SidebarCollapsed { get; set; }

    // Actualización
    /// <summary>Intervalo de refresco automático en segundos; 0 = desactivado.</summary>
    public int AutoRefreshSeconds { get; set; } = 30;
    public bool ShowLastUpdate { get; set; } = true;

    // Tareas
    public TaskCategory DefaultCategory { get; set; } = TaskCategory.Custom;
    public bool ShowHiddenTasks { get; set; } = true;
    public bool SystemProtectionEnabled { get; set; } = true;
    public bool ConfirmSensitiveOperations { get; set; } = true;
    public List<ClassificationRule> ClassificationRules { get; set; } = [];
    /// <summary>Rutas de tareas marcadas manualmente como personalizadas.</summary>
    public List<string> CustomTaskPaths { get; set; } = [];

    // General
    public bool RememberWindow { get; set; } = true;
    public bool RememberFilters { get; set; } = true;
    public bool RememberSort { get; set; } = true;
    public bool RememberColumns { get; set; } = true;

    public WindowPlacement? Window { get; set; }
    public FilterState? Filters { get; set; }
    public List<SortState> Sort { get; set; } = [];
    public List<ColumnState> Columns { get; set; } = [];

    /// <summary>true si el usuario ya ha abierto la aplicación alguna vez.</summary>
    public bool FirstRunCompleted { get; set; }
}

public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class FilterState
{
    public TaskCategory Category { get; set; } = TaskCategory.Custom;
    public TaskStatusFilter Status { get; set; } = TaskStatusFilter.Any;
    public string SearchText { get; set; } = string.Empty;
}

public sealed class SortState
{
    public string Column { get; set; } = string.Empty;
    public bool Descending { get; set; }
}

public sealed class ColumnState
{
    public string Key { get; set; } = string.Empty;
    public bool Visible { get; set; } = true;
    public double Width { get; set; }
    public int DisplayIndex { get; set; } = -1;
}

/// <summary>Regla de clasificación configurable por el usuario.</summary>
public sealed class ClassificationRule
{
    public bool Enabled { get; set; } = true;
    public RuleField Field { get; set; } = RuleField.Path;
    /// <summary>Patrón con comodines (* y ?), insensible a mayúsculas.</summary>
    public string Pattern { get; set; } = string.Empty;
    public TaskOrigin Origin { get; set; } = TaskOrigin.Custom;
}
