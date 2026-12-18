# Roadmap

What is planned after LogVice 3.0.1. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

## In the next release: version and updates on the Start page

The same in every Vice tool: LogVice, TrackVice, PolicyVice, PxeVice, NotifyVice and PackVice. One shared part, so it looks, reads and works the same everywhere, and a fix in one tool reaches the others.

- **The installed version on the Start page.** A small chip after the title of the Start page (Home or Overview, in both layouts) shows the installed version with a dot for the state of the update check. The build date and whether it is the MSI or the exe are in Settings > Updates, for example "Installed: 3.2.0 (MSI), 18 December 2026". A slim bar under the title shows only when a newer version is ready.
- **A check every time LogVice opens.** LogVice asks GitHub for the latest release right after the window is shown, in the background so the start is not slower, and also when an earlier check was recent. While LogVice is open it still checks every 6 hours.
- **The answer in the tooltip of the chip, in plain words:** "Checking for updates…", "Up to date, checked at 08:41", "3.3.0 is ready" (the bar then has **Update**, **What's new** and an X), "GitHub could not be reached", or "Updates are managed by your organization". **Check now** is in Settings > Updates.
- **Update looks again on click**, so a release whose files were attached after it was published still installs.
- **The same rules as today.** Only published releases, no pre-releases or drafts. The setting **Check for updates** and the policy `DisableUpdateCheck` stay in charge. Nothing about you or the PC is sent, only the request for the latest release. No check on the command line, in demo and screenshot runs, as SYSTEM, in Windows PE, during Windows setup or in a task sequence.

## Next

### 1. Code signing

The exe and the MSI are unsigned, so SmartScreen warns on a download, and AppLocker or WDAC need your own certificate. Signing them would remove the first and make the second easier.

- **Sign the release build.** Sign `LogVice.exe` first, build the MSI around it, then sign the MSI, with a time stamp.
- **Keep the attestation.** The build provenance stays, so a download can still be checked against the repository.

### 2. PolicyVice opens LogVice at a policy's lines

PolicyVice and TrackVice already point at a log. The next step is that they call LogVice with the row they mean, so one click goes from a policy or a step to the line behind it.

- **Open at the line.** `--line`, `--time`, `--find` and `--filter` already work. What is left is to agree on what PolicyVice sends for a policy: the log, the time of the evaluation and the policy ID as the text to find.
- **A list of lines.** Sessions hold bookmarks and notes since 2.1.0, so a tool can write a session with the lines it found bookmarked. What is left is to agree on the file and to open it from the command line, so you step from one line to the next with F2.

### 3. More JSON shapes

JSON Lines and arrays of objects are read today. More shapes are planned:

- **One object with an array inside**, such as `{"records":[...]}` and `{"value":[...]}` as the Graph API and Azure export logs.
- **Pretty-printed objects, one after the other**, without a newline between them.
- **More field names**, as people send logs that LogVice does not find a time or message in. Send a sample with the names changed.

Wishes are welcome: Help > Suggest a feature.
