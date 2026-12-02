using Cumba.Core.Localization;
using Cumba.Core.Notes;
using Cumba.NotchPanel;
using Cumba.Shell;
using Cumba.Widgets.Tray;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;

namespace Cumba.Widgets.Notes;

/// <summary>
/// The Mac's Notes widget with Cumba's own notes in place of Apple Notes: the notes changed
/// last, each with its title in bold, when it changed and the start of its text. The pencil
/// types a new note right here; clicking a note opens it here to change it, and its
/// right-click menu deletes it.
/// </summary>
internal sealed class NotesWidget : PanelWidget
{
    private const string WriteGlyph = "";
    private const string CancelGlyph = "";
    private const int MaxLength = 20_000;

    private readonly WidgetContext context;
    private readonly Localizer strings;
    private readonly NotesFeed feed;
    private TextBox? editor;
    private string draft = "";
    private bool isWriting;
    /// <summary>The note being changed; null while a new one is typed.</summary>
    private string? editing;
    /// <summary>The pencil was just clicked: the editor takes the keyboard once.</summary>
    private bool takeKeyboard;
    private bool isSaving;
    private Mode built = Mode.None;

    private enum Mode { None, Loading, Ready }

    public static WidgetInfo Info { get; } = new(
        NotesFeed.Kind, "Notes", "win-notes-summary", "note.text", WidgetParts.Yellow,
        c => new NotesWidget(c), Preferences.NotesSettings.Build);

    public NotesWidget(WidgetContext context)
    {
        this.context = context;
        strings = context.Strings;
        feed = context.Services.Get<NotesFeed>();
        feed.Changed += OnFeedChanged;
    }

    public override void Close() => feed.Changed -= OnFeedChanged;

    private Mode Current => feed.Loaded ? Mode.Ready : Mode.Loading;

    private void OnFeedChanged()
    {
        // While a note is typed the list is hidden: leave the field alone.
        if (isWriting && Current == Mode.Ready)
        {
            return;
        }
        Render();
    }

    protected override void Render()
    {
        if (Look is not { } look)
        {
            return;
        }
        if (editor is not null)
        {
            draft = editor.Text;
        }
        editor = null;
        Children.Clear();
        built = Current;
        if (built != Mode.Ready)
        {
            isWriting = false;
        }
        var grid = new Grid { RowSpacing = 6 };
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        UIElement? toggle = null;
        if (built == Mode.Ready)
        {
            var label = strings[isWriting ? "Cancel" : "New Note"];
            toggle = WidgetParts.GlyphButton(look, isWriting ? CancelGlyph : WriteGlyph, label, () => SetWriting(!isWriting, null));
        }
        grid.Children.Add(WidgetParts.Header(look, "note.text", strings["Notes"], WidgetParts.Yellow, toggle));
        var content = Content(look);
        Grid.SetRow(content, 1);
        grid.Children.Add(content);
        Children.Add(grid);
    }

    private FrameworkElement Content(PanelLook look)
    {
        if (built == Mode.Loading)
        {
            var spinner = FeedWidgetParts.Spinner(look);
            spinner.HorizontalAlignment = HorizontalAlignment.Center;
            spinner.VerticalAlignment = VerticalAlignment.Center;
            return spinner;
        }
        if (isWriting)
        {
            return Editor(look);
        }
        if (feed.Notes.Count == 0)
        {
            var empty = FeedWidgetParts.Label(look, strings["No notes yet."], PanelLook.Callout, look.Secondary, FontWeights.Normal);
            empty.VerticalAlignment = VerticalAlignment.Top;
            return empty;
        }
        var list = new StackPanel { Spacing = 7, VerticalAlignment = VerticalAlignment.Top };
        foreach (var note in feed.Notes.Take(IsDetailed ? NotesFeed.Shown : 3))
        {
            list.Children.Add(Row(look, note));
        }
        return list;
    }

    private PanelButton Row(PanelLook look, Note note)
    {
        var text = new StackPanel { Spacing = 1, Margin = new Thickness(2, 1, 2, 1) };
        text.Children.Add(FeedWidgetParts.Label(look, note.Title.Length == 0 ? " " : note.Title, PanelLook.Callout, look.Foreground, FontWeights.SemiBold));
        // A grid, not a row of panels, so a long preview ends in an ellipsis at the edge.
        var line = new Grid { ColumnSpacing = 5 };
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        line.Children.Add(FeedWidgetParts.Label(look, When(note.Modified), PanelLook.Caption, look.Secondary, FontWeights.Normal));
        var preview = FeedWidgetParts.Label(look, note.Preview, PanelLook.Caption, look.Secondary, FontWeights.Normal);
        Grid.SetColumn(preview, 1);
        line.Children.Add(preview);
        text.Children.Add(line);
        var row = new PanelButton(text, size: 20) { Label = note.Title, HorizontalAlignment = HorizontalAlignment.Stretch };
        // The button centers what it holds; a note reads from the left.
        text.HorizontalAlignment = HorizontalAlignment.Stretch;
        var id = note.Id;
        row.Click += () => SetWriting(true, id);
        row.MenuRequested += () => context.ShowMenu([new MenuEntry(strings["Delete"], () => feed.Delete(id))]);
        return row;
    }

    /// <summary>The Mac's editor: the first line becomes the title; Ctrl+Enter or Save saves it.</summary>
    private Grid Editor(PanelLook look)
    {
        var box = PanelFields.Make(look, context.Panel, strings["The first line becomes the title."], "notes-editor", multiline: true);
        box.MaxLength = MaxLength;
        box.Text = draft;
        box.VerticalAlignment = VerticalAlignment.Stretch;
        ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Hidden);
        var save = FeedWidgetParts.TextButton(look, strings["Save"], prominent: true, () => Save());
        save.HorizontalAlignment = HorizontalAlignment.Right;
        save.IsActive = draft.Trim().Length > 0;
        box.TextChanged += (_, _) => save.IsActive = box.Text.Trim().Length > 0 && !isSaving;
        box.KeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape)
            {
                // As the Mac: Esc stops writing and closes the panel; the text waits for next time.
                e.Handled = true;
                SetWriting(false, null);
                context.Panel.Close();
            }
        };
        box.PreviewKeyDown += (_, e) =>
        {
            var control = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control)
                .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
            if (e.Key == VirtualKey.Enter && control)
            {
                e.Handled = true;
                Save();
            }
        };
        editor = box;
        var grid = new Grid { RowSpacing = 6 };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.Children.Add(box);
        Grid.SetRow(save, 1);
        grid.Children.Add(save);
        if (takeKeyboard)
        {
            takeKeyboard = false;
            PanelFields.Focus(box, context.Panel);
        }
        else
        {
            PanelFields.Refocus(box, context.Panel);
        }
        return grid;
    }

    /// <param name="noteId">The note to change; null for a new one (or to stop).</param>
    private void SetWriting(bool writing, string? noteId)
    {
        if (editor is not null)
        {
            draft = editor.Text;
        }
        if (writing && noteId != editing)
        {
            // Another note, or a new one after changing one: its own text, not the last draft.
            draft = noteId is not null && feed.Find(noteId) is { } note ? note.Text : "";
        }
        else if (!writing && editing is not null)
        {
            // A change that wasn't saved isn't kept for a new note.
            draft = "";
        }
        editing = writing ? noteId : null;
        if (!writing && isWriting)
        {
            PanelFields.Leave(context.Panel);
        }
        takeKeyboard = writing && !isWriting;
        isWriting = writing;
        Render();
    }

    private void Save()
    {
        var text = editor?.Text ?? draft;
        if (isSaving || text.Trim().Length == 0)
        {
            return;
        }
        isSaving = true;
        var saved = feed.Save(editing, text);
        isSaving = false;
        if (saved)
        {
            draft = "";
            if (editor is not null)
            {
                editor.Text = "";
            }
            SetWriting(false, null);
        }
    }

    /// <summary>The time for today, the day and month before that, as Apple Notes.</summary>
    private string When(DateTimeOffset modified)
    {
        var local = modified.ToLocalTime().DateTime;
        return local.Date == DateTime.Today
            ? local.ToString("t", strings.Culture)
            : local.ToString(RegionalFormats.DayMonth(strings.Culture.DateTimeFormat), strings.Culture);
    }
}
