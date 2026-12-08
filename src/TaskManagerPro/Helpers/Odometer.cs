using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace TaskManagerPro.Helpers;

/// <summary>
/// Cifra que «rueda» cuando cambia (versión sobria de «Counter» de React Bits): el valor nuevo entra
/// desde abajo si sube y desde arriba si baja, con un desplazamiento corto y fundido (240 ms, salida).
/// El primer valor se muestra sin animación y, con las animaciones de Windows desactivadas, el cambio
/// es instantáneo. Así el usuario percibe qué indicador ha variado tras un refresco.
/// </summary>
public static class Odometer
{
    private static readonly IEasingFunction Ease = Easings.Out;

    public static readonly DependencyProperty ValueProperty = DependencyProperty.RegisterAttached(
        "Value", typeof(int), typeof(Odometer), new PropertyMetadata(int.MinValue, OnValueChanged));

    public static int GetValue(DependencyObject d) => (int)d.GetValue(ValueProperty);
    public static void SetValue(DependencyObject d, int value) => d.SetValue(ValueProperty, value);

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        int to = (int)e.NewValue;
        int from = (int)e.OldValue;
        tb.Text = to.ToString("N0", CultureInfo.CurrentCulture);
        if (from == int.MinValue || from == to || !tb.IsLoaded || !tb.IsVisible || Motion.ReducedMotion) return;

        if (tb.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            tb.RenderTransform = tt;
        }
        var duration = TimeSpan.FromMilliseconds(240);
        tt.BeginAnimation(TranslateTransform.YProperty,
            new DoubleAnimation(to > from ? 10 : -10, 0, duration) { EasingFunction = Ease });
        tb.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, duration) { EasingFunction = Ease });
    }
}
