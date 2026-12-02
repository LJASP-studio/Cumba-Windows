using Cumba.Core.Ics;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// Settings > Calendar: the Microsoft account for the Outlook calendars, the published
/// calendars' secret addresses (each pasted once, kept in Windows' Credential Locker, shown
/// nowhere afterwards, each in its own color), the meeting reminder and what goes out.
/// </summary>
internal static class CalendarSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        if (CalendarFeed.Shared is not { } feed)
        {
            yield break;
        }
        yield return AccountCards.Build(c.Model, [Account.GraphApp.Scopes.Calendar], () => feed.SetOutlook(true), c.Rebuild);
        if (feed.UsesOutlook && feed.OutlookFailed && !feed.IsLoading)
        {
            yield return SettingsUi.Secondary(c.L("win-calendar-unavailable"));
        }
        var sources = feed.Sources;
        foreach (var source in sources)
        {
            yield return Saved(c, feed, sources, source);
        }
        if (sources.Count == 0)
        {
            var help = SettingsUi.Secondary(c.L("win-calendar-ics-help"));
            help.Margin = new Thickness(1, 8, 0, 4);
            yield return help;
        }
        if (sources.Count < IcsSources.Max)
        {
            yield return Address(c, feed, sources.Count == 0 ? c.L("win-calendar-ics-field") : c.L("win-calendar-add-address"));
        }
        if (feed.HasSource)
        {
            var minutes = (int)c.Model.Settings.GetNumber(CalendarFeed.ReminderKey, 0);
            var choices = CalendarDays.ReminderChoices;
            var labels = choices.Select(m => m == 0 ? c.L("Off") : c.Model.Strings.Format("%lld min before", m));
            var selected = Math.Max(0, choices.ToList().IndexOf(minutes));
            yield return SettingsUi.Card(c.L("Meeting reminder"), SettingsUi.Combo(labels, selected, index =>
                c.Edit(() => c.Model.Update(s => s.WithValue(CalendarFeed.ReminderKey, (double)choices[index]), ModelChange.Widgets))));
        }
        var note = SettingsUi.Secondary(c.L("win-calendar-ics-privacy"));
        note.Margin = new Thickness(1, 4, 0, 0);
        yield return note;
        if (feed.UsesOutlook)
        {
            yield return AccountCards.Privacy(c.Model);
        }
    }

    /// <summary>The field to paste the address into, and Save.</summary>
    private static Border Address(WidgetSettingsContext c, CalendarFeed feed, string title)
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
                if (!await feed.AddAddressAsync(field.Password))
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
            c.Rebuild("calendar-field");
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
        var card = SettingsUi.Card(title, row);
        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(card);
        stack.Children.Add(error);
        return new Border { Child = stack };
    }

    /// <summary>A saved address: its name once read (or that it couldn't be), its color, and Remove.</summary>
    private static Border Saved(WidgetSettingsContext c, CalendarFeed feed, IReadOnlyList<IcsSource> sources, IcsSource source)
    {
        var status = SettingsUi.Secondary(Status(c, feed, source.Id));
        status.VerticalAlignment = VerticalAlignment.Center;
        status.MaxWidth = 200;
        var color = SettingsUi.ColorButton(IcsSources.ColorOf(sources, source), picked => c.Edit(() => feed.SetColor(source.Id, picked)));
        AutomationProperties.SetName(color, c.L("win-calendar-color"));
        var remove = new Button { Content = c.L("Remove") };
        AutomationProperties.SetAutomationId(remove, "calendar-remove-" + source.Id);
        remove.Click += async (_, _) =>
        {
            remove.IsEnabled = false;
            try
            {
                await feed.RemoveAddressAsync(source.Id);
            }
            catch (Exception e)
            {
                Log.Write($"calendar address not removed: {e.GetType().Name}");
            }
            c.Rebuild("calendar-field");
        };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        row.Children.Add(status);
        row.Children.Add(color);
        row.Children.Add(remove);
        var card = SettingsUi.Card(feed.NameOf(source.Id) ?? c.L("win-calendar-ics-connected"), row);
        // The status follows the feed while the page is open.
        void Update() => status.Text = Status(c, feed, source.Id);
        card.Loaded += (_, _) => feed.Changed += Update;
        card.Unloaded += (_, _) => feed.Changed -= Update;
        return card;
    }

    private static string Status(WidgetSettingsContext c, CalendarFeed feed, string id) =>
        feed.FailedToRead(id) && !feed.IsLoading ? c.L("win-calendar-unavailable") : "";
}
