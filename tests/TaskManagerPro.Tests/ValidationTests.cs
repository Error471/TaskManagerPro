using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class ValidationTests
{
    private static readonly Func<string, bool> AllExist = _ => true;
    private static readonly Func<string, bool> NoneExist = _ => false;

    private static NewTaskRequest ValidRequest() => new()
    {
        Name = "Copia diaria",
        Folder = @"\MisTareas",
        UserId = @"EQUIPO\usuario",
        Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Daily, Start = DateTime.Now.AddHours(1) }],
        Action = new NewActionSpec { Kind = ActionKind.Executable, TargetPath = @"C:\Herramientas\copia.exe" },
    };

    [Fact]
    public void ValidRequest_HasNoErrors()
    {
        Assert.Empty(NewTaskValidator.ValidateAll(ValidRequest(), AllExist, AllExist));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a\\b")]
    [InlineData("a/b")]
    [InlineData("a:b")]
    [InlineData("a*b")]
    [InlineData("a?b")]
    [InlineData("a\"b")]
    [InlineData("a<b")]
    [InlineData("a|b")]
    [InlineData("termina.")]
    public void InvalidNames_AreRejected(string name)
    {
        var r = ValidRequest();
        r.Name = name;
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepGeneral, AllExist, AllExist), e => e.Field == "Name");
    }

    [Fact]
    public void TooLongName_IsRejected()
    {
        var r = ValidRequest();
        r.Name = new string('x', 201);
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepGeneral), e => e.Field == "Name");
    }

    [Theory]
    [InlineData(null, "\\")]
    [InlineData("", "\\")]
    [InlineData("\\", "\\")]
    [InlineData("MisTareas", "\\MisTareas")]
    [InlineData("/A/B/", "\\A\\B")]
    [InlineData("\\\\A\\\\B\\", "\\A\\B")]
    public void NormalizeFolder_ProducesCanonicalForm(string? input, string expected)
    {
        Assert.Equal(expected, NewTaskValidator.NormalizeFolder(input));
    }

    [Fact]
    public void FullPath_CombinesFolderAndName()
    {
        var r = ValidRequest();
        Assert.Equal(@"\MisTareas\Copia diaria", r.FullPath);
        r.Folder = "\\";
        Assert.Equal(@"\Copia diaria", r.FullPath);
    }

    [Fact]
    public void PasswordMode_RequiresUser()
    {
        var r = ValidRequest();
        r.LogonMode = LogonMode.Password;
        r.UserId = " ";
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepGeneral), e => e.Field == "UserId");
    }

    [Fact]
    public void WeeklyTrigger_RequiresAtLeastOneDay()
    {
        var r = ValidRequest();
        r.Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Weekly, Start = DateTime.Now.AddHours(1) }];
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
        r.Triggers[0].DaysOfWeek.Add(DayOfWeek.Monday);
        Assert.Empty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void MonthlyTrigger_RequiresAtLeastOneDay()
    {
        var r = ValidRequest();
        r.Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Monthly, Start = DateTime.Now.AddHours(1) }];
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void OnceTrigger_InThePast_IsRejected()
    {
        var r = ValidRequest();
        r.Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Once, Start = DateTime.Now.AddDays(-1) }];
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void EndBeforeStart_IsRejected()
    {
        var start = DateTime.Now.AddDays(2);
        var r = ValidRequest();
        r.Triggers = [new NewTriggerSpec { Kind = NewTriggerKind.Daily, Start = start, End = start.AddDays(-1) }];
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void RepetitionDurationShorterThanInterval_IsRejected()
    {
        var r = ValidRequest();
        r.Triggers =
        [
            new NewTriggerSpec
            {
                Kind = NewTriggerKind.Interval, Start = DateTime.Now.AddHours(1),
                RepetitionInterval = TimeSpan.FromHours(2), RepetitionDuration = TimeSpan.FromHours(1),
            },
        ];
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void NoTriggers_IsAllowed()
    {
        var r = ValidRequest();
        r.Triggers = [];
        Assert.Empty(NewTaskValidator.Validate(r, NewTaskValidator.StepTriggers));
    }

    [Fact]
    public void MissingTarget_IsRejected()
    {
        var r = ValidRequest();
        r.Action.TargetPath = "";
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepAction, AllExist, AllExist), e => e.Field == "TargetPath");
    }

    [Fact]
    public void NonExistingTarget_IsRejected()
    {
        Assert.Contains(NewTaskValidator.Validate(ValidRequest(), NewTaskValidator.StepAction, NoneExist, AllExist), e => e.Field == "TargetPath");
    }

    [Theory]
    [InlineData(ActionKind.Executable, @"C:\x\script.ps1")]
    [InlineData(ActionKind.Batch, @"C:\x\script.cmd")]
    [InlineData(ActionKind.PowerShell, @"C:\x\script.py")]
    [InlineData(ActionKind.Python, @"C:\x\script.exe")]
    public void WrongExtension_IsRejected(ActionKind kind, string target)
    {
        var r = ValidRequest();
        r.Action = new NewActionSpec { Kind = kind, TargetPath = target, InterpreterPath = @"C:\Python\python.exe" };
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepAction, AllExist, AllExist), e => e.Field == "TargetPath");
    }

    [Fact]
    public void Python_RequiresInterpreter_AndDoesNotAssumePath()
    {
        var r = ValidRequest();
        r.Action = new NewActionSpec { Kind = ActionKind.Python, TargetPath = @"C:\x\s.py" };
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepAction, AllExist, AllExist), e => e.Field == "InterpreterPath");
    }

    [Fact]
    public void MissingWorkingDirectory_IsRejected()
    {
        var r = ValidRequest();
        r.Action.WorkingDirectory = @"C:\NoExiste";
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepAction, AllExist, NoneExist), e => e.Field == "WorkingDirectory");
    }

    [Fact]
    public void UnbalancedQuotes_AreRejected()
    {
        var r = ValidRequest();
        r.Action.Arguments = "\"sin cerrar";
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepAction, AllExist, AllExist), e => e.Field == "Arguments");
    }

    [Fact]
    public void IdleDuration_OutOfRange_IsRejected()
    {
        var r = ValidRequest();
        r.RunOnlyIfIdle = true;
        r.IdleDuration = TimeSpan.FromSeconds(10);
        Assert.NotEmpty(NewTaskValidator.Validate(r, NewTaskValidator.StepConditions));
    }

    [Fact]
    public void Settings_RestartValuesAreValidated()
    {
        var r = ValidRequest();
        r.RestartCount = 3;
        r.RestartInterval = TimeSpan.FromSeconds(5);
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepSettings), e => e.Field == "RestartInterval");
        r.RestartCount = -1;
        Assert.Contains(NewTaskValidator.Validate(r, NewTaskValidator.StepSettings), e => e.Field == "RestartCount");
    }

    [Fact]
    public void ExecutionLimitZero_MeansNoLimit()
    {
        var r = ValidRequest();
        r.ExecutionTimeLimit = TimeSpan.Zero;
        Assert.Empty(NewTaskValidator.Validate(r, NewTaskValidator.StepSettings));
    }
}
