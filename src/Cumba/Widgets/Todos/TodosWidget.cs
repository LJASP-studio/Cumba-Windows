using Cumba.Core.Graph;
using Cumba.Core.Localization;
using Cumba.NotchPanel;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Color = Windows.UI.Color;

namespace Cumba.Widgets.Todos;

/// <summary>
/// The Mac's To-dos widget with Microsoft To Do in place of Apple Reminders: the list's name
/// and count, a round checkbox per open task, overdue dates in red, and a line to add one.
/// Ticking or adding changes To Do itself, so it syncs to the phone and the web.
/// </summary>
internal sealed class TodosWidget : PanelWidget
{
    private const string CircleGlyph = "";
    private const string TickedGlyph = "";
    private const string AddGlyph = "";
    private static readonly Color ListColor = WidgetParts.Blue;

    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly TodoFeed feed;
    /// <summary>The rows and header of the list on screen, made again with every Render.</summary>
    private StackPanel rows = new();
    private Border header = new();
    private TextBox? field;
    private string draft = "";
    /// <summary>A task is being typed: the caret stays in the field when it's made again.</summary>
    private bool typing;
    private Mode built = Mode.None;

    private enum Mode { None, Connect, Loading, Failed, Ready }

    public static WidgetInfo Info { get; } = new(
        TodoFeed.Kind, "To-dos", "win-todos-summary", "checklist", WidgetParts.Blue,
        c => new TodosWidget(c), Preferences.TodosSettings.Build);

    public TodosWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        feed = context.Services.Get<TodoFeed>();
        feed.Changed += OnFeedChanged;
    }

    public override void Close()
    {
        feed.Changed -= OnFeedChanged;
        feed.SetOnScreen(this, false);
    }

    protected override void OnScreenChanged()
    {
        typing &= IsOnScreen;
        feed.SetOnScreen(this, IsOnScreen);
    }

    /// <summary>Tall enough for every open task, the header and the line to add one.</summary>
    public override double? PreferredContentHeight(double width) =>
        built == Mode.Ready && feed.Items.Count > 0 ? NaturalHeight(width) : null;

    private Mode Current => !feed.HasAccess ? Mode.Connect
        : feed.Loaded ? Mode.Ready
        : feed.Failed && !feed.IsLoading ? Mode.Failed
        : Mode.Loading;

    private void OnFeedChanged()
    {
        if (Current != built)
        {
            Render();
        }
        else if (built == Mode.Ready)
        {
            Update();
        }
        PreferredHeightMayHaveChanged();
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        if (field is not null)
        {
            draft = field.Text;
        }
        Children.Clear();
        rows = new StackPanel { Spacing = 6 };
        header = new Border();
        field = null;
        built = Current;
        var stack = new StackPanel { Spacing = 6 };
        switch (built)
        {
            case Mode.Connect:
                stack.Children.Add(WidgetParts.Header(look, "checklist", strings["To-dos"], ListColor));
                stack.Children.Add(FeedWidgetParts.Note(look, strings["win-todos-empty"]));
                stack.Children.Add(FeedWidgetParts.TextButton(look, strings["win-ms-connect"], prominent: true,
                    () => context.OpenSettings("widget.reminders/account-connect")));
                break;
            case Mode.Failed:
                stack.Children.Add(WidgetParts.Header(look, "checklist", strings["To-dos"], ListColor));
                stack.Children.Add(FeedWidgetParts.Note(look, strings["win-ms-no-answer"]));
                stack.Children.Add(FeedWidgetParts.TextButton(look, strings["Try Again"], prominent: true, feed.Reload));
                break;
            case Mode.Loading:
                stack.Children.Add(WidgetParts.Header(look, "checklist", strings["To-dos"], ListColor));
                stack.Children.Add(FeedWidgetParts.Spinner(look));
                break;
            default:
                stack.Children.Add(header);
                var list = new StackPanel { Spacing = 6 };
                list.Children.Add(rows);
                list.Children.Add(AddRow(look));
                stack.Children.Add(new ScrollViewer
                {
                    Content = list,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                    HorizontalScrollMode = ScrollMode.Disabled,
                    IsTabStop = false,
                });
                Update();
                break;
        }
        Children.Add(stack);
        // The panel builds its pages again when it grows; typing goes on in the new field.
        if (typing && field is not null)
        {
            typing = PanelFields.Refocus(field, context.Panel);
        }
    }

    /// <summary>The header and rows again, leaving the line being typed in alone.</summary>
    private void Update()
    {
        if (Look is not { } look)
        {
            return;
        }
        var count = feed.Items.Count;
        header.Child = WidgetParts.Header(look, "checklist", feed.List?.Name is { Length: > 0 } name ? name : strings["To-dos"], ListColor,
            count == 0 ? null : FeedWidgetParts.Label(look, count.ToString(strings.Culture), PanelLook.Caption, look.Secondary, FontWeights.SemiBold));
        rows.Children.Clear();
        var today = DateOnly.FromDateTime(DateTime.Now);
        foreach (var item in feed.Items)
        {
            rows.Children.Add(Row(look, item, today));
        }
    }

    private Grid Row(PanelLook look, TodoItem item, DateOnly today)
    {
        var isTicked = feed.IsTicked(item.Id);
        var box = new PanelButton(WidgetParts.Icon(isTicked ? TickedGlyph : CircleGlyph, look.Size(15),
            isTicked ? new SolidColorBrush(ListColor) : look.Secondary), size: 20)
        {
            Label = strings.Format("%@, %@", strings["Complete"], item.Title),
            VerticalAlignment = VerticalAlignment.Top,
        };
        box.Click += () => feed.Tick(item);
        var text = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        var title = FeedWidgetParts.Label(look, item.Title, PanelLook.Callout, isTicked ? look.Secondary : look.Foreground, FontWeights.Normal);
        title.TextWrapping = TextWrapping.WrapWholeWords;
        title.MaxLines = 2;
        if (isTicked)
        {
            title.TextDecorations = Windows.UI.Text.TextDecorations.Strikethrough;
        }
        text.Children.Add(title);
        if (item.Due is { } due)
        {
            var when = due == today ? strings["Today"]
                : due == today.AddDays(1) ? strings["Tomorrow"]
                : due.ToDateTime(TimeOnly.MinValue).ToString(RegionalFormats.DayMonth(strings.Culture.DateTimeFormat), strings.Culture);
            text.Children.Add(FeedWidgetParts.Label(look, when, PanelLook.Caption,
                item.IsOverdue(today) ? new SolidColorBrush(WidgetParts.Red) : look.Secondary, FontWeights.Normal));
        }
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(box);
        Grid.SetColumn(text, 1);
        row.Children.Add(text);
        return row;
    }

    /// <summary>The Mac's "+" line: Enter adds what was typed, Esc gives the keyboard back.</summary>
    private Grid AddRow(PanelLook look)
    {
        var plus = WidgetParts.Icon(AddGlyph, look.Size(15), new SolidColorBrush(ListColor));
        plus.Width = 20;
        plus.VerticalAlignment = VerticalAlignment.Center;
        var box = PanelFields.Make(look, context.Panel, strings["win-todos-new"], "todos-new");
        box.MaxLength = GraphTodo.TitleLimit;
        box.Text = draft;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Enter)
            {
                e.Handled = true;
                var text = box.Text;
                if (text.Trim().Length > 0)
                {
                    box.Text = "";
                    draft = "";
                    feed.Add(text);
                }
            }
            else if (e.Key == VirtualKey.Escape)
            {
                e.Handled = true;
                typing = false;
                PanelFields.Leave(context.Panel);
            }
        };
        box.GotFocus += (_, _) => typing = true;
        field = box;
        var row = new Grid { ColumnSpacing = 8 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(plus);
        Grid.SetColumn(box, 1);
        row.Children.Add(box);
        return row;
    }
}
