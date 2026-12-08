using System.Text.RegularExpressions;
using System.Xml.Linq;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Helpers;

/// <summary>
/// Analiza el XML de definición de una tarea (esquema Task Scheduler 2.0).
/// Trabaja sobre texto, por lo que es seguro en cualquier hilo y no retiene objetos COM.
/// Los valores ausentes se interpretan con los valores predeterminados documentados por Windows.
/// </summary>
public static partial class TaskXmlParser
{
    /// <summary>Metadatos ligeros necesarios para el listado y la búsqueda.</summary>
    public sealed record Summary(
        string Author,
        string AuthorRaw,
        string Description,
        string Source,
        string Uri,
        DateTime? Date,
        bool Hidden,
        string UserId,
        IReadOnlyList<TaskActionInfo> Actions,
        bool HasTimeBasedTrigger,
        int TriggerCount);

    private static readonly string[] TimeTriggers = ["TimeTrigger", "CalendarTrigger"];

    public static XDocument Load(string xml) => XDocument.Parse(xml, LoadOptions.None);

    public static Summary ParseSummary(string xml)
    {
        var doc = Load(xml);
        var root = doc.Root ?? throw new FormatException("XML de tarea vacío.");
        var reg = Child(root, "RegistrationInfo");
        var settings = Child(root, "Settings");
        var principal = Child(Child(root, "Principals"), "Principal");

        string authorRaw = Text(reg, "Author");
        var triggers = Children(Child(root, "Triggers")).ToList();
        bool timeBased = triggers.Any(t => TimeTriggers.Contains(t.Name.LocalName) && Bool(t, "Enabled", true));

        return new Summary(
            IndirectStrings.Resolve(authorRaw),
            authorRaw,
            IndirectStrings.Resolve(Text(reg, "Description")),
            IndirectStrings.Resolve(Text(reg, "Source")),
            Text(reg, "URI"),
            Formatting.ParseBoundary(Text(reg, "Date")),
            Bool(settings, "Hidden", false),
            Text(principal, "UserId") is { Length: > 0 } uid ? uid : Text(principal, "GroupId"),
            ParseActionSummaries(Child(root, "Actions")),
            timeBased,
            triggers.Count);
    }

    private static List<TaskActionInfo> ParseActionSummaries(XElement? actions)
    {
        var list = new List<TaskActionInfo>();
        foreach (var a in Children(actions))
        {
            switch (a.Name.LocalName)
            {
                case "Exec":
                    list.Add(new TaskActionInfo("Exec", Text(a, "Command"), Text(a, "Arguments"), Text(a, "WorkingDirectory")));
                    break;
                case "ComHandler":
                    list.Add(new TaskActionInfo("COM", Text(a, "ClassId"), Text(a, "Data"), string.Empty));
                    break;
                case "SendEmail":
                    list.Add(new TaskActionInfo("Correo", Text(a, "To"), Text(a, "Subject"), string.Empty));
                    break;
                case "ShowMessage":
                    list.Add(new TaskActionInfo("Mensaje", Text(a, "Title"), Text(a, "Body"), string.Empty));
                    break;
                default:
                    list.Add(new TaskActionInfo(a.Name.LocalName, string.Empty, string.Empty, string.Empty));
                    break;
            }
        }
        return list;
    }

    /// <summary>Construye el detalle completo de la tarea a partir de su XML.</summary>
    public static TaskDetails ParseDetails(ScheduledTaskInfo info, string xml, int runningInstances)
    {
        var doc = Load(xml);
        var root = doc.Root!;
        var reg = Child(root, "RegistrationInfo");
        var principal = Child(Child(root, "Principals"), "Principal");
        var settings = Child(root, "Settings");

        return new TaskDetails
        {
            Info = info,
            Xml = xml,
            Version = root.Attribute("version")?.Value ?? string.Empty,
            Documentation = Text(reg, "Documentation"),
            SecurityDescriptor = Text(reg, "SecurityDescriptor"),
            PrincipalUserId = IndirectStrings.ResolveAccount(Text(principal, "UserId")),
            PrincipalGroupId = IndirectStrings.ResolveAccount(Text(principal, "GroupId")),
            PrincipalDisplayName = IndirectStrings.Resolve(Text(principal, "DisplayName")),
            LogonType = DescribeLogonType(Text(principal, "LogonType"), principal),
            RunLevel = Text(principal, "RunLevel") == "HighestAvailable" ? "Privilegios más altos" : "Privilegios mínimos (estándar)",
            RequiredPrivileges = Children(Child(principal, "RequiredPrivileges")).Select(e => e.Value.Trim()).ToList(),
            Triggers = Children(Child(root, "Triggers")).Select(ParseTrigger).ToList(),
            Actions = Children(Child(root, "Actions")).Select(ParseAction).ToList(),
            Conditions = ParseConditions(settings),
            Settings = ParseSettings(settings),
            RunningInstances = runningInstances,
        };
    }

    public static string DescribeLogonType(string logonType, XElement? principal = null) => logonType switch
    {
        "InteractiveToken" => "Solo cuando el usuario ha iniciado sesión",
        "Password" => "Tanto si el usuario inició sesión como si no (contraseña almacenada)",
        "S4U" => "Tanto si el usuario inició sesión como si no (sin almacenar contraseña)",
        "ServiceAccount" => "Cuenta de servicio",
        "Group" => "Miembros del grupo con sesión iniciada",
        "InteractiveTokenOrPassword" => "Token interactivo o contraseña",
        "None" => "Sin tipo de inicio de sesión",
        "" when principal is not null && Text(principal, "GroupId").Length > 0 => "Miembros del grupo con sesión iniciada",
        "" => "Solo cuando el usuario ha iniciado sesión (predeterminado)",
        _ => logonType,
    };

    // ------------------------------------------------------------------ Desencadenadores

    private static TriggerDetail ParseTrigger(XElement t)
    {
        string kind = t.Name.LocalName;
        var extra = new List<KeyValueItem>();
        string description;
        string startText = Formatting.FormatBoundary(Text(t, "StartBoundary"));
        string time = Formatting.ParseBoundary(Text(t, "StartBoundary"))?.ToString("HH:mm:ss", Formatting.Spanish) ?? string.Empty;
        string at = time.Length > 0 ? $" a las {time}" : string.Empty;
        string displayKind;

        switch (kind)
        {
            case "TimeTrigger":
                displayKind = "Una vez";
                description = startText.Length > 0 ? $"Una vez, el {startText}" : "Una vez";
                break;
            case "CalendarTrigger":
                (displayKind, description) = DescribeCalendar(t, at);
                break;
            case "BootTrigger":
                displayKind = "Al iniciar Windows";
                description = "Al iniciar el sistema";
                break;
            case "LogonTrigger":
                displayKind = "Al iniciar sesión";
                string user = IndirectStrings.ResolveAccount(Text(t, "UserId"));
                description = user.Length > 0 ? $"Al iniciar sesión el usuario {user}" : "Al iniciar sesión cualquier usuario";
                break;
            case "IdleTrigger":
                displayKind = "Inactividad";
                description = "Cuando el equipo está inactivo";
                break;
            case "RegistrationTrigger":
                displayKind = "Al registrar";
                description = "Al crear o modificar la tarea";
                break;
            case "EventTrigger":
                displayKind = "Evento de Windows";
                description = DescribeEvent(Text(t, "Subscription"), extra);
                foreach (var vq in Children(Child(t, "ValueQueries")))
                    extra.Add(new KeyValueItem($"Valor «{vq.Attribute("name")?.Value}»", vq.Value));
                break;
            case "SessionStateChangeTrigger":
                displayKind = "Cambio de sesión";
                string user2 = IndirectStrings.ResolveAccount(Text(t, "UserId"));
                description = DescribeSessionChange(Text(t, "StateChange")) + (user2.Length > 0 ? $" ({user2})" : " (cualquier usuario)");
                break;
            case "WnfStateChangeTrigger":
                displayKind = "Notificación de Windows";
                description = "Cambio de estado de una notificación interna de Windows (WNF)";
                extra.Add(new KeyValueItem("Nombre de estado", Text(t, "StateName")));
                break;
            default:
                displayKind = kind;
                description = $"Desencadenador personalizado ({kind})";
                break;
        }

        var rep = Child(t, "Repetition");
        string repetition = string.Empty;
        if (rep is not null && Text(rep, "Interval").Length > 0)
        {
            string interval = Formatting.FormatIsoDuration(Text(rep, "Interval"));
            string dur = Text(rep, "Duration");
            repetition = $"Repetir cada {interval}" +
                (dur.Length == 0 ? " indefinidamente" : $" durante {Formatting.FormatIsoDuration(dur, "indefinidamente")}") +
                (Bool(rep, "StopAtDurationEnd", false) ? "; detener las tareas en ejecución al final de la duración" : string.Empty);
        }

        string delay = Text(t, "Delay") is { Length: > 0 } d ? $"Retraso de {Formatting.FormatIsoDuration(d)}" : string.Empty;
        if (Text(t, "RandomDelay") is { Length: > 0 } rd)
            delay = (delay.Length > 0 ? delay + "; " : string.Empty) + $"retraso aleatorio de hasta {Formatting.FormatIsoDuration(rd)}";

        return new TriggerDetail
        {
            Kind = displayKind,
            Description = description,
            Enabled = Bool(t, "Enabled", true),
            Start = startText,
            End = Formatting.FormatBoundary(Text(t, "EndBoundary")),
            Repetition = repetition,
            Delay = delay,
            ExecutionLimit = Formatting.FormatIsoDuration(Text(t, "ExecutionTimeLimit")),
            Extra = extra,
        };
    }

    private static (string Kind, string Description) DescribeCalendar(XElement t, string at)
    {
        if (Child(t, "ScheduleByDay") is { } byDay)
        {
            int n = Int(byDay, "DaysInterval", 1);
            return ("Diariamente", n == 1 ? $"Todos los días{at}" : $"Cada {n} días{at}");
        }
        if (Child(t, "ScheduleByWeek") is { } byWeek)
        {
            int n = Int(byWeek, "WeeksInterval", 1);
            string days = DaysOfWeek(Child(byWeek, "DaysOfWeek"));
            string every = n == 1 ? "Todas las semanas" : $"Cada {n} semanas";
            return ("Semanalmente", $"{every}, {days}{at}");
        }
        if (Child(t, "ScheduleByMonth") is { } byMonth)
        {
            var dayList = Children(Child(byMonth, "DaysOfMonth")).Select(e => e.Value.Trim() == "Last" ? "último día" : e.Value.Trim()).ToList();
            string months = Months(Child(byMonth, "Months"));
            return ("Mensualmente", $"Días {string.Join(", ", dayList)} de {months}{at}");
        }
        if (Child(t, "ScheduleByMonthDayOfWeek") is { } byMdw)
        {
            var weeks = Children(Child(byMdw, "Weeks")).Select(e => e.Value.Trim() switch
            {
                "1" => "primera", "2" => "segunda", "3" => "tercera", "4" => "cuarta", "Last" => "última", var x => x,
            }).ToList();
            string days = DaysOfWeek(Child(byMdw, "DaysOfWeek"));
            string months = Months(Child(byMdw, "Months"));
            return ("Mensualmente", $"La {string.Join(", ", weeks)} semana, {days}, de {months}{at}");
        }
        return ("Calendario", $"Programación de calendario{at}");
    }

    private static string DaysOfWeek(XElement? e)
    {
        var map = new Dictionary<string, DayOfWeek>
        {
            ["Monday"] = DayOfWeek.Monday, ["Tuesday"] = DayOfWeek.Tuesday, ["Wednesday"] = DayOfWeek.Wednesday,
            ["Thursday"] = DayOfWeek.Thursday, ["Friday"] = DayOfWeek.Friday, ["Saturday"] = DayOfWeek.Saturday, ["Sunday"] = DayOfWeek.Sunday,
        };
        var names = Children(e).Select(d => map.TryGetValue(d.Name.LocalName, out var dw) ? Formatting.DayName(dw) : d.Name.LocalName).ToList();
        return names.Count == 0 ? "sin días seleccionados" : string.Join(", ", names);
    }

    private static readonly string[] MonthKeys =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    private static string Months(XElement? e)
    {
        var list = Children(e).Select(m => Array.IndexOf(MonthKeys, m.Name.LocalName)).Where(i => i >= 0).ToList();
        if (list.Count == 0 || list.Count == 12) return "todos los meses";
        return string.Join(", ", list.Select(i => Formatting.MonthName(i + 1)));
    }

    private static string DescribeSessionChange(string s) => s switch
    {
        "ConsoleConnect" => "Al conectarse a la sesión de consola",
        "ConsoleDisconnect" => "Al desconectarse de la sesión de consola",
        "RemoteConnect" => "Al conectarse desde un equipo remoto",
        "RemoteDisconnect" => "Al desconectarse desde un equipo remoto",
        "SessionLock" => "Al bloquear la estación de trabajo",
        "SessionUnlock" => "Al desbloquear la estación de trabajo",
        _ => $"Cambio de estado de sesión ({s})",
    };

    [GeneratedRegex("<Select[^>]*Path=\"(?<log>[^\"]+)\"[^>]*>(?<q>.*?)</Select>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex SelectRegex();

    [GeneratedRegex("Provider\\[@Name='(?<p>[^']+)'\\]", RegexOptions.IgnoreCase)]
    private static partial Regex ProviderRegex();

    [GeneratedRegex("EventID\\s*=\\s*(?<id>\\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex EventIdRegex();

    private static string DescribeEvent(string subscription, List<KeyValueItem> extra)
    {
        if (subscription.Length == 0) return "Al producirse un evento";
        extra.Add(new KeyValueItem("Consulta de eventos", subscription));
        var m = SelectRegex().Match(subscription);
        if (!m.Success) return "Al producirse un evento (consulta personalizada)";
        string log = m.Groups["log"].Value;
        string q = System.Net.WebUtility.HtmlDecode(m.Groups["q"].Value);
        string provider = ProviderRegex().Match(q) is { Success: true } pm ? pm.Groups["p"].Value : string.Empty;
        string id = EventIdRegex().Match(q) is { Success: true } im ? im.Groups["id"].Value : string.Empty;
        var sb = new System.Text.StringBuilder($"Al producirse un evento en el registro {log}");
        if (provider.Length > 0) sb.Append($", origen {provider}");
        if (id.Length > 0) sb.Append($", id. de evento {id}");
        return sb.ToString();
    }

    // ------------------------------------------------------------------ Acciones

    private static ActionDetail ParseAction(XElement a) => a.Name.LocalName switch
    {
        "Exec" => new ActionDetail
        {
            Kind = "Iniciar un programa",
            Program = Text(a, "Command"),
            Arguments = Text(a, "Arguments"),
            WorkingDirectory = Text(a, "WorkingDirectory"),
        },
        "ComHandler" => new ActionDetail
        {
            Kind = "Controlador COM personalizado",
            Program = Text(a, "ClassId"),
            Extra = [new KeyValueItem("Identificador de clase (CLSID)", Text(a, "ClassId")), new KeyValueItem("Datos", Text(a, "Data"))],
        },
        "SendEmail" => new ActionDetail
        {
            Kind = "Enviar un correo electrónico (obsoleto)",
            Extra =
            [
                new KeyValueItem("De", Text(a, "From")), new KeyValueItem("Para", Text(a, "To")),
                new KeyValueItem("Asunto", Text(a, "Subject")), new KeyValueItem("Servidor", Text(a, "Server")),
            ],
        },
        "ShowMessage" => new ActionDetail
        {
            Kind = "Mostrar un mensaje (obsoleto)",
            Extra = [new KeyValueItem("Título", Text(a, "Title")), new KeyValueItem("Mensaje", Text(a, "Body"))],
        },
        var other => new ActionDetail { Kind = $"Acción desconocida ({other})" },
    };

    // ------------------------------------------------------------------ Condiciones y configuración

    private static List<KeyValueItem> ParseConditions(XElement? s)
    {
        var list = new List<KeyValueItem>
        {
            new("Iniciar solo si el equipo está conectado a la corriente alterna", Formatting.YesNo(Bool(s, "DisallowStartIfOnBatteries", true))),
            new("Detener si el equipo empieza a usar la batería", Formatting.YesNo(Bool(s, "StopIfGoingOnBatteries", true))),
            new("Reactivar el equipo para ejecutar la tarea", Formatting.YesNo(Bool(s, "WakeToRun", false))),
            new("Iniciar solo si hay una conexión de red disponible", Formatting.YesNo(Bool(s, "RunOnlyIfNetworkAvailable", false))),
        };
        var net = Child(s, "NetworkSettings");
        if (net is not null)
            list.Add(new("Conexión de red requerida", Text(net, "Name") is { Length: > 0 } n ? n : Text(net, "Id")));

        bool idle = Bool(s, "RunOnlyIfIdle", false);
        list.Add(new("Iniciar solo si el equipo está inactivo", Formatting.YesNo(idle)));
        var idleS = Child(s, "IdleSettings");
        if (idle || idleS is not null)
        {
            list.Add(new("Tiempo de inactividad requerido", Formatting.FormatIsoDuration(Text(idleS, "Duration") is { Length: > 0 } d ? d : "PT10M")));
            list.Add(new("Esperar inactividad durante", Formatting.FormatIsoDuration(Text(idleS, "WaitTimeout") is { Length: > 0 } w ? w : "PT1H", "Indefinidamente")));
            list.Add(new("Detener si el equipo deja de estar inactivo", Formatting.YesNo(Bool(idleS, "StopOnIdleEnd", true))));
            list.Add(new("Reanudar si vuelve a estar inactivo", Formatting.YesNo(Bool(idleS, "RestartOnIdle", false))));
        }
        if (Child(s, "DisallowStartOnRemoteAppSession") is not null)
            list.Add(new("No iniciar en sesiones RemoteApp", Formatting.YesNo(Bool(s, "DisallowStartOnRemoteAppSession", false))));
        return list;
    }

    private static readonly HashSet<string> KnownSettingNames =
    [
        "DisallowStartIfOnBatteries", "StopIfGoingOnBatteries", "WakeToRun", "RunOnlyIfNetworkAvailable", "NetworkSettings",
        "RunOnlyIfIdle", "IdleSettings", "DisallowStartOnRemoteAppSession", "AllowStartOnDemand", "StartWhenAvailable",
        "RestartOnFailure", "ExecutionTimeLimit", "AllowHardTerminate", "DeleteExpiredTaskAfter", "MultipleInstancesPolicy",
        "Priority", "Enabled", "Hidden", "UseUnifiedSchedulingEngine", "MaintenanceSettings", "Volatile",
    ];

    private static List<KeyValueItem> ParseSettings(XElement? s)
    {
        var list = new List<KeyValueItem>
        {
            new("Habilitada", Formatting.YesNo(Bool(s, "Enabled", true))),
            new("Oculta", Formatting.YesNo(Bool(s, "Hidden", false))),
            new("Permitir ejecución a petición", Formatting.YesNo(Bool(s, "AllowStartOnDemand", true))),
            new("Ejecutar lo antes posible si se omitió un inicio programado", Formatting.YesNo(Bool(s, "StartWhenAvailable", false))),
        };

        var restart = Child(s, "RestartOnFailure");
        list.Add(restart is null
            ? new("Reintentos ante error", "No")
            : new("Reintentos ante error", $"Hasta {Int(restart, "Count", 0)} reintentos, cada {Formatting.FormatIsoDuration(Text(restart, "Interval"))}"));

        list.Add(new("Tiempo máximo de ejecución",
            Formatting.FormatIsoDuration(Text(s, "ExecutionTimeLimit") is { Length: > 0 } etl ? etl : "PT72H")));
        list.Add(new("Forzar la detención si no finaliza al solicitarlo", Formatting.YesNo(Bool(s, "AllowHardTerminate", true))));
        if (Text(s, "DeleteExpiredTaskAfter") is { Length: > 0 } del)
            list.Add(new("Eliminar la tarea si no se vuelve a programar tras", Formatting.FormatIsoDuration(del, "Inmediatamente")));

        list.Add(new("Si la tarea ya se está ejecutando", DescribeInstances(Text(s, "MultipleInstancesPolicy"))));
        list.Add(new("Prioridad", Text(s, "Priority") is { Length: > 0 } p ? p : "7 (predeterminada)"));
        if (Child(s, "UseUnifiedSchedulingEngine") is not null)
            list.Add(new("Motor de programación unificado", Formatting.YesNo(Bool(s, "UseUnifiedSchedulingEngine", false))));
        if (Child(s, "Volatile") is not null)
            list.Add(new("Volátil", Formatting.YesNo(Bool(s, "Volatile", false))));
        if (Child(s, "MaintenanceSettings") is { } ms)
        {
            list.Add(new("Mantenimiento automático: período", Formatting.FormatIsoDuration(Text(ms, "Period"))));
            if (Text(ms, "Deadline") is { Length: > 0 } dl)
                list.Add(new("Mantenimiento automático: plazo", Formatting.FormatIsoDuration(dl)));
            list.Add(new("Mantenimiento automático: exclusivo", Formatting.YesNo(Bool(ms, "Exclusive", false))));
        }

        // Otras configuraciones no contempladas: se muestran tal cual para no ocultar información.
        foreach (var e in Children(s).Where(e => !KnownSettingNames.Contains(e.Name.LocalName)))
            list.Add(new(e.Name.LocalName, e.HasElements ? e.ToString(SaveOptions.DisableFormatting) : e.Value));

        return list;
    }

    public static string DescribeInstances(string policy) => policy switch
    {
        "Parallel" => "Ejecutar una nueva instancia en paralelo",
        "Queue" => "Poner en cola una nueva instancia",
        "StopExisting" => "Detener la instancia existente",
        "IgnoreNew" => "No iniciar una nueva instancia",
        "" => "No iniciar una nueva instancia (predeterminado)",
        _ => policy,
    };

    // ------------------------------------------------------------------ utilidades XML

    private static XElement? Child(XElement? parent, string localName) =>
        parent?.Elements().FirstOrDefault(e => e.Name.LocalName == localName);

    private static IEnumerable<XElement> Children(XElement? parent) => parent?.Elements() ?? [];

    private static string Text(XElement? parent, string localName) => Child(parent, localName)?.Value.Trim() ?? string.Empty;

    private static bool Bool(XElement? parent, string localName, bool defaultValue)
    {
        string t = Text(parent, localName);
        return t.Length == 0 ? defaultValue : t.Equals("true", StringComparison.OrdinalIgnoreCase) || t == "1";
    }

    private static int Int(XElement? parent, string localName, int defaultValue) =>
        int.TryParse(Text(parent, localName), out int v) ? v : defaultValue;
}
