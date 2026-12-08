using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using TaskManagerPro.Core.Models;
using TaskManagerPro.Core.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace TaskManagerPro.Services;

/// <summary>
/// Gestiona el tema (sistema, claro u oscuro), detecta los cambios de tema de Windows con la
/// aplicación abierta y expone la variante del logotipo oficial correspondiente al tema activo
/// (TaskManagerPro-Light.png en claro, TaskManagerPro-Dark.png en oscuro).
/// </summary>
public sealed partial class ThemeService : ObservableObject
{
    private const string IconBase = "pack://application:,,,/Assets/Icons/";
    private readonly ILogService _log;
    private Window? _window;
    private bool _watching;
    private ThemePreference _preference = ThemePreference.System;

    [ObservableProperty]
    private bool _isDark;

    [ObservableProperty]
    private ImageSource? _logo;

    /// <summary>Logotipo corporativo general (TaskManagerPro.png).</summary>
    public ImageSource? CorporateLogo { get; }

    public ThemeService(ILogService log)
    {
        _log = log;
        CorporateLogo = LoadImage("TaskManagerPro.png", "TaskManagerPro-Light.png", "TaskManagerPro-Dark.png");
        ApplicationThemeManager.Changed += OnThemeManagerChanged;
    }

    public static WindowBackdropType Backdrop =>
        Environment.OSVersion.Version.Build >= 22000 ? WindowBackdropType.Mica : WindowBackdropType.None;

    public void Attach(Window window)
    {
        _window = window;
        Apply(_preference);
    }

    public void Apply(ThemePreference preference)
    {
        _preference = preference;
        try
        {
            if (preference == ThemePreference.System)
            {
                ApplicationThemeManager.Apply(MapSystemTheme(), Backdrop, false);
                if (_window is not null && !_watching)
                {
                    SystemThemeWatcher.Watch(_window, Backdrop, false);
                    _watching = true;
                }
            }
            else
            {
                if (_window is not null && _watching)
                {
                    SystemThemeWatcher.UnWatch(_window);
                    _watching = false;
                }
                ApplicationThemeManager.Apply(preference == ThemePreference.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light, Backdrop, false);
            }
        }
        catch (Exception ex)
        {
            _log.Error("Tema", "No se pudo aplicar el tema.", ex);
        }
        UpdateFromCurrent();
    }

    private static ApplicationTheme MapSystemTheme()
    {
        var sys = ApplicationThemeManager.GetSystemTheme();
        return sys switch
        {
            SystemTheme.Dark or SystemTheme.Glow or SystemTheme.CapturedMotion or SystemTheme.HCBlack or SystemTheme.HC1 or SystemTheme.HC2
                => ApplicationTheme.Dark,
            _ => ApplicationTheme.Light,
        };
    }

    private void OnThemeManagerChanged(ApplicationTheme currentApplicationTheme, Color systemAccent)
    {
        if (Application.Current?.Dispatcher is { } d && !d.CheckAccess())
            d.BeginInvoke(UpdateFromCurrent);
        else
            UpdateFromCurrent();
    }

    private void UpdateFromCurrent()
    {
        IsDark = ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark;
        // Acento de marca en lugar del color de énfasis de Windows (identidad visual propia).
        try { ApplicationAccentColorManager.Apply(BrandColor, IsDark ? ApplicationTheme.Dark : ApplicationTheme.Light); }
        catch (Exception ex) { _log.Error("Tema", "No se pudo aplicar el color de acento.", ex); }
        try { ApplyDesignTokens(IsDark); }
        catch (Exception ex) { _log.Error("Tema", "No se pudieron aplicar los recursos visuales del tema.", ex); }
        Logo = IsDark
            ? LoadImage("TaskManagerPro-Dark.png", "TaskManagerPro.png", "TaskManagerPro-Light.png")
            : LoadImage("TaskManagerPro-Light.png", "TaskManagerPro.png", "TaskManagerPro-Dark.png");
    }

    // ================================================================== tokens de diseño

    /// <summary>Azul de marca, tomado del icono oficial (TaskManagerPro.ico). Se usa con moderación.</summary>
    public static readonly Color BrandColor = Color.FromRgb(0x2F, 0x66, 0xF5);

    /// <summary>
    /// Publica en los recursos de la aplicación los pinceles propios de Task Manager Pro para el tema activo.
    /// Paleta neutra (grises zinc) con un único acento de marca reservado para la acción principal, el foco,
    /// la selección y el marcador del elemento activo. Sin degradados ni brillos decorativos. Las vistas los
    /// usan con DynamicResource, por lo que el cambio de tema se refleja al instante.
    /// </summary>
    private static void ApplyDesignTokens(bool dark)
    {
        var res = Application.Current?.Resources;
        if (res is null) return;

        static SolidColorBrush Solid(Color c) { var s = new SolidColorBrush(c); s.Freeze(); return s; }
        static Color A(Color c, double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B);
        static Color Hex(string h) => (Color)ColorConverter.ConvertFromString(h);

        Color brand = dark ? Hex("#4F7DF7") : BrandColor;
        Color ink = Hex("#09090B");

        // Lienzo y panel central (grises zinc).
        res["App.CanvasBrush"] = Solid(Hex(dark ? "#111113" : "#F4F4F5"));
        res["App.PanelBrush"] = Solid(Hex(dark ? "#18181B" : "#FFFFFF"));
        res["App.PanelRimBrush"] = Solid(Hex(dark ? "#27272A" : "#E4E4E7"));

        // Superficies dentro del panel: mismo tono que el panel, delimitadas por un borde de 1 px.
        res["App.GlassFillBrush"] = Solid(Hex(dark ? "#18181B" : "#FFFFFF"));
        res["App.GlassFillHoverBrush"] = Solid(Hex(dark ? "#1F1F23" : "#FAFAFA"));
        res["App.GlassRimBrush"] = Solid(Hex(dark ? "#27272A" : "#E4E4E7"));
        res["App.GlassRimHoverBrush"] = Solid(Hex(dark ? "#3F3F46" : "#D4D4D8"));
        res["App.ShadowColor"] = dark ? Colors.Black : Hex("#18181B");

        // Pulgar del control segmentado (superficie elevada neutra).
        res["App.ThumbBrush"] = Solid(Hex(dark ? "#2A2A2F" : "#FFFFFF"));
        res["App.ThumbRimBrush"] = Solid(Hex(dark ? "#3A3A40" : "#E4E4E7"));
        res["App.TrackBrush"] = Solid(Hex(dark ? "#141416" : "#F4F4F5"));

        // Acento (solo donde aporta significado).
        res["App.AccentSolidBrush"] = Solid(brand);
        res["App.AccentHoverBrush"] = Solid(dark ? Lighten(brand, 0.10) : Darken(brand, 0.08));
        res["App.AccentPressedBrush"] = Solid(dark ? Darken(brand, 0.08) : Darken(brand, 0.16));
        res["App.AccentSoftBrush"] = Solid(A(brand, dark ? 0.14 : 0.08));
        res["App.AccentSoftStrongBrush"] = Solid(A(brand, dark ? 0.28 : 0.18));
        res["App.AccentTextBrush"] = Solid(dark ? Lighten(brand, 0.35) : Darken(brand, 0.10));

        // Neutros de interacción y texto auxiliar.
        res["App.NavActiveBrush"] = Solid(dark ? A(Colors.White, 0.07) : A(ink, 0.05));
        res["App.RowHoverBrush"] = Solid(dark ? A(Colors.White, 0.03) : A(ink, 0.025));
        res["App.RowSelectedBrush"] = Solid(dark ? A(Colors.White, 0.06) : A(brand, 0.06));
        res["App.HairlineBrush"] = Solid(Hex(dark ? "#232326" : "#EDEDEF"));
        res["App.HeaderTextBrush"] = Solid(Hex(dark ? "#8B8B94" : "#71717A"));
        res["App.MutedTextBrush"] = Solid(Hex(dark ? "#A1A1AA" : "#52525B"));
        // Píldoras de estado: fondo tenue + texto con contraste suficiente en cada tema.
        void Pill(string key, string light, string darkHex)
        {
            Color c = Hex(dark ? darkHex : light);
            res[$"App.Pill{key}FgBrush"] = Solid(c);
            res[$"App.Pill{key}BgBrush"] = Solid(A(c, dark ? 0.16 : 0.11));
            res[$"App.Pill{key}DotBrush"] = Solid(c);
        }
        Pill("Success", "#15803D", "#4ADE80");
        Pill("Running", "#1D4ED8", "#60A5FA");
        Pill("Warning", "#B45309", "#FBBF24");
        Pill("Danger", "#B91C1C", "#F87171");
        Pill("Neutral", "#71717A", "#A1A1AA");
    }

    private static Color Lighten(Color c, double t) => Color.FromRgb(
        (byte)(c.R + (255 - c.R) * t), (byte)(c.G + (255 - c.G) * t), (byte)(c.B + (255 - c.B) * t));

    private static Color Darken(Color c, double t) => Color.FromRgb(
        (byte)(c.R * (1 - t)), (byte)(c.G * (1 - t)), (byte)(c.B * (1 - t)));

    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Carga la primera variante válida; si una falta o está dañada, se registra y se usa la siguiente.</summary>
    private ImageSource? LoadImage(params string[] candidates)
    {
        foreach (var name in candidates)
        {
            if (_cache.TryGetValue(name, out var cached) && cached is not null) return cached;
            try
            {
                var img = new BitmapImage();
                img.BeginInit();
                img.UriSource = new Uri(IconBase + name, UriKind.Absolute);
                img.CacheOption = BitmapCacheOption.OnLoad;
                img.EndInit();
                img.Freeze();
                _cache[name] = img;
                return img;
            }
            catch (Exception ex)
            {
                _log.Error("Recursos", $"No se pudo cargar el recurso gráfico {name}; se usará otra variante oficial.", ex);
                _cache[name] = null;
            }
        }
        return null;
    }
}
