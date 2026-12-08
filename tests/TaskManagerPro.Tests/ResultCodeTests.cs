using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class ResultCodeTests
{
    [Fact]
    public void Zero_IsSuccess()
    {
        var r = ResultCodeInterpreter.Interpret(0);
        Assert.Equal(ResultSeverity.Success, r.Severity);
        Assert.Equal(ResultCodeKind.Success, r.Kind);
        Assert.Equal("Correcto", r.ShortText);
        Assert.Equal("0x0", r.Hex);
    }

    [Theory]
    [InlineData(0x41301, "En ejecución", ResultSeverity.Informational)]
    [InlineData(0x41303, "Nunca ejecutada", ResultSeverity.None)]
    [InlineData(0x41306, "Finalizada por el usuario", ResultSeverity.Warning)]
    [InlineData(0x41325, "En cola", ResultSeverity.Informational)]
    public void SchedulerStatusCodes_AreRecognised(int code, string shortText, ResultSeverity severity)
    {
        var r = ResultCodeInterpreter.Interpret(code);
        Assert.Equal(ResultCodeKind.SchedulerStatus, r.Kind);
        Assert.Equal(shortText, r.ShortText);
        Assert.Equal(severity, r.Severity);
    }

    [Theory]
    [InlineData(unchecked((int)0x80070002))]
    [InlineData(unchecked((int)0x80070005))]
    public void Win32HResults_AreWindowsErrors(int code)
    {
        var r = ResultCodeInterpreter.Interpret(code);
        Assert.Equal(ResultCodeKind.WindowsError, r.Kind);
        Assert.Equal(ResultSeverity.Error, r.Severity);
        Assert.False(string.IsNullOrWhiteSpace(r.Description));
    }

    [Fact]
    public void SchedulerErrors_AreRecognised()
    {
        var r = ResultCodeInterpreter.Interpret(ResultCodes.SCHED_E_ALREADY_RUNNING);
        Assert.Equal(ResultCodeKind.SchedulerError, r.Kind);
        Assert.Equal("Ya en ejecución", r.ShortText);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(255)]
    public void SmallPositiveCodes_AreApplicationExitCodes(int code)
    {
        var r = ResultCodeInterpreter.Interpret(code);
        Assert.Equal(ResultCodeKind.ApplicationExitCode, r.Kind);
        Assert.Equal(ResultSeverity.Warning, r.Severity);
        Assert.Contains(code.ToString(System.Globalization.CultureInfo.InvariantCulture), r.ShortText, StringComparison.Ordinal);
    }

    [Fact]
    public void NtStatus_IsRecognised()
    {
        var r = ResultCodeInterpreter.Interpret(unchecked((int)0xC0000005));
        Assert.Equal(ResultCodeKind.NtStatus, r.Kind);
        Assert.Equal("STATUS_ACCESS_VIOLATION", r.SymbolicName);
    }

    [Fact]
    public void UnknownNegativeCode_ShowsHexAndDecimal()
    {
        int code = unchecked((int)0x8ABCDEF0);
        var r = ResultCodeInterpreter.Interpret(code);
        Assert.Equal(ResultSeverity.Error, r.Severity);
        Assert.Equal("0x8ABCDEF0", r.Hex);
        Assert.Contains("0x8ABCDEF0", r.HexAndDecimal, StringComparison.Ordinal);
        Assert.Contains(code.ToString(System.Globalization.CultureInfo.InvariantCulture), r.HexAndDecimal, StringComparison.Ordinal);
        Assert.Contains(((uint)code).ToString(System.Globalization.CultureInfo.InvariantCulture), r.HexAndDecimal, StringComparison.Ordinal);
    }

    [Fact]
    public void UnknownLargePositiveCode_IsUnknown()
    {
        var r = ResultCodeInterpreter.Interpret(0x00123456);
        Assert.Equal(ResultCodeKind.Unknown, r.Kind);
        Assert.Equal("0x123456 (1193046)", r.HexAndDecimal);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(0x41301, false)]
    [InlineData(0x41303, false)]
    [InlineData(1, true)]
    [InlineData(unchecked((int)0x80070002), true)]
    public void IsProblem_MatchesSeverity(int code, bool expected)
    {
        Assert.Equal(expected, ResultCodeInterpreter.IsProblem(code));
    }
}
