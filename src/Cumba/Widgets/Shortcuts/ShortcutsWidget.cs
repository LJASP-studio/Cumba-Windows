using System.ComponentModel;
using System.Diagnostics;
using Cumba.Core.Localization;
using Cumba.Core.Shortcuts;
using Cumba.Interop;
using Cumba.NotchPanel;
using Cumba.Preferences;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets.Shortcuts;

/// <summary>
/// The Mac's Shortcuts widget: up to six favorites as buttons. Windows has no Shortcuts app,
/// so a favorite is an app, file, folder or web address picked in Settings. Each opens with
/// the shell, as a double click in File Explorer would, never through a command line.
/// </summary>
internal sealed class ShortcutsWidget : PanelWidget
{
    public const string Kind = "shortcuts";

    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly HashSet<string> running = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<string> shown = [];
    private string? failed;

    public static WidgetInfo Info { get; } = new(
        Kind, "Shortcuts", "win-shortcuts-summary", "square.stack.3d.up", WidgetParts.Purple,
        c => new ShortcutsWidget(c), Preferences.ShortcutsSettings.Build);

    public ShortcutsWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        context.Model.Changed += OnModelChanged;
    }

    private IReadOnlyList<string> Favorites => ShortcutFavorites.Clean(context.Model.Settings.GetList(ShortcutFavorites.Key));

    public override void Close() => context.Model.Changed -= OnModelChanged;

    private void OnModelChanged(ModelChange what)
    {
        if (what.HasFlag(ModelChange.Widgets) && !Favorites.SequenceEqual(shown))
        {
            Render();
        }
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        Children.Clear();
        shown = Favorites;
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(WidgetParts.Header(look, "square.stack.3d.up", strings["Shortcuts"], WidgetParts.Pink));
        if (shown.Count == 0)
        {
            stack.Children.Add(ChooseButton(look));
        }
        else
        {
            var grid = new ChoiceGrid { MinItemWidth = 80, ColumnSpacing = 6, RowSpacing = 6 };
            foreach (var target in shown)
            {
                grid.Children.Add(FavoriteButton(look, target));
            }
            stack.Children.Add(grid);
        }
        Children.Add(stack);
    }

    private PanelButton ChooseButton(PanelLook look)
    {
        var label = new TextBlock
        {
            Text = strings["Choose Shortcuts"],
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            Margin = new Thickness(8, 4, 8, 4),
        };
        var button = new PanelButton(label) { Label = strings["Choose Shortcuts"], IsSelected = true, HorizontalAlignment = HorizontalAlignment.Left };
        button.Click += () => context.OpenSettings("widget.shortcuts/shortcuts-add-file");
        return button;
    }

    /// <summary>The Mac's favorite button: its name on a faint rounded plate, red after a failed run.</summary>
    private ClickArea FavoriteButton(PanelLook look, string target)
    {
        var name = ShortcutFavorites.DisplayName(target);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center };
        if (running.Contains(target))
        {
            row.Children.Add(new ProgressRing { IsActive = true, Width = 10, Height = 10, MinWidth = 10, MinHeight = 10, Foreground = look.Secondary });
        }
        row.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = look.Size(PanelLook.Caption),
            FontFamily = look.Font ?? FontFamily.XamlAutoFontFamily,
            Foreground = look.Foreground,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxLines = 1,
        });
        var rest = failed == target ? WidgetParts.Brush(WidgetParts.Red, 0.3) : PanelLook.White(0.12);
        var plate = new Border
        {
            Child = row,
            Background = rest,
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 5, 6, 5),
            BackgroundTransition = new BrushTransition { Duration = TimeSpan.FromMilliseconds(150) },
        };
        plate.PointerEntered += (_, _) => plate.Background = failed == target ? rest : PanelLook.White(0.18);
        plate.PointerExited += (_, _) => plate.Background = rest;
        var button = new ClickArea(plate);
        AutomationProperties.SetName(button, name);
        ToolTipService.SetToolTip(button, target);
        button.Click += () => Run(target);
        return button;
    }

    private async void Run(string target)
    {
        if (!ShortcutFavorites.IsRunnable(target) || !running.Add(target))
        {
            return;
        }
        failed = null;
        Render();
        // The click came to Cumba, so it may hand the foreground on to what it opens.
        ShortcutsNative.AllowSetForegroundWindow(ShortcutsNative.ASFW_ANY);
        var ok = await Task.Run(() => Open(target));
        running.Remove(target);
        failed = ok ? null : target;
        Render();
    }

    /// <summary>Opens a favorite with the shell; false when it's gone or Windows can't open it.</summary>
    private static bool Open(string target)
    {
        var start = new ProcessStartInfo { FileName = target, UseShellExecute = true };
        if (ShortcutFavorites.IsPath(target))
        {
            if (File.Exists(target))
            {
                start.WorkingDirectory = Path.GetDirectoryName(target) ?? "";
            }
            else if (!Directory.Exists(target))
            {
                Log.Write($"shortcut missing");
                return false;
            }
        }
        try
        {
            using var process = Process.Start(start);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            Log.Write($"shortcut failed to open: {e.GetType().Name} {e.HResult:X8}");
            return false;
        }
    }
}
