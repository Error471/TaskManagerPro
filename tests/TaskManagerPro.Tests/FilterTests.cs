using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class FilterTests
{
    private static readonly ScheduledTaskInfo Backup = TestData.Task(@"\MisTareas\Copia nocturna",
        author: @"PC\ana", description: "Copia de seguridad de documentos",
        actions: TestData.Exec(@"C:\Herramientas\robocopy.exe", @"C:\Docs D:\Backup /MIR", @"C:\Herramientas"));

    private static TaskFilterCriteria Criteria(TaskCategory cat = TaskCategory.All, TaskStatusFilter st = TaskStatusFilter.Any,
        string text = "", bool showHidden = true) => new(cat, st, text, showHidden);

    [Theory]
    [InlineData("copia")]
    [InlineData("COPIA NOCTURNA")]
    [InlineData("seguridad")]
    [InlineData("ana")]
    [InlineData("mistareas")]
    [InlineData("robocopy")]
    [InlineData("/mir")]
    [InlineData("herramientas")]
    public void Search_IsCaseInsensitive_OverAllFields(string text)
    {
        Assert.True(TaskFilter.Matches(Backup, TaskOrigin.Custom, Criteria(text: text)));
    }

    [Fact]
    public void Search_AllTokensMustMatch()
    {
        Assert.True(TaskFilter.Matches(Backup, TaskOrigin.Custom, Criteria(text: "copia robocopy")));
        Assert.False(TaskFilter.Matches(Backup, TaskOrigin.Custom, Criteria(text: "copia inexistente")));
    }

    [Fact]
    public void Tokenize_IgnoresExtraSpaces()
    {
        Assert.Equal(["a", "b"], TaskFilter.Tokenize("  a   b "));
        Assert.Empty(TaskFilter.Tokenize("   "));
        Assert.Empty(TaskFilter.Tokenize(null));
    }

    [Theory]
    [InlineData(TaskCategory.All, TaskOrigin.Microsoft, true)]
    [InlineData(TaskCategory.Custom, TaskOrigin.Custom, true)]
    [InlineData(TaskCategory.Custom, TaskOrigin.ThirdParty, false)]
    [InlineData(TaskCategory.Microsoft, TaskOrigin.Microsoft, true)]
    [InlineData(TaskCategory.ThirdParty, TaskOrigin.ThirdParty, true)]
    [InlineData(TaskCategory.Unclassified, TaskOrigin.Unknown, true)]
    [InlineData(TaskCategory.Unclassified, TaskOrigin.Custom, false)]
    public void Category_MatchesOrigin(TaskCategory cat, TaskOrigin origin, bool expected)
    {
        Assert.Equal(expected, TaskFilter.Matches(Backup, origin, Criteria(cat)));
    }

    [Fact]
    public void HiddenTasks_RespectShowHidden_AndHiddenCategory()
    {
        var hidden = TestData.Task(@"\Oculta", hidden: true);
        Assert.False(TaskFilter.Matches(hidden, TaskOrigin.Custom, Criteria(TaskCategory.Custom, showHidden: false)));
        Assert.True(TaskFilter.Matches(hidden, TaskOrigin.Custom, Criteria(TaskCategory.Custom, showHidden: true)));
        Assert.True(TaskFilter.Matches(hidden, TaskOrigin.Custom, Criteria(TaskCategory.Hidden, showHidden: false)));
        Assert.False(TaskFilter.Matches(Backup, TaskOrigin.Custom, Criteria(TaskCategory.Hidden)));
    }

    [Fact]
    public void StatusFilters_Work()
    {
        var running = TestData.Task(@"\R", state: TaskRunState.Running, lastRun: DateTime.Now);
        var disabled = TestData.Task(@"\D", enabled: false, state: TaskRunState.Disabled, lastRun: DateTime.Now);
        var queued = TestData.Task(@"\Q", state: TaskRunState.Queued, lastRun: DateTime.Now);
        var failed = TestData.Task(@"\F", lastResult: 1, lastRun: DateTime.Now);
        var never = TestData.Task(@"\N", lastResult: ResultCodes.SCHED_S_TASK_HAS_NOT_RUN);

        Assert.True(TaskFilter.MatchesStatus(running, TaskStatusFilter.Running));
        Assert.False(TaskFilter.MatchesStatus(disabled, TaskStatusFilter.Running));
        Assert.True(TaskFilter.MatchesStatus(disabled, TaskStatusFilter.Disabled));
        Assert.False(TaskFilter.MatchesStatus(disabled, TaskStatusFilter.Enabled));
        Assert.True(TaskFilter.MatchesStatus(queued, TaskStatusFilter.Queued));
        Assert.True(TaskFilter.MatchesStatus(running, TaskStatusFilter.Enabled));
        Assert.True(TaskFilter.MatchesStatus(failed, TaskStatusFilter.WithErrors));
        Assert.False(TaskFilter.MatchesStatus(running, TaskStatusFilter.WithErrors));
        Assert.True(TaskFilter.MatchesStatus(never, TaskStatusFilter.NeverRun));
        Assert.False(TaskFilter.MatchesStatus(never, TaskStatusFilter.WithErrors));
        Assert.True(TaskFilter.MatchesStatus(TestData.Task(@"\Ready"), TaskStatusFilter.Ready));
    }

    [Fact]
    public void Filters_AreCombinable()
    {
        var c = Criteria(TaskCategory.Custom, TaskStatusFilter.Enabled, "copia");
        Assert.True(TaskFilter.Matches(Backup, TaskOrigin.Custom, c));
        Assert.False(TaskFilter.Matches(Backup with { Enabled = false }, TaskOrigin.Custom, c));
        Assert.False(TaskFilter.Matches(Backup, TaskOrigin.Microsoft, c));
    }

    [Fact]
    public void Filtering_ThousandsOfTasks_IsFast()
    {
        var tasks = Enumerable.Range(0, 20000)
            .Select(i => TestData.Task($@"\Carpeta{i % 50}\Tarea {i}", description: "descripción " + i,
                actions: TestData.Exec($@"C:\Prog\app{i}.exe", "--x")))
            .ToList();
        var c = Criteria(text: "tarea 1999");
        var tokens = TaskFilter.Tokenize(c.SearchText);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        int count = tasks.Count(t => TaskFilter.Matches(t, TaskOrigin.Unknown, c, tokens));
        sw.Stop();
        Assert.True(count > 0);
        Assert.True(sw.ElapsedMilliseconds < 2000, $"Filtrado demasiado lento: {sw.ElapsedMilliseconds} ms");
    }
}
