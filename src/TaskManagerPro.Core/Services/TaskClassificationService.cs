using System.Text.RegularExpressions;
using TaskManagerPro.Core.Models;

namespace TaskManagerPro.Core.Services;

/// <summary>
/// Clasifica las tareas por procedencia. Windows no ofrece una identificación fiable de las
/// tareas creadas por el usuario, así que se combinan: marcas manuales, el sello de creación de
/// Task Manager Pro, reglas configurables, la ruta, el autor y las acciones. Cuando no hay
/// evidencias suficientes se devuelve <see cref="TaskOrigin.Unknown"/>.
/// </summary>
public sealed partial class TaskClassificationService(ISettingsService settings)
{
    /// <summary>Valor de RegistrationInfo/Source con el que se sellan las tareas creadas por la aplicación.</summary>
    public const string CreatedBySource = "Task Manager Pro";

    private static readonly string[] VendorKeywords =
    [
        "Google", "Adobe", "NVIDIA", "Intel", "AMD", "Mozilla", "Firefox", "Opera", "Brave", "Dropbox", "Apple", "iTunes",
        "Oracle", "Java", "CCleaner", "Piriform", "Avast", "AVG", "Avira", "Kaspersky", "McAfee", "Norton", "Symantec",
        "ESET", "Lenovo", "Dell", "HP", "Hewlett", "ASUS", "Acer", "Realtek", "Logitech", "Razer", "Corsair", "Steam",
        "Valve", "Epic Games", "Spotify", "Zoom", "Citrix", "VMware", "TeamViewer", "AnyDesk", "Autodesk", "Corel",
        "WinRAR", "7-Zip", "Malwarebytes", "Bitdefender", "Sophos", "Trend Micro", "Samsung", "Sony", "Canon", "Epson",
        "Brother", "Ubisoft", "Electronic Arts", "Riot", "Discord", "Slack", "Npcap", "Wireshark", "Docker", "GitHub",
        "JetBrains", "Notepad++", "Foxit", "Zotero", "Nahimic", "MSI", "Gigabyte", "Synaptics", "Elan", "Killer",
        "Qualcomm", "Waves", "Dolby", "Sonic Studio", "Armoury", "Overwolf", "Ninite", "IObit", "Glary", "Wise",
    ];

    // La marca debe empezar una palabra y no continuar en minúscula: así se reconoce
    // "GoogleUpdateTaskMachineCore" o "Adobe Acrobat", pero no "Intelligent" ni "PHP".
    private static readonly Regex VendorRegex = new(
        @"(?<![A-Za-z0-9])(" + string.Join("|", VendorKeywords.Select(Regex.Escape)) + @")(?-i:(?![a-z0-9]))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    [GeneratedRegex(@"^(?<dom>[^\\]+)\\(?<user>[^\\]+)$")]
    private static partial Regex AccountRegex();

    private static readonly string[] BuiltInDomains =
        ["NT AUTHORITY", "AUTORIDAD NT", "NT-AUTORITÄT", "AUTORITE NT", "BUILTIN", "NT SERVICE"];

    /// <summary>Clasificación completa, incluidas las preferencias del usuario.</summary>
    public TaskOrigin Classify(ScheduledTaskInfo task)
    {
        var s = settings.Current;
        if (s.CustomTaskPaths.Any(p => p.Equals(task.Path, StringComparison.OrdinalIgnoreCase)))
            return TaskOrigin.Custom;

        foreach (var rule in s.ClassificationRules)
        {
            if (rule.Enabled && RuleMatches(rule, task))
                return rule.Origin;
        }

        return ClassifyAutomatic(task);
    }

    /// <summary>true si el usuario ha marcado la tarea manualmente como personalizada.</summary>
    public bool IsManuallyMarked(string path) =>
        settings.Current.CustomTaskPaths.Any(p => p.Equals(path, StringComparison.OrdinalIgnoreCase));

    /// <summary>Clasificación basada únicamente en los metadatos de la tarea.</summary>
    public static TaskOrigin ClassifyAutomatic(ScheduledTaskInfo task)
    {
        if (task.Source.Equals(CreatedBySource, StringComparison.OrdinalIgnoreCase))
            return TaskOrigin.Custom;

        if (TaskProtectionService.IsSystemTask(task.Path, task.Author))
            return TaskOrigin.Microsoft;

        bool vendorEvidence = HasVendorEvidence(task);
        string author = task.Author.Trim();

        if (author.Length > 0)
        {
            var m = AccountRegex().Match(author);
            if (m.Success)
            {
                string dom = m.Groups["dom"].Value;
                if (BuiltInDomains.Any(d => d.Equals(dom, StringComparison.OrdinalIgnoreCase)))
                    return vendorEvidence ? TaskOrigin.ThirdParty : TaskOrigin.Unknown;

                bool localOrDomainUser =
                    dom.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                    dom.Equals(Environment.UserDomainName, StringComparison.OrdinalIgnoreCase);

                if (vendorEvidence) return TaskOrigin.ThirdParty;
                return localOrDomainUser ? TaskOrigin.Custom : TaskOrigin.Unknown;
            }

            if (author.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase))
                return vendorEvidence ? TaskOrigin.ThirdParty : TaskOrigin.Unknown;

            if (author.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase))
                return vendorEvidence ? TaskOrigin.ThirdParty : TaskOrigin.Custom;

            // Autor con nombre de empresa o producto (p. ej. "Google LLC", "Mozilla").
            return TaskOrigin.ThirdParty;
        }

        return vendorEvidence ? TaskOrigin.ThirdParty : TaskOrigin.Unknown;
    }

    private static bool HasVendorEvidence(ScheduledTaskInfo task)
    {
        if (VendorRegex.IsMatch(task.Path)) return true;
        if (task.Author.Length > 0 && VendorRegex.IsMatch(task.Author)) return true;
        foreach (var a in task.Actions)
        {
            if (VendorRegex.IsMatch(a.Path)) return true;
        }
        return false;
    }

    public static bool RuleMatches(ClassificationRule rule, ScheduledTaskInfo task)
    {
        if (string.IsNullOrWhiteSpace(rule.Pattern)) return false;
        IEnumerable<string> values = rule.Field switch
        {
            RuleField.Path => [task.Path],
            RuleField.Folder => [task.Folder],
            RuleField.Name => [task.Name],
            RuleField.Author => [task.Author],
            RuleField.Action => task.Actions.Select(a => a.Path),
            _ => [],
        };
        var regex = WildcardToRegex(rule.Pattern);
        return values.Any(v => regex.IsMatch(v));
    }

    public static Regex WildcardToRegex(string pattern) =>
        new("^" + Regex.Escape(pattern.Trim()).Replace("\\*", ".*").Replace("\\?", ".") + "$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
