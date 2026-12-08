using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>
/// Construye el programa, los argumentos y el directorio de trabajo que se registrarán en la
/// acción de la tarea, usando el intérprete adecuado para cada tipo de script y entrecomillando
/// correctamente las rutas con espacios. No añade parámetros que relajen la seguridad
/// (por ejemplo, nunca añade -ExecutionPolicy Bypass).
/// </summary>
public static class ActionCommandBuilder
{
    public static string CmdPath => Path.Combine(Environment.SystemDirectory, "cmd.exe");

    public static string WindowsPowerShellPath =>
        Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");

    /// <summary>Entrecomilla un argumento si contiene espacios o caracteres especiales.</summary>
    public static string Quote(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"') return value;
        bool needs = value.IndexOfAny([' ', '\t', '&', '(', ')', '^', ',', ';', '=', '!', '\'', '+', '[', ']', '{', '}', '%', '`']) >= 0;
        return needs ? $"\"{value}\"" : value;
    }

    /// <summary>Entrecomilla siempre (para rutas de script que se pasan a un intérprete).</summary>
    public static string QuoteAlways(string value) =>
        value.Length >= 2 && value[0] == '"' && value[^1] == '"' ? value : $"\"{value}\"";

    public static ResolvedAction Build(NewActionSpec spec)
    {
        string target = spec.TargetPath.Trim().Trim('"');
        string extra = spec.Arguments.Trim();
        string workDir = spec.WorkingDirectory.Trim().Trim('"');
        if (workDir.Length == 0 && target.Length > 0)
            workDir = Path.GetDirectoryName(Environment.ExpandEnvironmentVariables(target)) ?? string.Empty;

        switch (spec.Kind)
        {
            case ActionKind.Batch:
            case ActionKind.Cmd:
            {
                // cmd /c ""C:\ruta con espacios\script.bat" argumentos"
                string inner = QuoteAlways(target) + (extra.Length > 0 ? " " + extra : string.Empty);
                return new ResolvedAction(CmdPath, $"/c \"{inner}\"", workDir);
            }
            case ActionKind.PowerShell:
            {
                string interpreter = spec.InterpreterPath.Trim().Trim('"');
                if (interpreter.Length == 0) interpreter = WindowsPowerShellPath;
                string args = $"-NoProfile -NonInteractive -File {QuoteAlways(target)}" + (extra.Length > 0 ? " " + extra : string.Empty);
                return new ResolvedAction(interpreter, args, workDir);
            }
            case ActionKind.Python:
            {
                string interpreter = spec.InterpreterPath.Trim().Trim('"');
                string args = QuoteAlways(target) + (extra.Length > 0 ? " " + extra : string.Empty);
                return new ResolvedAction(interpreter, args, workDir);
            }
            default:
                return new ResolvedAction(target, extra, workDir);
        }
    }

    /// <summary>Línea de comandos completa equivalente, para mostrarla en el resumen.</summary>
    public static string Preview(ResolvedAction a) =>
        QuoteAlways(a.Program) + (a.Arguments.Length > 0 ? " " + a.Arguments : string.Empty);

    public static ActionKind DetectKind(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".exe" or ".com" => ActionKind.Executable,
        ".bat" => ActionKind.Batch,
        ".cmd" => ActionKind.Cmd,
        ".ps1" => ActionKind.PowerShell,
        ".py" or ".pyw" => ActionKind.Python,
        _ => ActionKind.Other,
    };
}
