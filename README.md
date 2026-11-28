# Cumba for Windows

The Windows version of [Cumba](https://github.com/LJASP-studio/Cumba), written from scratch in C# with WinUI 3. Early work: the notch window, the panel, tabs, themes, settings and five languages are in; media, indicators, agents and widgets come next. No telemetry.

## Build

Windows 11 and the .NET 10 SDK. No Visual Studio needed.

```
dotnet build src/Cumba/Cumba.csproj -c Release -p:Platform=ARM64 -r win-arm64
dotnet run --project tests/Cumba.Core.Tests
```

Use `x64` and `win-x64` on an Intel or AMD PC.

## License

MIT. The bundled Nunito font is under the SIL Open Font License 1.1 (`src/Cumba/Assets/Fonts/OFL.txt`).
