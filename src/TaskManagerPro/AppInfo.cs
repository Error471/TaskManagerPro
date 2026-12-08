using System.Reflection;

namespace TaskManagerPro;

/// <summary>
/// Información de versión centralizada: se lee de los atributos del ensamblado, que a su vez
/// proceden de Directory.Build.props. Así el EXE y la interfaz nunca muestran valores distintos.
/// </summary>
public static class AppInfo
{
    private static readonly Assembly Asm = typeof(AppInfo).Assembly;

    public static string ProductName =>
        Asm.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "Task Manager Pro";

    public static string Description =>
        Asm.GetCustomAttribute<AssemblyTitleAttribute>()?.Title ?? "Administrador de tareas programadas de Windows";

    public static string Version
    {
        get
        {
            string v = Asm.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
                       ?? Asm.GetName().Version?.ToString(3) ?? "1.0.0";
            int plus = v.IndexOf('+');
            return plus > 0 ? v[..plus] : v;
        }
    }

    public static string FileVersion =>
        Asm.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "1.0.0.0";

    public static string Copyright =>
        Asm.GetCustomAttribute<AssemblyCopyrightAttribute>()?.Copyright ?? string.Empty;

    public static string Subtitle => "Administrador de tareas programadas";

    public static string RuntimeDescription => System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription;

    /// <summary>Dependencias de terceros incluidas en el ejecutable, con su licencia.</summary>
    public static IReadOnlyList<DependencyInfo> Dependencies { get; } =
    [
        new(".NET 10 / WPF", "Microsoft", "MIT", "https://github.com/dotnet/wpf"),
        new("WPF UI 4.3.0", "lepo.co (Leszek Pomianowski y colaboradores)", "MIT", "https://github.com/lepoco/wpfui"),
        new("CommunityToolkit.Mvvm 8.4.2", ".NET Foundation", "MIT", "https://github.com/CommunityToolkit/dotnet"),
        new("TaskScheduler 2.12.2 (Microsoft.Win32.TaskScheduler)", "David Hall", "MIT", "https://github.com/dahall/taskscheduler"),
        new("System.Diagnostics.EventLog 10.0.0", "Microsoft", "MIT", "https://github.com/dotnet/runtime"),
        new("Fluent System Icons (incluidos en WPF UI)", "Microsoft", "MIT", "https://github.com/microsoft/fluentui-system-icons"),
    ];
}

public sealed record DependencyInfo(string Name, string Author, string License, string Url);
