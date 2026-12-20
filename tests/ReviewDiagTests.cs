namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Checks of the diagnosis: the cause nearest to the failure, custom action codes, product codes,
    // paths from install commands, case folders, AppDiscovery lines, Live and the card. Made-up names only.
    static partial class Program
    {
        static void ReviewDiagTests()
        {
            RvNearestCause();
            RvCustomActionCode();
            RvProductCode();
            RvLogArgPaths();
            RvCaseFolders();
            RvDiscoveryOnlyWhenOne();
            RvCarry();
            RvPin();
            RvSmallText();
            RvRelatedSetting();
        }

        static void RvNearestCause()
        {
            // A custom action that may fail failed first; the install went on, then Error 1925 stopped it.
            List<string> lines = new List<string>();
            lines.Add("Action start 9:40:00: CheckOptional.");
            lines.Add("CustomAction CheckOptional returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)");
            lines.Add("Action ended 9:40:01: CheckOptional. Return value 1.");
            lines.Add("Action start 9:46:07: InstallValidate.");
            lines.Add("MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 1925. You do not have sufficient privileges to complete this installation for all users of the machine.");
            CauseHit h = CauseRules.Match(lines);
            Check(h != null && h.Rule.Id == "msi-1925" && h.Index == 4, "review: the error nearest to the failure is the cause, not one the install got past (" + (h == null ? "none" : h.Rule.Id) + ")");

            // The custom action line and the Error 1722 it caused, twice as Windows Installer writes it: one cause, msi-ca.
            lines = new List<string>();
            lines.Add("Action start 9:46:07: CheckRuntime.");
            lines.Add("CustomAction CheckRuntime returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)");
            lines.Add("MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 1722. There is a problem with this Windows Installer package. Action CheckRuntime, location: C:\\Windows\\Installer\\MSI1A2B.tmp, command: /check");
            lines.Add("Error 1722. There is a problem with this Windows Installer package. Action CheckRuntime, location: C:\\Windows\\Installer\\MSI1A2B.tmp, command: /check");
            h = CauseRules.Match(lines);
            if (h != null) CauseRules.Describe(h, lines, "CheckRuntime");
            Check(h != null && h.Rule.Id == "msi-ca" && h.Index == 1 && h.Text.Contains("Error 1722"), "review: Error 1722 after a custom action's code is told by msi-ca (" + (h == null ? "none" : h.Rule.Id + " " + h.Text) + ")");

            // An Error 1722 with no custom action line near it stays msi-1722.
            lines = new List<string>();
            lines.Add("Action start 9:46:07: RunHelper.");
            lines.Add("MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 1722. There is a problem with this Windows Installer package. Action RunHelper, location: C:\\Program Files\\Fabrikam\\helper.exe, command: /x");
            h = CauseRules.Match(lines);
            Check(h != null && h.Rule.Id == "msi-1722", "review: Error 1722 alone is msi-1722");

            // Through the scanner: the log of an install that got past one custom action and failed on a service.
            string log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", true,
                "Action start 9:40:00: CheckOptional.",
                "CustomAction CheckOptional returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)",
                "Action ended 9:40:01: CheckOptional. Return value 1.",
                "Action start 9:46:07: StartServices.",
                "MSI (s) (A8:5C) [09:46:08:120]: Product: Fabrikam Reports 3.0 -- Error 1920. Service 'Fabrikam Report Service' (FabrikamReports) failed to start. Verify that you have sufficient privileges to start system services.",
                "Action ended 9:46:08: StartServices. Return value 3.");
            MsiVerdict v = DxScan(DxUtf16(log));
            Check(v.Hit != null && v.Hit.Rule.Id == "msi-1920" && v.Hit.Text.Contains("Fabrikam Report Service") && v.Hit.Text.Contains("StartServices"), "review: the service that failed is the cause (" + (v.Hit == null ? "none" : v.Hit.Text) + ")");

            // A deferred action failed with no known error: the Return value 3 line names InstallFinalize, the action is the one the script ran.
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", true,
                "Action start 9:46:07: InstallFinalize.",
                "MSI (s) (A8:5C) [09:46:07:300]: Executing op: ActionStart(Name=RegisterFabrikamAddin,Description=Registering,)",
                "MSI (s) (A8:5C) [09:46:07:310]: Executing op: CustomActionSchedule(Action=RegisterFabrikamAddin,ActionType=3073,Source=BinaryData,Target=Register,)",
                "Action ended 9:46:08: InstallFinalize. Return value 3.");
            v = DxScan(DxUtf16(log));
            Check(v.Failed && v.Hit == null && v.Action == "RegisterFabrikamAddin", "review: a deferred action is named, not the script that ran it (" + v.Action + ")");
        }

        static void RvCustomActionCode()
        {
            // A program run as a custom action ends with its own code: 1 is not the Windows meaning of 1.
            List<string> lines = new List<string>();
            lines.Add("Action start 9:46:07: RunSetupHelper.");
            lines.Add("CustomAction RunSetupHelper returned actual error code 1 (note this may not be 100% accurate if translation happened inside sandbox)");
            CauseHit h = CauseRules.Match(lines);
            if (h != null) CauseRules.Describe(h, lines, "RunSetupHelper");
            string winMeaning = StoryText.ExitMeaning(1);
            Check(h != null && h.Rule.Id == "msi-ca" && h.Text.Contains("RunSetupHelper") && h.Text.Contains("own code"), "review: a custom action's own code is called its own code (" + (h == null ? "none" : h.Text) + ")");
            Check(h != null && (winMeaning == null || !h.Text.Contains(winMeaning)), "review: the Windows meaning of 1 is not given for a custom action (" + (h == null ? "" : h.Text) + ")");

            // 1603 from a custom action is a Windows Installer code and keeps its meaning.
            lines[1] = "CustomAction CheckRuntime returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)";
            h = CauseRules.Match(lines);
            if (h != null) CauseRules.Describe(h, lines, "CheckRuntime");
            string m1603 = StoryText.ExitMeaning(1603);
            Check(h != null && m1603 != null && h.Text.Contains(m1603), "review: 1603 from a custom action keeps its meaning (" + (h == null ? "none" : h.Text) + ")");
            Check(CauseRules.InstallerCode(1602) && CauseRules.InstallerCode(1603) && !CauseRules.InstallerCode(1) && !CauseRules.InstallerCode(2), "review: installer codes are the 16xx block");
        }

        static void RvProductCode()
        {
            string log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", false,
                "MSI (c) (F4:10) [09:46:03:201]: PROPERTY CHANGE: Adding ProductCode property. Its value is '{1a2b3c4d-0000-4111-8222-333344445555}'.",
                "Action ended 9:46:08: INSTALL. Return value 1.");
            MsiVerdict v = DxScan(DxUtf16(log));
            Check(v.ProductCode == "{1A2B3C4D-0000-4111-8222-333344445555}" && v.ProductCodeLine > 0, "review: the product code is read from the PROPERTY CHANGE line (" + v.ProductCode + ")");
            log = DxMsi("C:\\Windows\\ccmcache\\2\\Fabrikam.msi", "Fabrikam Reports 3.0", false,
                "Property(S): ProductCode = {9F8E7D6C-0000-4111-8222-333344445555}",
                "Action ended 9:46:08: INSTALL. Return value 1.");
            v = DxScan(DxUtf16(log));
            Check(v.ProductCode == "{9F8E7D6C-0000-4111-8222-333344445555}", "review: the product code is read from the property list (" + v.ProductCode + ")");
        }

        static void RvLogArgPaths()
        {
            Check(MsiMatch.SafeLogArg("C:\\Windows\\Temp\\CTS42.log"), "review: a full local path to a log may be read");
            Check(MsiMatch.SafeLogArg("D:/Logs/install.txt"), "review: a text file with forward slashes may be read");
            Check(!MsiMatch.SafeLogArg("CTS42.log"), "review: a relative path is never read (it would be LogVice's own folder)");
            Check(!MsiMatch.SafeLogArg("..\\..\\x.log") && !MsiMatch.SafeLogArg("C:\\Windows\\..\\Users\\x.log"), "review: a path with .. is never read");
            Check(!MsiMatch.SafeLogArg("\\\\FS01\\share\\x.log") && !MsiMatch.SafeLogArg("\\\\?\\C:\\x.log"), "review: network and device paths are never read");
            Check(!MsiMatch.SafeLogArg("C:\\Windows\\System32\\config\\SAM") && !MsiMatch.SafeLogArg("C:\\x.exe"), "review: only log and text files");
            Check(!MsiMatch.SafeLogArg("%TEMP%\\x.log") && !MsiMatch.SafeLogArg("C:\\a\\b.log:stream"), "review: variables and streams are not paths to read");

            // Live logs of this PC with a relative /l*v path: the path is not looked up.
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore("C:\\Windows\\CCM\\Logs", "CTS42.log");
            Story s = StoryOf(st, null);
            FakeProbe fp = new FakeProbe();
            fp.Add("CTS42.log", RlMsi("C:\\Windows\\ccmcache\\4f\\Other.msi", "Other Product", RlErrFor("Other Product")), inWin);
            Problem p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null && !fp.Opened.Contains("CTS42.log"), "review: a relative /l*v path from a live log is not opened");
        }

        static void RvCaseFolders()
        {
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            // A log at the root of a drive: the drive is not walked.
            Store st = RlStore("E:", "");
            Story s = StoryOf(st, null);
            FakeProbe fp = new FakeProbe();
            fp.Add("E:\\Users\\ana\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            RelatedLogs.Find(s, st, fp, RlOpt(), null);
            bool root = false;
            foreach (string l in fp.Listed) if (MsiMatch.Norm(l).Length <= 3) root = true;
            Check(!root && fp.Opened.Count == 0, "review: the root of a drive is not searched (" + string.Join(",", fp.Listed.ToArray()) + ")");

            // A log of Windows that is not one of the live log folders (Panther): the Windows folder is not walked.
            st = RlStore("C:\\Windows\\Panther", "");
            s = StoryOf(st, null);
            Check(!RelatedLogs.IsLive(st, fp), "review: Panther is not a live log folder");
            fp = new FakeProbe();
            fp.Add("C:\\Windows\\Panther\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            RelatedLogs.Find(s, st, fp, RlOpt(), null);
            Check(fp.Listed.Count == 0 && fp.Opened.Count == 0, "review: a system folder is not searched as a case folder (" + string.Join(",", fp.Listed.ToArray()) + ")");

            // A file that can't be read part way does not stop the search or throw.
            st = RlStore("D:\\Cases\\CONTOSO-LT0417", "");
            s = StoryOf(st, null);
            fp = new FakeProbe();
            fp.Add("D:\\Cases\\CONTOSO-LT0417\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            fp.OnOpen = delegate { throw new IOException("locked"); };
            bool threw = false;
            Story r = null;
            try { r = RelatedLogs.Find(s, st, fp, RlOpt(), null); }
            catch (Exception) { threw = true; }
            Check(!threw && r != null, "review: a file that throws while it is read is passed over");
        }

        static void RvDiscoveryOnlyWhenOne()
        {
            // ConfigMgr: the installer said 0 and the app was not detected. AppDiscovery.log looked for two product codes at the time.
            List<string> rows = new List<string>();
            string app = DxApp("Northwind Notes 2.1", "cc33");
            rows.Add(Enf("09:30:00", "+++ Starting Install enforcement for " + app, "i"));
            rows.Add(Enf("09:30:00", "    Command line: msiexec /i \"NorthwindNotes21.msi\" /qn", "i"));
            rows.Add(Enf("09:30:20", "    Process 6944 terminated with exitcode: 0", "i"));
            rows.Add(Enf("09:30:21", "    +++ Application not discovered. [AppDT Id: " + DxScope + "/DeploymentType_cc33]", "i"));
            rows.Add(Enf("09:30:22", "++++++ App enforcement completed (22 seconds) for App DT \"Northwind Notes 2.1\" [" + DxScope + "/DeploymentType_cc33], Revision: 3, User SID: ] ++++++", "e"));
            rows.Add("AppDiscovery.log|cm|AppDiscovery|09:30:21|i|    +++ MSI application not discovered [MSI Product Code: {7E3F4A5B-6C7D-4E8F-9A01-B2C3D4E5F607}, MSI Product version: ]");
            rows.Add("AppDiscovery.log|cm|AppDiscovery|09:30:21|i|    +++ MSI application not discovered [MSI Product Code: {11111111-2222-4333-8444-555555555555}, MSI Product version: ]");
            Story s = StoryOf(StoryStore(rows.ToArray()), null);
            Problem p = DxApp1(s, "Northwind Notes 2.1");
            Check(p != null && p.Status == ProblemStatus.NotDetected, "review: the ConfigMgr app is not detected (" + StoryDump(s) + ")");
            Check(p != null && p.RuleProductCode.Length == 0, "review: two product codes in AppDiscovery.log at the time: neither is taken as the app's (" + (p == null ? "" : p.RuleProductCode) + ")");
            rows.RemoveAt(rows.Count - 1);
            s = StoryOf(StoryStore(rows.ToArray()), null);
            p = DxApp1(s, "Northwind Notes 2.1");
            Check(p != null && p.RuleProductCode == "{7E3F4A5B-6C7D-4E8F-9A01-B2C3D4E5F607}", "review: one product code at the time is the app's (" + (p == null ? "" : p.RuleProductCode) + ")");
        }

        static void RvCarry()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore(folder, "");
            Story s = StoryOf(st, null);
            FakeProbe fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            Story found = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            // Live: the engine builds the story again from the same rows.
            Story again = StoryOf(st, null);
            Check(RlProblem(again).Cause == null, "review: a new engine story has no cause of its own");
            int n = RelatedLogs.Carry(found, again);
            Problem p = RlProblem(again);
            Check(n == 1 && p.Cause != null && p.Cause.Rule == "msi-1722" && p.Log != null && p.Fallback.Length == 0, "review: Live keeps what the search found for an unchanged problem (" + n + ")");
            Check(p.Cause != RlProblem(found).Cause, "review: the carried cause is a copy");
            // Another attempt came in: what was found is not carried.
            List<string> rows = new List<string>();
            rows.AddRange(RlTry(folder, "09:41:00", "09:41:30", "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            rows.AddRange(RlTry(folder, "09:46:00", "09:46:30", "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            rows.AddRange(RlTry(folder, "09:55:00", "09:55:30", "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            Story more = StoryOf(StoryStore(rows.ToArray()), null);
            Check(RelatedLogs.Carry(found, more) == 0 && RlProblem(more).Cause == null, "review: a problem with a new attempt is searched again, not carried");
        }

        static void RvPin()
        {
            // The installer log was found by its MSI name and the time of the file (its date, 12/5/2026, can be read two ways),
            // and then opened from the card. The engine alone can't link it again; the pin keeps the cause with the app.
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            string msiPath = folder + "\\MSI4ab12.log";
            List<string> rows = new List<string>();
            rows.AddRange(RlTry(folder, "09:46:00", "09:46:30", "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            rows.Add(msiPath + "|plain|msi||i|=== Verbose logging started: 12/5/2026  9:46:02  Build type: SHIP UNICODE 5.00.10011.00  Calling process: C:\\Windows\\system32\\msiexec.exe ===");
            rows.Add(msiPath + "|plain|msi||i|******* Product: C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi");
            rows.Add(msiPath + "|plain|msi||i|Action start 9:46:07: InstallValidate.");
            rows.Add(msiPath + "|plain|msi||e|MSI (s) (A8:5C) [09:46:08:120]: Product: Contoso Timesheet 4.2 -- Error 1925. You do not have sufficient privileges to complete this installation for all users of the machine.");
            rows.Add(msiPath + "|plain|msi||i|Action ended 9:46:08: InstallValidate. Return value 3.");
            rows.Add(msiPath + "|plain|msi||e|MSI (s) (A8:5C) [09:46:10:003]: Product: Contoso Timesheet 4.2 -- Installation operation failed.");
            rows.Add(msiPath + "|plain|msi||i|MSI (s) (A8:5C) [09:46:10:010]: MainEngineThread is returning 1603");
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            Problem app = RlProblem(s);
            Problem msi = null;
            foreach (Problem q in s.Problems) if (q.Kind == "msi") msi = q;
            Check(app != null && app.Cause == null && msi != null, "review: without the pin the open log is a problem of its own (" + StoryDump(s) + ")");
            bool pinned = RelatedLogs.Pin(s, msiPath, app == null ? "" : app.Id, "it is the log of the same MSI file, written while the install ran");
            app = RlProblem(s);
            msi = null;
            foreach (Problem q in s.Problems) if (q.Kind == "msi") msi = q;
            Check(pinned && app.Cause != null && app.Cause.Rule == "msi-1925" && app.Cause.Entry >= 0 && app.Log != null && app.Log.Open && msi == null, "review: the pinned log keeps its cause on the app, on the open line (" + StoryDump(s) + ")");
            Check(app.KeyEntry == app.Cause.Entry && app.Fallback.Length == 0, "review: Show the lines goes to the cause line");
            Check(!RelatedLogs.Pin(s, folder + "\\Other.log", app.Id, ""), "review: a log that is not open is not pinned");
        }

        static void RvSmallText()
        {
            // The task sequence command does not keep smsts.log's " with options (0, 4)".
            string dir = Tmp();
            try
            {
                Store st = Load(Demo.WriteTs(dir));
                Story s = StoryOf(st, null);
                Problem ts = null;
                foreach (Problem q in s.Problems) if (q.Kind == "ts") { ts = q; break; }
                Check(ts != null && ts.Command.EndsWith("CTS42.log", StringComparison.Ordinal) && ts.Command.IndexOf("with options", StringComparison.Ordinal) < 0, "review: the step's command is the command only (" + (ts == null ? "" : ts.Command) + ")");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            // A command that already writes a verbose log is not told to add one.
            Store st2 = RlStore("D:\\Cases\\CONTOSO-LT0417", "C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log");
            Problem p = RlProblem(StoryOf(st2, null));
            bool add = false;
            foreach (string c in p.Checks) if (c.IndexOf("Add /l*v", StringComparison.OrdinalIgnoreCase) >= 0) add = true;
            Check(p != null && !add, "review: no 'add /l*v' advice when the command has /l*v (" + string.Join(" | ", p.Checks.ToArray()) + ")");

            // The detection rule and the 'Also' line are in the ticket text and in the story's text.
            Problem q2 = new Problem();
            q2.Sentence = "Northwind Notes 2.1 installed, but was not detected afterwards.";
            q2.Rule = "Detection rule: file notes.exe in C:\\Program Files\\Northwind\\Notes";
            q2.Also = "Also: a download error happened 4 min before (0x80072EE7).";
            string t = ProblemText.Ticket(q2, null);
            Check(t.Contains("notes.exe") && t.Contains("Also:"), "review: the ticket has the rule and the Also line");
            string html = ProblemText.Html(q2, null);
            Check(!html.Contains("<script") , "review: the HTML of a problem is escaped");
            q2.Sentence = "<script>x</script>";
            Check(!ProblemText.Html(q2, null).Contains("<script>"), "review: problem text with markup is escaped in HTML");
        }

        static void RvRelatedSetting()
        {
            SettingDef d = null;
            foreach (SettingDef x in SettingsCatalog.Search("related logs")) if (x.Id == "relatedlogs") d = x;
            Check(d != null && d.Page == SettingsCatalog.List && d.Defaults[0] == "1" && d.Keys[0] == "RelatedLogs", "Look for related logs is on the Log list page and on by default");
            MemorySettingStore store = new MemorySettingStore();
            Check(ReadingPolicy.RelatedLogsAllowed(null, store), "the search for related logs is allowed by default");
            store.Set("RelatedLogs", "0");
            Check(!ReadingPolicy.RelatedLogsAllowed(null, store), "the setting turns the search off");
            Check(Array.IndexOf(UsageNames.Counters, "related_found") >= 0, "related_found is in the fixed counter list");
        }
    }
}
