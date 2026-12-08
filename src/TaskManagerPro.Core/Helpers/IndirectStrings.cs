using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;

namespace TaskManagerPro.Core.Helpers;

/// <summary>
/// Resuelve cadenas indirectas del tipo <c>$(@%SystemRoot%\system32\x.dll,-101)</c> que Windows
/// utiliza en el autor y la descripción de sus tareas, y traduce SID a nombres de cuenta.
/// </summary>
public static partial class IndirectStrings
{
    private static readonly ConcurrentDictionary<string, string> Cache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, string> SidCache = new(StringComparer.OrdinalIgnoreCase);

    [LibraryImport("shlwapi.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHLoadIndirectString(string pszSource, [Out] char[] pszOutBuf, int cchOutBuf, IntPtr ppvReserved);

    public static bool IsIndirect(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith("$(@", StringComparison.Ordinal) && value.EndsWith(')');

    public static string Resolve(string? value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        if (!IsIndirect(value)) return value;
        return Cache.GetOrAdd(value, static v =>
        {
            try
            {
                // Formato esperado por SHLoadIndirectString: "@archivo,-id"
                string src = v[2..^1];
                var buf = new char[1024];
                int hr = SHLoadIndirectString(src, buf, buf.Length, IntPtr.Zero);
                if (hr == 0)
                {
                    int len = Array.IndexOf(buf, '\0');
                    string s = new(buf, 0, len < 0 ? buf.Length : len);
                    if (!string.IsNullOrWhiteSpace(s)) return s;
                }
            }
            catch
            {
                // Se devuelve el valor original sin inventar contenido.
            }
            return v;
        });
    }

    /// <summary>Convierte un SID (S-1-5-18) en un nombre de cuenta legible; si no es un SID, devuelve el valor tal cual.</summary>
    public static string ResolveAccount(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return string.Empty;
        if (!value.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)) return value;
        return SidCache.GetOrAdd(value, static v =>
        {
            try
            {
                var sid = new SecurityIdentifier(v);
                return $"{sid.Translate(typeof(NTAccount)).Value} ({v})";
            }
            catch
            {
                return v;
            }
        });
    }
}
