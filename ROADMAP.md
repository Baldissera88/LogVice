# Roadmap

What is planned after LogVice 2.2.0. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

## Next

### Next release: version on the start page, and a check for updates at every start

The same in every Vice app (TrackVice, LogVice, PolicyVice, PxeVice, NotifyVice, DiagVice, and PackVice and PatchVice when they ship):

- **The start page shows the version.** At the top of the start page (Overview or Home), beside the app's name: the installed version, and the update state in plain words: "Up to date", "Checking for updates…", "LogVice X.Y.Z is out" with **Install**, or "Could not check: no connection" with **Try again**. The same place, words and look in every app.
- **A check at every start.** Each time the app opens it asks GitHub for the latest release in the background, a few seconds after the window is shown, without slowing the start. No skip because an earlier check was recent; while it stays open it checks again every 6 hours, as today.
- **Install looks again on click**, so a release whose files were attached after it was published still installs (as TrackVice 3.0.2 does).
- **Policy and settings stay in charge.** The existing "Check for updates" setting and its ADMX policy turn the check off; then the start page shows the version and "Updates are managed by your organization".
- **One shared piece of code** for the check, the words and the start-page line, so a fix in one app reaches the others.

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
