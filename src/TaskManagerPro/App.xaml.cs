using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using TaskManagerPro.Core.Services;
using TaskManagerPro.Services;
using TaskManagerPro.ViewModels;
using TaskManagerPro.Views;

namespace TaskManagerPro;

/// <summary>
/// Punto de composición de la aplicación: crea los servicios, aplica la cultura y el tema y
/// registra los manejadores globales de excepciones para que un error inesperado nunca cierre
/// la aplicación sin informar.
/// </summary>
public partial class App : Application
{
    private ILogService? _log;
    private ITaskSchedulerService? _scheduler;
    private IDialogService? _dialogs;
    private int _reportingError;

    protected override void OnStartup(StartupEventArgs e)
    {
        var culture = CultureInfo.GetCultureInfo("es-ES");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));

        base.OnStartup(e);

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        try
        {
            ILogService log = new LoggingService();
            _log = log;
            log.Info("Aplicación", $"Inicio de {AppInfo.ProductName} {AppInfo.Version} ({AppInfo.RuntimeDescription}).");

            var settings = new SettingsService(log: log);
            var protection = new TaskProtectionService(settings);
            var classifier = new TaskClassificationService(settings);
            var scheduler = new TaskSchedulerService(protection, log);
            _scheduler = scheduler;
            var history = new TaskHistoryService();
            var notifications = new NotificationService();
            var dialogs = new DialogService();
            _dialogs = dialogs;
            var theme = new ThemeService(log);
            theme.Apply(settings.Current.Theme);

            log.Info("Aplicación", scheduler.IsElevated
                ? "Ejecutándose con privilegios de administrador."
                : "Ejecutándose sin privilegios de administrador.");

            var vm = new MainViewModel(scheduler, classifier, protection, settings, log, dialogs, notifications, theme, history);
            var window = new MainWindow(vm, settings, theme, log);
            MainWindow = window;
            window.Show();

            if (!string.IsNullOrEmpty(settings.LoadWarning))
                notifications.Warning(settings.LoadWarning);
            if (!scheduler.IsElevated)
                notifications.Warning("La aplicación no se ejecuta como administrador. Podrá consultar tareas, pero muchas operaciones requerirán permisos elevados.");
        }
        catch (Exception ex)
        {
            _log?.Error("Aplicación", "Error fatal durante el inicio.", ex);
            MessageBox.Show(
                "No se pudo iniciar Task Manager Pro.\n\n" + ex.Message,
                AppInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            _scheduler?.Dispose();
            _log?.Info("Aplicación", $"Cierre de la aplicación (código {e.ApplicationExitCode}).");
        }
        catch
        {
            // El cierre nunca debe fallar por un error de limpieza.
        }
        base.OnExit(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        _log?.Error("Excepción no controlada", "Error inesperado en la interfaz.", e.Exception);
        ReportError(e.Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        e.SetObserved();
        _log?.Error("Excepción no controlada", "Error inesperado en una tarea en segundo plano.", e.Exception);
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        _log?.Error("Excepción no controlada", e.IsTerminating
            ? "Error fatal: la aplicación debe cerrarse."
            : "Error inesperado.", e.ExceptionObject as Exception);
    }

    private void ReportError(Exception ex)
    {
        // Evita cascadas de diálogos si el propio diálogo provoca otro error.
        if (Interlocked.Exchange(ref _reportingError, 1) == 1) return;
        try
        {
            var error = ErrorTranslator.Translate(ex, "Se produjo un error inesperado");
            if (_dialogs is not null && MainWindow is { IsLoaded: true })
                _dialogs.ShowError(error);
            else
                MessageBox.Show(error.Message, AppInfo.ProductName, MessageBoxButton.OK, MessageBoxImage.Error);
        }
        catch (Exception inner)
        {
            _log?.Error("Excepción no controlada", "No se pudo mostrar el diálogo de error.", inner);
        }
        finally
        {
            Interlocked.Exchange(ref _reportingError, 0);
        }
    }
}
