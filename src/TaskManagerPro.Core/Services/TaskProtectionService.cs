using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>Excepción lanzada cuando se intenta modificar una tarea protegida.</summary>
public sealed class TaskProtectedException(string path, TaskOperation operation)
    : InvalidOperationException($"La tarea «{path}» pertenece a Microsoft o al sistema y está protegida. Operación bloqueada: {operation}.")
{
    public string TaskPath { get; } = path;
    public TaskOperation Operation { get; } = operation;
}

/// <summary>
/// Política de protección de tareas del sistema. Se aplica en la capa de servicios
/// (<see cref="TaskSchedulerService"/>) con los datos reales leídos de Windows en el momento
/// de la operación, no solo en la interfaz. Es independiente de la clasificación visual:
/// marcar una tarea como personalizada no elimina su protección.
/// </summary>
public sealed class TaskProtectionService(ISettingsService settings)
{
    private static readonly string[] SystemRootNames =
    [
        "CreateExplorerShellUnelevatedTask",
    ];

    /// <summary>
    /// Determina si una tarea pertenece a Microsoft o al sistema usando únicamente datos
    /// de la propia tarea (ruta y autor), nunca preferencias del usuario.
    /// </summary>
    public static bool IsSystemTask(string path, string? author)
    {
        if (path.StartsWith("\\Microsoft\\", StringComparison.OrdinalIgnoreCase)) return true;

        string name = path[(path.LastIndexOf('\\') + 1)..];
        if (name.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.StartsWith("OneDrive ", StringComparison.OrdinalIgnoreCase)) return true;
        if (SystemRootNames.Any(n => n.Equals(name, StringComparison.OrdinalIgnoreCase))) return true;

        if (!string.IsNullOrWhiteSpace(author))
        {
            if (author.StartsWith("$(@%SystemRoot%", StringComparison.OrdinalIgnoreCase)) return true;
            if (author.StartsWith("$(@%windir%", StringComparison.OrdinalIgnoreCase)) return true;
            if (author.Contains("Microsoft", StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    public bool ProtectionEnabled => settings.Current.SystemProtectionEnabled;

    /// <summary>true si la tarea está protegida con la configuración actual.</summary>
    public bool IsProtected(string path, string? author) => ProtectionEnabled && IsSystemTask(path, author);

    /// <summary>true si la operación requiere una confirmación adicional (tarea del sistema sin protección).</summary>
    public bool RequiresExtraConfirmation(string path, string? author) => !ProtectionEnabled && IsSystemTask(path, author);

    /// <summary>Lanza <see cref="TaskProtectedException"/> si la operación no está permitida.</summary>
    public void EnsureAllowed(string path, string? author, TaskOperation operation)
    {
        if (IsProtected(path, author))
            throw new TaskProtectedException(path, operation);
    }
}
