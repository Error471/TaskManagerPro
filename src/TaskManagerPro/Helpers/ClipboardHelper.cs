using System.Runtime.InteropServices;
using System.Windows;

namespace TaskManagerPro;

/// <summary>Acceso al portapapeles tolerante a bloqueos temporales por otras aplicaciones.</summary>
public static class ClipboardHelper
{
    public static bool TrySetText(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return true;
            }
            catch (COMException)
            {
                Thread.Sleep(40);
            }
            catch (ExternalException)
            {
                Thread.Sleep(40);
            }
        }
        return false;
    }
}
