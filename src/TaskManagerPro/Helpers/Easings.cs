using System.Windows.Media.Animation;

namespace TaskManagerPro.Helpers;

/// <summary>
/// Curvas de movimiento compartidas por toda la interfaz. Los valores proceden de los tokens de easing de
/// los diseños de MotionSites («Smart Home»): <c>--out: cubic-bezier(.16,1,.3,1)</c> para entradas y
/// respuestas, y <c>--ease: cubic-bezier(.65,0,.35,1)</c> para desplazamientos entre dos posiciones.
/// La salida (<c>Exit</c>) es una aceleración estándar para que lo que se va no compita con lo que llega.
/// </summary>
public static class Easings
{
    /// <summary>Entradas, respuestas a la pulsación y cambios de valor.</summary>
    public static readonly IEasingFunction Out = new CubicBezierEase(0.16, 1, 0.3, 1);

    /// <summary>Movimientos de un punto a otro (indicadores deslizantes).</summary>
    public static readonly IEasingFunction InOut = new CubicBezierEase(0.65, 0, 0.35, 1);

    /// <summary>Elementos que desaparecen (avisos que se cierran).</summary>
    public static readonly IEasingFunction Exit = new CubicBezierEase(0.4, 0, 1, 1);
}

/// <summary>
/// Equivalente WPF de <c>cubic-bezier(x1, y1, x2, y2)</c> de CSS: curva de Bézier cúbica con extremos
/// (0,0) y (1,1). Se resuelve x(t) = progreso con Newton-Raphson y, si no converge, por bisección.
/// Es inmutable y segura entre hilos.
/// </summary>
public sealed class CubicBezierEase : IEasingFunction
{
    private readonly double _ax, _bx, _cx, _ay, _by, _cy;

    public CubicBezierEase(double x1, double y1, double x2, double y2)
    {
        if (x1 is < 0 or > 1 || x2 is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(x1), "Las abscisas de control deben estar entre 0 y 1.");
        _cx = 3 * x1;
        _bx = 3 * (x2 - x1) - _cx;
        _ax = 1 - _cx - _bx;
        _cy = 3 * y1;
        _by = 3 * (y2 - y1) - _cy;
        _ay = 1 - _cy - _by;
    }

    private double X(double t) => ((_ax * t + _bx) * t + _cx) * t;
    private double Y(double t) => ((_ay * t + _by) * t + _cy) * t;
    private double DX(double t) => (3 * _ax * t + 2 * _bx) * t + _cx;

    public double Ease(double normalizedTime)
    {
        double x = normalizedTime;
        if (x <= 0) return 0;
        if (x >= 1) return 1;

        double t = x;
        for (int i = 0; i < 8; i++)
        {
            double err = X(t) - x;
            if (Math.Abs(err) < 1e-6) return Y(t);
            double d = DX(t);
            if (Math.Abs(d) < 1e-6) break;
            t -= err / d;
        }

        double lo = 0, hi = 1;
        t = x;
        for (int i = 0; i < 30; i++)
        {
            double v = X(t);
            if (Math.Abs(v - x) < 1e-6) break;
            if (v < x) lo = t; else hi = t;
            t = (lo + hi) / 2;
        }
        return Y(t);
    }
}
