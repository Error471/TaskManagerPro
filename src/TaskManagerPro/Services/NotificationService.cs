using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using TaskManagerPro.Helpers;

namespace TaskManagerPro.Services;

public enum ToastKind
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed partial class ToastItem : ObservableObject
{
    public required string Message { get; init; }
    public ToastKind Kind { get; init; }
    public string KindKey => Kind.ToString();
    public DateTime Created { get; } = DateTime.Now;

    /// <summary>El aviso se está cerrando: la vista reproduce la salida antes de retirarlo.</summary>
    [ObservableProperty]
    private bool _isLeaving;
}

/// <summary>
/// Notificaciones discretas dentro de la aplicación (esquina inferior derecha). No abusa de
/// ventanas modales y evita duplicados mientras un mismo mensaje sigue visible. Al cerrarse, cada aviso
/// reproduce una salida breve (<see cref="Motion.LeaveMilliseconds"/>) antes de retirarse de la lista.
/// </summary>
public sealed class NotificationService
{
    private const int MaxVisible = 4;

    public ObservableCollection<ToastItem> Items { get; } = [];

    public IRelayCommand<ToastItem> DismissCommand { get; }

    public NotificationService()
    {
        DismissCommand = new RelayCommand<ToastItem>(t => { if (t is not null) Dismiss(t); });
    }

    public void Show(string message, ToastKind kind = ToastKind.Info, double seconds = 4)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null) return;
        if (!dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(() => Show(message, kind, seconds));
            return;
        }

        if (Items.Any(i => i.Message == message && i.Kind == kind && !i.IsLeaving)) return;

        var item = new ToastItem { Message = message, Kind = kind };
        Items.Add(item);
        while (Items.Count > MaxVisible) Items.RemoveAt(0);

        if (kind == ToastKind.Error) seconds = Math.Max(seconds, 7);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Dismiss(item);
        };
        timer.Start();
    }

    private void Dismiss(ToastItem item)
    {
        if (item.IsLeaving || !Items.Contains(item)) return;
        item.IsLeaving = true;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Motion.LeaveMilliseconds + 20) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Items.Remove(item);
        };
        timer.Start();
    }

    public void Success(string message) => Show(message, ToastKind.Success);
    public void Info(string message) => Show(message, ToastKind.Info);
    public void Warning(string message) => Show(message, ToastKind.Warning, 6);
    public void Error(string message) => Show(message, ToastKind.Error, 8);
}
