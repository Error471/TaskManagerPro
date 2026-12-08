using System.Security.Principal;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

/// <summary>
/// Pruebas de integración con el Programador de tareas real.
/// Reglas: solo crean tareas propias, con nombre único, dentro de \TaskManagerPro\Test\;
/// solo eliminan esas tareas; nunca modifican tareas reales ni del sistema.
/// Requieren ejecutarse como administrador; en caso contrario se omiten (no se dan por superadas).
/// </summary>
[Collection("Scheduler")]
public sealed class SchedulerIntegrationTests : IDisposable
{
    private const string TestFolder = @"\TaskManagerPro\Test";
    private readonly List<string> _created = [];
    private readonly TaskSchedulerService _svc;
    private readonly InMemorySettings _settings = new();

    public SchedulerIntegrationTests()
    {
        _svc = new TaskSchedulerService(new TaskProtectionService(_settings), new NullLog());
    }

    private static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static void RequireAdmin() =>
        Assert.SkipUnless(IsAdmin(), "Requiere ejecutar las pruebas como administrador (crear la carpeta \\TaskManagerPro\\Test).");

    private NewTaskRequest NewRequest(bool enabled = true)
    {
        string name = "TMP-" + Guid.NewGuid().ToString("N")[..12];
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        return new NewTaskRequest
        {
            Name = name,
            Description = "Tarea temporal creada por las pruebas de integración de Task Manager Pro. Puede eliminarse.",
            Folder = TestFolder,
            UserId = WindowsIdentity.GetCurrent().Name,
            LogonMode = LogonMode.InteractiveOnly,
            // Desencadenador lejano: la tarea nunca se ejecuta por sí sola durante las pruebas.
            Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Once, Start = DateTime.Now.AddYears(1) }],
            Action = new NewActionSpec { Kind = ActionKind.Executable, TargetPath = cmd, Arguments = "/c exit 0", WorkingDirectory = Environment.SystemDirectory },
            ExecutionTimeLimit = TimeSpan.FromMinutes(5),
            Enabled = enabled,
        };
    }

    private async Task<ScheduledTaskInfo> CreateAsync(NewTaskRequest r)
    {
        var info = await _svc.CreateTaskAsync(r, null, allowOverwrite: false);
        _created.Add(info.Path);
        return info;
    }

    [Fact]
    public async Task Snapshot_EnumeratesTasks_WithoutCrashing()
    {
        // Solo lectura: válido sin privilegios de administrador.
        var snap = await _svc.GetSnapshotAsync(TestContext.Current.CancellationToken);
        Assert.NotEmpty(snap.Tasks);
        Assert.All(snap.Tasks, t => Assert.StartsWith("\\", t.Path, StringComparison.Ordinal));
        Assert.Equal(snap.Tasks.Count, snap.Tasks.Select(t => t.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task Create_Verify_Toggle_Run_Delete_Lifecycle()
    {
        RequireAdmin();
        var r = NewRequest();
        var info = await CreateAsync(r);

        Assert.Equal(r.FullPath, info.Path);
        Assert.True(await _svc.TaskExistsAsync(info.Path));
        Assert.Equal(TaskClassificationService.CreatedBySource, info.Source);
        Assert.Equal(TaskOrigin.Custom, TaskClassificationService.ClassifyAutomatic(info));
        Assert.True(info.Enabled);

        var disabled = await _svc.SetEnabledAsync(info.Path, false);
        Assert.False(disabled.Enabled);
        Assert.False((await _svc.GetTaskAsync(info.Path, TestContext.Current.CancellationToken))!.Enabled);

        var enabled = await _svc.SetEnabledAsync(info.Path, true);
        Assert.True(enabled.Enabled);

        var run = await _svc.RunAsync(info.Path);
        Assert.True(run.Accepted, run.Message);

        // Espera a que termine (cmd /c exit 0 es inmediato) y comprueba el resultado real.
        ScheduledTaskInfo? after = null;
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(250, TestContext.Current.CancellationToken);
            after = await _svc.GetTaskAsync(info.Path, TestContext.Current.CancellationToken);
            if (after is { State: not TaskRunState.Running, LastRunTime: not null }) break;
        }
        Assert.NotNull(after);
        Assert.NotNull(after!.LastRunTime);
        Assert.Equal(0, after.LastTaskResult);

        await _svc.DeleteAsync(info.Path, stopRunningInstances: true);
        Assert.False(await _svc.TaskExistsAsync(info.Path));
        _created.Remove(info.Path);
    }

    [Fact]
    public async Task Run_DisabledTask_IsRejected_WithoutRunning()
    {
        RequireAdmin();
        var info = await CreateAsync(NewRequest(enabled: false));
        var run = await _svc.RunAsync(info.Path);
        Assert.False(run.Accepted);
        Assert.Null((await _svc.GetTaskAsync(info.Path, TestContext.Current.CancellationToken))!.LastRunTime);
    }

    [Fact]
    public async Task Create_ExistingWithoutOverwrite_Throws()
    {
        RequireAdmin();
        var r = NewRequest();
        await CreateAsync(r);
        await Assert.ThrowsAsync<TaskAlreadyExistsException>(() => _svc.CreateTaskAsync(r, null, allowOverwrite: false));
    }

    [Fact]
    public async Task BulkDisable_ReportsEachItem()
    {
        RequireAdmin();
        var a = await CreateAsync(NewRequest());
        var b = await CreateAsync(NewRequest());
        string missing = TestFolder + @"\NoExiste-" + Guid.NewGuid().ToString("N")[..8];

        var report = await _svc.SetEnabledBulkAsync([a.Path, b.Path, missing], false);

        Assert.Equal(3, report.Items.Count);
        Assert.Equal(BulkItemOutcome.Succeeded, report.Items.Single(i => i.Path == a.Path).Outcome);
        Assert.Equal(BulkItemOutcome.Succeeded, report.Items.Single(i => i.Path == b.Path).Outcome);
        Assert.NotEqual(BulkItemOutcome.Succeeded, report.Items.Single(i => i.Path == missing).Outcome);
        Assert.False((await _svc.GetTaskAsync(a.Path, TestContext.Current.CancellationToken))!.Enabled);
    }

    [Fact]
    public async Task Protection_BlocksCreationInsideMicrosoftFolder_BeforeTouchingWindows()
    {
        // No requiere administrador: la protección se comprueba antes de cualquier cambio.
        var r = NewRequest();
        r.Folder = @"\Microsoft\TaskManagerProTest";
        try
        {
            await Assert.ThrowsAsync<TaskProtectedException>(() => _svc.CreateTaskAsync(r, null, allowOverwrite: false));
            Assert.False(await _svc.TaskExistsAsync(r.FullPath));
        }
        finally
        {
            // Defensa adicional: si por un fallo se hubiera creado, se elimina (es un recurso propio).
            if (await _svc.TaskExistsAsync(r.FullPath))
            {
                _settings.Current.SystemProtectionEnabled = false;
                await _svc.DeleteAsync(r.FullPath, true);
            }
        }
    }

    [Fact]
    public async Task Operations_OnMissingTask_ThrowNotFound()
    {
        string missing = TestFolder + @"\NoExiste-" + Guid.NewGuid().ToString("N")[..8];
        await Assert.ThrowsAnyAsync<Exception>(() => _svc.SetEnabledAsync(missing, false));
        Assert.Null(await _svc.GetTaskAsync(missing, TestContext.Current.CancellationToken));
    }

    public void Dispose()
    {
        // Limpieza: solo se eliminan las tareas creadas por esta prueba, dentro de \TaskManagerPro\Test.
        foreach (var path in _created.ToList())
        {
            if (!path.StartsWith(TestFolder + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                _svc.DeleteAsync(path, true).GetAwaiter().GetResult();
            }
            catch (TaskNotFoundException)
            {
                // Ya eliminada.
            }
        }
        try
        {
            _svc.DeleteFolderIfEmptyAsync(TestFolder).GetAwaiter().GetResult();
            _svc.DeleteFolderIfEmptyAsync(@"\TaskManagerPro").GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // Las carpetas solo se eliminan si están vacías; un fallo aquí no afecta a otras tareas.
        }
        _svc.Dispose();
    }

    private sealed class NullLog : ILogService
    {
        public string LogDirectory => Path.GetTempPath();
        public void Write(LogLevel level, string category, string message, Exception? ex = null) { }
    }
}
