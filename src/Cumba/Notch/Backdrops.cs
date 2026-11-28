using System.Runtime.InteropServices;
using Cumba.Shell;
using Microsoft.UI.Composition;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Notch;

/// <summary>
/// Makes the notch window itself see-through: the system backdrop slot gets a fully
/// transparent brush, so only what the app draws (the notch) is visible.
/// </summary>
internal sealed class TransparentBackdrop : SystemBackdrop
{
    private Windows.UI.Composition.Compositor? compositor;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop target, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(target, xamlRoot);
        SystemDispatcher.Ensure();
        compositor ??= new Windows.UI.Composition.Compositor();
        target.SystemBackdrop = compositor.CreateColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop target)
    {
        base.OnTargetDisconnected(target);
        target.SystemBackdrop = null;
    }
}

/// <summary>Windows.UI.Composition needs a system DispatcherQueue on the UI thread.</summary>
internal static class SystemDispatcher
{
    private static IntPtr controller;

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int Size;
        public int ThreadType;
        public int ApartmentType;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(DispatcherQueueOptions options, out IntPtr result);

    public static void Ensure()
    {
        if (Windows.System.DispatcherQueue.GetForCurrentThread() is not null || controller != IntPtr.Zero)
        {
            return;
        }
        var options = new DispatcherQueueOptions
        {
            Size = Marshal.SizeOf<DispatcherQueueOptions>(),
            ThreadType = 2, // DQTYPE_THREAD_CURRENT
            ApartmentType = 0, // DQTAT_COM_NONE
        };
        var result = CreateDispatcherQueueController(options, out controller);
        Log.Write($"system dispatcher queue hr=0x{result:X8}");
    }
}
