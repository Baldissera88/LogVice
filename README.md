<p align="center">
  <img src="docs/images/logo.png" alt="LogVice logo" width="112">
</p>

<h1 align="center">LogVice</h1>

<p align="center">
  A fast CMTrace-style log viewer for ConfigMgr, Intune, Windows and JSON logs, and Windows event logs.
</p>

<p align="center">
  <img alt="Version 4.0.0" src="https://img.shields.io/badge/version-4.0.0-005fb8">
  <a href="../../actions/workflows/build.yml"><img alt="Build" src="../../actions/workflows/build.yml/badge.svg"></a>
  <img alt="Windows 10, 11 and Server 2016 or later" src="https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server%202016%2B-0078d4">
  <img alt=".NET Framework 4.8 included in Windows" src="https://img.shields.io/badge/.NET%20Framework-4.8%20(in%20Windows)-512bd4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-0f7b0f">
  <a href="LICENSE"><img alt="Vice Tools License" src="https://img.shields.io/badge/license-Vice%20Tools%20License-6b4fbb"></a>
</p>


![LogVice with a failed install selected: what went wrong, the most likely cause, what to check, and the log lines](docs/images/main-vice.png)

LogVice is a log viewer for endpoint admins. It opens ConfigMgr and Intune logs the way CMTrace does, and also Windows logs, event logs and JSON Lines logs. It is one small exe that reads your logs without changing them, and it is free to use.

- **The answer first.** A card says what went wrong, the most likely cause and what to check. The log lines come second.
- **Rules built into LogVice.** All diagnosis runs on your PC, the logs are only read, and nothing is sent anywhere.
- **Related logs.** When an install failed, LogVice finds the installer's own log next to the one you have and names the cause.
- **One search box.** Ctrl+K finds text, filters rows, looks up a code and runs any command.
- **Still a fast viewer.** Big logs open in the background, several logs merge by time, and Live follows them.

## What you can do

- **Read big logs fast.** Files open in the background, several logs merge into one timeline, and Live follows them as they are written.
- **See where it went wrong.** Errors are red and warnings yellow. The [error timeline](docs/GUIDE.md#error-timeline) shows when they happened: click a bar to jump there, drag to show only that time.
- **Understand error codes.** A code such as `1603` or `0x87D00324` is a link, and the detail pane says what it means and what to try.
- **[Compare two logs](docs/GUIDE.md#compare-two-logs).** Put a log from a PC where it works next to one where it fails, and see only what is different.
- **[Collect logs](docs/GUIDE.md#collect-logs) for a case.** One zip with the ConfigMgr, Intune, Windows Update, CBS, setup, task sequence and event logs of this PC or another one.
- **[Follow an item](docs/GUIDE.md#follow-an-item).** Pick an app, update or package and see every client log line about it in one timeline.
- **[Problems and diagnosis](docs/GUIDE.md#problems-and-diagnosis).** The answer comes first: a card says what failed, the most likely cause with the line that shows it, and what to check, and a list of problems sits next to the lines. **Show the lines** goes to the rows behind a problem. Rules built into LogVice, nothing is sent anywhere.
- **[Look for related logs](docs/GUIDE.md#look-for-related-logs).** When an install failed, LogVice reads the installer's own log on this PC, such as an MSI log, to name the cause. Read-only, local only, and an administrator can turn it off.
- **[One search box](docs/GUIDE.md#search).** Ctrl+K finds text in the logs, filters, looks up an error code, and runs any command, view, recent log or setting.
- **[Saved views](docs/GUIDE.md#saved-views).** Open the logs and filter for a task with one click. Five views are built in, and you can save and share your own.
- **[Names for Intune IDs](docs/GUIDE.md#names-for-intune-ids).** The name of the app, script, policy or group next to its ID, with an optional read-only sign-in.
- **[Watch window](docs/GUIDE.md#watch-window).** A small window on top that follows the logs, with a notification for a new error.
- **Mark and hand on.** [Bookmarks and notes](docs/GUIDE.md#bookmarks-and-notes), [Copy for ticket](docs/GUIDE.md#copy-for-ticket), and [Export](docs/GUIDE.md#export) to CSV or an HTML report.
- **Pick up where you left off.** [Saved sessions](docs/GUIDE.md#saved-sessions-and-back-and-forward) keep the logs, filters, bookmarks and notes, and Back and Forward step through what you had open.
- **[Updates in one window](docs/GUIDE.md#updates).** LogVice shows each step of an update itself, and says what went wrong if it fails.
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
    <td><img src="docs/images/problem-download-vice.png" alt="The card for a failed download that led to a failed install, with the list of problems"></td>
    <td><img src="docs/images/watch-vice.png" alt="The Watch window with counts, the last hour and the newest rows"></td>
  </tr>
  <tr>
    <td align="center">Problems and diagnosis</td>
    <td align="center">Watch window</td>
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

## The window

LogVice 4.0 has one window and puts the answer first, the lines second. The classic layout and the 3.0 sidebar layout are gone.

![A task sequence that failed at a step, with the last lines of the step](docs/images/problem-ts-vice.png)

- A **top bar** with the LogVice mark, the open logs as one pill ("9 logs · CONTOSO-LT0417"), one search box (Ctrl+K), Live, Watch and a **...** menu with everything else.
- A **card** that says what failed, the most likely cause and what to check, with **Show the lines** and **Copy for ticket**.
- A **list of problems** at the left, and the lines at the right with the tabs **This problem**, **Errors** and **All**. Under the selected line, LogVice explains it in plain words.
- **Healthy logs** get a calm one-line card. Logs LogVice has no rules for say so, and show the lines.

The start page has three big actions: Open logs, Browse this PC and Look around, and your recent logs. Turn the card and the problem list off under Settings > Log list > **Show problems and the diagnosis**, or start with `--layout classic` for one run. An administrator can fix this with the policy `Layout` (existing policies keep working). See the [guide](docs/GUIDE.md#the-window).

## What's new in 4.0

- One window that answers first: a card with what went wrong, the most likely cause and what to check, a list of problems, and the lines.
- One search box (Ctrl+K) and a **...** menu replace the header buttons, the filter row, the stat tiles, the sidebar layout and the command palette.
- Look for related logs, a new start page, and Layout policy values `Classic` (lines only) and `New` (diagnosis always on).

The full list is in the [changelog](CHANGELOG.md) and the [guide](docs/GUIDE.md#whats-new-in-40).

## Quick start

1. **Open or drop a log.** Press Ctrl+O, or drop one or more files on the window. Several files are merged by time. No log at hand? Choose **Look around** on the start page for made-up logs.
2. **Read the colours and counts.** Red rows are errors and yellow rows are warnings. The tabs under the card count the errors and all rows. The wavy-line button above the lines turns on the error timeline.
3. **Search.** Ctrl+K opens the search: type text to find it, Ctrl+Enter filters the rows to it, `comp:AppEnforce` and `thread:5096` limit the rows, and a code such as `1603` offers **Look up**. F3 goes to the next match and F8 to the next error.
4. **Look up an error.** Select a row. A code in the message is a link, and the detail pane says what it means. Ctrl+L looks up any code.
5. **Read the card.** It says what failed, the most likely cause and what to check next. Select a problem in the list at the left, or **Show the lines** to see its rows. **...** > **Views** opens the logs and filter for a task, and Ctrl+Shift+W opens the Watch window.
6. **Mark what matters.** Ctrl+F2 bookmarks the selected rows, and Ctrl+Shift+M adds a note.
7. **Hand it on.** Ctrl+Shift+C copies the selected rows as plain text for a ticket. **...** > **Save and export** has the session, the CSV and the HTML report. **...** > **Tools** has Collect logs for the zip and Compare two logs for two runs.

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
| Uninstall command | `msiexec /x {93A761AD-E4CD-4A2F-8A52-DA8255DE0FBD} /qn` |
| Detection | MSI product code `{93A761AD-E4CD-4A2F-8A52-DA8255DE0FBD}` (version 4.0.0) |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (the same for every version) |

Each new version has a new product code, listed in the [changelog](CHANGELOG.md) and in the release notes. More in [Deploy with Intune or ConfigMgr](docs/GUIDE.md#deploy-with-intune-or-configmgr).

Right after the window is shown, and then every 6 hours while it is open, LogVice asks GitHub for its latest release. The chip after the title of the start page shows the installed version with a dot for the answer, and a slim bar offers **Update** when a newer one is out; the status bar says so too, with **Install**. LogVice downloads the file, checks it against the release's checksums and installs it in one window that shows each step, and opens again with your logs. If an update fails, the window says why and has **Retry**. See [Updates](docs/GUIDE.md#updates). Policy values, set with the administrative template in [`policy/`](policy), turn features off for everyone or set the sign-in app:

| Key | Value | Type | Data | Turns off |
|---|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUpdateCheck` | DWORD | `1` | The daily update check and the update note |
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUsageData` | DWORD | `1` | Anonymous usage data, and the question about it |
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableGraphSignIn` | DWORD | `1` | The optional sign-in for [names of Intune IDs](docs/GUIDE.md#names-for-intune-ids) |
| `HKLM\SOFTWARE\Policies\LogVice` | `GraphClientId` | String | A client ID | Not a switch: the app registration the sign-in uses, instead of the default |
| `HKLM\SOFTWARE\Policies\LogVice` | `Layout` | String | `Classic` or `New` | Not a switch: `Classic` (or `Lines`) shows the lines only, `New` (or `Answer`) always shows the problems and the diagnosis, and the setting is fixed. Policies from 3.x keep working |
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableRelatedLogs` | DWORD | `1` | The search for related logs, such as the MSI log of a failed install. The ADMX and ADML files are revision 1.2 |

## Privacy

LogVice reads your logs on your computer. Files are opened read-only with full sharing, so clients keep writing and rolling them. LogVice writes nothing else, except its settings in `HKEY_CURRENT_USER\Software\LogVice`, the names of Intune IDs if you use that feature, a temporary copy of an ETL file while it is read, the files of an update you choose to install, and the files you save, such as sessions, exports and collected zips.

- **Diagnosis and related logs.** The diagnosis is rules built into LogVice and runs on this PC. The search for related logs, such as the MSI log of a failed install, is local and read-only: it looks in folders on this PC, only reads the files it finds, and sends nothing anywhere. Turn it off under Settings > Reading, or with `DisableRelatedLogs`.
- **Updates.** Right after the window is shown and then every 6 hours while it is open, LogVice asks `api.github.com` for the latest release of this repository. Turn it off under Settings > Updates, or with `DisableUpdateCheck`.
- **Anonymous usage data.** Off until you turn it on. Then, once a day, LogVice sends the version, the Windows build, which features you used and how often, the log formats you opened, and the type of a crash, with a random install ID. Never paths, file names, log text, or computer, user or domain names. Settings > Data and privacy shows the exact text before anything is sent. Turn it off there, or for everyone with `DisableUsageData`. The [guide](docs/GUIDE.md#privacy) lists everything.
- **Names for Intune IDs.** Optional. Only if you sign in under Settings > Intune names, LogVice asks Microsoft Graph for the names of the IDs in your logs, read only, and sends only the IDs, never log text. The names are saved on this PC for 7 days. Turn it off for everyone with `DisableGraphSignIn`. The [guide](docs/GUIDE.md#names-for-intune-ids) lists the permissions.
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
| `src/Findings.cs`, `src/Views.cs`, `src/Watch.cs` | The findings rules, saved views and the Watch rules, with `Ui.Findings.cs`, `Ui.Views.cs` and `Ui.Watch.cs` for their windows |
| `src/Graph*.cs`, `src/IntuneNames.cs` | The optional sign-in to Microsoft Graph and the names of Intune IDs |
| `src/Palettes.cs`, `src/Ui.*.cs` | The themes, the window, header, start page, log list, Settings and dialogs |
| `src/SearchModel.cs`, `src/CommandSearch.cs`, `src/Ui.Search.cs` | The search box: ranking, the choices and the drop-down |
| `src/Ui.Update.cs`, `src/Ui.Updater.cs`, `src/Ui.Notes.cs` | The update window and the release notes |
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

LogVice is free to use, also at work and for customers, under the [Vice Tools License](LICENSE). The source code is public so you can see what LogVice does, but it may not be copied, changed or shared without permission. Versions up to 2.1.0 keep the license they were released with.

For other uses or questions, write to [dbal.itx@gmail.com](mailto:dbal.itx@gmail.com).

## Author

Developed by **Daniel L. Baldissera**.
