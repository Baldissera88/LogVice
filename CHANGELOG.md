# Changelog

All versions of LogVice, newest first. LogVice was called Trace Lens up to version 1.3.2.

### At a glance

| Version | Highlights | Upgrade |
|---|---|---|
| **3.6.0** (latest) | Check this PC: one click opens this PC's logs from the last 7 days and says what went wrong. What happened catches Intune app failures it missed and no longer blames what later worked, big CBS logs open faster, and Live notices a log that was replaced or deleted | Run the MSI, or select Install in the status bar or on the bar when LogVice says a new version is out. It replaces Trace Lens and any earlier version |
| 3.5.0 | What happened is more careful with Windows updates and Setup: a KB is failed only when a line says so, the advice fits the log, years and old failures are marked, every row can be shown, and the date and log file columns fit | |
| 3.4.1 | What happened reads better for logs that repeat the same codes: a time column that fits, the log's own words for a code, and repeated codes in one row | |
| 3.4.0 | What happened is better at telling what went wrong: the cause of a failed MSI install, a download that failed before the install, the detection rule, the step of a task sequence, and what the Windows event logs say | |
| 3.3.1 | The update waits for another installation to finish, and tries again, instead of stopping with "Another installation is running" | |
| 3.3.0 | What happened: a short story of the open logs above the log list, and Explain this line | |
| 3.2.0 | The version card is now a small chip after the page title, and a slim bar that shows only when a new version is ready | |
| 3.1.1 | The update check says why it failed, uses far fewer calls to GitHub, and works around a rate limit | |
| 3.1.0 | A version card at the top of the start page with the installed version and the update state, and an update check every time LogVice opens | |
| 3.0.1 | Follow an item finds a Microsoft 365 Apps install that failed, read from the Office CSP | |
| 3.0.0 | An optional new layout with a sidebar, a top bar and a command palette (Ctrl+K), and one update window that shows each step instead of the Windows Installer window | |
| 2.2.0 | Findings that name the known problems in a log, saved views that open the right logs with one click, names next to the IDs in Intune logs, and a small Watch window that alerts you to new errors | |
| 2.1.0 | Compare two logs, collect the logs of a PC into one zip, an error timeline, bookmarks and notes, export to CSV or an HTML report, and anonymous usage data that is off until you turn it on | |
| 2.0.3 | A release is offered only once its files are attached, so Install is always there | |
| 2.0.2 | Starts at once even when the recent list has logs on computers that are off | |
| 2.0.1 | Start-up timing log to find out why LogVice starts slowly on a PC | |
| 2.0.0 | New look with six themes, Settings, Help and updates like TrackVice, saved sessions with Back and Forward, Copy for ticket, open at a line from the command line, JSON Lines logs | |
| 1.5.6 | Installing an update no longer hangs, with a window that shows each step | |
| 1.5.5 | Follow an item: Intune Store apps, remediations, scripts and installed apps, several items at once, Windows events in the timeline | |
| 1.5.4 | New app icon, and an icon of its own for log files | |
| 1.5.3 | What's new in the app, release notes in the Update dialog, winget manifests with every release | |
| 1.5.2 | Install updates from LogVice with one click, checked against the release checksums | |
| 1.5.1 | Faster loading, filtering and Follow an item, automatic tests | |
| 1.5.0 | Follow an item through every client log, update check with ADMX policy, releases built by GitHub Actions | |
| 1.4.0 | New name LogVice, Windows event logs (live channels, remote computers and .evtx files) | |
| 1.3.2 | Theme button in the toolbar, asks for administrator rights when a log needs them, more reliable Connect as | |
| 1.3.1 | Sharper, easier-to-read look: striped rows, colour bars, clearer timestamps, larger detail text | |
| 1.3.0 | Windows Update ETL logs, Home button, Connect as, auto-merge, linked error codes, highlight rules, line numbers | |
| 1.2.x | New logo, developer named, Browse logs with automatic log discovery, Settings and About | |
| 1.1.0 | Windows 11 style with light and dark themes | |

![LogVice in the Vice theme](docs/images/main-vice.png)

## LogVice 3.6.0

31 December 2026.

| | |
|---|---|
| Product code | `{0F507A6A-2AC1-4995-81B4-683F18DA5629}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.6.0 gets you to the answer with one click, and the answer is more often right. The window is the one you know.

### New

- **Check this PC.** The first card on the start page opens this PC's ConfigMgr, Intune and Windows logs from the last 7 days and shows what went wrong, the most likely cause and what to check. Logs that need administrator rights are named, not asked for. Nothing is changed or sent. Also in the command palette, and as `--check-pc`.
- **Intune app failures** that only the reports in AppWorkload.log tell about are now found. Before, such a log could get "No problems found".
- **More causes of a failed MSI install**, in the package's own words: a full disk, a folder without rights, and a launch condition that was not met. An install that did not start (1619, 1625) is told too.
- **A failed update scan** is named, with its code and what to check.

### Changed

- **What failed and then worked is not a problem.** A script, policy, download, software update or scan that later worked is one quiet note with both times.
- **Copy for ticket** says each thing once. The button in What happened is now **Copy summary**.
- **A calmer window.** Recent logs come before the views on the start page, Live, Watch and Save are grey while no log is open, and the second Findings button is gone. The demo logs are now under **Try with demo logs**.
- **What to check** stays visible for the first problem in a small window, and "and N more" counts problems, warnings and notes apart.
- **CBS logs open faster**, in about half the time in our tests with a 200 MB log.
- **The start does less before the window is shown**, and logs on network drives are looked for in the background. `--timing` measures the start in finer steps.

### Fixed

- Notes that Windows Installer writes in every healthy MSI log are no longer counted as errors.
- Exit code 1 of a script is no longer explained as a Windows error.
- Live reads a log again when it was replaced by a new file or was empty at first, and says so when a log is deleted.
- Letters such as æ, ø and å are right in ANSI logs where the first one comes late in the file.
- The new layout starts on Home, not on an empty Logs page.
- Ctrl+E is in the list of keyboard shortcuts.

## LogVice 3.5.0

22 December 2026.

| | |
|---|---|
| Product code | `{BA65557A-5200-416F-A49D-E3927549D40C}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.5.0 improves What happened for servicing, Windows Setup and task sequence logs. The window looks as before.

### New

- **Task sequences say how they ended**, one row for each run in smsts.log and the files it was rotated to: finished, failed at a step, or "LogVice can't see how it ended". A repeated code inside a run that finished stays a warning, and the row says that the task sequence went on.
- **Windows Setup logs** (setupact.log, setuperr.log, the Panther folder) get one row with the errors they logged. LogVice does not say whether Setup succeeded.
- **All rows in the panel.** "and N more. Show them all" shows the rest of the rows in the panel, with scrolling.
- **Years and age.** When the logs span more than one year, the times show the year. When they span more than 30 days, older rows say how long before the newest line they are, and come after the recent ones of the same severity.
- **NT status codes** such as 0xD000003A and 0xC000000D are decoded.

### Changed

- **A Windows update is failed only when a line says so** about that KB. A line that only names a KB together with an error is a warning, "An error was logged for KB…". A KB that installed later, also when another open log says it, is not failed. Lines of Windows Setup are not called Windows updates.
- **The code is in the row**, with what it means.
- **The advice fits the log.** Advice about a task sequence is no longer shown for a Windows update or another kind of log.
- **Updates that failed the same way are one row**, with all their KB numbers.
- **The newest comes first** among rows of the same severity.

### Fixed

- An error about a Feature on Demand package is no longer reported as a failure of the KB that was named shortly before it. It is a note: CBS could not find the state of the package and carried on.
- A pending restart names a KB only when the servicing lines do.
- The Date / time column no longer cuts the date when it has room, and the Log file column grows to the longest file name. A width you dragged is kept; double-click the column border to reset it.

## LogVice 3.4.1

21 December 2026.

| | |
|---|---|
| Product code | `{B4D18453-4696-4C65-ABDA-E7F1E02FD02E}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.4.1 looks and works as 3.4.0. It fixes how What happened reads a log that repeats a few error codes hundreds of times, such as the AAD/Operational event log: the times no longer run into the text, the same sentence is no longer said three times, and repeated codes no longer crowd out what really failed.

### Changed

- **The time column fits.** Its width is measured from the widest time with the font and scale in use, in both layouts, so "21 Dec 09:39" no longer runs into the text. When every row is from one day only the time is shown ("09:39"); when they span days the date comes with it.
- **An unknown code is not a cause.** It has no "most likely cause" line and no "What to check", and "unknown code" is gone from the headline and the rows. At most one short line says "Not in LogVice's tables", with a **Look up** link that opens Lookup with the code.
- **The log's own words.** For a repeated code that LogVice's tables do not know, the row uses the text that follows the code in the line, cut to about 90 characters, for example "0xCAA20003 Authorization grant failed for this assertion — 20 times, 18 Dec 09:23 – 21 Dec 09:20". It is used only when the lines say the same; otherwise the most common words are used and the row says "(and other messages)". LogVice never adds a meaning of its own.
- **Repeated codes are warnings.** A repeated code is a problem only when LogVice's tables know it as an error that matters, and even then it comes after failed installs, services and the other real problems. When one log has more than three repeated codes they are one row, such as "Microsoft-Windows-AAD wrote 6 different error codes 395 times (18 Dec 06:52 – 21 Dec 09:39)", with the codes and a **Show them** link that shows only their lines in the list.
- **The headline counts right**: "No failures, but 6 warnings in AAD/Operational." or "Contoso Timesheet 4.2 failed to install. Also 6 warnings in AAD/Operational."
- **No tooltip over the rows.** A row shows its whole text (up to four lines), so the tooltip that covered the rows under it is gone.
- **"and N more" is the number of rows that are not shown**, and it offers Findings only when those rows are in Findings. Repeated codes open their lines in the list.
- **Explain this line** for such a row names the code once ("not in LogVice's tables"), quotes the words of the line, and says which repeated code the line is part of.
- **The first row is never cut off** in a small window at a large scale (for example 150%).

## LogVice 3.4.0

20 December 2026.

| | |
|---|---|
| Product code | `{4B775112-1C92-4092-89E0-077973CB8E29}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.4.0 looks and works as 3.3 and is better at telling what went wrong. The window, the layouts and the settings are as they were. The diagnosis behind What happened and Explain this line is smarter, and it still runs on this PC from rules built into LogVice, and sends nothing anywhere.

### Added

- **The cause of a failed MSI install.** When an install fails with 1603 or another code, LogVice reads the installer's own verbose log and names the cause in one sentence, such as a custom action that failed or a service that could not start, with a link to the line that says so. When it can only say where the install failed, it says "Where it failed" and does not guess.
- **The download came first.** When an install never ran because its content did not download, What happened says so, with the code and how many times it failed, instead of reporting a failed install.
- **The detection rule is shown.** When an app installed but was not detected afterwards, the rule it was checked with is written out (for example "file notes.exe in C:\Program Files\Northwind\Notes"), and a rule that looks for another MSI product code than the one the installer wrote is named.
- **Task sequence steps with the command and the last lines.** A failed step shows the command it ran and the last lines of the step.
- **Windows Update attempts and restarts.** An update shows how many attempts it needed and with which codes, and a pending restart is shown as pending until the device has started again.
- **An honest fallback.** When the logs do not say why, What happened says "LogVice can't tell the cause from these logs" and what to open next. It never makes up a cause.
- **Most likely cause and What to check** under the first problems in What happened, with the links **Go to the line** and **Open the MSI log**. Explain this line says how a line belongs to a problem. Copy for ticket and the HTML report start with the problem and its cause.
- **Look for related logs** (Settings > Log list, on by default). After a failed install LogVice looks on this PC for the installer's own log, in the folders of the logs you opened and, for this PC's live logs, the usual log folders. It only reads files, never searches a network share, and sends nothing. Administrators can turn it off for everyone with the policy **Turn off the search for related logs** (`DisableRelatedLogs`, DWORD 1; the ADMX and ADML files are revision 1.2). **Open the MSI log** merges the log into the list, read-only.
- **Windows event logs.** When you open the Application, System, Windows Update Client or device management logs, What happened also reads them, matching the provider and the event ID together:
  - Windows Installer (MsiInstaller 1033, 1034, 11707, 11708, 11724): the status of an install is evidence under the app, and a failed install of an app that no other log tells about is a problem.
  - Service Control Manager (7000, 7009, 7011, 7023, 7031, 7034, 7038): a service that failed, with the reason the event gives; when the installer's cause is a service that could not start, the event's reason is added to that cause.
  - Restarts: Kernel-Power 41 and Event log 6008 are warnings, User32 1074 and Event log 6006 are notes that say what started the restart. A later start of the device ends "restart pending" for an update and for an install that ended with 3010 or 1641.
  - Windows Update Client (19, 20, 43): the attempts and codes of an update, together with CBS.log.
  - Device management (404, 454): the policy or CSP path that failed, and the result.
  - Crashes (Application Error 1000, .NET Runtime 1026) of IntuneManagementExtension.exe, AgentExecutor.exe, CcmExec.exe and msiexec.exe, with the faulting module or exception.
  - DNS Client 1014: joins a failed download when the name is the host of that download, and is a warning of its own for other names.
  - A failed service or install that only the events tell about sets the headline of What happened, as other problems do.
  - When the other logs were written in another time zone than this PC's (CMTrace logs carry their offset), the times of the events are moved onto the clock of those logs, so that an event lines up with the install it belongs to.
  - **Explain this line** has a short meaning for each of these events, and says "LogVice has no text for event N" for any other.
- **New usage counter** (only when usage data is on): `related_found`.

### Changed

- The headline of What happened is the sentence of the first problem, and each row is the sentence of a problem. The panel keeps its size rules: when there is little room, less is shown under each row.

## LogVice 3.3.1

20 December 2026.

| | |
|---|---|
| Product code | `{21260890-8AF3-4B90-9E11-E0B87E6DADCE}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.3.1 fixes an update that ended with "Another installation is running". Windows Installer runs one installation at a time, so an update that started while Windows Update, Intune, Configuration Manager, Office or another Vice tool was installing something got error 1618 and stopped. LogVice now waits for its turn.

The update that installs 3.3.1 is still run by 3.3.0, so this shows from the update after 3.3.1. If a 3.3.0 update stops with 1618, select Retry when the other installation has finished.

### Changed

- Before it installs, the update window waits while another installation is running, and says "Waiting for another installation to finish…". The bar keeps moving, it checks every 2 seconds, and it waits up to 10 minutes. Close stops the update and starts LogVice again.
- If Windows Installer still answers 1618, the update waits again and tries again, up to 3 more times, at least 30 seconds apart.
- When it does not work after that, the window says "Another installation kept Windows Installer busy for 10 minutes. LogVice will try again the next time it updates. Retry now, or try later." Retry, Release page, Close and Show the log are there as before.
- The installer file stays open and checked during the wait and every try, so the file that was checked is the file that is installed.
- Help: a row in Troubleshooting for "Another installation is running".

## LogVice 3.3.0

18 December 2026.

| | |
|---|---|
| Product code | `{DC3FC846-A8D0-4A07-BEBD-07CF500A54A4}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.3.0 tells you what happened. Above the log list, a short panel reads the open logs and says it in a few lines, such as "2 of 7 apps failed: Contoso Timesheet 4.2 (1603), Woodgrove Printer Driver 2.5 (not detected)". Right-click any line and choose Explain this line to see what it means and what to check. Both are rules built into LogVice. They run on this PC and send nothing anywhere.

### Added

- **What happened.** A panel above the log list with a coloured dot and one headline (healthy, warnings or problems), and below it up to 8 facts in order of importance: problems first, then warnings, then good news. Each fact has a time and one line of text, and selecting it jumps to the row. It reads app installs and detection in ConfigMgr and Intune logs, task sequence steps, Windows Update and CBS, scripts, policies and MDM commands, client health, Office click-to-run and MSI logs, errors that repeat, the first error with the lines before it, long gaps and restarts, and the Findings that no fact covers. When there is more, "and N more" opens Findings.
- **Careful with failures.** An app is called failed only when its last attempt failed, and the fact says when it was first tried. Exit codes 0, 1707, 3010 and 1641 are never failures, 1618 (another install was running) is a warning because the client tries again, an app that waits for a restart is not called "not detected", and after an uninstall "not detected" is success. A line of another log in the middle of an install does not belong to that install in Explain this line.
- **Copy and Findings buttons** on the panel. Copy puts the story on the clipboard as text. The arrow folds the panel, and LogVice remembers the choice. It opens when there are problems or warnings and stays folded when all is healthy.
- **Reads in the background.** The panel shows "Reading..." and keeps its height, so the list does not jump. It looks at 200,000 rows in well under a second and, with Live on, at most every 2 seconds.
- **Explain this line.** Right-click a row, press Ctrl+E, use the palette, or select **Explain** in the detail pane. A window says where the line comes from, what it means, the codes in it with their names, which install, step or update it belongs to, and what to check. It says so when LogVice does not know a code.
- **Copy for ticket and the HTML report start with What happened**, so the reader gets the story before the rows.
- **Settings > Log list > Show What happened above the log list** (on by default), and the palette entries "Show/Hide What happened", "Copy what happened" and "Explain this line".
- **More code meanings:** 1601, 1604, 1639, 1707 and 740, and 0x80073712, 0x80240034 and 0x80240FFF.
- **Pictures:** `--page story`, `--page story-collapsed` and `--page explain`.

### Changed

- **The demo logs** now include an app that fails twice with 1603 and a repeated network error, so the panel has a story to tell.
- **New usage counters** (only when usage data is on): `story_shown`, `story_click`, `story_copy` and `explain_open`. They count, and nothing else.

## LogVice 3.2.0

18 December 2026.

| | |
|---|---|
| Product code | `{BAA57409-6014-4D59-97E9-1DFCBD0174BE}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.2.0 gives the top of the start page and Home back to your logs. The version card, which said "Up to date" most of the time, is now a small chip next to the title, and a slim bar appears only when a new version is ready.

### Changed

- **A version chip after the title.** A small pill next to "Welcome to LogVice" and "Home" with a dot and the version, for example `3.2.0`. The dot is green when LogVice is up to date, grey when the last check could not be made, pulsing while it checks, and not there when the update check is off or not made here. When a new version is ready the chip turns the accent colour. Point at it for the full line, such as "Up to date, checked at 09:14" or "GitHub asked LogVice to wait. It checks again after 10:42.". Select it, or press Enter or Space, to open Settings > Updates.
- **A slim bar for a new version.** One line under the title with **What's new**, **Update** and a small **X** (Not now). It shows only when a newer version is ready. **X** hides it until a newer version than the one you closed comes out. **Update** still looks at the release again before it installs. The note in the status bar is as before.
- **The big card is gone** from the start page and Home, and the room goes back to the logs and the recent list.
- **Settings > Updates** has a **Version** row with the installed version, how it was installed (MSI or exe) and the build date, next to Check now, Last checked, Last tried and Details.
- **Pictures: `--update ready` and `--update offline`** show the chip and the bar in those states, next to the ones from 3.1.1.

## LogVice 3.1.1

17 December 2026.

| | |
|---|---|
| Product code | `{2AA1FE04-A016-4E5D-B6D1-ACC614C4E80F}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.1.1 says why an update check failed, and asks GitHub less often, so a shared office address no longer runs out of calls.

### New

- **The reason a check failed.** "GitHub could not be reached" is now one of the short texts below, on the version chip, in Settings > Updates and in About: GitHub asked LogVice to wait (a rate limit, with the time of the next try, shown quietly and not as an error), the proxy asked for a sign-in, the connection was not trusted (a proxy that inspects HTTPS), github.com could not be found, GitHub did not answer in time, or GitHub answered with a status such as 502 Bad Gateway.
- **Details for a ticket.** Settings > Updates shows the exact status in small text under the line, for example `Details: ProtocolError 403 rate limit`, and **Last tried 10:05** after a failed check. **Last checked** now only changes when a check worked.
- **Pictures: `--update waiting` and `--update untrusted`.** Show the card and Settings > Updates in those two states.

### Changed

- **Fewer calls to GitHub.** LogVice keeps the last answer with its ETag in `%LOCALAPPDATA%\LogVice` and asks "has it changed?". A "not modified" answer does not count against GitHub's limit of 60 calls an hour for each public address, which every PC behind the same office address shares.
- **LogVice waits when GitHub asks it to.** After a rate limit, automatic checks keep still until the time GitHub gave; **Check now** may still try.
- **A way around the API.** When the API is limited or blocked (403), LogVice reads the latest tag from `github.com/Baldissera88/LogVice/releases/latest`, builds the addresses of the files and reads the release notes from CHANGELOG.md at that tag. The allowed hosts and the SHA256 check of the download are as strict as before. Pre-releases are not offered, as before.

## LogVice 3.1.0

17 December 2026.

| | |
|---|---|
| Product code | `{144DFFE8-2FFE-4BCE-900F-62DD664FE194}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.1.0 shows the version and the update state on the start page, and checks for a new version every time it opens.

### New

- **A version card on the start page.** A card at the top of the start page, in both layouts, shows the installed version, how it was installed (MSI or exe), its build date and the answer of the update check. **Check now** is on the card.
- **Command line: `--update <state>`.** Shows the version card in a given state in pictures (`--shot`), without asking GitHub.

### Changed

- **The update check runs every time LogVice opens.** LogVice now checks for a new version right when it opens, not 8 seconds later, and then every 6 hours.
- **Update on the card looks at the release again before it installs.** A release whose files were added after it was published still installs.

## LogVice 3.0.1

15 December 2026.

| | |
|---|---|
| Product code | `{4F15E3B9-ABFE-4187-984C-561AECF8BCA0}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.0.1 makes Follow an item find a Microsoft 365 Apps install that failed. Intune installs Microsoft 365 Apps with the Office CSP, not with the Intune Management Extension, so the client logs say nothing about it and Follow had no lines to show.

### Follow an item

- **Microsoft 365 Apps from the Office CSP.** The list has a new kind, **Microsoft 365 Apps**, read from `HKLM\SOFTWARE\Microsoft\OfficeCSP`, on this PC or on another one. It shows the state (*Installed*, *Installing* or *Failed, status 2250*), the update channel, the architecture and the languages. Type 365 or office to find it.
- **Office Click-to-Run setup logs.** Following a Microsoft 365 Apps item, or an installed Microsoft 365 Apps, Microsoft Office or Office 16 Click-to-Run app, also reads the setup logs in `%windir%\Temp` and your `%temp%` (`COMPUTERNAME-20261103-0912.log`), or in `Temp` on the admin share of another PC. The newest eight from the last 60 days are read. They are about Office only, so LogVice shows their errors, warnings and the start and end of the install, not only lines with the name.
- **Better search words for installed apps.** A language at the end of the name, as in *Microsoft 365 Apps for enterprise - da-dk*, is left out as well, and Microsoft 365 Apps and Office apps are also searched by their product ID and `OfficeCSP`.
- **A clearer answer when nothing is found.** It names the logs and events that were searched, and for Office the setup logs too.

### Logs and codes

- **Click-to-Run setup logs open as a log.** Their time, thread, area and message are read from the columns, *Unexpected* is an error and *Monitorable* a warning.
- **Office error codes.** Lookup explains 2250, the status that the Office CSP gives when the download is blocked or interrupted, and the Click-to-Run codes 17000 to 17007 and 17100.
- **A new finding**, *Microsoft 365 Apps install failed*, for failures in the setup logs.

## LogVice 3.0.0

15 December 2026.

| | |
|---|---|
| Product code | `{C8E2EC3A-AB9B-4E4C-8C37-052DC764CF5B}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 3.0.0 has an optional new layout with a sidebar and a command palette, and a new way to update: one LogVice window that shows each step, instead of the Windows Installer window.

### New layout (optional)

- **A second layout beside the classic one.** The new layout has a sidebar with **Home**, **Logs**, **Findings**, **Views**, **Browse** and **Recent**, and **Follow**, **Compare**, **Collect** and **Lookup** under Tools. **Settings** and **Help** are at the bottom. A top bar has Back and Forward, **Open**, the open logs as a breadcrumb, one search box, **Live**, **Watch**, **Save** and the theme button. **Home** shows what is open, the findings at a glance, your recent logs and your views. The log list, the filters, the error timeline, the detail pane and Findings are the same ones as in the classic layout, so nothing is read again when you switch.
- **Command palette.** Ctrl+K or Ctrl+P, in both layouts, finds a log, an action, a view, a recent file or a setting by typing, and opens it. It shows the keys of the commands next to them.
- **Keys of the new layout.** Alt+1 to Alt+6 go to Home, Logs, Findings, Views, Browse and Recent, and Alt+Home goes to Home. Ctrl+B folds the sidebar to icons, and it folds by itself in a narrow window. In the classic layout Ctrl+B still opens Browse.
- **How to switch.** Select **Try the new UI** on the start page, or Help > **Try the new layout**, or Settings > **Appearance** > **Layout**, or the command palette. **Classic layout** on Home and the same places switch back. `--layout new` or `--layout classic` choose the layout for one run, and `--fold` starts with the sidebar folded.
- **The classic layout stays the default and is unchanged.** You only see the new layout when you choose it, and LogVice remembers your choice.
- **Policy.** The new policy **Layout of the LogVice window** (`Layout`, Classic or New) fixes the layout for everyone, shows no switch and ignores `--layout`. `policy/LogVice.admx` and `en-US/LogVice.adml` are now revision 1.1.

### Updates

- **One update window.** **Updating LogVice** shows the steps (downloading, checking, closing LogVice, installing, starting again) with a moving bar in the colours of the theme. There is no Windows Installer window and no console window. Windows still asks for administrator rights once. LogVice opens again with the same logs.
- **A failed update says why.** The window shows the error and where the installer log is (`install.log` in the update folder), and has **Retry**, **Show the log** and **Release page**. LogVice then opens again.
- **A version that did not change.** When an update was started but LogVice is still the old version, it says so at the next start, with the likely cause.
- **Release notes read properly.** The update window and What's new show headings, bullets, bold, `code` and links, left aligned, and the list of versions in What's new is easier to scan.
- **Themed scroll bars** on the start page, Settings, the update window, What's new, Findings and the pages with cards. The log list keeps the Windows scroll bar.
- **Safer downloads.** The files go to `%LOCALAPPDATA%\LogVice\Updates` and are checked against `SHA256SUMS.txt`, and again, locked, just before the installer runs. LogVice only downloads from GitHub's own hosts, and pre-releases are not offered.
- **Waits when it must.** An update waits while **Collect logs** runs. The first check is 8 seconds after LogVice starts, then every 6 hours.
- The update to 3.0.0 itself still shows the old update windows, because the version you have runs it. From the next update you see the new window.

### Other changes

- Help > Keyboard shortcuts and Help > Command line list Ctrl+K and Ctrl+P, Alt+1 to Alt+6, `--layout` and `--fold`, and the shortcuts page shows the keys of the layout you use.
- Settings has a new subject, **Appearance**, with the layout choice, and the Settings page of the new layout applies a change at once.
- A word that is longer than a line in the release notes, such as a long path, is broken to fit instead of being cut off.
- The detail pane keeps its height when you go to another page and back.
- Scrolling with a touchpad or a fine mouse wheel works over the themed scroll bars.

## LogVice 2.2.0

15 December 2026.

| | |
|---|---|
| Product code | `{60035680-64E9-461A-83FB-89EC7F4656F8}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 2.2.0 tells you what a log is saying, opens the logs for a task with one click, puts names next to the IDs in Intune logs, and watches logs while you work in another window.

### New in 2.2.0

- **Findings**: after a log is read, LogVice looks for 20 problems it knows, such as an MSI install that ended with 1603, an app that was not detected after its install, content that could not be downloaded, a task sequence step that failed, a Windows update that failed with 0x800f0922, and a script that failed. The **Findings** box in the counts row shows how many were found, and F6 opens a panel next to the list. Each finding has a title, how often it happened and when, **What it means** and **Check next**. **Show rows** filters the list to the rows of that finding, and **Go to first** selects the first one. The detail pane names the finding of the selected row. Copy for ticket and the HTML report add the findings that touch the rows they hold. LogVice only reads the rows, it does not change them, and the scan runs in the background. Turn it off under Settings > Reading > **Look for known problems**. See [Findings](docs/GUIDE.md#findings) in the guide for the list of rules.
- **Saved views**: a view is a set of logs with a filter, a time limit and a Live setting. The **Views** button after Open has five built-in views (App install failures, Task sequence errors, Windows Update problems, Intune policy and scripts, Client health), your own views, **Save the current view** and **Manage views**. Ctrl+1 to Ctrl+9 open the first nine. A view with logs on a remote computer opens them from that computer's admin shares, and a log that is not there is skipped with a note. Manage views copies, edits, orders, exports and imports views as `.logviceview` files. `--view "<name>"` opens a view from the command line, and the start page lists the built-in views. LogVice looks up the logs of a view in the background, so a computer that does not answer does not freeze the window.
- **Names for Intune IDs**: an ID in an Intune log shows with the name of the app, script, remediation, policy or group next to it, for example `d1e2f3a4... · Woodgrove VPN Client 5.2`, and the detail pane lists the IDs of the selected entry. Names come from the logs themselves, from names saved on this PC and, after an optional read-only sign-in, from Microsoft Graph. Only IDs are sent to Graph, never log text. Find and Filter match names too. Settings > **Intune names** has the sign-in, the tenant, **Refresh names** and **Clear the cache**. Saved names are kept for 7 days for each tenant in `%LOCALAPPDATA%\LogVice\names.json`. See [Names for Intune IDs](docs/GUIDE.md#names-for-intune-ids).
- **Watch window**: the **Watch** button, or Ctrl+Shift+W, turns Live on for the open logs and opens a small window that stays on top of other windows. It shows the counts of errors and warnings since it opened, the last hour as bars and the newest rows (3 to 20, you choose). **Open in LogVice** goes to the row. While you watch, LogVice also shows a Windows notification for a new error, and for a new problem found by Findings, with at most one notification in 10 seconds and "and N more" for the ones held back. Settings > **Watch** adds warnings, highlight matches and a sound, and sets the rows shown. Closing the window keeps watching: the tray icon in the notification area shows it again, pauses the alerts or stops watching. `--watch` opens the logs, turns Live on and starts watching with the LogVice window minimised.
- **Policy template**: `policy/LogVice.admx` and `en-US/LogVice.adml` have two new policies: **Turn off names from Intune** (`DisableGraphSignIn`) and **Client ID for the sign-in to Intune** (`GraphClientId`).

### Changed in 2.2.0

- LogVice is now under the Vice Tools License: free to use, also at work and for customers. The source code is public so you can see what LogVice does, but it may not be copied, changed or shared without permission. Versions up to 2.1.0 keep the licence they were released with.
- The header has the new buttons **Views** and **Watch**. In a narrow window they move into the **More** menu with the others.
- Settings has two new pages, **Intune names** and **Watch**, and a new setting under Reading, **Look for known problems**.
- Help > Keyboard shortcuts and Help > Command line list F6, Ctrl+1 to Ctrl+9, Ctrl+Shift+W, `--view` and `--watch`.
- The usage data counts the use of the new features (how often, never what). Usage data is still off until you turn it on.

### Fixed in 2.2.0

- The demo logs (Look around and `--demo`) are closer to real logs: AppDiscovery reports "not discovered" after the install has ended, and a failed Enable BitLocker step has the failed action row that ConfigMgr writes.

## LogVice 2.1.0

5 December 2026.

| | |
|---|---|
| Product code | `{2C868B46-2894-45E7-8AF2-E4E7F2479A98}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

LogVice 2.1.0 helps you find what went wrong and hand it on: compare a log that works with one that fails, see where the errors are in time, mark the rows that matter, and collect or export what you found.

### New in 2.1.0

- **Compare two logs**: pick a log from a PC where it works (A) and one from a PC where it fails (B), from **Open > Compare two logs**, or from **Compare with** in the menu of a recent entry. LogVice lines the rows up by their messages and leaves out what always differs between two runs: times, dates, GUIDs, addresses, process and thread numbers, long numbers and temp file names. Exit codes and error numbers stay, because they are the point.
    - One list shows every row with its side. Rows only in A have a green edge, rows only in B a red edge, and rows in both are plain. The chips **All**, **Only differences**, **Only in A** and **Only in B** choose what shows.
    - Select a row in both logs to see both original lines in the detail pane. Find works, and Copy for ticket says which side each row is from.
    - LogVice compares the first 200,000 rows of each log and says so when there are more. **Back to the logs** returns to what you had open.
- **Collect logs**: **Open > Collect logs**, a button on the start page and in Browse logs copy the logs of this PC, or of another computer through its admin shares, into one zip for a ticket. Choose what to take: ConfigMgr client logs, Intune Management Extension logs, Windows Update traces, CBS and DISM, setup and upgrade logs, task sequence logs, Windows event logs and, on this PC, an MDM diagnostics report. Choose everything or the last 1, 7 or 30 days. Files that are in use are copied as they are. The zip has a folder for each kind and `LogVice-collect.txt`, which says what was collected, what was left out and why. A progress bar and **Cancel** keep the window usable, and **Open the zip in LogVice** opens its logs merged. If some folders need administrator rights, LogVice names them and offers to restart as administrator.
- **Error timeline**: a thin strip under the counts shows where the errors (red) and warnings (yellow) are in time, for the rows shown now. Point at a bar for the time range and counts, click it to jump to its first error, and drag over bars to show only that time. Esc or **Clear filters** shows all times again. A line marks the time of the selected row. Turn the strip off under Settings > Log list. It is hidden for logs without times.
- **Bookmarks and notes**: Ctrl+F2 bookmarks the selected rows, and F2 and Shift+F2 go to the next and previous bookmark. **Add note** in the row menu, or Ctrl+Shift+M, adds a note to a row. A bookmark shows as a ribbon in the margin of the list, a note as a bubble, and the detail pane shows the note above the message. The **Bookmarks** box above the list counts them and shows only those rows. Sessions keep bookmarks and notes, and older sessions still open. Copy for ticket and the HTML report include the notes, and **Save > Copy bookmarked rows for ticket** copies only the bookmarked rows.
- **Export**: **Save > Export rows as CSV** and **Export rows as HTML report** write the rows shown now, after the filters. The CSV is UTF-8 with a header row and ISO times, and opens in Excel. The HTML report is one file with no scripts, made for reading and printing: the logs, the filters, the computer and the time at the top, a table with a coloured edge for each severity, and the error codes found with what they mean at the end. Both write at most 100,000 rows and say so.
- **Anonymous usage data**: off until you turn it on. When it is on, LogVice sends once a day the version, the Windows build, which features you used and how often, the log formats you opened, and the type of a crash, with a random install ID. Never paths, file names, log text, or computer, user or domain names. The start page asks once. Settings > Data and privacy turns it on or off and **What is sent** shows the exact text of the next message. The policy value `DisableUsageData` = 1 turns it off for everyone and hides the question, and there is no policy that turns it on. It is never sent as SYSTEM, in Windows PE, during Windows setup or the Enrollment Status Page, while a task sequence runs, or from a screenshot run. See [Privacy](docs/GUIDE.md#privacy) in the guide.
- **Policy template**: `policy/LogVice.admx` and `en-US/LogVice.adml` have the new policy **Turn off usage data**.

### Changed in 2.1.0

- The **From** and **Until** buttons of a time limit show the date as well as the time when the open logs cover more than one day.
- Bookmark ribbons, note bubbles and the line for the selected row in the timeline have a colour of their own in every theme, so they stand out from the error colour and the text.
- The margin before the message in the log list is wider, to make room for the bookmark ribbon and the note bubble.
- Help > Keyboard shortcuts lists the new shortcuts.
- The README and the guide are rewritten, with new pictures.

### Fixed in 2.1.0

- An exported CSV cell that starts with `=`, `+`, `-` or `@` gets a leading apostrophe, so a spreadsheet does not run it as a formula.
- The guide no longer repeats the sentences under Browse logs, and has the product code of the current version.

## LogVice 2.0.3

25 November 2026.

| | |
|---|---|
| Product code | `{8FCC9B1E-38D7-4F37-8837-BABB53695AF3}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### Fixed

- **Download instead of Install**: right after a release is published, GitHub Actions needs a few minutes to attach its files. A check in those minutes found the new version without files and offered **Download** (the release page) instead of **Install**, and did not look again that day. Now such a release is not offered yet, Settings > Updates says it is being published, and the next start or **Check now** looks again.

## LogVice 2.0.2

25 November 2026.

| | |
|---|---|
| Product code | `{BF7D840B-7789-4B37-AAE5-B0B1A78380EE}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### Fixed

- **Slow start**: LogVice no longer waits for the files in the recent list before the window opens. It checked each one while starting, and a log on another computer that is off or out of reach could take half a minute to answer, so one or two such logs made every start take up to a minute. The check now runs in the background, one computer at a time, and an entry shows *Not found* when the answer comes. **Reopen the last logs at start** is checked the same way.

## LogVice 2.0.1

25 November 2026.

| | |
|---|---|
| Product code | `{0EF13C5B-E19D-44F6-940C-94D37FB65E1A}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New

- **Start-up timing**: start LogVice with `--timing` and it writes how long each step of the start took to `%TEMP%\LogVice-start.txt`. It shows whether the time goes before LogVice's own code runs (Windows, .NET or antivirus scanning the exe), in building the window, or in loading the logs. Help > Command line and the guide's troubleshooting table describe it.

## LogVice 2.0.0

24 November 2026.

LogVice 2.0.0 gets a new look and the same parts as TrackVice, and adds sessions, Copy for ticket, opening at a line and JSON Lines logs.

| | |
|---|---|
| Product code | `{34EAA767-3B0B-4EAD-825C-7DB0C33F69FC}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 2.0.0

- **New look**: LogVice now has the look of TrackVice.
    - Six themes: Light, Dark, Vice, Terminal, Amber and Synthwave. System follows the Windows app mode. New installs start with Vice. If you used LogVice before, you keep the Light or Dark look you had.
    - A header with the title, a line that says what is open, and one row of buttons: Back, Forward, Start, Open, Browse, Follow, Live, Save, Reload, Lookup, Theme, Settings and Help. In a narrow window the less used buttons move into a **More** menu.
    - Counts for entries, errors, warnings and information sit above the log list. Select one to show or hide those rows. The find box is on the same row.
    - The theme button cycles through the themes.
    - A new start page with four cards: **Open a log**, **Browse logs**, **Follow an item** and **Look around**. Below them are your recent files, which you can search and pin, and the folders found on this PC.
    - **Look around** opens made-up ConfigMgr, Intune and agent logs of a made-up laptop. Nothing on your PC is read.
- **Settings**: one window with subjects on the left (General, Log list, Reading, Highlights, Folders, Updates, Data and privacy) and a search over all settings. A changed setting has a mark, and each page has **Reset**. Press Ctrl+, to open it.
- **About and Help**: the Help menu (F1) has Welcome, What's new, Keyboard shortcuts, Command line, Report a problem, Suggest a feature, LogVice on GitHub and About. Keyboard shortcuts and Command line list everything LogVice understands.
- **Updates**: a note in the status bar says when a new version is out, with **Install**. The Update dialog shows the release notes. LogVice does not check for updates, or install them, when it runs as SYSTEM, in Windows PE, in Windows setup or the Autopilot enrollment status page, or while a task sequence runs. The daily check and the policy **Turn off the update check** work as before.
- **Report a problem and Suggest a feature**: a page shows exactly what is sent: the LogVice, Windows and .NET versions, the theme and the formats of the open logs. Paths, file names and log text are never added unless you type them. LogVice opens a GitHub issue with the text filled in, or copies it, or opens an e-mail.
- **Sessions with Back and Forward**: **Save session** (Ctrl+S) writes the open logs, the filters, the search and the selected row to a `.logvice` file. Open it from the Open menu, the recent list, the command line or by dropping it on the window. Logs that are missing are named in the status bar, and the rest open.
    - **Back** and **Forward** (Alt+Left, Alt+Right, or the mouse buttons) go through the sets of logs you had open. LogVice keeps the last 30.
    - The MSI makes `.logvice` files open with LogVice.
- **Copy for ticket**: Ctrl+Shift+C copies the selected rows as plain text for a ticket or an e-mail. With one row selected, you also get the 5 rows before and after it, and the selected row is marked with `>`. The text starts with the LogVice version, the computer, the logs and the filter, and ends with the error codes in the rows and what they mean. It copies at most 200 rows. Use it from the row menu, the detail pane or the Save menu.
- **Open at a line from the command line**: `--line`, `--time`, `--find`, `--filter`, `--errors` and `--theme` open a log on the row you need. They work with files, event logs and sessions, alone or together. Another tool can call it, for example:
    - `LogVice.exe "C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\AppWorkload.log" --time "2026-11-24 21:21:57" --find "Contoso Timesheet"`
    - LogVice ignores an option it does not know, and says so in the status bar.
- **JSON Lines**: LogVice reads JSON Lines (one object per line) and files that are an array of objects, such as `.json`, `.jsonl` and `.ndjson`. It finds the time, level, message, component and thread under the usual names. The message is shown in the list, and every other field is shown in the detail pane as `key: value`. A line that is not valid JSON stays in the list as plain text. JSON logs merge by time with the other logs.

### Changed in 2.0.0

- The command bar is gone. Every button it had is in the header, and every shortcut works as before.
- Settings is a window you open from the header, not a view in the main window. The Light and Dark choice is now a theme picker with all themes.
- The Update button is replaced by the note in the status bar.
- Home is now called Start.
- The hidden "type VICE" switch is gone, because Vice is now a theme you can pick.
- The Open dialog has a **JSON logs** filter, and `*.json`, `*.jsonl` and `*.ndjson` are in the log files filter.

### Fixed in 2.0.0

- Text in a narrow column of the log list, such as Component, Log file or the find highlight, ends with an ellipsis instead of being cut off.
- The detail pane keeps the whole message visible in a small window.

## LogVice 1.5.6

LogVice 1.5.6 makes installing an update from LogVice smooth: no more frozen window.

| | |
|---|---|
| Product code | `{3287F79C-BE69-4FF5-823D-564678B829C3}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### Fixed in 1.5.6

- **Installing an update no longer hangs**: after **Install**, LogVice closes at once and a small **Updating LogVice** window shows each step: closing LogVice, installing, and starting it again.
    - If LogVice has not closed within 15 seconds, the updater closes it.
    - Other LogVice windows running from the same folder are closed too, so the installer never waits for a program that is still open.
- The status bar shows the download progress.
- When another installation is running, the update says so instead of ending with an error code.

The update is carried out by the version you are running, so this applies to updates you start from 1.5.6. If 1.5.5 stops responding after **Install**, close it and the update continues.

## LogVice 1.5.5

LogVice 1.5.5 makes Follow an item broader: more kinds of items, several at once, and the Windows events that go with them.

| | |
|---|---|
| Product code | `{BC1C2600-3FA3-4AA7-8AF7-576F60674AB7}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 1.5.5

- **More to follow from Intune**: Follow an item now lists Store apps, remediations and platform scripts from the Intune Management Extension logs, next to Win32 apps.
    - Win32 apps bring their MSI product code from the detection rule, so detection and Windows Installer lines are found too.
    - Store apps bring their package identifier, so the WinGet lines in `AgentExecutor.log` are found too.
    - Remediations show their last result and detection output. Intune does not write their names to the device, so remediations and platform scripts are listed by policy ID.
- **Installed apps**: every app in Apps & features can be followed, with its MSI product code when it has one. An app that Intune deploys is shown once, on the Intune app, with its installed version. On another computer the list is read through WMI.
- **Several items at once**: hold Ctrl or Shift to pick more than one, for example an app and its dependency, and follow them in one timeline.
- **Windows events in the timeline**: with **Also search Windows events** on, Follow an item also looks through Application, System, the MDM diagnostics log, AppX deployment and Windows Update, and adds the event logs with matches to the timeline.
- On a computer without the ConfigMgr client, the dialog now says so, instead of showing a WMI error.

## LogVice 1.5.4

LogVice 1.5.4 has a new icon, and log files get an icon of their own.

| | |
|---|---|
| Product code | `{A9263E20-7EF1-4668-898D-60331A11E33D}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 1.5.4

- **New app icon**: the lines of a log under a magnifier, in neon cyan and pink on navy. It replaces the synthwave sun on `LogVice.exe`, in the Start menu, on the taskbar, on the start page and in About.
- **An icon for log files**: with the MSI, `.log`, `.lo_`, `.etl` and `.evtx` files that open with LogVice show a document with the same magnifier, so log files and the app are easy to tell apart in File Explorer.
- Both icons are drawn as vector shapes with heavier lines at 16 to 24 pixels, so they stay sharp in the Details view and at every display scale. The sources are in the `art` folder.
- After an update LogVice asks Windows to refresh file icons. If File Explorer still shows the old icon, sign out and in again.

## LogVice 1.5.3

LogVice 1.5.3 tells you what changed, right in the app, and every release now comes with manifests for winget.

| | |
|---|---|
| Product code | `{E356B345-5FFA-47BF-BCBE-EE9668F28AB1}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 1.5.3

- **What's new**: after LogVice has been updated, a bar under the toolbar says so. Select **What's new** to read everything that changed since the version you had. The notes are built into LogVice, so they also work offline and when the update check is turned off by policy.
- **About > What's new** lists every version, newest first.
- **Release notes before you install**: the **Update** dialog shows the new version's release notes from GitHub, with **Install**, **Release page** and **Not now**.
- **winget**: the build workflow writes winget manifests for every release, checked against the MSI it just built, and submits them to the Windows Package Manager community repository. Once the package is approved, `winget install DanielBaldissera.LogVice` installs LogVice and `winget upgrade` keeps it up to date.

## LogVice 1.5.2

LogVice 1.5.2 installs a new version for you. When the update check finds one, select **Update** and LogVice downloads it, checks it and installs it.

| | |
|---|---|
| Product code | `{4050591A-C0F1-4E84-894A-B8D08AA798B6}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 1.5.2

- **Install updates from LogVice**: the **Update** button in the toolbar and **Install** in About download the new version from this repository's GitHub release and check it against the release's `SHA256SUMS.txt`. A file that does not match is deleted and never run.
  - Installed with the MSI: LogVice closes, runs the new MSI with a progress bar and asks for administrator rights (UAC). The upgrade replaces the old version in place.
  - Portable exe: LogVice closes and replaces its own `LogVice.exe` with the new one. No administrator rights are needed when you can write to the folder.
  - Afterwards LogVice opens again with the logs you had open.
- **No surprises**: nothing is downloaded until you select **Install**, and you can choose **No** to read the release notes instead. A release without `SHA256SUMS.txt` is only offered as a download.
- Downloads use the Windows proxy settings. The download and the installer log are kept in `%TEMP%\LogVice-update-<version>` and removed the next time LogVice starts.

Update to 1.5.2 by hand once. From 1.5.2 on, later versions install with the **Update** button.

## LogVice 1.5.1

LogVice 1.5.1 loads, filters and follows items faster, and every build is now tested automatically.

| | |
|---|---|
| Product code | `{6F8A9909-3D0A-40F6-9C43-8E3FA7DD7BFD}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### Improved in 1.5.1

- **Faster loading**: CMTrace logs are parsed without temporary strings for the time, date, type, thread, component and file fields, which makes large logs load about 15 to 20 percent faster.
- **Several logs at once**: when you open or merge several logs, they are read in parallel, one per processor core, which helps most with many logs and with logs on another computer.
- **Filters, Find and highlight rules** run across all processor cores.
- **Follow an item** searches each log once per ID, in parallel, and is about 5 times faster.
- **Less memory**: spare memory is released after a log has loaded.
- **Tests**: every build runs parser, merge and Follow an item tests on small synthetic logs, so a change in how a log is read is caught before release.

## LogVice 1.5.0

LogVice 1.5.0 follows one application, update, package or baseline through every ConfigMgr client log, tells you when a newer version is out, and is now built by GitHub Actions with checksums and a provenance attestation.

| | |
|---|---|
| Product code | `{902113B3-B6C9-45F4-8F0D-EB8CC84629A5}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe`, `SHA256SUMS.txt` |

### New in 1.5.0

- **Follow an item** (Ctrl+I, the start page or Browse logs): pick an application, deployment type, software update, package, configuration baseline or Intune Win32 app. LogVice reads them from the ConfigMgr client's WMI and from the logs, collects the item's IDs, searches every client and Intune Management Extension log, follows content and download job IDs it finds on the way, and opens the matching logs merged by time and filtered to that item. Works on this computer and on a computer you connect to in Browse logs. Thanks to [u/overlydelicioustea](https://www.reddit.com/user/overlydelicioustea/) on r/SCCM for the idea and for describing how it could work: collect every reference to one item, search all client logs for them, and put the result in one timeline.
- **Update check**: once a day at start, LogVice asks GitHub for the latest release. When there is a newer one, an **Update** button appears in the toolbar and About shows a **Download** button. Nothing about you or your logs is sent, and the Windows proxy settings are used.
- **Settings > Updates** turns the check on or off, and **About > Updates** has **Check now**.
- **Policy**: `DisableUpdateCheck = 1` (DWORD) under `HKLM\SOFTWARE\Policies\LogVice` turns the check off for everyone. An administrative template for Intune and Group Policy is in `policy/`.
- **Builds by GitHub Actions**: releases are built from the source in the repository, with `SHA256SUMS.txt` and a build provenance attestation you can check with `gh attestation verify`.
- **Fixed product code per version**: the product code is set in `LogVice.wxs`, so it is known before the build and stays the same if a release is rebuilt.

## LogVice 1.4.0

LogVice 1.4.0 gives Trace Lens a new name and adds Windows event logs.

| | |
|---|---|
| Product code | `{2BDC8F66-2461-46EE-AA50-3264BCC5F34A}` |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (unchanged) |
| Files | `LogVice.msi`, `LogVice.exe` |

### New name

- **Trace Lens is now LogVice.** The app works as before. The files are now `LogVice.exe` and `LogVice.msi`, and the MSI installs to `C:\Program Files\LogVice`.
- **Upgrade in place.** The MSI has the same upgrade code, so it removes Trace Lens and installs LogVice, with the Start menu shortcut and *Open with* moved to the new name.
- **Your settings come along.** On first start, LogVice copies your settings, highlight rules, folders and recent logs from `HKCU\Software\Trace Lens` to `HKCU\Software\LogVice`.

### New in 1.4.0

- **Windows event logs**: open exported `.evtx` files with Open, drag and drop or *Open with*, or read live channels.
- **Event logs in Browse logs**: the new Event logs group lists *Common event logs* (Application, System, Security, Setup, Intune MDM, Entra, device registration, Autopilot, provisioning, Windows Update, BITS, Group Policy, BitLocker, Defender, AppLocker, Code Integrity, AppX deployment, PowerShell, Task Scheduler, WMI and WinRM) and *All event logs* (every channel that has events). The folder button opens Event Viewer.
- **Event logs on other computers**: Connect and Connect as in Browse logs also list the event logs of that computer. It needs the firewall rule group *Remote Event Log Management* on that computer.
- **Events read like log lines**: the message shows `[Event ID]` and the event text, Critical and Error events are errors, Warning and audit failure events are warnings, the provider is the component, and the record ID is in the Line column. The detail pane shows the event ID and task category under Source.
- **Merge across sources**: open an event log together with log files, for example `IntuneManagementExtension.log` with the DeviceManagement-Enterprise-Diagnostics-Provider Admin log, and read them as one timeline.
- **Live view** follows event log channels on this computer.
- **Command line**: `evt:<channel>` and `evt:\\<computer>\<channel>` open channels, for example `LogVice.exe evt:System`.
- **Administrator prompt**: channels that need administrator rights, such as Security, offer to restart LogVice as administrator.

### Known limitations in 1.4.0

- Event log channels on another computer are not followed live. Press F5 to read new events.
- An `.evtx` file from another computer is shown with the event texts installed on this computer. Events from a provider that is not installed here show their values instead of the full text.

## Trace Lens 1.3.2

Trace Lens 1.3.2 adds a theme button, asks for administrator rights when a log needs them, and makes Connect as easier to use and more reliable.

### New in 1.3.2

- **Theme button**: the moon next to the gear switches to the dark theme, and the sun switches back to light. System is still under Settings > Appearance.
- **Administrator rights when needed**: when a file cannot be read without administrator rights, Trace Lens lists it and asks whether to restart as administrator. After the UAC prompt it opens the same logs again. Folders you cannot read show *Needs administrator rights* in Browse logs, with a **Restart as administrator** button. Settings > Opening logs has the same button, and the title bar shows *Administrator:* while elevated. The PowerShell script restarts itself the same way.
- **For the curious**: Trace Lens has picked up a taste for pastel suits and neon. You will know it when you type it.

### Fixed in 1.3.2

- **Connect as** did nothing visible when no computer name was typed. It now explains what to do, and offers to restart as administrator for logs on this computer.
- **Connect as** failed with *already connected with another account* after you had first selected Connect with your own account. Trace Lens now tries the computer's full DNS name, short name and IP address by itself.
- Sign-in errors now open a message instead of only showing a line of text in the folder list. The message explains Remote UAC when a local account is accepted but cannot read the admin shares.
- The sign-in dialog's password is now read correctly when Windows returns it in protected form.
- **Connect as** keeps its label in a narrow window, and Ctrl+Enter in the computer name box selects it.
- The start page now fills the whole window right after you return to it.

## Trace Lens 1.3.1

Trace Lens 1.3.1 gives Trace Lens a sharper Windows 11 and Windows Server 2025 look that is easier to read in long sessions. Features and settings work exactly as in 1.3.0.

- **Striped rows**: every other row has a faint stripe, so your eye stays on the line across wide logs.
- **Colour bars**: errors and warnings get a red or amber bar at the left edge as well as the tint. Highlight rules show their own colour there.
- **Clearer timestamps**: the date is dimmed and the time is bright, because the time is what changes from row to row.
- **More room**: Standard row spacing is a little taller, and the detail pane shows the message in a slightly larger font.
- **Higher contrast**: secondary text is darker in light mode and brighter in dark mode, and cards stand out more from the window background.
- **New start page**: a larger title with the version, a soft accent glow and coloured icon tiles for each log folder: blue for ConfigMgr, teal for Intune, purple for Windows and orange for your own folders.

![Trace Lens 1.3.1 in the dark theme](docs/images/log-dark.png)

*The dark theme with highlight rules, line numbers and a linked error code.*

## Trace Lens 1.3.0

Trace Lens 1.3.0 reads Windows Update ETL logs, lets you connect to other computers with another account, and adds your own highlight colours, line numbers, a Home button and clickable error codes. The MSI upgrades every earlier version in place.

### New in 1.3.0

- **Windows Update ETL logs**: open `WindowsUpdate.*.etl` from `C:\Windows\Logs\WindowsUpdate` directly, without `Get-WindowsUpdateLog`. Each event shows its time, thread, component and message. Browse logs lists the folder on this and remote computers, together with `ReportingEvents.log`. Other ETL files open too when Windows can decode them.
- **Home button**: the house at the far left of the toolbar (Alt+Home) shows the start page while your logs stay open. **Back to** *file name*, Esc or Home again returns to them.
- **Connect as**: in Browse logs, connect to a server or client with another account through the Windows sign-in dialog, with no Run as and no extra session. The account is used for that computer only. **Remember my credentials** keeps it in Windows Credential Manager.
- **Auto-merge spanned logs**: opening one part of a split log also merges the others by time: `X.lo_`, dated copies such as `AppEnforce-20261104-101500.log`, `CbsPersist_*.log` next to `CBS.log` and every `WindowsUpdate.*.etl`. On by default under Settings > Opening logs, and switchable in Browse logs.
- **Error codes as links**: codes in the detail pane message are underlined. Select one, or a card under *Codes in this entry*, to open Error lookup with it.
- **Highlights**: your own rules with a label, a text or regex match and a colour, under the new Settings > Highlights tab. Matching rows get the rule's colour. The **Highlights** filter shows the rows of one rule, F7 and Shift+F7 jump between them, and right-click > **Highlight** *component* starts a rule from a row. **Add examples** gives five ready-made rules.
- **Line numbers**: a Line column with the line where each entry starts in its file, or the event number for ETL. **Ctrl+G** goes to a line. The detail pane shows it too.

![The Highlights tab in Settings](docs/images/highlights.png)

*Highlight rules in Settings > Highlights.*

### Improvements in 1.3.0

- The Open dialog also lists `.etl` files, and the MSI adds Trace Lens to Open with for `.etl`.
- Recent files remember the file you opened, so reopening it picks up parts written since.
- The detail pane shows the highlight label of the selected row.
- Settings has three tabs: Settings, Highlights and About. Keyboard shortcuts in About include the new keys.

## Trace Lens 1.2.2

Trace Lens 1.2.2 gives Trace Lens a new 1980s-style logo: a synthwave sun setting over a neon grid. Logs open, read and filter exactly as in 1.2.1, and the MSI upgrades every earlier version in place.

- **New logo**: on the exe and MSI icon, in the title bar and taskbar, on the start page and in About. Each icon size from 16 px to 256 px is drawn for its size, so the logo stays sharp in Explorer, the Start menu and Programs and Features.
- **Logo for app catalogs**: `TraceLens-logo-512.png`, a 512 × 512 px PNG, comes with the release for the app icon in Intune, the Company Portal and Software Center.

## Trace Lens 1.2.1

Trace Lens 1.2.1 fixes an error after changing the log text size and names the developer in About. Everyone on 1.2.0 should upgrade.

- **Fixed**: changing **Log text size** in Settings and going back to the log view showed an error message, and parts of the toolbar stopped drawing.
- **Developer and publisher**: About shows "Developed by Daniel L. Baldissera". The exe and the MSI now name Daniel L. Baldissera as company and publisher, so Programs and Features shows him as the publisher.
- **Magic numbers**: Error lookup recognises a few well-known magic numbers, such as `0xDEADBEEF`, `0xBAADF00D` and `0xCAFEBABE`, and says that they are not Windows errors.
- **For the curious**: something new is hidden in Trace Lens.

## Trace Lens 1.2.0

Trace Lens 1.2.0 finds ConfigMgr, Intune and Windows logs for you, on this computer or another one, and adds a Settings and About page. The MSI upgrades 1.0.0 and 1.1.0 in place.

### New in 1.2.0

- **Browse logs** (Ctrl+B): a built-in log browser with the log folders on the left and their files on the right, newest first. You can filter by name, sort, pick several files and open or merge them.
- **Automatic log discovery**: finds the ConfigMgr site server logs (from the registry or the default install folder), plus management point, distribution point, site setup, console, client, client setup, task sequence and software update point logs. It also finds Intune Management Extension logs and Windows servicing, setup, debug and Temp installer logs.
- **Log folders on the start page**: each folder found is shown as a card with its number of logs and when it was last written.
- **Another computer**: type a name in Browse logs and select Connect. Trace Lens finds the same logs through the admin shares and the `SMS_<site code>` and `SMS_DP$` shares.
- **Rolled-over history**: opening `X.log` from Browse logs also opens `X.lo_` and merges them by time. This is on by default.
- **Active files**: a green dot marks logs written in the last 10 minutes.
- **Settings** (Ctrl+,): theme (System, Light, Dark), log text size, row spacing, row tint, Live at start, rolled-over history, reopen the last logs, your own log folders, clear recent files and reset.
- **About**: version, build date, .NET Framework, Windows, process, program and settings locations, with **Copy details** for support tickets, plus supported formats and keyboard shortcuts.
- **System theme**: with Theme set to System, Trace Lens switches when Windows switches between light and dark.

### Improvements in 1.2.0

- The theme button in the toolbar is replaced by the Settings button. The theme is now under Settings > Appearance.
- The Date / time and Thread columns size themselves to the log text size.
- Folder shortcuts on the start page are replaced by the discovered log folders.

## Trace Lens 1.1.0

Trace Lens 1.1.0 brings a redesigned interface in the Windows 11 and Windows Server 2025 style, with light and dark themes. It also speeds up everyday log work with a start page, recent files, right-click actions on rows and keyboard jumps between errors.

Reading, filtering, merging, live tail and error lookup work as in 1.0.0. Logs open the same way, and the MSI upgrades 1.0.0 in place.

### New in 1.1.0

- **Fluent design**: rounded cards, new line icons, and Segoe UI Variable and Cascadia Mono where Windows has them.
- **Light and dark themes**: follow the Windows app mode at first start. Switch with the moon or sun button. On Windows 11 and Server 2025 the title bar matches the theme.
- **Start page**: Open logs, shortcuts to the ConfigMgr, Intune Management Extension and Windows log folders, and recent files.
- **Recent files**: the last ten files or merged sets, from the start page or the clock button next to Open.
- **Drop zones**: dragging files over the window offers Open or Merge in.
- **New log list**: severity icons, tinted error and warning rows, resizable columns, range selection with Shift+click or drag, Ctrl+A, and a slim scrollbar.
- **Right-click menu on rows**: copy rows or only the message text, show only this thread or component, hide earlier or later rows, look up the first error code, and clear filters.
- **Error navigation**: F8 and Shift+F8 jump to the next and previous error.
- **Merge shortcut**: Ctrl+Shift+O merges more files into the open view.
- **Find position**: the search box shows where you are, for example 18 / 2,215.
- **Code cards**: failure codes get a red bar and success codes (0, 3010, 1641) a green one.
- **Live indicator**: the Live button flashes when new lines arrive.
- **Remembered window**: size, position and theme are kept between sessions.

### Improvements in 1.1.0

- Find highlights the matching text inside each row, instead of making the whole row bold.
- The message pane shows a scrollbar only when the text needs one.
- In a narrow window, toolbar labels collapse to icons and the severity filters to their counts.
- Loading shows a progress card in the list and a progress line in the status bar.
- The detail pane lays out time, delta, component, thread, source and log file as labelled fields that wrap.
- File name, size, format and encoding moved to the status bar.

## Install and upgrade

LogVice needs Windows 10, Windows 11 or Windows Server 2016 or later. It runs on the .NET Framework that comes with Windows: 4.8 or 4.8.1, or 4.6.2 on Windows Server 2016.

| Package | How to upgrade from an earlier version |
| --- | --- |
| LogVice.msi | Run the 3.6.0 MSI. It replaces Trace Lens or an earlier LogVice in place, with no uninstall needed |
| LogVice.exe (portable) | Delete TraceLens.exe and use LogVice.exe. Your settings are copied on first start |

| MSI setting | Value |
| --- | --- |
| Install command | `msiexec /i LogVice.msi /qn` |
| Uninstall command | `msiexec /x {0F507A6A-2AC1-4995-81B4-683F18DA5629} /qn` |
| Product code (3.6.0) | `{0F507A6A-2AC1-4995-81B4-683F18DA5629}` |
| Product code (3.5.0) | `{BA65557A-5200-416F-A49D-E3927549D40C}` |
| Product code (3.4.1) | `{B4D18453-4696-4C65-ABDA-E7F1E02FD02E}` |
| Product code (3.4.0) | `{4B775112-1C92-4092-89E0-077973CB8E29}` |
| Product code (3.3.1) | `{21260890-8AF3-4B90-9E11-E0B87E6DADCE}` |
| Product code (3.3.0) | `{DC3FC846-A8D0-4A07-BEBD-07CF500A54A4}` |
| Product code (3.2.0) | `{BAA57409-6014-4D59-97E9-1DFCBD0174BE}` |
| Product code (3.1.1) | `{2AA1FE04-A016-4E5D-B6D1-ACC614C4E80F}` |
| Product code (3.1.0) | `{144DFFE8-2FFE-4BCE-900F-62DD664FE194}` |
| Product code (3.0.1) | `{4F15E3B9-ABFE-4187-984C-561AECF8BCA0}` |
| Product code (3.0.0) | `{C8E2EC3A-AB9B-4E4C-8C37-052DC764CF5B}` |
| Product code (2.2.0) | `{60035680-64E9-461A-83FB-89EC7F4656F8}` |
| Product code (2.1.0) | `{2C868B46-2894-45E7-8AF2-E4E7F2479A98}` |
| Product code (2.0.3) | `{8FCC9B1E-38D7-4F37-8837-BABB53695AF3}` |
| Product code (2.0.2) | `{BF7D840B-7789-4B37-AAE5-B0B1A78380EE}` |
| Product code (2.0.1) | `{0EF13C5B-E19D-44F6-940C-94D37FB65E1A}` |
| Product code (2.0.0) | `{34EAA767-3B0B-4EAD-825C-7DB0C33F69FC}` |
| Product code (1.5.6) | `{3287F79C-BE69-4FF5-823D-564678B829C3}` |
| Product code (1.5.5) | `{BC1C2600-3FA3-4AA7-8AF7-576F60674AB7}` |
| Product code (1.5.4) | `{A9263E20-7EF1-4668-898D-60331A11E33D}` |
| Product code (1.5.3) | `{E356B345-5FFA-47BF-BCBE-EE9668F28AB1}` |
| Product code (1.5.2) | `{4050591A-C0F1-4E84-894A-B8D08AA798B6}` |
| Product code (1.5.1) | `{6F8A9909-3D0A-40F6-9C43-8E3FA7DD7BFD}` |
| Product code (1.5.0) | `{902113B3-B6C9-45F4-8F0D-EB8CC84629A5}` |
| Product code (1.4.0) | `{2BDC8F66-2461-46EE-AA50-3264BCC5F34A}` |
| Product code (1.3.2) | `{77F03080-EDFC-44B9-B5E7-BE515EA07AEE}` |
| Product code (1.3.1) | `{4CFC072C-7DFE-495D-83AF-FDC1AE6C5ADC}` |
| Product code (1.3.0) | `{BBB6D56A-70EA-4204-BE06-B39B1FCDAB9A}` |
| Product code (1.2.2) | `{1AEEEE9B-99DD-42C2-B89D-C6721D4AA191}` |
| Product code (1.2.1) | `{AD33FC84-7300-4A04-9843-26F4B612369E}` |
| Product code (1.2.0) | `{BB0FE663-359D-47D1-B304-0FC63FAF5447}` |
| Product code (1.1.0) | `{31C5B03F-FBA5-4C65-9FBF-B4035CF890E0}` |
| Upgrade code (all versions) | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` |
| Publisher | Daniel L. Baldissera (from 1.2.1) |
| Install context | System, per machine |
| Restart | Not needed |

In Intune or ConfigMgr, add 3.6.0 as a new app that supersedes the earlier version and detects the new product code. Devices then upgrade without an uninstall step.

## Known limitations

- The exe and MSI are unsigned. SmartScreen warns on downloaded copies, and AppLocker or WDAC need them signed with your own certificate.
- Browsing another computer needs an administrator account on it and file sharing (SMB) to it. LogVice does not read that computer's registry, so ConfigMgr installed outside the default folder is found only through its `SMS_<site code>` share.
- Merging sorts by the local time written in each log, so logs from computers in different time zones can interleave out of order.
- Logs are held in memory, about two to three times their size on disk.
- Live tail checks the files once a second. It stops updating while a remote computer or share is offline.
- On Windows 10 and Server 2016 to 2022 the title bar keeps the system colours, and the interface uses Segoe UI and Consolas.
- Windows Update traces from Windows Server 2016 and Windows 10 1607 and earlier need Microsoft symbol files and cannot be decoded. LogVice says so. Run `Get-WindowsUpdateLog` and open the `WindowsUpdate.log` it writes instead.
- ETL files are read once and are not followed by Live. Select Reload to read them again.
- Event log channels on another computer are not followed by Live. Select Reload to read new events. Reading them needs the firewall rule group Remote Event Log Management on that computer.
- An .evtx file from another computer is shown with the event texts installed on this computer. Events from a provider that is not installed here show their values instead of the full text.
- Connect as uses one account per computer name. If you already have a mapped drive to that computer with another account, use its full DNS name or IP address.

## Version history

| Version | Summary |
| --- | --- |
| 1.5.4 | New app icon, an icon of its own for log files, icons drawn as vectors |
| 1.5.3 | What's new bar after an update, About > What's new, release notes in the Update dialog, winget manifests |
| 1.5.2 | Install updates from LogVice: download from GitHub, check against SHA256SUMS.txt, install and reopen |
| 1.5.1 | Faster loading, parallel reading of several logs, parallel filters and Find, Follow an item about 5 times faster, automatic tests |
| 1.5.0 | Follow an item through every client log; update check with Update button and ADMX policy; releases built by GitHub Actions |
| 1.4.0 | New name LogVice (was Trace Lens); Windows event logs: live channels, remote computers and .evtx files; settings carried over |
| 1.3.2 | Theme button, administrator prompt for protected logs, Connect as fixes, a new secret |
| 1.3.1 | Sharper, easier-to-read look: striped rows, colour bars, clearer timestamps, larger detail text, new start page |
| 1.3.0 | Windows Update ETL logs, Home button, Connect as, auto-merge of spanned logs, error codes as links, highlight rules and line numbers |
| 1.2.2 | New 1980s synthwave logo on the icon, window, start page and About; 512 px PNG for app catalogs |
| 1.2.1 | Fix for changing the log text size; developer and publisher named; magic numbers in Error lookup |
| 1.2.0 | Browse logs with automatic ConfigMgr, Intune and Windows log discovery, on this or another computer; Settings and About |
| 1.1.0 | Fluent redesign with light and dark themes, start page, recent files, drop zones, right-click actions and F8 error navigation |
| 1.0.0 | First release: CMTrace, SMS trace, CBS and plain text logs, background loading, merge by time, filters, find, live tail, error lookup, and the portable exe, MSI and PowerShell script |
