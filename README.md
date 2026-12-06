<p align="center">
  <img src="docs/images/logo.png" alt="LogVice logo" width="112">
</p>

<h1 align="center">LogVice</h1>

<p align="center">
  A fast CMTrace-style log viewer for ConfigMgr, Intune, Windows and JSON logs, and Windows event logs.
</p>

<p align="center">
  <img alt="Version 2.1.0" src="https://img.shields.io/badge/version-2.1.0-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.8 included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.8%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>


![LogVice showing demo logs of a made-up laptop, merged by time](docs/images/main-vice.png)

LogVice is a log viewer for endpoint admins. It opens ConfigMgr and Intune logs the way CMTrace does, and also Windows logs, event logs and JSON Lines logs. It is one small exe that reads your logs without changing them, and it is free to use.

## What you can do

- **Read big logs fast.** Files open in the background, several logs merge into one timeline, and Live follows them as they are written.
- **See where it went wrong.** Errors are red and warnings yellow. The [error timeline](docs/GUIDE.md#error-timeline) shows when they happened: click a bar to jump there, drag to show only that time.
- **Understand error codes.** A code such as `1603` or `0x87D00324` is a link, and the detail pane says what it means and what to try.
- **[Compare two logs](docs/GUIDE.md#compare-two-logs).** Put a log from a PC where it works next to one where it fails, and see only what is different.
- **[Collect logs](docs/GUIDE.md#collect-logs) for a case.** One zip with the ConfigMgr, Intune, Windows Update, CBS, setup, task sequence and event logs of this PC or another one.
- **[Follow an item](docs/GUIDE.md#follow-an-item).** Pick an app, update or package and see every client log line about it in one timeline.
- **Mark and hand on.** [Bookmarks and notes](docs/GUIDE.md#bookmarks-and-notes), [Copy for ticket](docs/GUIDE.md#copy-for-ticket), and [Export](docs/GUIDE.md#export) to CSV or an HTML report.
- **Pick up where you left off.** [Saved sessions](docs/GUIDE.md#saved-sessions-and-back-and-forward) keep the logs, filters, bookmarks and notes, and Back and Forward step through what you had open.
- **Six themes**: Light, Dark, Vice, Terminal, Amber and Synthwave.

<table>
  <tr>
    <td><img src="docs/images/compare-vice.png" alt="Two logs compared: rows only in the log that works, only in the log that fails, and in both"></td>
    <td><img src="docs/images/timeline-vice.png" alt="The error timeline above the log list, with a time range chosen"></td>
  </tr>
  <tr>
    <td align="center">Compare two logs</td>
    <td align="center">Error timeline</td>
  </tr>
  <tr>
    <td><img src="docs/images/main-light.png" alt="LogVice in the Light theme"></td>
    <td><img src="docs/images/main-terminal.png" alt="LogVice in the Terminal theme"></td>
  </tr>
  <tr>
    <td align="center">Light</td>
    <td align="center">Terminal</td>
  </tr>
</table>

LogVice is a companion to [TrackVice](https://github.com/Baldissera88/TrackVice) and [PolicyVice](https://github.com/Baldissera88/PolicyVice). It was called Trace Lens up to version 1.3.2. The MSI upgrades an installed Trace Lens, and your settings come along.

**Full guide:** [docs/GUIDE.md](docs/GUIDE.md) explains every part of LogVice, one task at a time.

## Quick start

1. **Open or drop a log.** Press Ctrl+O, or drop one or more files on the window. Several files are merged by time. No log at hand? Select **Start** and then **Look around** for made-up logs.
2. **Read the colours and counts.** Red rows are errors and yellow rows are warnings. The boxes at the top count entries, errors, warnings and information. Select one to show or hide those rows. The strip under them is the error timeline.
3. **Find and filter.** Ctrl+F finds text, F3 goes to the next match and F8 to the next error. Type in the filter box to show only rows that contain the text.
4. **Look up an error.** Select a row. A code in the message is a link, and the detail pane says what it means. Ctrl+L looks up any code.
5. **Mark what matters.** Ctrl+F2 bookmarks the selected rows, and Ctrl+Shift+M adds a note.
6. **Hand it on.** Ctrl+Shift+C copies the selected rows as plain text for a ticket. **Save** has the session, the CSV and the HTML report. **Open > Collect logs** makes the zip, and **Open > Compare two logs** compares two runs.

## Download and install

Get the latest version from [Releases](../../releases). Pick the package that suits you:

| Package | Use it when |
|---|---|
| `LogVice.msi` | You deploy to many devices with Intune or ConfigMgr. Installs per machine, adds a Start menu shortcut and *Open with* for `.log`, `.lo_`, `.etl` and `.evtx`, with an icon of its own for those files. It also makes `.logvice` session files open with LogVice |
| `LogVice.exe` | You want a portable tool on a USB stick, a share or a jump server. No install needed |
| `SHA256SUMS.txt` | Checksums of the exe and MSI, to check a download |

With winget, once the package is in the winget repository: `winget install DanielBaldissera.LogVice`.

The files are not code signed, so SmartScreen warns on the first start. Select **More info** and **Run anyway**.

Every release is built by [GitHub Actions](../../actions/workflows/build.yml) from the source in this repository, not on a private PC. Check that a file you downloaded is exactly what GitHub built:

```powershell
Get-FileHash .\LogVice.msi -Algorithm SHA256     # compare with SHA256SUMS.txt
gh attestation verify .\LogVice.msi -R Baldissera88/LogVice
```

## What it reads

| Kind of log | Examples |
|---|---|
| CMTrace and SMS trace | ConfigMgr client and site server logs (`AppEnforce.log`, `CAS.log`, `smsts.log`), Intune Management Extension logs (`IntuneManagementExtension.log`, `AppWorkload.log`) |
| Windows servicing | CBS, DISM and Panther logs |
| Windows Update ETL | `WindowsUpdate.*.etl` traces |
| Windows event logs | Live channels (Application, System, Security, Intune MDM, Entra, Autopilot, Windows Update) on this computer or another one, and `.evtx` files |
| JSON Lines | One JSON object per line (`.jsonl`, `.ndjson`), or an array of objects (`.json`) |
| Plain text | Any text log with timestamps. UTF-8, UTF-16 and ANSI are detected |

**Browse logs** finds the usual folders for you, on this computer or another one. The [guide](docs/GUIDE.md#browse-logs) has the full list.

## Requirements

- Windows 10, Windows 11 or Windows Server 2016 or later
- .NET Framework 4.8 or 4.8.1, which is part of every supported Windows version and supported for as long as Windows is. Nothing extra to install
- Windows Server 2016 with its built-in .NET Framework 4.6.2 also works

LogVice is compiled against the .NET Framework 4.5 API so the same exe runs on every .NET Framework 4.x a machine has. It does not need, or install, the retired 4.5 runtime.

## Deploy, updates and policies

| Setting | Value |
|---|---|
| Install command | `msiexec /i LogVice.msi /qn` |
| Uninstall command | `msiexec /x {2C868B46-2894-45E7-8AF2-E4E7F2479A98} /qn` |
| Detection | MSI product code `{2C868B46-2894-45E7-8AF2-E4E7F2479A98}` (version 2.1.0) |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (the same for every version) |

Each new version has a new product code, listed in the [changelog](CHANGELOG.md) and in the release notes. More in [Deploy with Intune or ConfigMgr](docs/GUIDE.md#deploy-with-intune-or-configmgr).

Once a day at start, LogVice asks GitHub for its latest release. When it is newer, the status bar says so with **Install**. LogVice downloads the file, checks it against the release's checksums and installs it. Two policy values, set with the administrative template in [`policy/`](policy), turn features off for everyone:

| Key | Value | Type | Data | Turns off |
|---|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUpdateCheck` | DWORD | `1` | The daily update check and the update note |
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUsageData` | DWORD | `1` | Anonymous usage data, and the question about it |

## Privacy

LogVice reads your logs on your computer. Files are opened read-only with full sharing, so clients keep writing and rolling them. LogVice writes nothing else, except its settings in `HKEY_CURRENT_USER\Software\LogVice`, a temporary copy of an ETL file while it is read, the files of an update you choose to install, and the files you save, such as sessions, exports and collected zips.

- **Updates.** At most once a day LogVice asks `api.github.com` for the latest release of this repository. Turn it off under Settings > Updates, or with `DisableUpdateCheck`.
- **Anonymous usage data.** Off until you turn it on. Then, once a day, LogVice sends the version, the Windows build, which features you used and how often, the log formats you opened, and the type of a crash, with a random install ID. Never paths, file names, log text, or computer, user or domain names. Settings > Data and privacy shows the exact text before anything is sent. Turn it off there, or for everyone with `DisableUsageData`. The [guide](docs/GUIDE.md#privacy) lists everything.
- **Report a problem** and **Suggest a feature** show exactly what goes along before anything leaves, and you send it yourself.

## Building

LogVice is plain C# 5 and Windows Forms, with no NuGet packages.

```powershell
.\build.ps1          # on Windows: LogVice.exe
.\build.ps1 -Msi     # also LogVice.msi, needs WiX Toolset 3
```

```sh
./build.sh           # on Linux or macOS with Mono: LogVice.exe
./package.sh         # LogVice.exe and LogVice.msi, needs msitools
./tests/run.sh       # the tests
```

The tests parse a set of small synthetic logs and compare the result with `tests/expected.txt`. After an intended change, refresh the file with `./tests/run.sh --update`. [docs/RELEASE.md](docs/RELEASE.md) describes how a release is made, and the [roadmap](ROADMAP.md) what comes next.

| Path | Contents |
|---|---|
| `src/Core.cs` | Log store, parsers for each format, loader and error code tables |
| `src/Logs.*.cs` | Readers for ETL, event logs and JSON Lines, log discovery and Follow an item |
| `src/Net.*.cs` | Connect as (SMB session) and the update check |
| `src/Session.cs`, `src/Ticket.cs`, `src/Bookmarks.cs` | Sessions with Back and Forward, Copy for ticket, bookmarks and notes |
| `src/Compare.cs`, `src/Collect.cs`, `src/Export.cs`, `src/Timeline.cs`, `src/Telemetry.cs` | Compare two logs, Collect logs, Export, the error timeline and usage data |
| `src/Palettes.cs`, `src/Ui.*.cs` | The themes, the window, header, start page, log list, Settings and dialogs |
| `src/Demo.cs` | The made-up logs of Look around and `--demo` |
| `LogVice.wxs` | WiX source for the MSI |
| `tests/` | Synthetic sample logs and the test runner used by the build |
| `policy/` | Administrative template (ADMX) for Intune and Group Policy |
| `winget/` | Script that writes the winget manifests for a release |
| `art/` | Vector sources for `LogVice.ico` and `LogFile.ico`, and the script that renders them |
| `bump.sh`, `bump.ps1` | Set a new version, see [docs/RELEASE.md](docs/RELEASE.md) |

## Changelog

See [CHANGELOG.md](CHANGELOG.md) for every version.

## Contributing

Bug reports, log samples that do not parse well, and ideas are welcome in [Issues](../../issues). Remove computer names, user names and other private data from logs before you attach them. Code changes are not taken as pull requests; describe the change in an issue instead.

## License

LogVice is free to use, also at work and for customers, under the [Vice Tools License](LICENSE). The source code is public so you can see what LogVice does, but it may not be copied, changed or shared without permission. Versions up to 2.1.0 keep the MIT license they were released with.

For other uses or questions, write to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Author

Developed by **Daniel L. Baldissera**.
