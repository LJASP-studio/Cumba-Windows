using Cumba.Core.Clipboard;
using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets.ClipHistory;

/// <summary>
/// The Mac's Clipboard History widget: what you copied lately as a row of cards, newest
/// first, that scrolls sideways. A click copies a card again; a right-click offers Copy,
/// Show in File Explorer (for a screenshot) and Remove. The history itself is the app-wide
/// <see cref="ClipboardService"/>.
/// </summary>
internal sealed class ClipboardWidget : PanelWidget
{
    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly ClipboardService service;
    private readonly ScrollViewer scroll = new()
    {
        HorizontalScrollMode = ScrollMode.Enabled,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
        VerticalScrollMode = ScrollMode.Disabled,
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    private readonly StackPanel strip = new() { Orientation = Orientation.Horizontal, Spacing = 8 };
    private readonly UiTimer minute;
    private Grid? body;

    public static WidgetInfo Info { get; } = new(
        ClipboardService.Kind, "Clipboard History", "What you copied lately: text, links, images and files, kept in memory only",
        "doc.on.clipboard", WidgetParts.Teal, c => new ClipboardWidget(c), Preferences.ClipboardSettings.Build);

    public ClipboardWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        service = context.Services.Get<ClipboardService>();
        scroll.Content = strip;
        minute = new UiTimer(DispatcherQueue);
        service.Changed += OnChanged;
    }

    public override void Close()
    {
        service.Changed -= OnChanged;
        minute.Cancel();
    }

    private void OnChanged()
    {
        if (Look is not null)
        {
            ShowItems();
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        body?.Children.Clear();
        var grid = new Grid { RowSpacing = 6 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(WidgetParts.Header(look, "doc.on.clipboard", strings["Clipboard"], WidgetParts.Teal));
        body = new Grid();
        Grid.SetRow(body, 1);
        grid.Children.Add(body);
        Children.Add(grid);
        ShowItems();
    }

    /// <summary>The cards again, keeping how far the row is scrolled.</summary>
    private void ShowItems()
    {
        if (Look is not { } look || body is null)
        {
            return;
        }
        var items = service.Items;
        body.Children.Clear();
        strip.Children.Clear();
        if (items.Count == 0)
        {
            body.Children.Add(new TextBlock
            {
                Text = strings["What you copy appears here."],
                FontSize = look.Size(PanelLook.Caption),
                FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
                Foreground = look.Secondary,
                TextWrapping = TextWrapping.Wrap,
                TextAlignment = TextAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
            return;
        }
        var width = IsDetailed ? ClipCardLayout.DetailedWidth : ClipCardLayout.CompactWidth;
        var now = DateTimeOffset.Now;
        var labels = items.Select(i => (Item: i, Title: Title(i.Content), Time: TimeText(i.Date, now))).ToList();
        var stacks = ClipCardLayout.ShowsTitle(width)
            && ClipCardLayout.StacksTime(labels.Select(l => (Measure(l.Title, 10, FontWeights.SemiBold), Measure(l.Time, 9, FontWeights.Normal))), width);
        foreach (var (item, title, time) in labels)
        {
            var model = new ClipCardModel(
                item, title, time, width, stacks, service.LastCopiedId == item.Id, service.Thumbnail(item.Id),
                item.App is { } app ? AppIcons.Cached(app) : null);
            var card = new ClipCard(model, look, strings["Copy again"], strings["Copied"]);
            var id = item.Id;
            card.Click += () => service.Copy(id);
            card.MenuRequested += () => ShowMenu(item);
            strip.Children.Add(card);
        }
        body.Children.Add(scroll);
    }

    /// <summary>"now", "5m ago", "yesterday", as the Mac's narrow relative format; the clock time if ICU can't.</summary>
    private string TimeText(DateTimeOffset date, DateTimeOffset now)
    {
        var (value, unit) = ClipCardLayout.Relative(date, now);
        return Interop.IcuRelativeTime.Format(strings.Language, value, unit) ?? ClipCardLayout.Time(date, now, strings.Culture);
    }

    /// <summary>While the panel is open the times grow, checked at each new minute as the Mac's TimelineView.</summary>
    protected override void OnScreenChanged()
    {
        minute.Cancel();
        if (IsOnScreen)
        {
            ShowItems();
            NextMinute();
        }
    }

    private void NextMinute()
    {
        var now = DateTimeOffset.Now;
        var next = now.AddSeconds(60 - now.Second).AddMilliseconds(-now.Millisecond);
        minute.Start(next - now, () =>
        {
            if (IsOnScreen)
            {
                ShowItems();
                NextMinute();
            }
        });
    }

    /// <summary>The Mac's names for each kind: Text, Link, Image, File or "2 Files", Screenshot.</summary>
    private string Title(ClipContent content) => content.Kind switch
    {
        ClipKind.Link => strings["Link"],
        ClipKind.Image => strings["Image"],
        ClipKind.Files => content.Paths.Count == 1 ? strings["File"] : strings.Plural("%lld Files", content.Paths.Count),
        ClipKind.Screenshot => strings["Screenshot"],
        _ => strings["Text"],
    };

    /// <summary>A label's width in the card's font, as the Mac measures it.</summary>
    private double Measure(string text, double size, Windows.UI.Text.FontWeight weight)
    {
        var block = new TextBlock { Text = text, FontSize = size, FontWeight = weight, FontFamily = Look?.Font ?? FontFamily.XamlAutoFontFamily };
        block.Measure(new Windows.Foundation.Size(double.PositiveInfinity, double.PositiveInfinity));
        return Math.Ceiling(block.DesiredSize.Width) + 1;
    }

    private void ShowMenu(ClipItem item)
    {
        var id = item.Id;
        var entries = new List<MenuEntry> { new(strings["Copy"], () => service.Copy(id)) };
        if (item.Content.Kind == ClipKind.Screenshot)
        {
            var path = item.Content.Paths[0];
            entries.Add(new(strings["win-show-in-explorer"], () => FileShell.Reveal(path)));
        }
        entries.Add(new(strings["Remove"], () => service.Remove(id)));
        context.ShowMenu(entries);
    }
}
