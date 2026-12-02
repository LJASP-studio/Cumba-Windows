using Cumba.Core.Localization;
using Cumba.Core.Media;
using Cumba.Core.Themes;
using Cumba.Live;
using Cumba.Media;
using Cumba.Notch;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's media widget: the track's artwork, title, artist, progress and controls; with
/// the tab to itself a large artwork and the album too. Nothing playing shows its header and
/// "Nothing is playing."
/// </summary>
internal sealed class MediaWidget : PanelWidget
{
    private readonly WidgetContext context;
    private readonly Localizer strings;
    public const string Kind = "media";

    private readonly Artwork artwork = new();
    private readonly MediaProgress progress;
    private TextBlock? title;
    private TextBlock? subtitle;
    private PanelButton? sourceButton;
    private FontIcon? sourceIcon;
    private PanelButton? previous;
    private PanelButton? playPause;
    private FontIcon? playPauseIcon;
    private PanelButton? next;
    private bool showsTrack;
    /// <summary>The panels the shared artwork and progress views are in now.</summary>
    private Panel? artworkHost;
    private Panel? progressHost;

    public static WidgetInfo Info { get; } = new(
        Kind, "Media", "win-media-summary", "music.note", WidgetRegistry.Rgb(0xFF, 0x37, 0x5F),
        c => new MediaWidget(c, c.Strings), Preferences.MediaSettings.Build);

    public MediaWidget(WidgetContext context, Localizer strings)
    {
        this.context = context;
        this.strings = strings;
        progress = new MediaProgress(strings["Playback position"]);
        progress.Seek += position => context.Media.Seek(position);
        context.Media.Changed += OnMediaChanged;
    }

    public override void Close() => context.Media.Changed -= OnMediaChanged;

    /// <summary>The album art's color glows on the card, as on the Mac.</summary>
    public override Windows.UI.Color? CardTint => context.Media.Glow is { } glow ? glow.ToColor() : null;

    private void OnMediaChanged()
    {
        CardTintMayHaveChanged();
        if ((context.Media.Current is not null) != showsTrack)
        {
            Render();
        }
        else
        {
            Update();
        }
    }

    protected override void OnScreenChanged() => progress.SetOnScreen(IsOnScreen);

    protected override void Render()
    {
        if (Look is null)
        {
            return;
        }
        Children.Clear();
        RowDefinitions.Clear();
        ColumnDefinitions.Clear();
        DetachShared();
        showsTrack = context.Media.Current is not null;
        if (!showsTrack)
        {
            Children.Add(Empty());
            return;
        }
        progress.Apply(Look);
        Children.Add(IsDetailed ? Detailed() : Compact());
        Update();
    }

    /// <summary>
    /// The artwork and progress views are kept across renders; take them out of the panels
    /// they were put in (FrameworkElement.Parent doesn't always say which).
    /// </summary>
    private void DetachShared()
    {
        artworkHost?.Children.Remove(artwork);
        progressHost?.Children.Remove(progress);
        artworkHost = progressHost = null;
    }

    private void Put(Panel host, FrameworkElement element)
    {
        host.Children.Add(element);
        if (element == artwork)
        {
            artworkHost = host;
        }
        else if (element == progress)
        {
            progressHost = host;
        }
    }

    private StackPanel Empty()
    {
        var look = Look!;
        var pink = new SolidColorBrush(ThemeLook.SystemPink.ToColor());
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        header.Children.Add(new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = SymbolMap.Glyph("music.note", filled: true), FontSize = look.Size(PanelLook.Caption), Foreground = pink });
        header.Children.Add(Text(PanelLook.Caption, pink, semibold: true).With(strings["Media"]));
        var panel = new StackPanel { Spacing = 6 };
        panel.Children.Add(header);
        var nothing = Text(PanelLook.Caption, look.Secondary).With(strings["Nothing is playing."]);
        // As on the Mac it wraps (Spanish: "No se está reproduciendo nada.").
        nothing.TextWrapping = TextWrapping.WrapWholeWords;
        nothing.MaxLines = 3;
        panel.Children.Add(nothing);
        return panel;
    }

    /// <summary>With other widgets: a small artwork beside the title, then progress and controls.</summary>
    private StackPanel Compact()
    {
        var look = Look!;
        artwork.Resize(48, 9);
        title = Text(PanelLook.Callout, semibold: true);
        subtitle = Text(PanelLook.Caption, look.Secondary);
        var texts = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(title);
        texts.Children.Add(subtitle);
        var top = new Grid { ColumnSpacing = 8 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Put(top, artwork);
        Grid.SetColumn(texts, 1);
        top.Children.Add(texts);
        var source = SourceButton();
        Grid.SetColumn(source, 2);
        top.Children.Add(source);
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(top);
        Put(stack, progress);
        stack.Children.Add(Controls());
        return stack;
    }

    /// <summary>Alone in its tab: a large artwork with the title, album, progress and controls beside it.</summary>
    private Grid Detailed()
    {
        var look = Look!;
        artwork.Resize(112, 14);
        artwork.VerticalAlignment = VerticalAlignment.Top;
        title = Text(PanelLook.Title3, semibold: true);
        title.TextWrapping = TextWrapping.Wrap;
        title.MaxLines = 2;
        subtitle = Text(PanelLook.Callout, look.Secondary);
        var texts = new StackPanel { Spacing = 2 };
        texts.Children.Add(title);
        texts.Children.Add(subtitle);
        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.Children.Add(texts);
        var source = SourceButton();
        source.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetColumn(source, 1);
        head.Children.Add(source);
        var right = new Grid { RowSpacing = 4 };
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 2 });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        right.Children.Add(head);
        Grid.SetRow(progress, 2);
        Put(right, progress);
        var controls = Controls();
        Grid.SetRow(controls, 3);
        right.Children.Add(controls);
        var row = new Grid { ColumnSpacing = 16 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Put(row, artwork);
        Grid.SetColumn(right, 1);
        row.Children.Add(right);
        return row;
    }

    private PanelButton SourceButton()
    {
        sourceIcon = new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), FontSize = Look!.Size(PanelLook.Callout), Foreground = Look.Secondary };
        sourceButton = new PanelButton(sourceIcon) { Label = strings["Switch Player"], VerticalAlignment = VerticalAlignment.Center };
        sourceButton.Click += ShowPlayers;
        return sourceButton;
    }

    private StackPanel Controls()
    {
        var look = Look!;
        PanelButton Button(string glyph, string label, MediaCommand command, out FontIcon icon)
        {
            icon = new FontIcon { FontFamily = new FontFamily(SymbolMap.FontFamily), Glyph = glyph, FontSize = look.Size(PanelLook.Body), Foreground = look.Foreground };
            var button = new PanelButton(icon, size: 30) { Label = label };
            button.Click += () => context.Media.Send(command);
            return button;
        }
        previous = Button("\uF8AC", strings["Previous"], MediaCommand.Previous, out _);
        playPause = Button("\uF5B0", strings["Play"], MediaCommand.PlayPause, out var playIcon);
        playPauseIcon = playIcon;
        next = Button("\uF8AD", strings["Next"], MediaCommand.Next, out _);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 18, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(previous);
        row.Children.Add(playPause);
        row.Children.Add(next);
        return row;
    }

    /// <summary>Fills the views from the shown player without building them again.</summary>
    private void Update()
    {
        if (context.Media.Current is not { } current || title is null || subtitle is null)
        {
            return;
        }
        var n = current.NowPlaying;
        title.Text = n.Title;
        var sourceName = n.AppName ?? SourceName(n.Source);
        subtitle.Text = IsDetailed
            ? string.Join(" — ", new[] { n.Artist, n.Album }.Where(t => !string.IsNullOrEmpty(t)))
            : n.Artist ?? sourceName;
        artwork.Animates = context.Model.Look.AnimationsEnabled;
        artwork.Set(n.Source, context.Media.Image);
        progress.Set(n);
        var players = context.Media.Available;
        if (sourceButton is not null && sourceIcon is not null)
        {
            sourceButton.Visibility = players.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            sourceIcon.Glyph = Artwork.SourceGlyph(n.Source);
        }
        if (playPause is not null && playPauseIcon is not null)
        {
            var glyph = n.IsPlaying ? "\uF8AE" : "\uF5B0";
            if (playPauseIcon.Glyph != glyph)
            {
                var replaced = playPauseIcon.Glyph.Length > 0 && playPauseIcon.IsLoaded;
                playPauseIcon.Glyph = glyph;
                if (replaced && (context.Model.Look.AnimationsEnabled))
                {
                    SymbolMotion.Replaced(playPauseIcon);
                }
            }
            playPause.Label = strings[n.IsPlaying ? "Pause" : "Play"];
            playPause.IsActive = n.CanPlayPause;
        }
        if (previous is not null)
        {
            previous.IsActive = n.CanGoPrevious;
        }
        if (next is not null)
        {
            next.IsActive = n.CanGoNext;
        }
    }

    private string SourceName(MediaSource source) => MediaService.SourceName(source, strings);

    /// <summary>"Switch Player": every player with something to show, by its app's name.</summary>
    private void ShowPlayers()
    {
        var players = context.Media.Available;
        var current = context.Media.Current?.Key;
        var entries = players
            .Select(p => new MenuEntry(p.NowPlaying.AppName ?? SourceName(p.NowPlaying.Source), () => context.Media.Pin(p.Key), p.Key == current))
            .ToList();
        context.ShowMenu(entries);
    }
}

internal static class TextBlockExtensions
{
    public static TextBlock With(this TextBlock text, string value)
    {
        text.Text = value;
        return text;
    }
}
