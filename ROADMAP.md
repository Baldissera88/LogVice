# Roadmap

What is planned after LogVice 3.0.1. Everything released so far is in [CHANGELOG.md](CHANGELOG.md).

## In the next release: version and update status on the Start page

The Start page shows which version is installed and whether it is the newest one, in the same place and with the same words in every Vice tool: LogVice, TrackVice, PolicyVice, PxeVice, NotifyVice and PackVice.

- **A version card on the Start page**, in both layouts where LogVice has two: the installed version and its build date, whether it is the MSI or the exe, and the update state in one line: *Checking for updates…*, *Up to date, checked at 08:41*, *3.1.0 is available* with **Install** and **What's new**, *Could not check* with **Retry** when GitHub cannot be reached, or *Update check turned off* (in Settings or by your organization's policy).
- **A check the moment LogVice opens**, not after a delay. The card shows the answer as soon as it comes, and **Check now** on the card checks again. While LogVice is open it still checks every 6 hours.
- **The same rules as today.** Only published releases are offered, never pre-releases. The setting and the policy `DisableUpdateCheck` are respected, and the check stays quiet on the command line, in screenshot and demo runs, as SYSTEM, in Windows PE and during setup. Nothing but the request for the latest release is sent.
- **One shared card.** The card is made once and used in every Vice tool, so it looks and works the same everywhere, and a fix in one reaches the others.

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
