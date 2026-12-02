# ProgramUpdateHelper

![Platform](https://img.shields.io/badge/Platform-Windows%2011-0078D4)
![Architecture](https://img.shields.io/badge/Architecture-x64-555555)
![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![UI](https://img.shields.io/badge/UI-WPF-512BD4)
![Language](https://img.shields.io/badge/Language-C%23-239120)

ProgramUpdateHelper is a graphical Windows desktop application for centrally updating installed software through Windows Package Manager (WinGet). Select available updates and install them sequentially without manually entering terminal commands.

## Download

[![Download latest release](https://img.shields.io/badge/Download-Windows%20x64-0078D4?style=for-the-badge&logo=windows)](https://github.com/Zupfel/ProgramUpdateHelper/releases/download/v1.0.0/ProgramUpdateHelper.zip)

**[Download ProgramUpdateHelper for Windows (x64)](https://github.com/Zupfel/ProgramUpdateHelper/releases/download/v1.0.0/ProgramUpdateHelper.zip)** · [All releases](https://github.com/Zupfel/ProgramUpdateHelper/releases)

1. Download the ZIP archive.
2. Extract the entire archive to a directory of your choice.
3. Launch `ProgramUpdateHelper.exe`.

The self-contained application includes the .NET runtime. A functional WinGet installation is still required.

## Features

- Detect available software updates through WinGet.
- Display application names, package IDs, installed and available versions, package sources, status and installation phases.
- Select individual packages or select and deselect all packages.
- Optionally include applications with unknown installed versions.
- Update selected applications sequentially.
- Optional silent installation where supported by the installer.
- Progress indicators for the current package and the overall update queue.
- Live log with status messages and error details.
- Report required restarts when indicated by the WinGet API.
- Dockable WPF workspace with dark, light, high-contrast and system themes.
- English and German interface, with system-language selection.
- Manual GitHub release check for ProgramUpdateHelper itself.
- Persist window settings locally.
- WinGet COM/WinRT integration with a direct CLI fallback that does not require PowerShell.

## System requirements

| Component | Requirement |
| --- | --- |
| Operating system | Windows 11, build 22000 or later, according to the project configuration |
| Architecture | x64 |
| Package management | Windows App Installer with a functional WinGet installation |
| Runtime | .NET 10 Desktop Runtime for framework-dependent deployments |
| Network | Internet access for online package sources and downloads |

Run the application without elevated privileges by default. Individual installers may require UAC confirmation.

## Usage

1. Launch ProgramUpdateHelper and allow the available updates to load.
2. Refresh the list if necessary.
3. Select the applications to update.
4. Optionally enable **Include unknown installed versions** or **Silent install**.
5. Click **Update selected**.
6. Monitor installation progress, status and the live log.

## Technical overview

ProgramUpdateHelper uses the Windows Package Manager API through COM/WinRT when COM activation succeeds. For supported COM activation failures, it falls back to executing `winget.exe` directly.

The CLI is launched without a shell or PowerShell. Its output is captured and processed to display available updates and evaluate installation results.

Detailed API progress events are not available in the same form in CLI mode. Silent installations and update detection depend on WinGet, package manifests and individual installers.

## Project structure

```text
ProgramUpdateHelper/
├── Assets/
│   └── Icons/
├── Models/
│   └── PackageUpdate.cs
├── Services/
│   ├── WinGetActivation.cs
│   ├── WinGetCliFallback.cs
│   ├── WinGetErrorResolver.cs
│   └── WinGetService.cs
├── Views/
│   ├── CustomDialogWindow.xaml
│   ├── CustomDialogWindow.xaml.cs
│   ├── MainWindow.xaml
│   └── MainWindow.xaml.cs
├── App.xaml
├── App.xaml.cs
├── ProgramUpdateHelper.csproj
└── ProgramUpdateHelper.slnx
```

| Component | Responsibility |
| --- | --- |
| PackageUpdate | Package information, selection and observable status changes |
| WinGetActivation | Native COM activation and COM resource management |
| WinGetService | Package discovery, upgrades and backend selection |
| WinGetCliFallback | Direct execution and processing of WinGet CLI output |
| MainWindow | User interface, update queue, progress and settings |
| CustomDialogWindow | Custom notifications and dialog windows |

## Technologies and dependencies

- C# and .NET 10
- Windows Presentation Foundation (WPF) and XAML
- Windows SDK target version 10.0.26100.0
- [Microsoft.WindowsPackageManager.ComInterop](https://www.nuget.org/packages/Microsoft.WindowsPackageManager.ComInterop/1.29.380), version 1.29.380
- Windows Package Manager (WinGet)

## Local application data

```text
%LOCALAPPDATA%\ProgramUpdateHelper\
├── settings.json
├── layout.xml
├── LogArchives\
└── Logs\
```

The JSON file stores window settings. The Logs directory contains package-ID log files. Before each update queue, existing logs are archived in LogArchives as dated ZIP files; the newest ten archives are retained.

## Troubleshooting

If updates cannot be loaded, verify the WinGet installation in a terminal:

```powershell
winget --version
winget upgrade
```

If WinGet is unavailable, install or repair Windows App Installer. For failed updates, check the live log and any available installer logs.

## Reporting issues

Report bugs and suggestions through [GitHub Issues](https://github.com/Zupfel/ProgramUpdateHelper/issues). Include the Windows version, WinGet version, affected package ID and relevant log excerpts with personal information removed.

## Resources

- [Windows Package Manager](https://github.com/microsoft/winget-cli)
- [WinGet documentation](https://learn.microsoft.com/windows/package-manager/)
- [WPF documentation](https://learn.microsoft.com/dotnet/desktop/wpf/)

## License

This repository currently does not contain a separate license file.

The included icons may be subject to separate terms. Verify the origin and licensing of individual graphics before redistribution.


### Vektor-Icons

Alle 21 bisherigen PNG-Symbole wurden als SVG-Pfade nachgezeichnet. `SvgIcon` lädt die eingebetteten SVG-Dateien als native WPF-`DrawingImage`-Objekte ohne Rasterisierung oder zusätzliche NuGet-Abhängigkeit. Unterstützt wird das projektinterne SVG-Format (ViewBox 0 0 100 100, gefüllte Pfade mit Even-Odd-Füllregel). Hover und Tastaturfokus färben interaktive Symbole semantisch; deaktivierte Steuerelemente bleiben ohne Hervorhebung. `app.ico` bleibt für Windows-EXE und Fenstersymbol erhalten. Die bisherigen PNG-Dateien können aus `Assets/Icons` entfernt werden; sie werden nicht mehr eingebettet.


## Workspace and appearance

The four existing panels (Packages, Options, Progress and Live log) are hosted by AvalonDock. Drag dock headers to rearrange, tab or float panels; use the Docks menu to hide/show, lock/unlock or reset them. The pin button locks an individual dock. Closing a dock hides it without destroying its live content. The layout is saved to `%LOCALAPPDATA%\ProgramUpdateHelper\layout.xml` when the main window closes; invalid or incomplete saved layouts fall back to the default arrangement. Dock locks, theme and language are stored in the existing `settings.json` file.

The visual resources are stored in `Assets/Design/` and `Assets/Design/Themes/`. Both main window and dialog styles are separate resource dictionaries. The application uses the existing dark palette as the default. Themes are switched at runtime, and SVG foreground and hover brushes are defined in the theme dictionaries. System mode follows Windows appearance; high contrast uses Windows system colors. The user interface has English and German resource dictionaries in `Assets/Localization/`. Raw WinGet messages, live log entries and some existing technical dialogs retain their original wording.

The docking stack intentionally matches the reference project: `Dirkster.AvalonDock` 4.72.1, `AvalonDock.Themes.WPFUI` 1.0.8 and `WPF-UI` 4.2.0. The existing WinGet integration is unchanged. The four dock contents remain in `MainWindow.xaml` to preserve its event handlers and named controls.

### Application release check

Miscellaneous > Check for updates queries `https://api.github.com/repos/Zupfel/ProgramUpdateHelper/releases/latest`. This endpoint returns the latest stable published release, not drafts or prereleases. Numeric tags such as `v1.2.3` are compared with the running assembly version. Set `<Version>` in `ProgramUpdateHelper.csproj` to the actual release version before publishing. The initial value remains 1.0.0. On request, the user can open the release page in the browser. No automatic download, extraction, execution or self-update is performed. Network errors, rate limits and unsupported version tags are reported. The same menu opens the existing log folder in Explorer.

### Windows verification checklist

1. Restore NuGet packages and build the solution using `dotnet build` on Windows with .NET 10 SDK.
2. Launch; confirm package discovery, selection and refresh still work.
3. Drag each dock, float it, tab it, hide and reopen it. Verify single/all dock locks and reset.
4. Restart and confirm layout, locks, theme and language persist. Test malformed layout XML and verify default recovery.
5. Switch all four design options and both languages; verify dialog and icon colors, and Windows system-theme changes.
6. Run a package update and confirm progress, live log and persistent package logs remain functional after moving the docks.
7. Open the log folder and check GitHub releases with online and offline connections.

The changes were checked for XML well-formedness and event references; Windows runtime/build validation is still required.
