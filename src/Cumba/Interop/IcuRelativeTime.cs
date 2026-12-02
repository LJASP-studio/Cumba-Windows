using System.Runtime.InteropServices;
using Cumba.Core.Clipboard;

namespace Cumba.Interop;

/// <summary>
/// "now", "5m ago", "yesterday" in the interface language, from the ICU that Windows ships
/// (icu.dll, documented since Windows 10 1903): the same CLDR words the Mac's narrow relative
/// format uses, with no strings of Cumba's own. UI thread only.
/// </summary>
internal static class IcuRelativeTime
{
    private const int StyleNarrow = 2;
    private const int CapitalizationNone = 256;
    private const int Capacity = 64;

    private static readonly Dictionary<string, IntPtr> Formatters = [];
    private static bool unavailable;

    /// <param name="language">The interface language: "en", "tr", "es-419"…</param>
    /// <returns>Null when ICU can't say it; the caller writes the time instead.</returns>
    public static string? Format(string language, int value, RelativeUnit unit)
    {
        if (unavailable)
        {
            return null;
        }
        try
        {
            var formatter = FormatterFor(language);
            if (formatter == IntPtr.Zero)
            {
                return null;
            }
            var buffer = Marshal.AllocHGlobal(Capacity * sizeof(char));
            try
            {
                var status = 0;
                var length = ureldatefmt_format(formatter, value, (int)unit, buffer, Capacity, ref status);
                return status > 0 || length <= 0 ? null : Marshal.PtrToStringUni(buffer, Math.Min(length, Capacity));
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            unavailable = true;
            Shell.Log.Write($"relative time unavailable: {e.GetType().Name}");
            return null;
        }
    }

    private static IntPtr FormatterFor(string language)
    {
        if (Formatters.TryGetValue(language, out var known))
        {
            return known;
        }
        var status = 0;
        var formatter = ureldatefmt_open(language.Replace('-', '_'), IntPtr.Zero, StyleNarrow, CapitalizationNone, ref status);
        if (status > 0)
        {
            formatter = IntPtr.Zero;
        }
        Formatters[language] = formatter;
        return formatter;
    }

    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern IntPtr ureldatefmt_open(
        [MarshalAs(UnmanagedType.LPStr)] string locale, IntPtr numberFormat, int width, int capitalization, ref int status);

    [DllImport("icu.dll", CallingConvention = CallingConvention.Cdecl, ExactSpelling = true)]
    private static extern int ureldatefmt_format(IntPtr formatter, double offset, int unit, IntPtr result, int capacity, ref int status);
}
