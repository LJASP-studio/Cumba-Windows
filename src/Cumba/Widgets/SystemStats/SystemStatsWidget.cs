using Cumba.Core.Localization;
using Cumba.Live;
using Cumba.NotchPanel;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's System widget: CPU and memory use in large figures over a graph of the last 30
/// seconds of CPU. Readings come once a second, and only while the panel is open
/// (<see cref="SystemStatsService"/>). The figures roll as they change, as the Mac's numeric
/// text; the header is mint in the panel and the widget green in Settings, as on the Mac.
/// </summary>
internal sealed class SystemStatsWidget : PanelWidget
{
    public const string Kind = "system-stats";

    public static WidgetInfo Info { get; } = new(
        Kind, "System", "CPU and memory use", "cpu", WidgetRegistry.Rgb(0x30, 0xD1, 0x58),
        c => new SystemStatsWidget(c));

    private static readonly Color Mint = WidgetRegistry.Rgb(0x63, 0xE6, 0xE2);

    private readonly AppModel model;
    private readonly SystemStatsService stats;
    private readonly Localizer strings;
    private readonly LoadGraphView graph = new();
    private StackPanel? cpu;
    private StackPanel? memory;
    private TextBlock? cpuValue;
    private TextBlock? memoryValue;
    private double cpuShown;
    private double memoryShown;

    public SystemStatsWidget(WidgetContext context)
    {
        model = context.Model;
        strings = context.Strings;
        stats = context.Services.Get<SystemStatsService>();
        stats.Changed += Update;
    }

    public override void Close()
    {
        stats.Changed -= Update;
        stats.Watch(this, false);
    }

    protected override void OnScreenChanged() => stats.Watch(this, IsOnScreen);

    protected override void Render()
    {
        if (Look is null)
        {
            return;
        }
        var look = Look;
        Children.Clear();
        RowDefinitions.Clear();
        ColumnDefinitions.Clear();
        RowSpacing = 6;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var mint = new SolidColorBrush(Mint);
        Children.Add(SmallWidgetParts.Header(look, SmallWidgetGlyphs.Cpu, mint, strings["System"]));

        (cpu, cpuValue) = Stat(look, strings["CPU"]);
        (memory, memoryValue) = Stat(look, strings["Memory"]);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(cpu);
        Grid.SetColumn(memory, 2);
        row.Children.Add(memory);
        Grid.SetRow(row, 1);
        Children.Add(row);

        graph.Apply(look);
        Grid.SetRow(graph, 2);
        Children.Add(graph);
        Update();
    }

    /// <summary>A name in small gray over its percentage, read as one ("CPU 23%").</summary>
    private (StackPanel Panel, TextBlock Value) Stat(PanelLook look, string title)
    {
        var name = Text(PanelLook.Caption, look.Secondary).With(title);
        var value = SmallWidgetParts.Tabular(Text(18, semibold: true));
        ElementCompositionPreview.SetIsTranslationEnabled(value, true);
        var panel = new StackPanel { Spacing = 0, Tag = title };
        panel.Children.Add(name);
        panel.Children.Add(value);
        return (panel, value);
    }

    private void Update()
    {
        var load = stats.Cpu.Count > 0 ? stats.Cpu[^1] : 0;
        Show(cpu, cpuValue, load, ref cpuShown);
        Show(memory, memoryValue, stats.Memory?.Fraction ?? 0, ref memoryShown);
        graph.Set(stats.Cpu, stats.Capacity);
    }

    private void Show(StackPanel? panel, TextBlock? value, double fraction, ref double shown)
    {
        if (panel is null || value is null)
        {
            return;
        }
        var text = fraction.ToString("P0", strings.Culture);
        if (value.Text.Length > 0 && text != value.Text && IsOnScreen && model.Look.AnimationsEnabled)
        {
            SymbolMotion.Roll(value, down: fraction < shown);
        }
        shown = fraction;
        value.Text = text;
        AutomationProperties.SetName(panel, $"{panel.Tag} {value.Text}");
    }
}
