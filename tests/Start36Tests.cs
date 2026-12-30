namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Reflection;
    using System.Text;
    using System.Threading;
    using System.Windows.Forms;

    // 3.6: Check this PC, and the small changes to the start page and What happened.
    static partial class Program
    {
        static void Start36Tests()
        {
            string root = Path.Combine(Path.GetTempPath(), "lv36-" + Guid.NewGuid().ToString("N"));
            try
            {
                Check36Patterns();
                Check36Plan(Path.Combine(root, "plan"));
                Check36Cut(Path.Combine(root, "cut"));
                Check36Texts();
                Check36CommandLineAndEvents();
                Check36NotesInMoreText();
                Check36Counting();
                Check36EmptyLogFills(Path.Combine(root, "tail"));
                Check36OpensAfterRefresh();
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (Exception) { }
            }
        }

        static void Check36Patterns()
        {
            List<string> p = CheckPc.Patterns();
            Check(p.Count > 10 && !p.Exists(delegate (string s) { return s.EndsWith(".etl") || EventLogs.IsChannel(s); }), "36: the check reads no ETL traces and none of the views' event logs");
            Check(p.Exists(delegate (string s) { return s.EndsWith(@"AppEnforce*.lo_"); }) && CheckPc.Channels.Length == 2, "36: rolled ConfigMgr logs are looked for, and System and Application");
        }

        static CheckEnv Check36Env(string root)
        {
            CheckEnv e = new CheckEnv();
            e.Env = ViewTree(root);
            e.Env.Channel = delegate (string s) { return false; };
            return e;
        }

        static bool Check36Has(List<string> paths, string name)
        {
            return paths.Exists(delegate (string s) { return Path.GetFileName(s) == name; });
        }

        static void Check36Plan(string root)
        {
            string ccm = Path.Combine(Path.Combine(Path.Combine(root, "Windows"), "CCM"), "Logs");
            string cbs = Path.Combine(Path.Combine(Path.Combine(root, "Windows"), "Logs"), "CBS");
            const int day = 24 * 60;
            ViewTouch(ccm, "AppEnforce.log", 5);
            ViewTouch(ccm, "AppEnforce-20261201.log", 2 * day);
            ViewTouch(ccm, "AppEnforce.lo_", 3 * day);
            ViewTouch(ccm, "AppEnforce-20261001.log", 8 * day);
            ViewTouch(ccm, "CAS.log", 30 * day);
            ViewTouch(cbs, "CBS.log", 60);

            CheckRun r = CheckPc.Plan(Check36Env(root));
            Check(r.Paths.Count == 4 && Check36Has(r.Paths, "AppEnforce.lo_") && !Check36Has(r.Paths, "AppEnforce-20261001.log") && !Check36Has(r.Paths, "CAS.log"),
                "36: only logs written in the last 7 days are read, rolled parts too (" + r.Paths.Count + ")");
            Check(!r.Incomplete, "36: nothing was missed");

            CheckEnv two = Check36Env(root);
            two.MaxFiles = 2;
            r = CheckPc.Plan(two);
            Check(r.Paths.Count == 2 && Check36Has(r.Paths, "AppEnforce.log") && Check36Has(r.Paths, "CBS.log") && r.LeftOut.Count == 2 && r.Incomplete,
                "36: with a cap the current log of each kind comes first, and the rest is named");
            CheckEnv small = Check36Env(root);
            small.MaxBytes = 2;
            r = CheckPc.Plan(small);
            Check(r.Paths.Count == 2 && r.LeftOut.Count == 2, "36: the total size is capped");

            CheckEnv refused = Check36Env(root);
            refused.Readable = delegate (string p) { return Path.GetFileName(p) != "CBS.log"; };
            refused.List = delegate (string dir, string pattern)
            {
                if (dir.Contains("IntuneManagementExtension")) throw new UnauthorizedAccessException();
                return CheckPc.ListFiles(dir, pattern);
            };
            r = CheckPc.Plan(refused);
            Check(r.RefusedFiles.Count == 1 && r.RefusedFolders.Count == 1 && !Check36Has(r.Paths, "CBS.log") && r.Incomplete, "36: a refused log and a refused folder are counted, not read");
            Check(CheckPc.RefusedText(r) == "1 log and 1 log folder need administrator rights.", "36: the refused line (" + CheckPc.RefusedText(r) + ")");

            CheckEnv none = Check36Env(Path.Combine(root, "nothing"));
            r = CheckPc.Plan(none);
            Check(r.Paths.Count == 0 && CheckPc.NothingText(r) == "No logs with lines from the last 7 days were found on this PC.", "36: none found (" + CheckPc.NothingText(r) + ")");
            none.Env.Channel = delegate (string s) { return true; };
            r = CheckPc.Plan(none);
            Check(r.Paths.Count == 2 && r.Paths[0] == "evt:System" && r.Paths[1] == "evt:Application", "36: the two event logs");
        }

        static string Check36Line(DateTime t, string message)
        {
            return "<![LOG[" + message + "]LOG]!><time=\"" + t.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + ".000+000\" date=\"" + t.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture) +
                "\" component=\"CcmExec\" context=\"\" type=\"1\" thread=\"1\" file=\"\">\r\n";
        }

        static void Check36Cut(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "CcmExec.log");
            DateTime now = DateTime.Now;
            File.WriteAllText(path, Check36Line(now.AddDays(-20), "Old failure with error 0x80070005") + Check36Line(now.AddDays(-8), "Also old") +
                Check36Line(now.AddDays(-6), "Recent line") + Check36Line(now.AddMinutes(-5), "Newest line"), new UTF8Encoding(false));
            Store st = new Store();
            LogSource src = new LogSource(path, 0);
            src.NotBefore = now.AddDays(-CheckPc.Days).Ticks;
            st.Sources.Add(src);
            Loader.ReadAll(st, src, new LoadToken(), delegate (long p) { });
            st.BuildOrder();
            Check(st.Count == 2 && st.Msg[0] == "Recent line" && st.SevCount[3] == 0, "36: rows older than 7 days are not loaded (" + st.Count + ")");
            Story s = StoryEngine.Build(st, st.Count, FindingScanner.Scan(st), null, null);
            Check(s.Verdict == StoryVerdict.Healthy, "36: an old error does not reach What happened");
            src.Dispose();

            Store all = new Store();
            LogSource whole = new LogSource(path, 0);
            all.Sources.Add(whole);
            Loader.ReadAll(all, whole, new LoadToken(), delegate (long p) { });
            Check(all.Count == 4, "36: without a check every row is loaded");
            whole.Dispose();

            // Part stores, as a merged load uses them, keep the cut too.
            Store part = new Store();
            LogSource cut = new LogSource("x.log", 0);
            cut.NotBefore = 100;
            part.Add(cut, "before", 50, 0, 1, -1, -1, -1);
            part.Add(cut, "a line under it", Store.NoTime, 0, 1, -1, -1, -1);
            part.Add(cut, "after", 150, 0, 1, -1, -1, -1);
            part.Add(cut, "a line under that", Store.NoTime, 0, 1, -1, -1, -1);
            Check(part.Count == 2 && part.Msg[1] == "a line under that", "36: a line without a time goes with the line above it");
        }

        static void Check36Texts()
        {
            CheckRun r = new CheckRun();
            r.Read = 12;
            Check(CheckPc.HealthyHeadline(r) == "No problems found in 12 logs from the last 7 days.", "36: no problems names the period (" + CheckPc.HealthyHeadline(r) + ")");
            Check(CheckPc.Line(r) == "This PC, the last 7 days: 12 logs read. Older lines are not loaded.", "36: the line over the list");
            r.RefusedFiles.Add("a.log");
            r.RefusedFiles.Add("b.log");
            Check(CheckPc.HealthyHeadline(r) == "No problems in the 12 logs that could be read from the last 7 days. Not all logs were checked.", "36: with refused logs it is not an all-clear");
            Check(CheckPc.Line(r).EndsWith(" 2 logs need administrator rights."), "36: the line says how many need rights (" + CheckPc.Line(r) + ")");
            Check(CheckPc.NothingText(r).Contains("were read on this PC. 2 logs need administrator rights."), "36: nothing read, and why");
            CheckRun stopped = new CheckRun();
            stopped.Read = 1;
            stopped.Stopped = true;
            Check(CheckPc.HealthyHeadline(stopped).EndsWith("Reading was stopped early."), "36: a stopped check says so");

            CheckBar bar = new CheckBar();
            bar.Width = 700;
            bar.Set(CheckPc.Line(r), true, false);
            Check(bar.OffersRestart && !bar.OffersBrowse && bar.Height >= Dpi.S(36), "36: the bar offers the restart");
            int one = bar.Height;
            bar.Width = 380;
            Check(bar.Height > one, "36: a long line wraps in a narrow window");
        }

        static void Check36CommandLineAndEvents()
        {
            StartOptions o = StartOptions.Parse(new string[] { "--check-pc" });
            Check(o.CheckPc && o.Ignored.Count == 0 && o.Paths.Length == 0, "36: --check-pc is an option");
            Check(!StartOptions.Parse(new string[0]).CheckPc, "36: no check by itself");
            int listed = 0, keys = 0;
            foreach (string[] a in HelpTexts.CommandLine) if (a[0] == "--check-pc") listed++;
            foreach (string[] a in HelpTexts.Shortcuts) if (a[0] == "Ctrl+E") keys++;
            Check(listed == 1 && keys == 1, "36: Help lists --check-pc and Ctrl+E");
            Check(EventLogs.Query(5, long.MinValue) == "*[System[EventRecordID>5]]", "36: live events as before");
            long t = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc).ToLocalTime().Ticks;
            Check(EventLogs.Query(0, t) == "*[System[TimeCreated[@SystemTime>='2026-12-24T12:00:00.000Z']]]", "36: the 7 days are in the event query (" + EventLogs.Query(0, t) + ")");
            Check(EventLogs.Query(9, t).StartsWith("*[System[EventRecordID>9 and TimeCreated["), "36: and stay there while Live is on");
        }

        static void Check36Counting()
        {
            CheckRun r = new CheckRun();
            List<LogSource> open = new List<LogSource>();
            foreach (string name in new string[] { "a.log", "b.log", "c.log" })
            {
                r.Paths.Add(name);
                LogSource src = new LogSource(name, open.Count);
                src.Started = name != "c.log";
                open.Add(src);
            }
            r.Count(open, true);
            Check(r.Read == 2 && r.Stopped, "36: a log that Stop left unread is not counted as read (" + r.Read + ")");
            // A later merge loads with nothing stopped; what Stop left unread is still unread.
            r.Count(open, false);
            Check(r.Read == 2 && r.Stopped && r.Incomplete, "36: a stopped check stays stopped after a merge");
            open[2].Started = true;
            r.Count(open, false);
            Check(r.Read == 3 && !r.Stopped, "36: all read is not stopped");
            open[1].Partial = true;
            r.Count(open, false);
            Check(r.Stopped, "36: a log read in part keeps the check stopped");

            Check(r.Holds(open), "36: only the logs of the check are open");
            open.Add(new LogSource("other.log", 3));
            Check(!r.Holds(open), "36: a merged file is not told as this PC's last 7 days");

            CheckRun big = new CheckRun();
            big.LeftOut.Add("CBS.log");
            Check(CheckPc.NothingText(big).Contains("were read on this PC. Left out"), "36: a log left out is not told as not found (" + CheckPc.NothingText(big) + ")");
        }

        static void Check36EmptyLogFills(string root)
        {
            Directory.CreateDirectory(root);
            string path = Path.Combine(root, "CcmExec.log");
            File.WriteAllText(path, "");
            Store st = new Store();
            LogSource src = new LogSource(path, 0);
            src.NotBefore = DateTime.Now.AddDays(-CheckPc.Days).Ticks;
            st.Sources.Add(src);
            Loader.ReadAll(st, src, new LoadToken(), delegate (long p) { });
            File.WriteAllText(path, Check36Line(DateTime.Now, "First line"), new UTF8Encoding(false));
            Check(TailCheck.Look(src) == TailState.Reload, "36: an empty log of a check that gets text is read again from the start");
            src.Dispose();
        }

        // The view is drawn again when a filter changes or a load ends; the check that was asked for still opens.
        static void Check36OpensAfterRefresh()
        {
            BindingFlags any = BindingFlags.Instance | BindingFlags.NonPublic;
            using (MainForm f = new MainForm(new string[0]))
            {
                IntPtr handle = f.Handle;
                typeof(MainForm).GetField("checkPlan", any).SetValue(f, (Func<CheckRun>)delegate
                {
                    CheckRun made = new CheckRun();
                    made.LeftOut.Add("CBS.log");
                    return made;
                });
                typeof(MainForm).GetMethod("CheckThisPc", any).Invoke(f, null);
                FieldInfo view = typeof(MainForm).GetField("viewGen", any);
                view.SetValue(f, (int)view.GetValue(f) + 1);
                FieldInfo planning = typeof(MainForm).GetField("checkPlanning", any);
                for (int k = 0; k < 500 && (bool)planning.GetValue(f); k++) { Application.DoEvents(); Thread.Sleep(10); }
                CheckBar bar = (CheckBar)typeof(MainForm).GetField("checkBar", any).GetValue(f);
                Check(handle != IntPtr.Zero && bar.Message.StartsWith("No logs with lines", StringComparison.Ordinal), "36: a refresh of the view does not drop the check (" + bar.Message + ")");
            }
        }

        static void Check36NotesInMoreText()
        {
            Story s = new Story();
            s.Verdict = StoryVerdict.Warnings;
            for (int k = 0; k < 6; k++) s.Problems.Add(TestProblem("code|0x8000" + k, "0x8000" + k + " failed \u2014 9 times", new DateTime(2026, 12, 21, 9, k, 0).Ticks));
            s.Problems[5].Severity = FactSeverity.Info;
            s.Problems[4].Members = 3;
            StoryPanel p = new StoryPanel();
            p.Width = 900;
            p.MaxHeight = Dpi.S(130);
            p.SetStory(s, false);
            p.SetCollapsed(false);
            int shown = p.VisibleCount;
            int bad = 5 - shown + 2;
            Check(shown > 0 && shown < 5 && p.MoreText == "and " + bad + " more problems and warnings, plus 1 note", "36: hidden rows are counted as the headline counts them (" + shown + " shown: " + p.MoreText + ")");
        }
    }
}
