using System.Runtime.InteropServices;
using System.Text;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>Error traducido a un mensaje comprensible en español, con los detalles técnicos aparte.</summary>
public sealed record TranslatedError(string Title, string Message, string TechnicalDetails, bool IsPermissionProblem);

/// <summary>Traducción centralizada de excepciones a mensajes para el usuario.</summary>
public static class ErrorTranslator
{
    public static TranslatedError Translate(Exception ex, string? context = null)
    {
        var inner = Unwrap(ex);
        string details = BuildDetails(ex, context);
        uint hr = (uint)inner.HResult;

        return inner switch
        {
            TaskProtectedException p => new("Tarea protegida",
                $"La tarea «{p.TaskPath}» pertenece a Microsoft o al sistema y está protegida. " +
                "Puede consultarla, pero las operaciones que la modifican están bloqueadas. " +
                "La protección puede desactivarse en Configuración > Tareas (no recomendado).", details, false),

            TaskNotFoundException nf => new("Tarea no encontrada",
                $"La tarea «{nf.TaskPath}» ya no existe. Es posible que se haya eliminado desde otra aplicación.", details, false),

            TaskAlreadyExistsException ae => new("La tarea ya existe",
                $"Ya existe una tarea con la ruta «{ae.TaskPath}».", details, false),

            SchedulerUnavailableException su => new("Servicio no disponible", su.Message, details, false),

            TaskVerificationException tv => new("Operación no confirmada", tv.Message, details, false),

            UnauthorizedAccessException => new("Acceso denegado",
                "No se dispone de permisos suficientes para realizar esta operación sobre la tarea. " +
                "Algunas tareas tienen restricciones de seguridad propias incluso para administradores.", details, true),

            FileNotFoundException or DirectoryNotFoundException => new("No encontrado",
                "El elemento solicitado no existe. Es posible que la tarea o la carpeta se hayan eliminado durante la operación.", details, false),

            ArgumentException ae2 => new("Datos no válidos", ae2.Message, details, false),

            OperationCanceledException => new("Operación cancelada", "La operación se ha cancelado.", details, false),

            IOException io => new("Error de archivo", $"No se pudo acceder al archivo: {io.Message}", details, false),

            COMException or InvalidComObjectException => TranslateHResult(hr, details),

            _ when (hr & 0xFFFF0000) is 0x80070000 or 0x80040000 => TranslateHResult(hr, details),

            _ => new("Error inesperado", inner.Message, details, false),
        };
    }

    private static TranslatedError TranslateHResult(uint hr, string details)
    {
        switch (hr)
        {
            case 0x80070005:
                return new("Acceso denegado",
                    "No se dispone de permisos suficientes para realizar esta operación. Algunas tareas tienen restricciones de seguridad propias incluso para administradores.",
                    details, true);
            case 0x80070002:
            case 0x80070003:
                return new("No encontrado",
                    "La tarea o la carpeta indicada no existe. Es posible que se haya eliminado durante la operación.", details, false);
            case 0x8007052E:
                return new("Credenciales incorrectas", "El nombre de usuario o la contraseña no son correctos.", details, false);
            case 0x80070569:
                return new("Inicio de sesión no permitido",
                    "La cuenta indicada no tiene concedido el derecho de inicio de sesión como proceso por lotes en este equipo.", details, false);
            case 0x800706BA:
            case 0x800706BE:
            case 0x80041315:
            case 0x80041322:
                return new("Servicio no disponible",
                    "El servicio Programador de tareas de Windows no está disponible. Compruebe que se está ejecutando.", details, false);
            case 0x80041316:
            case 0x80041317:
            case 0x80041318:
            case 0x80041319:
            case 0x8004131A:
            case 0x8004131D:
            case 0x80041327:
                return new("Configuración incompatible",
                    "Windows ha rechazado la definición de la tarea: " + ResultCodeInterpreter.Interpret(unchecked((int)hr)).Description, details, false);
            case 0x800700B7:
                return new("La tarea ya existe", "Ya existe una tarea o carpeta con ese nombre.", details, false);
            case 0x80070534:
                return new("Cuenta no encontrada", "No se encuentra la cuenta de usuario indicada.", details, false);
        }

        var info = ResultCodeInterpreter.Interpret(unchecked((int)hr));
        return new(info.ShortText, $"{info.Description} (código {info.Hex})", details, false);
    }

    private static Exception Unwrap(Exception ex)
    {
        while (ex is AggregateException { InnerExceptions.Count: 1 } ag) ex = ag.InnerExceptions[0];
        while (ex is System.Reflection.TargetInvocationException { InnerException: { } i }) ex = i;
        return ex;
    }

    public static string BuildDetails(Exception ex, string? context = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Task Manager Pro - {DateTime.Now:dd/MM/yyyy HH:mm:ss}");
        if (!string.IsNullOrEmpty(context)) sb.AppendLine($"Contexto: {context}");
        var e = ex;
        int depth = 0;
        while (e is not null && depth++ < 6)
        {
            sb.AppendLine($"{e.GetType().FullName} (HRESULT 0x{e.HResult:X8})");
            sb.AppendLine(LoggingService.Redact(e.Message));
            if (e.StackTrace is { } st) sb.AppendLine(st);
            e = e.InnerException;
            if (e is not null) sb.AppendLine("--- Excepción interna ---");
        }
        return sb.ToString();
    }
}
