using System.Globalization;
using System.Xml;

namespace TaskManagerPro.Core.Helpers;

/// <summary>Formato de fechas y duraciones en español de España.</summary>
public static class Formatting
{
    public static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");
    public const string DateTimePattern = "dd/MM/yyyy HH:mm:ss";

    public static string FormatDateTime(DateTime? value) =>
        value is { } v ? v.ToString(DateTimePattern, Spanish) : string.Empty;

    /// <summary>Convierte una fecha ISO 8601 del XML de la tarea a formato español; si no se puede, devuelve el texto original.</summary>
    public static string FormatBoundary(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return string.Empty;
        if (DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt))
            return dt.ToString(DateTimePattern, Spanish);
        return iso;
    }

    public static DateTime? ParseBoundary(string? iso)
    {
        if (string.IsNullOrWhiteSpace(iso)) return null;
        return DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var dt) ? dt : null;
    }

    /// <summary>Convierte una duración ISO 8601 (PT1H30M) a texto legible. Devuelve el original si no es válida.</summary>
    public static string FormatIsoDuration(string? iso, string zeroText = "Sin límite")
    {
        if (string.IsNullOrWhiteSpace(iso)) return string.Empty;
        try
        {
            var ts = XmlConvert.ToTimeSpan(iso.Trim());
            return ts == TimeSpan.Zero ? zeroText : FormatDuration(ts);
        }
        catch (FormatException)
        {
            return iso;
        }
    }

    public static string FormatDuration(TimeSpan ts)
    {
        if (ts == TimeSpan.Zero) return "0 segundos";
        var parts = new List<string>(4);
        if (ts.Days > 0) parts.Add(Plural(ts.Days, "día", "días"));
        if (ts.Hours > 0) parts.Add(Plural(ts.Hours, "hora", "horas"));
        if (ts.Minutes > 0) parts.Add(Plural(ts.Minutes, "minuto", "minutos"));
        if (ts.Seconds > 0) parts.Add(Plural(ts.Seconds, "segundo", "segundos"));
        return parts.Count switch
        {
            1 => parts[0],
            _ => string.Join(", ", parts[..^1]) + " y " + parts[^1],
        };
    }

    public static string ToIsoDuration(TimeSpan ts) => XmlConvert.ToString(ts);

    private static string Plural(int n, string one, string many) => n == 1 ? $"1 {one}" : $"{n} {many}";

    public static string YesNo(bool value) => value ? "Sí" : "No";

    public static string DayName(DayOfWeek d) => Spanish.DateTimeFormat.GetDayName(d);

    public static string MonthName(int month) => Spanish.DateTimeFormat.GetMonthName(month);
}
