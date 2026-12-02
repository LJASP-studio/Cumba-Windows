using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Windows.Globalization.NumberFormatting;

namespace Cumba.Preferences;

internal static partial class SettingsUi
{
    /// <summary>
    /// The Mac's Stepper: the value written with its unit ("25 min") and buttons to step it,
    /// here a NumberBox with its spin buttons inline. Typed values snap to the steps.
    /// </summary>
    /// <param name="snap">Puts any value in range and on a step.</param>
    public static NumberBox Stepper(
        string name, int min, int max, int step, int value, Func<double, int> snap, Func<int, string> format, Action<int> changed)
    {
        var box = new NumberBox
        {
            Minimum = min,
            Maximum = max,
            SmallChange = step,
            LargeChange = step,
            Value = value,
            SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Inline,
            ValidationMode = NumberBoxValidationMode.InvalidInputOverwritten,
            NumberFormatter = new UnitFormatter(format),
            MinWidth = 150,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(box, name);
        var last = value;
        box.ValueChanged += (sender, e) =>
        {
            var snapped = snap(double.IsNaN(e.NewValue) ? e.OldValue : e.NewValue);
            if (snapped != e.NewValue)
            {
                // Setting it from here doesn't always raise ValueChanged again, so save below.
                sender.Value = snapped;
            }
            if (snapped != last)
            {
                last = snapped;
                changed(snapped);
            }
        };
        return box;
    }

    /// <summary>Writes a value with its unit and reads back the number typed before it.</summary>
    private sealed partial class UnitFormatter(Func<int, string> format) : INumberFormatter2, INumberParser
    {
        public string FormatDouble(double value) => format((int)Math.Round(value));

        public string FormatInt(long value) => format((int)value);

        public string FormatUInt(ulong value) => format((int)value);

        public double? ParseDouble(string text) => ParseInt(text);

        public long? ParseInt(string text)
        {
            var digits = new string(text.SkipWhile(c => !char.IsAsciiDigit(c)).TakeWhile(char.IsAsciiDigit).ToArray());
            return long.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ? number : null;
        }

        public ulong? ParseUInt(string text) => ParseInt(text) is { } number and >= 0 ? (ulong)number : null;
    }
}
