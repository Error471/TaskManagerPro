using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class ClassificationTests
{
    [Theory]
    [InlineData(@"\Microsoft\Windows\Defrag\ScheduledDefrag")]
    [InlineData(@"\Microsoft\Office\OfficeTelemetryAgentLogOn")]
    [InlineData(@"\MicrosoftEdgeUpdateTaskMachineCore")]
    [InlineData(@"\OneDrive Standalone Update Task-S-1-5-21-1")]
    [InlineData(@"\CreateExplorerShellUnelevatedTask")]
    public void MicrosoftPaths_AreClassifiedAsMicrosoft(string path)
    {
        Assert.Equal(TaskOrigin.Microsoft, TaskClassificationService.ClassifyAutomatic(TestData.Task(path)));
    }

    [Theory]
    [InlineData("$(@%SystemRoot%\\system32\\sc.exe,-123)")]
    [InlineData("$(@%windir%\\system32\\wininet.dll,-16000)")]
    [InlineData("Microsoft Corporation")]
    public void SystemAuthors_AreClassifiedAsMicrosoft(string author)
    {
        Assert.Equal(TaskOrigin.Microsoft, TaskClassificationService.ClassifyAutomatic(TestData.Task(@"\AlgunaTarea", author)));
    }

    [Fact]
    public void TasksCreatedByTheApp_AreCustom()
    {
        var t = TestData.Task(@"\Copias\Diaria", author: "", source: TaskClassificationService.CreatedBySource);
        Assert.Equal(TaskOrigin.Custom, TaskClassificationService.ClassifyAutomatic(t));
    }

    [Fact]
    public void LocalUserAuthor_IsCustom()
    {
        var t = TestData.Task(@"\MiScript", author: $"{Environment.MachineName}\\usuario");
        Assert.Equal(TaskOrigin.Custom, TaskClassificationService.ClassifyAutomatic(t));
    }

    [Theory]
    [InlineData(@"\GoogleUpdateTaskMachineCore", "")]
    [InlineData(@"\Adobe Acrobat Update Task", "")]
    [InlineData(@"\NvTmRep", "NVIDIA Corporation")]
    [InlineData(@"\Mozilla\Firefox Default Browser Agent", "Mozilla")]
    public void VendorTasks_AreThirdParty(string path, string author)
    {
        Assert.Equal(TaskOrigin.ThirdParty, TaskClassificationService.ClassifyAutomatic(TestData.Task(path, author)));
    }

    [Fact]
    public void VendorEvidenceInAction_IsThirdParty()
    {
        var t = TestData.Task(@"\Actualizador", actions: TestData.Exec(@"C:\Program Files\Dropbox\Update\DropboxUpdate.exe"));
        Assert.Equal(TaskOrigin.ThirdParty, TaskClassificationService.ClassifyAutomatic(t));
    }

    [Fact]
    public void NoEvidence_IsUnknown()
    {
        Assert.Equal(TaskOrigin.Unknown, TaskClassificationService.ClassifyAutomatic(TestData.Task(@"\Tarea sin datos")));
    }

    [Fact]
    public void SystemAccountAuthorWithoutVendor_IsUnknown()
    {
        var t = TestData.Task(@"\Mantenimiento", author: @"NT AUTHORITY\SYSTEM");
        Assert.Equal(TaskOrigin.Unknown, TaskClassificationService.ClassifyAutomatic(t));
    }

    [Fact]
    public void VendorKeyword_DoesNotMatchInsideOtherWords()
    {
        // "HP" no debe coincidir dentro de "PHP" ni "AMD" dentro de "Command".
        var t = TestData.Task(@"\PHPCommandRunner");
        Assert.Equal(TaskOrigin.Unknown, TaskClassificationService.ClassifyAutomatic(t));
    }

    [Theory]
    [InlineData(@"\IntelligentBackup")]
    [InlineData(@"\Elanco Informe")]
    [InlineData(@"\Dellivery")]
    public void VendorKeyword_FollowedByLowercase_IsNotAVendor(string path)
    {
        Assert.Equal(TaskOrigin.Unknown, TaskClassificationService.ClassifyAutomatic(TestData.Task(path)));
    }

    [Fact]
    public void ManualMark_OverridesAutomaticClassification()
    {
        var settings = new InMemorySettings();
        settings.Current.CustomTaskPaths.Add(@"\GoogleUpdateTaskMachineCore");
        var svc = new TaskClassificationService(settings);
        var t = TestData.Task(@"\GoogleUpdateTaskMachineCore");

        Assert.Equal(TaskOrigin.Custom, svc.Classify(t));
        Assert.True(svc.IsManuallyMarked(@"\googleupdatetaskmachinecore"));
    }

    [Fact]
    public void Rules_AreEvaluatedInOrder_AndSupportWildcards()
    {
        var settings = new InMemorySettings();
        settings.Current.ClassificationRules.Add(new ClassificationRule { Field = RuleField.Folder, Pattern = @"\Mis*", Origin = TaskOrigin.Custom });
        settings.Current.ClassificationRules.Add(new ClassificationRule { Field = RuleField.Name, Pattern = "*", Origin = TaskOrigin.ThirdParty });
        var svc = new TaskClassificationService(settings);

        Assert.Equal(TaskOrigin.Custom, svc.Classify(TestData.Task(@"\MisScripts\Copia")));
        Assert.Equal(TaskOrigin.ThirdParty, svc.Classify(TestData.Task(@"\Otra\Tarea")));
    }

    [Fact]
    public void DisabledRules_AreIgnored()
    {
        var settings = new InMemorySettings();
        settings.Current.ClassificationRules.Add(new ClassificationRule { Enabled = false, Field = RuleField.Name, Pattern = "*", Origin = TaskOrigin.Custom });
        var svc = new TaskClassificationService(settings);
        Assert.Equal(TaskOrigin.Unknown, svc.Classify(TestData.Task(@"\Tarea sin datos")));
    }

    [Theory]
    [InlineData("*.exe", @"C:\a\b.exe", true)]
    [InlineData("C:\\Scripts\\*", @"c:\scripts\x.ps1", true)]
    [InlineData("Tarea?", "Tarea1", true)]
    [InlineData("Tarea?", "Tarea12", false)]
    [InlineData("a.b", "aXb", false)]
    public void WildcardToRegex_MatchesExpected(string pattern, string value, bool expected)
    {
        Assert.Equal(expected, TaskClassificationService.WildcardToRegex(pattern).IsMatch(value));
    }

    [Fact]
    public void ActionRule_MatchesProgramPath()
    {
        var rule = new ClassificationRule { Field = RuleField.Action, Pattern = @"*\python.exe", Origin = TaskOrigin.Custom };
        var t = TestData.Task(@"\Script", actions: TestData.Exec(@"C:\Python312\python.exe", "x.py"));
        Assert.True(TaskClassificationService.RuleMatches(rule, t));
    }
}
