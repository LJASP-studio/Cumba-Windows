using Cumba.Agents;
using Cumba.Core.Agents;
using Cumba.Shell;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Cumba.Preferences;

/// <summary>The Mac's DiffSheet: every change to the agent's file is shown before it's saved.</summary>
internal sealed partial class AgentsPage
{
    private async Task ReviewAsync(AgentKind agent, bool install)
    {
        if (reviewing || XamlRoot is null)
        {
            return;
        }
        reviewing = true;
        var focus = $"{(install ? "install" : "remove")}-{agent.Key()}";
        try
        {
            var plan = await HookFiles.PlanAsync(agent, install);
            if (plan is null)
            {
                messages[agent] = Model.Strings.Format("%@ isn't valid JSON. Fix it first; nothing was changed.", Path.GetFileName(HookFiles.FilePath(agent)));
                return;
            }
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = L(agent == AgentKind.Claude ? "Review changes to ~/.claude/settings.json" : "win-agents-review-codex"),
                Content = DiffView(plan),
                PrimaryButtonText = L("Save"),
                CloseButtonText = L("Cancel"),
                DefaultButton = ContentDialogButton.Close,
                // Nothing to save when the file already reads like this.
                IsPrimaryButtonEnabled = plan.HasChanges,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
            var backup = await HookFiles.ApplyAsync(plan);
            if (backup is not null && install)
            {
                // As on the Mac: the AI Agents widget goes into the panel, in the first tab with room.
                Model.SetLayout(Model.Layout.Place("claude-code", L("More")));
            }
            messages[agent] = backup switch
            {
                null => L("settings.json changed while you were reviewing it. Nothing was written; please review again."),
                "" => L("Saved."),
                _ => Model.Strings.Format("Saved. The previous file was backed up to %@.", backup),
            };
        }
        catch (Exception e)
        {
            Log.Write($"{agent.Key()} hooks not written: {e.GetType().Name}");
            messages[agent] = Model.Strings.Format("Couldn't write settings.json: %@", e.Message);
        }
        finally
        {
            reviewing = false;
            await RefreshAsync(focus);
        }
    }

    private StackPanel DiffView(HookPlan plan)
    {
        var lines = new StackPanel();
        var added = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0x2E, 0xA0, 0x43));
        var removed = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0xD1, 0x34, 0x38));
        foreach (var line in plan.Diff)
        {
            var (prefix, brush) = line.Kind switch
            {
                TextDiff.Kind.Added => ("+ ", added),
                TextDiff.Kind.Removed => ("- ", removed),
                _ => ("  ", null),
            };
            var text = new TextBlock
            {
                Text = prefix + line.Text,
                FontFamily = new FontFamily("Cascadia Mono, Consolas"),
                FontSize = 12,
                TextWrapping = TextWrapping.NoWrap,
                IsTextSelectionEnabled = true,
            };
            if (brush is not null)
            {
                text.Foreground = brush;
            }
            lines.Children.Add(text);
        }
        var panel = new StackPanel { Spacing = 8 };
        panel.Children.Add(Note(L("A backup of the current file is made before saving.")));
        if (plan.Reformats)
        {
            panel.Children.Add(Note(L("Saving also rewrites the file in a standard format (keys sorted, two-space indents). Its contents change only as shown below.")));
        }
        panel.Children.Add(new ScrollViewer
        {
            Content = lines,
            MaxHeight = 360,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollMode = ScrollMode.Auto,
            Padding = new Thickness(0, 0, 12, 12),
        });
        return panel;
    }
}
