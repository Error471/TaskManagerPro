using System.Text;
using System.Text.RegularExpressions;

namespace TaskManagerPro.Core.Services;

public enum LogLevel
{
    Debug,
    Info,
    Warning,
    Error,
}

public interface ILogService
{
    string LogDirectory { get; }
    void Write(LogLevel level, string category, string message, Exception? ex = null);
    void Info(string category, string message) => Write(LogLevel.Info, category, message);
    void Warn(string category, string message, Exception? ex = null) => Write(LogLevel.Warning, category, message, ex);
    void Error(string category, string message, Exception? ex = null) => Write(LogLevel.Error, category, message, ex);
}

/// <summary>
/// Registro local en %LOCALAPPDATA%\TaskManagerPro\Logs con rotación por tamaño y día.
/// No registra contraseñas, credenciales ni argumentos de ejecución; además enmascara
/// patrones habituales de secretos por si llegaran en un mensaje de excepción.
/// </summary>
public sealed partial class LoggingService : ILogService
{
    private readonly object _sync = new();
    private readonly long _maxFileBytes;
    private readonly int _maxFiles;

    public LoggingService(string? directory = null, long maxFileBytes = 2 * 1024 * 1024, int maxFiles = 15)
    {
        LogDirectory = directory ?? Path.Combine(SettingsService.DefaultDirectory, "Logs");
        _maxFileBytes = maxFileBytes;
        _maxFiles = maxFiles;
        try
        {
            Directory.CreateDirectory(LogDirectory);
            Prune();
        }
        catch
        {
            // Si no se puede crear la carpeta de registros, la aplicación sigue funcionando.
        }
    }

    public string LogDirectory { get; }

    [GeneratedRegex(@"(?i)(password|contraseña|pwd|passwd|secret|token|apikey|api_key)\s*[=:]\s*\S+")]
    private static partial Regex SecretRegex();

    public static string Redact(string text) => SecretRegex().Replace(text, m => m.Groups[1].Value + "=***");

    public void Write(LogLevel level, string category, string message, Exception? ex = null)
    {
        var sb = new StringBuilder(256);
        sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"))
          .Append(" [").Append(level.ToString().ToUpperInvariant()).Append("] ")
          .Append('[').Append(category).Append("] ")
          .Append(Redact(message));
        if (ex is not null)
        {
            sb.AppendLine().Append("    ").Append(ex.GetType().FullName).Append(" (0x").Append(ex.HResult.ToString("X8")).Append("): ")
              .Append(Redact(ex.Message));
            if (ex.StackTrace is { } st) sb.AppendLine().Append(st);
            if (ex.InnerException is { } inner)
                sb.AppendLine().Append("    Interna: ").Append(inner.GetType().FullName).Append(": ").Append(Redact(inner.Message));
        }
        sb.AppendLine();

        lock (_sync)
        {
            try
            {
                string file = CurrentFile();
                File.AppendAllText(file, sb.ToString(), Encoding.UTF8);
            }
            catch
            {
                // El registro nunca debe provocar el cierre de la aplicación.
            }
        }
    }

    private string CurrentFile()
    {
        string baseName = $"TaskManagerPro-{DateTime.Now:yyyyMMdd}";
        string path = Path.Combine(LogDirectory, baseName + ".log");
        int i = 1;
        while (File.Exists(path) && new FileInfo(path).Length >= _maxFileBytes)
        {
            path = Path.Combine(LogDirectory, $"{baseName}-{i++}.log");
        }
        if (!File.Exists(path)) Prune();
        return path;
    }

    private void Prune()
    {
        var files = new DirectoryInfo(LogDirectory).GetFiles("TaskManagerPro-*.log")
            .OrderByDescending(f => f.LastWriteTimeUtc).ToList();
        foreach (var f in files.Skip(_maxFiles))
        {
            try { f.Delete(); } catch { /* archivo en uso: se intentará más tarde */ }
        }
    }
}
