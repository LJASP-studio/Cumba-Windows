using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace Cumba.Preferences;

/// <summary>
/// A Settings page: its header and sections in a scrolling column. It builds itself again
/// when the model changes from somewhere else, but not for its own edits, so a slider being
/// dragged or a field being typed in stays as it is.
/// </summary>
internal abstract class SettingsPage : UserControl
{
    private readonly StackPanel column = new() { MaxWidth = 860, Padding = new Thickness(32, 8, 32, 32) };
    private int ownEdits;

    protected SettingsPage(AppModel model, PageInfo info)
    {
        Model = model;
        Info = info;
        Content = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = column };
        model.Changed += what =>
        {
            if (ownEdits == 0 && (what & Watches) != 0)
            {
                Rebuild();
            }
        };
    }

    public AppModel Model { get; }

    public PageInfo Info { get; }

    protected string L(string key) => Model.Strings[key];

    /// <summary>What other parts of the app can change on this page.</summary>
    protected abstract ModelChange Watches { get; }

    /// <summary>Setting names and the cards they're on, for the search box.</summary>
    public List<(string Title, FrameworkElement Target)> Entries { get; } = [];

    public void Rebuild()
    {
        var scroll = (ScrollViewer)Content;
        var offset = scroll.VerticalOffset;
        column.Children.Clear();
        Entries.Clear();
        column.Children.Add(SettingsUi.Header(Info));
        Build(column);
        foreach (var card in Descendants(column).OfType<Border>())
        {
            if (card.Tag is string title)
            {
                Entries.Add((title, card));
            }
        }
        // A new column starts at the top; stay where the reader was, as in a long list of apps.
        if (offset > 0)
        {
            scroll.UpdateLayout();
            scroll.ChangeView(null, offset, null, disableAnimation: true);
        }
    }

    protected abstract void Build(StackPanel column);

    /// <summary>
    /// Builds the page again after the event that asked for it is over, then gives focus back
    /// to the control with this automation id, so a keyboard user stays where they were.
    /// </summary>
    protected void RebuildFocusing(string automationId)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            Rebuild();
            var target = Descendants(column).OfType<Control>()
                .FirstOrDefault(c => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(c) == automationId);
            if (target is null)
            {
                return;
            }
            target.Loaded += Focus;
            void Focus(object sender, RoutedEventArgs e)
            {
                target.Loaded -= Focus;
                target.Focus(FocusState.Programmatic);
            }
        });
    }

    /// <summary>Scrolls to the first control with one of these automation ids and focuses it.</summary>
    public void FocusFirst(IReadOnlyList<string> automationIds)
    {
        // Low, after the window's own activation has put focus back where it was and
        // scrolled there; an animated scroll could be cut short by that.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            var controls = Descendants(column).OfType<Control>().ToList();
            var target = automationIds
                .Select(id => controls.FirstOrDefault(c => Microsoft.UI.Xaml.Automation.AutomationProperties.GetAutomationId(c) == id))
                .FirstOrDefault(c => c is not null);
            if (target is null)
            {
                return;
            }
            if (target.IsLoaded)
            {
                Go();
                return;
            }
            target.Loaded += OnLoaded;

            void OnLoaded(object sender, RoutedEventArgs e)
            {
                target.Loaded -= OnLoaded;
                Go();
            }

            void Go()
            {
                target.Focus(FocusState.Programmatic);
                Scroll();
                // Once more after the page has settled: a page just switched to can still grow.
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Scroll);
            }

            void Scroll() =>
                target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = false });
        });
    }

    /// <summary>Runs an edit of this page without rebuilding it.</summary>
    protected void Edit(Action change)
    {
        ownEdits++;
        try
        {
            change();
        }
        finally
        {
            ownEdits--;
        }
    }

    /// <summary>Brings a card into view and marks it for a moment.</summary>
    public void Reveal(FrameworkElement target)
    {
        target.StartBringIntoView(new BringIntoViewOptions { VerticalAlignmentRatio = 0.3, AnimationDesired = true });
        if (target is Border border)
        {
            var original = border.BorderBrush;
            border.BorderBrush = (Microsoft.UI.Xaml.Media.Brush)SettingsUi.Styles["CumbaSelectedStroke"];
            var timer = DispatcherQueue.CreateTimer();
            timer.Interval = TimeSpan.FromSeconds(1.5);
            timer.IsRepeating = false;
            timer.Tick += (_, _) => border.BorderBrush = original;
            timer.Start();
        }
    }

    public virtual void OnShown()
    {
    }

    public virtual void OnHidden()
    {
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        var stack = new Stack<DependencyObject>([parent]);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            switch (node)
            {
                case Panel panel:
                    foreach (var child in panel.Children)
                    {
                        stack.Push(child);
                    }
                    break;
                case Border { Child: { } child }:
                    stack.Push(child);
                    break;
            }
        }
    }
}
