using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

/// <summary>Utilidades para construir datos de prueba (sin tocar el Programador de tareas).</summary>
internal static class TestData
{
    public static ScheduledTaskInfo Task(
        string path,
        string author = "",
        string description = "",
        string source = "",
        bool enabled = true,
        bool hidden = false,
        TaskRunState state = TaskRunState.Ready,
        int lastResult = 0,
        DateTime? lastRun = null,
        params TaskActionInfo[] actions) => new()
    {
        Path = path,
        Name = path[(path.LastIndexOf('\\') + 1)..],
        Folder = ScheduledTaskInfo.GetFolder(path),
        Author = author,
        Description = description,
        Source = source,
        Enabled = enabled,
        Hidden = hidden,
        State = state,
        LastTaskResult = lastResult,
        LastRunTime = lastRun,
        Actions = actions,
    };

    public static TaskActionInfo Exec(string program, string args = "", string workDir = "") =>
        new("Exec", program, args, workDir);
}

/// <summary>Servicio de configuración en memoria para pruebas.</summary>
internal sealed class InMemorySettings : ISettingsService
{
    public AppSettings Current { get; set; } = new();
    public string SettingsDirectory => Path.GetTempPath();
    public string SettingsFilePath => Path.Combine(SettingsDirectory, "inmemory.json");
    public string? LoadWarning => null;
    public int SaveCount { get; private set; }
    public void Save() => SaveCount++;
    public void Reset() => Current = new AppSettings();
    public event EventHandler? Changed;
    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);
}

/// <summary>Directorio temporal propio de una prueba que se elimina al terminar.</summary>
internal sealed class TempDir : IDisposable
{
    public TempDir()
    {
        Path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "TaskManagerPro.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path);
    }

    public string Path { get; }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Path, recursive: true);
        }
        catch (IOException)
        {
            // Limpieza de mejor esfuerzo.
        }
    }
}
