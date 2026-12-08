using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>Criterios combinables de filtrado del listado.</summary>
public sealed record TaskFilterCriteria(
    TaskCategory Category,
    TaskStatusFilter Status,
    string SearchText,
    bool ShowHidden)
{
    public static readonly TaskFilterCriteria Default = new(TaskCategory.All, TaskStatusFilter.Any, string.Empty, true);
}

/// <summary>
/// Lógica de búsqueda y filtrado pura (sin COM): opera sobre las instantáneas ya cargadas,
/// por lo que cada pulsación de teclado no genera consultas al Programador de tareas.
/// </summary>
public static class TaskFilter
{
    public static string[] Tokenize(string? search) =>
        string.IsNullOrWhiteSpace(search)
            ? []
            : search.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public static bool Matches(ScheduledTaskInfo task, TaskOrigin origin, TaskFilterCriteria c, string[]? tokens = null)
    {
        if (!MatchesCategory(task, origin, c)) return false;
        if (!MatchesStatus(task, c.Status)) return false;
        tokens ??= Tokenize(c.SearchText);
        return tokens.Length == 0 || tokens.All(t => MatchesText(task, t));
    }

    public static bool MatchesCategory(ScheduledTaskInfo task, TaskOrigin origin, TaskFilterCriteria c)
    {
        if (c.Category == TaskCategory.Hidden) return task.Hidden;
        if (task.Hidden && !c.ShowHidden) return false;
        return c.Category switch
        {
            TaskCategory.All => true,
            TaskCategory.Custom => origin == TaskOrigin.Custom,
            TaskCategory.Microsoft => origin == TaskOrigin.Microsoft,
            TaskCategory.ThirdParty => origin == TaskOrigin.ThirdParty,
            TaskCategory.Unclassified => origin == TaskOrigin.Unknown,
            _ => true,
        };
    }

    public static bool MatchesStatus(ScheduledTaskInfo task, TaskStatusFilter status) => status switch
    {
        TaskStatusFilter.Any => true,
        TaskStatusFilter.Enabled => task.Enabled,
        TaskStatusFilter.Disabled => !task.Enabled,
        TaskStatusFilter.Running => task.State == TaskRunState.Running,
        TaskStatusFilter.Ready => task.State == TaskRunState.Ready,
        TaskStatusFilter.Queued => task.State == TaskRunState.Queued,
        TaskStatusFilter.WithErrors => !task.NeverRun && ResultCodeInterpreter.IsProblem(task.LastTaskResult),
        TaskStatusFilter.NeverRun => task.NeverRun,
        _ => true,
    };

    /// <summary>Búsqueda insensible a mayúsculas por nombre, descripción, autor, ruta, programa y argumentos.</summary>
    public static bool MatchesText(ScheduledTaskInfo task, string token)
    {
        const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
        if (task.Name.Contains(token, cmp)) return true;
        if (task.Path.Contains(token, cmp)) return true;
        if (task.Description.Contains(token, cmp)) return true;
        if (task.Author.Contains(token, cmp)) return true;
        foreach (var a in task.Actions)
        {
            if (a.Path.Contains(token, cmp) || a.Arguments.Contains(token, cmp) || a.WorkingDirectory.Contains(token, cmp))
                return true;
        }
        return false;
    }
}
