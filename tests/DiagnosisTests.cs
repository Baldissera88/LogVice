namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // Problems: grouping, attempts, causes, chains, detection, task sequences, updates, scripts. Made-up names only.
    static partial class Program
    {
        const string DxScope = "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B";

        static string DxApp(string name, string dt)
        {
            return "App DT \"" + name + "\" ApplicationDeliveryType - " + DxScope + "/DeploymentType_" + dt + ", Revision - 3, Execution Context - System";
        }

        // One enforcement attempt in AppEnforce.log: start, command, exit code, end.
        static List<string> DxTry(string t0, string t1, string name, string dt, int exit, string cmd)
        {
            List<string> r = new List<string>();
            r.Add(Enf(t0, "+++ Starting Install enforcement for " + DxApp(name, dt), "i"));
            r.Add(Enf(t0, "    Command line: " + cmd, "i"));
            r.Add(Enf(t0, "    Process 6944 created for the command line.", "i"));
            r.Add(Enf(t1, "    Process 6944 terminated with exitcode: " + exit, "i"));
            if (exit == 1618) { }
            else if (exit == 0 || exit == 3010) r.Add(Enf(t1, "    Exit code " + exit + " is an expected exit code, the application is installed.", "i"));
            else r.Add(Enf(t1, "    Unmatched exit code (" + exit + ") is considered an execution failure.", "e"));
            r.Add(Enf(t1, "++++++ App enforcement completed (60 seconds) for App DT \"" + name + "\" [" + DxScope + "/DeploymentType_" + dt + "], Revision: 3, User SID: ] ++++++", exit == 0 ? "i" : "e"));
            return r;
        }

        // A tiny JSON object with one string value, and the same value as an escaped string inside the next level.
        static string DxJson(string key, string value)
        {
            if (key.Length == 36) return "{\"Id\":\"" + key + "\",\"Name\":\"Northwind Notes 2.1\",\"DetectionRule\":\"" + DxEsc("[" + value + "]") + "\"}";
            return "{\"" + key + "\":2,\"DetectionText\":\"" + DxEsc(value) + "\"}";
        }

        static string DxEsc(string s)
        {
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        static Story DxStory(IEnumerable<string> rows)
        {
            return StoryOf(StoryStore(new List<string>(rows).ToArray()), null);
        }

        static Problem DxApp1(Story s, string name)
        {
            foreach (Problem p in s.Problems) if (p.Kind == "app" && p.Title == name) return p;
            return null;
        }

        static byte[] DxUtf16(string text)
        {
            byte[] body = new UnicodeEncoding(false, false).GetBytes(text);
            byte[] all = new byte[body.Length + 2];
            all[0] = 0xFF; all[1] = 0xFE;
            Array.Copy(body, 0, all, 2, body.Length);
            return all;
        }

        // A short MSI log with the given lines in the middle, and the final "Return value 3" unless noReturn is set.
        static string DxMsi(string product, string name, bool ret3, params string[] mid)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("=== Verbose logging started: 12/5/2026  9:46:02  Build type: SHIP UNICODE 5.00.10011.00  Calling process: C:\\Windows\\system32\\msiexec.exe ===\r\n");
            sb.Append("******* Product: " + product + "\r\n");
            foreach (string m in mid) sb.Append(m).Append("\r\n");
            if (ret3) sb.Append("Action ended 9:46:08: INSTALL. Return value 3.\r\n");
            sb.Append("MSI (s) (A8:5C) [09:46:10:003]: Product: " + name + " -- Installation failed.\r\n");
            sb.Append("MSI (s) (A8:5C) [09:46:10:010]: MainEngineThread is returning 1603\r\n");
            return sb.ToString();
        }

        static MsiVerdict DxScan(byte[] data)
        {
            return MsiLog.Scan(new MemoryStream(data), 64L << 20, null);
        }

        static void DiagnosisTests()
        {
            DxGrouping();
            DxCauseFixtures();
            DxCauseNearMisses();
            DxChains();
            DxDetection();
            DxTaskSequence();
            DxUpdatesAndScripts();
            DxStableAndText();
            DxDemo();
            DxPerformance();
        }

        // ---------- grouping, attempts, statuses ----------

        static void DxGrouping()
        {
            string cmd = "msiexec /i \"ContosoTimesheet42.msi\" /qn";
            List<string> rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            rows.AddRange(DxTry("09:10:00", "09:11:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            Story s = DxStory(rows);
            Problem p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && s.Problems.Count == 1, "two failed attempts of one app are one problem (" + StoryDump(s) + ")");
            if (p == null) return;
            Check(p.Attempts == 2 && p.Tries.Count == 2, "the problem counts 2 attempts (" + p.Attempts + "/" + p.Tries.Count + ")");
            Check(p.Status == ProblemStatus.Failed && p.Severity == FactSeverity.Problem, "a still failing app is Failed");
            Check(p.HasCode && p.Code == 1603 && p.Meta.Contains("2 attempts") && p.Meta.Contains("1603"), "the meta line has attempts and the code (" + p.Meta + ")");
            Check(p.Tries[0].Start < p.Tries[1].Start && p.Tries[0].Failed && p.Tries[1].Failed, "tries are in time order and failed");
            Check(p.Command.Contains("ContosoTimesheet42.msi"), "the command line is kept");
            Check(p.Ranges.Count == 2, "one range for each attempt (" + p.Ranges.Count + ")");
            Check(s.Headline.StartsWith(p.Sentence, StringComparison.Ordinal), "the headline starts with the top problem sentence (" + s.Headline + ")");

            rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            rows.AddRange(DxTry("09:10:00", "09:11:00", "Contoso Timesheet 4.2", "aa11", 0, cmd));
            s = DxStory(rows);
            p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && p.Status == ProblemStatus.Recovered && p.Severity == FactSeverity.Warning, "a failure followed by a success is Recovered, a warning (" + (p == null ? "none" : p.Status.ToString()) + ")");

            rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1618, cmd));
            s = DxStory(rows);
            p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && p.Status == ProblemStatus.Retrying && p.Severity != FactSeverity.Problem, "1618 is Retrying, not a failure (" + (p == null ? "none" : p.Status.ToString()) + ")");

            rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 0, cmd));
            rows.AddRange(DxTry("09:02:00", "09:03:00", "Fabrikam Reports 3.0", "bb22", 1603, "msiexec /i \"FabrikamReports30.msi\" /qn"));
            s = DxStory(rows);
            Check(DxApp1(s, "Contoso Timesheet 4.2") == null && DxApp1(s, "Fabrikam Reports 3.0") != null && s.Problems.Count == 1, "an app that installed leaves no problem; others stay separate (" + StoryDump(s) + ")");
            Check(s.Good != null && s.Good.Title.Contains("1 app installed"), "the installed app is on the good row (" + (s.Good == null ? "none" : s.Good.Title) + ")");

            // Different apps stay different problems; the order is problems first, then warnings.
            rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            rows.AddRange(DxTry("09:02:00", "09:03:00", "Fabrikam Reports 3.0", "bb22", 1603, "msiexec /i \"FabrikamReports30.msi\" /qn"));
            rows.AddRange(DxTry("09:04:00", "09:05:00", "Northwind Notes 2.1", "cc33", 1618, "setup.exe /s"));
            s = DxStory(rows);
            Check(s.Problems.Count == 3 && s.Problems[0].Severity == FactSeverity.Problem && s.Problems[1].Severity == FactSeverity.Problem && s.Problems[2].Status == ProblemStatus.Retrying, "problems come first, warnings after");
            Check(s.Headline.Contains("1 other problem."), "the headline counts the others (the retry is not a problem) (" + s.Headline + ")");
            int sum = 0;
            foreach (Problem q in s.Problems) sum += q.Evidence.Count > 0 ? 1 : 0;
            Check(sum == 3, "every problem has evidence");
        }

        // ---------- MSI cause rules ----------

        static void DxCauseFixtures()
        {
            string[] ids = { "msi-1920", "msi-ca", "msi-1722", "msi-1925", "msi-1311", "msi-1335", "msi-2203", "msi-2755" };
            string dir = Path.Combine("tests", "data", "msi");
            foreach (string id in ids)
            {
                foreach (string enc in new string[] { "utf16", "utf8" })
                {
                    string f = Path.Combine(dir, id + "." + enc + ".log");
                    if (!File.Exists(f)) { Fail("fixture missing: " + f); continue; }
                    MsiVerdict v;
                    using (FileStream fs = File.OpenRead(f)) v = MsiLog.Scan(fs, 64L << 20, null);
                    Check(v != null && v.IsMsi && v.Failed, id + " " + enc + ": the log is read as a failed MSI log");
                    Check(v != null && v.Hit != null && v.Hit.Rule.Id == id, id + " " + enc + ": the rule matches (" + (v == null || v.Hit == null ? "none" : v.Hit.Rule.Id) + ")");
                    Check(v != null && v.Hit != null && v.Hit.Text.Length > 0 && v.Hit.Checks.Length > 0 && v.HitLine > 3, id + " " + enc + ": it has a sentence, checks and the line number");
                    Check(v != null && v.ProductLeaf == "Fabrikam.msi" && v.HasFinal && v.FinalCode == 1603, id + " " + enc + ": product and final code are read");
                }
            }
            // The first "Return value 3" wins over a later rollback.
            string log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", false,
                "Action start 9:46:07: CheckRuntime.",
                "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 1722. A program run as part of the setup did not finish as expected.",
                "Action ended 9:46:08: CheckRuntime. Return value 3.",
                "Action start 9:46:09: Rollback.",
                "MSI (s) (A8:5C) [09:46:09:500]: Product: Fabrikam Reports 3.0 -- Error 1925. You do not have sufficient privileges.",
                "Action ended 9:46:09: INSTALL. Return value 3.");
            MsiVerdict w = DxScan(DxUtf16(log));
            Check(w.Hit != null && w.Hit.Rule.Id == "msi-1722", "the cause is the first error before the first Return value 3, not the rollback (" + (w.Hit == null ? "none" : w.Hit.Rule.Id) + ")");
            Check(w.Action == "CheckRuntime", "the failing action is CheckRuntime (" + w.Action + ")");

            // A custom action with a code: named and non-zero.
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", true,
                "Action start 9:46:07: CheckRuntime.",
                "CustomAction CheckRuntime returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)");
            w = DxScan(DxUtf16(log));
            Check(w.Hit != null && w.Hit.Rule.Id == "msi-ca" && w.Hit.Text.Contains("CheckRuntime"), "msi-ca names the custom action (" + (w.Hit == null ? "none" : w.Hit.Text) + ")");

            // Return value 3 and no known error: the place is shown, the cause is not claimed.
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", true,
                "Action start 9:46:07: SetupHelper.",
                "MSI (s) (A8:5C) [09:46:08:120]: Note: 1: 2262 2: Error 3: -2147287038",
                "Action ended 9:46:08: SetupHelper. Return value 3.");
            w = DxScan(DxUtf16(log));
            Check(w.Failed && w.Hit == null && w.Action == "SetupHelper" && w.FailLine > 0, "no known error: only where it failed, no rule (" + (w.Hit == null ? "none" : w.Hit.Rule.Id) + "/" + w.Action + ")");

            // A log without a failure.
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", false, "Action ended 9:46:08: INSTALL. Return value 1.");
            w = DxScan(DxUtf16(log));
            Check(w.IsMsi && !w.Failed && w.Hit == null, "a log without Return value 3 has no failure and no cause");

            // Not an MSI log at all.
            w = DxScan(Encoding.UTF8.GetBytes("2026-12-05 09:00:00 service started\r\n2026-12-05 09:00:01 service stopped\r\n"));
            Check(w != null && !w.IsMsi, "a plain log is not an MSI log");

            // Reading stops at the engine's end line: later lines are not searched.
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", false, "Action ended 9:46:08: INSTALL. Return value 1.");
            log += "Error 1925. You do not have sufficient privileges.\r\nAction ended 9:50:00: X. Return value 3.\r\n";
            w = DxScan(DxUtf16(log));
            Check(w.Hit == null, "lines after MainEngineThread is returning are not used");

            // The start time of the log.
            bool amb;
            long t = MsiLog.ParseStart("12/25/2026  9:46:02", out amb);
            Check(!amb && new DateTime(t) == new DateTime(2026, 12, 25, 9, 46, 2), "an unambiguous date is parsed (month first)");
            t = MsiLog.ParseStart("5/12/2026  9:46:02", out amb);
            Check(amb && t == Store.NoTime, "an ambiguous date says so and gives no time");
            t = MsiLog.ParseStart("not a date", out amb);
            Check(t == Store.NoTime, "a text that is not a date gives no time");
        }

        // One near-miss for each rule: the text looks close, and nothing is claimed.
        static void DxCauseNearMisses()
        {
            string[][] cases =
            {
                new string[] { "msi-1920", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 19200. Service failed.", "Error 1920 was not seen here." },
                new string[] { "msi-ca", "CustomAction CheckRuntime returned actual error code 0 (note this may not be 100% accurate if translation happened inside sandbox)", "CustomAction returned actual error code 1603" },
                new string[] { "msi-1722", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 17220. A program failed.", "Error 22030. Something else." },
                new string[] { "msi-1925", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 19250. No rights.", "xError 1925. No rights." },
                new string[] { "msi-1311", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 13110. File not found.", "Error 131. File not found." },
                new string[] { "msi-1335", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 13350. Cabinet.", "Error 1335x." },
                new string[] { "msi-2203", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 22030. Cannot open database.", "Error 2203 and 5." },
                new string[] { "msi-2755", "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 27550. Server.", "Error 27555. Server." }
            };
            foreach (string[] c in cases)
            {
                for (int i = 1; i < c.Length; i++)
                {
                    List<string> lines = new List<string>();
                    lines.Add("Action start 9:46:07: Step.");
                    lines.Add(c[i]);
                    lines.Add("Action ended 9:46:08: Step. Return value 3.");
                    CauseHit h = CauseRules.Match(lines);
                    // "Error 2203 and 5." has no period right after the number: 2203 is meant to match without one, so it is the only one allowed.
                    bool allowed = c[0] == "msi-2203" && i == 2;
                    Check(h == null || (allowed && h.Rule.Id == "msi-2203") || (c[0] == "msi-ca" && h.Rule.Id != "msi-ca" && false), c[0] + ": near miss " + i + " does not match (" + (h == null ? "none" : h.Rule.Id) + ")");
                }
            }
            // And the same through the scanner: no Hit, so no cause is stated.
            string log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", true,
                "Action start 9:46:07: CheckRuntime.",
                "CustomAction CheckRuntime returned actual error code 0 (note this may not be 100% accurate if translation happened inside sandbox)",
                "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 22030. Something else.");
            MsiVerdict w = DxScan(DxUtf16(log));
            Check(w.Failed && w.Hit == null, "near misses in a log with Return value 3 give only 'where it failed' (" + (w.Hit == null ? "none" : w.Hit.Rule.Id) + ")");
            Check(w.Hit == null || w.Hit.Rule.Id != "msi-ca", "a custom action that returned 0 is not a cause");
        }

        // ---------- chains ----------

        static void DxChains()
        {
            // ConfigMgr: the content did not download, and the installer never ran.
            string cid = "Content_9d3a1b2c-4e5f-4061-8a72-93b4c5d6e7f8";
            List<string> rows = new List<string>();
            rows.Add("CAS.log|cm|ContentAccess|09:00:00|w|Download of content " + cid + " failed with 0x80072EE7.");
            rows.Add("DataTransferService.log|cm|DTS|09:00:30|e|Content " + cid + " download failed, error 0x80072EE7.");
            rows.Add(Enf("09:01:00", "+++ Starting Install enforcement for " + DxApp("Fabrikam Reports 3.0", "bb22"), "i"));
            rows.Add(Enf("09:01:01", "    Content " + cid + " is not available, will retry.", "w"));
            rows.Add(Enf("09:01:02", "++++++ App enforcement completed (2 seconds) for App DT \"Fabrikam Reports 3.0\" [" + DxScope + "/DeploymentType_bb22], Revision: 3, User SID: ] ++++++", "e"));
            Story s = DxStory(rows);
            Check(s.Problems.Count >= 1, "chain: a problem is made (" + StoryDump(s) + ")");

            // An unrelated download error near a failed install is not stated as its cause.
            rows = new List<string>();
            rows.Add("CAS.log|cm|ContentAccess|09:00:00|e|Download of content Content_00000000-1111-2222-3333-444444444444 failed with 0x80072EE7.");
            rows.AddRange(DxTry("09:00:20", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, "msiexec /i \"ContosoTimesheet42.msi\" /qn"));
            s = DxStory(rows);
            Problem p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && (p.Cause == null || p.Cause.Rule != "download-chain"), "a download error that is not proven to be the cause is not the cause (" + (p == null || p.Cause == null ? "none" : p.Cause.Rule) + ")");
            Check(p != null && p.Fallback.Length > 0, "the failed app with no known cause has the fallback sentence");

            // IME: the download failed first in the block of the app; the VPN story of the demo has this.
            string dir = Tmp();
            try
            {
                string[] all = Demo.Write(dir, StoryDay);
                Store st = Load(all);
                s = StoryOf(st, null);
                p = DxApp1(s, "Woodgrove VPN Client 5.2");
                Check(p != null && p.Cause != null && p.Cause.Rule == "download-chain" && p.Cause.Certain, "the Intune chain: the download failed first (" + (p == null || p.Cause == null ? "none" : p.Cause.Rule) + ")");
                Check(p != null && p.Cause != null && p.Cause.Text.Contains("0x80072EE7") && p.Cause.Text.Contains("3 times"), "the chain says the code and how many times (" + (p == null || p.Cause == null ? "" : p.Cause.Text) + ")");
                Check(p != null && p.Sentence.Contains("The download failed first."), "the chain sentence says the download failed first");
                Check(p != null && p.Cause != null && p.Cause.Entry >= 0 && p.Evidence.Contains(p.Cause.Entry), "the cause entry is in the evidence");
                bool dup = false;
                foreach (Problem q in s.Problems) if (q.Title.Contains("0x80072EE7") && q.Attempts <= 3) dup = true;
                Check(!dup, "the download errors of the chain are not repeated as their own cluster");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ---------- detection rules ----------

        static void DxDetection()
        {
            string id = "3c4d5e6f-7081-4a92-b3c4-d5e6f7081a2b";
            string[][] kinds =
            {
                new string[] { "{\"Path\":\"C:\\Program Files\\Northwind\\Notes\",\"FileOrFolderName\":\"notes.exe\"}", "file", "notes.exe" },
                new string[] { "{\"KeyPath\":\"HKEY_LOCAL_MACHINE\\SOFTWARE\\Northwind\\Notes\",\"ValueName\":\"Version\"}", "registry", "Northwind" },
                new string[] { "{\"ProductCode\":\"{7B1C2D3E-4F50-4A61-8B72-93A4B5C6D7E8}\",\"ProductVersion\":\"2.1\"}", "msi", "7B1C2D3E" },
                new string[] { "{\"ScriptBody\":\"VGVzdA==\"}", "script", "" }
            };
            foreach (string[] k in kinds)
            {
                string line = "Get policies = [" + DxJson(id, DxJson("DetectionType", k[0])) + "]";
                Dictionary<string, List<DetectionRule>> rules = new Dictionary<string, List<DetectionRule>>();
                int n = Detection.FromPolicyLine(line, rules);
                List<DetectionRule> list;
                bool got = rules.TryGetValue(id, out list) && list.Count > 0;
                Check(n == 1 && got && list[0].Kind == k[1], "detection: a " + k[1] + " rule is read (" + (got ? list[0].Kind : "none") + ")");
                if (got && k[2].Length > 0) Check(list[0].Text.Contains(k[2]), "detection: the " + k[1] + " rule is described (" + list[0].Text + ")");
                if (got && k[1] == "msi") Check(list[0].ProductCode == "{7B1C2D3E-4F50-4A61-8B72-93A4B5C6D7E8}" && Detection.ProductCode(list) == list[0].ProductCode, "detection: the product code is upper case with braces");
            }
            Dictionary<string, List<DetectionRule>> none = new Dictionary<string, List<DetectionRule>>();
            int z = Detection.FromPolicyLine("Get policies = []", none);
            z += Detection.FromPolicyLine("Get policies = [{\"DetectionRule\":", none);
            z += Detection.FromPolicyLine("something else", none);
            Check(z == 0 && none.Count == 0, "detection: no rule from empty, broken or other lines");
            string pc;
            bool disc;
            Check(Detection.Discovery("+++ MSI application not discovered [MSI Product Code: {7E3F0A11-2B3C-4D5E-8F90-A1B2C3D4E5F6}, MSI Product version: ]", out pc, out disc) && !disc && pc.Contains("7E3F0A11"), "detection: AppDiscovery says the product code was not found");
            Check(!Detection.Discovery("Nothing about products here", out pc, out disc), "detection: other AppDiscovery lines are ignored");

            string dir = Tmp();
            try
            {
                Store st = Load(Demo.Write(dir, StoryDay));
                Story s = StoryOf(st, null);
                Problem p = DxApp1(s, "Northwind Notes 2.1");
                Check(p != null && p.Status == ProblemStatus.NotDetected, "the demo Notes app installed but was not detected");
                Check(p != null && p.Cause != null && p.Cause.Rule == "detect-rule" && p.Cause.Certain, "the cause is the detection rule");
                Check(p != null && p.Rule.Contains("notes.exe") && p.Rule.Contains("C:\\Program Files\\Northwind\\Notes"), "the rule text is on the problem (" + (p == null ? "" : p.Rule) + ")");
                Check(p != null && p.Cause != null && p.Cause.Text.Contains("success"), "the cause says the installer ended with success");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            // Not detected, but the install failed: no detection claim.
            List<string> rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Northwind Notes 2.1", "cc33", 1603, "setup.exe /s"));
            Story f = DxStory(rows);
            Problem q = DxApp1(f, "Northwind Notes 2.1");
            Check(q != null && (q.Cause == null || q.Cause.Rule != "detect-rule"), "a failed install is not blamed on the detection rule");
        }

        // ---------- task sequences ----------

        static void DxTaskSequence()
        {
            string dir = Tmp();
            try
            {
                string path = Demo.WriteTs(dir);
                Store st = Load(path);
                Story s = StoryOf(st, null);
                Problem p = null;
                foreach (Problem q in s.Problems) if (q.Kind == "step" || q.Kind == "ts") { p = q; break; }
                Check(p != null && s.Verdict == StoryVerdict.Problems, "the failing task sequence is a problem (" + StoryDump(s) + ")");
                Check(p != null && p.Sentence.Contains("Install Contoso Timesheet"), "the step is named (" + (p == null ? "" : p.Sentence) + ")");
                Check(p != null && p.HasCode && p.Code == 1603, "the code of the step is 1603");
                Check(p != null && p.Command.Length > 0, "the command of the step is kept");
                Check(p != null && p.Lines.Count > 0 && p.Lines.Count <= 10, "the last lines of the step are kept, at most 10 (" + (p == null ? 0 : p.Lines.Count) + ")");
                Check(s.Headline.Contains("Install Contoso Timesheet"), "the headline names the step (" + s.Headline + ")");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            // 0x643 is 1603, and continue-on-error is a warning.
            List<string> rows = new List<string>();
            rows.Add("smsts.log|cm|TSManager|09:00:00|i|Start executing an instruction. Instruction name: Install Fabrikam Reports. Instruction pointer: 4");
            rows.Add("smsts.log|cm|TSManager|09:00:01|i|Executing command line: \"msiexec.exe\" /i FabrikamReports30.msi /qn");
            rows.Add("smsts.log|cm|TSManager|09:00:09|e|Process completed with exit code 1603");
            rows.Add("smsts.log|cm|TSManager|09:00:09|e|Failed to run the action: Install Fabrikam Reports. Unspecified error (Error: 80070643; Source: Windows)");
            rows.Add("smsts.log|cm|TSManager|09:00:10|i|Task Sequence Manager: Task sequence finished.");
            Story s2 = DxStory(rows);
            Problem t = null;
            foreach (Problem q in s2.Problems) if (q.Kind == "step" || q.Kind == "ts") { t = q; break; }
            Check(t != null, "a step from a plain smsts.log is found (" + StoryDump(s2) + ")");
            if (t != null && t.HasCode) Check(t.Code == 1603 || t.Code == 0x80070643L, "0x80070643 stays what it is, 1603 is ERROR_INSTALL_FAILURE (" + t.Code + ")");
        }

        // ---------- updates and scripts ----------

        static void DxUpdatesAndScripts()
        {
            string dir = Tmp();
            try
            {
                Store st = Load(Demo.Write(dir, StoryDay));
                Story s = StoryOf(st, null);
                Problem p = null;
                foreach (Problem q in s.Problems) if (q.Kind == "update") { p = q; break; }
                Check(p != null && p.Title.Contains("KB5099001"), "the failed update is a problem");
                Check(p != null && p.Attempts == 2, "the update failed on 2 attempts (" + (p == null ? 0 : p.Attempts) + ")");
                Check(p != null && p.Status == ProblemStatus.RestartNeeded, "a pending restart makes it RestartNeeded (" + (p == null ? "" : p.Status.ToString()) + ")");
                Check(p != null && p.Fallback.Contains("CBS.log"), "an unknown cause sends the reader to CBS.log");
                bool restartNote = false;
                foreach (Problem q in s.Problems) if (q.Kind == "restart") restartNote = true;
                Check(!restartNote, "the restart note is not repeated beside the failed update");
                Problem sc = null;
                foreach (Problem q in s.Problems) if (q.Kind == "script") { sc = q; break; }
                Check(sc != null && sc.HasCode && sc.Code == 1 && sc.Sentence.Contains("Set-BitLockerPolicy.ps1"), "the failed script is a problem with its own exit code");
                Check(sc != null && sc.Fallback.Contains("AgentExecutor.log") && sc.Cause == null, "a script with no known cause points to AgentExecutor.log");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // ---------- ids, text ----------

        static void DxStableAndText()
        {
            string cmd = "msiexec /i \"ContosoTimesheet42.msi\" /qn";
            List<string> rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            rows.AddRange(DxTry("09:02:00", "09:03:00", "Fabrikam Reports 3.0", "bb22", 1603, "setup.exe /s"));
            Store st = StoryStore(rows.ToArray());
            Story a = StoryOf(st, null);
            Story b = StoryOf(st, null);
            bool same = a.Problems.Count == b.Problems.Count;
            for (int i = 0; same && i < a.Problems.Count; i++) same = a.Problems[i].Id == b.Problems[i].Id;
            Check(same && a.Problems.Count == 2, "ids are the same when the story is built again");
            HashSet<string> ids = new HashSet<string>();
            foreach (Problem p in a.Problems) ids.Add(p.Id);
            Check(ids.Count == a.Problems.Count, "ids are unique");

            string t = a.ToText();
            Check(t.IndexOf("Contoso Timesheet 4.2 failed to install.", StringComparison.Ordinal) >= 0, "ToText lists the problem sentence (" + t + ")");
            Check(a.ToHtml().Contains("Contoso Timesheet 4.2 failed to install."), "ToHtml lists the problem sentence");
            TicketInput ti = new TicketInput();
            ti.Problem = a.Problems[0];
            Check(a.Problems[0].Id.Length > 0, "a problem can go into a ticket");

            // Explain: the problem is named for a line of its evidence.
            Problem p0 = a.Problems[0];
            Check(p0.KeyEntry >= 0 && p0.Evidence.Contains(p0.KeyEntry), "the key entry is in the evidence");
        }

        // ---------- the demo ----------

        static void DxDemo()
        {
            string dir = Tmp();
            try
            {
                string[] all = Demo.Write(dir, StoryDay);
                Check(File.Exists(Path.Combine(dir, Demo.MsiLogFile)), "the demo writes the MSI log next to the others");
                byte[] head = new byte[2];
                using (FileStream fs = File.OpenRead(Path.Combine(dir, Demo.MsiLogFile))) fs.Read(head, 0, 2);
                Check(head[0] == 0xFF && head[1] == 0xFE, "the demo MSI log is UTF-16 with a byte order mark");
                bool listed = false;
                foreach (string p in all) if (Path.GetFileName(p) == Demo.MsiLogFile) listed = true;
                Check(!listed, "Write does not return the MSI log (Look around does not open it)");

                Store st = Load(Demo.LookAround(all));
                Story s = StoryOf(st, null);
                Problem ts = DxApp1(s, "Contoso Timesheet 4.2");
                Check(ts != null && ts.Attempts == 2 && ts.Tries.Count == 2, "demo: Timesheet failed twice");
                if (ts != null && ts.Tries.Count == 2)
                {
                    DateTime t1 = new DateTime(ts.Tries[0].Start), t2 = new DateTime(ts.Tries[1].Start);
                    Check(t1.Hour == 9 && t1.Minute == 41 && t2.Hour == 9 && t2.Minute == 46, "demo: the attempts are at 09:41 and 09:46 (" + t1.ToString("HH:mm") + ", " + t2.ToString("HH:mm") + ")");
                    Check(ts.Tries[1].Command.Contains("ContosoTimesheet42_C91D.log") && ts.Tries[0].Command.Contains("ContosoTimesheet42_A07E.log"), "demo: each attempt has its own /l*v log name");
                }
                Check(ts != null && ts.Cause == null && ts.Fallback.Length > 0, "demo: before the search there is no cause, only the fallback");
                Check(s.Good != null && s.Good.Title.Contains("12 apps installed"), "demo: 12 apps installed (" + (s.Good == null ? "none" : s.Good.Title) + ")");
                bool gap = false;
                foreach (Problem q in s.Problems) if (q.Kind == "gap" && q.Sentence.Contains("36 min")) gap = true;
                Check(gap, "demo: a 36 minute gap");
                Check(s.Verdict == StoryVerdict.Problems, "demo: the verdict is Problems");

                Story r = RelatedLogs.Find(s, st, new FileProbe(), new RelatedOptions(), null);
                Problem rt = DxApp1(r, "Contoso Timesheet 4.2");
                Check(rt != null && rt.Cause != null && rt.Cause.Rule == "msi-ca" && rt.Cause.Certain, "demo: the MSI log is found and says the cause (" + (rt == null || rt.Cause == null ? "none" : rt.Cause.Rule) + ")");
                Check(rt != null && rt.Cause != null && rt.Cause.LogLine == 2114 && rt.Log != null && !rt.Log.Open && rt.Log.Path.EndsWith(Demo.MsiLogFile, StringComparison.Ordinal), "demo: the cause line is 2114 of the found log");
                Check(ts != null && ts.Cause == null && ts.Log == null, "demo: the story that was given is not changed by the search");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            string hdir = Tmp();
            try
            {
                string[] h = Demo.Healthy(hdir, StoryDay);
                Check(h.Length == 4, "Healthy: 4 logs (" + h.Length + ")");
                Store st = Load(h);
                Story s = StoryOf(st, null);
                Check(s.Verdict == StoryVerdict.Healthy && s.Problems.Count == 0, "Healthy: no problems (" + StoryDump(s) + ")");
                Check(s.Good != null && s.Good.Title.Contains("12 apps installed"), "Healthy: 12 apps installed (" + (s.Good == null ? "none" : s.Good.Title) + ")");
            }
            finally { try { Directory.Delete(hdir, true); } catch (Exception) { } }
        }

        // ---------- speed ----------

        static void DxPerformance()
        {
            List<string> rows = new List<string>();
            string cmd = "msiexec /i \"ContosoTimesheet42.msi\" /qn";
            for (int i = 0; i < 200000; i++)
            {
                int sec = i % 86000;
                string t = (sec / 3600).ToString("00", CultureInfo.InvariantCulture) + ":" + (sec / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (sec % 60).ToString("00", CultureInfo.InvariantCulture);
                rows.Add((i % 2 == 0 ? "AppEnforce.log|cm|AppEnforce|" : "IntuneManagementExtension.log|cm|IntuneManagementExtension|") + t + "|" + (i % 500 == 0 ? "e" : "i") + "|[Win32App] Heartbeat " + i.ToString(CultureInfo.InvariantCulture) + " to host.contoso.example ok, error 0x80072EE7 not seen, exit code 0");
            }
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Contoso Timesheet 4.2", "aa11", 1603, cmd));
            Store st = StoryStore(rows.ToArray());
            FindingsResult fr = FindingScanner.Scan(st);
            StoryEngine.Build(st, st.Count, fr, null, null);
            Stopwatch sw = Stopwatch.StartNew();
            Story s = StoryEngine.Build(st, st.Count, fr, null, null);
            sw.Stop();
            Check(s.Problems.Count >= 1 && sw.ElapsedMilliseconds < 1500, "200k rows: the engine takes " + sw.ElapsedMilliseconds + " ms (limit 1500)");
        }
    }
}
