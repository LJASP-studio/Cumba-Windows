using Cumba.Core.Localization;
using Cumba.Core.Tray;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Cumba.Widgets.Tray;

/// <summary>
/// The Mac's Tray, a shelf for files: drop files from File Explorer on it, drag them out
/// elsewhere, open them, show them in File Explorer, or share them with Windows' Share
/// window (the Mac's AirDrop). Only their paths are kept, in settings; the files are never
/// copied or moved. Paths whose files are gone drop off when the panel opens.
/// </summary>
internal sealed class TrayWidget : PanelWidget
{
    public const string Kind = "tray";
    /// <summary>Room for a file's name under its icon, about this many characters.</summary>
    private const int NameLength = 11;

    private readonly WidgetContext context;
    private readonly Localizer strings;
    private IReadOnlyList<string> shown = [];
    /// <summary>Which items are folders, learned off the UI thread: Windows' Share window takes files only.</summary>
    private HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
    private Microsoft.UI.Xaml.Shapes.Rectangle? outline;
    private bool targeted;

    public static WidgetInfo Info { get; } = new(
        Kind, "Tray", "win-tray-summary", "tray", WidgetParts.Indigo, c => new TrayWidget(c));

    public TrayWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        // Dropping needs a surface the pointer can hit everywhere in the widget.
        Background = PanelLook.Clear;
        AllowDrop = true;
        DragOver += OnDragOver;
        DragLeave += (_, _) => SetTargeted(false);
        Drop += OnDrop;
        context.Model.Changed += OnModelChanged;
        _ = PruneAsync();
    }

    private IReadOnlyList<string> Items => TrayList.Add([], context.Model.Settings.GetList(TrayList.Key));

    public override void Close() => context.Model.Changed -= OnModelChanged;

    protected override void OnScreenChanged()
    {
        if (IsOnScreen)
        {
            _ = PruneAsync();
        }
    }

    private void OnModelChanged(ModelChange what)
    {
        if (what.HasFlag(ModelChange.Widgets) && !Items.SequenceEqual(shown))
        {
            Render();
            // Learns whether new items are folders.
            _ = PruneAsync();
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        shown = Items;
        outline = null;
        var grid = new Grid { RowSpacing = 6 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(WidgetParts.Header(look, "tray", strings["Tray"], WidgetParts.Blue, shown.Count > 0 ? HeaderButtons(look) : null));
        FrameworkElement body = shown.Count == 0 ? Empty(look) : Shelf(look);
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        Children.Add(grid);
    }

    private StackPanel HeaderButtons(PanelLook look)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        // Share only when there's a file to share: folders can't go to Windows' Share window.
        if (shown.Any(p => !folders.Contains(p)))
        {
            row.Children.Add(WidgetParts.GlyphButton(look, "", strings["win-tray-share-all"], () => Share(shown)));
        }
        row.Children.Add(WidgetParts.GlyphButton(look, "", strings["Clear Tray"], () => Save([])));
        return row;
    }

    /// <summary>A dashed outline saying where files go; it brightens while files are dragged over it.</summary>
    private Grid Empty(PanelLook look)
    {
        outline = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            RadiusX = 10,
            RadiusY = 10,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 },
        };
        SetTargeted(targeted);
        var grid = new Grid();
        grid.Children.Add(outline);
        grid.Children.Add(new TextBlock
        {
            Text = strings["Drop files here"],
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Secondary,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6),
        });
        return grid;
    }

    private ScrollViewer Shelf(PanelLook look)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        foreach (var path in shown)
        {
            row.Children.Add(Item(path, look));
        }
        return new ScrollViewer
        {
            HorizontalScrollMode = ScrollMode.Enabled,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollMode = ScrollMode.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = row,
        };
    }

    /// <summary>A file's picture and name; it can be dragged out, and a right-click shows its menu.</summary>
    private ClickArea Item(string path, PanelLook look)
    {
        var name = TrayList.DisplayName(path);
        var item = new StackPanel { Spacing = 2, Width = 56, Background = PanelLook.Clear, VerticalAlignment = VerticalAlignment.Top, CanDrag = true };
        var picture = new Grid { Width = 36, Height = 36, HorizontalAlignment = HorizontalAlignment.Center };
        var image = new Image { Stretch = Stretch.Uniform, Source = FileIcons.Cached(path) };
        picture.Children.Add(image);
        if (image.Source is null)
        {
            var fallback = WidgetParts.Icon("", 24, look.Secondary);
            picture.Children.Add(fallback);
            _ = LoadIcon();

            async Task LoadIcon()
            {
                if (await FileIcons.LoadAsync(path) is { } loaded)
                {
                    image.Source = loaded;
                    picture.Children.Remove(fallback);
                }
            }
        }
        item.Children.Add(picture);
        item.Children.Add(new TextBlock
        {
            Text = TrayList.MiddleEllipsis(name, NameLength),
            FontSize = look.Size(9),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            MaxLines = 1,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        ToolTipService.SetToolTip(item, name);
        item.DragStarting += async (_, e) =>
        {
            var deferral = e.GetDeferral();
            try
            {
                var items = await Task.Run(() => FileShell.StorageItemsAsync([path]));
                if (items.Count == 0)
                {
                    e.Cancel = true;
                    return;
                }
                e.AllowedOperations = DataPackageOperation.Copy;
                e.Data.RequestedOperation = DataPackageOperation.Copy;
                e.Data.SetStorageItems(items, readOnly: true);
            }
            catch (Exception ex)
            {
                e.Cancel = true;
                Log.Write($"tray drag failed: {ex.GetType().Name}");
            }
            finally
            {
                deferral.Complete();
            }
        };
        var area = new ClickArea(item) { VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetName(area, name);
        area.MenuRequested += () => ShowMenu(path);
        return area;
    }

    private void ShowMenu(string path)
    {
        var entries = new List<MenuEntry>
        {
            new(strings["Open"], () => FileShell.Open(path)),
            new(strings["win-show-in-explorer"], () => FileShell.Reveal(path)),
        };
        if (!folders.Contains(path))
        {
            entries.Add(new(strings["win-tray-share"], () => Share([path])));
        }
        entries.Add(MenuEntry.Separator);
        entries.Add(new(strings["Remove from Tray"], () => Save(TrayList.Remove(Items, path))));
        context.ShowMenu(entries);
    }

    private void Share(IReadOnlyList<string> paths) => _ = FileShell.ShareAsync(WidgetParts.WindowOf(this), paths, strings["Tray"]);

    private void Save(IReadOnlyList<string> items) =>
        context.Model.Update(s => s.WithValue(TrayList.Key, items), ModelChange.Widgets);

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }
        // The files stay where they are; only their place is kept.
        e.AcceptedOperation = DataPackageOperation.Copy;
        e.DragUIOverride.IsCaptionVisible = false;
        e.Handled = true;
        SetTargeted(true);
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        SetTargeted(false);
        if (!e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }
        e.Handled = true;
        var deferral = e.GetDeferral();
        try
        {
            var dropped = await e.DataView.GetStorageItemsAsync();
            var paths = dropped.Select(i => i.Path).ToList();
            context.Model.Update(s => s.WithValue(TrayList.Key, TrayList.Add(s.GetList(TrayList.Key), paths)), ModelChange.Widgets);
            Log.Write($"tray added {paths.Count}");
        }
        catch (Exception ex)
        {
            Log.Write($"tray drop failed: {ex.GetType().Name}");
        }
        finally
        {
            deferral.Complete();
        }
    }

    private void SetTargeted(bool on)
    {
        targeted = on;
        if (outline is not null && Look is { } look)
        {
            outline.Stroke = look.Secondary;
            outline.Opacity = on ? 1 : 0.5;
        }
    }

    /// <summary>Drops paths whose files are gone; the check runs off the UI thread.</summary>
    private async Task PruneAsync()
    {
        var paths = Items;
        if (paths.Count == 0)
        {
            return;
        }
        try
        {
            var (missing, found) = await Task.Run(() => (
                paths.Where(p => !File.Exists(p) && !Directory.Exists(p)).ToList(),
                paths.Where(Directory.Exists).ToHashSet(StringComparer.OrdinalIgnoreCase)));
            if (!found.SetEquals(folders))
            {
                folders = found;
                Render();
            }
            if (missing.Count > 0)
            {
                context.Model.Update(s => s.WithValue(TrayList.Key, TrayList.WithoutMissing(s.GetList(TrayList.Key), missing)), ModelChange.Widgets);
            }
        }
        catch (Exception e)
        {
            Log.Write($"tray check failed: {e.GetType().Name}");
        }
    }
}
