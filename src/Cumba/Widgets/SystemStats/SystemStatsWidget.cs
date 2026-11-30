using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Widgets;

/// <summary>
/// The Mac's System widget: CPU and memory use in large figures over a graph of the last 30
/// seconds of CPU. Readings come once a second, and only while the panel is open
/// (<see cref="SystemStatsService"/>).
/// </summary>
internal sealed class SystemStatsWidget : PanelWidget
{
    public const string Kind = "system-stats";

    public static WidgetInfo Info { get; } = new(
        Kind, "System", "CPU and memory use", "cpu", WidgetRegistry.Rgb(0x63, 0xE6, 0xE2),
        c => new SystemStatsWidget(c));

    private readonly SystemStatsService stats;
    private readonly Localizer strings;
    private readonly LoadGraphView graph = new();
    private StackPanel? cpu;
    private StackPanel? memory;
    private TextBlock? cpuValue;
    private TextBlock? memoryValue;

    public SystemStatsWidget(WidgetContext context)
    {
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

        var mint = new SolidColorBrush(Info.Color);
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
        var panel = new StackPanel { Spacing = 0, Tag = title };
        panel.Children.Add(name);
        panel.Children.Add(value);
        return (panel, value);
    }

    private void Update()
    {
        var load = stats.Cpu.Count > 0 ? stats.Cpu[^1] : 0;
        Show(cpu, cpuValue, load);
        Show(memory, memoryValue, stats.Memory?.Fraction ?? 0);
        graph.Set(stats.Cpu, stats.Capacity);
    }

    private void Show(StackPanel? panel, TextBlock? value, double fraction)
    {
        if (panel is null || value is null)
        {
            return;
        }
        value.Text = fraction.ToString("P0", strings.Culture);
        AutomationProperties.SetName(panel, $"{panel.Tag} {value.Text}");
    }
}
