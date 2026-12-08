using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TaskManagerPro.Helpers;

/// <summary>
/// Microinteracciones reutilizables mediante propiedades adjuntas:
/// <list type="bullet">
/// <item><c>PressScale</c>: escala sutil al pulsar con el ratón (respuesta táctil).</item>
/// <item><c>HoverLift</c>: elevación de unos píxeles al pasar el ratón.</item>
/// <item><c>EnterOnVisible</c>: aparición suave (opacidad + desplazamiento corto) cuando el elemento se muestra;
/// con <c>EnterDelay</c> se escalonan las secciones de una página (entrada escalonada de MotionSites).</item>
/// <item><c>Leaving</c>: salida breve (fundido + desplazamiento) antes de que el elemento se retire.</item>
/// <item><c>RollText</c>: el texto nuevo «rueda» desde abajo al cambiar (títulos de sección).</item>
/// </list>
/// Solo se animan transformaciones y opacidad. Las acciones de teclado nunca se animan y, si Windows
/// tiene desactivadas las animaciones del sistema, los movimientos se omiten.
/// </summary>
public static class Motion
{
    // Curva de salida «--out» de MotionSites: cubic-bezier(.16, 1, .3, 1).
    private static readonly IEasingFunction EaseOut = Easings.Out;

    /// <summary>Indica si el usuario ha desactivado las animaciones en Windows.</summary>
    public static bool ReducedMotion => !SystemParameters.ClientAreaAnimation;

    // ------------------------------------------------------------------ transform por elemento

    private sealed record Parts(ScaleTransform Scale, TranslateTransform Translate);

    private static readonly DependencyProperty PartsProperty =
        DependencyProperty.RegisterAttached("Parts", typeof(Parts), typeof(Motion));

    private static Parts EnsureParts(UIElement el)
    {
        if (el.GetValue(PartsProperty) is Parts p) return p;
        var scale = new ScaleTransform(1, 1);
        var translate = new TranslateTransform();
        var group = new TransformGroup();
        group.Children.Add(scale);
        group.Children.Add(translate);
        el.RenderTransform = group;
        el.RenderTransformOrigin = new Point(0.5, 0.5);
        p = new Parts(scale, translate);
        el.SetValue(PartsProperty, p);
        return p;
    }

    private static void Animate(Animatable target, DependencyProperty prop, double to, int ms)
    {
        if (ReducedMotion) { target.BeginAnimation(prop, null); target.SetValue(prop, to); return; }
        var anim = new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = EaseOut };
        target.BeginAnimation(prop, anim, HandoffBehavior.SnapshotAndReplace);
    }

    // ------------------------------------------------------------------ PressScale

    public static readonly DependencyProperty PressScaleProperty = DependencyProperty.RegisterAttached(
        "PressScale", typeof(double), typeof(Motion), new PropertyMetadata(1.0, OnPressScaleChanged));

    public static double GetPressScale(DependencyObject d) => (double)d.GetValue(PressScaleProperty);
    public static void SetPressScale(DependencyObject d, double value) => d.SetValue(PressScaleProperty, value);

    private static void OnPressScaleChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.PreviewMouseLeftButtonDown -= OnPressDown;
        el.PreviewMouseLeftButtonUp -= OnPressUp;
        el.MouseLeave -= OnPressLeave;
        if ((double)e.NewValue >= 1.0) return;
        EnsureParts(el);
        el.PreviewMouseLeftButtonDown += OnPressDown;
        el.PreviewMouseLeftButtonUp += OnPressUp;
        el.MouseLeave += OnPressLeave;
    }

    private static void OnPressDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not UIElement el || !el.IsEnabled) return;
        var p = EnsureParts(el);
        double s = GetPressScale(el);
        Animate(p.Scale, ScaleTransform.ScaleXProperty, s, 110);
        Animate(p.Scale, ScaleTransform.ScaleYProperty, s, 110);
    }

    private static void OnPressUp(object sender, MouseButtonEventArgs e) => Release(sender);
    private static void OnPressLeave(object sender, MouseEventArgs e) => Release(sender);

    private static void Release(object sender)
    {
        if (sender is not UIElement el) return;
        var p = EnsureParts(el);
        Animate(p.Scale, ScaleTransform.ScaleXProperty, 1, 180);
        Animate(p.Scale, ScaleTransform.ScaleYProperty, 1, 180);
    }

    // ------------------------------------------------------------------ HoverLift

    public static readonly DependencyProperty HoverLiftProperty = DependencyProperty.RegisterAttached(
        "HoverLift", typeof(double), typeof(Motion), new PropertyMetadata(0.0, OnHoverLiftChanged));

    public static double GetHoverLift(DependencyObject d) => (double)d.GetValue(HoverLiftProperty);
    public static void SetHoverLift(DependencyObject d, double value) => d.SetValue(HoverLiftProperty, value);

    private static void OnHoverLiftChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el) return;
        el.MouseEnter -= OnLiftEnter;
        el.MouseLeave -= OnLiftLeave;
        if ((double)e.NewValue <= 0) return;
        EnsureParts(el);
        el.MouseEnter += OnLiftEnter;
        el.MouseLeave += OnLiftLeave;
    }

    private static void OnLiftEnter(object sender, MouseEventArgs e)
    {
        if (sender is not UIElement el || !el.IsEnabled) return;
        Animate(EnsureParts(el).Translate, TranslateTransform.YProperty, -GetHoverLift(el), 160);
    }

    private static void OnLiftLeave(object sender, MouseEventArgs e)
    {
        if (sender is UIElement el) Animate(EnsureParts(el).Translate, TranslateTransform.YProperty, 0, 200);
    }

    // ------------------------------------------------------------------ EnterOnVisible

    public static readonly DependencyProperty EnterOnVisibleProperty = DependencyProperty.RegisterAttached(
        "EnterOnVisible", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnEnterChanged));

    public static bool GetEnterOnVisible(DependencyObject d) => (bool)d.GetValue(EnterOnVisibleProperty);
    public static void SetEnterOnVisible(DependencyObject d, bool value) => d.SetValue(EnterOnVisibleProperty, value);

    /// <summary>Retardo de entrada en milisegundos (para escalonar grupos pequeños).</summary>
    public static readonly DependencyProperty EnterDelayProperty = DependencyProperty.RegisterAttached(
        "EnterDelay", typeof(int), typeof(Motion), new PropertyMetadata(0));

    public static int GetEnterDelay(DependencyObject d) => (int)d.GetValue(EnterDelayProperty);
    public static void SetEnterDelay(DependencyObject d, int value) => d.SetValue(EnterDelayProperty, value);

    /// <summary>Desplazamiento inicial (px). Positivo en Y: entra desde abajo; usar EnterFromX para lateral.</summary>
    public static readonly DependencyProperty EnterOffsetProperty = DependencyProperty.RegisterAttached(
        "EnterOffset", typeof(double), typeof(Motion), new PropertyMetadata(8.0));

    public static double GetEnterOffset(DependencyObject d) => (double)d.GetValue(EnterOffsetProperty);
    public static void SetEnterOffset(DependencyObject d, double value) => d.SetValue(EnterOffsetProperty, value);

    public static readonly DependencyProperty EnterFromXProperty = DependencyProperty.RegisterAttached(
        "EnterFromX", typeof(bool), typeof(Motion), new PropertyMetadata(false));

    public static bool GetEnterFromX(DependencyObject d) => (bool)d.GetValue(EnterFromXProperty);
    public static void SetEnterFromX(DependencyObject d, bool value) => d.SetValue(EnterFromXProperty, value);

    private static void OnEnterChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        el.IsVisibleChanged -= OnVisibleChanged;
        el.Loaded -= OnLoadedEnter;
        if (!(bool)e.NewValue) return;
        el.IsVisibleChanged += OnVisibleChanged;
        el.Loaded += OnLoadedEnter;
    }

    private static void OnLoadedEnter(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement el && el.IsVisible) PlayEnter(el);
    }

    private static void OnVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is FrameworkElement el && (bool)e.NewValue && el.IsLoaded) PlayEnter(el);
    }

    private static void PlayEnter(FrameworkElement el)
    {
        var p = EnsureParts(el);
        if (ReducedMotion)
        {
            // Movimiento reducido: solo un fundido breve, sin desplazamiento.
            el.BeginAnimation(UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
            return;
        }

        var delay = TimeSpan.FromMilliseconds(GetEnterDelay(el));
        var duration = TimeSpan.FromMilliseconds(260);
        double offset = GetEnterOffset(el);
        var prop = GetEnterFromX(el) ? TranslateTransform.XProperty : TranslateTransform.YProperty;

        // El elemento permanece invisible durante el retardo y después aparece con la curva de salida.
        var fade = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(delay + duration), EaseOut));
        el.BeginAnimation(UIElement.OpacityProperty, fade);

        var move = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(offset, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(offset, KeyTime.FromTimeSpan(delay)));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay + duration), EaseOut));
        p.Translate.BeginAnimation(prop, move);
    }

    // ------------------------------------------------------------------ Leaving

    /// <summary>Duración de la salida; quien retira el elemento debe esperar al menos este tiempo.</summary>
    public const int LeaveMilliseconds = 160;

    /// <summary>
    /// Al pasar a <c>true</c> el elemento se desvanece y baja unos píxeles con aceleración (160 ms), y deja
    /// de recibir el ratón. Lo retira después quien lo gestiona (por ejemplo, el servicio de avisos).
    /// </summary>
    public static readonly DependencyProperty LeavingProperty = DependencyProperty.RegisterAttached(
        "Leaving", typeof(bool), typeof(Motion), new PropertyMetadata(false, OnLeavingChanged));

    public static bool GetLeaving(DependencyObject d) => (bool)d.GetValue(LeavingProperty);
    public static void SetLeaving(DependencyObject d, bool value) => d.SetValue(LeavingProperty, value);

    private static void OnLeavingChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement el || !(bool)e.NewValue) return;
        el.IsHitTestVisible = false;
        if (ReducedMotion || !el.IsVisible) { el.Opacity = 0; return; }

        var duration = TimeSpan.FromMilliseconds(LeaveMilliseconds);
        el.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, duration) { EasingFunction = Easings.Exit });
        EnsureParts(el).Translate.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(6, duration) { EasingFunction = Easings.Exit });
    }

    // ------------------------------------------------------------------ RollText

    /// <summary>
    /// Texto de un <see cref="System.Windows.Controls.TextBlock"/> que, al cambiar, entra desde abajo con
    /// fundido (280 ms, curva de salida), como los títulos que «ruedan» al cambiar de sala en el panel
    /// «Smart Home» de MotionSites. Indica qué ha cambiado sin mover el resto de la página.
    /// </summary>
    public static readonly DependencyProperty RollTextProperty = DependencyProperty.RegisterAttached(
        "RollText", typeof(string), typeof(Motion), new PropertyMetadata(null, OnRollTextChanged));

    public static string? GetRollText(DependencyObject d) => (string?)d.GetValue(RollTextProperty);
    public static void SetRollText(DependencyObject d, string? value) => d.SetValue(RollTextProperty, value);

    /// <summary>Retardo (ms) del rodado, para escalonar título y subtítulo.</summary>
    public static readonly DependencyProperty RollDelayProperty = DependencyProperty.RegisterAttached(
        "RollDelay", typeof(int), typeof(Motion), new PropertyMetadata(0));

    public static int GetRollDelay(DependencyObject d) => (int)d.GetValue(RollDelayProperty);
    public static void SetRollDelay(DependencyObject d, int value) => d.SetValue(RollDelayProperty, value);

    private static void OnRollTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not System.Windows.Controls.TextBlock tb) return;
        tb.Text = (string?)e.NewValue ?? string.Empty;
        if (e.OldValue is null || Equals(e.OldValue, e.NewValue) || !tb.IsLoaded || !tb.IsVisible || ReducedMotion) return;

        var delay = TimeSpan.FromMilliseconds(GetRollDelay(tb));
        var duration = TimeSpan.FromMilliseconds(280);

        var fade = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        fade.KeyFrames.Add(new DiscreteDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay)));
        fade.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(delay + duration), EaseOut));
        tb.BeginAnimation(UIElement.OpacityProperty, fade);

        var move = new DoubleAnimationUsingKeyFrames { Duration = delay + duration, FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(TimeSpan.Zero)));
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(8, KeyTime.FromTimeSpan(delay)));
        move.KeyFrames.Add(new EasingDoubleKeyFrame(0, KeyTime.FromTimeSpan(delay + duration), EaseOut));
        EnsureParts(tb).Translate.BeginAnimation(TranslateTransform.YProperty, move);
    }
}
