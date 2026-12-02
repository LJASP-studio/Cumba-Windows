using System.Runtime.InteropServices;

namespace Cumba.Interop;

/// <summary>
/// The Common Item Dialog (IFileOpenDialog), for picking a Shortcuts favorite: a file or app
/// (shortcuts kept as .lnk, not followed) or a folder. Runs in process, so it also works when
/// the app runs elevated, where the WinRT pickers fail. Also the Apps folder's items, for the
/// Start menu's apps. Method order follows shobjidl_core.h.
/// </summary>
internal static class ShortcutsNative
{
    public const uint FOS_NOCHANGEDIR = 0x00000008;
    public const uint FOS_PICKFOLDERS = 0x00000020;
    public const uint FOS_FORCEFILESYSTEM = 0x00000040;
    public const uint FOS_PATHMUSTEXIST = 0x00000800;
    public const uint FOS_FILEMUSTEXIST = 0x00001000;
    public const uint FOS_NODEREFERENCELINKS = 0x00100000;
    public const uint SIGDN_FILESYSPATH = 0x80058000;
    /// <summary>HRESULT_FROM_WIN32(ERROR_CANCELLED): the user closed the dialog.</summary>
    public const int ErrorCancelled = unchecked((int)0x800704C7);

    public static readonly Guid ShellItemId = new("43826d1e-e718-42ee-bc55-a1e261c37bfe");

    [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
    public class FileOpenDialog
    {
    }

    [ComImport, Guid("d57c7288-d4ad-4768-be02-9d969532d960"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOpenDialog
    {
        // IModalWindow
        [PreserveSig]
        int Show(IntPtr owner);

        // IFileDialog
        void SetFileTypes(uint count, IntPtr filterSpecs);
        void SetFileTypeIndex(uint index);
        void GetFileTypeIndex(out uint index);
        void Advise(IntPtr events, out uint cookie);
        void Unadvise(uint cookie);
        void SetOptions(uint options);
        void GetOptions(out uint options);
        void SetDefaultFolder(IShellItem folder);
        void SetFolder(IShellItem folder);
        void GetFolder(out IShellItem folder);
        void GetCurrentSelection(out IShellItem item);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
        void GetFileName(out IntPtr name);
        void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
        void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
        void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
        void GetResult(out IShellItem item);
        void AddPlace(IShellItem item, int placement);
        void SetDefaultExtension([MarshalAs(UnmanagedType.LPWStr)] string extension);
        void Close(int result);
        void SetClientGuid(ref Guid guid);
        void ClearClientData();
        void SetFilter(IntPtr filter);

        // IFileOpenDialog
        void GetResults(out IntPtr items);
        void GetSelectedItems(out IntPtr items);
    }

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, ref Guid handler, ref Guid interfaceId, out IntPtr result);
        void GetParent(out IShellItem parent);
        void GetDisplayName(uint form, out IntPtr name);
        void GetAttributes(uint mask, out uint attributes);
        void Compare(IShellItem other, uint hint, out int order);
    }

    public const uint SIGDN_NORMALDISPLAY = 0x00000000;
    public const uint SIGDN_PARSINGNAME = 0x80018001;
    /// <summary>FOLDERID_AppsFolder: the Start menu's list of apps.</summary>
    public static readonly Guid AppsFolderId = new("1e87508d-89c2-42f0-8a7e-645a0f50ca58");
    public static readonly Guid EnumItemsHandler = new("94f60519-2850-4924-aa5a-d15e84868039");
    public static readonly Guid EnumShellItemsId = new("70629033-e363-4a28-a567-0db78006e6d7");

    [ComImport, Guid("70629033-e363-4a28-a567-0db78006e6d7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IEnumShellItems
    {
        [PreserveSig]
        int Next(uint count, [MarshalAs(UnmanagedType.Interface)] out IShellItem item, out uint fetched);
        void Skip(uint count);
        void Reset();
        void Clone(out IEnumShellItems copy);
    }

    [DllImport("shell32.dll", PreserveSig = false)]
    public static extern void SHGetKnownFolderItem(
        [In] ref Guid folderId, uint flags, IntPtr token, [In] ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    /// <summary>Lets any process take the foreground; works only while Cumba could take it itself (it just got the click).</summary>
    public const uint ASFW_ANY = unchecked((uint)-1);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool AllowSetForegroundWindow(uint processId);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    public static extern void SHCreateItemFromParsingName(
        string path, IntPtr bindContext, [In] ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IShellItem item);
}
