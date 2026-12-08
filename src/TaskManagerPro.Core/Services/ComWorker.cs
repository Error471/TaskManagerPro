using System.Collections.Concurrent;

namespace TaskManagerPro.Core.Services;

/// <summary>
/// Hilo dedicado (MTA) que posee en exclusiva los objetos COM del Programador de tareas.
/// Todas las operaciones se serializan en él: los objetos COM nunca se comparten entre hilos
/// y dos operaciones incompatibles (p. ej. refresco y deshabilitación) no se solapan.
/// </summary>
public sealed class ComWorker : IDisposable
{
    private readonly BlockingCollection<Action> _queue = new();
    private readonly Thread _thread;
    private volatile bool _disposed;

    public ComWorker(string name)
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = name };
        _thread.SetApartmentState(ApartmentState.MTA);
        _thread.Start();
    }

    public bool IsCurrentThread => Thread.CurrentThread == _thread;

    private void Loop()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            try
            {
                work();
            }
            catch
            {
                // Cada elemento gestiona y propaga sus excepciones mediante su TaskCompletionSource.
            }
        }
    }

    public Task<T> InvokeAsync<T>(Func<T> func, CancellationToken ct = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (ct.IsCancellationRequested)
        {
            tcs.SetCanceled(ct);
            return tcs.Task;
        }

        _queue.Add(() =>
        {
            if (ct.IsCancellationRequested)
            {
                tcs.TrySetCanceled(ct);
                return;
            }
            try
            {
                tcs.TrySetResult(func());
            }
            catch (OperationCanceledException oce)
            {
                tcs.TrySetCanceled(oce.CancellationToken);
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    public Task InvokeAsync(Action action, CancellationToken ct = default) =>
        InvokeAsync(() => { action(); return true; }, ct);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _queue.CompleteAdding();
        // No se libera la cola: si el hilo sigue terminando un trabajo, la consumirá hasta vaciarla.
        _thread.Join(TimeSpan.FromSeconds(3));
    }
}
