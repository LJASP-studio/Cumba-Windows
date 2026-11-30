using Cumba.Core.Ics;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// Settings > Widgets > Calendar: the published calendar's secret address (pasted once, kept
/// in Windows' Credential Locker, shown nowhere afterwards), the meeting reminder and what
/// goes out.
/// </summary>
internal static class CalendarSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        if (CalendarFeed.Shared is not { } feed)
        {
            yield break;
        }
        if (feed.HasAddress)
        {
            yield return Saved(c, feed);
            var minutes = (int)c.Model.Settings.GetNumber(CalendarFeed.ReminderKey, 0);
            var choices = CalendarDays.ReminderChoices;
            var labels = choices.Select(m => m == 0 ? c.L("Off") : c.Model.Strings.Format("%lld min before", m));
            var selected = Math.Max(0, choices.ToList().IndexOf(minutes));
            yield return SettingsUi.Card(c.L("Meeting reminder"), SettingsUi.Combo(labels, selected, index =>
                c.Edit(() => c.Model.Update(s => s.WithValue(CalendarFeed.ReminderKey, (double)choices[index]), ModelChange.Widgets))));
        }
        else
        {
            var help = SettingsUi.Secondary(c.L("win-calendar-ics-help"));
            help.Margin = new Thickness(1, 0, 0, 4);
            yield return help;
            yield return Address(c, feed);
        }
        var note = SettingsUi.Secondary(c.L("win-calendar-ics-privacy"));
        note.Margin = new Thickness(1, 4, 0, 0);
        yield return note;
    }

    /// <summary>The field to paste the address into, and Save.</summary>
    private static Border Address(WidgetSettingsContext c, CalendarFeed feed)
    {
        var field = new PasswordBox { PlaceholderText = "https://…", Width = 280, MaxLength = IcsAddress.MaxLength };
        AutomationProperties.SetName(field, c.L("win-calendar-ics-field"));
        AutomationProperties.SetAutomationId(field, "calendar-field");
        var save = new Button { Content = c.L("Save"), IsEnabled = false };
        var error = SettingsUi.Secondary("");
        error.Visibility = Visibility.Collapsed;
        error.Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["SystemFillColorCriticalBrush"];
        field.PasswordChanged += (_, _) => save.IsEnabled = field.Password.Trim().Length > 0;
        async void Save()
        {
            if (field.Password.Trim().Length == 0)
            {
                return;
            }
            save.IsEnabled = false;
            error.Visibility = Visibility.Collapsed;
            string? problem = null;
            try
            {
                if (!await feed.SaveAddressAsync(field.Password))
                {
                    problem = c.L("win-calendar-ics-invalid");
                }
            }
            catch (Exception e)
            {
                Log.Write($"calendar address not saved: {e.GetType().Name}");
                problem = c.L("win-calendar-ics-not-saved");
            }
            if (problem is not null)
            {
                error.Text = problem;
                error.Visibility = Visibility.Visible;
                save.IsEnabled = true;
                return;
            }
            field.Password = "";
            c.Rebuild("calendar-remove");
        }
        save.Click += (_, _) => Save();
        field.KeyDown += (_, e) =>
        {
            if (e.Key == Windows.System.VirtualKey.Enter)
            {
                e.Handled = true;
                Save();
            }
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        row.Children.Add(field);
        row.Children.Add(save);
        var card = SettingsUi.Card(c.L("win-calendar-ics-field"), row);
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(card);
        stack.Children.Add(error);
        return new Border { Child = stack };
    }

    /// <summary>The address is saved: how the calendar is doing, and Remove.</summary>
    private static Border Saved(WidgetSettingsContext c, CalendarFeed feed)
    {
        var status = SettingsUi.Secondary(Status(c, feed));
        status.VerticalAlignment = VerticalAlignment.Center;
        status.MaxWidth = 260;
        var remove = new Button { Content = c.L("Remove") };
        AutomationProperties.SetAutomationId(remove, "calendar-remove");
        remove.Click += async (_, _) =>
        {
            remove.IsEnabled = false;
            try
            {
                await feed.RemoveAddressAsync();
            }
            catch (Exception e)
            {
                Log.Write($"calendar address not removed: {e.GetType().Name}");
            }
            c.Rebuild("calendar-field");
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(status);
        row.Children.Add(remove);
        var card = SettingsUi.Card(c.L("win-calendar-ics-connected"), row);
        // The status follows the feed while the page is open.
        void Update() => status.Text = Status(c, feed);
        card.Loaded += (_, _) => feed.Changed += Update;
        card.Unloaded += (_, _) => feed.Changed -= Update;
        return card;
    }

    private static string Status(WidgetSettingsContext c, CalendarFeed feed) =>
        feed.Failed && !feed.IsLoading ? c.L("win-calendar-unavailable") : feed.Calendar?.Name ?? "";
}
