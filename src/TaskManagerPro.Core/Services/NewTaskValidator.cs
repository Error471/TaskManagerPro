using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

public sealed record ValidationError(string Field, string Message);

/// <summary>Validación de los datos del asistente de creación, paso a paso.</summary>
public static class NewTaskValidator
{
    public const int StepGeneral = 1;
    public const int StepTriggers = 2;
    public const int StepAction = 3;
    public const int StepConditions = 4;
    public const int StepSettings = 5;

    private static readonly char[] InvalidNameChars = ['\\', '/', ':', '*', '?', '"', '<', '>', '|'];

    /// <summary>Normaliza una carpeta a la forma <c>\A\B</c> (raíz = <c>\</c>).</summary>
    public static string NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "\\";
        var parts = folder.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length == 0 ? "\\" : "\\" + string.Join('\\', parts);
    }

    public static List<ValidationError> ValidateAll(NewTaskRequest r, Func<string, bool>? fileExists = null, Func<string, bool>? dirExists = null)
    {
        var all = new List<ValidationError>();
        for (int step = StepGeneral; step <= StepSettings; step++)
            all.AddRange(Validate(r, step, fileExists, dirExists));
        return all;
    }

    public static List<ValidationError> Validate(NewTaskRequest r, int step,
        Func<string, bool>? fileExists = null, Func<string, bool>? dirExists = null)
    {
        fileExists ??= p => File.Exists(Environment.ExpandEnvironmentVariables(p));
        dirExists ??= p => Directory.Exists(Environment.ExpandEnvironmentVariables(p));
        var e = new List<ValidationError>();

        switch (step)
        {
            case StepGeneral:
            {
                string name = r.Name.Trim();
                if (name.Length == 0)
                    e.Add(new("Name", "Indique un nombre para la tarea."));
                else if (name.IndexOfAny(InvalidNameChars) >= 0)
                    e.Add(new("Name", "El nombre no puede contener ninguno de estos caracteres: \\ / : * ? \" < > |"));
                else if (name.Length > 200)
                    e.Add(new("Name", "El nombre es demasiado largo (máximo 200 caracteres)."));
                else if (name.EndsWith('.') || name.EndsWith(' '))
                    e.Add(new("Name", "El nombre no puede terminar en punto ni en espacio."));

                string folder = NormalizeFolder(r.Folder);
                foreach (var seg in folder.Split('\\', StringSplitOptions.RemoveEmptyEntries))
                {
                    if (seg.IndexOfAny(InvalidNameChars) >= 0)
                    {
                        e.Add(new("Folder", $"El nombre de carpeta «{seg}» contiene caracteres no válidos."));
                        break;
                    }
                }
                if (r.Description.Length > 2000)
                    e.Add(new("Description", "La descripción es demasiado larga (máximo 2000 caracteres)."));
                if (r.LogonMode is LogonMode.Password or LogonMode.S4U && r.UserId.Trim().Length == 0)
                    e.Add(new("UserId", "Indique el usuario con el que se ejecutará la tarea."));
                break;
            }
            case StepTriggers:
            {
                int i = 0;
                foreach (var t in r.Triggers)
                {
                    i++;
                    string p = $"Desencadenador {i}: ";
                    switch (t.Kind)
                    {
                        case NewTriggerKind.Daily when t.DaysInterval is < 1 or > 365:
                            e.Add(new("Triggers", p + "el intervalo diario debe estar entre 1 y 365 días."));
                            break;
                        case NewTriggerKind.Weekly when t.DaysOfWeek.Count == 0:
                            e.Add(new("Triggers", p + "seleccione al menos un día de la semana."));
                            break;
                        case NewTriggerKind.Weekly when t.WeeksInterval is < 1 or > 52:
                            e.Add(new("Triggers", p + "el intervalo semanal debe estar entre 1 y 52 semanas."));
                            break;
                        case NewTriggerKind.Monthly when t.DaysOfMonth.Count == 0:
                            e.Add(new("Triggers", p + "seleccione al menos un día del mes."));
                            break;
                        case NewTriggerKind.Interval when t.RepetitionInterval is null:
                            e.Add(new("Triggers", p + "indique el intervalo de repetición."));
                            break;
                    }

                    if (t.RepetitionInterval is { } ri)
                    {
                        if (ri < TimeSpan.FromMinutes(1) || ri > TimeSpan.FromDays(31))
                            e.Add(new("Triggers", p + "el intervalo de repetición debe estar entre 1 minuto y 31 días."));
                        if (t.RepetitionDuration is { } rd && rd > TimeSpan.Zero && rd < ri)
                            e.Add(new("Triggers", p + "la duración de la repetición debe ser mayor o igual que el intervalo."));
                    }
                    if (t.End is { } end && end <= t.Start &&
                        t.Kind is not (NewTriggerKind.AtLogon or NewTriggerKind.AtStartup))
                        e.Add(new("Triggers", p + "la fecha de finalización debe ser posterior a la de inicio."));
                    if (t.Kind == NewTriggerKind.Once && t.Start < DateTime.Now.AddMinutes(-1) && t.RepetitionInterval is null)
                        e.Add(new("Triggers", p + "la fecha de ejecución única ya ha pasado."));
                    if (t.Delay is { } d && (d < TimeSpan.Zero || d > TimeSpan.FromDays(31)))
                        e.Add(new("Triggers", p + "el retraso debe estar entre 0 y 31 días."));
                }
                break;
            }
            case StepAction:
            {
                var a = r.Action;
                string target = a.TargetPath.Trim().Trim('"');
                if (target.Length == 0)
                {
                    e.Add(new("TargetPath", "Seleccione el programa o script que se ejecutará."));
                    break;
                }
                if (target.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                {
                    e.Add(new("TargetPath", "La ruta contiene caracteres no válidos."));
                    break;
                }
                if (!fileExists(target))
                    e.Add(new("TargetPath", $"No se encuentra el archivo «{target}»."));

                string ext = Path.GetExtension(target).ToLowerInvariant();
                string? expected = a.Kind switch
                {
                    ActionKind.Executable when ext is not (".exe" or ".com") => "un ejecutable .exe",
                    ActionKind.Batch when ext != ".bat" => "un archivo .bat",
                    ActionKind.Cmd when ext != ".cmd" => "un archivo .cmd",
                    ActionKind.PowerShell when ext != ".ps1" => "un script .ps1",
                    ActionKind.Python when ext is not (".py" or ".pyw") => "un script .py o .pyw",
                    _ => null,
                };
                if (expected is not null)
                    e.Add(new("TargetPath", $"El archivo seleccionado no es {expected}."));

                if (a.Kind is ActionKind.Python)
                {
                    string interp = a.InterpreterPath.Trim().Trim('"');
                    if (interp.Length == 0)
                        e.Add(new("InterpreterPath", "Seleccione el intérprete de Python (python.exe) que ejecutará el script."));
                    else if (!fileExists(interp))
                        e.Add(new("InterpreterPath", $"No se encuentra el intérprete «{interp}»."));
                }
                if (a.Kind is ActionKind.PowerShell && a.InterpreterPath.Trim().Length > 0 && !fileExists(a.InterpreterPath.Trim().Trim('"')))
                    e.Add(new("InterpreterPath", $"No se encuentra el intérprete «{a.InterpreterPath.Trim()}»."));

                string wd = a.WorkingDirectory.Trim().Trim('"');
                if (wd.Length > 0 && !dirExists(wd))
                    e.Add(new("WorkingDirectory", $"No existe el directorio de trabajo «{wd}»."));
                if (CountQuotes(a.Arguments) % 2 != 0)
                    e.Add(new("Arguments", "Los argumentos tienen comillas sin cerrar."));
                break;
            }
            case StepConditions:
                if (r.RunOnlyIfIdle && (r.IdleDuration < TimeSpan.FromMinutes(1) || r.IdleDuration > TimeSpan.FromHours(24)))
                    e.Add(new("IdleDuration", "El tiempo de inactividad debe estar entre 1 minuto y 24 horas."));
                break;
            case StepSettings:
                if (r.RestartCount is < 0 or > 999)
                    e.Add(new("RestartCount", "El número de reintentos debe estar entre 0 y 999."));
                if (r.RestartCount > 0 && (r.RestartInterval < TimeSpan.FromMinutes(1) || r.RestartInterval > TimeSpan.FromDays(31)))
                    e.Add(new("RestartInterval", "El intervalo de reintento debe estar entre 1 minuto y 31 días."));
                if (r.ExecutionTimeLimit < TimeSpan.Zero || (r.ExecutionTimeLimit > TimeSpan.Zero && r.ExecutionTimeLimit < TimeSpan.FromMinutes(1)))
                    e.Add(new("ExecutionTimeLimit", "El tiempo máximo de ejecución debe ser de al menos 1 minuto (o sin límite)."));
                break;
        }
        return e;
    }

    private static int CountQuotes(string s) => s.Count(c => c == '"');
}
