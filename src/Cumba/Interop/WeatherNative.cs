using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>The user's measurement system from Windows' region settings, for °C or °F.</summary>
internal static class WeatherNative
{
    private const uint LOCALE_IMEASURE = 0x0000000D;
    private const uint LOCALE_RETURN_NUMBER = 0x20000000;

    /// <summary>
    /// The Mac's rule: Fahrenheit where the measurement system is US. Windows keeps it per
    /// user (Region > Additional settings > Measurement system): 0 metric, 1 U.S.
    /// </summary>
    public static bool UsesFahrenheit()
    {
        // A null locale name is LOCALE_NAME_USER_DEFAULT; with RETURN_NUMBER the answer is a DWORD (two WCHARs).
        return GetLocaleInfoEx(null, LOCALE_IMEASURE | LOCALE_RETURN_NUMBER, out var measure, 2) != 0 && measure == 1;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int GetLocaleInfoEx(string? localeName, uint type, out uint data, int size);
}
