# How the Windows version differs

Cumba for Windows follows the Mac app's spec (feature names, theme files, panel behavior). This page lists only what works differently on Windows, and why.

## The notch

- **Two windows.** The notch is drawn by a click-through window (fill, shadow, neon edge) with the interactive window right above it. The interactive window has a region the size of the shape, so clicks outside the shape reach the app below. One window can't do both: a window region also cuts off what is drawn, so the shadow and the glow would end at the shape's edge.
- **Soft shadow.** A composition `DropShadow` inside a layer turned the whole see-through layer black, so the shadow is a stack of thin bands with a Gaussian falloff (the Mac's black at 45 %, radius 18, 8 down).
- **All content.** WinUI treats a window's top 32 pixels as a title bar. The notch answers every hit test as content and skips the caption painting, so a press near the top edge never starts a window drag.
- **Never takes focus.** The notch windows don't activate on click. The tray menu has to be in front while it is open, and so does the notch while a tab's name is typed in the panel (the Mac's panel becomes key only for text input too). Closing the menu, or Enter, Esc, Done or closing the panel, gives the keyboard back to the app that had it.
- **Full screen.** "Hide in full screen apps" is on by default (off on the Mac): an always-on-top window over a borderless full-screen game can get in the way of how it draws.
- **Tabs slide with animation effects off.** On the Mac, Reduce Motion changes the tab at once. On Windows the pages slide in 0.4 s and the shape eases with them even when Windows' "Animation effects" is off: on a PC with it off, the change at once read as too abrupt, and the setting is often off for speed rather than by choice. Cumba doesn't turn the Windows setting on; it would change every app. A two-finger swipe stops at the next tab, so a touchpad's coasting after the fingers lift doesn't carry the pages across several tabs.

## Themes

- **Glass.** Windows has no Liquid Glass. The two glass materials are a flat see-through fill (82 %, the Mac's Reduce Transparency color); with Windows "Transparency effects" off they are opaque. A blurred backdrop (the desktop behind the window, `DWMWA_USE_HOSTBACKDROPBRUSH`, what acrylic is made of) was tried: the notch window then drew nothing at all, and the blur would have filled the window's rectangle, not the notch's moving shape. The flat fill stays.
- **Fonts.** Default is Segoe UI Variable; Rounded is Nunito, bundled with the app (SIL Open Font License); Monospaced is Cascadia Mono; Serif is Sitka Text.
- **High contrast.** The hairline turns into a clear outline and the palm trees are left out, as with the Mac's Increase Contrast.

## Settings

- The window looks like Windows 11 Settings: pages on the left, cards on the right, a search box.
- Pages in the Mac's groups: General, Appearance, Displays, Behavior, Indicators, Permissions; Widgets, with a page for each widget in the panel; Agents and Connections.
- Permissions lists Location and Camera, each live, with a button to Windows Settings. The Mac's Automation and Accessibility rows have no counterpart: nothing Cumba does on Windows asks for them.
- No in-app update check: the Store version will be updated by the Store, which doesn't allow apps to update themselves.
- Import and Export use the classic Open and Save dialogs. The newer pickers fail in an app running elevated, which is how every app runs while UAC is off.

## Media

- Players come from Windows' own media controls (the ones the volume flyout shows), sorted into the Mac's six kinds: Spotify, Music (Windows Media Player and Apple Music), YouTube and YouTube Music installed as apps from Chrome or Edge, browsers, and other apps. Settings > Media turns each kind on or off.
- Artwork, title and position come from Windows; nothing is fetched from the internet for media. Windows' media controls are open to every app, so there is no "read media from all apps" permission and no AppleScript fallback.

## Indicators

- Volume, brightness, a low battery and the microphone or camera in use show beside the notch, as on the Mac.
- Replace the system volume indicator (off by default, as on the Mac): Cumba takes the volume up, down and mute keys as hot keys (`RegisterHotKey`, no permission, never any other key), sets the volume itself in 2 % steps, and Windows shows no flyout. A headset's own buttons and Quick Settings still bring up Windows' flyout. When another app holds the keys, Cumba takes none.
- Brightness has no such switch: brightness keys go to the display driver, not to apps, so Windows' brightness flyout shows next to Cumba's indicator.
- Brightness follows the built-in display only (WMI); external monitors don't report it.

## Agents

- Claude Code and Codex run `Cumba.exe --hook claude` (or `codex`) for each event. In that mode Cumba opens no window: it reads the event, passes it to the running Cumba over a named pipe that only your user account can open, prints the answer and exits. When Cumba isn't running it exits at once, so the agent carries on as if there were no hook. There is no port and no token.
- Claude Code's hook runs Cumba.exe directly, without a shell, so it works with or without Git Bash. This needs Claude Code 2.1.139 or later (the first with `args` in command hooks); an older one runs the bare Cumba.exe, which then exits quietly instead of opening Settings. Codex's command line names the program without spaces (the short 8.3 path when needed), so it works in cmd and PowerShell alike.
- As on the Mac, the pipe is open only while Claude Code or Codex has Cumba's hooks. Settings > Agents shows its state (the Mac's socket line).
- Settings > Agents shows every change to `%USERPROFILE%\.claude\settings.json` or Codex's `hooks.json` before saving (only the changed lines, two lines around each), keeps a backup next to the file and removes only Cumba's entries. A file that is a symbolic link is written where the link points. A file with comments or trailing commas is left alone, as on the Mac. If the Cumba folder moves, the hooks point at the old copy; Settings > Agents opens on the next start and one click updates them. "Set up by hand" opens a short text next to Cumba.exe.
- Codex's files (hooks, session names, context and limits) are read from `%CODEX_HOME%` when it's set, otherwise from `%USERPROFILE%\.codex`.
- Open brings forward the window the session runs in: the console's own window, or the Windows Terminal window that holds it (found through the console the agent writes to, so the right one of several). In Windows Terminal it also selects the session's tab through UI Automation when exactly one tab's title holds the session's title. In VS Code, other editors and the Claude desktop app only the window comes forward.
- Context and limits, as on the Mac: Settings > Agents installs a status line bridge in Claude Code's settings after the same review. `statusLine.command` becomes `Cumba.exe --status-line --then <Base64 of the previous command>` (forward slashes, a path without spaces). It opens no window: it hands the input to Cumba over the pipe and runs the previous command with the same input in the shell that ran it (Git Bash, or PowerShell, which doesn't wait for a windowed program and has usually exited by then), passing its output through as it is. It always exits with 0. Remove puts the previous command back.

## Scripts

- Settings > Connections > Scripts, off by default, as on the Mac. The Mac's `POST /activity` on its socket is `Cumba.exe --activity` here, with the same fields as arguments (`--id`, `--title`, `--symbol`, `--progress`, `--duration`, `--remove`) or the Mac's JSON on its input. It reaches Cumba over the agents' pipe, which only programs running as you can open, and needs the scripts' own token (`--token` or `CUMBA_SCRIPT_TOKEN`). The token is kept in Windows' Credential Locker ("Cumba Scripts").
- The rules are the Mac's: an id of 1 to 40 letters, digits, dots, underscores or hyphens; the title cleaned and cut at 60 characters; progress from 0 to 1 shows a bar instead of the title; 1 to 3600 seconds, 10 by default. The exit code stands for the Mac's answer: 0 shown, renewed or removed (also when Cumba isn't running), 2 a bad request, 3 a wrong token, 4 scripts are off.
- Symbols are SF Symbol names, drawn with the closest Segoe Fluent icon for the common ones; any other is the terminal, as an unknown name is on the Mac.
- Copy Token and Copy Example Command keep the copy out of Windows' clipboard history and cloud sync and clear it after 60 seconds. The example is a PowerShell line. PowerShell doesn't wait for a windowed program, so a script that needs the exit code runs `Start-Process -Wait -PassThru` or calls it from a batch file.
- No YouTube extension: Windows' media controls already show YouTube from any browser.

## Widgets

- **To-dos** and **Notes** are Cumba's own, kept on this PC in `%LOCALAPPDATA%\Cumba` (`todos.json`, `notes.json`). On the Mac they show Apple Reminders and Apple Notes; their Windows counterparts can only be reached by signing in to a Microsoft account, and Cumba asks for no account. They work as the Mac's widgets do: Enter adds a to-do, a ticked one shows checked for a moment and leaves the list, a note's first line is its title. A right-click on a to-do or a note deletes it (the Mac opens Reminders or Notes for that). Ticked-off to-dos stay in the file for 30 days. A file Cumba can't read is set aside with `.damaged` and the time in its name, never written over.
- **Calendar** reads your calendar's secret ICS address (Outlook.com and Google Calendar both offer one) instead of the Mac's Calendar app: Windows' own calendar is open only to Store-packaged apps. It shows today's and tomorrow's events and a reminder beside the notch before a meeting, with Join for video call links (Teams, Zoom, Meet and others). The address is kept in Windows Credential Manager (as "Cumba Calendar"), not in `settings.json`.
- **Weather** uses Windows' location service, rounded to about 10 km, or a city you choose. The forecast comes from Open-Meteo as on the Mac; city search also uses Open-Meteo instead of Apple Maps.
- **Lyrics** is a Windows-only widget: synced lyrics from LRCLIB for the song the Media widget shows.
- **Tray** shares files through Windows' Share window instead of AirDrop. Windows' Share window takes no folders, so Share is hidden while a folder is in the tray. Only the files' locations are kept; nothing is copied. Files dragged onto the closed notch open the panel, as on the Mac (other drags don't), and only the tray takes them. WinUI turns drag and drop off in an app running elevated, which is every app while UAC is off.
- **Shortcuts** opens apps, files, folders, websites and Power Automate for desktop flows; Windows has no Shortcuts app. Where the Mac lists your shortcuts with switches, Settings lists the Start menu's apps (the system's Apps folder) with switches. A flow is added by pasting its run address (`ms-powerautomate:/console/flow/run?…`, in the flow's properties in Power Automate) and named after the flow. Power Automate asks before it runs a flow started from outside; that setting is yours, Cumba doesn't touch it. Flows can't be listed and don't report when they end, so the spinner turns only while one starts, and a button turns red only when its target is gone (or Power Automate isn't installed).
- **Clipboard History** hears every clipboard change from Windows instead of checking once a second, and skips what apps mark as private (password managers do). Each card shows the app it was copied from (a Store app's logo or the program's own icon, read on this PC) and how long ago, in the language's own words (Windows' ICU). Links and PNG pictures go back to the clipboard as they came. New screenshots come from the Screenshots folder; Windows has no "this is a screenshot" mark.
- **Keep Awake** asks Windows to keep the PC and the display awake with a power request named "Cumba Keep Awake" (`powercfg /requests` lists it); no power setting changes, and quitting Cumba ends it.
- **Teleprompter** hides the panel from screen sharing while the script is shown; Windows does this per window.
- **Mirror** uses Windows' camera access (Settings > Privacy & security > Camera). Its settings and the Permissions page show that access as Windows reports it, live.
- **Weather** draws its own multicolor symbols, colored as the Mac's (Windows' symbol fonts have one color).
- **Battery** shows the time left or to full from Windows' own estimate, which Windows reports for discharging; while charging, the time to full comes from the charging rate.
- No haptic feedback: Windows' haptics API needs Windows 11 24H2 and a haptic touchpad, and is marked experimental.
- Clocks, the camera, CPU and memory readings, and the weather and lyrics lookups run only while their tab is shown in the open panel.

## Tray icon

- The icon sits in the notification area and follows the taskbar's light or dark look; paused, it is dimmed.
- Its menu (Settings…, Pause, Reset Panel, Quit Cumba), also on a right-click on the notch, is a WinUI menu, so it looks like Windows 11's menus and follows light and dark mode (a dark Win32 menu would need undocumented calls). It opens in a transparent one-pixel window under the pointer, because a menu needs a window in front. Its fill is solid, the one Windows uses with transparency effects off: in its own window the in-app acrylic would show the desktop unblurred.

## Starting

- **First start,** as on the Mac: the notch opens and writes "hello" under itself, closes again after 4.3 seconds, and the welcome window comes up: how to open the panel (checked off once it opens), the right-click menu, Settings, starting with Windows. When Cumba runs from inside its zip, the window says to extract it first (the Mac's "Move to Applications"). Settings > General > Hello animation > Play writes it again.
- **The "hello"** is drawn by the compositor through a Direct2D path (`Interop/GeometrySource.cs`, documented `IGeometrySource2DInterop`), so no Win2D package is needed. Its glow is three wider, fainter strokes of the same colors instead of the Mac's blur, which would need a Win2D effect.
- **A second start** brings the running Cumba's Settings forward. If the first is still starting (the first start of an unpacked folder can be slow while Windows checks every file), Settings comes once it's up.
- **If Cumba can't start,** a message box says so and gives the log's path, and the process ends, so the next start isn't blocked by a copy without a window.

## Text

Every string comes from the Mac app's approved translations. The few that exist only on Windows (where the Mac's text names something Mac-only) were each approved in all five languages first; they're in `tools/windows-strings.json`. French strings use the typographic apostrophe even where the Mac's still has the straight one.

## Known issues

- A pointer placed on the closed notch by a program (`SetCursorPos`), without moving, doesn't open it until it moves: Windows sends no input for such a jump, to the notch or its child windows. A real mouse that lands on the notch in one move opens it (100 of 100 in the VM); the Faz 1 harness placed the cursor.
- Searching inside an open combo box through UI Automation keeps WinUI's UI thread busy until the app quits. Opening and picking with the mouse or keyboard is fine.
