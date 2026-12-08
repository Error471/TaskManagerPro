using Microsoft.Win32;

namespace TaskManagerPro.Core.Services;

public sealed record InterpreterCandidate(string Path, string Label);

/// <summary>
/// Localiza intérpretes instalados (PowerShell y Python) sin asumir que estén en el PATH.
/// Solo devuelve archivos que existen realmente; el usuario siempre puede elegir otro.
/// </summary>
public static class InterpreterLocator
{
    public static IReadOnlyList<InterpreterCandidate> FindPowerShell()
    {
        var list = new List<InterpreterCandidate>();
        if (File.Exists(ActionCommandBuilder.WindowsPowerShellPath))
            list.Add(new(ActionCommandBuilder.WindowsPowerShellPath, "Windows PowerShell 5.1"));

        foreach (var root in ProgramFilesRoots())
        {
            string psDir = Path.Combine(root, "PowerShell");
            if (!Directory.Exists(psDir)) continue;
            foreach (var dir in SafeDirs(psDir).OrderByDescending(d => d))
            {
                string pwsh = Path.Combine(dir, "pwsh.exe");
                if (File.Exists(pwsh)) list.Add(new(pwsh, $"PowerShell {Path.GetFileName(dir)} (pwsh)"));
            }
        }
        return Dedupe(list);
    }

    public static IReadOnlyList<InterpreterCandidate> FindPython()
    {
        var list = new List<InterpreterCandidate>();

        // Registro PEP 514 (instalaciones oficiales)
        foreach (var hive in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using var baseKey = RegistryKey.OpenBaseKey(hive == Registry.CurrentUser ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view);
                    using var core = baseKey.OpenSubKey(@"Software\Python\PythonCore");
                    if (core is null) continue;
                    foreach (var ver in core.GetSubKeyNames())
                    {
                        using var ip = core.OpenSubKey(ver + @"\InstallPath");
                        string? exe = ip?.GetValue("ExecutablePath") as string;
                        if (string.IsNullOrEmpty(exe) && ip?.GetValue(null) is string dir)
                            exe = Path.Combine(dir, "python.exe");
                        if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                            list.Add(new(exe, $"Python {ver}"));
                    }
                }
                catch
                {
                    // Claves inaccesibles: se ignoran.
                }
            }
        }

        // Ubicaciones habituales
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        foreach (var dir in SafeDirs(Path.Combine(local, "Programs", "Python")))
            AddIfExists(list, Path.Combine(dir, "python.exe"), $"Python ({Path.GetFileName(dir)})");
        foreach (var root in ProgramFilesRoots())
            foreach (var dir in SafeDirs(root).Where(d => Path.GetFileName(d).StartsWith("Python", StringComparison.OrdinalIgnoreCase)))
                AddIfExists(list, Path.Combine(dir, "python.exe"), $"Python ({Path.GetFileName(dir)})");
        string sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
        foreach (var dir in SafeDirs(sysDrive).Where(d => Path.GetFileName(d).StartsWith("Python", StringComparison.OrdinalIgnoreCase)))
            AddIfExists(list, Path.Combine(dir, "python.exe"), $"Python ({Path.GetFileName(dir)})");

        // Lanzador py.exe
        string windir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        AddIfExists(list, Path.Combine(windir, "py.exe"), "Lanzador de Python (py.exe)");

        return Dedupe(list);
    }

    private static void AddIfExists(List<InterpreterCandidate> list, string path, string label)
    {
        if (File.Exists(path)) list.Add(new(path, label));
    }

    private static IEnumerable<string> ProgramFilesRoots()
    {
        var a = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var b = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        return new[] { a, b }.Where(p => !string.IsNullOrEmpty(p)).Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static IEnumerable<string> SafeDirs(string path)
    {
        try { return Directory.Exists(path) ? Directory.GetDirectories(path) : []; }
        catch { return []; }
    }

    private static List<InterpreterCandidate> Dedupe(List<InterpreterCandidate> list) =>
        list.GroupBy(c => c.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
}
