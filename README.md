<div align="center">
  <img src="src/RmxpPlus.App/Assets/logo.png" width="96" alt="">
  <h1>RMXP Plus</h1>
  <p>A free, fan-made rework of the RPG Maker XP editor. It opens your existing projects.</p>
  <p>
    <a href="https://github.com/Yusiki0/RMXP-Plus/releases/latest"><b>Download</b></a> ·
    <a href="CHANGELOG.md">Changelog</a> ·
    <a href="https://github.com/Yusiki0/RMXP-Plus/issues">Report a bug</a>
  </p>
</div>

![Map editor](docs/screenshot.png)

## Features

- **Maps**: smooth zoom and scrolling on maps up to 500 × 500, three layers, pencil, rectangle, ellipse, fill, selection and automatic autotiles.
- **Events**: readable command lists, a searchable command picker, and one form per command.
- **Database**: all thirteen tabs, including animations, troops and battle test. Tileset passages take one click per side.
- **Tools**: resource manager, Ruby script editor, sound test with the same tempo as RPG Maker XP, playtest and `.zip` export.
- **Comfort**: dark and light themes, in English, French and Spanish.

Projects are read and written natively (`Data/*.rxdata`, Ruby Marshal 4.8), with no conversion. Nothing is written to disk before **Ctrl+S**, and every replaced file is backed up as `.bak`. Unknown commands from third-party scripts are kept as they are.

## Install

Get the installer from the [latest release](https://github.com/Yusiki0/RMXP-Plus/releases/latest). It needs 64-bit Windows 10 or 11, and no administrator rights. The editor then tells you when a new version is out.

The installer isn't signed, so Windows may show a warning: click **More info**, then **Run anyway**.

RPG Maker XP isn't included. You need it to create new projects, for the RTP graphics and sounds, and for the RGSS library of games that use it.

## Shortcuts

| Key | Action |
|---|---|
| `F2` / `F3` / `F4` | Current layer and below / all layers / dim other layers |
| `F5` – `F8` | Layers 1, 2, 3 and events |
| `F9` / `F10` / `F11` / `F12` | Database / resources / scripts / playtest |
| `P` `R` `E` `F` `S` | Pencil, rectangle, ellipse, fill, select |
| Wheel / `Shift` + wheel | Scroll vertically / horizontally |
| `Ctrl` + wheel / `Ctrl` + `0` | Zoom / fit to window |
| Middle-click or `Space` + drag | Pan the view |
| Right-click on a layer | Pick a tile or an area |

## Build

With the .NET SDK 8 or later, on Windows:

```powershell
dotnet build RmxpPlus.sln -c Release
dotnet test tests/RmxpPlus.Tests
dotnet run --project src/RmxpPlus.App
```

| Folder | Content |
|---|---|
| `src/RmxpPlus.Core` | File formats and editing logic, no UI: Ruby Marshal, RGSS types, events, tiles, project saving |
| `src/RmxpPlus.App` | WPF application: map renderer, windows, themes, audio |
| `tests` | Unit tests of the core |
| `installer` | NSIS script and build script |

### Translations

French texts are written in the code (`L.T("…")`, `L.F($"…")`, or `{l:T '…'}` in XAML) and used as keys. Other languages are in `src/RmxpPlus.Core/Localization`, and a test reports any missing text. To add a language, create `<code>.json` there and add a line to `L.Languages`.

### Publish a release

1. Set `<Version>` in `src/RmxpPlus.App/RmxpPlus.App.csproj` and update `CHANGELOG.md`.
2. Build the installer, with [NSIS 3](https://nsis.sourceforge.io) installed:

   ```powershell
   powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
   ```
3. Publish it. The tag must be `v` followed by the version, and the file must keep its name:

   ```powershell
   gh release create v1.3.0 dist\RMXP-Plus-Setup-1.3.0.exe --title "RMXP Plus 1.3.0" --notes "What's new…"
   ```

The editor checks the downloaded installer against the SHA-256 hash given by GitHub before running it. Drafts and pre-releases are ignored.

## Known limits

- Export creates a `.zip`; the encrypted `.rgssad` archive is not supported.
- Animated autotiles are shown on their first frame in the editor.

## License

[MIT](LICENSE). The Outfit font is under the [OFL](src/RmxpPlus.App/Assets/Fonts/OFL.txt); NAudio and NVorbis are under the MIT license.

Fan project, not affiliated with Enterbrain. RPG Maker XP and its RTP are not included.
