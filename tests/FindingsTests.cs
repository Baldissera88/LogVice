namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // Findings: known problems found in the rows of the logs.
    static partial class Program
    {
        // One line per rule: id, log file name, log format, component, a line that must match and a line that must not.
        static readonly string[][] FindingSamples =
        {
            new string[] { "msi-1603", "AppEnforce.log", "cm", "AppEnforce", "    Process 6944 terminated with exitcode: 1603", "    Process 6944 terminated with exitcode: 1602" },
            new string[] { "msi-1618", "AppEnforce.log", "cm", "AppEnforce", "    Process 311 terminated with exitcode: 1618", "    Process 311 terminated with exitcode: 1603" },
            new string[] { "exit-reboot", "AppEnforce.log", "cm", "AppEnforce", "    Process 12 terminated with exitcode: 3010", "    Process 12 terminated with exitcode: 0" },
            new string[] { "exit-unmatched", "AppEnforce.log", "cm", "AppEnforce", "    Unmatched exit code (5) is considered an execution failure.", "    Unmatched exit code (1603) is considered an execution failure." },
            new string[] { "detect-after-install", "AppEnforce.log", "cm", "AppEnforce", "    Process 12 terminated with exitcode: 0", "    Process 12 terminated with exitcode: 1603" },
            new string[] { "content-download", "CAS.log", "cm", "ContentAccess", "Download of content Content_0a7e9c11.1 from http://dp01.contoso.example/x failed with error 0x80072EE7", "Download started for content Content_0a7e9c11.1" },
            new string[] { "no-dp", "LocationServices.log", "cm", "LocationServices", "Failed to find any distribution points for content Content_0a7e9c11.1", "Content location refresh for Content_0a7e9c11.1 returned 2 distribution points" },
            new string[] { "access-denied", "Setup.log", "cm", "Setup", "Script error: Access is denied. (Exception from HRESULT: 0x80070005 (E_ACCESSDENIED))", "Access to the share was granted for CONTOSO-LT0417" },
            new string[] { "disk-full", "AppEnforce.log", "cm", "AppEnforce", "Error 0x80070070: There is not enough space on the disk.", "Cache check: 6 content items in cache, 12.4 GB free of 16 GB" },
            new string[] { "ime-timeout", "AppWorkload.log", "cm", "AppWorkload", "[Win32App] The install of app e2f3a4b5 timed out after 60 minutes.", "[Win32App] The install of app e2f3a4b5 finished in 12 seconds." },
            new string[] { "ime-detect", "AppWorkload.log", "cm", "AppWorkload", "[Win32App][Detection] Detection after install failed. The app was not detected. Error 0x87D1041C", "[Win32App][Detection] The detection rule found the app before the install." },
            new string[] { "ime-download", "AppWorkload.log", "cm", "AppWorkload", "[Win32App][DownloadManager] Delivery Optimization download timed out (0x80D02002).", "[Win32App][DownloadManager] Download of app e2f3a4b5 completed in 12 seconds." },
            new string[] { "script-failed", "AgentExecutor.log", "cm", "AgentExecutor", "Script Set-BitLockerPolicy.ps1 finished with exit code 1 in 2.8 seconds", "Script Map-NetworkDrives.ps1 finished with exit code 0 in 3.4 seconds" },
            new string[] { "remediation-failed", "HealthScripts.log", "cm", "HealthScripts", "Script Fix-TimeService.ps1 finished with exit code 2 in 1.2 seconds", "Script Detect-TimeService.ps1 finished with exit code 1 in 0.9 seconds" },
            new string[] { "ts-failed", "smsts.log", "cm", "TSManager", "Failed to run the action: Install Operating System. Incorrect function. (Error: 00000001; Source: Windows)", "Successfully completed the action \"Set Windows Computer Name\" with the exit code 0" },
            new string[] { "wu-0x800f0922", "CBS.log", "cbs", "CBS", "Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]", "Failed to commit the package KB5099001 [HRESULT = 0x00000000 - S_OK]" },
            new string[] { "wu-0x800f081f", "WindowsUpdate.20261105.etl", "etl", "WindowsUpdateAgent", "Install failed with error 0x800f081f for update KB5099001", "Install finished for update KB5099001" },
            new string[] { "wu-0x80073712", "CBS.log", "cbs", "CBS", "Failed to process the package. [HRESULT = 0x80073712 - ERROR_SXS_COMPONENT_STORE_CORRUPT]", "Failed to process the package. [HRESULT = 0x00000000 - S_OK]" },
            new string[] { "cbs-corrupt", "CBS.log", "cbs", "CSI", "CSI Payload Corrupt (n) @0x00000000: amd64_microsoft-windows-shell32", "Mark store corruption flag because of package: Package_0_for_KB5099001. [HRESULT = 0x00000000 - S_OK]" },
            new string[] { "pki-client", "ClientIDManagerStartup.log", "cm", "ClientIDManagerStartup", "Unable to find a valid certificate for the client (0x800b0109)", "Registration of the client finished" },
            new string[] { "wmi-error", "WMI.log", "cm", "WMI", "Failed to connect to the WMI namespace root\\ccm (0x80041013)", "WMI query completed in 12 ms" },
            new string[] { "office-install-failed", "CONTOSO-LT0417-20261103-0912.log", "c2r", "Click-To-Run", "Installation failed. Error Code: 30088-1015 (0x80072EE2)", "Installation scenario started: Install Microsoft 365 Apps for enterprise" }
        };

        static string FindingFile(string dir, string name, params string[] rows)
        {
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, name);
            StringBuilder sb = new StringBuilder();
            foreach (string r in rows)
            {
                string[] f = r.Split(new char[] { '|' }, 4);
                sb.Append("<![LOG[" + f[3] + "]LOG]!><time=\"" + f[1] + "+000\" date=\"12-5-2026\" component=\"" + f[0] + "\" context=\"\" type=\"" + f[2] + "\" thread=\"101\" file=\"\">\r\n");
            }
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return p;
        }

        // A store of one made-up log with the given messages, one second apart. Fast, for the big tests.
        static Store FindingStore(string name, string comp, int rows, Func<int, string> message)
        {
            Store st = new Store();
            LogSource src = new LogSource(name, 0);
            src.Format = "cm";
            st.Sources.Add(src);
            int c = st.CompId(comp);
            long t0 = new DateTime(2026, 12, 5, 10, 0, 0).Ticks;
            for (int i = 0; i < rows; i++)
            {
                src.CurLine = i + 1;
                st.Add(src, message(i), t0 + i * TimeSpan.TicksPerSecond, 0, 1, c, 101, -1);
            }
            st.BuildOrder();
            return st;
        }

        static void FindingRulesAndSamples()
        {
            HashSet<string> ids = new HashSet<string>();
            bool shape = true;
            string why = "";
            foreach (FindingRule r in FindingRules.All)
            {
                if (!ids.Add(r.Id)) { shape = false; why += r.Id + " twice; "; }
                if (string.IsNullOrEmpty(r.Title) || string.IsNullOrEmpty(r.Meaning) || r.Next.Length < 1 || r.Next.Length > 3 || r.Patterns.Length == 0 || r.Needles.Length == 0) { shape = false; why += r.Id + " incomplete; "; }
                foreach (string n in r.Next) if (n.Length < 12 || n.Length > 200) { shape = false; why += r.Id + " step length; "; }
                if (r.Meaning.Length > 330) { shape = false; why += r.Id + " meaning too long; "; }
                try { r.Prepare(); } catch (Exception ex) { shape = false; why += r.Id + " " + ex.Message + "; "; }
            }
            Check(shape && ids.Count >= 19, "every rule has an id, a title, what it means, one to three steps, patterns and a quick check (" + ids.Count + " rules) " + why);

            bool all = true;
            foreach (FindingRule r in FindingRules.All)
            {
                bool has = false;
                foreach (string[] s in FindingSamples) if (s[0] == r.Id) has = true;
                if (!has) { all = false; Fail("rule " + r.Id + " has no sample line"); }
            }
            Check(all && FindingSamples.Length == FindingRules.All.Length, "every rule has a sample line that matches and one that does not");

            foreach (string[] s in FindingSamples)
            {
                FindingRule r = FindingRules.Find(s[0]);
                if (r == null) { Fail("no rule " + s[0]); continue; }
                string seen;
                bool applies = r.AppliesTo(s[2], s[1]);
                Check(applies && r.IsMatch(s[4], s[3], out seen), s[0] + ": the sample line matches in " + s[1]);
                Check(!r.IsMatch(s[5], s[3], out seen), s[0] + ": the other line does not match");
            }

            // Rules that belong to some logs do not run on the others.
            Check(!FindingRules.Find("ime-timeout").AppliesTo("cm", "smsts.log") && FindingRules.Find("ime-timeout").AppliesTo("cm", "IntuneManagementExtension-20261104-080000.log"), "a rule for the IME logs skips the other logs");
            Check(FindingRules.Find("msi-1603").AppliesTo("plain", "anything.txt") && FindingRules.Find("access-denied").AppliesTo("evt", "Application"), "a rule with no files applies to every log");
            Check(FindingRules.Find("wu-0x800f0922").AppliesTo("cbs", "Panther.log") && FindingRules.Find("wu-0x800f0922").AppliesTo("etl", "WindowsUpdate.20261105.etl") && !FindingRules.Find("wu-0x800f0922").AppliesTo("cm", "AppEnforce.log"), "update rules apply by format or by file name");
            Check(!FindingRules.Find("exit-unmatched").AppliesTo("cm", "smsts.log"), "unmatched exit codes are only read in AppEnforce");

            string v;
            FindingRule un = FindingRules.Find("exit-unmatched");
            Check(un.IsMatch("Unmatched exit code (-1) is considered an execution failure.", null, out v) && v == "-1", "an exit code of -1 is seen as an exit code");
            Check(!un.IsMatch("Matched exit code 3010 to a Failure entry in exit codes table.", null, out v) && un.IsMatch("Matched exit code 7 to a Failure entry in exit codes table.", null, out v) && v == "7", "a code that the deployment type calls a failure is a finding unless another rule covers it");
            long code;
            Check(FindingRule.TryCode("0x80070005", out code) && code == 0x80070005L && FindingRule.TryCode("1603", out code) && code == 1603 && FindingRule.TryCode("-1", out code) && code == 0xFFFFFFFFL && !FindingRule.TryCode("abc", out code), "exit codes are read as decimal, hex or negative numbers");
            FindingRule ts = FindingRules.Find("ts-failed");
            Check(ts.IsMatch("Failed to run the action: Apply Operating System. Incorrect function. (Error: 00000001; Source: Windows)", "TSManager", out v) && v == "Apply Operating System", "the name of the failed step is picked out");
            FindingRule sc = FindingRules.Find("script-failed");
            Check(sc.IsMatch("[PowerShell] User Id = 0, Policy id = 7dbf6411, policy result = Failed (exit code 1)", "IntuneManagementExtension", out v) && v == "1" && !sc.IsMatch("Detection script for app e2f3 returned no output and exit code 0. Treating the app as not detected.", "AgentExecutor", out v), "a failed script policy is found and exit code 0 is not");
        }

        static void FindingsInStore()
        {
            string dir = Tmp();
            try
            {
                // Rows that follow each other count once: three lines about one failure are one finding of count 1.
                List<string> rows = new List<string>();
                rows.Add("AppEnforce|10:00:01.000|1|Starting the install of Contoso Timesheet 4.2");
                rows.Add("AppEnforce|10:00:02.000|1|    Process 6944 terminated with exitcode: 1603");
                rows.Add("AppEnforce|10:00:02.200|1|    Looking for exit code 1603 in exit codes table...");
                rows.Add("AppEnforce|10:00:02.300|3|    Unmatched exit code (1603) is considered an execution failure.");
                for (int k = 0; k < 12; k++) rows.Add("AppEnforce|10:00:" + (10 + k).ToString("00") + ".000|1|Some other line " + k);
                rows.Add("AppEnforce|10:01:00.000|1|    Process 6950 terminated with exitcode: 1603");
                rows.Add("AppEnforce|10:01:01.000|1|    Process 6951 terminated with exitcode: 3010");
                string a = FindingFile(Path.Combine(dir, "a"), "AppEnforce.log", rows.ToArray());
                Store st = Load(a);
                FindingsResult res = FindingScanner.Scan(st);
                Finding f = res.Find("msi-1603");
                Check(f != null && f.Count == 2 && f.Rows.Length == 4 && f.Rule.Severity == FindingSeverity.Problem, "rows that follow each other count once (" + (f == null ? "none" : f.Count + " counts, " + f.Rows.Length + " rows") + ")");
                Check(f != null && st.Line[f.FirstEntry] == 2 && f.First == new DateTime(2026, 12, 5, 10, 0, 2).Ticks && f.Last == new DateTime(2026, 12, 5, 10, 1, 0).Ticks, "a finding has its first row and the time of its first and last row");
                Finding rb = res.Find("exit-reboot");
                Check(rb != null && rb.Count == 1 && rb.Rule.Severity == FindingSeverity.Hint && rb.Seen.Length == 1 && rb.Seen[0] == "3010", "3010 is a hint, with its code");
                Check(res.Find("exit-unmatched") == null, "1603 is not also reported as an unmatched exit code");
                Check(res.Worst == FindingSeverity.Problem && res.Count(FindingSeverity.Problem) == 1 && res.Summary() == "1 problem, 1 hint", "the result says how many of each severity (" + res.Summary() + ")");
                Check(res.Items[0].Rule.Id == "msi-1603" && res.Items[1].Rule.Id == "exit-reboot", "problems come before hints");
                Check(res.For(f.Rows[0]).Count == 1 && res.For(0).Count == 0 && res.ForRows(new int[] { 0, f.Rows[1] }).Count == 1 && res.ForRows(new int[] { 0 }).Count == 0, "a row knows its findings, and a set of rows knows which findings touch it");
                string tk = FindingsText.Ticket(res.ForRows(f.Rows));
                Check(tk.Contains("Problem: MSI install failed with 1603 (2 times)") && !tk.Contains("Restart needed") && FindingsText.Ticket(new List<Finding>()) == "", "the ticket text has the title, the count and what it means");
                TicketInput ti = new TicketInput();
                ti.Store = st;
                ti.Rows = f.Rows;
                ti.Now = new DateTime(2026, 12, 5, 11, 0, 0);
                ti.Findings = res.ForRows(f.Rows);
                string tt = Ticket.Build(ti);
                ti.Findings = null;
                Check(tt.Contains("\r\nFindings\r\n") && tt.Contains("MSI install failed with 1603") && !Ticket.Build(ti).Contains("Findings"), "Copy for ticket has a Findings section only when a finding touches the rows");
                ExportInput ei = new ExportInput();
                ei.Store = st;
                ei.Rows = f.Rows;
                ei.Total = f.Rows.Length;
                ei.Now = ti.Now;
                ei.Findings = res.ForRows(f.Rows);
                Check(Exporter.Html(ei).Contains("<h2>Findings</h2>") && !Exporter.Html(new ExportInput { Store = st, Rows = f.Rows, Total = f.Rows.Length, Now = ti.Now }).Contains("Findings"), "the HTML report has a Findings section only when a finding touches the rows");
                string html = FindingsText.Html(res.Items);
                Check(html.Contains("<h2>Findings</h2>") && html.Contains("<b>MSI install failed with 1603</b>") && html.Contains("2 times") && FindingsText.Html(null) == "", "the HTML report has a findings section");
                Check(FindingsText.When(f).StartsWith("2026-12-05 10:00:02 to 10:01:00", StringComparison.Ordinal), "the time of a finding is short (" + FindingsText.When(f) + ")");

                // A success code, then a detection that says not discovered a moment later in another log.
                string e = FindingFile(Path.Combine(dir, "b"), "AppEnforce.log",
                    "AppEnforce|10:00:00.000|1|    Process 1 terminated with exitcode: 0",
                    "AppEnforce|10:05:00.000|1|    Process 2 terminated with exitcode: 0",
                    "AppEnforce|10:08:00.000|1|    Process 3 terminated with exitcode: 0",
                    "AppEnforce|10:09:00.000|1|    Process 4 terminated with exitcode: 0");
                string d = FindingFile(Path.Combine(dir, "b"), "AppDiscovery.log",
                    "AppDiscovery|10:00:02.000|3|+++ Application not discovered. [AppDT Id: x, Revision: 3] (0x87D00324)",
                    "AppDiscovery|10:06:00.000|1|+++ Application not discovered. [AppDT Id: y, Revision: 3]",
                    "AppDiscovery|10:08:02.000|1|+++ Discovered application [AppDT Id: z, Revision: 3]",
                    "AppDiscovery|10:09:02.000|1|Entering ExecQueryAsync for w");
                Store two = Load(e, d);
                FindingsResult r2 = FindingScanner.Scan(two);
                Finding da = r2.Find("detect-after-install");
                Check(da != null && da.Count == 1 && da.Rows.Length == 2 && two.Sources[two.Src[da.Rows[0]]].Name == "AppEnforce.log" && two.Sources[two.Src[da.Rows[1]]].Name == "AppDiscovery.log", "a success code and a detection that fails right after it, in another log, make one finding with both rows");
                Check(da != null && new DateTime(da.First).Second == 0 && new DateTime(da.Last).Second == 2, "the second part is within seconds of the first");

                // The same rule when the second part comes too late.
                string late = FindingFile(Path.Combine(dir, "c"), "AppEnforce.log", "AppEnforce|10:00:00.000|1|    Process 1 terminated with exitcode: 0");
                string late2 = FindingFile(Path.Combine(dir, "c"), "AppDiscovery.log", "AppDiscovery|10:01:00.000|1|+++ Application not discovered. [AppDT Id: x, Revision: 3]");
                Check(FindingScanner.Scan(Load(late, late2)).Find("detect-after-install") == null, "a detection a minute later is not tied to the install");

                // A rule for one kind of log skips the rows of the others.
                string other = FindingFile(Path.Combine(dir, "d"), "Other.log", "Other|10:00:00.000|3|Unmatched exit code (5) is considered an execution failure.");
                Check(FindingScanner.Scan(Load(other)).Find("exit-unmatched") == null, "unmatched exit codes are not looked for in other logs");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        static void FindingsLimitsAndIncremental()
        {
            // 1,200 separate failures: the count stops at 1,000.
            Store big = FindingStore("AppEnforce.log", "AppEnforce", 8000, delegate (int i) { return i % 6 == 0 ? "    Process " + i + " terminated with exitcode: 1603" : "Some line " + i; });
            FindingsResult r = FindingScanner.Scan(big);
            Finding f = r.Find("msi-1603");
            Check(f != null && f.Count == FindingScanner.MaxCount && f.Capped && f.Rows.Length == FindingScanner.MaxCount, "a rule stops at 1,000 matches (" + (f == null ? 0 : f.Count) + ")");

            // Only the new rows are read after Live adds some.
            Func<int, string> msg = delegate (int i) { return i % 40 == 0 ? "    Process " + i + " terminated with exitcode: 1618" : "Some line " + i; };
            Store st = FindingStore("AppEnforce.log", "AppEnforce", 400, msg);
            FindingScanner s = new FindingScanner(st);
            s.ScanTo(st.Count);
            FindingsResult first = s.Result;
            Check(first.Find("msi-1618").Count == 10 && s.Scanned == 400, "the first scan reads every row");
            s.ScanTo(st.Count);
            Check(s.Result.Version == first.Version && s.Result.Items == first.Items, "a scan with no new rows changes nothing");
            LogSource src = st.Sources[0];
            int from = st.Count;
            for (int i = from; i < from + 200; i++)
            {
                src.CurLine = i + 1;
                st.Add(src, msg(i), new DateTime(2026, 12, 5, 10, 0, 0).Ticks + i * TimeSpan.TicksPerSecond, 0, 1, 0, 101, -1);
            }
            st.AppendOrder(from);
            s.ScanTo(st.Count);
            Store whole = FindingStore("AppEnforce.log", "AppEnforce", 600, msg);
            FindingsResult full = FindingScanner.Scan(whole);
            Finding inc = s.Result.Find("msi-1618"), all = full.Find("msi-1618");
            bool same = inc.Count == all.Count && inc.Rows.Length == all.Rows.Length;
            for (int k = 0; same && k < inc.Rows.Length; k++) if (inc.Rows[k] != all.Rows[k]) same = false;
            Check(same && inc.Count == 15 && s.Result.Version != first.Version && s.Scanned == 600, "reading only the new rows gives the same findings as reading all of them");

            // Cancel stops a scan.
            FindingScanner c = new FindingScanner(st);
            c.Cancel();
            Check(!c.ScanTo(st.Count) && c.Scanned == 0, "a cancelled scan reads nothing");

            // A waiting first part is kept between two scans.
            Store th = FindingStore("AppEnforce.log", "AppEnforce", 3, delegate (int i) { return i == 0 ? "    Process 1 terminated with exitcode: 0" : "x"; });
            FindingScanner ts = new FindingScanner(th);
            ts.ScanTo(1);
            Check(ts.Result.Find("detect-after-install") == null, "the first part alone is not a finding");
            LogSource tsrc = th.Sources[0];
            int comp = th.CompId("AppDiscovery");
            tsrc.CurLine = 4;
            th.Add(tsrc, "+++ Application not discovered. [AppDT Id: x, Revision: 3]", new DateTime(2026, 12, 5, 10, 0, 0).Ticks + 3 * TimeSpan.TicksPerSecond, 0, 3, comp, 101, -1);
            th.AppendOrder(3);
            ts.ScanTo(th.Count);
            Check(ts.Result.Find("detect-after-install") != null, "the second part that comes in a later scan still finds the first part");

            // Rows of a merged list are read in the order of the list.
            Check(new FindingScanner(th).Store == th, "a scanner knows its store");
        }

        static void FindingsPerformance()
        {
            Func<int, string> msg = delegate (int i)
            {
                switch (i % 7)
                {
                    case 0: return "Download of content Content_" + i + ".1 started on distribution point dp01.contoso.example";
                    case 1: return "Entering ExecQueryAsync for ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_" + i + ".3";
                    case 2: return "Policy 100 is current. Next check at 08:22";
                    case 3: return i % 5000 == 3 ? "Process 17 terminated with exitcode: 1603" : "Process 17 terminated with exitcode: 0";
                    case 4: return "Heartbeat sent to the agent service (" + (i % 90) + " ms)";
                    case 5: return "Cache check: 6 content items in cache, 12.4 GB free of 16 GB";
                    default: return "[Win32App][DownloadManager] Download of app e2f3 finished in " + (i % 30) + " seconds";
                }
            };
            Store st = FindingStore("AppEnforce.log", "AppEnforce", 300000, msg);
            // A plain pass over the same rows, on this machine, is the yardstick. The scan costs about 5 times a pass; 12 times fails a 2.5 times slowdown, so a 5 times slowdown cannot go unseen.
            int hits = 0;
            Stopwatch bs = Stopwatch.StartNew();
            for (int pass = 0; pass < 3; pass++)
                for (int i = 0; i < st.Count; i++)
                {
                    string m = st.Msg[i];
                    if (m.IndexOf("exitcode", StringComparison.Ordinal) >= 0 || m.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0) hits++;
                }
            bs.Stop();
            double baseline = Math.Max(0.05, bs.Elapsed.TotalSeconds / 3);
            Stopwatch sw = Stopwatch.StartNew();
            FindingsResult r = FindingScanner.Scan(st);
            sw.Stop();
            double ratio = sw.Elapsed.TotalSeconds / baseline;
            Check(r.Find("msi-1603") != null && ratio < 12, "300,000 rows are read for findings in " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + ratio.ToString("0", CultureInfo.InvariantCulture) + " times a plain pass of " + baseline.ToString("0.000", CultureInfo.InvariantCulture) + " s (" + hits + ")");
        }

        static void FindingsInDemoLogs()
        {
            string dir = Tmp();
            try
            {
                string[] all = Demo.Write(dir, new DateTime(2026, 11, 24));
                List<string> paths = new List<string>(Demo.CmPaths(all));
                paths.Add(Path.Combine(dir, "CBS.log"));
                Store st = Load(paths.ToArray());
                FindingsResult r = FindingScanner.Scan(st);
                string[] want = { "msi-1603", "detect-after-install", "content-download", "access-denied", "ime-detect", "ime-download", "script-failed", "ts-failed", "wu-0x800f0922" };
                string missing = "";
                foreach (string id in want) if (r.Find(id) == null) missing += id + " ";
                Check(missing.Length == 0 && r.Items.Count >= 8, "the demo logs trigger several rules (" + r.Items.Count + " findings, missing " + missing + ")");
                Check(r.Find("exit-unmatched") == null && r.Find("disk-full") == null && r.Find("wmi-error") == null, "the demo logs trigger no rule they should not");
                Finding f = r.Find("msi-1603");
                Check(f != null && st.Msg[f.FirstEntry].Contains("1603"), "the first row of the 1603 finding is a row with 1603");
                Check(r.Find("wu-0x800f0922") != null && st.Sources[st.Src[r.Find("wu-0x800f0922").FirstEntry]].Name == "CBS.log", "the update failure is found in CBS.log");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
    }
}
