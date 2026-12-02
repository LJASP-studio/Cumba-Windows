using Cumba.Core.Pomodoro;
using Cumba.Core.Timers;
using Cumba.Shell;
using Cumba.Widgets;
using Microsoft.UI.Xaml;

namespace Cumba.Preferences;

/// <summary>Pomodoro's settings, the Mac's: the three rounds' lengths and whether the next round starts by itself.</summary>
internal static class PomodoroSettings
{
    public static IEnumerable<UIElement> Build(WidgetSettingsContext c)
    {
        var lengths = PomodoroLengths.From(c.Model.Settings);
        yield return Minutes(c, "Focus", PomodoroKeys.Focus, lengths.Focus, PomodoroLengths.FocusRange);
        yield return Minutes(c, "Short Break", PomodoroKeys.ShortBreak, lengths.ShortBreak, PomodoroLengths.ShortBreakRange);
        yield return Minutes(c, "Long Break", PomodoroKeys.LongBreak, lengths.LongBreak, PomodoroLengths.LongBreakRange);
        yield return SettingsUi.Card(
            c.L("Start the next round automatically"),
            SettingsUi.Toggle(c.Model.Settings.GetFlag(PomodoroKeys.Continues, true), on =>
                c.Edit(() => c.Model.Update(s => s.WithValue(PomodoroKeys.Continues, on), ModelChange.Widgets))));
    }

    /// <summary>A round's length on a stepper in its range and steps, written as "25 min", as on the Mac.</summary>
    private static UIElement Minutes(WidgetSettingsContext c, string titleKey, string key, int value, (int Min, int Max, int Step) range)
    {
        var language = c.Model.Strings.Language;
        return SettingsUi.Card(c.L(titleKey), SettingsUi.Stepper(
            c.L(titleKey), range.Min, range.Max, range.Step, value,
            v => PomodoroLengths.Snap(v, range),
            minutes => DurationText.Minutes(minutes, language),
            minutes => c.Edit(() => c.Model.Update(s => s.WithValue(key, (double)minutes), ModelChange.Widgets))));
    }
}
