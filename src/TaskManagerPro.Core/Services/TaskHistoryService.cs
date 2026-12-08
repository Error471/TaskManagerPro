using System.Diagnostics.Eventing.Reader;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>
/// Lee el historial de una tarea en el registro Microsoft-Windows-TaskScheduler/Operational.
/// Nunca habilita el historial automáticamente: si está deshabilitado o no es accesible,
/// lo indica sin mostrar datos inventados. Los resultados se paginan.
/// </summary>
public sealed class TaskHistoryService
{
    public const string LogName = "Microsoft-Windows-TaskScheduler/Operational";
    public const int MaxEvents = 2000;

    public static bool? IsHistoryEnabled()
    {
        try
        {
            using var cfg = new EventLogConfiguration(LogName);
            return cfg.IsEnabled;
        }
        catch
        {
            return null;
        }
    }

    public Task<TaskHistoryPage> GetPageAsync(string taskPath, int skip, int take, CancellationToken ct = default) =>
        System.Threading.Tasks.Task.Run(() => GetPage(taskPath, skip, take, ct), ct);

    public static string BuildQuery(string taskPath)
    {
        // XPath 1.0 no admite secuencias de escape: se elige el delimitador que no aparezca en la ruta.
        string literal = taskPath.Contains('\'') ? $"\"{taskPath}\"" : $"'{taskPath}'";
        return $"*[EventData[Data[@Name='TaskName']={literal}]]";
    }

    private static TaskHistoryPage GetPage(string taskPath, int skip, int take, CancellationToken ct)
    {
        bool? enabled = IsHistoryEnabled();
        string? notice = enabled == false
            ? "El historial de tareas de Windows está deshabilitado. Puede habilitarlo desde el Programador de tareas " +
              "(menú Acción > Habilitar historial de todas las tareas). Task Manager Pro no lo habilita automáticamente. " +
              "Se muestran, si existen, los eventos registrados anteriormente."
            : null;

        if (taskPath.Contains('\'') && taskPath.Contains('"'))
            return new TaskHistoryPage { Events = [], Unavailable = "No se puede consultar el historial de una tarea cuyo nombre contiene comillas simples y dobles." };

        var events = new List<TaskHistoryEvent>(take);
        bool hasMore = false;
        try
        {
            var query = new EventLogQuery(LogName, PathType.LogName, BuildQuery(taskPath)) { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            int index = 0;
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                using var record = reader.ReadEvent();
                if (record is null) break;
                if (index++ < skip) continue;
                if (events.Count >= take || index > MaxEvents)
                {
                    hasMore = index <= MaxEvents;
                    break;
                }
                events.Add(Convert(record));
            }
        }
        catch (UnauthorizedAccessException)
        {
            return new TaskHistoryPage { Events = [], Unavailable = "No se dispone de permisos para leer el registro de eventos del Programador de tareas." };
        }
        catch (EventLogNotFoundException)
        {
            return new TaskHistoryPage { Events = [], Unavailable = "El registro de eventos del Programador de tareas no existe en este equipo." };
        }
        catch (EventLogException ex)
        {
            return new TaskHistoryPage { Events = [], Unavailable = "No se pudo consultar el historial: " + ex.Message };
        }

        if (events.Count == 0 && skip == 0)
        {
            return new TaskHistoryPage
            {
                Events = [],
                Unavailable = notice ?? "No hay eventos registrados para esta tarea en el historial de Windows.",
            };
        }
        return new TaskHistoryPage { Events = events, HasMore = hasMore, Unavailable = notice };
    }

    private static TaskHistoryEvent Convert(EventRecord r)
    {
        string description;
        try
        {
            description = r.FormatDescription() ?? string.Empty;
        }
        catch
        {
            description = string.Empty;
        }
        if (string.IsNullOrWhiteSpace(description))
        {
            try
            {
                description = string.Join(" | ", r.Properties.Select(p => p.Value?.ToString()));
            }
            catch
            {
                description = "(Sin descripción disponible)";
            }
        }

        return new TaskHistoryEvent(
            r.TimeCreated,
            r.Id,
            LevelName(r.Level),
            Category(r.Id),
            description.Trim(),
            r.ActivityId?.ToString() ?? string.Empty);
    }

    public static string LevelName(byte? level) => level switch
    {
        1 => "Crítico",
        2 => "Error",
        3 => "Advertencia",
        4 or 0 => "Información",
        5 => "Detallado",
        _ => "Desconocido",
    };

    public static string Category(int id) => id switch
    {
        100 => "Tarea iniciada",
        101 => "Error al iniciar la tarea",
        102 => "Tarea completada",
        103 => "Error al iniciar la acción",
        106 => "Tarea registrada",
        107 => "Desencadenada por programación",
        108 => "Desencadenada por evento",
        109 => "Desencadenada por registro",
        110 => "Iniciada por el usuario",
        111 => "Tarea finalizada",
        118 => "Desencadenada al iniciar el equipo",
        119 => "Desencadenada al iniciar sesión",
        129 => "Proceso creado",
        140 => "Tarea actualizada",
        141 => "Tarea eliminada",
        142 => "Tarea deshabilitada",
        200 => "Acción iniciada",
        201 => "Acción completada",
        202 => "Error en la acción",
        203 => "Error al iniciar la acción",
        322 => "Solicitud ignorada (instancia en ejecución)",
        325 => "Instancia en cola",
        326 => "No iniciada (equipo con batería)",
        328 => "Detenida (equipo con batería)",
        329 => "Detenida por tiempo de espera",
        330 => "Detenida por el usuario",
        332 => "No iniciada (usuario sin sesión)",
        _ => "Evento",
    };
}
