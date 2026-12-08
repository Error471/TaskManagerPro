namespace TaskManagerPro.Core.Services;

public sealed class TaskNotFoundException(string path)
    : InvalidOperationException($"La tarea «{path}» no existe o ha sido eliminada.")
{
    public string TaskPath { get; } = path;
}

public sealed class TaskAlreadyExistsException(string path)
    : InvalidOperationException($"Ya existe una tarea con la ruta «{path}».")
{
    public string TaskPath { get; } = path;
}

public sealed class SchedulerUnavailableException(string message, Exception? inner = null)
    : InvalidOperationException(message, inner);

public sealed class TaskVerificationException(string message) : InvalidOperationException(message);
