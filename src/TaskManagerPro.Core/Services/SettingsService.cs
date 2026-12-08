using System.Text.Json;
using System.Text.Json.Serialization;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

public interface ISettingsService
{
    AppSettings Current { get; }
    string SettingsDirectory { get; }
    string SettingsFilePath { get; }
    /// <summary>Aviso generado al cargar (p. ej. archivo dañado y recuperado), o null.</summary>
    string? LoadWarning { get; }
    void Save();
    void Reset();
    event EventHandler? Changed;
    void NotifyChanged();
}

/// <summary>
/// Persistencia JSON de las preferencias en %LOCALAPPDATA%\TaskManagerPro\settings.json.
/// Escritura atómica (archivo temporal + reemplazo con copia .bak) y recuperación ante
/// archivos dañados. Nunca almacena contraseñas ni credenciales.
/// </summary>
public sealed class SettingsService : ISettingsService
{
    private readonly ILogService? _log;
    private readonly object _sync = new();

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public SettingsService(string? directory = null, ILogService? log = null)
    {
        _log = log;
        SettingsDirectory = directory ?? DefaultDirectory;
        SettingsFilePath = Path.Combine(SettingsDirectory, "settings.json");
        Current = Load();
    }

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskManagerPro");

    public AppSettings Current { get; private set; }
    public string SettingsDirectory { get; }
    public string SettingsFilePath { get; }
    public string? LoadWarning { get; private set; }

    public event EventHandler? Changed;

    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private string BackupPath => SettingsFilePath + ".bak";

    private AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            if (File.Exists(BackupPath) && TryRead(BackupPath, out var fromBak))
            {
                LoadWarning = "No se encontró el archivo de configuración; se ha recuperado la copia de seguridad.";
                return fromBak;
            }
            return new AppSettings();
        }

        if (TryRead(SettingsFilePath, out var settings))
            return settings;

        // Archivo dañado: se conserva para diagnóstico y se intenta la copia de seguridad.
        string corrupt = Path.Combine(SettingsDirectory, $"settings.corrupt-{DateTime.Now:yyyyMMdd-HHmmss}.json");
        try
        {
            File.Move(SettingsFilePath, corrupt, overwrite: true);
        }
        catch (Exception ex)
        {
            _log?.Error("Configuración", "No se pudo apartar el archivo de configuración dañado.", ex);
        }

        if (File.Exists(BackupPath) && TryRead(BackupPath, out var backup))
        {
            LoadWarning = "El archivo de configuración estaba dañado. Se ha restaurado la última copia válida.";
            _log?.Warn("Configuración", LoadWarning);
            return backup;
        }

        LoadWarning = "El archivo de configuración estaba dañado y se han restablecido las preferencias predeterminadas.";
        _log?.Warn("Configuración", LoadWarning);
        return new AppSettings();
    }

    private bool TryRead(string path, out AppSettings settings)
    {
        settings = null!;
        try
        {
            string json = File.ReadAllText(path);
            var s = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (s is null) return false;
            settings = Sanitize(s);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            _log?.Error("Configuración", $"No se pudo leer {Path.GetFileName(path)}.", ex);
            return false;
        }
    }

    /// <summary>Corrige valores fuera de rango para que un JSON editado a mano no rompa la aplicación.</summary>
    internal static AppSettings Sanitize(AppSettings s)
    {
        int[] allowed = [0, 5, 10, 30, 60, 300];
        if (!allowed.Contains(s.AutoRefreshSeconds)) s.AutoRefreshSeconds = 30;
        if (s.FontScale is < 0.8 or > 1.6 || double.IsNaN(s.FontScale)) s.FontScale = 1.0;
        if (!Enum.IsDefined(s.Theme)) s.Theme = ThemePreference.System;
        if (!Enum.IsDefined(s.Density)) s.Density = ListDensity.Normal;
        if (!Enum.IsDefined(s.DefaultCategory)) s.DefaultCategory = TaskCategory.Custom;
        s.ClassificationRules ??= [];
        s.CustomTaskPaths ??= [];
        s.Sort ??= [];
        s.Columns ??= [];
        s.CustomTaskPaths = s.CustomTaskPaths.Where(p => !string.IsNullOrWhiteSpace(p))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (s.Window is { } w && (w.Width < 200 || w.Height < 150 || double.IsNaN(w.Left) || double.IsNaN(w.Top)))
            s.Window = null;
        return s;
    }

    public void Save()
    {
        lock (_sync)
        {
            try
            {
                Directory.CreateDirectory(SettingsDirectory);
                string tmp = SettingsFilePath + ".tmp";
                string json = JsonSerializer.Serialize(Current, JsonOptions);
                using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var sw = new StreamWriter(fs, new System.Text.UTF8Encoding(false)))
                {
                    sw.Write(json);
                    sw.Flush();
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(SettingsFilePath))
                    File.Replace(tmp, SettingsFilePath, BackupPath, ignoreMetadataErrors: true);
                else
                    File.Move(tmp, SettingsFilePath);
            }
            catch (Exception ex)
            {
                _log?.Error("Configuración", "No se pudieron guardar las preferencias.", ex);
                throw;
            }
        }
    }

    public void Reset()
    {
        Current = new AppSettings { FirstRunCompleted = true };
        Save();
        NotifyChanged();
    }
}
