namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // What happened: the story of the open logs. Each extractor has made-up lines of its own.
    static partial class Program
    {
        static readonly DateTime StoryDay = new DateTime(2026, 12, 5);

        // Rows are "log|format|component|time|level|message". Level is i, w or e. Logs are made in the order they first appear.
        static Store StoryStore(params string[] rows)
        {
            Store st = new Store();
            Dictionary<string, LogSource> map = new Dictionary<string, LogSource>();
            foreach (string row in rows)
            {
                string[] f = row.Split(new char[] { '|' }, 6);
                LogSource src;
                if (!map.TryGetValue(f[0], out src))
                {
                    src = new LogSource(f[0], st.Sources.Count);
                    src.Format = f[1];
                    st.Sources.Add(src);
                    map[f[0]] = src;
                }
                src.CurLine++;
                long t = Store.NoTime;
                if (f[3].Length > 0) t = StoryDay.Add(TimeSpan.Parse(f[3], CultureInfo.InvariantCulture)).Ticks;
                byte sev = f[4] == "e" ? (byte)3 : f[4] == "w" ? (byte)2 : (byte)1;
                st.Add(src, f[5], t, 0, sev, st.CompId(f[2]), 101, -1);
            }
            st.BuildOrder();
            return st;
        }

        static Story StoryOf(Store st, Func<string, string> names)
        {
            return StoryEngine.Build(st, st.Count, FindingScanner.Scan(st), names, null);
        }

        static StoryFact StoryFind(Story s, string kind, string contains)
        {
            foreach (StoryFact f in s.Facts) if (f.Kind == kind && (contains == null || f.Text.Contains(contains))) return f;
            return null;
        }

        static string StoryDump(Story s)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(s.Headline);
            foreach (StoryFact f in s.Facts) sb.Append(" || ").Append(f.Severity).Append(' ').Append(f.Kind).Append(' ').Append(f.Text);
            return sb.ToString();
        }

        static string Enf(string t, string msg, string lvl)
        {
            return "AppEnforce.log|cm|AppEnforce|" + t + "|" + lvl + "|" + msg;
        }

        static void StoryTests()
        {
            StoryAppEnforce();
            StoryAppDetection();
            StoryIntuneApps();
            StoryMsiLog();
            StoryTaskSequence();
            StoryUpdates();
            StoryScripts();
            StoryClusters();
            StoryFirstError();
            StoryGapsAndHealth();
            StoryFindingsAndRanking();
            StoryEmptyAndHealthy();
            StoryTextOut();
            StoryCodes();
            StoryPerformance();
            ExplainTests();
            StoryReviewTests();
        }

        static void StoryAppEnforce()
        {
            string app = "App DT \"Contoso VPN 5.1\" ApplicationDeliveryType - ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_5c1d2e3f, Revision - 3, ContentPath - C:\\Windows\\ccmcache\\1, Execution Context - System";
            Store st = StoryStore(
                Enf("10:09:00", "+++ Starting Install enforcement for " + app, "i"),
                Enf("10:09:01", "    Prepared command line: \"C:\\Windows\\system32\\msiexec.exe\" /i \"ContosoVpn51.msi\" /qn /norestart", "i"),
                Enf("10:09:02", "    Process 6944 created for the command line.", "i"),
                Enf("10:12:10", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("10:12:10", "    Looking for exit code 1603 in exit codes table...", "i"),
                Enf("10:12:11", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("10:12:12", "++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [ScopeId_8B1F6A2C/DeploymentType_5c1d2e3f], Revision: 3, User SID: ] ++++++", "e"));
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "app", "Contoso VPN 5.1");
            Check(f != null && f.Severity == FactSeverity.Problem && s.Verdict == StoryVerdict.Problems, "a failed ConfigMgr app is a problem (" + StoryDump(s) + ")");
            Check(f != null && f.Text.Contains("failed at 10:12") && f.Text.Contains("exit code 1603 (fatal error during installation)"), "the fact says when it failed and what 1603 means (" + (f == null ? "" : f.Text) + ")");
            Check(f != null && f.Text.Contains("AppEnforce ran msiexec.exe /i ContosoVpn51.msi /qn /norestart at 10:09"), "the fact says what AppEnforce ran, without folders (" + (f == null ? "" : f.Text) + ")");
            Check(f != null && f.Entry >= 0 && st.Msg[f.Entry].Contains("terminated with exitcode: 1603") && f.Why.Contains("/l*v"), "the fact points at the exit line and says what to check");
            Check(s.Headline == "Contoso VPN 5.1 failed to install." && s.Top != null && s.Top.Meta.Contains("exit code 1603"), "the headline is the top problem and its meta names the code (" + s.Headline + " / " + (s.Top == null ? "" : s.Top.Meta) + ")");
            Check(s.Items.Count == 1 && s.Items[0].Kind == "app" && s.ItemAt(st.Rank[1]) != null && s.ItemAt(st.Rank[1]).Name == "Contoso VPN 5.1", "the install is an item that its rows belong to");

            // Two apps: one installs, one fails; and a third fails once and works at the second try.
            string a2 = "App DT \"Fabrikam PDF Viewer 3.1\" ApplicationDeliveryType - x/DeploymentType_9, Revision - 1";
            string a3 = "App DT \"Northwind Reporter 12.0\" ApplicationDeliveryType - x/DeploymentType_8, Revision - 1";
            st = StoryStore(
                Enf("09:00:00", "+++ Starting Install enforcement for " + a2, "i"),
                Enf("09:00:05", "    Process 100 terminated with exitcode: 0", "i"),
                Enf("09:00:05", "    Matched exit code 0 to a Success entry in exit codes table.", "i"),
                Enf("09:00:06", "    Performing detection of app deployment type Fabrikam PDF Viewer 3.1 for system.", "i"),
                Enf("09:00:07", "+++ Discovered application [AppDT Id: x, Revision: 1]", "i"),
                Enf("09:00:08", "++++++ App enforcement completed (8 seconds) for App DT \"Fabrikam PDF Viewer 3.1\" [x], Revision: 1 ++++++", "i"),
                Enf("09:10:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:10:05", "    Process 200 terminated with exitcode: 1618", "i"),
                Enf("09:10:05", "    Matched exit code 1618 to a FastRetry entry in exit codes table.", "i"),
                Enf("09:10:06", "++++++ App enforcement completed (6 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"),
                Enf("09:50:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:50:09", "    Process 300 terminated with exitcode: 3010", "i"),
                Enf("09:50:09", "    Matched exit code 3010 to a SoftReboot entry in exit codes table.", "i"),
                Enf("09:50:10", "++++++ App enforcement completed (10 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"));
            s = StoryOf(st, null);
            StoryFact rec = StoryFind(s, "app", "Northwind Reporter 12.0");
            Check(rec != null && rec.Severity == FactSeverity.Info && rec.Text.Contains("on attempt 2") && rec.Text.Contains("The first attempt at 09:10 could not start: exit code 1618 (another installation is already in progress)") && !rec.Text.Contains("failed"), "an app that waited for another install (1618) and then installed is information, not a failure (" + (rec == null ? "" : rec.Text) + ")");
            Check(StoryFind(s, "good", "Fabrikam PDF Viewer 3.1 installed") != null && s.Verdict == StoryVerdict.Healthy, "an app that installed is good news, and waiting for another install is no warning (" + StoryDump(s) + ")");

            // A real failure first, then it works: a warning with both attempts.
            st = StoryStore(
                Enf("09:10:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:10:05", "    Process 200 terminated with exitcode: 1603", "i"),
                Enf("09:10:05", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("09:10:06", "++++++ App enforcement completed (6 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"),
                Enf("09:50:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:50:09", "    Process 300 terminated with exitcode: 0", "i"),
                Enf("09:50:09", "    Matched exit code 0 to a Success entry in exit codes table.", "i"),
                Enf("09:50:10", "++++++ App enforcement completed (10 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"));
            s = StoryOf(st, null);
            rec = StoryFind(s, "app", "Northwind Reporter 12.0");
            Check(rec != null && rec.Severity == FactSeverity.Warning && rec.Text.Contains("installed at 09:50 on attempt 2") && rec.Text.Contains("The first attempt at 09:10 failed with exit code 1603") && s.Verdict == StoryVerdict.Warnings, "an app that failed once and then installed is a warning, not a failure (" + StoryDump(s) + ")");

            // The last attempt is 1618: the client will try again. That is a warning, not a failed app.
            st = StoryStore(
                Enf("09:10:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:10:05", "    Process 200 terminated with exitcode: 1618", "i"),
                Enf("09:10:05", "    Matched exit code 1618 to a FastRetry entry in exit codes table.", "i"),
                Enf("09:10:06", "++++++ App enforcement completed (6 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"));
            s = StoryOf(st, null);
            rec = StoryFind(s, "app", "Northwind Reporter 12.0");
            Check(rec != null && rec.Severity == FactSeverity.Warning && rec.Text.Contains("could not start at 09:10: exit code 1618 (another installation is already in progress)") && rec.Text.Contains("tries again") && !s.Headline.Contains("failed"), "1618 says the client tries again and is not called a failure (" + StoryDump(s) + ")");

            // A restart is needed.
            st = StoryStore(
                Enf("09:50:00", "+++ Starting Install enforcement for " + a3, "i"),
                Enf("09:50:09", "    Process 300 terminated with exitcode: 3010", "i"),
                Enf("09:50:09", "    Matched exit code 3010 to a SoftReboot entry in exit codes table.", "i"),
                Enf("09:50:10", "++++++ App enforcement completed (10 seconds) for App DT \"Northwind Reporter 12.0\" [x], Revision: 1 ++++++", "i"));
            s = StoryOf(st, null);
            StoryFact rb = StoryFind(s, "app", "restart");
            Check(rb != null && rb.Severity == FactSeverity.Info && rb.Text.Contains("exit code 3010") && s.Verdict == StoryVerdict.Healthy, "a restart after an install is information, not a failure (" + StoryDump(s) + ")");

            // An exit code that is not in the tables is said to be unknown.
            st = StoryStore(
                Enf("09:00:00", "+++ Starting Install enforcement for " + a2, "i"),
                Enf("09:00:05", "    Process 100 terminated with exitcode: 31337", "i"),
                Enf("09:00:05", "    Unmatched exit code (31337) is considered an execution failure.", "e"),
                Enf("09:00:08", "++++++ App enforcement completed (8 seconds) for App DT \"Fabrikam PDF Viewer 3.1\" [x], Revision: 1 ++++++", "e"));
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Fabrikam PDF Viewer 3.1");
            Check(f != null && f.Text.Contains("exit code 31337 (not in LogVice's tables, search it with Lookup)") && f.Why.Contains("not in LogVice's tables"), "an unknown exit code is not explained (" + (f == null ? "" : f.Text) + ")");
        }

        static void StoryAppDetection()
        {
            string a = "App DT \"Woodgrove Printer Driver 2.5\" ApplicationDeliveryType - x/DeploymentType_5, Revision - 3";
            Store st = StoryStore(
                Enf("11:00:00", "+++ Starting Install enforcement for " + a, "i"),
                Enf("11:00:04", "    Prepared command line: \"setup.exe\" /S /norestart", "i"),
                Enf("11:00:30", "    Process 311 terminated with exitcode: 0", "i"),
                Enf("11:00:30", "    Matched exit code 0 to a Success entry in exit codes table.", "i"),
                Enf("11:00:31", "    Performing detection of app deployment type Woodgrove Printer Driver 2.5 for system.", "i"),
                Enf("11:00:32", "+++ Application not discovered after installation. Detection rule not satisfied. [AppDT Id: x, Revision: 3]", "e"),
                Enf("11:00:33", "++++++ App enforcement completed (30 seconds) for App DT \"Woodgrove Printer Driver 2.5\" [x], Revision: 3 ++++++", "e"));
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "app", "Woodgrove Printer Driver 2.5");
            Check(f != null && f.Severity == FactSeverity.Problem && f.Text.Contains("was not detected afterwards") && f.Text.Contains("exit code 0 (success)"), "an install that ends with 0 but is not detected is a problem (" + (f == null ? "" : f.Text) + ")");
            Check(f != null && st.Msg[f.Entry].Contains("not discovered after installation") && f.Why.Contains("detection method"), "the fact points at the detection line");
            Check(s.Headline.StartsWith("Woodgrove Printer Driver 2.5 installed, but was not detected afterwards."), "the headline says not detected (" + s.Headline + ")");
            Check(StoryFind(s, "finding", null) == null, "a finding for the same rows is not told a second time (" + StoryDump(s) + ")");

            // Detected after install is fine.
            st = StoryStore(
                Enf("11:00:00", "+++ Starting Install enforcement for " + a, "i"),
                Enf("11:00:30", "    Process 311 terminated with exitcode: 0", "i"),
                Enf("11:00:31", "+++ Discovered application [AppDT Id: x, Revision: 3]", "i"),
                Enf("11:00:33", "++++++ App enforcement completed (30 seconds) for App DT \"Woodgrove Printer Driver 2.5\" [x], Revision: 3 ++++++", "i"));
            s = StoryOf(st, null);
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "good", "Woodgrove Printer Driver 2.5 installed") != null, "an install that is detected afterwards is good news");
        }

        static void StoryIntuneApps()
        {
            string id1 = "e1bdab12-2e72-4351-bf06-908c6a2b7d11", id2 = "3f6b2a47-9c1d-4e58-b0a2-61d7c4e90f33";
            Func<string, string> names = delegate (string id) { return id == id1 ? "Fabrikam PDF Reader 11" : null; };
            string f = "AppWorkload.log|cm|AppWorkload|";
            Store st = StoryStore(
                f + "10:00:00|i|[Win32App][V3Processor] Processing app " + id1 + ", intent Required",
                f + "10:00:03|i|[Win32App][Installer] Running: \"C:\\Windows\\IMECache\\" + id1 + "_2\\setup.exe\" /quiet /norestart",
                f + "10:00:25|i|[Win32App][Installer] Process exited with code 0. This code means success.",
                f + "10:00:26|i|[Win32App][Detection] Detection after install: the app is detected (file exists: C:\\Program Files\\Fabrikam\\pdf.exe)",
                f + "10:00:27|i|[Win32App][ReportingManager] Reporting app " + id1 + " as Installed",
                f + "10:30:00|i|[Win32App][V3Processor] Processing app " + id2 + " (Woodgrove VPN Client 5.3), intent Required",
                f + "10:30:03|i|[Win32App][Installer] Running: msiexec /i \"WoodgroveVpn53.msi\" /qn /norestart",
                f + "10:30:20|i|[Win32App][Installer] Process exited with code 1603. This code means failure.",
                f + "10:30:21|e|[Win32App][ReportingManager] Reporting app " + id2 + " as Failed, error 0x80070643");
            Story s = StoryOf(st, names);
            Check(StoryFind(s, "good", "Fabrikam PDF Reader 11 installed") != null, "an Intune app is named from the names LogVice knows (" + StoryDump(s) + ")");
            StoryFact bad = StoryFind(s, "app", "Woodgrove VPN Client 5.3");
            Check(bad != null && bad.Severity == FactSeverity.Problem && bad.Text.Contains("exit code 1603") && bad.Text.Contains("AppWorkload ran msiexec /i WoodgroveVpn53.msi /qn /norestart at 10:30"), "an Intune app that fails says the exit code and the command (" + (bad == null ? StoryDump(s) : bad.Text) + ")");
            Check(s.Headline == "Woodgrove VPN Client 5.3 failed to install.", "the headline names the failed app, not the one that worked (" + s.Headline + ")");

            // Not detected after install (0x87D1041C).
            st = StoryStore(
                f + "11:00:00|i|[Win32App][V3Processor] Processing app " + id1 + " (Northwind Notes 2.1), intent Required",
                f + "11:00:04|i|[Win32App][Installer] Running: msiexec /i \"NorthwindNotes21.msi\" /qn /norestart",
                f + "11:00:21|i|[Win32App][Installer] Process exited with code 0. This code means success.",
                f + "11:00:22|e|[Win32App][Detection] Detection after install failed. The app was not detected. Error 0x87D1041C (the application was not detected after installation completed successfully).",
                f + "11:00:22|e|[Win32App][ReportingManager] Reporting app " + id1 + " as Failed, error 0x87D1041C");
            s = StoryOf(st, null);
            bad = StoryFind(s, "app", "Northwind Notes 2.1");
            Check(bad != null && bad.Text.Contains("not detected afterwards") && bad.Severity == FactSeverity.Problem, "an Intune app that is not detected afterwards is a problem (" + StoryDump(s) + ")");

            // An app without a name is named by the start of its ID. An app that only came up in the list is not a story.
            st = StoryStore(
                f + "12:00:00|i|[Win32App][V3Processor] Processing app " + id2 + ", intent Required",
                f + "12:00:01|i|[Win32App] Requirement rules for app " + id2 + " are met",
                f + "12:00:02|i|[Win32App][V3Processor] Processing of the app list finished, nothing to do");
            s = StoryOf(st, null);
            Check(StoryFind(s, "app", null) == null && StoryFind(s, "good", null) == null, "an app with no install in the log is not reported");
        }

        static void StoryMsiLog()
        {
            string f = "ContosoVpn51-install.log|plain||";
            Store st = StoryStore(
                f + "|i|=== Logging started: 12/5/2026  10:09:31 ===",
                f + "|i|Action start 10:09:32: InstallInitialize.",
                f + "|i|Action start 10:12:03: CheckRuntime.",
                f + "|e|Action ended 10:12:04: CheckRuntime. Return value 3.",
                f + "|e|MSI (s) (A4:1C) [10:12:05:441]: Product: Contoso VPN 5.1 -- Installation failed.",
                f + "|e|MSI (s) (A4:1C) [10:12:05:441]: MainEngineThread is returning 1603");
            Story s = StoryOf(st, null);
            StoryFact m = StoryFind(s, "msi", "Contoso VPN 5.1");
            Check(m != null && m.Severity == FactSeverity.Problem && m.Text.Contains("exit code 1603 (fatal error during installation)") && m.Text.Contains("The action that failed was CheckRuntime"), "an MSI log names the product, the code and the failed action (" + StoryDump(s) + ")");
            Check(m != null && st.Msg[m.Entry].Contains("CheckRuntime. Return value 3"), "the MSI fact points at the failed action");

            st = StoryStore(
                f + "|i|MSI (s) (A4:1C) [10:12:05:441]: Product: Contoso VPN 5.1 -- Installation operation completed successfully.",
                f + "|i|MSI (s) (A4:1C) [10:12:05:441]: MainEngineThread is returning 0");
            s = StoryOf(st, null);
            Check(StoryFind(s, "msi", "installed") != null && s.Verdict == StoryVerdict.Healthy, "a successful MSI log is good news");
        }

        static void StoryTaskSequence()
        {
            string f = "smsts.log|cm|TSManager|";
            Store st = StoryStore(
                f + "08:00:00|i|Executing task sequence \"Contoso Standard Laptop 2026\" (package PS100020)",
                f + "08:01:00|i|Start executing the action \"Apply Windows Settings\" (2 of 9)",
                f + "08:03:00|i|Successfully completed the action \"Apply Windows Settings\" with the exit code 0",
                f + "08:03:10|i|Start executing the action \"Install Applications\" (6 of 9)",
                f + "08:12:00|e|Failed to run the action: Install Applications. Unspecified error (Error: 80004005; Source: Windows)",
                f + "08:12:01|e|The execution of the group (Install) has failed and the execution has been aborted. An action failed.");
            Story s = StoryOf(st, null);
            StoryFact t = StoryFind(s, "ts", "failed at step 'Install Applications'");
            Check(t != null && t.Severity == FactSeverity.Problem && t.Text.Contains("0x80004005 (unspecified error)") && t.Text.Contains("last step that worked was 'Apply Windows Settings' at 08:03") && t.Text.Contains("It ran for 12 min"), "a failed task sequence names the step, the code, the last good step and the time (" + (t == null ? StoryDump(s) : t.Text) + ")");
            Check(s.Headline == "The task sequence failed at step 'Install Applications'.", "the headline names the step (" + s.Headline + ")");
            Check(t != null && st.Msg[t.Entry].Contains("Failed to run the action"), "the fact points at the failing line");
            Check(s.Items.Count >= 2, "each step is an item");

            // A step that continues on error is a warning, and the task sequence finishes.
            st = StoryStore(
                f + "08:00:00|i|Executing task sequence \"Contoso Standard Laptop 2026\"",
                f + "08:01:00|i|Start executing the action \"Enable BitLocker\" (9 of 9)",
                f + "08:01:30|e|Failed to run the action: Enable BitLocker. The TPM protector could not be enabled (Error: 80284008; Source: Windows). Continuing because the step is set to continue on error.",
                f + "08:01:31|i|Continue on error is set. The task sequence goes on with the next step.",
                f + "08:02:00|i|Successfully completed the action \"Enable BitLocker\" with the exit code 0",
                f + "08:30:00|i|Task sequence completed 0x00000000");
            s = StoryOf(st, null);
            t = StoryFind(s, "ts", "went on");
            Check(t != null && t.Severity == FactSeverity.Warning && s.Verdict == StoryVerdict.Warnings, "a step that continues on error is a warning (" + StoryDump(s) + ")");
            Check(StoryFind(s, "good", "The task sequence finished in 30 min") != null, "a finished task sequence is good news (" + StoryDump(s) + ")");
            Check(t != null && t.Text.Contains("0x80284008"), "the code of the step is shown, and not explained when the tables do not know it (" + (t == null ? "" : t.Text) + ")");

            // A task sequence that ends with an error code and no step.
            st = StoryStore(
                f + "08:00:00|i|Executing task sequence \"Contoso Standard Laptop 2026\"",
                f + "08:01:00|i|Successfully completed the action \"Partition Disk 0\" with the exit code 0",
                f + "08:05:00|e|Task sequence execution failed with error code 80070002");
            s = StoryOf(st, null);
            t = StoryFind(s, "ts", "failed");
            Check(t != null && t.Text.Contains("0x80070002 (the system cannot find the file specified)") && s.Headline.StartsWith("The task sequence failed"), "a task sequence that fails as a whole says so (" + StoryDump(s) + ")");
        }

        static void StoryUpdates()
        {
            string f = "CBS.log|cbs|CBS|";
            Store st = StoryStore(
                f + "09:00:00|i|Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2).",
                f + "09:03:00|e|Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]",
                f + "09:03:01|e|Failed to process single phase execution. [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]",
                f + "09:03:02|i|Session: 30881245_1 finalized. Reboot required: no");
            Story s = StoryOf(st, null);
            StoryFact u = StoryFind(s, "update", "KB5099001 failed");
            Check(u != null && u.Severity == FactSeverity.Problem && u.Text.Contains("0x800F0922 (advanced installers or generic commands failed)") && u.Text.Contains("at 09:03"), "a failed Windows update names the KB and explains the code (" + (u == null ? StoryDump(s) : u.Text) + ")");
            Check(u != null && u.Why.Contains("EFI") || u != null && u.Why.Length > 20, "the fact says what to check");
            Check(StoryFind(s, "finding", "0x800f0922") == null, "the finding for the same lines is not told again (" + StoryDump(s) + ")");

            // The second try works, and a restart is needed.
            st = StoryStore(
                f + "09:00:00|i|Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2).",
                f + "09:03:00|e|Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]",
                f + "10:00:00|i|Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2), second attempt.",
                f + "10:05:00|i|Exec: The package KB5099001 is installed. Restart required to finish.",
                f + "10:05:01|i|Session: 30881311_1 finalized. Reboot required: yes");
            s = StoryOf(st, null);
            u = StoryFind(s, "update", "KB5099001 installed at 10:05 after it failed at 09:03");
            Check(u != null && u.Severity == FactSeverity.Warning, "an update that worked on the second try is a warning (" + StoryDump(s) + ")");
            StoryFact r = StoryFind(s, "update", "A restart is needed");
            Check(r != null && r.Text.Contains("KB5099001") && r.Severity == FactSeverity.Info, "a pending restart is said (" + StoryDump(s) + ")");

            // A restart that came after the request clears it.
            st = StoryStore(
                f + "10:05:00|i|Exec: The package KB5099001 is installed. Restart required to finish.",
                f + "10:05:01|i|Session: 30881311_1 finalized. Reboot required: yes",
                "System|evt|Kernel-General|10:30:00|i|The operating system started at system time 2026-12-05T09:30:00.000000000Z.");
            s = StoryOf(st, null);
            Check(StoryFind(s, "update", "A restart is needed") == null, "a restart after the request ends the pending restart (" + StoryDump(s) + ")");
        }

        static void StoryScripts()
        {
            string f = "AgentExecutor.log|cm|AgentExecutor|";
            string ime = "IntuneManagementExtension.log|cm|IntuneManagementExtension|";
            string pid = "1b6f9c0e-4a3d-4e51-8c7b-2d90f3a4b5c6";
            Store st = StoryStore(
                f + "09:10:00|i|Running script Set-BitLockerPolicy.ps1 as the system account, execution policy Bypass",
                f + "09:10:03|e|Script Set-BitLockerPolicy.ps1 finished with exit code 1 in 2.8 seconds",
                ime + "09:10:04|e|[PowerShell] User Id = 00000000-0000-0000-0000-000000000000, Policy id = " + pid + ", policy result = Failed (exit code 1)",
                f + "09:20:00|i|Script Map-NetworkDrives.ps1 finished with exit code 0 in 3.4 seconds");
            Story s = StoryOf(st, null);
            StoryFact sc = StoryFind(s, "script", "Set-BitLockerPolicy.ps1");
            Check(sc != null && sc.Severity == FactSeverity.Problem && sc.Text.Contains("failed at 09:10 with exit code 1 (the script's own code") && !sc.Text.Contains("Incorrect function"), "a failed script says its exit code is its own and does not invent a meaning (" + (sc == null ? StoryDump(s) : sc.Text) + ")");
            Check(StoryFind(s, "policy", null) == null, "the policy line for the same failure is not told twice");
            Check(StoryFind(s, "good", "1 script ran with exit code 0") != null, "a script that worked is good news");

            // A policy failure with no script line, named from Intune names.
            st = StoryStore(ime + "09:10:04|e|[PowerShell] User Id = 00000000-0000-0000-0000-000000000000, Policy id = " + pid + ", policy result = Failed (exit code 5)");
            s = StoryOf(st, delegate (string id) { return id == pid ? "Contoso disk cleanup" : null; });
            StoryFact p = StoryFind(s, "policy", "failed");
            Check(p != null && p.Text.Contains("exit code 5") && p.Text.Contains("09:10"), "a policy failure is named from the names LogVice knows (" + StoryDump(s) + ")");

            // MDM command failures.
            st = StoryStore(
                "DeviceManagement-Enterprise-Diagnostics-Provider|evt|MDM|09:00:00|e|MDM ConfigurationManager: Command failure status. Configuration Source ID: (abc), Enrollment Type: (MDMDeviceWithAAD), CSP Name: (BitLocker), Command Type: (Replace), Result: (Unknown Win32 Error code: 0x80070005), Target: (./Device/Vendor/MSFT/BitLocker/RequireDeviceEncryption)",
                "DeviceManagement-Enterprise-Diagnostics-Provider|evt|MDM|09:00:01|e|MDM ConfigurationManager: Command failure status. Configuration Source ID: (abc), Enrollment Type: (MDMDeviceWithAAD), CSP Name: (Defender), Command Type: (Replace), Result: (Not found), Target: (./Device/x)");
            s = StoryOf(st, null);
            p = StoryFind(s, "policy", "2 MDM commands failed");
            Check(p != null && p.Text.Contains("BitLocker") && p.Severity == FactSeverity.Warning, "MDM command failures are counted (" + StoryDump(s) + ")");
        }

        static void StoryClusters()
        {
            List<string> rows = new List<string>();
            for (int i = 0; i < 37; i++)
                rows.Add("DataTransferService.log|cm|DataTransferService|" + new TimeSpan(9, 2 + i, 0).ToString(@"hh\:mm\:ss") + "|e|Download of content Content_0a7e9c11.1 failed with error 0x80072EE7 on dp01.contoso.example");
            rows.Add("DataTransferService.log|cm|DataTransferService|09:50:00|i|Download of content Content_0a7e9c11.1 finished");
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            StoryFact c = StoryFind(s, "cluster", "0x80072EE7");
            Check(c != null && c.Text.Contains("(the server name or address could not be resolved)") && c.Text.Contains("37 times between 09:02 and 09:38, last in DataTransferService.log."), "a repeated error is one fact with its count, times and log (" + (c == null ? StoryDump(s) : c.Text) + ")");
            Check(c != null && c.Severity == FactSeverity.Problem, "37 times is a problem");

            // Twice is not a cluster. An unknown code is said to be unknown.
            st = StoryStore(
                "CAS.log|cm|ContentAccess|09:00:00|e|Failed with error 0x80072EE7",
                "CAS.log|cm|ContentAccess|09:00:10|e|Failed with error 0x80072EE7",
                "CAS.log|cm|ContentAccess|09:01:00|e|Request failed with 0x8FFF1234 for dp01",
                "CAS.log|cm|ContentAccess|09:01:10|e|Request failed with 0x8FFF1234 for dp01",
                "CAS.log|cm|ContentAccess|09:01:20|e|Request failed with 0x8FFF1234 for dp02");
            s = StoryOf(st, null);
            c = StoryFind(s, "cluster", "0x8FFF1234");
            Check(StoryFind(s, "cluster", "0x80072EE7") == null && c != null && c.Text.Contains("(unknown code, search it with Lookup) 3 times"), "two lines are not a cluster, and an unknown code is called unknown (" + StoryDump(s) + ")");
        }

        static void StoryFirstError()
        {
            string f = "Setup.log|cm|Setup|";
            Store st = StoryStore(
                f + "08:00:00|i|Starting setup",
                f + "08:00:01|i|Reading the configuration file",
                f + "08:00:02|i|Opening the database",
                f + "08:00:03|i|Checking the schema",
                "Other.log|cm|Other|08:00:03|i|A line from another component",
                f + "08:00:04|e|The schema check failed: table Inventory is missing",
                f + "08:00:05|e|Setup stopped");
            Story s = StoryOf(st, null);
            StoryFact x = StoryFind(s, "first", null);
            Check(x != null && x.Text.Contains("The first error was at 08:00 in Setup: The schema check failed: table Inventory is missing") && x.Text.Contains("2 error lines in all"), "the first error is named with its component (" + (x == null ? StoryDump(s) : x.Text) + ")");
            Check(x != null && x.Why == "Just before it, in Setup: Reading the configuration file | Opening the database | Checking the schema" && !x.Why.Contains("another component"), "the three lines before it come from the same component (" + (x == null ? "" : x.Why) + ")");
            Check(x != null && x.Severity == FactSeverity.Warning && s.Verdict == StoryVerdict.Warnings, "an error with no known cause makes the verdict Warnings");
        }

        static void StoryGapsAndHealth()
        {
            string f = "CcmExec.log|cm|CcmExec|";
            Store st = StoryStore(
                f + "09:00:00|i|Heartbeat",
                f + "09:05:00|i|Heartbeat",
                f + "09:45:00|i|Service started: CcmExec is starting",
                "CcmMessaging.log|cm|CcmMessaging|09:46:00|e|Failed to send the message to the management point (0x80072EE7)",
                "CcmMessaging.log|cm|CcmMessaging|09:47:00|e|Post to http://mp01.contoso.example/ccm_system/request failed with 0x80072EE7",
                "CcmMessaging.log|cm|CcmMessaging|09:48:00|e|Failed to send the message to the management point (0x80072EE7)");
            Story s = StoryOf(st, null);
            StoryFact g = StoryFind(s, "gap", null);
            Check(g != null && g.Text.StartsWith("Nothing was logged between 09:05 and 09:45 (40 min)"), "a gap of more than 10 minutes is said (" + (g == null ? StoryDump(s) : g.Text) + ")");
            StoryFact mp = StoryFind(s, "health", "management point");
            Check(mp != null && mp.Text.Contains("3 times") && mp.Text.Contains("0x80072EE7 (the server name or address could not be resolved)"), "trouble with the management point is counted (" + StoryDump(s) + ")");
            Check(StoryFind(s, "restart", "CcmExec") != null, "a start of the client service is noted");
            st = StoryStore(
                "System|evt|Kernel-Power|09:00:00|e|The system has rebooted without cleanly shutting down first. This error could be caused if the system stopped responding, crashed, or lost power unexpectedly.",
                "System|evt|Kernel-General|09:02:00|i|The operating system started at system time 2026-12-05T08:01:00.000000000Z.");
            s = StoryOf(st, null);
            Check(StoryFind(s, "restart", "without a clean shutdown") != null && StoryFind(s, "restart", "The device started") != null, "restarts from the event log are noted (" + StoryDump(s) + ")");
        }

        static void StoryFindingsAndRanking()
        {
            string f = "AppEnforce.log|cm|AppEnforce|";
            string c = "CAS.log|cm|ContentAccess|";
            Store st = StoryStore(
                c + "09:00:00|i|Download started for content Content_0a7e9c11.1",
                c + "09:00:03|w|Download of content Content_0a7e9c11.1 from http://dp01.contoso.example/x failed with error 0x80190194",
                f + "09:01:00|e|Script error: Access is denied. (Exception from HRESULT: 0x80070005 (E_ACCESSDENIED))");
            Story s = StoryOf(st, null);
            StoryFact a = StoryFind(s, "finding", "Access denied");
            StoryFact d = StoryFind(s, "finding", "Content download failed");
            Check(a != null && d != null && a.Severity == FactSeverity.Warning && a.Text.Contains("Windows refused") && a.Why.StartsWith("Find out which account") && a.Entry >= 0, "a finding that no extractor covers becomes a fact with its meaning (" + StoryDump(s) + ")");
            Check(s.Verdict == StoryVerdict.Warnings, "warnings make the verdict Warnings");

            // Ranking: problems, then warnings, then information, then good news. At most 8 facts, and "more" counts the rest.
            List<string> rows = new List<string>();
            for (int k = 0; k < 12; k++)
            {
                string app = "App DT \"Contoso App " + k + "\" ApplicationDeliveryType - x/DeploymentType_" + k + ", Revision - 1";
                int mm = k * 3;
                rows.Add(Enf("09:" + mm.ToString("00") + ":00", "+++ Starting Install enforcement for " + app, "i"));
                rows.Add(Enf("09:" + mm.ToString("00") + ":05", "    Process " + (100 + k) + " terminated with exitcode: " + (k % 3 == 0 ? 0 : 1603), "i"));
                rows.Add(Enf("09:" + mm.ToString("00") + ":06", "++++++ App enforcement completed (5 seconds) for App DT \"Contoso App " + k + "\" [x], Revision: 1 ++++++", "i"));
            }
            s = StoryOf(StoryStore(rows.ToArray()), null);
            bool ordered = true;
            for (int k = 1; k < s.Facts.Count; k++) if (s.Facts[k].Severity > s.Facts[k - 1].Severity) ordered = false;
            Check(s.Facts.Count == StoryEngine.MaxFacts && s.More > 0 && ordered, "at most 8 facts, in order of severity, and the rest are counted (" + s.Facts.Count + ", more " + s.More + ")");
            Check(s.Facts[0].Severity == FactSeverity.Problem && s.Facts[0].Time >= s.Facts[1].Time, "problems come first, the newest first (" + StoryDump(s).Substring(0, 160) + ")");
            Check(s.Headline.EndsWith("failed to install. 7 other problems."), "the headline is the top problem and counts the others (" + s.Headline + ")");
        }

        static void StoryEmptyAndHealthy()
        {
            Store st = new Store();
            st.BuildOrder();
            Story s = StoryEngine.Build(st, 0, FindingsResult.None, null, null);
            Check(s.Verdict == StoryVerdict.Unknown && s.Facts.Count == 0 && s.Headline.Contains("nothing to read"), "no rows is Unknown");

            st = StoryStore(
                "AppDiscovery.log|cm|AppDiscovery|09:00:00|i|Entering ExecQueryAsync for x",
                "AppDiscovery.log|cm|AppDiscovery|10:42:00|i|Evaluation finished.");
            s = StoryOf(st, null);
            Check(s.Verdict == StoryVerdict.Healthy && s.Headline == "No problems found in 1 log (09:00\u201310:42).", "a log without problems says so with its time range (" + s.Headline + ")");

            st = StoryStore(
                "notes.txt|plain||09:00:00|i|hello",
                "notes.txt|plain||09:00:01|i|world");
            s = StoryOf(st, null);
            Check(s.Verdict == StoryVerdict.Unknown && s.Headline.Contains("no rules for this kind of log"), "a plain text log that no rule reads is Unknown, not Healthy (" + s.Headline + ")");

            // A log that spans days shows dates.
            st = new Store();
            LogSource src = new LogSource("AppDiscovery.log", 0);
            src.Format = "cm";
            st.Sources.Add(src);
            st.Add(src, "x", new DateTime(2026, 12, 4, 23, 0, 0).Ticks, 0, 1, st.CompId("AppDiscovery"), 1, -1);
            st.Add(src, "y", new DateTime(2026, 12, 5, 1, 0, 0).Ticks, 0, 1, st.CompId("AppDiscovery"), 1, -1);
            st.BuildOrder();
            s = StoryOf(st, null);
            Check(s.Headline == "No problems found in 1 log (4 Dec 23:00\u20135 Dec 01:00).", "rows on two days show the dates (" + s.Headline + ")");

            // The cancel flag stops the work.
            Check(StoryEngine.Build(st, st.Count, null, null, delegate { return true; }) == null, "a cancelled build gives nothing");
        }

        static void StoryTextOut()
        {
            string f = "AppEnforce.log|cm|AppEnforce|";
            string a = "App DT \"Contoso VPN 5.1\" ApplicationDeliveryType - x/DeploymentType_5, Revision - 3";
            Store st = StoryStore(
                f + "10:09:00|i|+++ Starting Install enforcement for " + a,
                f + "10:12:10|i|    Process 6944 terminated with exitcode: 1603",
                f + "10:12:12|e|++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [x], Revision: 3 ++++++");
            Story s = StoryOf(st, null);
            string text = s.ToText();
            Check(text.StartsWith("Contoso VPN 5.1 failed to install.\r\n- 10:12  Contoso VPN 5.1 failed to install.\r\n    1 attempt, at 10:12") && text.Contains("    LogVice can't tell the cause") && text.Contains("    Check: Add /l*v"), "the story as text has the headline, the problems with their times, the honest line about the cause and what to check (" + text.Replace("\r\n", " / ") + ")");
            string ticket = s.ForTicket();
            Check(ticket.StartsWith("What happened\r\nContoso VPN 5.1 failed to install.") && Story.None.ForTicket() == "" && Story.None.ToHtml() == "", "the ticket block has a title, and an empty story gives nothing");
            string html = s.ToHtml();
            Check(html.StartsWith("<h2>What happened</h2>") && html.Contains("<b>Contoso VPN 5.1 failed to install.</b>") && html.Contains("<li><b>10:12</b> Contoso VPN 5.1 failed to install."), "the HTML has a heading, the headline and the problems");
            Story esc = new Story();
            esc.Verdict = StoryVerdict.Problems;
            esc.Headline = "A <b>&</b>";
            Check(esc.ToHtml().Contains("A &lt;b&gt;&amp;&lt;/b&gt;"), "the HTML escapes the text");
            Check(StoryText.Command("\"C:\\Windows\\system32\\msiexec.exe\" /i \"C:\\Windows\\ccmcache\\1\\Contoso VPN.msi\" /qn /l*v \"C:\\Windows\\Temp\\x.log\"") == "msiexec.exe /i Contoso VPN.msi /qn /l*v x.log", "a command line loses its folders (" + StoryText.Command("\"C:\\Windows\\system32\\msiexec.exe\" /i \"C:\\Windows\\ccmcache\\1\\Contoso VPN.msi\" /qn /l*v \"C:\\Windows\\Temp\\x.log\"") + ")");
            Check(StoryText.Command("msiexec /i x.msi") == "msiexec /i x.msi" && StoryText.Command(new string('a', 200)).Length == 70, "a command line is cut at 70 characters");
        }

        static void StoryCodes()
        {
            Check(StoryText.ExitMeaning(1603) == "fatal error during installation" && StoryText.ExitMeaning(1618) == "another installation is already in progress" && StoryText.ExitMeaning(3010) == "success, a restart is required to complete the install", "installer codes come from the tables (1603, 1618, 3010)");
            Check(StoryText.ExitMeaning(1619) != null && StoryText.ExitMeaning(1620) != null && StoryText.ExitMeaning(1638) != null && StoryText.ExitMeaning(1641) != null && StoryText.ExitMeaning(0) == "success", "1619, 1620, 1638, 1641 and 0 are known");
            Check(StoryText.ExitMeaning(31337) == null && StoryText.ExitMeaning(-12345) == null, "a code that is in no table has no meaning");
            string[] hr = { "80070002", "80070005", "80072EE2", "80072EE7", "80072EFD", "800705B4", "87D1041C", "87D00324", "87D00607" };
            bool all = true;
            string why = "";
            foreach (string h in hr)
            {
                uint u = uint.Parse(h, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                if (StoryText.CodeMeaning(u) == null) { all = false; why += h + " "; }
            }
            Check(all, "the common HRESULTs are explained " + why);
            Check(StoryText.CodeMeaning(0x80072EE7) == "the server name or address could not be resolved" && StoryText.CodeMeaning(0x80070002) == "the system cannot find the file specified" && StoryText.CodeMeaning(0x800705B4) == "the timeout period expired", "the phrases read well (" + StoryText.CodeMeaning(0x80072EE7) + ")");
            Check(StoryText.CodeMeaning(0x8FFF1234) == null && StoryText.HresultText(0x8FFF1234) == "0x8FFF1234 (unknown code, search it with Lookup)", "an unknown HRESULT is called unknown");
            Check(StoryText.CodeMeaning(0x80240034) != null && StoryText.CodeMeaning(0x80073712) != null && StoryText.ExitMeaning(1707) != null, "the added Windows Update and MSI codes are known");
            long c;
            Check(StoryScan.Exit("    Process 6944 terminated with exitcode: 1603", out c) && c == 1603 && StoryScan.Exit("exit code (-1)", out c) && c == -1 && StoryScan.Exit("Process exited with code 0. This code means success.", out c) && c == 0 && !StoryScan.Exit("exit code of the script", out c), "exit codes are read in the shapes the logs use");
            uint h2;
            Check(StoryScan.Hresult("failed with error 0x80072EE7 on dp", out h2) && h2 == 0x80072EE7 && !StoryScan.Hresult("value 0x00000000 ok", out h2) && !StoryScan.Hresult("value 0x7FFFFFFF", out h2) && !StoryScan.Hresult("value 0x80072EE7AA", out h2), "an HRESULT must be 8 hex digits with the top bit set");
            int at;
            Check(StoryScan.Guid("Processing app E1BDAB12-2e72-4351-bf06-908c6a2b7d11 (Fabrikam)", out at) == "e1bdab12-2e72-4351-bf06-908c6a2b7d11" && at == 15 && StoryScan.Paren("x (Fabrikam PDF) y", 1) == "Fabrikam PDF" && StoryScan.Kb("Package KB5099001 ok") == "KB5099001" && StoryScan.Kb("KB12 and xKB5099001") == null, "ids, names in parentheses and KB numbers are read");
        }

        static void StoryPerformance()
        {
            // 200,000 rows in 4 logs, with a few installs, errors and a repeated code, as a big merged set looks.
            Store st = new Store();
            string[] names = { "AppEnforce.log", "IntuneManagementExtension.log", "CAS.log", "CBS.log" };
            string[] fmts = { "cm", "cm", "cm", "cbs" };
            string[] comps = { "AppEnforce", "IntuneManagementExtension", "ContentAccess", "CBS" };
            LogSource[] src = new LogSource[4];
            int[] comp = new int[4];
            for (int s = 0; s < 4; s++)
            {
                src[s] = new LogSource(names[s], s);
                src[s].Format = fmts[s];
                st.Sources.Add(src[s]);
                comp[s] = st.CompId(comps[s]);
            }
            long t0 = new DateTime(2026, 12, 5, 6, 0, 0).Ticks;
            int n = 200000;
            string app = "App DT \"Contoso App {0}\" ApplicationDeliveryType - x/DeploymentType_{0}, Revision - 1";
            for (int i = 0; i < n; i++)
            {
                int s = i % 4;
                src[s].CurLine++;
                string m;
                byte sev = 1;
                int k = i / 4;
                switch (s)
                {
                    case 0:
                        if (k % 2500 == 0) m = "+++ Starting Install enforcement for " + string.Format(CultureInfo.InvariantCulture, app, k);
                        else if (k % 2500 == 5) { m = "    Process 17 terminated with exitcode: " + (k % 5000 == 5 ? 1603 : 0); }
                        else if (k % 2500 == 8) m = "++++++ App enforcement completed (9 seconds) for App DT \"Contoso App " + (k / 2500 * 2500) + "\" [x], Revision: 1 ++++++";
                        else m = "Entering ExecQueryAsync for ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_" + k + ".3";
                        break;
                    case 1:
                        m = k % 3000 == 7 ? "[Win32App] Policy could not be downloaded in 30 seconds (0x80072EE7)" : "[StatusService] Heartbeat to the Intune service succeeded (" + (k % 90) + " ms)";
                        if (k % 3000 == 7) sev = 2;
                        break;
                    case 2:
                        m = k % 900 == 3 ? "Download of content Content_" + k + ".1 failed with error 0x80072EE7" : "Content location refresh for Content_" + k + ".1 returned 2 distribution points";
                        if (k % 900 == 3) sev = 3;
                        break;
                    default:
                        m = k % 10000 == 9 ? "Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]" : "Exec: Staging component " + k + " of 220 for KB5099001";
                        if (k % 10000 == 9) sev = 3;
                        break;
                }
                st.Add(src[s], m, t0 + (long)i * 100 * TimeSpan.TicksPerMillisecond, 0, sev, comp[s], 7, -1);
            }
            st.BuildOrder();
            FindingsResult fr = FindingScanner.Scan(st);
            long best = long.MaxValue;
            Story story = null;
            for (int run = 0; run < 3; run++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                story = StoryEngine.Build(st, st.Count, fr, null, null);
                sw.Stop();
                best = Math.Min(best, sw.ElapsedMilliseconds);
            }
            Check(story != null && story.Facts.Count > 0 && story.Verdict == StoryVerdict.Problems, "the story of 200,000 rows has facts (" + (story == null ? "none" : StoryDump(story).Substring(0, Math.Min(200, StoryDump(story).Length))) + ")");
            Check(best < 300, "the story of 200,000 rows takes " + best + " ms, under 300 ms");
        }

        static void ExplainTests()
        {
            string id1 = "e1bdab12-2e72-4351-bf06-908c6a2b7d11";
            string app = "App DT \"Contoso VPN 5.1\" ApplicationDeliveryType - x/DeploymentType_5, Revision - 3";
            Store st = StoryStore(
                Enf("10:09:00", "+++ Starting Install enforcement for " + app, "i"),
                Enf("10:09:01", "    Prepared command line: \"C:\\Windows\\system32\\msiexec.exe\" /i \"ContosoVpn51.msi\" /qn /norestart", "i"),
                Enf("10:12:10", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("10:12:11", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("10:12:12", "++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [x], Revision: 3 ++++++", "e"),
                "Widget.log|cm|Widget|10:20:00|i|Cache check: 6 content items in cache",
                "CAS.log|cm|ContentAccess|10:20:05|e|Request for " + id1 + " failed with 0x8FFF1234");
            FindingsResult fr = FindingScanner.Scan(st);
            Story s = StoryEngine.Build(st, st.Count, fr, null, null);
            Func<string, string> names = delegate (string id) { return id == id1 ? "Fabrikam PDF Reader 11" : null; };

            Explanation x = Explainer.For(st, 2, s, fr, names);
            Check(x.Origin == "AppEnforce (it installs and removes apps for ConfigMgr) wrote this line as information in AppEnforce.log.", "the origin says who wrote the line (" + x.Origin + ")");
            Check(x.Codes.Count == 1 && x.Codes[0] == "exit code 1603 (fatal error during installation)" && x.CodeValues[0] == 1603, "the exit code in the line is explained once (" + string.Join("; ", x.Codes.ToArray()) + ")");
            Check(x.Means.Count > 0 && x.Means[0].Contains("The install process has ended"), "the line is explained in words (" + string.Join(" ", x.Means.ToArray()) + ")");
            Check(x.Belongs.StartsWith("This line belongs to the install of Contoso VPN 5.1, from 10:09 to 10:12."), "the line belongs to the install (" + x.Belongs + ")");
            Check(x.Next.StartsWith("What happened next: it failed with exit code 1603") && x.NextEntry == 2 || x.Next == "This is the line that says how it ended." , "the line says what came next (" + x.Next + ")");
            Check(x.Specific, "the explanation is specific");

            Explanation first = Explainer.For(st, 0, s, fr, names);
            Check(first.Next.StartsWith("What happened next: it failed with exit code 1603") && first.NextEntry == 2 && first.Means[0].Contains("starts to install"), "the first line points at the outcome line (" + first.Next + ")");
            Explanation un = Explainer.For(st, 3, s, fr, names);
            Check(un.Means[0].Contains("no return code entry") && un.Check.Count > 0 && un.Check[0].Contains("/l*v"), "an unmatched code says what to check, from the rules (" + string.Join(" | ", un.Check.ToArray()) + ")");

            // A line that is not part of anything, with an unknown code and a named ID.
            Explanation u2 = Explainer.For(st, 6, s, fr, names);
            Check(u2.Names.Count == 1 && u2.Names[0] == "e1bdab12\u2026 is Fabrikam PDF Reader 11", "an ID with a known name is named (" + string.Join(";", u2.Names.ToArray()) + ")");
            Check(u2.Codes.Count == 1 && u2.Codes[0] == "0x8FFF1234 (unknown code, search it with Lookup)" && u2.Check.Count == 1 && u2.Check[0].Contains("0x8FFF1234") && u2.Check[0].Contains("no meaning"), "an unknown code is said to be unknown (" + string.Join(";", u2.Codes.ToArray()) + ")");
            Check(u2.Belongs.Length == 0, "a line outside every item belongs to nothing");

            // A line that LogVice knows nothing about.
            Explanation n = Explainer.For(st, 5, s, fr, names);
            Check(!n.Specific && n.Means.Count == 1 && n.Means[0].StartsWith("LogVice has nothing specific to say about this line") && n.Codes.Count == 0, "a line with nothing known says so (" + string.Join(" ", n.Means.ToArray()) + ")");
            Check(n.Origin.StartsWith("Widget wrote this line as information in Widget.log") && !n.Origin.Contains("(it "), "a component with no known role is not described (" + n.Origin + ")");
            string text = x.ToText();
            Check(text.Contains("Codes\r\n- exit code 1603") && text.Contains("This line belongs to"), "the explanation can be copied as text");
            Check(Explainer.For(st, -1, s, fr, names).Origin == "" && Explainer.For(st, 99, s, fr, names).Origin == "", "a row that does not exist gives an empty explanation");
        }

        // Cases from the review: what must not be called a failure, the extension's own words, and the code tables.
        static void StoryReviewTests()
        {
            string a = "App DT \"Northwind Notes 2.1\" ApplicationDeliveryType - x/DeploymentType_7, Revision - 2";

            // 3010 and then not detected: the app is only there after the restart. Not a failure.
            Store st = StoryStore(
                Enf("09:00:00", "+++ Starting Install enforcement for " + a, "i"),
                Enf("09:00:20", "    Process 410 terminated with exitcode: 3010", "i"),
                Enf("09:00:20", "    Matched exit code 3010 to a SoftReboot entry in exit codes table.", "i"),
                Enf("09:00:21", "+++ Application not discovered. [AppDT Id: x, Revision: 2]", "i"),
                Enf("09:00:22", "++++++ App enforcement completed (22 seconds) for App DT \"Northwind Notes 2.1\" [x], Revision: 2 ++++++", "i"));
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "app", "Northwind Notes 2.1");
            Check(f != null && f.Severity == FactSeverity.Info && f.Text.Contains("restart is needed") && s.Verdict != StoryVerdict.Problems, "3010 and then not detected waits for the restart and is no failure (" + StoryDump(s) + ")");

            // An uninstall: not detected afterwards is the goal; still detected is the problem.
            st = StoryStore(
                Enf("09:00:00", "+++ Starting Uninstall enforcement for " + a, "i"),
                Enf("09:00:20", "    Process 410 terminated with exitcode: 0", "i"),
                Enf("09:00:20", "    Matched exit code 0 to a Success entry in exit codes table.", "i"),
                Enf("09:00:21", "+++ Application not discovered. [AppDT Id: x, Revision: 2]", "i"),
                Enf("09:00:22", "++++++ App enforcement completed (22 seconds) for App DT \"Northwind Notes 2.1\" [x], Revision: 2 ++++++", "i"));
            s = StoryOf(st, null);
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "good", "Northwind Notes 2.1 was removed") != null, "an uninstall that leaves the app undetected is good news (" + StoryDump(s) + ")");
            st = StoryStore(
                Enf("09:00:00", "+++ Starting Uninstall enforcement for " + a, "i"),
                Enf("09:00:20", "    Process 410 terminated with exitcode: 0", "i"),
                Enf("09:00:20", "    Matched exit code 0 to a Success entry in exit codes table.", "i"),
                Enf("09:00:21", "+++ Discovered application [AppDT Id: x, Revision: 2]", "i"),
                Enf("09:00:22", "++++++ App enforcement completed (22 seconds) for App DT \"Northwind Notes 2.1\" [x], Revision: 2 ++++++", "i"));
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Northwind Notes 2.1");
            Check(f != null && f.Severity == FactSeverity.Problem && f.Text.Contains("the removal ended with exit code 0 (success), but the app was still detected afterwards"), "an uninstall after which the app is still detected is a problem (" + StoryDump(s) + ")");

            // The last of three attempts failed: the fact says when it was first tried.
            st = StoryStore(
                Enf("08:44:30", "+++ Starting Install enforcement for " + a, "i"),
                Enf("08:44:53", "    Process 1 terminated with exitcode: 1603", "i"),
                Enf("08:44:53", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("09:45:40", "+++ Starting Install enforcement for " + a, "i"),
                Enf("09:46:04", "    Process 2 terminated with exitcode: 1603", "i"),
                Enf("09:46:04", "    Unmatched exit code (1603) is considered an execution failure.", "e"));
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Northwind Notes 2.1");
            Check(f != null && f.Text.Contains("failed at 09:46") && f.Text.Contains("This was the last of 2 attempts; the first was at 08:44."), "a failure after retries is the last attempt, and the first one is named (" + (f == null ? StoryDump(s) : f.Text) + ")");

            // The extension's own words: processing targeted app, lpExitCode, detection state.
            string id = "5a1c7e20-3b4d-4f6a-9e8b-0c1d2e3f4a5b";
            string w = "AppWorkload.log|cm|AppWorkload|";
            st = StoryStore(
                w + "10:00:00|i|[Win32App][ExecManager] ExecManager: processing targeted app (name='Contoso Notes 3', id='" + id + "') with intent=3 for user session 0",
                w + "10:00:01|i|[Win32App][DetectionActionHandler] Detection for policy with id: " + id + " resulted in action status: Success and detection state: NotDetected.",
                w + "10:00:20|i|[Win32App][Win32AppExecutionExecutor] lpExitCode 1603",
                w + "10:00:21|e|[Win32App][ExecutionManager] Admin did NOT set mapping for lpExitCode: 1603 of app: " + id);
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Contoso Notes 3");
            Check(f != null && f.Severity == FactSeverity.Problem && f.Text.Contains("exit code 1603 (fatal error during installation)"), "the extension's own lines give the name and the exit code (" + StoryDump(s) + ")");
            Check(f == null || !f.Text.Contains("not detected"), "a detection before the install is not counted as not detected after it");

            // A later check finds the app without installing it: the failure is not where it stands now.
            st = StoryStore(
                w + "10:00:00|i|[Win32App][ExecManager] ExecManager: processing targeted app (name='Contoso Notes 3', id='" + id + "') with intent=3 for user session 0",
                w + "10:00:20|i|[Win32App][Win32AppExecutionExecutor] lpExitCode 1603",
                w + "11:00:00|i|[Win32App][ExecManager] ExecManager: processing targeted app (name='Contoso Notes 3', id='" + id + "') with intent=3 for user session 0",
                w + "11:00:01|i|[Win32App][DetectionActionHandler] Detection for policy with id: " + id + " resulted in action status: Success and detection state: Detected.");
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Contoso Notes 3");
            Check(f != null && f.Severity == FactSeverity.Warning && f.Text.Contains("A later check at 11:00 found the app installed") && !s.Headline.Contains("failed"), "an app found installed later is a warning, not a failed app (" + StoryDump(s) + ")");
            // Found installed with no failure before: no story at all.
            st = StoryStore(
                w + "11:00:00|i|[Win32App][ExecManager] ExecManager: processing targeted app (name='Contoso Notes 3', id='" + id + "') with intent=3 for user session 0",
                w + "11:00:01|i|[Win32App][DetectionActionHandler] Detection for policy with id: " + id + " resulted in action status: Success and detection state: Detected.");
            s = StoryOf(st, null);
            Check(StoryFind(s, "app", null) == null && StoryFind(s, "good", "Contoso Notes 3") == null, "an app that was already there is not told as installed (" + StoryDump(s) + ")");

            // Intune reports a failure while the installer said 0: both are said, and 0 is not called the cause.
            string f2 = "AppWorkload.log|cm|AppWorkload|";
            st = StoryStore(
                f2 + "12:00:00|i|[Win32App][V3Processor] Processing app " + id + " (Contoso Notes 3), intent Required",
                f2 + "12:00:20|i|[Win32App][Installer] Process exited with code 0. This code means success.",
                f2 + "12:00:21|e|[Win32App][ReportingManager] Reporting app " + id + " as Failed, error 0x80070005");
            s = StoryOf(st, null);
            f = StoryFind(s, "app", "Contoso Notes 3");
            Check(f != null && f.Text.Contains("with 0x80070005 (access is denied), although the installer ended with exit code 0 (success)") && s.Top != null && s.Top.Meta.Contains("0x80070005") && s.Top.HasCode && s.Top.Code == 0x80070005, "a failure reported after exit code 0 names the reported code (" + StoryDump(s) + ")");

            // Warnings that repeat are a warning, however often.
            List<string> rows = new List<string>();
            for (int k = 0; k < 25; k++) rows.Add("CAS.log|cm|ContentAccess|09:" + (10 + k).ToString("00") + ":00|w|Retrying the request, it failed with 0x80072EE2");
            s = StoryOf(StoryStore(rows.ToArray()), null);
            f = StoryFind(s, "cluster", "0x80072EE2");
            Check(f != null && f.Severity == FactSeverity.Warning && s.Verdict == StoryVerdict.Warnings, "a repeated warning is not made a problem (" + StoryDump(s) + ")");

            // Servicing writes codes in normal work; a line long after the KB is not the KB's.
            string c = "CBS.log|cbs|CBS|";
            st = StoryStore(
                c + "09:00:00|i|Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2).",
                c + "09:00:01|i|Failed to internally open package KB5099001. [HRESULT = 0x800f0805 - CBS_E_INVALID_PACKAGE]",
                c + "09:20:00|e|Failed to get the session state [HRESULT = 0x80070005 - E_ACCESSDENIED]");
            s = StoryOf(st, null);
            Check(StoryFind(s, "update", "failed") == null, "normal servicing codes and later errors are not a failed KB (" + StoryDump(s) + ")");

            // A detection script that answers 1 has found something: it did not fail.
            s = StoryOf(StoryStore("HealthScripts.log|cm|HealthScripts|09:00:00|i|Script Detect-ContosoAgent.ps1 finished with exit code 1 in 0.4 seconds"), null);
            Check(StoryFind(s, "script", null) == null, "a detection script that exits with 1 is not a failed script (" + StoryDump(s) + ")");

            // A policy whose name holds the word app keeps its name.
            string pid = "1b6f9c0e-4a3d-4e51-8c7b-2d90f3a4b5c6";
            s = StoryOf(StoryStore("IntuneManagementExtension.log|cm|IntuneManagementExtension|09:10:04|e|[PowerShell] User Id = 00000000-0000-0000-0000-000000000000, Policy id = " + pid + ", policy result = Failed (exit code 5)"),
                delegate (string x) { return x == pid ? "Set app defaults" : null; });
            Check(StoryFind(s, "policy", "Set app defaults failed") != null, "a policy name is not changed (" + StoryDump(s) + ")");

            // An MSI removal is called a removal.
            s = StoryOf(StoryStore("ContosoVpn51-remove.log|plain|||i|MSI (s) (A4:1C) [10:12:05:441]: Product: Contoso VPN 5.1 -- Removal completed successfully."), null);
            Check(StoryFind(s, "msi", "Contoso VPN 5.1 was removed") != null, "an MSI removal says removed (" + StoryDump(s) + ")");

            // Codes: success codes are never failures, and a code means only what it means.
            Check(StoryText.ExitText(0) == "exit code 0 (success)" && StoryText.ExitMeaning(1707) == "success" && StoryText.ExitMeaning(1641).StartsWith("success") && StoryText.ExitMeaning(3010).StartsWith("success"), "0, 1707, 1641 and 3010 are success codes");
            Check(Codes.TableText(0x800706AB).Contains("network address is invalid"), "0x800706AB is the Win32 error 1707, not an installer success (" + Codes.TableText(0x800706AB) + ")");
            Check(StoryText.ExitMeaning(2250) == null, "2250 from an installer is not given the Office meaning");
            Check(StoryText.CodeMeaning(0x80070643) == "fatal error during installation", "0x80070643 is 1603 as an HRESULT (" + StoryText.CodeMeaning(0x80070643) + ")");
            Check(StoryText.CodeMeaning(0x80070652) == "another installation is already in progress", "0x80070652 is 1618 as an HRESULT (" + StoryText.CodeMeaning(0x80070652) + ")");

            // Explain: a line of another log in the middle of an install does not belong to it, and times in the same minute have seconds.
            st = StoryStore(
                Enf("10:09:01", "+++ Starting Install enforcement for " + a, "i"),
                "Other.log|cm|Other|10:09:10|i|Something else happened",
                Enf("10:09:31", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("10:09:31", "    Unmatched exit code (1603) is considered an execution failure.", "e"));
            s = StoryEngine.Build(st, st.Count, FindingsResult.None, null, null);
            Explanation x0 = Explainer.For(st, 0, s, null, null);
            Explanation x1 = Explainer.For(st, 1, s, null, null);
            Check(x0.Belongs == "This line belongs to the install of Northwind Notes 2.1, from 10:09:01 to 10:09:31.", "a span in one minute shows seconds (" + x0.Belongs + ")");
            Check(x1.Belongs.Length == 0, "a line of another log does not belong to the install (" + x1.Belongs + ")");
            Check(StoryText.Span(StoryDay.AddHours(8).AddMinutes(44).AddSeconds(30).Ticks, StoryDay.AddHours(8).AddMinutes(44).AddSeconds(30).Ticks, false) == "at 08:44:30", "one moment is said with seconds");

            // Not detected: "what happened next" reads as a sentence.
            st = StoryStore(
                Enf("11:00:00", "+++ Starting Install enforcement for " + a, "i"),
                Enf("11:00:30", "    Process 311 terminated with exitcode: 0", "i"),
                Enf("11:00:32", "+++ Application not discovered after installation. Detection rule not satisfied. [AppDT Id: x, Revision: 3]", "e"));
            s = StoryEngine.Build(st, st.Count, FindingsResult.None, null, null);
            Explanation xn = Explainer.For(st, 0, s, null, null);
            Check(xn.Next == "What happened next: it ended with exit code 0 (success), but the app was not detected afterwards.", "the next step reads as a sentence (" + xn.Next + ")");

            Story u = StoryEngine.Unreadable();
            Check(u.Verdict == StoryVerdict.Unknown && u.Headline.Length > 0 && u.Facts.Count == 0, "a story that could not be made says so and claims nothing");
        }
    }
}
