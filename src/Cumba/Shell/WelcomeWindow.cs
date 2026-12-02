using Cumba.Core.Localization;
using Cumba.Core.Welcome;
using Cumba.Interop;
using Cumba.Preferences;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Text;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics;
using Windows.UI;

namespace Cumba.Shell;

/// <summary>
/// The window the first start shows after the hello, as on the Mac: how to open the panel,
/// where Settings and Quit are, starting with Windows, and a warning when Cumba runs from
/// inside its zip. Its first step checks itself off when the panel opens.
/// </summary>
internal sealed partial class WelcomeWindow : Window
{
    private const double ContentWidth = 460;

    private readonly Localizer strings;
    private readonly Border tryCard = new() { Padding = new Thickness(14), CornerRadius = new CornerRadius(12) };
    private readonly FontIcon tryIcon = new() { FontSize = 26, Width = 36 };
    private readonly TextBlock tryTitle = Headline("");
    private readonly TextBlock tryDetail = Detail("");
    private readonly Button start;
    private bool opened;

    public WelcomeWindow(AppModel model, Action openSettings)
    {
        strings = model.Strings;
        _ = SettingsUi.Styles;
        Title = strings["Welcome to Cumba"];
        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;
        AppWindow.SetIcon(AppPaths.Asset("app.ico"));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
        }

        var column = new StackPanel { Spacing = 24, Padding = new Thickness(32, 36, 32, 24), Width = ContentWidth };
        column.Children.Add(Heading());
        column.Children.Add(TryItCard());
        var tips = new StackPanel { Spacing = 16 };
        tips.Children.Add(Tip("", strings["Right-click the notch"], strings["win-welcome-right-click"]));
        tips.Children.Add(Tip("", strings["Make it yours"], strings["win-welcome-make-it-yours-2"]));
        column.Children.Add(tips);
        if (RunPlace.IsInsideZip(AppContext.BaseDirectory, Path.GetTempPath()))
        {
            column.Children.Add(ZipWarning());
        }

        var login = new ToggleSwitch { IsOn = LaunchAtLogin.IsOn, OnContent = "", OffContent = "", MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Right };
        login.Toggled += (_, _) => _ = LaunchAtLogin.SetAsync(login.IsOn);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(login, strings["Launch at login"]);
        var settingsButton = new Button { Content = strings["Open Settings"], Padding = new Thickness(16, 7, 16, 7) };
        settingsButton.Click += (_, _) =>
        {
            Close();
            openSettings();
        };
        start = new Button
        {
            Content = strings["Get Started"],
            Padding = new Thickness(16, 7, 16, 7),
            Style = (Style)Application.Current.Resources["AccentButtonStyle"],
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        start.Click += (_, _) => Close();
        var actions = new StackPanel { Spacing = 16 };
        actions.Children.Add(Row(new TextBlock { Text = strings["Launch at login"], VerticalAlignment = VerticalAlignment.Center }, login));
        actions.Children.Add(Row(settingsButton, start));
        column.Children.Add(actions);

        column.Children.Add(new TextBlock
        {
            Text = strings["Free and open source. No telemetry."],
            FontSize = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            Foreground = (Brush)Application.Current.Resources["TextFillColorTertiaryBrush"],
        });
        var root = new Grid();
        root.Children.Add(column);
        Content = root;
        ShowTryIt();
        root.Loaded += (_, _) =>
        {
            FitToContent(root, column);
            start.Focus(FocusState.Programmatic);
        };
    }

    /// <summary>Brings the window forward, centered as the Mac's.</summary>
    public void Show()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var scale = Native.GetDpiForWindow(hwnd) / 96.0;
        Place(ContentWidth * scale, 640 * scale);
        Activate();
        Native.SetForegroundWindow(hwnd);
    }

    /// <summary>The panel opened: the first step is done.</summary>
    public void MarkOpened()
    {
        if (opened)
        {
            return;
        }
        opened = true;
        ShowTryIt();
    }

    private StackPanel Heading()
    {
        var heading = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        var icon = new Image { Width = 96, Height = 96, HorizontalAlignment = HorizontalAlignment.Center };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        _ = LoadIconAsync(icon);
        heading.Children.Add(icon);
        heading.Children.Add(new TextBlock
        {
            Text = strings["Welcome to Cumba"],
            FontSize = 28,
            FontWeight = FontWeights.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        });
        var subtitle = Detail(strings["Your notch is now a panel. Here's how to use it."]);
        subtitle.TextAlignment = TextAlignment.Center;
        heading.Children.Add(subtitle);
        return heading;
    }

    private Border TryItCard()
    {
        tryIcon.VerticalAlignment = VerticalAlignment.Center;
        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(tryTitle);
        text.Children.Add(tryDetail);
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(tryIcon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        tryCard.Child = grid;
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(tryIcon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        return tryCard;
    }

    /// <summary>Waiting for the pointer in the accent color; done in green, as the Mac's card.</summary>
    private void ShowTryIt()
    {
        var accent = (Color)Application.Current.Resources["SystemAccentColor"];
        var green = Color.FromArgb(255, 0x34, 0xC7, 0x59);
        tryIcon.Glyph = opened ? "" : "";
        tryIcon.Foreground = new SolidColorBrush(opened ? green : accent);
        tryCard.Background = new SolidColorBrush(opened ? green with { A = 31 } : accent with { A = 20 });
        tryTitle.Text = strings[opened ? "That's the panel" : "Try it: rest the pointer on the notch"];
        tryDetail.Text = strings[opened
            ? "It closes when you move away. Change the delay or switch to click-only in Settings."
            : "The panel opens after a short moment."];
    }

    private static Grid Tip(string glyph, string title, string detail)
    {
        var icon = new FontIcon
        {
            Glyph = glyph,
            FontSize = 22,
            Width = 32,
            VerticalAlignment = VerticalAlignment.Top,
            Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"],
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetAccessibilityView(icon, Microsoft.UI.Xaml.Automation.Peers.AccessibilityView.Raw);
        var text = new StackPanel { Spacing = 2 };
        text.Children.Add(Headline(title));
        text.Children.Add(Detail(detail));
        var grid = new Grid { ColumnSpacing = 14 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return grid;
    }

    private Border ZipWarning()
    {
        var yellow = Color.FromArgb(255, 0xFF, 0xCC, 0x00);
        var icon = new FontIcon { Glyph = "", FontSize = 16, Foreground = new SolidColorBrush(yellow), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        var text = new TextBlock { Text = strings["win-welcome-in-zip"], TextWrapping = TextWrapping.Wrap, FontSize = 13 };
        var grid = new Grid { ColumnSpacing = 10 };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(icon);
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);
        return new Border { Child = grid, Padding = new Thickness(12), CornerRadius = new CornerRadius(10), Background = new SolidColorBrush(yellow with { A = 31 }) };
    }

    private static Grid Row(FrameworkElement leading, FrameworkElement trailing)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leading.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(leading);
        Grid.SetColumn(trailing, 1);
        grid.Children.Add(trailing);
        return grid;
    }

    private static TextBlock Headline(string text) => new() { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

    private static TextBlock Detail(string text) => new() { Text = text, Style = SettingsUi.Style("CumbaSecondary"), TextWrapping = TextWrapping.Wrap };

    /// <summary>
    /// The window as tall as what it shows: the frame around the content is whatever the
    /// window has beyond the content now, so it's measured rather than assumed.
    /// </summary>
    private void FitToContent(FrameworkElement root, FrameworkElement column)
    {
        column.Measure(new Windows.Foundation.Size(ContentWidth, double.PositiveInfinity));
        var scale = root.XamlRoot?.RasterizationScale ?? 1;
        var size = AppWindow.Size;
        var frameWidth = size.Width - root.ActualWidth * scale;
        var frameHeight = size.Height - root.ActualHeight * scale;
        Place(ContentWidth * scale + frameWidth, Math.Ceiling(column.DesiredSize.Height) * scale + frameHeight);
    }

    /// <summary>The whole window, frame included, centered in the work area.</summary>
    private void Place(double width, double height)
    {
        var display = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var w = (int)Math.Ceiling(width);
        var h = (int)Math.Min(Math.Ceiling(height), display.Height * 0.95);
        AppWindow.MoveAndResize(new RectInt32(display.X + (display.Width - w) / 2, display.Y + (display.Height - h) / 2, w, h));
    }

    /// <summary>The app icon's largest picture (256 pixels) from app.ico, drawn at 96.</summary>
    private static async Task LoadIconAsync(Image image)
    {
        try
        {
            var bytes = await File.ReadAllBytesAsync(AppPaths.Asset("app.ico"));
            if (AppIcon.LargestPng(bytes) is not { } png)
            {
                return;
            }
            using var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream();
            await stream.WriteAsync(png.AsBuffer());
            stream.Seek(0);
            var bitmap = new BitmapImage { DecodePixelWidth = 192 };
            await bitmap.SetSourceAsync(stream);
            image.Source = bitmap;
        }
        catch (Exception e)
        {
            Log.Write($"welcome icon not shown: {e.GetType().Name}");
        }
    }
}
