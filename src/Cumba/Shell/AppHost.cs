using Cumba.Core.Layout;
using Cumba.Core.Localization;
using Cumba.Core.Settings;
using Cumba.Core.Themes;
using Cumba.Core.Widgets;
using Cumba.Indicators;
using Cumba.Interop;
using Cumba.Live;
using Cumba.Media;
using Cumba.Notch;
using Cumba.Preferences;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Cumba.Shell;

/// <summary>
/// Starts Cumba: reads its files off the UI thread, then sets up the notch, the tray icon
/// and (when asked) Settings, and runs the tray's commands.
/// </summary>
internal sealed class AppHost
{
    private readonly DispatcherQueue queue;
    private readonly Widgets.WidgetServices services = new();
    private readonly AppModel model;
    private readonly LiveActivities live;
    private readonly MediaService media;
    private readonly SystemIndicators indicators;
    private readonly Agents.AgentHub hub;
    private readonly Widgets.KeepAwakeService keepAwake;
    private readonly NotchWindow notch;
    private readonly TrayIcon tray = new();
    private readonly MenuHost menu = new();
    private SettingsWindow? settings;
    private WelcomeWindow? welcome;
    /// <summary>Held until it fires, so it isn't collected first.</summary>
    private DispatcherQueueTimer? greetTimer;

    /// <param name="LayoutChanged">New widgets were placed in the layout, so it's saved again.</param>
    private sealed record Files(
        Localizer Strings, AppSettings Settings, TabLayout Layout, bool LayoutChanged, IReadOnlyList<Theme> BuiltIns,
        IReadOnlyList<Theme> Saved, PalmShapes Palms);

    /// <summary>The strings, once read; the start-up error message uses them when it can.</summary>
    public static Localizer? Strings { get; private set; }

    private AppHost(DispatcherQueue queue, Files files)
    {
        this.queue = queue;
        var catalog = new ThemeCatalog(files.BuiltIns, files.Settings.SelectedThemeId);
        catalog.Load(files.Saved);
        model = new AppModel(files.Strings, files.Settings, files.Layout, catalog, SystemLook.Read(), files.Palms, new FileWriter());
        Log.Write($"language={files.Strings.Language} theme={catalog.Current.Id} tabs={files.Layout.Tabs.Count}");

        if (files.LayoutChanged)
        {
            model.SetLayout(files.Layout);
        }

        live = new LiveActivities(queue);
        media = new MediaService(queue, model, live);
        indicators = new SystemIndicators(queue, model, live, tray);
        services.Add(live);
        services.Add(media);
        var timing = new Widgets.TimerOptions(
            LaunchOptions.Current.ShortTimers ? TimeSpan.FromSeconds(1) : TimeSpan.FromMinutes(1),
            PlaysSounds: !LaunchOptions.Current.Silent);
        var battery = services.Add(new Widgets.BatteryService(queue, model, live, new BatteryMonitor(),
            LaunchOptions.Current.FakeChargerAfter is { } after ? TimeSpan.FromSeconds(after) : null));
        var timer = services.Add(new Widgets.TimerService(queue, model, live, timing));
        var pomodoro = services.Add(new Widgets.PomodoroService(queue, model, live, timing));
        keepAwake = services.Add(new Widgets.KeepAwakeService(queue, model, live, timing));
        services.Add(new Widgets.SystemStatsService(queue));
        var clipboard = services.Add(new Widgets.ClipHistory.ClipboardService(queue, model));
        var agents = services.Add(new Agents.AgentService(queue, model, live));
        services.Add(new Widgets.WeatherFeed(queue, model));
        var calendar = services.Add(new Widgets.CalendarFeed(queue, model, live));
        var todos = services.Add(new Widgets.Todos.TodoFeed(model));
        var notes = services.Add(new Widgets.Notes.NotesFeed(model));
        services.Add(new Widgets.LyricsFeed(media));
        var scripts = new Scripts.ScriptService(model, live);
        hub = new Agents.AgentHub(queue, agents.ReceiveAsync, agents.ReceiveStatusLine, scripts.Receive);
        scripts.EnabledChanged += hub.SetScriptsEnabled;
        notch = new NotchWindow(model, live, services, media, ShowSettings);
        notch.MenuRequested += ShowMenu;
        tray.MenuRequested += (x, y) => ShowMenu(x, y, null);
        menu.Closed += notch.OnMenuClosed;
        tray.SystemChanged += OnSystemChanged;
        model.Changed += what =>
        {
            if ((what & (ModelChange.Paused | ModelChange.Look)) != 0)
            {
                ShowTray();
            }
        };
        notch.Show();
        ShowTray();
        media.Start();
        indicators.Start();
        battery.Start();
        timer.Start();
        pomodoro.Start();
        keepAwake.Start();
        clipboard.Start();
        calendar.Start();
        todos.Start();
        notes.Start();
        if (LaunchOptions.Current.FakeAgents)
        {
            Agents.AgentSamples.Play(agents, queue);
        }
        SingleInstance.Current?.Listen(() => queue.TryEnqueue(() => ShowSettings(null)));
        _ = LaunchAtLogin.RepairAsync();
        if (LaunchOptions.Current.OpensSettings)
        {
            ShowSettings(LaunchOptions.Current.SettingsPage);
        }
        else if (!model.Settings.HasSeenWelcome)
        {
            Greet();
        }
        _ = CheckHooksAsync();
        _ = scripts.StartAsync();
    }

    /// <summary>
    /// As on the Mac, at every start: the hooks' pipe opens only when some agent has Cumba's
    /// hooks, and hooks that point at another copy of Cumba (the folder was moved) open
    /// Settings > Agents, where one click updates them.
    /// </summary>
    private async Task CheckHooksAsync()
    {
        var statuses = new List<Core.Agents.HookStatus>();
        foreach (var agent in new[] { Core.Agents.AgentKind.Claude, Core.Agents.AgentKind.Codex })
        {
            if (await Agents.HookFiles.StatusAsync(agent) is { } status)
            {
                statuses.Add(status);
            }
        }
        hub.SetHooksInstalled(statuses.Any(s => s != Core.Agents.HookStatus.NotInstalled));
        if (statuses.Contains(Core.Agents.HookStatus.Outdated))
        {
            Log.Write($"hooks out of date");
            ShowSettings("agents");
        }
    }

    /// <summary>
    /// The first start, as on the Mac: the notch says hello, then the welcome window shows
    /// how to open the panel and where Settings are.
    /// </summary>
    private void Greet()
    {
        model.Update(s => s with { HasSeenWelcome = true }, ModelChange.None);
        greetTimer = queue.CreateTimer();
        greetTimer.Interval = TimeSpan.FromSeconds(0.6);
        greetTimer.IsRepeating = false;
        greetTimer.Tick += (_, _) =>
        {
            greetTimer?.Stop();
            greetTimer = null;
            notch.SayHello(ShowWelcome);
        };
        greetTimer.Start();
    }

    private void ShowWelcome()
    {
        if (welcome is null)
        {
            var window = new WelcomeWindow(model, () => ShowSettings(null));
            notch.PanelOpened += window.MarkOpened;
            window.Closed += (_, _) =>
            {
                notch.PanelOpened -= window.MarkOpened;
                welcome = null;
            };
            welcome = window;
        }
        welcome.Show();
        Log.Write($"welcome shown");
    }

    public static async Task<AppHost> StartAsync(LaunchOptions options)
    {
        var queue = DispatcherQueue.GetForCurrentThread();
        if (options.SlowStart > 0)
        {
            await Task.Delay(TimeSpan.FromSeconds(options.SlowStart));
        }
        var files = await Task.Run(() => Read(options));
        if (options.FailsStart)
        {
            throw new InvalidOperationException("--fail-start");
        }
        return new AppHost(queue, files);
    }

    private static Files Read(LaunchOptions options)
    {
        var language = options.Language
            ?? Localizer.ResolveLanguage(Windows.System.UserProfile.GlobalizationPreferences.Languages);
        // Windows' regional format gives the clock and the first weekday, as on the Mac.
        var strings = Localizer.Load(File.ReadAllText(AppPaths.Asset("Strings.json")), language, System.Globalization.CultureInfo.CurrentCulture);
        Strings = strings;
        var settings = AppSettings.Parse(ReadIfThere(AppPaths.Settings));
        // Widgets this version adds go into the panel once; the ones the user removed stay out.
        var read = TabLayout.Parse(ReadIfThere(AppPaths.Layout), WidgetCatalog.Ids, strings["Home"]);
        var layout = read.AdoptNewKinds(WidgetCatalog.All, strings["More"]);
        var builtIns = ThemeJson.ParseList(File.ReadAllText(AppPaths.Asset("BuiltInThemes.json")));
        var saved = new ThemeFiles(AppPaths.Themes).LoadAll((name, e) => Log.Write($"theme skipped {name}: {e.Message}"));
        var palms = PalmShapes.Parse(File.ReadAllText(AppPaths.Asset(Path.Combine("Scenery", "palms.json"))));
        var layoutChanged = !layout.SeenKinds.SequenceEqual(read.SeenKinds) || layout.Tabs.Count != read.Tabs.Count
            || layout.Tabs.Zip(read.Tabs).Any(t => !t.First.Widgets.SequenceEqual(t.Second.Widgets));
        return new Files(strings, settings, layout, layoutChanged, builtIns, saved, palms);
    }

    private static string? ReadIfThere(string path)
    {
        try
        {
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"could not read {Path.GetFileName(path)}: {e.Message}");
            return null;
        }
    }

    /// <summary>A widget's menu, or Cumba's own (from the tray icon or a right-click on the notch).</summary>
    private void ShowMenu(int x, int y, IReadOnlyList<MenuEntry>? entries)
    {
        var strings = model.Strings;
        menu.Show(x, y, entries ??
        [
            new(strings["win-settings-menu"], () =>
            {
                menu.KeepFocusAfterClose();
                Run(TrayCommand.Settings);
            }),
            MenuEntry.Separator,
            new(strings["Pause"], () => Run(TrayCommand.Pause), model.Settings.IsPaused),
            new(strings["Reset Panel"], () => Run(TrayCommand.ResetPanel)),
            MenuEntry.Separator,
            new(strings["Quit Cumba"], () => Run(TrayCommand.Quit)),
        ]);
    }

    private void ShowTray()
    {
        var paused = model.Settings.IsPaused;
        tray.Show(model.Look.TaskbarIsLight, paused, model.Strings[paused ? "Cumba (paused)" : "Cumba"]);
    }

    private void Run(TrayCommand command)
    {
        Log.Write($"command {command}");
        switch (command)
        {
            case TrayCommand.Settings:
                ShowSettings(null);
                break;
            case TrayCommand.Pause:
                model.Update(s => s with { IsPaused = !s.IsPaused }, ModelChange.Paused);
                break;
            case TrayCommand.ResetPanel:
                notch.ResetPanel();
                break;
            case TrayCommand.Quit:
                Quit();
                break;
        }
    }

    private void OnSystemChanged(uint message)
    {
        if (message == Native.WM_POWERBROADCAST)
        {
            // Back from sleep: end times that passed while asleep are due now.
            UiTimer.Resumed();
        }
        model.SetLook(SystemLook.Read());
        if (message != Native.WM_SYSCOLORCHANGE && message != Native.WM_THEMECHANGED)
        {
            notch.OnSystemChanged();
        }
    }

    private void ShowSettings(string? page)
    {
        if (settings is null)
        {
            settings = new SettingsWindow(model, Quit, () => notch.SayHello());
            settings.Closed += (_, _) =>
            {
                settings = null;
                model.SetPreview(PanelPreview.None);
            };
        }
        settings.Show(page);
    }

    private void Quit()
    {
        Log.Write($"quit");
        hub.Stop();
        keepAwake.TurnOff();
        model.Flush();
        tray.Dispose();
        menu.Close();
        settings?.Close();
        welcome?.Close();
        notch.Close();
        Application.Current.Exit();
    }
}
