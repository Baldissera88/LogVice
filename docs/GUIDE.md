# LogVice guide

This guide explains LogVice one task at a time. It is written for a ConfigMgr or Intune admin who has not used LogVice before. For a quick start, see the [README](../README.md).

All logs, names and computers in the pictures are made up.

**Contents**

- [The window](#the-window)
- [The new layout](#the-new-layout)
- [Check this PC](#check-this-pc)
- [Opening logs](#opening-logs)
- [Browse logs](#browse-logs)
- [Collect logs](#collect-logs)
- [Event logs and ETL traces](#event-logs-and-etl-traces)
- [Finding and filtering](#finding-and-filtering)
- [Error timeline](#error-timeline)
- [Error codes](#error-codes)
- [Bookmarks and notes](#bookmarks-and-notes)
- [Compare two logs](#compare-two-logs)
- [Follow an item](#follow-an-item)
- [Findings](#findings)
- [Saved views](#saved-views)
- [Names for Intune IDs](#names-for-intune-ids)
- [Watch window](#watch-window)
- [Saved sessions and Back and Forward](#saved-sessions-and-back-and-forward)
- [Copy for ticket](#copy-for-ticket)
- [Export](#export)
- [JSON Lines logs](#json-lines-logs)
- [Themes and Settings](#themes-and-settings)
- [Open LogVice from scripts, TrackVice or PolicyVice](#open-logvice-from-scripts-trackvice-or-policyvice)
- [Keyboard shortcuts](#keyboard-shortcuts)
- [Updates, policies and deployment](#updates-policies-and-deployment)
- [Privacy](#privacy)
- [Troubleshooting](#troubleshooting)

## The window

![The LogVice window](images/main-vice.png)

| Part | What it does |
|---|---|
| Header | The title, and under it what is open. Then the buttons: Back, Forward, Start, Open, Views, Browse, Follow, Live, Watch, Save, Reload, Lookup, the theme button, Settings and Help. In a narrow window the less used buttons move into a **More** menu |
| Counts | Entries, errors, warnings and information. Select a box to show or hide those rows. **Entries** shows all rows again. A **Bookmarks** box appears when you have bookmarks, and a **Findings** box when LogVice found known problems (see [Findings](#findings)). The find box is on the same row, with buttons for the previous and next match and error |
| Findings panel | At the right of the list, with F6. It lists the known problems LogVice found in the open logs. See [Findings](#findings) |
| Error timeline | A thin strip under the counts that shows when the errors and warnings happened. See [Error timeline](#error-timeline) |
| Filter row | The filter text, **Exclude**, the regex button, components, highlights, thread, any time limits and **Clear filters** |
| Log list | One row per entry: severity, line number, message, component, date and time, thread and log file. Error rows are red and warning rows are yellow. A bookmark shows as a ribbon and a note as a bubble in the margin. Drag a column edge to change its width; double-click the edge to reset it |
| Detail pane | Under the list. It shows the selected row in full, its note, and the error codes in it |
| Status bar | A message on the left. On the right the number of entries, the files, their size and the LogVice version. When a new version is out, a note with **Install** |

The **Live** button follows the open logs while they are written. It flashes when new lines arrive. When a log is replaced by a new file, LogVice reads it again. When a log is deleted, the status bar says so and Live waits for it. **Reload** (F5) reads the files again. Live, Watch, Save and Reload are grey while no log is open.

The detail pane shows the time, the time since the previous row, the component, the thread (also in hex), the log file and the highlight rule. Its buttons filter by this thread or component, hide earlier or later rows, copy the row, and copy it for a ticket.

![The detail pane with a decoded error code](images/detail-vice.png)

## The new layout

LogVice 3.0 has a second layout beside the classic one. It is optional. LogVice starts in the classic layout, which is unchanged, and you only see the new one when you choose it. LogVice remembers your choice.

![The new layout](images/new-layout-vice.png)

| Part | What it does |
|---|---|
| Sidebar | **Home**, **Logs**, **Findings**, **Views**, **Browse** and **Recent**, and **Follow**, **Compare**, **Collect** and **Lookup** under Tools. **Settings** and **Help** are at the bottom. A number shows the errors in Logs and the findings in Findings |
| Top bar | Back and Forward, **Open**, the open logs as a breadcrumb, one search box that opens the command palette, **Live**, **Watch**, **Save** and the theme button |
| Logs | The log list with the counts, the error timeline, the filters and the detail pane. These are the same ones as in the classic layout, with the same keys |
| Home | The installed version and the update check, what is open, the findings at a glance, your recent logs and your views, and the folders found on this PC |

![Home in the new layout](images/new-home-vice.png)

**Turn it on.** Select **Try the new UI** on the start page, or Help > **Try the new layout**, or Settings > **Appearance** > **Layout**, or type "layout" in the command palette. **Turn it off.** Select **Classic layout** on Home, or use Settings, Help or the command palette. Switching reads nothing again, and your logs, filters, bookmarks and the selected row stay as they are. For one run only, use `--layout new` or `--layout classic`.

**Command palette.** Ctrl+K or Ctrl+P opens it in both layouts. Type to find a log in the open logs, an action, a view, a recent file or a setting, move with Up and Down, open with Enter and close with Esc. It shows the keys of the commands.

![The command palette](images/new-palette-vice.png)

**Keys.** Alt+1 to Alt+6 go to Home, Logs, Findings, Views, Browse and Recent, and Alt+Home goes to Home. Ctrl+B folds the sidebar to icons and opens it again. In the classic layout Ctrl+B still opens Browse. All other keys are the same in both layouts, see [Keyboard shortcuts](#keyboard-shortcuts).

**Narrow windows.** Under about 1000 pixels the sidebar folds to icons by itself, and the top bar keeps the most used buttons. `--fold` starts with the sidebar folded.

![The new layout with the sidebar folded](images/new-folded-vice.png)

![The new layout in a narrow window](images/new-narrow-vice.png)

**Policy.** Administrators can fix the layout for everyone with the policy **Layout of the LogVice window** (`Layout`, Classic or New). LogVice then uses that layout, ignores `--layout`, and shows no button, menu entry or setting to change it. See [Deploy with Intune or ConfigMgr](#deploy-with-intune-or-configmgr).

## Check this PC

Select **Check this PC** on the start page, or type "check" in the command palette (Ctrl+K). From a script: `LogVice.exe --check-pc`.

![The answer after Check this PC](images/check-vice.png)

LogVice opens this PC's ConfigMgr, Intune and Windows logs from the last 7 days, merges them by time and shows [What happened](#what-happened-and-explain-this-line) on top: what failed, the most likely cause and what to check.

- **What it reads.** The logs of the five built-in views with their rolled-over parts, and the System and Application event logs. Windows Update ETL traces are left out, because they are slow to read. Rows older than 7 days are not loaded.
- **What it could not read.** It never asks for anything first. When some logs need administrator rights, a line above the list says how many, with **Restart as administrator**, which runs the check again. At most 60 files and 200 MB are read, and the line names what was left out.
- **When nothing is wrong** it says so with the period, for example "No problems found in 12 logs from the last 7 days." When some logs could not be read, it says that not all logs were checked.
- **Nothing is changed or sent.** The logs are opened read-only and stay on this PC. A check is not added to Recent.

## Opening logs

1. Press Ctrl+O, or select **Open** and **Open files**. Pick one or more files.
2. LogVice reads them in the background. A progress line shows in the status bar. A 500 MB log opens without freezing the window.
3. With more than one file, LogVice merges the rows by time. The **Log file** column says which file each row came from.

Other ways to open logs:

- **Drag and drop.** Drop files on the window. Hold Ctrl while dropping to merge them into what is open. The window offers **Open** or **Merge in** when you drag over it.
- **Merge in.** Ctrl+Shift+O, or **Open > Merge in**, adds more files to what is open.
- **Rolled-over parts.** ConfigMgr and Windows roll logs over into `.lo_` files and dated copies. With **Auto-merge** on (Settings > Reading), LogVice adds those parts by itself: `.lo_`, dated copies, `CbsPersist_*` and `WindowsUpdate.*.etl`.
- **Recent.** **Open > Recent files** and the **Recent** list on the start page hold the logs and sessions you opened. Search the list, and pin an entry from its menu to keep it at the top.
- **Collect and compare.** **Open > Collect logs** and **Open > Compare two logs** have their own sections below: [Collect logs](#collect-logs) and [Compare two logs](#compare-two-logs).
- **Demo logs.** **Open > Try with demo logs** opens made-up ConfigMgr, Intune and agent logs of the laptop CONTOSO-LT0417. Nothing on your PC is read.
- **Wildcards.** From the command line, `LogVice.exe "C:\Windows\CCM\Logs\CcmExec*.lo*"` opens every match.

Files are opened read-only with full sharing, so clients keep writing and rolling them.

A small chip after the headline shows the installed version and a dot for the update check. Point at it for the full line; select it to open Settings > Updates. When a newer version is ready, a slim bar under the headline offers **Update** and **What's new**. See [Updates](#updates).

![The start page](images/start-vice.png)

## Browse logs

Select **Browse** (Ctrl+B) to find logs without knowing where they are.

1. Pick a folder on the left. The files in it show on the right, newest first.
2. Select one file, or hold Ctrl or Shift to select several.
3. Select **Open**, or double-click a file. With a log already open, **Merge in** adds the files to it.

To browse another computer, type its name in the box at the top and select **Connect**. LogVice reads its admin shares. Select **Connect as** to use another account, so you need no Run as or second session. Browsing another computer needs an administrator account on it and SMB access.

![Browse logs](images/browse-vice.png)

Browse logs looks in these places, on this computer and, through the admin shares and the event log service, on other computers:

| Group | Folders |
|---|---|
| ConfigMgr | Site server and management point logs (from the registry or the default folder), `SMS_<site code>` shares, distribution point `SMS_DP$\sms\logs`, site setup, console `AdminUILog`, client `CCM\Logs`, `ccmsetup\Logs`, task sequence `SMSTSLog`, WSUS `LogFiles` |
| Intune | `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` |
| Windows | `C:\Windows\Logs\WindowsUpdate` (ETL), `SoftwareDistribution\ReportingEvents.log`, `C:\Windows\Logs` (CBS, DISM), Panther, `$WINDOWS.~BT`, `debug`, `Temp` |
| Event logs | Common event log channels, and every channel that has events |

Add your own folders, for example a share with collected logs, under Settings > Folders. To copy the logs of a computer into one zip, select **Collect logs** at the top of Browse logs.

## Collect logs

Collect logs copies the logs of this PC, or of another computer, into one zip. Use it when you have to send logs to someone, or attach them to a ticket, and do not want to hunt for the folders.

![Collect logs](images/collect-vice.png)

1. Select **Open > Collect logs**, **Collect logs for a case** on the start page, or **Collect logs** in Browse logs.
2. Leave **Computer** empty for this PC. To collect from another computer, type its name. LogVice reads its admin shares, like Browse logs. To use another account, connect to the computer in Browse logs first.
3. Choose the **Time range**: everything, or the last day, 7 days or 30 days. Files are chosen by the time they were last written. Event logs are always taken whole.
4. Switch off what you do not need. Each kind shows how many files it holds and their size.
5. Select **Collect** and choose where to save the zip. The name is `<computer>-logs-<date>-<time>.zip` in Documents. A progress bar shows the work, and **Cancel** stops it. The window stays usable.

| Kind | What it takes |
|---|---|
| ConfigMgr client logs | `C:\Windows\CCM\Logs` and `C:\Windows\ccmsetup\Logs` |
| Intune Management Extension logs | `C:\ProgramData\Microsoft\IntuneManagementExtension\Logs` |
| Windows Update traces | The `.etl` files in `C:\Windows\Logs\WindowsUpdate` |
| CBS and DISM logs | `C:\Windows\Logs\CBS` and `C:\Windows\Logs\DISM` |
| Setup and upgrade logs | `C:\Windows\Panther` and `C:\Windows\Logs\MoSetup` |
| Task sequence logs | `smsts*.log` and the `SMSTSLog` and `_SMSTaskSequence` folders |
| Windows event logs | Application, System and the MDM, app deployment, Autopilot and Windows Update logs, as `.evtx` files. On this PC they are exported with `wevtutil`. On another computer the `.evtx` files are copied from its admin share. A log that is not there is named in the summary |
| MDM diagnostics report | Only on this PC, and only when `MdmDiagnosticsTool.exe` is there: the report for enrollment, provisioning and Autopilot. It is off until you switch it on |

Nothing on the computer is changed. Files that are in use are copied as they are at that moment. The zip has a folder for each kind, with the folder structure under it, and a file `LogVice-collect.txt` that lists what was collected, what was left out and why, the computer, the time and the LogVice version.

![Collect logs: the result](images/collect-done-vice.png)

When it is done:

- **Open the zip in LogVice** unpacks the logs into your Temp folder and opens them merged by time. At most 300 logs are opened.
- **Open folder** shows the zip in Explorer.
- Some folders need administrator rights. LogVice leaves them out, names them, and offers **Restart as administrator**. Collect again after that.

## Event logs and ETL traces

In Browse logs, the **Event logs** group has two entries:

- **Common event logs**: Application, System, Security, Setup, Intune MDM, Entra (AAD), device registration, Autopilot, provisioning, Windows Update, BITS, Group Policy, BitLocker, Defender, AppLocker, Code Integrity, AppX deployment, PowerShell, Task Scheduler, WMI and WinRM.
- **All event logs**: every channel that has events.

Select one or more channels and open or merge them. Each event becomes one row:

| Column | Shows |
|---|---|
| Message | `[Event ID]` and the event text |
| Severity | Critical and Error as errors, Warning and audit failures as warnings |
| Component | The event provider |
| Thread | The thread ID of the event |
| Line | The record ID. Ctrl+G goes to a record |
| Source (detail pane) | Event ID and task category |

Live view follows channels on this computer. Reading another computer's event logs uses its event log service, so the firewall rule group *Remote Event Log Management* must be enabled there. Connect as works for event logs too.

**Windows Update ETL logs** (`WindowsUpdate.*.etl` in `C:\Windows\Logs\WindowsUpdate`) are decoded with the event information Windows has on this computer. Open several parts together to get the whole history. On Windows Server 2016 and Windows 10 1607 and earlier, run `Get-WindowsUpdateLog` instead, because those traces need Microsoft symbol files.

## Finding and filtering

| To do this | Do this |
|---|---|
| Find text | Ctrl+F, type. The match is marked in the rows. F3 or Enter goes to the next match, Shift+F3 to the previous one |
| Jump between errors | F8 and Shift+F8 |
| Show only rows with some text | Type in the filter box |
| Hide rows with some text | Type the text, then select **Exclude** |
| Use a regular expression | Select the `.*` button, then type the pattern |
| Show or hide a severity | Select the Errors, Warnings or Info box at the top. **Entries** shows all again |
| Show one component | Pick it in **All components**, or select **Only this component** in the detail pane |
| Show one thread | **Only this thread** in the detail pane, or type a thread number in the **Thread** box of the filter row |
| Limit by time | Select a row, then **Hide earlier** or **Hide later** in the detail pane. A time limit shows in the filter row. Select it to remove it |
| Go to a line | Ctrl+G |
| Remove every filter | **Clear filters** |

**Highlights** colour rows with your own rules. A rule has a label, a match (contains, or a regular expression) and a colour, for example *Detection*, *Download* or *Exit code*. Rows that match get the colour. The **Highlights** button in the filter row lists the rules: pick one to show only its rows. F7 and Shift+F7 jump between highlighted rows. Add, edit, order and remove rules under Settings > Highlights.

![Highlight rules in Settings](images/settings-highlights-vice.png)

## Error timeline

The strip under the counts shows when the errors and warnings are in the rows you see now. Each bar is a slice of time. Red is errors and yellow is warnings, stacked, and the busiest slice is the full height. The first and last time are at the edges.

![The error timeline, with a time range chosen](images/timeline-vice.png)

| To do this | Do this |
|---|---|
| See what is in a slice | Point at a bar. The tip shows the time range and the counts |
| Jump to it | Click a bar. LogVice selects its first error, or its first warning, or its first row |
| Show only that time | Drag over the bars. A time limit shows in the filter row, and the list holds only those rows |
| Show all times again | Press Esc, or select **Clear filters**, or select the time limit in the filter row |
| See where the selected row is | The line in the strip marks the time of the selected row |

The strip follows your filters, so filter to one component and it shows only that component's errors. It is hidden for logs that have no times, such as plain text without timestamps. Turn it off under Settings > Log list > **Show the error timeline**.

When the open logs cover more than one day, the **From** and **Until** buttons of a time limit show the date as well as the time.

## Error codes

LogVice explains HRESULT, Win32, MSI, Windows Update and ConfigMgr codes.

1. Select a row. A code in the message, such as `1603` or `0x87D00324`, is a link.
2. The detail pane lists the codes in the row, with what each means and, for the common ones, what to do next. A code that is an exit code is also shown as an HRESULT.
3. Select the link to open **Error lookup** with that code.

**Lookup** (Ctrl+L) opens Error lookup for any code. Type a hex HRESULT (`0x87D00324`), a signed decimal as ConfigMgr prints it (`-2016410844`) or a Win32 or MSI exit code (`1603`). A code outside the built-in table is looked up in the Windows message tables on this computer.

![Error lookup](images/lookup-vice.png)

## Bookmarks and notes

Mark the rows that matter while you read, and say why.

![A bookmark ribbon, a note bubble and the note in the detail pane](images/bookmarks-vice.png)

| To do this | Do this |
|---|---|
| Bookmark the selected rows, or remove their bookmarks | Ctrl+F2, or **Bookmark** in the row menu |
| Go to the next or previous bookmark | F2 and Shift+F2 |
| Add or change a note | Ctrl+Shift+M, or **Add note** in the row menu. A note is one line to a few lines |
| Change or remove a note | **Edit** or **Remove** on the note above the message in the detail pane |
| Show only the bookmarked rows | Select the **Bookmarks** box above the list. Select it again to show every row |

A bookmark shows as a ribbon in the margin of the list, and a row with a note as a bubble. A note makes the row a bookmark. A row needs a line number to be bookmarked.

Bookmarks and notes belong to the logs you have open. They are kept in memory and saved in a [session](#saved-sessions-and-back-and-forward), so save a session to keep them. The note box says so: *Saved with the session.* They are lost when you open other logs, unless you saved them. Older sessions still open.

[Copy for ticket](#copy-for-ticket) and the [HTML report](#export) put each note under its row. **Save > Copy bookmarked rows for ticket** copies only the bookmarked rows, with their notes.

## Compare two logs

Compare two logs lines up a log from a PC where it works (A) with a log from a PC where it fails (B), and shows what is different.

![Two logs compared](images/compare-vice.png)

1. Select **Open > Compare two logs**. Or open the menu of a recent entry on the start page and select **Compare with**, to use that entry as log A.
2. For each of **Log A** and **Log B**, select **Choose** and pick a log file, the logs open now, or a recent entry. A side can be several logs, which are merged by time first.
3. Select **Compare**. LogVice reads both and lines them up. **Cancel** stops it.

![Choosing the two logs](images/compare-form-vice.png)

The list that opens has one row for each step of the comparison, in order, and a **Side** column:

| Side | Edge | Meaning |
|---|---|---|
| Only in A | Green | The row is in the log that works and not in the one that fails |
| Only in B | Red | The row is in the log that fails and not in the one that works. This is usually what you look for |
| Both | None | The same row is in both logs |

The boxes above the list choose what shows: **All**, **Only differences**, **Only in A** and **Only in B**. LogVice opens on the first difference.

- **How rows are lined up.** By their message and severity, after taking out what always differs between two runs: times, dates, GUIDs, addresses, process and thread numbers, numbers of four digits or more, and temp file names. Exit codes and error numbers stay, so `exitcode: 0` and `exitcode: 1603` are different rows. The same text as an error in one log and as information in the other is a difference too.
- **Select a row** to see its lines in the detail pane. For a row that is in both logs you get both original lines, with their line numbers. For any other row you see its own line.
- **Find, the filters and Copy for ticket** work as usual. Copy for ticket says which log each row is from.
- **Large logs.** LogVice compares the first 200,000 rows of each log and says so. Very long stretches with nothing in common to line up on are shown as replaced, and the note says so.
- **Times.** The timeline and the time limits are off in a comparison, because the rows are in the order of the comparison and not by time.
- **Back to the logs** (or Alt+Left) returns to what you had open before. Opening other logs also ends the comparison.

## Follow an item

Follow an item shows every log line about one app, update or package, from every client log, in one timeline.

Press **Ctrl+I**, or select **Follow** in the header, **Follow an item** on the start page or in Browse logs.

1. LogVice lists what it can follow:
    - from the ConfigMgr client's WMI: applications, software updates, packages and programs, and configuration baselines
    - from the client logs: deployment types, updates and programs
    - from the Intune Management Extension logs: Win32 apps with their MSI product code, Store apps with their package identifier, remediations with their last result and output, and platform scripts
    - from Apps & features: every installed app, with its MSI product code when it has one. An app that Intune deploys is shown once, on the Intune app.
    - from the Office CSP (`HKLM\SOFTWARE\Microsoft\OfficeCSP`): the Microsoft 365 Apps that Intune installs, with *Installed*, *Installing* or *Failed, status 2250*. Intune does not use the Intune Management Extension for these, so they are not in its logs.
2. Pick one, or hold Ctrl or Shift to pick several. LogVice collects their IDs, such as the application and deployment type IDs, the update ID and KB number, the package ID, the MSI product code or the Store package identifier.
3. It searches every log in `CCM\Logs`, `ccmsetup\Logs`, `SMSTSLog` and the Intune Management Extension logs, including rolled-over parts. Content IDs and download job IDs it finds on the way (CAS, ContentTransferManager, DataTransferService, BITS) are followed too.
4. With **Also search Windows events** on, it also looks through the newest 50,000 events in Application, System, the MDM diagnostics log, AppX deployment and Windows Update, for example the Windows Installer events for an MSI.
5. The logs and event logs with matches open merged by time, filtered to the lines about those items. Clear the filter to see everything around them.

For Microsoft 365 Apps, and for an installed Microsoft 365 Apps, Microsoft Office or Office 16 Click-to-Run app, Follow also reads the Click-to-Run setup logs: `COMPUTERNAME-yyyyMMdd-HHmm.log` in `%windir%\Temp` and in your `%temp%` (on another computer, in `Temp` on its admin share). It reads the newest eight from the last 60 days, and shows their errors and warnings and the start and end of the install, even when a line does not name the app. Those lines open in one extra log, with the setup log's name at the end of each line. If nothing is found, the message says where LogVice looked. The status of the Office CSP is the error code: look it up with **Lookup** (for example 2250).

**Also find lines that only mention the name** also matches the item's display name, which catches lines without an ID but can include other items with similar names.

The idea, and the description of how it could work, came from [u/overlydelicioustea](https://www.reddit.com/user/overlydelicioustea/) on r/SCCM. Thank you!

In Browse logs, Follow an item works on the computer you are connected to, through its admin shares and WMI. Reading the client's WMI and the installed apps on another computer needs the Windows Management Instrumentation firewall rules on it, and its Windows events need the Remote Event Log Management rules. Without WMI, LogVice lists what it finds in the logs.

Intune does not write the names of remediations and platform scripts to the device, so they are listed by their policy ID, the ID you also see in the Intune admin center.

![Follow an item](images/follow-vice.png)

## Findings

LogVice knows a number of common problems in ConfigMgr, Intune and Windows logs. After a log is read, it looks through every row for them and lists what it found. A finding says what the problem is, what it usually means and what to check next, so you do not have to know that `0x87D1041C` is a detection problem or that `1603` hides its cause in another log.

![The Findings panel next to the log list](images/findings-vice.png)

1. Open one or more logs. The **Findings** box in the counts row shows how many problems LogVice found. It is not there when it found none.
2. Press F6, or select the **Findings** box, to open the panel at the right of the list. Press F6 again, or select the cross, to close it. Drag its left edge to change its width.
3. Read a card. It has the severity, how many times it happened, the first and last time, **What it means** and **Check next**.
4. Select **Show rows** to show only the rows of this finding. The filter row says *Finding: ...*. **Clear filters** shows every row again.
5. Select **Go to first**, or the card itself, to select the first row of the finding in the list.

When you select a row that is part of a finding, the detail pane shows a *Finding* line with its title. Select it to open the card. **Copy for ticket** and the HTML report add a Findings section for the findings that touch the rows they hold.

LogVice looks at all rows, not only the rows shown after a filter. It reads in the background, so the window stays usable, and with Live on it looks at new rows as they come. Rows that follow each other closely (within four lines or two seconds) count as one time. A finding holds at most 5,000 rows. Findings only read the rows. The rules are part of LogVice and cannot be edited. Turn the scan off under Settings > Reading > **Look for known problems**.

There are three severities. A **Problem** is a failure. A **Warning** is something that went wrong but is often tried again or can be harmless. A **Hint** is not a failure by itself.

| Finding | What it finds | Severity |
|---|---|---|
| MSI install failed with 1603 | Windows Installer stopped with the general fatal error 1603. The cause is in the MSI log | Problem |
| Another installation was in progress (1618) | Windows Installer was busy, so the install could not start | Warning |
| Restart needed, or a newer version is installed | The installer returned 3010, 1641 or 1638 | Hint |
| Install ended with an unexpected exit code | An install command ended with a code the deployment type does not list as a success | Problem |
| The app was not detected after a successful install | The installer succeeded and the detection method still did not find the app | Problem |
| Content download failed or was tried again | The client could not download the content of a deployment from a distribution point | Warning |
| No distribution point or boundary group for the content | No distribution point answered the request for content | Problem |
| Access denied (0x80070005) | Windows refused to read, write or run something | Warning |
| Not enough disk space (0x80070070) | Windows reported that the disk is full | Problem |
| An Intune app install timed out | The Intune Management Extension stopped waiting for a Win32 app install | Problem |
| A Win32 app was not detected after its install | The Intune Management Extension ran the install and the detection rule did not find the app (0x87D1041C) | Problem |
| An Intune app or policy download failed | The Intune Management Extension could not download an app, a script or a policy | Warning |
| A PowerShell script or remediation failed | A script that Intune ran ended with an exit code other than 0 | Problem |
| A task sequence step failed | A step of the task sequence ended with an error | Problem |
| A Windows update failed with 0x800f0922 | Servicing could not finish installing an update | Problem |
| The files for a Windows update were not found (0x800f081f) | Windows could not find the files for an update or a feature | Problem |
| A file is missing in the component store (0x80073712) | Servicing found a missing or damaged file in the component store | Problem |
| Damaged files in the Windows component store | Servicing found damaged or missing files and could not repair them | Problem |
| A certificate problem for the ConfigMgr client | The client could not get, check or use a certificate for the management point | Warning |
| A WMI error | A WMI query or provider failed, for example 0x80041001 or 0x80041013 | Problem |

A finding is a hint to where to look, not a verdict. A certificate message, for example, is normal on a site that uses HTTP only, which is why that finding is a Warning.

## What happened and Explain this line

LogVice reads the logs you opened and says what happened in a few lines, above the log list. It is a set of rules built into LogVice. They run on this PC and nothing is sent anywhere. A line that is wrong is worse than none, so LogVice names a code only when it is in its own tables, and says "Not in LogVice's tables" (with a link to Lookup) when it is not.

![What happened above the log list](images/main-vice.png)

- **The headline** has a dot (green for healthy, yellow for warnings, red for problems) and one sentence: the first problem, for example "Contoso Timesheet 4.2 failed to install. 2 other problems."
- **The rows** below it are the problems, ordered problems first, then warnings, then good news. Each has a time and one sentence. Select a row to go to its line. The whole text of a row is shown, so there is no tooltip. When rows do not fit, "and N more problems and warnings" counts them, with the notes counted apart: it opens Findings when they are in Findings, shows the lines of repeated codes, or else shows all rows in the panel, with scrolling. The time is the time alone when every row is from one day, has the date when they are not, and the year when the logs span more than one year. Rows of the same severity have the newest first; when the logs span more than 30 days, an older row says how long before the newest line it is. A code is shown with what it means, and updates that failed the same way are one row.
- **The first two problems** have more under the sentence, when there is room: **Most likely cause**, such as the custom action that failed in the installer's own log, or **Where it failed** when LogVice can only say where; the detection rule of an app that was not detected; **What to check**; and the links **Go to the line** (the line that says so) and **Open the MSI log** (the installer's log, merged into the list, read-only). When the logs do not say why, it says "LogVice can't tell the cause from these logs" and never guesses. With less room the panel shows less, down to the sentences alone.
- **What it reads:** app installs and what the detection said afterwards (ConfigMgr AppEnforce and Intune), task sequence steps, Windows Update and CBS, scripts and remediations, MDM commands, client health, Office click-to-run and MSI logs, errors that repeat, the first error with the three lines before it, long gaps and restarts, and Findings.
- **What counts as a failure:** an app is failed only when its last attempt failed; when an app failed and a later attempt worked, it is a warning with both times. A script, policy, download, software update or update scan that failed and later worked is one quiet note, "failed at 09:00 and worked at 10:00". They are matched on the same ID only. Exit codes 0, 1707, 3010 and 1641 are never failures (3010 and 1641 say a restart is needed, and an app that is only found after that restart is not called "not detected"). 1618 means another install was running: the client tries again by itself, so it is a warning, not a failure. After an uninstall, "not detected" is the goal; still detected is the problem.
- **Windows updates:** a KB is failed only when a line says that installing it failed (for example "Failed to install package", a package that "failed to be changed to the Installed state", or event 20 of Windows Update Client). A line that only names a KB together with an error is a warning, "An error was logged for KB…". A KB that installed later, in any of the open logs, is not failed. The advice for a code depends on the log it was found in.
- **Task sequences:** smsts.log and the files it was rotated to are read together, and each run says whether it finished, failed, or where the log ends.
- **Windows Setup:** setupact.log and setuperr.log give one row with the errors they logged. LogVice does not say whether Setup succeeded.
- **Copy summary** puts the story on the clipboard. The arrow folds the panel, and LogVice remembers it. It starts open when there are problems or warnings, and folded when all is healthy.
- **Settings > Log list > Show What happened above the log list** turns it off. The palette (Ctrl+K) has "Show/Hide What happened" and "Copy what happened".

**A log that repeats codes.** A code that repeats is a warning. When LogVice's tables know it as an error that matters it is a problem, but it still comes after failed installs and services. For a code that is not in the tables the row uses the words that the log writes after the code, when every line has the same words, and never a meaning of its own. When one log has more than three repeated codes they are one row, with the codes under it and **Show them**, which shows only their lines in the list (clear the filter to bring the rest back). An unknown code has one short line, "Not in LogVice's tables", and **Look up**.

![Repeated codes of an event log in one row](images/story-repeated-vice.png)

![The panel folded to one line](images/story-collapsed-vice.png)

It works the same in the new layout.

![What happened in the new layout](images/new-layout-vice.png)

### Explain this line

Right-click a row and choose **Explain this line**, or select it and press Ctrl+E, or use **Explain** in the detail pane or the palette.

![The Explain this line window](images/explain-vice.png)

The window shows where the line comes from, what it means, the codes in it with their names, which install, step or update it belongs to and what came of it, and what to check. **Look up** opens the code in Lookup, and **Go to that line** selects the row that matters. When LogVice has nothing specific to say, it says so.

**Windows event logs.** Open the Application, System, Windows Update Client or device management logs (Check this PC, Browse and Collect include them) and What happened reads them too. An event counts only when its provider and its ID both match. It uses Windows Installer events (the status of an install, as evidence, not as a guessed cause), Service Control Manager events (a service that failed, with the reason the event gives), restarts (an unexpected restart is a warning; a restart that something asked for is a note; a later start of the device ends "restart pending"), Windows Update Client events (attempts and codes), device management events (the policy or CSP path that failed), crashes of the Intune and ConfigMgr programs and msiexec, and DNS timeouts. Explain this line has a short text for each of these events and says "LogVice has no text for event N" for any other.

### Look for related logs

After a failed install, LogVice looks on this PC for the installer's own log, such as a verbose MSI log, so that it can name the cause. It looks in the folders of the logs you opened and, when those are this PC's live logs, in the usual log folders (Windows\Temp, CCM\Logs, the Intune log folder and your temp folder). It only reads files, never looks on a network share or an administrative share, and sends nothing anywhere. It runs in the background, and with Live on the result stays while the problem is the same. Turn it off with **Settings > Log list > Look for related logs**. Administrators turn it off for everyone with the policy **Turn off the search for related logs** (`DisableRelatedLogs`, DWORD 1).

The story reads only the rows of the open logs, in the background. Copy for ticket and the HTML report start with the problem and its cause, then the same section.

## Saved views

A view is a set of logs with a filter, a time limit and a Live setting, saved under a name. It saves you from opening the same four logs and typing the same filter each time you look at a failed app install. LogVice has five built-in views, and you can save your own.

![The Views menu](images/views-vice.png)

**Open a view**

1. Select **Views** in the header, or one of the buttons in the Views row of the start page.
2. Choose a view. LogVice looks for its logs on this PC, opens the ones it finds and sets its filter. A log that is not there is skipped, and the status bar says which.

Looking for the logs happens in the background, with a progress bar in the status bar, so a slow computer does not freeze the window. Ctrl+1 to Ctrl+9 open the first nine views in the order of the menu: the built-in views first, then yours.

When a computer other than this PC is open, a view reads its logs from that computer's admin shares (for example `\\PC0123\C$\Windows\CCM\Logs`). Open one of its logs first, for example from [Browse logs](#browse-logs), and then choose the view. A view with no logs of its own works on the logs that are open.

**The built-in views** cannot be changed, but **Copy** in Manage views makes a copy you can edit. File names may use `*` and `?`. LogVice takes the 20 newest files of each name.

| View | Logs | Rows |
|---|---|---|
| App install failures | The ConfigMgr client logs AppEnforce, AppDiscovery, AppIntentEval, CAS and ContentTransferManager, and the Intune logs AppWorkload and IntuneManagementExtension | Errors and warnings |
| Task sequence errors | Every smsts log in the places LogVice looks: the client log folder, `_SMSTaskSequence` and `SMSTSLog` | Errors |
| Windows Update problems | The Windows Update ETL traces, CBS, and the client logs WUAHandler, UpdatesDeployment and UpdatesHandler | Errors and warnings |
| Intune policy and scripts | IntuneManagementExtension, AppWorkload, AgentExecutor and HealthScripts, and the device management event log | Errors, warnings and information |
| Client health | ClientIDManagerStartup, CcmMessaging, LocationServices and CcmExec | Errors |

**Save your own view**

1. Open the logs and set the filter, the time limit and Live the way you want them.
2. Select **Views** and **Save the current view**.
3. Type a name. The logs, the filter text, the severities and the time limit are filled in from what is open. Change what you like, then select **Save**.

A view can also have a component, a thread, one highlight rule, and a limit such as *Only the last 4 hours*. The limit is counted back from the newest row of the logs, so it also works for logs that were written a while ago. The paths are saved with `%WINDIR%` and `%ProgramData%` where they start with those folders, so a view also works on another PC.

![Manage views](images/views-manage-vice.png)

**Manage views** (in the Views menu) lists your views and the built-in ones. For each of your views you can move it up or down, **Edit**, **Copy**, **Export** and **Remove**. **New view** starts an empty one, and **Import** adds a view from a file.

**Share a view.** **Export** writes a `.logviceview` file, which is plain JSON. Send it to a colleague, who selects **Import** in Manage views. LogVice reads at most 4 MB from such a file. A view from someone else can list paths on other computers, so read the logs line of an imported view before you open it, as you would check a path before you type it in Open.

**From the command line**, `--view "<name>"` opens a view. File names after it replace the logs of the view:

```powershell
LogVice.exe --view "App install failures"
LogVice.exe --view "Client health" \\PC0123\C$\Windows\CCM\Logs\CcmExec.log
```

Your views are stored in the registry value `Views` under `HKEY_CURRENT_USER\Software\LogVice`.

## Names for Intune IDs

Intune logs refer to apps, scripts, policies and groups by ID, such as `d1e2f3a4-b5c6-4d7e-8f90-a1b2c3d4e5f6`. LogVice shows the name next to the ID, so you can tell which app a line is about without looking the ID up in the Intune admin center.

![An ID with its name in the log list and the detail pane](images/names-vice.png)

In the log list an ID shows as its first eight characters, three dots and the name: `d1e2f3a4... · Woodgrove VPN Client 5.2`. The detail pane has an **IDs in this entry** list with each full ID, its name and where the name came from. Find and Filter match the names too, so you can type the name of an app and see every row about it.

**Where names come from.** LogVice tries these in order:

1. **The log itself.** Some Intune logs write the name next to the ID, for example the list of apps in the Intune Management Extension log. This needs no sign-in.
2. **The names saved on this PC.** Names you got earlier are kept for 7 days.
3. **Microsoft Graph.** After you sign in, LogVice asks Intune for the names of the IDs in the open logs.

Without a sign-in you still get the names from the logs and the cache. The sign-in is optional.

**Sign in to get all names**

1. Open an Intune log, such as `IntuneManagementExtension.log` or `AppWorkload.log`, and select a row that has an ID.
2. In the detail pane, select **Name the IDs**. Or open Settings (Ctrl+,) > **Intune names** and select **Sign in**.
3. LogVice opens your browser at the Microsoft sign-in page. Sign in with an account in your tenant. On a PC joined to Microsoft Entra ID it often signs you in by itself.
4. The browser comes back to this PC on `http://localhost`. LogVice then reads the names, and they appear in the list.

If the browser cannot be used, select **Sign in with a code instead**, open the address shown and type the code.

![The sign-in window](images/signin-vice.png)

**What LogVice asks for.** The sign-in is read only, and LogVice changes nothing in Intune. It asks for these permissions on your behalf, only to read names:

| Permission | Why |
|---|---|
| `DeviceManagementApps.Read.All` | The names of apps |
| `DeviceManagementConfiguration.Read.All` | The names of configuration profiles, settings catalog policies, compliance policies and remediations |
| `DeviceManagementScripts.Read.All` | The names of platform scripts |
| `Group.Read.All` | The names of groups |
| `openid`, `profile`, `offline_access` | Who is signed in and the tenant, and a way to renew the sign-in while LogVice is open |

Your tenant may have to approve these permissions for the app LogVice signs in with. If the sign-in says it needs approval, ask an administrator, or use your own app registration (see the policy **Client ID for the sign-in to Intune** below).

**What is sent to Microsoft.** LogVice talks only to `login.microsoftonline.com` and `graph.microsoft.com`, over HTTPS. To name apps, scripts, remediations, profiles and policies it reads their lists from Intune, with only the ID and the name of each. To name groups it sends the IDs of the groups it found in the open logs, in batches of 100. **Only IDs are sent, never log text, file names, computer names or user names.** The sign-in is not saved: the tokens stay in memory and are gone when LogVice closes.

**The cache.** The names are saved for 7 days, for each tenant on its own, in `%LOCALAPPDATA%\LogVice\names.json`. The file holds the ID, the name, the kind and the time, and nothing from the logs. To remove it, select **Clear the cache** under Settings > Intune names, or delete the file. **Refresh names** reads the names again from Intune. Names that Intune does not know are not asked for again until their 7 days run out.

**Settings > Intune names**

| Setting | What it does |
|---|---|
| Show names next to IDs | Turns the names in the list and the **IDs in this entry** list on or off |
| Intune account | **Sign in** and **Sign out** |
| Tenant | The tenant whose saved names are used |
| Refresh names | Reads the names again from Intune |
| Clear the cache | Removes the saved names |
| Client ID | The app registration to sign in with. Empty uses the Microsoft Graph Command Line Tools app |

**Two policies** control this feature for everyone. Import `policy/LogVice.admx` and `en-US/LogVice.adml` (see [Deploy with Intune or ConfigMgr](#deploy-with-intune-or-configmgr)) and set:

| Key | Value | Type | Data | What it does |
|---|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableGraphSignIn` | DWORD | `1` | **Turn off names from Intune.** No sign-in is offered and Graph is not asked. Names in the logs are still shown |
| `HKLM\SOFTWARE\Policies\LogVice` | `GraphClientId` | String | A client ID | **Client ID for the sign-in to Intune.** LogVice signs in with your own app registration. It needs the permissions above as delegated permissions, the redirect address `http://localhost` under *Mobile and desktop applications*, and public client flows turned on |

## Watch window

The Watch window is a small window that stays on top of your other windows and follows the open logs while they are written. Use it to keep an eye on a log, for example while an app installs, and work in another window.

![The Watch window](images/watch-vice.png)

1. Open the logs you want to follow.
2. Select **Watch** in the header, or press Ctrl+Shift+W. LogVice turns Live on and opens the window. An icon appears in the notification area of the taskbar.
3. Read the window. It shows the names of the logs, the number of errors and warnings since it opened, the last hour as bars, and the newest rows (red for errors, yellow for warnings).
4. When something happens while you work elsewhere, LogVice shows a Windows notification. Select it to open LogVice at that row.
5. Select **Stop watching** when you are done.

In the window, the pin keeps it on top (select it again to let other windows cover it). **Open in LogVice** shows the selected row in the main window. Click a row, or press Up and Down, to pick one. Enter or a double-click opens it in LogVice. Esc or Ctrl+Shift+W closes the window. Closing it does not stop watching: the tray icon keeps working. LogVice remembers where you put the window.

**The tray icon** has four items: **Show LogVice**, **Show the watch window**, **Pause alerts** and **Stop watching**.

**Alerts.** An alert is a Windows notification with the log name and the start of the message. LogVice shows at most one in 10 seconds, and says "and 3 more" for the ones it held back. They are set under Settings > **Watch**:

| Setting | What it does | Default |
|---|---|---|
| Alert on errors | A notification when a new error row arrives | On |
| Alert on findings | A notification when [Findings](#findings) finds a new problem. Needs **Look for known problems** | On |
| Alert on warnings | A notification for a new warning row too | Off |
| Alert on highlight matches | A notification when a new row matches a highlight rule | Off |
| Play a sound with an alert | The Windows notification sound | Off |
| Rows in the Watch window | How many of the newest rows the window shows: 3, 5, 8, 12 or 20 | 8 |
| Start minimised to the tray | With `--watch`, hide the LogVice window and keep only the icon | Off |

![Settings > Watch](images/settings-watch-vice.png)

**From the command line**, `--watch` opens the logs, turns Live on and starts watching, with the LogVice window minimised. Give it a log or an event log:

```powershell
LogVice.exe --watch "C:\Windows\CCM\Logs\AppEnforce.log"
LogVice.exe --watch evt:Application
```

Click the tray icon, or **Show LogVice**, to bring the window back.

## Saved sessions and Back and Forward

A session is a `.logvice` file with the logs you have open, the filters, the search and the selected row.

1. Press Ctrl+S, or select **Save** and **Save session**. Choose a name.
2. To open it later, use **Open > Open session**, the **Recent** list, or double-click the file (the MSI makes `.logvice` files open with LogVice). You can also drop it on the window, or give it on the command line.

Logs that are missing are named in the status bar, and the rest open. Paths are saved as they are. A session holds no secrets, only the paths and the words you searched for. It is plain JSON, so a script can write one too.

**Back** and **Forward** (Alt+Left and Alt+Right, or the mouse buttons) go through the sets of logs you had open. Opening, merging, Browse logs, Follow an item, a session and the demo logs each add a step. Reload does not. LogVice keeps the last 30.

## Copy for ticket

Copy for ticket puts the rows you need on the clipboard as plain text, with the error codes explained.

1. Select one or more rows.
2. Press Ctrl+Shift+C, or use **Copy for ticket** in the row menu, in the detail pane or in the **Save** menu.
3. Paste it into the ticket or e-mail.

With one row selected, you also get the 5 rows before and after it, and the selected row is marked with `>`. At most 200 rows are copied. The text starts with the LogVice version, the computer, the logs and the filter, and ends with the error codes in the rows. A note on a row is printed under it. For a JSON Lines row the line has the message only. **Save > Preview the text for a ticket** shows the text before you copy it. **Save > Copy bookmarked rows for ticket** copies the bookmarked rows of the list instead of a selection. In a [comparison](#compare-two-logs) each row starts with its side: `A`, `B` or `A+B`.

```
LogVice 2.1.0 · CONTOSO-LT0417 · copied 2026-12-05 21:40 (UTC+01:00)
Logs: C:\Windows\CCM\Logs\AppEnforce.log, C:\Windows\CCM\Logs\AppDiscovery.log (merged by time)
Filter: errors and warnings · component AppEnforce

  2026-12-05 21:21:56.900  Info     AppEnforce  [1234]  Process 6944 terminated with exitcode: 1603
> 2026-12-05 21:21:57.123  Error    AppEnforce  [1234]  Unmatched exit code (1603) is considered an execution failure.
                                                      Note: Fails here. It works on CONTOSO-LT0388.

Error codes in these lines
1603 (0x00000643)  MSI: Fatal error during installation. Add /l*v to the msiexec command line ...
```

![The preview of the text for a ticket](images/ticket-vice.png)

## Export

**Save > Export rows as CSV** and **Save > Export rows as HTML report** write the rows you see now: the rows that pass the filters, with all columns. Use them to hand over a list, or to open it in Excel.

![The Save menu with the export commands](images/export-vice.png)

| | CSV | HTML report |
|---|---|---|
| File | UTF-8 with a byte order mark, so Excel reads it right. Comma separated, with a header row | One file with its own styles and no scripts. Made for reading and printing, in light colours |
| Columns | Line, Time (ISO), Severity, Component, Thread, Log file, Message | The same, with the severity as a coloured edge on each row. The log file is shown when more than one log is open |
| Top of the file | | A title, the logs, the filters, the computer, the number of rows, the time of the export and the LogVice version |
| End of the file | | The error codes found in the rows, with what each means, like Copy for ticket |
| Notes | Not included | Each note is printed under its row |

Both write at most 100,000 rows. When the list has more, the file says so, and you can filter to fewer rows to export the rest. A CSV cell that starts with `=`, `+`, `-` or `@` gets a leading apostrophe, so a spreadsheet does not run it as a formula.

## JSON Lines logs

LogVice reads logs with one JSON object per line (JSON Lines, also called NDJSON), and files that are one array of objects. Use `.jsonl`, `.ndjson` or `.json`. LogVice looks at the first lines to see that it is JSON.

| Part | Names LogVice looks for (any case, the first one found is used) |
|---|---|
| Time | `@t`, `@timestamp`, `timestamp`, `time`, `ts`, `datetime`, `date`, `eventTime`, `TimeCreated`, `Timestamp` |
| Level | `@l`, `level`, `severity`, `lvl`, `loglevel`, `Level` |
| Message | `@m`, `message`, `msg`, `Message`, `text`, `@mt` (a template is filled in with the values of the object) |
| Component | `source`, `logger`, `component`, `category`, `SourceContext`, `module`, `app` |
| Thread | `thread`, `threadId`, `tid`, `ThreadId` |

- Levels error, err, fatal, critical, crit, alert, emerg and e are errors. Warn, warning and w are warnings. Anything else is information. Numbers follow syslog: 0 to 3 are errors, 4 is a warning. With no level, LogVice uses the same keyword rule as for other logs.
- Times in ISO 8601 with `Z` or an offset are shown in local time. A time without an offset is taken as local. A number is Unix seconds (10 digits) or milliseconds (13 digits).
- The list shows the message. The detail pane shows the message and then every other field as a `key: value` line. Filter and find search them too.
- A line that is not valid JSON stays in the list as plain text, so nothing is dropped.
- An array of 64 MB or more opens as plain text, with a note.
- JSON logs merge by time with the other logs.

![A JSON Lines log merged with ConfigMgr and Intune logs](images/json-vice.png)

## Themes and Settings

There are six themes: **Light**, **Dark**, **Vice** (the default for new installs), **Terminal** (green on black), **Amber** and **Synthwave**. **System** follows the Windows app mode. If you used LogVice before 2.0, you keep the Light or Dark look you had. The theme button in the header cycles through the themes. With `--theme <name>` a theme is used for one run only.

![The Light theme](images/main-light.png)

![The Terminal theme](images/main-terminal.png)

**Settings** (Ctrl+,) has a search over all settings, a mark on every setting you changed, and **Reset** on each page.

| Subject | What it holds |
|---|---|
| General | Theme, reopen the last logs at start, start with Live on |
| Appearance | The layout of the window: classic or new. Hidden when the policy `Layout` fixes it |
| Log list | Log text size, row spacing, tinted error and warning rows, line numbers, the error timeline |
| Reading | Auto-merge of spanned logs, **Look for known problems** ([Findings](#findings)), administrator rights (restart as administrator), default app for `.log` files |
| Highlights | The highlight rules: add, examples, on or off, order, edit, delete |
| Folders | The folders found on this computer, and your own folders |
| Intune names | Show names next to IDs, sign in and out, the tenant, refresh and clear the saved names, the client ID. See [Names for Intune IDs](#names-for-intune-ids) |
| Watch | Which alerts to show, the rows in the Watch window, start minimised to the tray. See [Watch window](#watch-window) |
| Updates | The update check, Check now, Install, the release page and What's new |
| Data and privacy | Clear recent files, where settings are kept, what LogVice writes and sends (also the saved names and the Graph sign-in), **Send anonymous usage data**, **What is sent**, reset all settings |

![Settings](images/settings-vice.png)

The usage data setting is described under [Privacy](#privacy).

Settings are stored per user in `HKEY_CURRENT_USER\Software\LogVice`. Delete that key to reset everything. On first start, LogVice copies the settings from `HKEY_CURRENT_USER\Software\Trace Lens` if they are there.

LogVice runs as a normal user. When a log needs more, such as the Security event log, it offers to restart as administrator.

## Open LogVice from scripts, TrackVice or PolicyVice

```powershell
# Open one log
LogVice.exe C:\Windows\CCM\Logs\AppEnforce.log

# Open several logs merged by time
LogVice.exe C:\Windows\CCM\Logs\AppDiscovery.log C:\Windows\CCM\Logs\AppEnforce.log

# Wildcards and remote computers work too
LogVice.exe \\PC0123\C$\Windows\CCM\Logs\CcmExec*.lo*

# Event logs: an exported file, a channel here, or a channel on another computer
LogVice.exe C:\Temp\System.evtx
LogVice.exe evt:Application "evt:Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin"
LogVice.exe evt:\\PC0123\System

# Merge a log file with an event log
LogVice.exe C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\IntuneManagementExtension.log "evt:Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin"

# A saved session
LogVice.exe C:\Temp\CONTOSO-LT0417.logvice
```

| Option | What it does |
|---|---|
| `--line <n>` | Selects line n of the first file. If the line has no entry of its own, the next entry is selected |
| `--time "yyyy-MM-dd HH:mm:ss[.fff]"` | Selects the first row at or after this time |
| `--find <text>` | Searches for the text, starting from the selected row. Use `--line` or `--time` to choose the row first |
| `--filter <text>` | Only shows rows that contain the text |
| `--errors` | Only shows errors and warnings |
| `--check-pc` | Runs [Check this PC](#check-this-pc) at the start |
| `--view "<name>"` | Opens a saved view: its logs, filter, time limit and Live setting. File names after it replace the logs of the view. See [Saved views](#saved-views) |
| `--watch` | Opens the logs, turns Live on and starts watching with the LogVice window minimised. See [Watch window](#watch-window) |
| `--theme <name>` | Uses this theme for this run only: Light, Dark, Vice, Terminal, Amber, Synthwave or System |
| `--layout new\|classic` | Uses this layout for this run only. A policy that fixes the layout wins over it. See [The new layout](#the-new-layout) |
| `--update <state>` | For pictures with `--shot`: the state of the version chip and bar, one of `uptodate`, `ready` (or `available`), `noinstall`, `checking`, `offline` (or `failed`), `off`, `managed`, `waiting` or `untrusted`. Nothing is asked from GitHub |
| `--fold` | With the new layout: starts with the sidebar folded |
| `--demo` | Opens made-up ConfigMgr, Intune and agent logs of CONTOSO-LT0417, merged by time. Nothing on this PC is read |
| `--timing` | Writes how long each step of the start took to `%TEMP%\LogVice-start.txt`, to find out why LogVice starts slowly |

The options work with files, event logs and sessions, alone or together. LogVice ignores an option it does not know and says so in the status bar. **Help > Command line** lists them all. Another tool can call LogVice the same way. This opens the Intune app log at the time of an installation and searches for the app:

```powershell
LogVice.exe "C:\ProgramData\Microsoft\IntuneManagementExtension\Logs\AppWorkload.log" --time "2026-11-24 21:21:57" --find "Contoso Timesheet" --theme vice
```

For screenshots, `--shot <file.png>` with `--size WxH` saves a picture of the window and exits, and `--page <name>` shows a page instead, such as `welcome`, `browse`, `follow`, `lookup`, `settings`, `about`, `update`, `feedback`, `ticket`, `usage`, `collect`, `compare`, `bookmarks`, `timeline-range`, `findings`, `findings-rows`, `views`, `views-manage`, `views-edit`, `watch`, `signin` or `settings-names`, `update`, `updating` and `updating-failed`. With `--layout new` the pages are `home`, `logs`, `findings`, `views`, `browse`, `recent`, `settings` and `palette`. A run with `--shot` saves no settings, makes no update check and sends no usage data.

## Keyboard shortcuts

| Keys | Action |
|---|---|
| Alt+Home | Start page (Home in the new layout) |
| Alt+1 to Alt+6 | New layout: go to Home, Logs, Findings, Views, Browse and Recent |
| Ctrl+K or Ctrl+P | The command palette, in both layouts: find a log, an action, a view, a recent file or a setting by typing |
| Ctrl+O | Open log files |
| Ctrl+Shift+O | Merge in more log files, interleaved by time |
| Alt+Left / Alt+Right | Back and Forward through the logs you had open. The mouse back and forward buttons do the same |
| Ctrl+S | Save the open logs and filters as a session (`.logvice` file) |
| Ctrl+Shift+C | Copy the selected rows for a ticket |
| Ctrl+B | Browse logs on this computer or another one. Press it again to go back. In the new layout: fold or unfold the sidebar |
| Ctrl+I | Follow an item through every client log |
| Ctrl+1 to Ctrl+9 | Open the first nine saved views: the built-in views first, then yours |
| F5 | Read the open files again |
| Ctrl+L | Error lookup |
| Ctrl+E | Explain this line |
| Ctrl+F | Find |
| Enter / Shift+Enter | In the find box: next / previous match |
| F3 / Shift+F3 | Next / previous match |
| F8 / Shift+F8 | Next / previous error |
| F7 / Shift+F7 | Next / previous highlighted row |
| F6 | Show or hide the Findings panel |
| Ctrl+G | Go to a line of the log file |
| Ctrl+F2 | Bookmark the selected rows, or remove their bookmarks |
| F2 / Shift+F2 | Next / previous bookmark |
| Ctrl+Shift+M | Add or edit a note on the selected row |
| Ctrl+Shift+W | Open or hide the Watch window. In it: Up and Down pick a row, Enter opens LogVice on it, Esc hides the window |
| Up, Down, PgUp, PgDn, Home, End | Move through the rows. Hold Shift to select several |
| Ctrl+C | Copy the selected rows |
| Ctrl+A | Select all rows |
| Ctrl+, | Settings |
| F1 | The Help menu |
| Esc | Clear the find box, show all times again after a time range was chosen in the error timeline, leave the start page, or go back from Settings or Browse logs |

## Updates, policies and deployment

### Updates

Right after the window is shown (also when an earlier check was recent), and then every 6 hours while it stays open, LogVice asks GitHub (`api.github.com`) for its latest release, one check at a time. The chip after the title of the start page, in both layouts, shows the installed version with a dot: green when up to date, grey when the check could not be made, pulsing while it checks, and no dot when the check is off or not made here. Its tooltip has the answer: "Checking for updates…", "Up to date, checked at 08:41", "3.3.0 is ready", "GitHub could not be reached", "Update check is off" or "Updates are managed by your organization". Select the chip, or press Enter or Space on it, to open Settings > Updates, which has **Check now**, the installed version ("Installed: 3.2.0 (MSI), 18 December 2026"), **Last checked** and **Last tried**. When a newer version is ready, a slim bar under the title says "LogVice 3.3.0 is ready" with **What's new**, **Update** and an X; the X hides the bar until an even newer version comes out. **Update** looks at the release again before it installs, so a release whose files were attached after it was published still installs. When a newer one is out, the status bar also says so with **Install**. **Install** waits while **Collect logs** runs, and pre-releases are not offered. When a check fails, the tooltip of the chip says why; see [Troubleshooting](#troubleshooting).

![The update note in the status bar](images/update-note-vice.png)

1. Select **Install** in the status bar, or **Install** in Settings > Updates. A window shows the version you have, the new one, what Install does and the release notes. Select **Install** again.
2. LogVice downloads `SHA256SUMS.txt` and the MSI (or the exe, for a copy run from a folder) from that release on `github.com`, to a new folder under `%LOCALAPPDATA%\LogVice\Updates`. It follows redirects only to GitHub's own hosts.
3. It installs the file only if its SHA-256 checksum matches, and checks the file again, locked, just before the installer runs.

![The update window](images/update-dialog-vice.png)

**The update window.** One **Updating LogVice** window shows each step: downloading, checking, closing LogVice, installing and starting again, with a bar in the colours of the theme. Windows Installer shows no window of its own and there is no console window. Windows asks for administrator rights once. LogVice opens again with the same logs.

![The Updating LogVice window while it downloads](images/updating-vice.png)

**If the update fails.** The window shows what went wrong and where the installer log is (`install.log` in the update folder). Choose:

- **Retry** to try again. This helps when another installation was running or you refused the administrator prompt.
- **Show the log** to read the installer log.
- **Release page** to download the MSI yourself.
- **Close** to keep working. LogVice opens again with your logs.

![The update failed](images/updating-failed-vice.png)

When an update did not change the version, LogVice says so at the next start with the likely cause: a release that holds the files of an older version. **What's new** (Settings > Updates, or About) shows what changed in every version.

**Settings > Updates** turns the check on or off and has **Check now**. Both calls use the Windows proxy settings. There is no check, and no install, when LogVice runs as SYSTEM, in Windows PE, during Windows setup or the Autopilot Enrollment Status Page, while a task sequence runs, or with `--shot`.

The update to 3.0.0 itself still shows the older update windows, because the version you have runs it. From the next update you see the window described here.

### Deploy with Intune or ConfigMgr

The MSI installs per machine, needs no restart and upgrades any earlier version in place, Trace Lens included.

| Setting | Value |
|---|---|
| Install command | `msiexec /i LogVice.msi /qn` |
| Uninstall command | `msiexec /x {C8E2EC3A-AB9B-4E4C-8C37-052DC764CF5B} /qn` |
| Detection | MSI product code `{C8E2EC3A-AB9B-4E4C-8C37-052DC764CF5B}` (version 3.0.0) |
| Upgrade code | `{2A8DF866-E6D4-4A44-ABAC-C64CA0D367B3}` (the same for every version) |
| Install context | System |

Each new version has a new product code, listed in the [changelog](../CHANGELOG.md) and in the release notes. Add it as a new app that supersedes the earlier one.

On managed devices, users without administrator rights cannot install the MSI from the **Install** note in the status bar, so deploy new versions with Intune or ConfigMgr and turn off the update check. Use the administrative template in [`policy/`](../policy): import `LogVice.admx` and `en-US/LogVice.adml` in Intune under **Devices > Configuration > Import ADMX**, or copy them to the Group Policy central store, then enable **LogVice > Turn off the update check**. This also hides the update note. The policy sets this value:

| Key | Value | Type | Data |
|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUpdateCheck` | DWORD | `1` |

The template (revision 1.2) has five more policies: **Turn off usage data** for [anonymous usage data](#anonymous-usage-data), **Turn off names from Intune** and **Client ID for the sign-in to Intune** for [Names for Intune IDs](#names-for-intune-ids), and **Layout of the LogVice window**, which fixes the layout:

| Key | Value | Type | Data |
|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `Layout` | String | `Classic` or `New` |

With the policy set, LogVice uses that layout, the choice in Settings > Appearance is fixed, and the buttons that switch layouts are not shown. Import the new `LogVice.admx` and `LogVice.adml` again to get it.

The fifth, **Turn off the search for related logs**, stops LogVice from looking for the installer's own logs (see [Look for related logs](#look-for-related-logs)):

| Key | Value | Type | Data |
|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableRelatedLogs` | DWORD | `1` |

Settings then says that your organization has turned it off.

To check a download, see [Download and install](../README.md#download-and-install) in the README.

## Privacy

LogVice reads your logs on your computer. Files are opened read-only, so nothing in them is changed. LogVice writes nothing else, except its settings, the names of Intune IDs if you use that feature, a temporary copy of an ETL file while it is read, the files of an update you choose to install, and the files you save, such as sessions, views, exports and collected zips.

| What | When | Where to | Turn it off |
|---|---|---|---|
| Update check | Right after the window is shown, and every 6 hours while it is open | `api.github.com`, which version is the latest. When you select **Install**, the download comes from `github.com` | Settings > Updates, or the policy `DisableUpdateCheck` |
| Anonymous usage data | Once a day, only after you turned it on | The author of LogVice, over HTTPS | Settings > Data and privacy, or the policy `DisableUsageData` |
| Names for Intune IDs | Only after you sign in under Settings > Intune names, and when names are looked up | `login.microsoftonline.com` and `graph.microsoft.com`. Only the IDs of Intune items go to Graph, never log text. The names are saved on this PC for 7 days in `%LOCALAPPDATA%\LogVice\names.json` | Do not sign in, or the policy `DisableGraphSignIn`. **Clear the cache** removes the saved names. See [Names for Intune IDs](#names-for-intune-ids) |
| Report a problem, Suggest a feature | Only when you send it | GitHub, or an e-mail to the author | Do not send. A page shows the text first |
| Another computer | Only when you connect to it in Browse logs, Collect logs or Follow an item | That computer, through its admin shares and services | Do not connect |

### Anonymous usage data

LogVice is made by one person. Usage data shows how many people use it, on which versions and Windows builds, and which features matter most, so new versions fix and add what people need. **It is off until you turn it on.** Nothing is counted or sent before that.

![The question on the start page](images/start-usage-vice.png)

LogVice asks once, on the start page: **Turn on**, **No thanks** or **What is sent**. Either answer hides the question for good. You can change your mind under Settings > Data and privacy > **Send anonymous usage data**.

![The setting under Data and privacy](images/settings-data-vice.png)

**What is sent.** Once a day, 20 seconds after LogVice starts, for each earlier day that has not been sent. A message holds:

| Part | What it is |
|---|---|
| Install ID | A random number made when you turn usage data on. It is not made from anything on your PC. It is deleted when you turn usage data off, and a new one is made if you turn it on again |
| Version | The LogVice version, the day, and whether it was installed with the MSI or is the exe |
| Windows | The build and version of Windows, such as `26100` and `24H2`, and the .NET Framework release number |
| Look | The theme and the language of the user interface, such as `Vice` and `en-US` |
| Counts for the day | How many times you started LogVice, opened logs of each format (CMTrace, SMS trace, CBS, ETL, event log, JSON, plain text), opened several logs merged or logs of another computer, used Browse, Follow, saved or opened a session, went Back or Forward, copied for a ticket, looked up an error, searched, filtered, edited a highlight rule, turned Live on, opened Settings, installed an update, looked around with the demo logs, exported to CSV or HTML, bookmarked a row, added a note, clicked or dragged in the timeline, collected logs, compared two logs, opened the Findings panel or its rows, opened, saved, imported or exported a view, signed in for names or looked names up, and opened the Watch window or an alert. Only numbers, nothing about what was in the logs |
| A crash | The next time LogVice starts after it crashed: the type of the exception, such as `System.NullReferenceException`, and the names of up to 8 LogVice methods in the stack, such as `LogVice.MainForm.ShowDetails` |
| Other fields | `ai.location.ip` is always `0.0.0.0`, and the computer name field is `LogVice`, so no address and no computer name is stored |

**What is never sent**: paths, file names, log text, search or filter text, names of computers, users or domains, IP addresses, the names of your recent files, and the text of an exception message. A test in the source checks that a message holds none of the computer name, user name, domain name, a drive path or a network path.

**See it before it goes.** Settings > Data and privacy > **What is sent** shows the exact text of the next message, pretty printed, with your install ID.

![What is sent: the exact text of the next message](images/usage-vice.png)

**When nothing is sent**, even when it is on: in a run with `--shot`, when LogVice runs as SYSTEM, in Windows PE, during Windows setup or the Enrollment Status Page, and while a task sequence runs. This is the same rule that stops the update check.

If sending fails, for example without internet, LogVice keeps the counts and tries again at the next start. Counts older than 7 days are dropped. The calls use the Windows proxy settings and wait at most 10 seconds, and a failure is silent.

**Turn it off.**

- For yourself: Settings > Data and privacy > **Send anonymous usage data**. LogVice then deletes the install ID, the counts and anything that was waiting to be sent.
- For everyone, with Intune or Group Policy: import `policy/LogVice.admx` and `en-US/LogVice.adml` (see [Deploy with Intune or ConfigMgr](#deploy-with-intune-or-configmgr)) and enable **LogVice > Turn off usage data**. Or set the value yourself:

| Key | Value | Type | Data |
|---|---|---|---|
| `HKLM\SOFTWARE\Policies\LogVice` | `DisableUsageData` | DWORD | `1` |

With the policy set, LogVice does not count or send anything, does not ask the question, and Settings says that your organization has turned it off. There is no policy that turns usage data on for users.

A build of LogVice that was made without a destination for the data has no usage data feature. Settings then says *Not available in this build*, and no question is asked.

### Report a problem and Suggest a feature

**Help > Report a problem** and **Help > Suggest a feature** show exactly what goes along before anything leaves: the LogVice, Windows and .NET versions, the theme, and the formats of the open logs. Paths, file names and log text are never added unless you type them. They open a [GitHub issue](https://github.com/Baldissera88/LogVice/issues) with the text filled in, or an e-mail to the author, or copy the text. You send it yourself.

## Troubleshooting

| Problem | What to do |
|---|---|
| A log does not open | Check that the file still exists and that you can read it. Another program may have it open with no sharing. LogVice opens files with full sharing, but cannot open a file that is locked exclusively. Try Reload (F5) |
| The rows are not parsed, or all in one line | The format is not known. Open a few lines in Notepad and send a sample with the names changed, with Help > Report a problem |
| A log needs administrator rights | LogVice offers to restart as administrator. You can also turn it on under Settings > Reading. The Security event log and some protected folders need it |
| Browse logs says access is denied | You need an administrator account on the other computer and SMB access. Use **Connect as** with that account. Local accounts other than the built-in Administrator are blocked over the network by Remote UAC |
| Event logs of another computer are empty | Enable the firewall rule group *Remote Event Log Management* on it |
| Follow an item finds no apps on another computer | Reading the client's WMI and the installed apps on another computer needs the Windows Management Instrumentation firewall rules on it. Without WMI, LogVice lists what it finds in the logs |
| SmartScreen warns on the first start | The exe and MSI are unsigned. Select **More info** and **Run anyway**. Check the download with `SHA256SUMS.txt` first. AppLocker and WDAC need the files signed with your own certificate |
| The update check says "GitHub could not be reached", or another reason | The text says why, and under it in Settings > Updates **Details** gives the exact status for a ticket. *GitHub asked LogVice to wait* is GitHub's limit of 60 calls an hour for each public address, shared by every PC and Vice tool behind the same office address: LogVice checks again after the time shown and meanwhile reads the release page of github.com instead. *The proxy asked for a sign-in* is a 407 from the company proxy. *The connection to GitHub was not trusted* means a proxy that inspects HTTPS uses a certificate Windows does not trust. *github.com could not be found* means no DNS or no internet. *GitHub did not answer in time* is a slow or blocked connection. *GitHub answered with 403* or another status comes from GitHub or a filter in between. The company can allow `api.github.com`, `github.com`, `objects.githubusercontent.com` and `release-assets.githubusercontent.com` (and `raw.githubusercontent.com` for the release notes), or turn the check off with the policy `DisableUpdateCheck` |
| The update says "Another installation is running" | Windows Installer installs one thing at a time, and something else was installing (Windows Update, Intune, Configuration Manager, Office or another program). From 3.3.1 on, LogVice waits for up to 10 minutes and tries again by itself, and says "Waiting for another installation to finish". If it still fails, wait until the other installation is done and select **Retry**. An update to 3.3.1 itself is run by the older LogVice, which does not wait: select **Retry** |
| The update does not install | Users without administrator rights cannot install the MSI. Deploy the new version with Intune or ConfigMgr and turn off the update check |
| LogVice is slow to start | Start it once with `LogVice.exe --timing`, or with `--timing` after a log path. `%TEMP%\LogVice-start.txt` then shows how long each step took and, when one takes more than a second, what LogVice was waiting for. A long time before LogVice's own code ran points at Windows, .NET or antivirus scanning the exe; a long time loading the logs points at the logs themselves. Send the file with Help > Report a problem |
| The error timeline is not there | It is hidden for logs without times, and in a comparison. Check Settings > Log list > **Show the error timeline** |
| Collect logs says some folders were left out | They need administrator rights, or are not on that computer. `LogVice-collect.txt` in the zip says which and why. Select **Restart as administrator** and collect again |
| Settings says usage data is not available | The build has no destination for it, or your organization turned it off with the policy `DisableUsageData` |
| The order of rows looks wrong | Merging sorts by the local time in each log, so logs from different time zones can interleave out of order |

### Known limitations

- The exe and MSI are unsigned. SmartScreen warns on downloaded copies, and AppLocker or WDAC need them signed with your own certificate.
- Windows Update traces from Windows Server 2016 and Windows 10 1607 and earlier need Microsoft symbol files. Run `Get-WindowsUpdateLog` for those.
- Browsing another computer needs an administrator account on it and SMB access. Local accounts other than the built-in Administrator are blocked over the network by Remote UAC.
- Event log channels on another computer are not followed live. Press F5 to read new events.
- An `.evtx` file from another computer is shown with the event texts installed on this computer. Events from a provider that is not installed here show their values instead of the full text.
- Merging sorts by the local time in each log, so logs from different time zones can interleave out of order.
- Logs are held in memory, about two to three times their size on disk.
