using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class ActionCommandBuilderTests
{
    [Theory]
    [InlineData("simple", "simple")]
    [InlineData("con espacios", "\"con espacios\"")]
    [InlineData("\"ya entre comillas\"", "\"ya entre comillas\"")]
    [InlineData("a&b", "\"a&b\"")]
    [InlineData("", "\"\"")]
    public void Quote_AddsQuotesOnlyWhenNeeded(string input, string expected)
    {
        Assert.Equal(expected, ActionCommandBuilder.Quote(input));
    }

    [Fact]
    public void Executable_IsRegisteredDirectly_WithDefaultWorkingDirectory()
    {
        var a = ActionCommandBuilder.Build(new NewActionSpec
        {
            Kind = ActionKind.Executable,
            TargetPath = @"""C:\Program Files\App\app.exe""",
            Arguments = "--modo silencioso",
        });
        Assert.Equal(@"C:\Program Files\App\app.exe", a.Program);
        Assert.Equal("--modo silencioso", a.Arguments);
        Assert.Equal(@"C:\Program Files\App", a.WorkingDirectory);
    }

    [Theory]
    [InlineData(ActionKind.Batch, @"C:\Mis Scripts\copia.bat")]
    [InlineData(ActionKind.Cmd, @"C:\Mis Scripts\copia.cmd")]
    public void BatchAndCmd_UseCmdWithDoubleQuoting(ActionKind kind, string script)
    {
        var a = ActionCommandBuilder.Build(new NewActionSpec { Kind = kind, TargetPath = script, Arguments = "uno \"dos tres\"" });
        Assert.Equal(ActionCommandBuilder.CmdPath, a.Program);
        Assert.Equal($"/c \"\"{script}\" uno \"dos tres\"\"", a.Arguments);
    }

    [Fact]
    public void PowerShell_UsesFileParameter_AndNeverBypassesExecutionPolicy()
    {
        var a = ActionCommandBuilder.Build(new NewActionSpec
        {
            Kind = ActionKind.PowerShell,
            TargetPath = @"C:\Mis Scripts\tarea.ps1",
            Arguments = "-Modo Rapido",
        });
        Assert.Equal(ActionCommandBuilder.WindowsPowerShellPath, a.Program);
        Assert.Equal(@"-NoProfile -NonInteractive -File ""C:\Mis Scripts\tarea.ps1"" -Modo Rapido", a.Arguments);
        Assert.DoesNotContain("ExecutionPolicy", a.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Bypass", a.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void PowerShell_UsesSelectedInterpreter()
    {
        var a = ActionCommandBuilder.Build(new NewActionSpec
        {
            Kind = ActionKind.PowerShell,
            TargetPath = @"C:\s\t.ps1",
            InterpreterPath = @"C:\Program Files\PowerShell\7\pwsh.exe",
        });
        Assert.Equal(@"C:\Program Files\PowerShell\7\pwsh.exe", a.Program);
    }

    [Fact]
    public void Python_UsesExplicitInterpreter_AndQuotesScript()
    {
        var a = ActionCommandBuilder.Build(new NewActionSpec
        {
            Kind = ActionKind.Python,
            TargetPath = @"C:\Mis Scripts\proceso.py",
            InterpreterPath = @"C:\Python312\python.exe",
            Arguments = "--dias 7",
            WorkingDirectory = @"D:\Datos",
        });
        Assert.Equal(@"C:\Python312\python.exe", a.Program);
        Assert.Equal(@"""C:\Mis Scripts\proceso.py"" --dias 7", a.Arguments);
        Assert.Equal(@"D:\Datos", a.WorkingDirectory);
    }

    [Fact]
    public void Preview_QuotesProgram()
    {
        var preview = ActionCommandBuilder.Preview(new ResolvedAction(@"C:\Program Files\x.exe", "-a", ""));
        Assert.Equal(@"""C:\Program Files\x.exe"" -a", preview);
    }

    [Theory]
    [InlineData("a.exe", ActionKind.Executable)]
    [InlineData("a.BAT", ActionKind.Batch)]
    [InlineData("a.cmd", ActionKind.Cmd)]
    [InlineData("a.ps1", ActionKind.PowerShell)]
    [InlineData("a.pyw", ActionKind.Python)]
    [InlineData("a.vbs", ActionKind.Other)]
    public void DetectKind_ByExtension(string file, ActionKind expected)
    {
        Assert.Equal(expected, ActionCommandBuilder.DetectKind(file));
    }
}
