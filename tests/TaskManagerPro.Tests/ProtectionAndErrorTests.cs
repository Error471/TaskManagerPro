using System.Runtime.InteropServices;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;

namespace TaskManagerPro.Tests;

public class ProtectionTests
{
    [Theory]
    [InlineData(@"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan", "", true)]
    [InlineData(@"\MicrosoftEdgeUpdateTaskMachineUA", "", true)]
    [InlineData(@"\Tarea", "Microsoft Corporation", true)]
    [InlineData(@"\Tarea", "$(@%SystemRoot%\\system32\\x.dll,-1)", true)]
    [InlineData(@"\MisTareas\Copia", @"PC\ana", false)]
    [InlineData(@"\GoogleUpdateTaskMachineCore", "", false)]
    public void IsSystemTask_UsesPathAndAuthor(string path, string author, bool expected)
    {
        Assert.Equal(expected, TaskProtectionService.IsSystemTask(path, author));
    }

    [Fact]
    public void ProtectionEnabled_ByDefault_BlocksSystemTasks()
    {
        var p = new TaskProtectionService(new InMemorySettings());
        Assert.True(p.IsProtected(@"\Microsoft\Windows\X", null));
        var ex = Assert.Throws<TaskProtectedException>(() => p.EnsureAllowed(@"\Microsoft\Windows\X", null, TaskOperation.Delete));
        Assert.Equal(TaskOperation.Delete, ex.Operation);
        Assert.Equal(@"\Microsoft\Windows\X", ex.TaskPath);
    }

    [Fact]
    public void NonSystemTasks_AreNeverBlocked()
    {
        var p = new TaskProtectionService(new InMemorySettings());
        p.EnsureAllowed(@"\MisTareas\Copia", @"PC\ana", TaskOperation.Delete);
        Assert.False(p.IsProtected(@"\MisTareas\Copia", @"PC\ana"));
    }

    [Fact]
    public void DisabledProtection_AllowsButRequiresExtraConfirmation()
    {
        var settings = new InMemorySettings();
        settings.Current.SystemProtectionEnabled = false;
        var p = new TaskProtectionService(settings);
        p.EnsureAllowed(@"\Microsoft\Windows\X", null, TaskOperation.Disable);
        Assert.True(p.RequiresExtraConfirmation(@"\Microsoft\Windows\X", null));
        Assert.False(p.RequiresExtraConfirmation(@"\MisTareas\Copia", null));
    }

    [Fact]
    public void MarkingAsCustom_DoesNotRemoveProtection()
    {
        var settings = new InMemorySettings();
        settings.Current.CustomTaskPaths.Add(@"\Microsoft\Windows\X");
        var classifier = new TaskClassificationService(settings);
        var protection = new TaskProtectionService(settings);
        Assert.Equal(TaskOrigin.Custom, classifier.Classify(TestData.Task(@"\Microsoft\Windows\X")));
        Assert.True(protection.IsProtected(@"\Microsoft\Windows\X", null));
    }

    [Fact]
    public void ClassificationRule_DoesNotRemoveProtection()
    {
        var settings = new InMemorySettings();
        settings.Current.ClassificationRules.Add(new ClassificationRule { Field = RuleField.Path, Pattern = @"\Microsoft\*", Origin = TaskOrigin.Custom });
        Assert.True(new TaskProtectionService(settings).IsProtected(@"\Microsoft\Windows\X", null));
    }
}

public class ErrorTranslatorTests
{
    [Fact]
    public void AccessDenied_IsPermissionProblem_InSpanish()
    {
        var e = ErrorTranslator.Translate(new UnauthorizedAccessException("Access is denied."));
        Assert.True(e.IsPermissionProblem);
        Assert.Equal("Acceso denegado", e.Title);
        Assert.Contains("permisos", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ComAccessDenied_IsTranslated()
    {
        var e = ErrorTranslator.Translate(new COMException("x", unchecked((int)0x80070005)));
        Assert.True(e.IsPermissionProblem);
    }

    [Fact]
    public void ServiceUnavailable_IsTranslated()
    {
        var e = ErrorTranslator.Translate(new COMException("rpc", unchecked((int)0x800706BA)));
        Assert.Equal("Servicio no disponible", e.Title);
    }

    [Fact]
    public void ProtectedTask_IsTranslated()
    {
        var e = ErrorTranslator.Translate(new TaskProtectedException(@"\Microsoft\X", TaskOperation.Run));
        Assert.Equal("Tarea protegida", e.Title);
        Assert.Contains(@"\Microsoft\X", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void NotFound_IsTranslated()
    {
        Assert.Equal("Tarea no encontrada", ErrorTranslator.Translate(new TaskNotFoundException(@"\X")).Title);
    }

    [Fact]
    public void AggregateException_IsUnwrapped()
    {
        var e = ErrorTranslator.Translate(new AggregateException(new UnauthorizedAccessException()));
        Assert.True(e.IsPermissionProblem);
    }

    [Fact]
    public void UnknownHResult_ShowsHexCode()
    {
        var e = ErrorTranslator.Translate(new COMException("?", unchecked((int)0x8ABC0001)));
        Assert.Contains("0x8ABC0001", e.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TechnicalDetails_IncludeTypeContextAndCode()
    {
        var e = ErrorTranslator.Translate(new COMException("fallo", unchecked((int)0x80070002)), "Ejecutar «\\X»");
        Assert.Contains("COMException", e.TechnicalDetails, StringComparison.Ordinal);
        Assert.Contains("Ejecutar", e.TechnicalDetails, StringComparison.Ordinal);
        Assert.Contains("0x80070002", e.TechnicalDetails, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GenericException_NeverReturnsEmptyMessage()
    {
        var e = ErrorTranslator.Translate(new InvalidOperationException("algo"));
        Assert.False(string.IsNullOrWhiteSpace(e.Title));
        Assert.False(string.IsNullOrWhiteSpace(e.Message));
    }
}
