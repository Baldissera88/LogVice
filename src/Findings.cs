namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    public enum FindingSeverity
    {
        Hint = 0, Warning = 1, Problem = 2
    }

    // One known problem: how to recognise it in the rows of a log, what it means and what to check next.
    // The rules are data. Add a rule to FindingRules.All and it is looked for in every log.
    public sealed class FindingRule
    {
        public string Id, Title, Meaning;
        // One to three short steps.
        public string[] Next = new string[0];
        public FindingSeverity Severity;
        // The log file or channel names the rule applies to (a regular expression), and the log formats ("cm", "cbs", "etl",
        // "evt", "json", "sms"). A log that fits either one is read. When neither is set the rule applies to every log.
        public string Files;
        public string[] Formats;
        // Regular expressions on the message. One match is enough. A group named code holds an exit or error code, a group
        // named what holds a name to show (such as the step of a task sequence).
        public string[] Patterns = new string[0];
        // Optional: the component of the row must match this expression.
        public string Component;
        // Optional: the codes the group named code may hold, or, with CodesExclude, may not hold.
        public long[] Codes;
        public bool CodesExclude;
        // Optional second pattern: a later row (within ThenRows rows and ThenSeconds seconds) whose message matches it.
        public string Then, ThenComponent;
        public int ThenRows = 200, ThenSeconds = 10;
        // Quick check before the expressions run: one of these words (any case) must be in the message.
        public string[] Needles = new string[0];
        // What the values of the group code or what are called on the card, such as "Exit codes".
        public string SeenLabel;

        Regex files, comp, then, thenComp;
        Regex[] rx;
        volatile bool broken;
        bool prepared;

        static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);
        // Compiled: a rule runs on every row of a log, which can be a million rows. The scan builds them on its worker thread.
        const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled;

        // Builds the expressions once. Safe to call from several threads.
        public void Prepare()
        {
            if (prepared) return;
            lock (this)
            {
                if (prepared) return;
                rx = new Regex[Patterns.Length];
                for (int i = 0; i < rx.Length; i++) rx[i] = new Regex(Patterns[i], Options, Limit);
                if (Files != null) files = new Regex(Files, Options, Limit);
                if (Component != null) comp = new Regex(Component, Options, Limit);
                if (Then != null) then = new Regex(Then, Options, Limit);
                if (ThenComponent != null) thenComp = new Regex(ThenComponent, Options, Limit);
                prepared = true;
            }
        }

        public bool HasThen
        {
            get { return Then != null; }
        }

        // The rule stopped because an expression ran for too long.
        public bool Broken
        {
            get { return broken; }
        }

        public bool AppliesTo(string format, string name)
        {
            Prepare();
            if (Files == null && Formats == null) return true;
            if (Formats != null && format != null && Array.IndexOf(Formats, format) >= 0) return true;
            if (files != null && name != null)
            {
                try { return files.IsMatch(name); }
                catch (RegexMatchTimeoutException) { broken = true; }
            }
            return false;
        }

        bool Quick(string msg, string[] words)
        {
            if (words.Length == 0) return true;
            foreach (string w in words) if (Has(msg, w)) return true;
            return false;
        }

        // Is the word in the text, in any case? Written by hand: the runtime's own IgnoreCase search is slow, and this runs
        // for every rule on every row of a big log.
        public static bool Has(string text, string word)
        {
            int n = text.Length - word.Length;
            if (n < 0) return false;
            char lo = char.ToLowerInvariant(word[0]), up = char.ToUpperInvariant(word[0]);
            for (int i = 0; i <= n; i++)
            {
                char c = text[i];
                if (c != lo && c != up) continue;
                int k = 1;
                while (k < word.Length && char.ToLowerInvariant(text[i + k]) == char.ToLowerInvariant(word[k])) k++;
                if (k == word.Length) return true;
            }
            return false;
        }

        // Is this row the start of a finding? seen is the value of the group code or what, when there is one.
        public bool IsMatch(string message, string component, out string seen)
        {
            seen = null;
            if (broken || message == null || message.Length == 0) return false;
            Prepare();
            if (!Quick(message, Needles)) return false;
            try
            {
                if (comp != null && (component == null || !comp.IsMatch(component))) return false;
                foreach (Regex r in rx)
                {
                    int tries = 0;
                    for (Match m = r.Match(message); m.Success && tries < 20; m = m.NextMatch(), tries++)
                    {
                        string value = null;
                        Group gc = m.Groups["code"];
                        if (gc.Success)
                        {
                            long code;
                            if (Codes != null && TryCode(gc.Value, out code))
                            {
                                bool listed = Array.IndexOf(Codes, code) >= 0;
                                if (CodesExclude ? listed : !listed) continue;
                            }
                            value = gc.Value;
                        }
                        Group gw = m.Groups["what"];
                        if (gw.Success && gw.Value.Trim().Length > 0) value = gw.Value.Trim();
                        seen = value;
                        return true;
                    }
                }
            }
            catch (RegexMatchTimeoutException) { broken = true; }
            return false;
        }

        // Is this row the second part that a rule with a Then pattern waits for?
        public bool IsThen(string message, string component)
        {
            if (broken || then == null || message == null) return false;
            try
            {
                if (thenComp != null && (component == null || !thenComp.IsMatch(component))) return false;
                return then.IsMatch(message);
            }
            catch (RegexMatchTimeoutException) { broken = true; return false; }
        }

        // 1603, 0x80070005 and -1 as a number. Negative numbers are read as the unsigned 32 bit value.
        public static bool TryCode(string text, out long code)
        {
            code = 0;
            if (string.IsNullOrEmpty(text)) return false;
            text = text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return long.TryParse(text.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out code);
            if (!long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out code)) return false;
            if (code < 0 && code >= int.MinValue) code = code & 0xFFFFFFFFL;
            return true;
        }
    }

    // The table of rules, written from what ConfigMgr, the Intune Management Extension and Windows servicing log.
    public static class FindingRules
    {
        // The exit code of an install, in the shapes the logs use: "exitcode: 1603", "exit code (1603)", "return value 3".
        // A failure said in words, or an error with a code that is not zero. "error 0", "0x00000000" and "failure count = 0" are not failures.
        const string Bad = @"(?:\bfail(?:ed|ure)?\b(?!\W{0,4}count)|\btimed[ -]?out\b|\berror\b\W{0,4}(?:code\W{0,4})?(?:0x[0-9a-f]*[1-9a-f][0-9a-f]*|[1-9]\d*)\b)";

        const string ExitCode = @"(?:exit ?code|exitcode|return(?:ed)? ?code)[^\w-]{0,12}(?<code>-?\d{1,10}|0x[0-9a-f]{1,8})\b";

        static string[] S(params string[] s)
        {
            return s;
        }

        static long[] L(params long[] l)
        {
            return l;
        }

        public static readonly FindingRule[] All =
        {
            new FindingRule
            {
                Id = "msi-1603", Severity = FindingSeverity.Problem, Title = "MSI install failed with 1603",
                Meaning = "Windows Installer stopped with a fatal error. 1603 is a general code, so the real cause is in the MSI log, not in this log.",
                Next = S("Add /l*v to the msiexec command line and search the MSI log for \"return value 3\".",
                    "Read the lines just above that line. They name the action that failed.",
                    "Check the install context, the free disk space and any older version of the product."),
                Patterns = S(ExitCode, @"Fatal error during installation"), Codes = L(1603), Needles = S("1603", "0x643", "Fatal error")
            },
            new FindingRule
            {
                Id = "msi-1618", Severity = FindingSeverity.Warning, Title = "Another installation was in progress (1618)",
                Meaning = "Windows Installer was busy with another installation, so this one could not start. The agent usually tries again later.",
                Next = S("Check whether another install, a Windows update or a restart was running at that time.",
                    "If it repeats, look for a stuck msiexec.exe process or a restart that is waiting."),
                Patterns = S(ExitCode, @"Another installation is already in progress"), Codes = L(1618), Needles = S("1618", "0x652", "already in progress")
            },
            new FindingRule
            {
                Id = "exit-reboot", Severity = FindingSeverity.Hint, Title = "Restart needed, or a newer version is installed",
                Meaning = "The installer returned 3010 or 1641 (a restart is needed) or 1638 (another version of the product is already installed). These are not failures by themselves.",
                Next = S("Restart the device if 3010 or 1641 was returned, then check the deployment again.",
                    "For 1638, check whether a newer version is installed and whether the deployment should replace it."),
                Patterns = S(ExitCode), Codes = L(1638, 1641, 3010), Needles = S("1638", "1641", "3010"), SeenLabel = "Exit codes"
            },
            new FindingRule
            {
                Id = "exit-unmatched", Severity = FindingSeverity.Problem, Title = "Install ended with an unexpected exit code",
                Meaning = "The install command ended with a code that the deployment type does not list as a success, so ConfigMgr counts it as a failure.",
                Next = S("Look the code up in Error lookup or in the vendor's documentation.",
                    "If the code means success or a restart, add it to the return codes of the deployment type.",
                    "Run the same command line on a test device and read the installer's own log."),
                Files = @"AppEnforce",
                Patterns = S(@"Unmatched exit code \((?<code>-?\d+)\)", @"Matched exit code (?<code>-?\d+) to a (?:Failure|Fast ?Retry)"),
                Codes = L(0, 1603, 1618, 1638, 1641, 1707, 3010), CodesExclude = true, Needles = S("exit code"), SeenLabel = "Exit codes"
            },
            new FindingRule
            {
                Id = "detect-after-install", Severity = FindingSeverity.Problem, Title = "The app was not detected after a successful install",
                Meaning = "The installer ended with a success code, but the detection method did not find the app right after. ConfigMgr then reports the install as failed.",
                Next = S("Compare the detection method with what the installer really writes: a registry key, a file or a product code.",
                    "Check that detection runs in the same context (system or user) and for the same architecture (32 or 64 bit).",
                    "Test the detection method on a device where the app is installed."),
                Files = @"AppEnforce", Patterns = S(@"terminated with exit ?code\W{0,3}(?:0|1707|3010|1641)\b"), Needles = S("terminated with"),
                Then = @"not discovered|not detected", ThenComponent = @"AppDiscovery", ThenRows = 300, ThenSeconds = 10
            },
            new FindingRule
            {
                Id = "content-download", Severity = FindingSeverity.Warning, Title = "Content download failed or was tried again",
                Meaning = "The client could not download the content of a deployment from a distribution point, or had to try again. Common causes are name resolution, a blocked path, or a distribution point that does not have the content.",
                Next = S("Read the error code in the line. 0x80072EE7 is a name problem, 0x80190194 is HTTP 404 (the content is not on the point) and 0x87D00607 means no point has it.",
                    "Test the address of the distribution point from the device, in a browser or with ping.",
                    "Check that the content is distributed and that the device's boundary group has a distribution point."),
                Files = @"^(?:CAS|ContentTransferManager|DataTransferService|DTS)",
                Patterns = S(@"Download of content .{0,300}?" + Bad, @"will be retried", @"(?:BITS|download|transfer|job).{0,120}?(?:fail|error)\w*.{0,60}?0x(?!0{8}\b)[0-9a-f]{8}",
                    @"0x87D00607|0x80190194|0x80070005", @"Retry(?:ing)? (?:the )?(?:download|job)"),
                Needles = S("fail", "retr", "0x87D00607", "0x80190194", "0x80070005")
            },
            new FindingRule
            {
                Id = "no-dp", Severity = FindingSeverity.Problem, Title = "No distribution point or boundary group for the content",
                Meaning = "The client asked where to get content and no distribution point answered. Usually the device is outside every boundary group, or no point in its groups has the content.",
                Next = S("Check that the device's IP address or AD site is in a boundary group.",
                    "Check that the boundary group has a distribution point, or that fallback is allowed.",
                    "Check that the content is distributed to that point."),
                Files = @"LocationServices|CAS|ContentTransferManager|DataTransferService|execmgr",
                Patterns = S(@"\bno (?:available )?distribution points?\b", @"Failed to find (?:any )?(?:DP|distribution point)", @"returned 0 (?:distribution points?|locations?)",
                    @"(?:DP|distribution point) locations? (?:is|are) empty", @"\bno (?:content )?locations? (?:were )?(?:found|available)"),
                Needles = S("distribution point", "DP", "location")
            },
            new FindingRule
            {
                Id = "access-denied", Severity = FindingSeverity.Warning, Title = "Access denied (0x80070005)",
                Meaning = "Something tried to read, write or run a file, key or service and Windows refused. The account that runs the step lacks the right, or security software blocked it.",
                Next = S("Find out which account runs the step: SYSTEM, the signed-in user or a service account.",
                    "Check the permissions of the file, folder or key named in the lines before the error.",
                    "Check the logs of security software and application control, such as Defender, AppLocker or WDAC."),
                Patterns = S(@"0x80070005|\bE_ACCESSDENIED\b|\bAccess (?:is )?denied\b"), Needles = S("80070005", "ACCESSDENIED", "denied")
            },
            new FindingRule
            {
                Id = "disk-full", Severity = FindingSeverity.Problem, Title = "Not enough disk space (0x80070070)",
                Meaning = "Windows reported that the disk is full. Downloads, unpacking and installs all need free space.",
                Next = S("Check the free space on the system drive and on the drive the content goes to.",
                    "Clean up the ConfigMgr client cache or raise its size.",
                    "Remove temporary files and old update downloads."),
                Patterns = S(@"0x80070070|not enough (?:disk )?space|no space left on (?:the )?device|ERROR_DISK_FULL|insufficient disk space"),
                Needles = S("80070070", "space", "DISK_FULL")
            },
            new FindingRule
            {
                Id = "ime-timeout", Severity = FindingSeverity.Problem, Title = "An Intune app install timed out",
                Meaning = "The Intune Management Extension stopped waiting for a Win32 app install. The limit is 60 minutes unless the app sets another time.",
                Next = S("Check that the install command is silent and does not wait for input or show a window.",
                    "Check whether the installer needs a restart or waits for another install to end.",
                    "Raise the maximum run time in the app only if the install really needs longer."),
                Files = @"IntuneManagementExtension|AppWorkload|AppActionProcessor",
                Patterns = S(@"\b(?:install|installation|execution|process)\b.{0,80}?\btimed[ -]?out\b", @"\btimed[ -]?out\b.{0,80}?\b(?:install|installation)\b",
                    @"\btime[ -]?out (?:occurred|exceeded|reached|expired)\b", @"\btimeout (?:occurred|exceeded|reached|expired|waiting)\b"),
                Needles = S("time out", "timed out", "timed-out", "timeout", "time-out")
            },
            new FindingRule
            {
                Id = "ime-detect", Severity = FindingSeverity.Problem, Title = "A Win32 app was not detected after its install",
                Meaning = "The Intune Management Extension ran the install, but the detection rule did not find the app afterwards, so it reports the install as failed (0x87D1041C).",
                Next = S("Compare the detection rule with what the installer really writes: a registry key, a file or a product code.",
                    "Check that the app is installed for the system or the user as the rule expects.",
                    "Test the detection rule on a device where the app is installed."),
                Files = @"IntuneManagementExtension|AppWorkload|AppActionProcessor",
                Patterns = S(@"not detected after (?:the )?install(?:ation)?", @"\bdetect(?:ion|ed)?\b.{0,60}\bafter (?:the )?install(?:ation)?.{0,40}(?:fail|not)", @"0x87D1041C"),
                Needles = S("detect", "87D1041C")
            },
            new FindingRule
            {
                Id = "ime-download", Severity = FindingSeverity.Warning, Title = "An Intune app or policy download failed",
                Meaning = "The Intune Management Extension could not download an app, a script or a policy from Intune, the content delivery network or Delivery Optimization.",
                Next = S("Check that the device reaches the Intune service and its content addresses without a proxy that inspects the traffic.",
                    "Check the free disk space and the Delivery Optimization settings.",
                    "The next check-in tries again. Sync the device to try again now."),
                Files = @"IntuneManagementExtension|AppWorkload|AppActionProcessor",
                Patterns = S(@"\bdownload(?:ed|ing)?\b.{0,60}?" + Bad, @"could not be downloaded", @"failed to download", @"Delivery Optimization.{0,60}?" + Bad),
                Needles = S("download", "Delivery Optimization")
            },
            new FindingRule
            {
                Id = "script-failed", Severity = FindingSeverity.Problem, Title = "A PowerShell script or remediation failed",
                Meaning = "A script that Intune ran on this device ended with an exit code other than 0, or Intune marked its policy as failed.",
                Next = S("Read the lines just before it. AgentExecutor.log shows the output and the errors of the script.",
                    "Run the script on a test device as SYSTEM, with the same PowerShell version and the same 32 or 64 bit setting.",
                    "Check that the script ends with the exit code you expect."),
                Files = @"IntuneManagementExtension|AgentExecutor",
                Patterns = S(@"(?:script|remediation).{0,100}?(?:finished|exited|ended|completed|returned|failed).{0,40}?exit ?code\W{0,6}(?<code>-?\d+)",
                    @"policy result\s*=\s*Failed(?:\s*\(exit code\s*(?<code>-?\d+)\))?"),
                Codes = L(0), CodesExclude = true, Needles = S("script", "policy result"), SeenLabel = "Exit codes"
            },
            new FindingRule
            {
                // In HealthScripts.log a detection script ends with 1 when it found what it looks for; that is its answer, not a failure.
                Id = "remediation-failed", Severity = FindingSeverity.Problem, Title = "A PowerShell script or remediation failed",
                Meaning = "A remediation script ended with an exit code other than 0 or 1, or Intune marked its policy as failed. A detection script that ends with 1 found what it looks for, which is not a failure.",
                Next = S("Read the lines just before it. HealthScripts.log shows the output and the errors of the script.",
                    "Run the script on a test device as SYSTEM, with the same PowerShell version and the same 32 or 64 bit setting.",
                    "Check that the script ends with the exit code you expect."),
                Files = @"HealthScripts",
                Patterns = S(@"(?:script|remediation).{0,100}?(?:finished|exited|ended|completed|returned|failed).{0,40}?exit ?code\W{0,6}(?<code>-?\d+)",
                    @"policy result\s*=\s*Failed(?:\s*\(exit code\s*(?<code>-?\d+)\))?"),
                Codes = L(0, 1), CodesExclude = true, Needles = S("script", "policy result"), SeenLabel = "Exit codes"
            },
            new FindingRule
            {
                Id = "ts-failed", Severity = FindingSeverity.Problem, Title = "A task sequence step failed",
                Meaning = "A step of the task sequence ended with an error. Unless the step is set to continue on error, the task sequence stops there.",
                Next = S("Read smsts.log from the line \"Failed to run the action\" upwards. The command line and the output of the step are just before it.",
                    "Look up the error code and fix the cause: the content, the command line, the disk or a driver.",
                    "In Windows PE, press F8 to open a command prompt and read the log on the device."),
                Files = @"smsts",
                Patterns = S(@"Failed to run the action:\s*(?<what>[^.\r\n]+)", @"\bAction failed\b", @"The execution of the group .{0,100}? has failed and the execution has been aborted"),
                Needles = S("Failed to run", "Action failed", "has failed"), SeenLabel = "Steps"
            },
            new FindingRule
            {
                Id = "wu-0x800f0922", Severity = FindingSeverity.Problem, Title = "A Windows update failed with 0x800f0922",
                Meaning = "Servicing could not finish installing an update (CBS_E_INSTALLERS_FAILED). Often the system partition is full, a VPN or network dropped, or one component failed to install.",
                Next = S("Check the free space on the EFI or System Reserved partition.",
                    "Disconnect the VPN and try the update again.",
                    "Run DISM /Online /Cleanup-Image /RestoreHealth, then try again."),
                Files = @"CBS|CbsPersist|WindowsUpdate|WUAHandler|UpdatesDeployment|UpdatesHandler|DISM", Formats = S("cbs"),
                Patterns = S(@"0x800f0922"), Needles = S("800f0922")
            },
            new FindingRule
            {
                Id = "wu-0x800f081f", Severity = FindingSeverity.Problem, Title = "The files for a Windows update were not found (0x800f081f)",
                Meaning = "Windows could not find the files it needs to install or repair an update or a feature (CBS_E_SOURCE_MISSING).",
                Next = S("Run DISM /Online /Cleanup-Image /RestoreHealth with a source: /Source:wim:D:\\sources\\install.wim:1 /LimitAccess.",
                    "Check that the device can reach Windows Update or WSUS for the repair files.",
                    "If a feature on demand is the cause, check the group policy for the source of optional components."),
                Files = @"CBS|CbsPersist|WindowsUpdate|WUAHandler|UpdatesDeployment|UpdatesHandler|DISM", Formats = S("cbs"),
                Patterns = S(@"0x800f081f"), Needles = S("800f081f")
            },
            new FindingRule
            {
                Id = "wu-0x80073712", Severity = FindingSeverity.Problem, Title = "A file is missing in the component store (0x80073712)",
                Meaning = "Servicing found a file in the component store that is missing or damaged (ERROR_SXS_COMPONENT_STORE_CORRUPT), so the update cannot install.",
                Next = S("Run DISM /Online /Cleanup-Image /RestoreHealth, then sfc /scannow.",
                    "Search CBS.log for \"Repair failed\" or \"CSI Payload Corrupt\" to see which files are affected.",
                    "If it keeps failing, repair the store from the install media."),
                Files = @"CBS|CbsPersist|WindowsUpdate|WUAHandler|UpdatesDeployment|UpdatesHandler|DISM", Formats = S("cbs"),
                Patterns = S(@"0x80073712"), Needles = S("80073712")
            },
            new FindingRule
            {
                Id = "cbs-corrupt", Severity = FindingSeverity.Problem, Title = "Damaged files in the Windows component store",
                Meaning = "Servicing found damaged or missing payload files and could not repair them.",
                Next = S("Run DISM /Online /Cleanup-Image /RestoreHealth, then sfc /scannow.",
                    "Search CBS.log for \"Repair failed\" to see which files are missing."),
                Files = @"CBS|CbsPersist|DISM", Formats = S("cbs"),
                Patterns = S(@"CSI Payload Corrupt", @"\bRepair failed\b", @"Cannot repair member file", @"STATUS_SXS_COMPONENT_STORE_CORRUPT", @"component store (?:is )?corrupt"),
                Needles = S("Corrupt", "Repair failed", "Cannot repair")
            },
            new FindingRule
            {
                Id = "pki-client", Severity = FindingSeverity.Warning, Title = "A certificate problem for the ConfigMgr client",
                Meaning = "The client could not get, check or use a certificate for talking to the management point. Without it the client cannot register or send messages.",
                Next = S("Check that the device has a valid client authentication certificate in the local computer's Personal store.",
                    "Check that the device trusts the issuing CA and can reach the revocation list (CRL) addresses.",
                    "Check the date and time of the device."),
                Files = @"ClientIDManagerStartup|CcmMessaging|ClientLocation|LocationServices|CertificateMaintenance",
                Patterns = S(@"(?:fail|unable|cannot|could not|error)\w*.{0,80}?certificate", @"certificate.{0,80}?(?:fail|invalid|not found|expired|revoked|not trusted|untrusted|missing)",
                    @"0x80092012|0x80092013|0x800b0109|0x800b010a|0x80090325|0x80072F0D", @"\bPKI\b.{0,60}?(?:fail|error)"),
                Needles = S("certificate", "PKI", "0x8009", "0x800b", "80072F0D")
            },
            new FindingRule
            {
                Id = "wmi-error", Severity = FindingSeverity.Problem, Title = "A WMI error",
                Meaning = "A WMI query or provider failed (0x80041001 is a general failure, 0x80041013 a provider that did not load). ConfigMgr depends on WMI, so a damaged repository breaks inventory, policy and deployments.",
                Next = S("Run winmgmt /verifyrepository. If it is not consistent, run winmgmt /salvagerepository.",
                    "Check the Microsoft-Windows-WMI-Activity/Operational event log for the provider that failed.",
                    "Repair or reinstall the ConfigMgr client after the repository is healthy."),
                Patterns = S(@"0x80041001|0x80041013|0x80041010|0x8004100e", @"\bWMI (?:repository|provider)\b.{0,40}?(?:corrupt|fail)"),
                Needles = S("8004100", "8004101", "WMI")
            },
            new FindingRule
            {
                Id = "office-install-failed", Severity = FindingSeverity.Problem, Title = "Microsoft 365 Apps install failed",
                Meaning = "The Office Click-to-Run setup reported a failure or an error code, so Microsoft 365 Apps were not fully installed. Intune installs them through the Office CSP and shows the error code as the status.",
                Next = S("Read the setup log from the first line with the level Unexpected. Setup logs are named like COMPUTERNAME-20261103-0912.log in C:\\Windows\\Temp.",
                    "Look up the error code (17000 to 17100) and check that the device reaches the Office content network without a proxy blocking it.",
                    "Check free disk space, and that no other Office install or update is running."),
                Files = @"-\d{8}-\d{4}[a-z]?\.log$", Formats = S("c2r"),
                Patterns = S(@"\bError ?Code\W{0,4}\d{5}-\d+", @"\b(?:Install(?:ation)?|Setup|Update|Operation)\b.{0,40}?\bfailed\b", @"\bFailed to (?:complete|install|apply|download)\b"),
                Needles = S("failed", "Error Code", "ErrorCode")
            }
        };

        public static FindingRule Find(string id)
        {
            foreach (FindingRule r in All) if (r.Id == id) return r;
            return null;
        }
    }

    // One finding: a rule that matched, with the rows that matched.
    public sealed class Finding
    {
        public FindingRule Rule;
        // How many times it happened. Rows that follow each other count once.
        public int Count;
        // The matching rows as entries of the store, in the order they were found.
        public int[] Rows = new int[0];
        // The time of the first and the last matching row, or Store.NoTime.
        public long First = Store.NoTime, Last = Store.NoTime;
        // Values the rule picked out of the rows, such as exit codes or task sequence steps.
        public string[] Seen = new string[0];
        // The count or the rows stopped at the limit.
        public bool Capped;
        HashSet<int> set;

        public int FirstEntry
        {
            get { return Rows.Length > 0 ? Rows[0] : -1; }
        }

        public bool Has(int entry)
        {
            if (set == null)
            {
                HashSet<int> s = new HashSet<int>();
                foreach (int r in Rows) s.Add(r);
                set = s;
            }
            return set.Contains(entry);
        }

        // The rows as a set that is never changed, so a filter can use it from another thread.
        public HashSet<int> RowSet()
        {
            Has(-1);
            return set;
        }
    }

    // What a scan found so far. Never changed after it is made, so the window can read it without a lock.
    public sealed class FindingsResult
    {
        public static readonly FindingsResult None = new FindingsResult();
        public readonly List<Finding> Items;
        public int Scanned;
        // Changes when the findings change, so the window knows when to draw them again.
        public int Version;

        public FindingsResult()
        {
            Items = new List<Finding>();
        }

        public FindingsResult(List<Finding> items, int version, int scanned)
        {
            Items = items;
            Version = version;
            Scanned = scanned;
        }

        public int Count(FindingSeverity s)
        {
            int n = 0;
            foreach (Finding f in Items) if (f.Rule.Severity == s) n++;
            return n;
        }

        public bool Any
        {
            get { return Items.Count > 0; }
        }

        // The worst severity found. Only meaningful when Any.
        public FindingSeverity Worst
        {
            get
            {
                FindingSeverity w = FindingSeverity.Hint;
                foreach (Finding f in Items) if (f.Rule.Severity > w) w = f.Rule.Severity;
                return w;
            }
        }

        // The findings that matched this row.
        public List<Finding> For(int entry)
        {
            List<Finding> l = new List<Finding>();
            foreach (Finding f in Items) if (f.Has(entry)) l.Add(f);
            return l;
        }

        // The findings that matched at least one of these rows.
        public List<Finding> ForRows(int[] entries)
        {
            List<Finding> l = new List<Finding>();
            foreach (Finding f in Items)
            {
                foreach (int e in entries) if (f.Has(e)) { l.Add(f); break; }
            }
            return l;
        }

        public Finding Find(string ruleId)
        {
            foreach (Finding f in Items) if (f.Rule.Id == ruleId) return f;
            return null;
        }

        // For the window: these count kinds of known issue, not the problems of What happened.
        public string KindsSummary()
        {
            return Items.Count == 0 ? Summary() : Items.Count + (Items.Count == 1 ? " kind" : " kinds") + " of known issue: " + Summary();
        }

        public string Summary()
        {
            int p = Count(FindingSeverity.Problem), w = Count(FindingSeverity.Warning), h = Count(FindingSeverity.Hint);
            List<string> parts = new List<string>();
            if (p > 0) parts.Add(p + (p == 1 ? " problem" : " problems"));
            if (w > 0) parts.Add(w + (w == 1 ? " warning" : " warnings"));
            if (h > 0) parts.Add(h + (h == 1 ? " hint" : " hints"));
            return parts.Count == 0 ? "No known problems found" : string.Join(", ", parts.ToArray());
        }
    }

    // Looks for the rules in the rows of a store, in the order of the merged list. It reads only the rows it has not read
    // yet, so a Live log is scanned a few rows at a time. Run ScanTo on a worker thread; the store is only read.
    public sealed class FindingScanner
    {
        public const int MaxCount = 1000;
        public const int MaxRows = 5000;
        const int MaxSeen = 6;
        const int Collapse = 4;
        const long CollapseTicks = 2 * TimeSpan.TicksPerSecond;
        const int MaxPending = 50;

        sealed class State
        {
            public int Count;
            public readonly List<int> Rows = new List<int>();
            public long First = long.MaxValue, Last = long.MinValue;
            public readonly List<string> Seen = new List<string>();
            public bool Capped;
            // Per source: where the last match was, so rows next to it join the same count.
            public int[] LastLine = new int[0];
            public long[] LastKey = new long[0];
            public bool[] Open = new bool[0];
            public readonly List<Pend> Pending = new List<Pend>();
        }

        struct Pend
        {
            public int Entry, Pos;
            public long Key;
        }

        readonly Store st;
        readonly FindingRule[] rules;
        readonly State[] states;
        readonly List<bool[]> applies = new List<bool[]>();
        readonly object sync = new object();
        volatile bool cancelled;
        volatile FindingsResult published = FindingsResult.None;
        int scanned, sourcesKnown, version;

        public FindingScanner(Store st) : this(st, FindingRules.All)
        {
        }

        public FindingScanner(Store st, FindingRule[] rules)
        {
            this.st = st;
            this.rules = rules;
            states = new State[rules.Length];
            for (int k = 0; k < rules.Length; k++)
            {
                states[k] = new State();
                applies.Add(new bool[0]);
            }
        }

        public Store Store
        {
            get { return st; }
        }

        public int Scanned
        {
            get { return scanned; }
        }

        public void Cancel()
        {
            cancelled = true;
        }

        // The result of the last scan that finished.
        public FindingsResult Result
        {
            get { return published; }
        }

        void LearnSources()
        {
            int n = st.Sources.Count;
            if (n == sourcesKnown) return;
            for (int k = 0; k < rules.Length; k++)
            {
                bool[] a = new bool[n];
                bool[] old = applies[k];
                Array.Copy(old, a, Math.Min(old.Length, n));
                for (int s = sourcesKnown; s < n; s++) a[s] = rules[k].AppliesTo(st.Sources[s].Format, st.Sources[s].Name);
                applies[k] = a;
                State state = states[k];
                Array.Resize(ref state.LastLine, n);
                Array.Resize(ref state.LastKey, n);
                Array.Resize(ref state.Open, n);
            }
            sourcesKnown = n;
        }

        // Reads the rows up to position count of the merged list. Returns false when it was cancelled.
        public bool ScanTo(int count)
        {
            lock (sync)
            {
                if (cancelled) return false;
                count = Math.Min(count, st.Count);
                if (count <= scanned) return true;
                LearnSources();
                int[] order = st.Order;
                bool changed = false;
                int first = scanned;
                // Each rule has its own state, so the rules can read the rows side by side.
                System.Threading.Tasks.Parallel.For(0, rules.Length, delegate (int k)
                {
                    State s = states[k];
                    FindingRule r = rules[k];
                    for (int o = first; o < count; o++)
                    {
                        if ((o & 1023) == 0 && cancelled) return;
                        int i = order != null && o < order.Length ? order[o] : o;
                        if (i >= st.Count) continue;
                        string m = st.Msg[i];
                        if (string.IsNullOrEmpty(m)) continue;
                        int src = st.Src[i];
                        int comp = st.Comp[i];
                        string cn = comp >= 0 ? st.CompNames[comp] : null;
                        // The second part may be in another log than the first.
                        if (r.HasThen && s.Pending.Count > 0 && ResolvePending(k, i, o, m, cn)) changed = true;
                        if (!applies[k][src]) continue;
                        if (r.HasThen)
                        {
                            if (s.Count >= MaxCount) continue;
                            string seen0;
                            if (r.IsMatch(m, cn, out seen0))
                            {
                                if (s.Pending.Count >= MaxPending) s.Pending.RemoveAt(0);
                                Pend p = new Pend();
                                p.Entry = i;
                                p.Pos = o;
                                p.Key = st.Key[i];
                                s.Pending.Add(p);
                            }
                            continue;
                        }
                        if (s.Count >= MaxCount) { s.Capped = true; continue; }
                        string seen;
                        if (!r.IsMatch(m, cn, out seen)) continue;
                        Record(s, i, src, seen, true, true);
                        changed = true;
                    }
                });
                if (cancelled) return false;
                scanned = count;
                Publish(changed);
                return true;
            }
        }

        // A row may be the second part of a rule that waits for one. The newest waiting first part is used.
        bool ResolvePending(int k, int entry, int pos, string msg, string comp)
        {
            State s = states[k];
            FindingRule r = rules[k];
            long key = st.Key[entry];
            for (int p = s.Pending.Count - 1; p >= 0; p--)
            {
                Pend pe = s.Pending[p];
                bool late = pos - pe.Pos > r.ThenRows;
                if (!late && key != long.MinValue && pe.Key != long.MinValue && key - pe.Key > r.ThenSeconds * TimeSpan.TicksPerSecond) late = true;
                if (late) s.Pending.RemoveAt(p);
            }
            if (s.Pending.Count == 0 || !r.IsThen(msg, comp)) return false;
            Pend first = s.Pending[s.Pending.Count - 1];
            s.Pending.Clear();
            if (s.Count >= MaxCount) { s.Capped = true; return false; }
            Record(s, first.Entry, st.Src[first.Entry], null, false, true);
            Record(s, entry, st.Src[entry], null, false, false);
            return true;
        }

        void Record(State s, int entry, int src, string seen, bool collapse, bool counts)
        {
            long key = st.Key[entry];
            int line = st.Line[entry];
            bool same = false;
            if (collapse && s.Open[src])
            {
                if (line > 0 && s.LastLine[src] > 0) same = line >= s.LastLine[src] && line - s.LastLine[src] <= Collapse;
                else if (key != long.MinValue && s.LastKey[src] != long.MinValue) same = Math.Abs(key - s.LastKey[src]) <= CollapseTicks;
            }
            if (!same && counts) s.Count++;
            s.Open[src] = collapse;
            s.LastLine[src] = line;
            s.LastKey[src] = key;
            if (s.Rows.Count < MaxRows) s.Rows.Add(entry);
            else s.Capped = true;
            long t = st.Time[entry] != Store.NoTime ? st.Time[entry] : key;
            if (t != long.MinValue)
            {
                if (t < s.First) s.First = t;
                if (t > s.Last) s.Last = t;
            }
            if (seen != null && s.Seen.Count < MaxSeen && !s.Seen.Contains(seen)) s.Seen.Add(seen);
        }

        void Publish(bool changed)
        {
            if (!changed && published != FindingsResult.None)
            {
                published = new FindingsResult(published.Items, published.Version, scanned);
                return;
            }
            FindingsResult res = new FindingsResult();
            res.Scanned = scanned;
            res.Version = ++version;
            for (int k = 0; k < rules.Length; k++)
            {
                State s = states[k];
                if (s.Count == 0) continue;
                Finding f = new Finding();
                f.Rule = rules[k];
                f.Count = s.Count;
                f.Rows = s.Rows.ToArray();
                f.First = s.First == long.MaxValue ? Store.NoTime : s.First;
                f.Last = s.Last == long.MinValue ? Store.NoTime : s.Last;
                f.Seen = s.Seen.ToArray();
                f.Capped = s.Capped || s.Count >= MaxCount;
                res.Items.Add(f);
            }
            res.Items.Sort(delegate (Finding a, Finding b)
            {
                int c = b.Rule.Severity.CompareTo(a.Rule.Severity);
                if (c != 0) return c;
                long ta = a.First == Store.NoTime ? long.MaxValue : a.First;
                long tb = b.First == Store.NoTime ? long.MaxValue : b.First;
                c = ta.CompareTo(tb);
                return c != 0 ? c : string.CompareOrdinal(a.Rule.Id, b.Rule.Id);
            });
            published = res;
        }

        // Reads the whole store at once. For tests and for exports that have no window.
        public static FindingsResult Scan(Store st)
        {
            FindingScanner s = new FindingScanner(st);
            s.ScanTo(st.Count);
            return s.Result;
        }
    }

    // The findings as text: for Copy for ticket and the HTML report.
    public static class FindingsText
    {
        public static string SeverityName(FindingSeverity s)
        {
            return s == FindingSeverity.Problem ? "Problem" : s == FindingSeverity.Warning ? "Warning" : "Hint";
        }

        public static string Times(int count)
        {
            return count == 1 ? "1 time" : count.ToString("N0", CultureInfo.InvariantCulture) + " times";
        }

        // The time of a finding in short words: "08:47:43", or with the date when it is not the same day as the last one.
        public static string When(Finding f)
        {
            if (f.First == Store.NoTime) return "";
            DateTime a = new DateTime(f.First);
            if (f.Last == Store.NoTime || f.Last == f.First) return a.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            DateTime b = new DateTime(f.Last);
            if (a.Date == b.Date) return a.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " to " + b.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            return a.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " to " + b.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        // The block for Copy for ticket, or "" when there are no findings.
        public static string Ticket(List<Finding> list)
        {
            if (list == null || list.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("\r\nFindings\r\n");
            foreach (Finding f in list)
            {
                sb.Append(SeverityName(f.Rule.Severity)).Append(": ").Append(f.Rule.Title).Append(" (").Append(Times(f.Count)).Append(")  ").Append(f.Rule.Meaning).Append("\r\n");
            }
            return sb.ToString();
        }

        // The section of the HTML report, or "".
        public static string Html(List<Finding> list)
        {
            if (list == null || list.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("<h2>Findings</h2>\r\n<ul>\r\n");
            foreach (Finding f in list)
            {
                sb.Append("<li><b>").Append(Exporter.Escape(f.Rule.Title)).Append("</b> (").Append(SeverityName(f.Rule.Severity).ToLowerInvariant()).Append(", ").Append(Times(f.Count)).Append("). ")
                  .Append(Exporter.Escape(f.Rule.Meaning)).Append("</li>\r\n");
            }
            sb.Append("</ul>\r\n");
            return sb.ToString();
        }
    }
}
