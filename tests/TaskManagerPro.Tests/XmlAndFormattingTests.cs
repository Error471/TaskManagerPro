using TaskManagerPro.Core.Helpers;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class TaskXmlParserTests
{
    private const string SampleXml = """
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo>
            <Date>2026-01-15T10:30:00</Date>
            <Author>PC\ana</Author>
            <Description>Copia de seguridad</Description>
            <Source>Task Manager Pro</Source>
            <URI>\MisTareas\Copia</URI>
          </RegistrationInfo>
          <Triggers>
            <CalendarTrigger>
              <StartBoundary>2026-01-16T02:00:00</StartBoundary>
              <Enabled>true</Enabled>
              <ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay>
            </CalendarTrigger>
            <LogonTrigger><Enabled>true</Enabled></LogonTrigger>
          </Triggers>
          <Principals>
            <Principal id="Author">
              <UserId>PC\ana</UserId>
              <LogonType>InteractiveToken</LogonType>
              <RunLevel>HighestAvailable</RunLevel>
            </Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>true</DisallowStartIfOnBatteries>
            <Hidden>true</Hidden>
            <ExecutionTimeLimit>PT2H</ExecutionTimeLimit>
          </Settings>
          <Actions Context="Author">
            <Exec>
              <Command>C:\Herramientas\robocopy.exe</Command>
              <Arguments>C:\Docs D:\Backup /MIR</Arguments>
              <WorkingDirectory>C:\Herramientas</WorkingDirectory>
            </Exec>
          </Actions>
        </Task>
        """;

    [Fact]
    public void ParseSummary_ReadsMetadataActionsAndTriggers()
    {
        var s = TaskXmlParser.ParseSummary(SampleXml);
        Assert.Equal(@"PC\ana", s.Author);
        Assert.Equal("Copia de seguridad", s.Description);
        Assert.Equal("Task Manager Pro", s.Source);
        Assert.True(s.Hidden);
        Assert.Equal(@"PC\ana", s.UserId);
        Assert.Equal(2, s.TriggerCount);
        Assert.True(s.HasTimeBasedTrigger);
        Assert.Equal(new DateTime(2026, 1, 15, 10, 30, 0), s.Date);
        var a = Assert.Single(s.Actions);
        Assert.Equal(@"C:\Herramientas\robocopy.exe", a.Path);
        Assert.Equal(@"C:\Docs D:\Backup /MIR", a.Arguments);
    }

    [Fact]
    public void ParseSummary_OnlyLogonTrigger_IsNotTimeBased()
    {
        string xml = SampleXml.Replace("<CalendarTrigger>", "<!--").Replace("</CalendarTrigger>", "-->");
        var s = TaskXmlParser.ParseSummary(xml);
        Assert.False(s.HasTimeBasedTrigger);
        Assert.Equal(1, s.TriggerCount);
    }

    [Fact]
    public void ParseDetails_ProducesSpanishDescriptions()
    {
        var info = TestData.Task(@"\MisTareas\Copia");
        var d = TaskXmlParser.ParseDetails(info, SampleXml, 0);
        Assert.Equal("1.4", d.Version);
        Assert.Equal("Privilegios más altos", d.RunLevel);
        Assert.Equal(2, d.Triggers.Count);
        Assert.Single(d.Actions);
        Assert.Equal(@"C:\Herramientas", d.Actions[0].WorkingDirectory);
        Assert.NotEmpty(d.Conditions);
        Assert.NotEmpty(d.Settings);
        Assert.All(d.Triggers, t => Assert.False(string.IsNullOrWhiteSpace(t.Description)));
    }

    [Fact]
    public void InvalidXml_Throws()
    {
        Assert.ThrowsAny<Exception>(() => TaskXmlParser.ParseSummary("<no-es-una-tarea"));
    }
}

public class FormattingTests
{
    [Fact]
    public void DateTime_UsesSpanishFormat()
    {
        Assert.Equal("05/03/2026 07:08:09", Formatting.FormatDateTime(new DateTime(2026, 3, 5, 7, 8, 9)));
    }

    [Theory]
    [InlineData("PT0S", "Sin límite")]
    [InlineData("PT72H", "3 días")]
    [InlineData("PT1H30M", "1 hora y 30 minutos")]
    public void IsoDurations_AreReadable(string iso, string expected)
    {
        Assert.Equal(expected, Formatting.FormatIsoDuration(iso));
    }

    [Theory]
    [InlineData(1999, 11, 30)]
    [InlineData(1899, 12, 30)]
    [InlineData(1, 1, 1)]
    public void SentinelDates_AreTreatedAsNoValue(int y, int m, int d)
    {
        Assert.Null(TaskSchedulerService.Normalize(new DateTime(y, m, d)));
    }

    [Fact]
    public void RealDates_AreKept()
    {
        var now = new DateTime(2026, 12, 8, 12, 0, 0);
        Assert.Equal(now, TaskSchedulerService.Normalize(now));
        Assert.Null(TaskSchedulerService.Normalize(DateTime.MaxValue));
    }

    [Fact]
    public void Redact_HidesSecrets()
    {
        string r = LoggingService.Redact("conexión password=Secreto123 token: abcdef");
        Assert.DoesNotContain("Secreto123", r, StringComparison.Ordinal);
        Assert.DoesNotContain("abcdef", r, StringComparison.Ordinal);
    }
}
