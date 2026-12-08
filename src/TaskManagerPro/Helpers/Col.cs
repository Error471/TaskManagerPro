using System.Windows;

namespace TaskManagerPro.Helpers;

/// <summary>Propiedades adjuntas para identificar columnas del listado de forma estable al persistirlas.</summary>
public static class Col
{
    public static readonly DependencyProperty KeyProperty =
        DependencyProperty.RegisterAttached("Key", typeof(string), typeof(Col), new PropertyMetadata(string.Empty));

    public static string GetKey(DependencyObject o) => (string)o.GetValue(KeyProperty);
    public static void SetKey(DependencyObject o, string value) => o.SetValue(KeyProperty, value);

    /// <summary>Indica si el usuario puede ocultar la columna.</summary>
    public static readonly DependencyProperty CanHideProperty =
        DependencyProperty.RegisterAttached("CanHide", typeof(bool), typeof(Col), new PropertyMetadata(true));

    public static bool GetCanHide(DependencyObject o) => (bool)o.GetValue(CanHideProperty);
    public static void SetCanHide(DependencyObject o, bool value) => o.SetValue(CanHideProperty, value);

    /// <summary>Nombre legible para el menú de columnas.</summary>
    public static readonly DependencyProperty TitleProperty =
        DependencyProperty.RegisterAttached("Title", typeof(string), typeof(Col), new PropertyMetadata(string.Empty));

    public static string GetTitle(DependencyObject o) => (string)o.GetValue(TitleProperty);
    public static void SetTitle(DependencyObject o, string value) => o.SetValue(TitleProperty, value);
}
