# Roadmap

What is planned after LogVice 4.0. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

## Next

### 0. More in the diagnosis

The diagnosis (4.0) reads the logs it knows today, with rules built into LogVice. Next: more of the Office configuration logs, more MDM and Autopilot steps, a longer list of code meanings, and more logs that **Look for related logs** can find. Send a log with a problem LogVice should name (names changed is fine): Help > Suggest a feature.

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
