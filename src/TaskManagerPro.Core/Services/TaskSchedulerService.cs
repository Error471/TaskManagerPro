using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.TaskScheduler;
using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using SchedTask = Microsoft.Win32.TaskScheduler.Task;
using TaskSnapshot = TaskManagerPro.Core.Models.TaskSnapshot;
using Task = System.Threading.Tasks.Task;

namespace TaskManagerPro.Core.Services;

public interface ITaskSchedulerService : IDisposable
{
    bool IsElevated { get; }
    Task<TaskSnapshot> GetSnapshotAsync(CancellationToken ct = default);
    Task<ScheduledTaskInfo?> GetTaskAsync(string path, CancellationToken ct = default);
    Task<TaskDetails> GetDetailsAsync(string path, CancellationToken ct = default);
    Task<string> GetXmlAsync(string path);
    Task<int> GetRunningInstanceCountAsync(string path);
    Task<IReadOnlyList<string>> GetFoldersAsync();
    Task<bool> TaskExistsAsync(string path);
    Task<ScheduledTaskInfo> SetEnabledAsync(string path, bool enabled);
    Task<RunRequestResult> RunAsync(string path);
    Task<ScheduledTaskInfo?> StopAsync(string path);
    Task DeleteAsync(string path, bool stopRunningInstances);
    Task<ScheduledTaskInfo> CreateTaskAsync(NewTaskRequest request, string? password, bool allowOverwrite);
    Task<BulkOperationReport> SetEnabledBulkAsync(IReadOnlyList<string> paths, bool enabled, IProgress<int>? progress = null);
    Task<bool> DeleteFolderIfEmptyAsync(string folderPath);
}

/// <summary>
/// Integración con el Programador de tareas de Windows mediante la API Task Scheduler 2.0
/// (envoltorio administrado Microsoft.Win32.TaskScheduler). El Programador es siempre la fuente
/// de verdad: no se guarda ninguna copia de las tareas. Todos los objetos COM viven y mueren en
/// el hilo de <see cref="ComWorker"/>; hacia fuera solo salen modelos inmutables.
/// La política de protección se comprueba aquí, con los datos reales de la tarea.
/// </summary>
public sealed class TaskSchedulerService : ITaskSchedulerService
{
    private readonly ComWorker _worker = new("TaskScheduler COM");
    private readonly TaskProtectionService _protection;
    private readonly ILogService _log;
    private TaskService? _ts;

    // Caché de metadatos analizados por ruta, invalidada por el hash del XML.
    private readonly Dictionary<string, (int Hash, TaskXmlParser.Summary Summary)> _summaryCache = new(StringComparer.OrdinalIgnoreCase);

    public TaskSchedulerService(TaskProtectionService protection, ILogService log)
    {
        _protection = protection;
        _log = log;
        using var id = WindowsIdentity.GetCurrent();
        IsElevated = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool IsElevated { get; }

    // ------------------------------------------------------------------ conexión

    private TaskService Service
    {
        get
        {
            Debug.Assert(_worker.IsCurrentThread);
            if (_ts is null)
            {
                try
                {
                    _ts = new TaskService { AllowReadOnlyTasks = true };
                }
                catch (Exception ex)
                {
                    throw new SchedulerUnavailableException(
                        "No se pudo conectar con el servicio Programador de tareas de Windows. Compruebe que el servicio «Programador de tareas» está en ejecución.", ex);
                }
            }
            return _ts;
        }
    }

    private static bool IsDisconnected(Exception ex) =>
        ex is COMException or InvalidComObjectException &&
        (uint)ex.HResult is 0x800706BA or 0x800706BE or 0x80010108 or 0x800706BF or 0x80041315;

    /// <summary>Ejecuta en el hilo COM, reconectando una vez si el servicio se reinició.</summary>
    private Task<T> Run<T>(Func<TaskService, T> func, CancellationToken ct = default) =>
        _worker.InvokeAsync(() =>
        {
            try
            {
                return func(Service);
            }
            catch (Exception ex) when (IsDisconnected(ex))
            {
                _log.Warn("Programador", "Conexión con el Programador de tareas perdida; reconectando.", ex);
                ResetConnection();
                try
                {
                    return func(Service);
                }
                catch (Exception ex2) when (IsDisconnected(ex2))
                {
                    ResetConnection();
                    throw new SchedulerUnavailableException(
                        "El servicio Programador de tareas no está disponible en este momento.", ex2);
                }
            }
        }, ct);

    private void ResetConnection()
    {
        try { _ts?.Dispose(); } catch { /* conexión ya rota */ }
        _ts = null;
    }

    // ------------------------------------------------------------------ lectura

    public Task<TaskSnapshot> GetSnapshotAsync(CancellationToken ct = default) => Run(ts =>
    {
        var sw = Stopwatch.StartNew();
        var tasks = new List<ScheduledTaskInfo>(512);
        var issues = new List<AccessIssue>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        using (var root = ts.RootFolder)
            EnumerateFolder(root, "\\", tasks, issues, seen, ct);

        // Purga de la caché de tareas que ya no existen.
        foreach (var key in _summaryCache.Keys.Where(k => !seen.Contains(k)).ToList())
            _summaryCache.Remove(key);

        return new TaskSnapshot { Tasks = tasks, Issues = issues, Timestamp = DateTime.Now, Duration = sw.Elapsed };
    }, ct);

    private void EnumerateFolder(TaskFolder folder, string folderPath, List<ScheduledTaskInfo> tasks,
        List<AccessIssue> issues, HashSet<string> seen, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        try
        {
            using var collection = folder.GetTasks();
            foreach (SchedTask t in collection)
            {
                ct.ThrowIfCancellationRequested();
                using (t)
                {
                    string path = string.Empty;
                    try
                    {
                        path = t.Path;
                        tasks.Add(ReadInfo(t));
                        seen.Add(path);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        issues.Add(new AccessIssue(path.Length > 0 ? path : folderPath, ErrorTranslator.Translate(ex).Message, false));
                    }
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            issues.Add(new AccessIssue(folderPath, ErrorTranslator.Translate(ex).Message, true));
        }

        List<TaskFolder> subFolders;
        try
        {
            subFolders = folder.SubFolders.ToList();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            issues.Add(new AccessIssue(folderPath, "No se pudieron enumerar las subcarpetas: " + ErrorTranslator.Translate(ex).Message, true));
            return;
        }

        foreach (var sub in subFolders)
        {
            using (sub)
            {
                string subPath = SafePath(sub, folderPath);
                EnumerateFolder(sub, subPath, tasks, issues, seen, ct);
            }
        }
    }

    private static string SafePath(TaskFolder f, string parent)
    {
        try { return f.Path; }
        catch { return parent.TrimEnd('\\') + "\\?"; }
    }

    private ScheduledTaskInfo ReadInfo(SchedTask t)
    {
        string path = t.Path;
        string xml = string.Empty;
        bool unavailable = false;
        try
        {
            xml = t.Xml ?? string.Empty;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException)
        {
            unavailable = true;
        }

        TaskXmlParser.Summary? summary = null;
        int hash = 0;
        if (xml.Length > 0)
        {
            hash = xml.GetHashCode(StringComparison.Ordinal);
            if (_summaryCache.TryGetValue(path, out var cached) && cached.Hash == hash)
            {
                summary = cached.Summary;
            }
            else
            {
                try
                {
                    summary = TaskXmlParser.ParseSummary(xml);
                    _summaryCache[path] = (hash, summary);
                }
                catch (Exception ex)
                {
                    _log.Warn("Programador", $"XML no analizable en {path}.", ex);
                    unavailable = true;
                }
            }
        }

        return new ScheduledTaskInfo
        {
            Path = path,
            Name = t.Name,
            Folder = ScheduledTaskInfo.GetFolder(path),
            State = MapState(t.State),
            Enabled = t.Enabled,
            LastRunTime = t.LastTaskResult == ResultCodes.SCHED_S_TASK_HAS_NOT_RUN ? null : Normalize(t.LastRunTime),
            NextRunTime = Normalize(t.NextRunTime),
            LastTaskResult = t.LastTaskResult,
            NumberOfMissedRuns = SafeMissedRuns(t),
            Author = summary?.Author ?? string.Empty,
            Description = summary?.Description ?? string.Empty,
            Source = summary?.Source ?? string.Empty,
            Uri = summary?.Uri ?? string.Empty,
            RegistrationDate = summary?.Date,
            Hidden = summary?.Hidden ?? false,
            UserId = summary?.UserId ?? string.Empty,
            Actions = summary?.Actions ?? [],
            HasTimeBasedTrigger = summary?.HasTimeBasedTrigger ?? false,
            TriggerCount = summary?.TriggerCount ?? 0,
            DefinitionHash = hash.ToString("X8"),
            DefinitionUnavailable = unavailable,
        };
    }

    private static int SafeMissedRuns(SchedTask t)
    {
        try { return t.NumberOfMissedRuns; } catch { return 0; }
    }

    /// <summary>
    /// Convierte las fechas centinela del Programador de tareas en «sin valor»: Windows devuelve
    /// 30/11/1999 (o fechas anteriores) para tareas que nunca se han ejecutado y DateTime.MaxValue
    /// cuando no hay próxima ejecución.
    /// </summary>
    internal static DateTime? Normalize(DateTime dt) =>
        dt.Year < 2000 || dt == DateTime.MaxValue || dt == DateTime.MinValue ? null : dt;

    private static TaskRunState MapState(TaskState s) => s switch
    {
        TaskState.Disabled => TaskRunState.Disabled,
        TaskState.Queued => TaskRunState.Queued,
        TaskState.Ready => TaskRunState.Ready,
        TaskState.Running => TaskRunState.Running,
        _ => TaskRunState.Unknown,
    };

    private static SchedTask Require(TaskService ts, string path) =>
        ts.GetTask(path) ?? throw new TaskNotFoundException(path);

    private static string AuthorOf(SchedTask t)
    {
        try { return t.Definition.RegistrationInfo.Author ?? string.Empty; }
        catch { return string.Empty; }
    }

    public Task<ScheduledTaskInfo?> GetTaskAsync(string path, CancellationToken ct = default) => Run(ts =>
    {
        using var t = ts.GetTask(path);
        return t is null ? null : ReadInfo(t);
    }, ct);

    public Task<bool> TaskExistsAsync(string path) => Run(ts =>
    {
        using var t = ts.GetTask(path);
        return t is not null;
    });

    public Task<TaskDetails> GetDetailsAsync(string path, CancellationToken ct = default) => Run(ts =>
    {
        using var t = Require(ts, path);
        var info = ReadInfo(t);
        string xml = t.Xml;
        int instances = CountInstances(t);
        return TaskXmlParser.ParseDetails(info, xml, instances);
    }, ct);

    public Task<string> GetXmlAsync(string path) => Run(ts =>
    {
        using var t = Require(ts, path);
        return t.Xml;
    });

    public Task<int> GetRunningInstanceCountAsync(string path) => Run(ts =>
    {
        using var t = Require(ts, path);
        return CountInstances(t);
    });

    private static int CountInstances(SchedTask t)
    {
        try
        {
            using var inst = t.GetInstances();
            return inst.Count;
        }
        catch
        {
            return t.State == TaskState.Running ? 1 : 0;
        }
    }

    public Task<IReadOnlyList<string>> GetFoldersAsync() => Run<IReadOnlyList<string>>(ts =>
    {
        var list = new List<string> { "\\" };
        using var root = ts.RootFolder;
        CollectFolders(root, list);
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    });

    private static void CollectFolders(TaskFolder folder, List<string> list)
    {
        List<TaskFolder> subs;
        try { subs = folder.SubFolders.ToList(); }
        catch { return; }
        foreach (var s in subs)
        {
            using (s)
            {
                try { list.Add(s.Path); } catch { continue; }
                CollectFolders(s, list);
            }
        }
    }

    // ------------------------------------------------------------------ operaciones

    public Task<ScheduledTaskInfo> SetEnabledAsync(string path, bool enabled) =>
        Run(ts => SetEnabledCore(ts, path, enabled));

    private ScheduledTaskInfo SetEnabledCore(TaskService ts, string path, bool enabled)
    {
        using (var t = Require(ts, path))
        {
            _protection.EnsureAllowed(t.Path, AuthorOf(t), enabled ? TaskOperation.Enable : TaskOperation.Disable);
            // Solo cambia el indicador Enabled: desencadenadores y acciones se conservan intactos
            // y las instancias en ejecución no se detienen.
            t.Enabled = enabled;
        }

        using var fresh = Require(ts, path);
        if (fresh.Enabled != enabled)
            throw new TaskVerificationException("Windows no ha confirmado el cambio de estado de la tarea.");
        _log.Info("Operación", $"{(enabled ? "Habilitada" : "Deshabilitada")}: {path}");
        return ReadInfo(fresh);
    }

    public Task<BulkOperationReport> SetEnabledBulkAsync(IReadOnlyList<string> paths, bool enabled, IProgress<int>? progress = null) =>
        Run(ts =>
        {
            var items = new List<BulkItemResult>(paths.Count);
            int i = 0;
            foreach (var path in paths)
            {
                string name = path[(path.LastIndexOf('\\') + 1)..];
                try
                {
                    using (var current = ts.GetTask(path))
                    {
                        if (current is null)
                        {
                            items.Add(new(path, name, BulkItemOutcome.Skipped, "La tarea ya no existe."));
                            continue;
                        }
                        if (current.Enabled == enabled)
                        {
                            items.Add(new(path, name, BulkItemOutcome.Skipped, enabled ? "Ya estaba habilitada." : "Ya estaba deshabilitada."));
                            continue;
                        }
                    }
                    SetEnabledCore(ts, path, enabled);
                    items.Add(new(path, name, BulkItemOutcome.Succeeded, enabled ? "Habilitada." : "Deshabilitada."));
                }
                catch (TaskProtectedException)
                {
                    items.Add(new(path, name, BulkItemOutcome.Skipped, "Omitida: tarea del sistema protegida."));
                }
                catch (Exception ex)
                {
                    var err = ErrorTranslator.Translate(ex);
                    _log.Warn("Operación masiva", $"Fallo al {(enabled ? "habilitar" : "deshabilitar")} {path}: {err.Message}", ex);
                    items.Add(new(path, name, BulkItemOutcome.Failed, err.Message));
                }
                finally
                {
                    progress?.Report(++i);
                }
            }
            return new BulkOperationReport { OperationName = enabled ? "Habilitar tareas" : "Deshabilitar tareas", Items = items };
        });

    public Task<RunRequestResult> RunAsync(string path) => Run(ts =>
    {
        using var t = Require(ts, path);
        _protection.EnsureAllowed(t.Path, AuthorOf(t), TaskOperation.Run);

        if (!t.Enabled)
            return new RunRequestResult(false, false, TaskRunState.Disabled,
                "La tarea está deshabilitada y Windows no permite ejecutarla manualmente. Habilítela primero.");

        bool allowDemand = true;
        try { allowDemand = t.Definition.Settings.AllowDemandStart; } catch { /* se deja decidir a Windows */ }
        if (!allowDemand)
            return new RunRequestResult(false, false, MapState(t.State),
                "La configuración de la tarea no permite ejecutarla a petición (Permitir ejecución a petición = No).");

        using (var running = t.Run())
        {
            // Run() solo indica que Windows aceptó la solicitud.
        }
        _log.Info("Operación", $"Solicitud de ejecución enviada: {path}");

        using var fresh = Require(ts, path);
        var state = MapState(fresh.State);
        return new RunRequestResult(true, state == TaskRunState.Running, state,
            state == TaskRunState.Running
                ? "La tarea se está ejecutando."
                : "Windows ha aceptado la solicitud de ejecución.");
    });

    public Task<ScheduledTaskInfo?> StopAsync(string path) => Run(ts =>
    {
        using (var t = Require(ts, path))
        {
            _protection.EnsureAllowed(t.Path, AuthorOf(t), TaskOperation.Stop);
            // Mecanismo oficial: IRegisteredTask::Stop. Nunca se finalizan procesos por PID.
            t.Stop();
        }
        _log.Info("Operación", $"Detención solicitada: {path}");
        using var fresh = ts.GetTask(path);
        return fresh is null ? null : ReadInfo(fresh);
    });

    public Task DeleteAsync(string path, bool stopRunningInstances) => Run(ts =>
    {
        using (var t = Require(ts, path))
        {
            _protection.EnsureAllowed(t.Path, AuthorOf(t), TaskOperation.Delete);
            if (stopRunningInstances && t.State == TaskState.Running)
            {
                t.Stop();
                _log.Info("Operación", $"Instancias detenidas antes de eliminar: {path}");
            }
            using var folder = t.Folder;
            folder.DeleteTask(t.Name, true);
        }

        using var check = ts.GetTask(path);
        if (check is not null)
            throw new TaskVerificationException("Windows no ha confirmado la eliminación: la tarea sigue existiendo.");
        _summaryCache.Remove(path);
        _log.Info("Operación", $"Eliminada: {path}");
        return true;
    });

    public Task<bool> DeleteFolderIfEmptyAsync(string folderPath) => Run(ts =>
    {
        using var folder = ts.GetFolder(folderPath);
        if (folder is null) return false;
        using var tasks = folder.GetTasks();
        if (tasks.Count > 0 || folder.SubFolders.Count > 0) return false;
        string parentPath = ScheduledTaskInfo.GetFolder(folderPath);
        using var parent = ts.GetFolder(parentPath);
        parent?.DeleteFolder(folder.Name, false);
        return true;
    });

    // ------------------------------------------------------------------ creación

    public Task<ScheduledTaskInfo> CreateTaskAsync(NewTaskRequest request, string? password, bool allowOverwrite) => Run(ts =>
    {
        var errors = NewTaskValidator.ValidateAll(request);
        if (errors.Count > 0)
            throw new ArgumentException(string.Join(Environment.NewLine, errors.Select(e => e.Message)));

        string path = request.FullPath;
        string currentUser = WindowsIdentity.GetCurrent().Name;

        // La ruta de destino también está sujeta a la protección del sistema.
        _protection.EnsureAllowed(path, null, TaskOperation.Modify);

        using (var existing = ts.GetTask(path))
        {
            if (existing is not null)
            {
                if (!allowOverwrite) throw new TaskAlreadyExistsException(path);
                _protection.EnsureAllowed(existing.Path, AuthorOf(existing), TaskOperation.Modify);
            }
        }

        using var folder = EnsureFolder(ts, request.Folder);
        using var td = ts.NewTask();

        td.RegistrationInfo.Description = request.Description.Trim();
        td.RegistrationInfo.Author = currentUser;
        td.RegistrationInfo.Source = TaskClassificationService.CreatedBySource;
        td.RegistrationInfo.Date = DateTime.Now;

        // Nunca se elevan los privilegios salvo elección expresa del usuario.
        td.Principal.RunLevel = request.RunWithHighestPrivileges ? TaskRunLevel.Highest : TaskRunLevel.LUA;

        string userId;
        TaskLogonType logon;
        switch (request.LogonMode)
        {
            case LogonMode.Password:
                userId = string.IsNullOrWhiteSpace(request.UserId) ? currentUser : request.UserId.Trim();
                logon = TaskLogonType.Password;
                if (string.IsNullOrEmpty(password))
                    throw new ArgumentException("Esta modalidad de inicio de sesión requiere la contraseña del usuario.");
                break;
            case LogonMode.S4U:
                userId = string.IsNullOrWhiteSpace(request.UserId) ? currentUser : request.UserId.Trim();
                logon = TaskLogonType.S4U;
                password = null;
                break;
            case LogonMode.System:
                userId = "SYSTEM";
                logon = TaskLogonType.ServiceAccount;
                password = null;
                break;
            default:
                userId = string.IsNullOrWhiteSpace(request.UserId) ? currentUser : request.UserId.Trim();
                logon = TaskLogonType.InteractiveToken;
                password = null;
                break;
        }
        td.Principal.UserId = userId;
        td.Principal.LogonType = logon;

        foreach (var spec in request.Triggers)
            td.Triggers.Add(BuildTrigger(spec));

        var action = ActionCommandBuilder.Build(request.Action);
        td.Actions.Add(new ExecAction(action.Program, NullIfEmpty(action.Arguments), NullIfEmpty(action.WorkingDirectory)));

        var s = td.Settings;
        s.Enabled = request.Enabled;
        s.DisallowStartIfOnBatteries = request.OnlyOnAcPower;
        s.StopIfGoingOnBatteries = request.OnlyOnAcPower && request.StopOnBattery;
        s.WakeToRun = request.WakeToRun;
        s.RunOnlyIfNetworkAvailable = request.RequireNetwork;
        s.RunOnlyIfIdle = request.RunOnlyIfIdle;
        if (request.RunOnlyIfIdle)
            s.IdleSettings.IdleDuration = request.IdleDuration;
        if (request.RestartCount > 0)
        {
            s.RestartCount = request.RestartCount;
            s.RestartInterval = request.RestartInterval;
        }
        s.ExecutionTimeLimit = request.ExecutionTimeLimit;
        s.MultipleInstances = request.MultipleInstances switch
        {
            InstancesPolicy.Parallel => TaskInstancesPolicy.Parallel,
            InstancesPolicy.Queue => TaskInstancesPolicy.Queue,
            InstancesPolicy.StopExisting => TaskInstancesPolicy.StopExisting,
            _ => TaskInstancesPolicy.IgnoreNew,
        };
        s.StartWhenAvailable = request.StartWhenAvailable;
        s.AllowDemandStart = request.AllowDemandStart;

        using (var registered = folder.RegisterTaskDefinition(request.Name.Trim(), td,
                   allowOverwrite ? TaskCreation.CreateOrUpdate : TaskCreation.Create,
                   userId, password, logon, null))
        {
            // Registro completado; se verifica a continuación consultando de nuevo a Windows.
        }
        password = null;

        using var created = ts.GetTask(path)
            ?? throw new TaskVerificationException("Windows no ha confirmado el registro: la tarea no aparece en el Programador de tareas.");
        _log.Info("Operación", $"Tarea creada: {path} (inicio de sesión: {request.LogonMode}, privilegios elevados: {request.RunWithHighestPrivileges})");
        return ReadInfo(created);
    });

    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private TaskFolder EnsureFolder(TaskService ts, string folderPath)
    {
        string normalized = NewTaskValidator.NormalizeFolder(folderPath);
        var existing = ts.GetFolder(normalized);
        if (existing is not null) return existing;

        var current = ts.RootFolder;
        foreach (var segment in normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            string next = current.Path.TrimEnd('\\') + "\\" + segment;
            var nextFolder = ts.GetFolder(next);
            if (nextFolder is null)
            {
                nextFolder = current.CreateFolder(segment, (string?)null, false);
                _log.Info("Operación", $"Carpeta creada: {next}");
            }
            current.Dispose();
            current = nextFolder;
        }
        return current;
    }

    internal static Trigger BuildTrigger(NewTriggerSpec spec)
    {
        Trigger trigger;
        switch (spec.Kind)
        {
            case NewTriggerKind.Once:
                trigger = new TimeTrigger(spec.Start);
                break;
            case NewTriggerKind.Daily:
                trigger = new DailyTrigger(spec.DaysInterval) { StartBoundary = spec.Start };
                break;
            case NewTriggerKind.Weekly:
                trigger = new WeeklyTrigger(ToDays(spec.DaysOfWeek), spec.WeeksInterval) { StartBoundary = spec.Start };
                break;
            case NewTriggerKind.Monthly:
                var monthly = new MonthlyTrigger { StartBoundary = spec.Start, MonthsOfYear = ToMonths(spec.Months) };
                monthly.DaysOfMonth = spec.DaysOfMonth.Where(d => d is >= 1 and <= 31).Distinct().Order().ToArray();
                monthly.RunOnLastDayOfMonth = spec.DaysOfMonth.Contains(32);
                trigger = monthly;
                break;
            case NewTriggerKind.AtStartup:
                trigger = new BootTrigger { Delay = spec.Delay ?? TimeSpan.Zero };
                break;
            case NewTriggerKind.AtLogon:
                trigger = new LogonTrigger
                {
                    UserId = string.IsNullOrWhiteSpace(spec.LogonUser) ? null : spec.LogonUser.Trim(),
                    Delay = spec.Delay ?? TimeSpan.Zero,
                };
                break;
            case NewTriggerKind.Interval:
                trigger = new TimeTrigger(spec.Start);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(spec), spec.Kind, "Tipo de desencadenador no admitido.");
        }

        if (spec.RepetitionInterval is { } interval && interval > TimeSpan.Zero)
        {
            trigger.Repetition.Interval = interval;
            trigger.Repetition.Duration = spec.RepetitionDuration ?? TimeSpan.Zero; // Zero = indefinidamente
        }
        if (spec.End is { } end) trigger.EndBoundary = end;
        trigger.Enabled = spec.Enabled;
        return trigger;
    }

    private static DaysOfTheWeek ToDays(IEnumerable<DayOfWeek> days)
    {
        DaysOfTheWeek r = 0;
        foreach (var d in days)
        {
            r |= d switch
            {
                DayOfWeek.Sunday => DaysOfTheWeek.Sunday,
                DayOfWeek.Monday => DaysOfTheWeek.Monday,
                DayOfWeek.Tuesday => DaysOfTheWeek.Tuesday,
                DayOfWeek.Wednesday => DaysOfTheWeek.Wednesday,
                DayOfWeek.Thursday => DaysOfTheWeek.Thursday,
                DayOfWeek.Friday => DaysOfTheWeek.Friday,
                _ => DaysOfTheWeek.Saturday,
            };
        }
        return r;
    }

    private static MonthsOfTheYear ToMonths(IReadOnlyCollection<int> months)
    {
        if (months.Count == 0) return MonthsOfTheYear.AllMonths;
        MonthsOfTheYear r = 0;
        foreach (int m in months.Where(m => m is >= 1 and <= 12))
            r |= (MonthsOfTheYear)(1 << (m - 1));
        return r == 0 ? MonthsOfTheYear.AllMonths : r;
    }

    public void Dispose()
    {
        try
        {
            _worker.InvokeAsync(ResetConnection).Wait(TimeSpan.FromSeconds(2));
        }
        catch
        {
            // Cierre: se ignoran errores al liberar la conexión COM.
        }
        _worker.Dispose();
    }
}
