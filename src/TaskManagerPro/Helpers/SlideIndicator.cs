using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TaskManagerPro.Helpers;

/// <summary>
/// Indicador que se desliza hasta el elemento activo (menú lateral, chips de filtro), como las barras de
/// navegación de navbar.gallery. El contenedor declara <c>IndicatorName</c>: el nombre de un elemento
/// colocado en un <see cref="Canvas"/> que comparte origen con el contenedor. En un <see cref="ListBox"/>
/// el indicador se busca en la plantilla; en un panel, en el ámbito de nombres de la vista.
/// La primera colocación y los cambios de tamaño no se animan; el cambio de selección sí (220 ms).
/// </summary>
public static class SlideIndicator
{
    private static readonly IEasingFunction Ease = Easings.InOut;
    private static readonly IEasingFunction EaseOut = Easings.Out;

    public static readonly DependencyProperty IndicatorNameProperty = DependencyProperty.RegisterAttached(
        "IndicatorName", typeof(string), typeof(SlideIndicator), new PropertyMetadata(null, OnChanged));

    public static string? GetIndicatorName(DependencyObject d) => (string?)d.GetValue(IndicatorNameProperty);
    public static void SetIndicatorName(DependencyObject d, string? value) => d.SetValue(IndicatorNameProperty, value);

    private static readonly DependencyProperty PlacedProperty =
        DependencyProperty.RegisterAttached("Placed", typeof(bool), typeof(SlideIndicator));

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement host) return;
        host.Loaded += (_, _) => Update(host, animate: false);
        host.SizeChanged += (_, _) => Update(host, animate: false);
        host.IsVisibleChanged += (_, a) => { if ((bool)a.NewValue) Update(host, animate: false); };
        if (host is Selector sel)
        {
            sel.SelectionChanged += (_, _) => host.Dispatcher.BeginInvoke(() => Update(host, animate: true),
                System.Windows.Threading.DispatcherPriority.Loaded);
        }
        else
        {
            host.AddHandler(ToggleButton.CheckedEvent, new RoutedEventHandler((_, _) =>
                host.Dispatcher.BeginInvoke(() => Update(host, animate: true), System.Windows.Threading.DispatcherPriority.Loaded)));
            host.AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler((_, _) => Update(host, animate: false)));
        }
    }

    private static FrameworkElement? FindIndicator(FrameworkElement host)
    {
        string? name = GetIndicatorName(host);
        if (string.IsNullOrEmpty(name)) return null;
        if (host is Control c && c.Template?.FindName(name, c) is FrameworkElement t) return t;
        return host.FindName(name) as FrameworkElement;
    }

    private static FrameworkElement? FindActive(FrameworkElement host)
    {
        if (host is ListBox lb)
            return lb.SelectedItem is null ? null : lb.ItemContainerGenerator.ContainerFromItem(lb.SelectedItem) as FrameworkElement;
        return FindCheckedToggle(host);
    }

    private static FrameworkElement? FindCheckedToggle(DependencyObject root)
    {
        int n = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < n; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is RadioButton { IsChecked: true, IsVisible: true } rb) return rb;
            if (child is RadioButton) continue;
            if (FindCheckedToggle(child) is { } found) return found;
        }
        return null;
    }

    private static void Update(FrameworkElement host, bool animate)
    {
        var indicator = FindIndicator(host);
        if (indicator?.Parent is not FrameworkElement layer) return;
        var target = FindActive(host);
        if (target is null || !target.IsVisible || target.ActualWidth <= 0)
        {
            Animate(indicator, UIElement.OpacityProperty, 0, 150, EaseOut, animate);
            host.SetValue(PlacedProperty, false);
            return;
        }

        Point origin;
        try { origin = target.TransformToVisual(layer).Transform(new Point(0, 0)); }
        catch (InvalidOperationException) { return; }

        if (indicator.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            indicator.RenderTransform = tt;
        }

        // Si aún no estaba colocado, aparece en su sitio sin deslizarse desde el origen.
        bool slide = animate && (bool)host.GetValue(PlacedProperty) && !Motion.ReducedMotion;
        Animate(tt, TranslateTransform.XProperty, origin.X, 220, Ease, slide);
        Animate(tt, TranslateTransform.YProperty, origin.Y, 220, Ease, slide);
        Animate(indicator, FrameworkElement.WidthProperty, target.ActualWidth, 220, Ease, slide);
        Animate(indicator, FrameworkElement.HeightProperty, target.ActualHeight, 220, Ease, slide);
        Animate(indicator, UIElement.OpacityProperty, 1, 150, EaseOut, animate && !Motion.ReducedMotion);
        host.SetValue(PlacedProperty, true);
    }

    private static void Animate(IAnimatable target, DependencyProperty prop, double to, int ms, IEasingFunction ease, bool animate)
    {
        if (!animate)
        {
            target.BeginAnimation(prop, null);
            ((DependencyObject)target).SetValue(prop, to);
            return;
        }
        target.BeginAnimation(prop, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = ease },
            HandoffBehavior.SnapshotAndReplace);
    }
}
