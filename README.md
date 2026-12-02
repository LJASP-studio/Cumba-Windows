# Cumba for Windows

The Windows version of [Cumba](https://github.com/LJASP-studio/Cumba): a notch at the top of the screen that opens into a panel of widgets. Written from scratch in C# with WinUI 3. No telemetry.

- **Media** from any player Windows knows about (Spotify, browsers, other apps), with artwork and controls, and beside the notch while it plays.
- **Indicators** beside the notch: volume, brightness, a low battery, the microphone or camera in use. The volume indicator can replace Windows' own.
- **Agents:** Claude Code and Codex sessions in the notch; answer their permission requests, questions and plans there.
- **Widgets** in tabs: timer, Pomodoro, calendar, weather, lyrics, to-dos, notes, clipboard history, a tray for files, shortcuts (apps, files, sites and Power Automate flows), mirror, teleprompter, battery, keep awake and system load.
- **Nine themes** and five languages (English, Turkish, Spanish for Spain and Latin America, French).

How the Windows version differs from the Mac's: [docs/WINDOWS.md](docs/WINDOWS.md).

## Privacy

Nothing leaves your PC unless you add a widget that needs the internet:

- **Weather** sends your location, rounded to about 10 km, and the temperature unit to `api.open-meteo.com`, at most every 15 minutes while the widget is on screen. To name your location, Cumba finds the nearest town in a list from GeoNames that comes with it, on your PC, and sends only that place's number and the interface language to `geocoding-api.open-meteo.com`, again only when the rounded location changes. City search sends the name you type and the interface language to the same host.
- **Calendar** reads the ICS address you paste (your calendar's own host) when Cumba starts and at most every 15 minutes while the widget is on screen. The address is kept in Windows Credential Manager.
- **Lyrics** sends the song's title, artist, album and length to `lrclib.net`, once per song while the widget is on screen.

These requests carry the user agent `Cumba/<version> (+https://cumbanotch.com)` and nothing else that identifies you.

Shortcuts never goes online itself: a website opens in your browser, and a Power Automate flow is handed to Power Automate, which runs it. Clipboard History's app icons and "5 min. ago" times are read on your PC.

Cumba reads these local files only to show your agents: `%USERPROFILE%\.claude` (settings, to install the hooks; session transcripts, for titles) and `%USERPROFILE%\.codex` (hooks, session files). Agent events stay in memory.

To-dos and notes stay on your PC, in `%LOCALAPPDATA%\Cumba` (`todos.json` and `notes.json`). No account, nothing online.

## Uninstall

Quit Cumba after removing what it set up elsewhere: the hooks (Settings > Agents), the calendar address (Settings > Calendar) and Launch at login (Settings > General). Then delete the Cumba folder and `%LOCALAPPDATA%\Cumba`. That second folder holds your settings and also your to-dos and notes: copy `todos.json` and `notes.json` first if you want to keep them. Step by step: `OKU.txt` in the zip.

## Build

Windows 11 and the .NET 10 SDK. No Visual Studio needed.

```
dotnet build src/Cumba/Cumba.csproj -c Release -p:Platform=ARM64 -r win-arm64
dotnet run --project tests/Cumba.Core.Tests
```

Use `x64` and `win-x64` on an Intel or AMD PC.

## License

MIT. The bundled Nunito font is under the SIL Open Font License 1.1 (`src/Cumba/Assets/Fonts/OFL.txt`). The bundled place list (`src/Cumba/Assets/Places.tsv.gz`, made by `tools/make-places.py`) is from [GeoNames](https://www.geonames.org/), under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).
