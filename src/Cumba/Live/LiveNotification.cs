using Cumba.NotchPanel;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Color = Windows.UI.Color;

namespace Cumba.Live;

/// <summary>
/// The Mac's notification under the notch: an icon, a title with small context beside it,
/// one line of detail and one button. It folds into the activity beside the notch after
/// its duration.
/// </summary>
/// <param name="Action">Runs the button; false when it couldn't (the app isn't running), and the panel opens instead.</param>
internal sealed record LiveNotification(
    FrameworkElement Icon, string Title, string? Message, string? Context, string? ActionTitle, Func<bool>? Action,
    Color Tint, TimeSpan Duration);

/// <summary>The notification's card, drawn as the Mac draws it, white on the notch's black.</summary>
internal static class NotificationCard
{
    public static Grid Build(LiveNotification notification, Action openPanel)
    {
        var grid = new Grid { ColumnSpacing = 12, Padding = new Thickness(18, 0, 18, 0), Height = Cumba.Core.Notch.NotchGeometry.NotificationHeight };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(40) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var icon = notification.Icon;
        icon.Width = 40;
        icon.Height = 40;
        icon.VerticalAlignment = VerticalAlignment.Top;
        if (icon.Parent is Panel old)
        {
            old.Children.Remove(icon);
        }
        grid.Children.Add(icon);

        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 2, 0, 0) };
        var top = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        top.Children.Add(Label(notification.Title, 14, FontWeights.SemiBold, 1));
        if (notification.Context is { Length: > 0 } context)
        {
            top.Children.Add(Label(context, 11, FontWeights.Medium, 0.4));
        }
        text.Children.Add(top);
        if (notification.Message is { Length: > 0 } message)
        {
            text.Children.Add(Label(message, 12, FontWeights.Normal, 0.6));
        }
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        if (notification.ActionTitle is { } title)
        {
            var label = new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromArgb(217, 0, 0, 0)),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var capsule = new Border
            {
                Background = new SolidColorBrush(notification.Tint),
                CornerRadius = new CornerRadius(15),
                Height = 30,
                Padding = new Thickness(16, 0, 16, 0),
                Child = label,
            };
            var button = new PanelButton(capsule, size: 30) { Label = title, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 4, 0, 0) };
            button.Click += () =>
            {
                if (notification.Action?.Invoke() != true)
                {
                    openPanel();
                }
            };
            Grid.SetColumn(button, 2);
            grid.Children.Add(button);
        }
        AutomationProperties.SetName(grid, string.Join(", ", new[] { notification.Title, notification.Context, notification.Message }.Where(t => !string.IsNullOrEmpty(t))));
        return grid;
    }

    private static TextBlock Label(string text, double size, Windows.UI.Text.FontWeight weight, double opacity) => new()
    {
        Text = text,
        FontSize = size,
        FontWeight = weight,
        Foreground = WidgetParts.Brush(Color.FromArgb(255, 255, 255, 255), opacity),
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
        MaxLines = 1,
    };
}
