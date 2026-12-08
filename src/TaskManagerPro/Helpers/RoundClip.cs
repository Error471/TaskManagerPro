using System.Windows;
using System.Windows.Media;

namespace TaskManagerPro.Helpers;

/// <summary>Recorta un elemento con esquinas redondeadas (ClipToBounds solo recorta en rectángulo).</summary>
public static class RoundClip
{
    public static readonly DependencyProperty RadiusProperty = DependencyProperty.RegisterAttached(
        "Radius", typeof(double), typeof(RoundClip), new PropertyMetadata(0.0, OnChanged));

    public static double GetRadius(DependencyObject d) => (double)d.GetValue(RadiusProperty);
    public static void SetRadius(DependencyObject d, double value) => d.SetValue(RadiusProperty, value);

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement el) return;
        el.SizeChanged -= OnSize;
        if ((double)e.NewValue <= 0) { el.Clip = null; return; }
        el.SizeChanged += OnSize;
        Apply(el);
    }

    private static void OnSize(object sender, SizeChangedEventArgs e) => Apply((FrameworkElement)sender);

    private static void Apply(FrameworkElement el)
    {
        double r = GetRadius(el);
        el.Clip = new RectangleGeometry(new Rect(0, 0, el.ActualWidth, el.ActualHeight), r, r);
    }
}
