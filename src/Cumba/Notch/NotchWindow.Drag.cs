using Cumba.Core.Notch;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;

namespace Cumba.Notch;

/// <summary>
/// Files dragged onto the closed notch count as the pointer resting there, so the panel opens
/// as on the Mac and they can go to the Tray. Other drags (text, a link) pass by, and moving a
/// window isn't a drag at all. The notch takes no drop itself; only the Tray does.
/// </summary>
internal sealed partial class NotchWindow
{
    private void SetUpDrag()
    {
        root.AllowDrop = true;
        // Also when a widget (the Tray) has handled them: this only follows the pointer.
        root.AddHandler(UIElement.DragEnterEvent, new DragEventHandler(OnDragMoved), true);
        root.AddHandler(UIElement.DragOverEvent, new DragEventHandler(OnDragMoved), true);
        // A leave also comes up from each element the drag crosses inside the window, so
        // where the pointer really is decides.
        root.AddHandler(UIElement.DragLeaveEvent, new DragEventHandler((_, _) => DispatcherQueue.TryEnqueue(RecheckPointer)), true);
    }

    private void OnDragMoved(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }
        var point = e.GetPosition(root);
        var inside = !isHidden && geometry.HoverRect(ShownState).Contains(point.X, point.Y);
        if (inside != pointerInside)
        {
            SetPointerInside(inside);
        }
        else if (inside)
        {
            driver.Send(NotchEvent.PointerMoved);
        }
    }
}
