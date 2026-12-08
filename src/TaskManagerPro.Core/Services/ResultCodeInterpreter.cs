using System.ComponentModel;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>
/// Traduce los códigos de resultado de las tareas a descripciones comprensibles.
/// Distingue códigos de estado del Programador, errores de Windows (HRESULT/Win32),
/// códigos NTSTATUS y códigos de salida de los programas ejecutados.
/// Para códigos desconocidos no inventa significados: muestra el valor original.
/// </summary>
public static class ResultCodeInterpreter
{
    private sealed record Known(ResultCodeKind Kind, ResultSeverity Severity, string Short, string Description, string Symbol);

    private static readonly Dictionary<uint, Known> KnownCodes = new()
    {
        // Éxito
        [0x0] = new(ResultCodeKind.Success, ResultSeverity.Success, "Correcto",
            "Ejecución completada correctamente según el código devuelto (0).", "S_OK"),

        // Estados informativos del Programador de tareas (SCHED_S_*)
        [0x41300] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "Preparada",
            "La tarea está preparada para ejecutarse en su próxima hora programada.", "SCHED_S_TASK_READY"),
        [0x41301] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "En ejecución",
            "La tarea se está ejecutando actualmente.", "SCHED_S_TASK_RUNNING"),
        [0x41302] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "Deshabilitada",
            "La tarea está deshabilitada.", "SCHED_S_TASK_DISABLED"),
        [0x41303] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.None, "Nunca ejecutada",
            "La tarea todavía no se ha ejecutado.", "SCHED_S_TASK_HAS_NOT_RUN"),
        [0x41304] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "Sin más ejecuciones",
            "No hay más ejecuciones programadas para esta tarea.", "SCHED_S_TASK_NO_MORE_RUNS"),
        [0x41305] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "No programada",
            "Faltan una o más propiedades necesarias para ejecutar la tarea según una programación.", "SCHED_S_TASK_NOT_SCHEDULED"),
        [0x41306] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Warning, "Finalizada por el usuario",
            "La última ejecución de la tarea fue detenida por un usuario o por el Programador de tareas.", "SCHED_S_TASK_TERMINATED"),
        [0x41307] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "Sin desencadenadores válidos",
            "La tarea no tiene desencadenadores, o los existentes están deshabilitados o incompletos.", "SCHED_S_TASK_NO_VALID_TRIGGERS"),
        [0x41308] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "Desencadenador de evento",
            "Los desencadenadores basados en eventos no tienen una hora de ejecución establecida.", "SCHED_S_EVENT_TRIGGER"),
        [0x4131B] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Warning, "Desencadenadores parciales",
            "La tarea se registró, pero no todos los desencadenadores especificados se iniciarán.", "SCHED_S_SOME_TRIGGERS_FAILED"),
        [0x4131C] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Warning, "Problema de inicio de sesión por lotes",
            "La tarea se registró, pero puede no iniciarse: la cuenta no tiene habilitado el inicio de sesión por lotes.", "SCHED_S_BATCH_LOGON_PROBLEM"),
        [0x41325] = new(ResultCodeKind.SchedulerStatus, ResultSeverity.Informational, "En cola",
            "Una instancia de la tarea está en cola y se ejecutará cuando sea posible.", "SCHED_S_TASK_QUEUED"),

        // Errores del Programador de tareas (SCHED_E_*)
        [0x80041309] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Desencadenador no encontrado",
            "No se encontró un desencadenador para la tarea.", "SCHED_E_TRIGGER_NOT_FOUND"),
        [0x8004130A] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Tarea incompleta",
            "Faltan una o más propiedades necesarias para ejecutar la tarea.", "SCHED_E_TASK_NOT_READY"),
        [0x8004130B] = new(ResultCodeKind.SchedulerError, ResultSeverity.Informational, "Sin instancias en ejecución",
            "No hay ninguna instancia en ejecución de la tarea.", "SCHED_E_TASK_NOT_RUNNING"),
        [0x8004130C] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Servicio no instalado",
            "El servicio Programador de tareas no está instalado en este equipo.", "SCHED_E_SERVICE_NOT_INSTALLED"),
        [0x8004130D] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "No se puede abrir la tarea",
            "No se puede abrir el objeto de la tarea.", "SCHED_E_CANNOT_OPEN_TASK"),
        [0x8004130E] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Tarea no válida",
            "El objeto no es un objeto de tarea válido.", "SCHED_E_INVALID_TASK"),
        [0x8004130F] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Credenciales no establecidas",
            "No se ha establecido la información de la cuenta (credenciales) de la tarea.", "SCHED_E_ACCOUNT_INFORMATION_NOT_SET"),
        [0x80041310] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Cuenta no encontrada",
            "No se encontró el nombre de la cuenta.", "SCHED_E_ACCOUNT_NAME_NOT_FOUND"),
        [0x80041311] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Base de datos de cuentas dañada",
            "Se detectó un error en la base de datos de información de cuentas del Programador de tareas.", "SCHED_E_ACCOUNT_DBASE_CORRUPT"),
        [0x80041314] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Opción de cuenta no compatible",
            "La opción de cuenta indicada no es compatible.", "SCHED_E_UNSUPPORTED_ACCOUNT_OPTION"),
        [0x80041315] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Servicio detenido",
            "El servicio Programador de tareas no se está ejecutando.", "SCHED_E_SERVICE_NOT_RUNNING"),
        [0x80041316] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML: nodo inesperado",
            "El XML de la tarea contiene un nodo inesperado.", "SCHED_E_UNEXPECTEDNODE"),
        [0x80041317] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML: espacio de nombres",
            "El XML de la tarea contiene un elemento o atributo de un espacio de nombres inesperado.", "SCHED_E_NAMESPACE"),
        [0x80041318] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML: valor no válido",
            "El XML de la tarea contiene un valor con formato incorrecto o fuera de rango.", "SCHED_E_INVALIDVALUE"),
        [0x80041319] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML: falta un elemento",
            "Falta un elemento o atributo obligatorio en el XML de la tarea.", "SCHED_E_MISSINGNODE"),
        [0x8004131A] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML mal formado",
            "El XML de la tarea está mal formado.", "SCHED_E_MALFORMEDXML"),
        [0x8004131D] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "XML: demasiados nodos",
            "El XML de la tarea contiene demasiados nodos del mismo tipo.", "SCHED_E_TOO_MANY_NODES"),
        [0x8004131E] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Fecha de finalización superada",
            "La tarea no se puede iniciar porque su fecha de finalización ya ha pasado.", "SCHED_E_PAST_END_BOUNDARY"),
        [0x8004131F] = new(ResultCodeKind.SchedulerError, ResultSeverity.Warning, "Ya en ejecución",
            "Ya hay una instancia de la tarea en ejecución.", "SCHED_E_ALREADY_RUNNING"),
        [0x80041320] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Usuario sin sesión iniciada",
            "La tarea no se ejecutará porque el usuario no ha iniciado sesión.", "SCHED_E_USER_NOT_LOGGED_ON"),
        [0x80041321] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Imagen de tarea dañada",
            "La imagen de la tarea está dañada o ha sido manipulada.", "SCHED_E_INVALID_TASK_HASH"),
        [0x80041322] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Servicio no disponible",
            "El servicio Programador de tareas no está disponible.", "SCHED_E_SERVICE_NOT_AVAILABLE"),
        [0x80041323] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Servicio ocupado",
            "El servicio Programador de tareas está demasiado ocupado para atender la solicitud. Inténtelo más tarde.", "SCHED_E_SERVICE_TOO_BUSY"),
        [0x80041324] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Ejecución restringida",
            "Se intentó ejecutar la tarea, pero no se ejecutó debido a una de las restricciones de su definición.", "SCHED_E_TASK_ATTEMPTED"),
        [0x80041326] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Tarea deshabilitada",
            "La tarea está deshabilitada.", "SCHED_E_TASK_DISABLED"),
        [0x80041327] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Incompatible con versiones anteriores",
            "La tarea contiene propiedades no compatibles con versiones anteriores del Programador de tareas.", "SCHED_E_TASK_NOT_V1_COMPAT"),
        [0x80041328] = new(ResultCodeKind.SchedulerError, ResultSeverity.Error, "Inicio manual no permitido",
            "La configuración de la tarea no permite iniciarla a petición.", "SCHED_E_START_ON_DEMAND"),

        // Errores de Windows (HRESULT_FROM_WIN32)
        [0x80070001] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Función incorrecta",
            "Error de Windows: función incorrecta (ERROR_INVALID_FUNCTION). Suele indicar un problema con el programa o los argumentos de la acción.", "ERROR_INVALID_FUNCTION"),
        [0x80070002] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Archivo no encontrado",
            "Error de Windows: no se encuentra el archivo especificado.", "ERROR_FILE_NOT_FOUND"),
        [0x80070003] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Ruta no encontrada",
            "Error de Windows: no se encuentra la ruta especificada.", "ERROR_PATH_NOT_FOUND"),
        [0x80070005] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Acceso denegado",
            "Error de Windows: acceso denegado.", "E_ACCESSDENIED"),
        [0x8007010B] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Directorio no válido",
            "Error de Windows: el nombre del directorio no es válido (revise el directorio de trabajo).", "ERROR_DIRECTORY"),
        [0x800704DD] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Sin sesión de usuario",
            "Error de Windows: la operación requiere que el usuario haya iniciado sesión.", "ERROR_NOT_LOGGED_ON"),
        [0x8007052E] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Credenciales incorrectas",
            "Error de Windows: nombre de usuario o contraseña incorrectos.", "ERROR_LOGON_FAILURE"),
        [0x80070569] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Tipo de inicio de sesión no concedido",
            "Error de Windows: el usuario no tiene concedido el tipo de inicio de sesión solicitado en este equipo.", "ERROR_LOGON_TYPE_NOT_GRANTED"),
        [0x800710E0] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Solicitud rechazada",
            "Error de Windows: el operador o el administrador ha rechazado la solicitud (a menudo por las condiciones o directivas de la tarea).", "ERROR_REQUEST_REFUSED"),
        [0x80070420] = new(ResultCodeKind.WindowsError, ResultSeverity.Warning, "Instancia ya en ejecución",
            "Error de Windows: ya se está ejecutando una instancia del servicio o de la tarea.", "ERROR_SERVICE_ALREADY_RUNNING"),
        [0x800706BA] = new(ResultCodeKind.WindowsError, ResultSeverity.Error, "Servidor RPC no disponible",
            "Error de Windows: el servidor RPC no está disponible.", "RPC_S_SERVER_UNAVAILABLE"),

        // NTSTATUS habituales como código de salida de procesos
        [0xC000013A] = new(ResultCodeKind.NtStatus, ResultSeverity.Warning, "Interrumpido (Ctrl+C)",
            "El proceso terminó por una interrupción Ctrl+C o el cierre de su consola (STATUS_CONTROL_C_EXIT).", "STATUS_CONTROL_C_EXIT"),
        [0xC0000142] = new(ResultCodeKind.NtStatus, ResultSeverity.Error, "Error al inicializar DLL",
            "El proceso no pudo iniciarse: falló la inicialización de una biblioteca (STATUS_DLL_INIT_FAILED).", "STATUS_DLL_INIT_FAILED"),
        [0xC0000005] = new(ResultCodeKind.NtStatus, ResultSeverity.Error, "Infracción de acceso",
            "El proceso terminó por una infracción de acceso a memoria (STATUS_ACCESS_VIOLATION).", "STATUS_ACCESS_VIOLATION"),
        [0xC0000409] = new(ResultCodeKind.NtStatus, ResultSeverity.Error, "Desbordamiento de búfer",
            "El proceso terminó al detectarse un desbordamiento de búfer de pila (STATUS_STACK_BUFFER_OVERRUN).", "STATUS_STACK_BUFFER_OVERRUN"),
        [0xC0000135] = new(ResultCodeKind.NtStatus, ResultSeverity.Error, "DLL no encontrada",
            "El proceso no pudo iniciarse porque falta una biblioteca necesaria (STATUS_DLL_NOT_FOUND).", "STATUS_DLL_NOT_FOUND"),
    };

    public static ResultCodeInfo Interpret(int code)
    {
        uint u = unchecked((uint)code);
        if (KnownCodes.TryGetValue(u, out var k))
            return new ResultCodeInfo(code, k.Kind, k.Severity, k.Short, k.Description, k.Symbol);

        // HRESULT_FROM_WIN32: 0x8007xxxx -> el mensaje oficial de Windows para el código Win32.
        if ((u & 0xFFFF0000) == 0x80070000)
        {
            int win32 = (int)(u & 0xFFFF);
            string? sys = TryGetSystemMessage(win32);
            return new ResultCodeInfo(code, ResultCodeKind.WindowsError, ResultSeverity.Error,
                "Error de Windows",
                sys is null
                    ? $"Error de Windows con código Win32 {win32}. No se dispone de una descripción del sistema."
                    : $"Error de Windows (Win32 {win32}): {sys}",
                $"WIN32_{win32}");
        }

        if ((u & 0xFFFF0000) == 0x80040000 && (u & 0xFF00) == 0x1300)
        {
            return new ResultCodeInfo(code, ResultCodeKind.SchedulerError, ResultSeverity.Error,
                "Error del Programador", "Código de error del Programador de tareas no documentado en esta aplicación.", string.Empty);
        }

        if ((u & 0xC0000000) == 0xC0000000)
        {
            return new ResultCodeInfo(code, ResultCodeKind.NtStatus, ResultSeverity.Error,
                "Error NTSTATUS", "Código de estado NTSTATUS de gravedad error. No se dispone de una descripción para este valor.", string.Empty);
        }

        if ((u & 0x80000000) == 0x80000000)
        {
            return new ResultCodeInfo(code, ResultCodeKind.Unknown, ResultSeverity.Error,
                "Código de error", "Código HRESULT de error no reconocido. Se muestra el valor original sin interpretar.", string.Empty);
        }

        if (code > 0 && code <= 0xFFFF)
        {
            return new ResultCodeInfo(code, ResultCodeKind.ApplicationExitCode, ResultSeverity.Warning,
                $"Código de salida {code}",
                $"El programa ejecutado terminó con el código de salida {code}. Su significado depende de la aplicación: no siempre indica un error.",
                string.Empty);
        }

        return new ResultCodeInfo(code, ResultCodeKind.Unknown, ResultSeverity.Warning,
            "Código desconocido", "Código no reconocido. Se muestra el valor original sin interpretar.", string.Empty);
    }

    /// <summary>
    /// true si el código debe contarse en "últimas ejecuciones con errores":
    /// errores reales y códigos de salida distintos de cero (avisos).
    /// </summary>
    public static bool IsProblem(int code)
    {
        var s = Interpret(code).Severity;
        return s is ResultSeverity.Error or ResultSeverity.Warning;
    }

    private static string? TryGetSystemMessage(int win32)
    {
        try
        {
            string msg = new Win32Exception(win32).Message;
            if (string.IsNullOrWhiteSpace(msg) || msg.Contains("Unknown error", StringComparison.OrdinalIgnoreCase)
                || msg.Contains("desconocido", StringComparison.OrdinalIgnoreCase))
                return null;
            return msg.Trim();
        }
        catch
        {
            return null;
        }
    }
}
