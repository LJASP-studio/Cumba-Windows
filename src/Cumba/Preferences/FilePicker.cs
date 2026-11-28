using System.Runtime.InteropServices;
using Cumba.Interop;

namespace Cumba.Preferences;

/// <summary>
/// The classic Open and Save dialogs. The WinRT pickers fail in an app running elevated, which
/// is how every app runs while UAC is off, so these work everywhere.
/// </summary>
internal static class FilePicker
{
    private const int OFN_OVERWRITEPROMPT = 0x00000002;
    private const int OFN_NOCHANGEDIR = 0x00000008;
    private const int OFN_PATHMUSTEXIST = 0x00000800;
    private const int OFN_FILEMUSTEXIST = 0x00001000;
    private const int OFN_EXPLORER = 0x00080000;
    private const int MaxPath = 4096;

    public static string? Open(IntPtr owner, string filterName) =>
        Run(owner, filterName, null, save: false);

    public static string? Save(IntPtr owner, string filterName, string fileName) =>
        Run(owner, filterName, fileName, save: true);

    private static string? Run(IntPtr owner, string filterName, string? fileName, bool save)
    {
        var buffer = Marshal.AllocHGlobal(MaxPath * 2);
        try
        {
            var initial = (fileName ?? "").ToCharArray();
            var chars = new char[MaxPath];
            Array.Copy(initial, chars, Math.Min(initial.Length, MaxPath - 1));
            Marshal.Copy(chars, 0, buffer, MaxPath);
            var options = new Native.OPENFILENAMEW
            {
                lStructSize = Marshal.SizeOf<Native.OPENFILENAMEW>(),
                hwndOwner = owner,
                lpstrFilter = $"{filterName} (*.json)\0*.json\0\0",
                nFilterIndex = 1,
                lpstrFile = buffer,
                nMaxFile = MaxPath,
                lpstrDefExt = "json",
                Flags = OFN_EXPLORER | OFN_NOCHANGEDIR | OFN_PATHMUSTEXIST | (save ? OFN_OVERWRITEPROMPT : OFN_FILEMUSTEXIST),
            };
            var ok = save ? Native.GetSaveFileNameW(ref options) : Native.GetOpenFileNameW(ref options);
            return ok ? Marshal.PtrToStringUni(buffer) : null;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
