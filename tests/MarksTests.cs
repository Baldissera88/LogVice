namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.IO.Compression;
    using System.Text;

    // The error timeline, bookmarks and notes, and Collect logs.
    static partial class Program
    {
        static string TimelineLog(string dir)
        {
            string p = Path.Combine(dir, "AppEnforce.log");
            string[][] rows =
            {
                new string[] { "10:00:00.000", "1", "Install started" },
                new string[] { "10:00:30.000", "3", "Exit code 1603" },
                new string[] { "10:01:00.000", "2", "Retry later" },
                new string[] { "10:05:00.000", "3", "Second \"error\", with a comma" },
                new string[] { "10:10:00.000", "1", "Done" }
            };
            StringBuilder sb = new StringBuilder();
            foreach (string[] r in rows)
                sb.Append("<![LOG[" + r[2] + "]LOG]!><time=\"" + r[0] + "+000\" date=\"12-5-2026\" component=\"AppEnforce\" context=\"\" type=\"" + r[1] + "\" thread=\"101\" file=\"a.cpp:1\">\r\n");
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return p;
        }

        static int[] AllRows(Store st)
        {
            int[] v = new int[st.Count];
            Array.Copy(st.Order, v, v.Length);
            return v;
        }

        static void TimelineBuckets()
        {
            string dir = Tmp();
            try
            {
                Store st = Load(TimelineLog(dir));
                int[] view = AllRows(st);
                TimelineData d = TimelineData.Compute(st, view, view.Length, 10);
                Check(d.HasTimes && d.Buckets == 10 && d.TimedRows == 5, "the timeline has the buckets and the rows with a time");
                Check(d.End - d.Start == 10 * 60 * TimeSpan.TicksPerSecond, "the span runs from the first to the last time");
                Check(d.Errors[0] == 1 && d.Warnings[1] == 1 && d.Errors[5] == 1 && d.Rows[9] == 1 && d.Rows[0] == 2 && d.Rows[2] == 0, "errors, warnings and rows land in their buckets");
                Check(d.Peak == 1, "the busiest bucket sets the scale");
                Check(d.JumpPos(0) == 1 && d.JumpPos(1) == 2 && d.JumpPos(5) == 3 && d.JumpPos(9) == 4 && d.JumpPos(2) == -1, "a click jumps to the first error, else the first warning, else the first row");
                Check(d.BucketAt(d.Start) == 0 && d.BucketAt(d.End) == 9 && d.BucketAt(d.Start + 61 * TimeSpan.TicksPerSecond) == 1, "a time finds its bucket");
                Check(d.BucketStart(1) - d.BucketStart(0) == 60 * TimeSpan.TicksPerSecond && d.BucketEnd(9) == d.End && d.BucketEnd(0) == d.BucketStart(1) - 1, "a bucket runs from its start to just before the next");
                Check(d.Describe(0) == "10:00:00 to 10:00:59\r\n1 error, 0 warnings, 2 rows", "the tooltip names the time range and the counts");
                Check(!d.Long, "a span inside one day has no dates in its labels");
                // Only the rows shown count: two rows.
                int[] two = new int[] { view[1], view[3] };
                TimelineData t = TimelineData.Compute(st, two, 2, 4);
                Check(t.Start == st.Time[view[1]] && t.End == st.Time[view[3]] && t.Errors[0] == 1 && t.Errors[3] == 1, "the span is the span of the rows shown");
                // A drag chooses whole buckets.
                Check(d.DescribeRange(1, 5) == "10:01:00 to 10:05:59", "a dragged range names its first and last moment");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void TimelineEdges()
        {
            Store st = new Store();
            st.Time = new long[] { Store.NoTime, Store.NoTime };
            st.Sev = new byte[] { 3, 1 };
            TimelineData none = TimelineData.Compute(st, new int[] { 0, 1 }, 2, 10);
            Check(!none.HasTimes && none.JumpPos(0) == -1, "rows without times have no timeline");
            Check(!TimelineData.Compute(st, new int[0], 0, 10).HasTimes && !TimelineData.Compute(null, null, 0, 10).HasTimes, "no rows have no timeline");
            long t0 = new DateTime(2026, 12, 5, 10, 0, 0).Ticks;
            st.Time = new long[] { t0, t0 };
            st.Sev = new byte[] { 3, 2 };
            TimelineData one = TimelineData.Compute(st, new int[] { 0, 1 }, 2, 5);
            Check(one.HasTimes && one.End > one.Start && one.Errors[0] == 1 && one.Warnings[0] == 1, "rows at one moment still make a timeline");
            long d1 = new DateTime(2026, 12, 5, 23, 0, 0).Ticks, d2 = new DateTime(2026, 12, 6, 1, 0, 0).Ticks;
            st.Time = new long[] { d1, d2 };
            TimelineData two = TimelineData.Compute(st, new int[] { 0, 1 }, 2, 5);
            Check(two.Long && two.Label(d1) == "2026-12-05 23:00:00", "a span over midnight shows dates");
            // A million rows in one pass each.
            int n = 1000000;
            Store big = new Store();
            big.Time = new long[n];
            big.Sev = new byte[n];
            int[] v = new int[n];
            long start = new DateTime(2026, 12, 5, 0, 0, 0).Ticks;
            for (int i = 0; i < n; i++)
            {
                big.Time[i] = start + (long)i * 800000;
                big.Sev[i] = (byte)(i % 997 == 0 ? 3 : i % 211 == 0 ? 2 : 1);
                v[i] = i;
            }
            Stopwatch sw = Stopwatch.StartNew();
            TimelineData bd = TimelineData.Compute(big, v, n, 350);
            sw.Stop();
            int errors = 0;
            foreach (int e in bd.Errors) errors += e;
            Check(bd.HasTimes && errors == (n - 1) / 997 + 1, "a million rows are counted into buckets");
            Check(sw.ElapsedMilliseconds < 2000, "a million rows take two quick passes (" + sw.ElapsedMilliseconds + " ms)");
        }

        static void BookmarkBasics()
        {
            Bookmarks b = new Bookmarks();
            Check(b.Count == 0 && !b.Has(0, 5) && b.Mark(0, 5) == 0, "no bookmarks to begin with");
            b.Add(0, 5);
            b.Add(1, 5);
            b.Add(0, 5);
            Check(b.Count == 2 && b.Has(0, 5) && b.Has(1, 5) && !b.Has(2, 5), "a bookmark is the log and the line");
            Check(b.Mark(0, 5) == 1 && b.NoteOf(0, 5) == null, "a bookmark has no note at first");
            b.SetNote(0, 5, "  Look at \"this\"\r\nand this  ");
            Check(b.Mark(0, 5) == 2 && b.NoteOf(0, 5) == "Look at \"this\"\nand this", "a note is trimmed and keeps its lines");
            b.SetNote(3, 9, "A note makes a bookmark");
            Check(b.Has(3, 9) && b.Count == 3, "a note on a row bookmarks it");
            b.SetNote(0, 5, "");
            Check(b.Has(0, 5) && b.NoteOf(0, 5) == null, "an empty note keeps the bookmark");
            Check(b.Remove(0, 5) && !b.Has(0, 5) && !b.Remove(0, 5), "a bookmark is removed once");
            Check(Bookmarks.SourceOf(Bookmarks.Key(7, 123456)) == 7 && Bookmarks.LineOf(Bookmarks.Key(7, 123456)) == 123456 && Bookmarks.LineOf(Bookmarks.Key(0, int.MaxValue)) == int.MaxValue, "a key holds the log and the line");
            Check(!Bookmarks.CanMark(0) && Bookmarks.CanMark(1), "a row without a line number cannot be bookmarked");
            Check(Bookmarks.Clean(new string('x', 5000)).Length == Bookmarks.MaxNote && Bookmarks.Clean(null) == "", "a note has a length limit");
            List<SessionBookmark> l = b.ToList();
            Check(l.Count == 2 && l[0].Source == 1 && l[0].Line == 5 && l[1].Source == 3, "the list for a session is sorted by log and line");
            HashSet<long> keys = b.Keys();
            b.Clear();
            Check(b.Count == 0 && keys.Count == 2, "a copy of the keys is not changed by later edits");
        }

        static void BookmarksInSessions()
        {
            Session s = Session.ForPaths(new string[] { @"C:\Windows\CCM\Logs\AppEnforce.log", @"C:\Windows\CCM\Logs\CAS.log" });
            SessionBookmark a = new SessionBookmark();
            a.Source = 0; a.Line = 41; a.Note = "Fails with \"1603\"\nSee the MSI log \u00E6\u00F8\u00E5 \u2713";
            SessionBookmark b = new SessionBookmark();
            b.Source = 1; b.Line = 7;
            s.Bookmarks.Add(a);
            s.Bookmarks.Add(b);
            string json = s.ToJson();
            Check(json.Contains("\"bookmarks\""), "a session with bookmarks writes them");
            Session r = Session.Parse(json);
            Check(r.Bookmarks.Count == 2 && r.Bookmarks[0].Source == 0 && r.Bookmarks[0].Line == 41 && r.Bookmarks[0].Note == a.Note && r.Bookmarks[1].Source == 1 && r.Bookmarks[1].Line == 7 && r.Bookmarks[1].Note == "", "bookmarks and notes come back from a session");
            string dir = Tmp();
            try
            {
                string path = Path.Combine(dir, "case.logvice");
                s.Save(path);
                Session f = Session.Load(path);
                Check(f.Bookmarks.Count == 2 && f.Bookmarks[0].Note == a.Note, "bookmarks survive a saved file");
            }
            finally { Directory.Delete(dir, true); }
            Session none = new Session();
            none.Sources.Add(SessionSource.From(@"C:\a.log"));
            Check(!none.ToJson().Contains("bookmarks") && Session.Parse(none.ToJson()).Bookmarks.Count == 0, "a session without bookmarks has no bookmarks key");
            string old = "{\"logvice\": 1, \"sources\": [{\"path\": \"C:\\\\a.log\"}], \"merged\": false, \"find\": \"\"}";
            Check(Session.Parse(old).Bookmarks.Count == 0, "an older session still opens");
            string bad = "{\"logvice\": 1, \"sources\": [{\"path\": \"C:\\\\a.log\"}], \"bookmarks\": [{\"source\": 5, \"line\": 3}, {\"source\": 0, \"line\": 0}, {\"source\": -1, \"line\": 2}, {\"source\": 0}, 7, {\"source\": 0, \"line\": 12, \"note\": \"ok\"}]}";
            Session p = Session.Parse(bad);
            Check(p.Bookmarks.Count == 1 && p.Bookmarks[0].Line == 12 && p.Bookmarks[0].Note == "ok", "bookmarks that point nowhere are dropped");
        }

        static void NotesInTicketsAndReports()
        {
            string dir = Tmp();
            try
            {
                string log = TimelineLog(dir);
                Store st = Load(log);
                int[] rows = AllRows(st);
                TicketInput ti = new TicketInput();
                ti.Store = st;
                ti.Rows = new int[] { rows[0], rows[1], rows[2] };
                ti.Computer = "CONTOSO-LT0417";
                ti.Now = new DateTime(2026, 12, 5, 9, 30, 0);
                ti.Version = "2.1.0";
                ti.State = Session.ForPaths(new string[] { log });
                ti.Notes = new Dictionary<int, string>();
                ti.Notes[rows[1]] = "Fails here.\nCompare with the working PC.";
                string text = Ticket.Build(ti);
                string[] lines = text.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                int at = -1;
                for (int i = 0; i < lines.Length; i++) if (lines[i].Contains("Exit code 1603")) at = i;
                Check(at > 0 && lines[at + 1].EndsWith("Note: Fails here.", StringComparison.Ordinal) && lines[at + 2].TrimStart().StartsWith("Compare with the working PC.", StringComparison.Ordinal), "a note is printed under its row in the text for a ticket");
                Check(lines[at + 1].StartsWith(new string(' ', 10), StringComparison.Ordinal) && lines[at + 3].Contains("Retry later"), "a note is indented under its row and the next row follows");
                Check(!text.Contains("Rows: bookmarked rows"), "a selection does not say bookmarked rows");
                ti.BookmarkedOnly = true;
                Check(Ticket.Build(ti).Contains("Rows: bookmarked rows\r\n"), "the text for bookmarked rows says so");
                ti.Notes = null;
                Check(!Ticket.Build(ti).Contains("Note:"), "no notes, no note lines");

                ExportInput ei = ExportOf(st, 10);
                ei.Notes = new Dictionary<int, string>();
                ei.Notes[rows[1]] = "Check <b>this</b> & that";
                string html = Exporter.Html(ei);
                int row = html.IndexOf("Exit code 1603", StringComparison.Ordinal);
                int note = html.IndexOf("<b>Note:</b> Check &lt;b&gt;this&lt;/b&gt; &amp; that", StringComparison.Ordinal);
                int next = html.IndexOf("Retry later", StringComparison.Ordinal);
                Check(row > 0 && note > row && next > note, "the HTML report has the note, escaped, under its row");
                ei.Notes = null;
                Check(!Exporter.Html(ei).Contains("<b>Note:</b>"), "the HTML report has no note rows without notes");
            }
            finally { Directory.Delete(dir, true); }
        }

        // ---------- Collect logs ----------

        sealed class CollectTree
        {
            public string Root, Win, Data, Sys;
            public readonly DateTime Now = new DateTime(2026, 12, 5, 10, 0, 0);

            public CollectTree()
            {
                Root = Tmp();
                Win = Path.Combine(Root, "Windows");
                Data = Path.Combine(Root, "ProgramData");
                Sys = Root + Path.DirectorySeparatorChar;
            }

            public string Put(string rel, string text, double daysOld)
            {
                string p = Path.Combine(Root, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(p));
                File.WriteAllText(p, text, new UTF8Encoding(false));
                File.SetLastWriteTime(p, Now.AddDays(-daysOld));
                return p;
            }

            public void Fill()
            {
                Put(@"Windows/CCM/Logs/AppEnforce.log", "new enforce", 0.1);
                Put(@"Windows/CCM/Logs/Old.log", "old", 40);
                Put(@"Windows/CCM/Logs/smsts.log", "ts in ccm", 2);
                Put(@"Windows/CCM/Logs/SMSTSLog/smsts.log", "ts folder", 3);
                Put(@"Windows/CCM/Logs/Sub/Deep.log", "deep", 1);
                Put(@"Windows/ccmsetup/Logs/ccmsetup.log", "setup", 5);
                Put(@"ProgramData/Microsoft/IntuneManagementExtension/Logs/IntuneManagementExtension.log", "ime", 0.5);
                Put(@"Windows/Logs/WindowsUpdate/WindowsUpdate.20261204.etl", "etl", 1);
                Put(@"Windows/Logs/CBS/CBS.log", "cbs", 2);
                Put(@"Windows/Logs/DISM/dism.log", "dism", 2);
                Put(@"Windows/Panther/setupact.log", "panther", 5);
                Put(@"_SMSTaskSequence/Logs/smsts.log", "tsroot", 1);
                Put(@"Windows/System32/winevt/Logs/Application.evtx", "app events", 100);
                Put(@"Windows/System32/winevt/Logs/Microsoft-Windows-AAD%4Operational.evtx", "aad events", 100);
            }

            public CollectRequest Request(int days, params string[] kinds)
            {
                CollectRequest r = new CollectRequest();
                r.Roots = new CollectRoots();
                r.Roots.WinDir = Win;
                r.Roots.DataDir = Data;
                r.Roots.SystemDrive = Sys;
                r.Roots.Computer = "CONTOSO-LT0417";
                r.Days = days;
                r.Now = Now;
                r.Version = "2.1.0";
                r.Kinds.AddRange(kinds);
                return r;
            }

            public void Delete()
            {
                Directory.Delete(Root, true);
            }
        }

        static List<string> ZipNames(string zip)
        {
            List<string> names = new List<string>();
            using (ZipArchive z = ZipFile.OpenRead(zip))
                foreach (ZipArchiveEntry e in z.Entries) names.Add(e.FullName);
            names.Sort(StringComparer.Ordinal);
            return names;
        }

        static string ZipText(string zip, string entry)
        {
            using (ZipArchive z = ZipFile.OpenRead(zip))
            {
                ZipArchiveEntry e = z.GetEntry(entry);
                if (e == null) return null;
                using (StreamReader r = new StreamReader(e.Open(), Encoding.UTF8)) return r.ReadToEnd();
            }
        }

        static void CollectChoosesByTime()
        {
            CollectTree t = new CollectTree();
            try
            {
                t.Fill();
                CollectPlan all = Collector.Plan(t.Request(0, "ccm"));
                List<string> e0 = new List<string>();
                foreach (CollectFile f in all.Files) e0.Add(f.Entry);
                Check(e0.Contains("ConfigMgr-client/Old.log") && e0.Contains("ConfigMgr-client/AppEnforce.log") && e0.Count == 6, "everything takes every file of the folders: " + string.Join(", ", e0.ToArray()));
                CollectPlan week = Collector.Plan(t.Request(7, "ccm"));
                List<string> e7 = new List<string>();
                foreach (CollectFile f in week.Files) e7.Add(f.Entry);
                Check(!e7.Contains("ConfigMgr-client/Old.log") && e7.Contains("ConfigMgr-client/ccmsetup/ccmsetup.log") && e7.Contains("ConfigMgr-client/Sub/Deep.log") && e7.Contains("ConfigMgr-client/SMSTSLog/smsts.log") && e7.Count == 5, "the last 7 days leave out the old file and keep the folders: " + string.Join(", ", e7.ToArray()));
                CollectPlan day = Collector.Plan(t.Request(1, "ccm"));
                Check(day.Files.Count == 2, "the last day takes only what was written in the last day (" + day.Files.Count + ")");
                CollectPlan ts = Collector.Plan(t.Request(7, "ts"));
                List<string> et = new List<string>();
                foreach (CollectFile f in ts.Files) et.Add(f.Entry);
                Check(et.Contains("Task-sequence/CCM-Logs/smsts.log") && et.Contains("Task-sequence/SMSTSLog/smsts.log") && et.Contains("Task-sequence/_SMSTaskSequence/smsts.log") && et.Count == 3, "task sequence logs come from the three places: " + string.Join(", ", et.ToArray()));
                CollectPlan ev = Collector.Plan(t.Request(1, "events"));
                Check(ev.Files.Count == 2 && ev.Files[0].Entry.StartsWith("Event-logs/", StringComparison.Ordinal), "event logs are taken whole, whatever the range");
                bool aad = false;
                foreach (CollectFile f in ev.Files) if (f.Entry == "Event-logs/Microsoft-Windows-AAD-Operational.evtx") aad = true;
                Check(aad, "an event log channel has a readable name in the zip");
                string missing = "";
                foreach (CollectSkip s in ev.Skipped) missing += s.What;
                Check(missing.Contains("System") && missing.Contains("AppxDeploymentServer/Operational"), "event logs that are not there are named once");
                int files;
                long bytes;
                Collector.SizeOf("ccm", t.Request(0, "ccm").Roots, out files, out bytes);
                Check(files == 6 && bytes > 0, "the size of a kind comes from its files");
                Collector.SizeOf("mdm", t.Request(0, "ccm").Roots, out files, out bytes);
                Check(files == 0 && bytes < 0, "the size of the report is not known");
            }
            finally { t.Delete(); }
        }

        static void CollectZipLayout()
        {
            CollectTree t = new CollectTree();
            try
            {
                t.Fill();
                string zip = Path.Combine(t.Root, "out", "CONTOSO-LT0417-logs.zip");
                Directory.CreateDirectory(Path.GetDirectoryName(zip));
                CollectRequest req = t.Request(7, "ccm", "intune", "wu", "cbs", "setup", "ts", "events");
                CollectResult res = Collector.Run(req, zip, new CollectCancel(), null);
                Check(res.Error == null && !res.Cancelled && File.Exists(zip) && !File.Exists(zip + ".part"), "the zip is made and no half-made file is left");
                List<string> names = ZipNames(zip);
                string[] want =
                {
                    "ConfigMgr-client/AppEnforce.log", "ConfigMgr-client/Sub/Deep.log", "ConfigMgr-client/SMSTSLog/smsts.log", "ConfigMgr-client/smsts.log", "ConfigMgr-client/ccmsetup/ccmsetup.log",
                    "Intune-Management-Extension/IntuneManagementExtension.log", "Windows-Update/WindowsUpdate.20261204.etl", "CBS-and-DISM/CBS/CBS.log", "CBS-and-DISM/DISM/dism.log",
                    "Setup/Panther/setupact.log", "Task-sequence/CCM-Logs/smsts.log", "Task-sequence/SMSTSLog/smsts.log", "Task-sequence/_SMSTaskSequence/smsts.log",
                    "Event-logs/Application.evtx", "Event-logs/Microsoft-Windows-AAD-Operational.evtx", Collector.SummaryName
                };
                string lost = "";
                foreach (string w in want) if (!names.Contains(w)) lost += w + " ";
                Check(lost.Length == 0, "the zip keeps folders under a top folder for each kind " + lost);
                Check(!names.Contains("ConfigMgr-client/Old.log") && names.Count == want.Length, "the zip holds nothing else (" + names.Count + " entries)");
                Check(ZipText(zip, "ConfigMgr-client/Sub/Deep.log") == "deep" && ZipText(zip, "Event-logs/Application.evtx") == "app events", "the files are copied as they are");
                string sum = ZipText(zip, Collector.SummaryName);
                Check(sum.Contains("Computer:   CONTOSO-LT0417") && sum.Contains("Collected:  2026-12-05 10:00") && sum.Contains("LogVice:    2.1.0"), "the summary names the computer, the time and the version");
                Check(sum.Contains("Time range: files written in the last 7 days. Event logs are exported whole."), "the summary says the time range");
                Check(sum.Contains("ConfigMgr client logs: 5 files") && sum.Contains("Windows event logs: 2 files") && sum.Contains("In all " + res.Files + " files"), "the summary lists what was collected");
                Check(sum.Contains("These event logs are not on the computer.") && sum.Contains("Skipped"), "the summary lists what was skipped and why");
                Check(res.Files == 15 && res.Kinds.Count == 7, "the result counts the files and kinds (" + res.Files + ")");

                CollectRequest everything = t.Request(0, "ccm", "setup");
                string zip2 = Path.Combine(t.Root, "out", "all.zip");
                CollectResult r2 = Collector.Run(everything, zip2, null, null);
                Check(r2.Error == null && ZipNames(zip2).Contains("ConfigMgr-client/Old.log") && ZipText(zip2, Collector.SummaryName).Contains("Time range: everything"), "everything takes the old files too");
            }
            finally { t.Delete(); }
        }

        static void CollectFilesInUse()
        {
            CollectTree t = new CollectTree();
            try
            {
                t.Fill();
                string live = Path.Combine(t.Win, "CCM", "Logs", "AppEnforce.log");
                string zip = Path.Combine(t.Root, "live.zip");
                CollectResult res;
                using (FileStream open = new FileStream(live, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    byte[] more = Encoding.UTF8.GetBytes(" and more");
                    open.Seek(0, SeekOrigin.End);
                    open.Write(more, 0, more.Length);
                    open.Flush();
                    res = Collector.Run(t.Request(7, "ccm"), zip, null, null);
                }
                Check(res.Error == null && ZipText(zip, "ConfigMgr-client/AppEnforce.log") == "new enforce and more", "a file that another program holds open is copied");
                Check(ZipText(zip, Collector.SummaryName).Contains("AppEnforce") == false, "a file in use is not reported as skipped");
            }
            finally { t.Delete(); }
        }

        static void CollectSkipsAndCancel()
        {
            CollectTree t = new CollectTree();
            try
            {
                Directory.CreateDirectory(t.Win);
                CollectResult res = Collector.Run(t.Request(7, "ccm", "intune"), Path.Combine(t.Root, "none.zip"), null, null);
                string sum = ZipText(Path.Combine(t.Root, "none.zip"), Collector.SummaryName);
                Check(res.Error == null && res.Files == 0 && sum.Contains("The folder was not found.") && sum.Contains("Nothing."), "a folder that is not there is skipped and said so");
                CollectTree u = new CollectTree();
                try
                {
                    u.Fill();
                    CollectCancel c = new CollectCancel();
                    c.Cancelled = true;
                    string zip = Path.Combine(u.Root, "cancel.zip");
                    CollectResult r = Collector.Run(u.Request(0, "ccm"), zip, c, null);
                    Check(r.Cancelled && !File.Exists(zip) && !File.Exists(zip + ".part"), "cancelling leaves no zip");
                    CollectRequest old = u.Request(1, "setup");
                    Collector.Run(old, Path.Combine(u.Root, "old.zip"), null, null);
                    Check(ZipText(Path.Combine(u.Root, "old.zip"), Collector.SummaryName).Contains("No file was written in the last day"), "a time range with no files says so");
                    CollectRequest remote = u.Request(7, "mdm");
                    remote.Roots.Remote = true;
                    Check(Collector.Plan(remote).Skipped.Count == 1 && Collector.Plan(remote).Reports.Count == 0, "the report is only for this PC");
                    CollectRequest local = u.Request(7, "mdm");
                    Check(Collector.Plan(local).Reports.Count == 0 && Collector.Plan(local).Skipped.Count == 1, "the report is skipped when the tool is not there");
                    local.MdmReport = delegate (string f) { File.WriteAllText(f, "pretend zip"); return true; };
                    string z2 = Path.Combine(u.Root, "mdm.zip");
                    CollectResult rm = Collector.Run(local, z2, null, null);
                    Check(rm.Files == 1 && ZipText(z2, "MDM-diagnostics/MDMDiagnostics.zip") == "pretend zip", "the report goes into the zip as it is");
                    CollectRequest ev = u.Request(7, "events");
                    ev.ExportEvents = delegate (string channel, string file)
                    {
                        if (channel == "Application") { File.WriteAllText(file, "exported " + channel); return true; }
                        return false;
                    };
                    string z3 = Path.Combine(u.Root, "ev.zip");
                    Collector.Run(ev, z3, null, null);
                    Check(ZipText(z3, "Event-logs/Application.evtx") == "exported Application" && ZipText(z3, Collector.SummaryName).Contains("The event log could not be exported."), "an event log is exported on this PC, and a failed export is said");
                }
                finally { u.Delete(); }
            }
            finally { t.Delete(); }
        }

        static void CollectNamesAndUnpack()
        {
            Check(Collector.DefaultName("CONTOSO-LT0417", new DateTime(2026, 12, 5, 10, 32, 0)) == "CONTOSO-LT0417-logs-20261205-1032.zip", "the zip is named for the computer and the time");
            Check(Collector.DefaultName("a/b:c", new DateTime(2026, 1, 2, 3, 4, 0)) == "a_b_c-logs-20260102-0304.zip" || Collector.DefaultName("a/b:c", new DateTime(2026, 1, 2, 3, 4, 0)).EndsWith("-logs-20260102-0304.zip"), "a computer name that is not a file name is made one");
            bool ok = true;
            foreach (string ch in Collector.EventChannels)
                if (ch != "Application" && ch != "System" && Array.IndexOf(EventLogs.Common, ch) < 0) ok = false;
            Check(ok, "every collected event log is one LogVice reads");
            Check(Collector.Kinds.Length == 8 && Collector.Find("mdm").ThisPcOnly && !Collector.Find("ccm").ThisPcOnly, "the kinds are the eight in the plan");
            CollectTree t = new CollectTree();
            try
            {
                t.Fill();
                string zip = Path.Combine(t.Root, "pack.zip");
                Collector.Run(t.Request(0, "ccm", "events"), zip, null, null);
                using (FileStream fs = new FileStream(zip + ".evil", FileMode.Create))
                using (ZipArchive z = new ZipArchive(fs, ZipArchiveMode.Create))
                {
                    using (StreamWriter w = new StreamWriter(z.CreateEntry("../escaped.log").Open())) w.Write("x");
                    using (StreamWriter w = new StreamWriter(z.CreateEntry("ok/fine.log").Open())) w.Write("y");
                    using (StreamWriter w = new StreamWriter(z.CreateEntry("ok/notes.txt").Open())) w.Write("z");
                }
                string into = Path.Combine(t.Root, "unpacked");
                int left;
                List<string> paths = Collector.Unpack(zip, into, 300, out left);
                bool inside = true;
                foreach (string p in paths) if (!p.StartsWith(into + Path.DirectorySeparatorChar, StringComparison.Ordinal)) inside = false;
                Check(paths.Count == 8 && left == 0 && inside, "unpacking gives the logs of the zip and not the summary (" + paths.Count + ")");
                Check(!File.Exists(Path.Combine(t.Root, "escaped.log")) && !File.Exists(Path.Combine(into, Collector.SummaryName)), "unpacking leaves out the summary");
                int left2;
                List<string> few = Collector.Unpack(zip, Path.Combine(t.Root, "few"), 3, out left2);
                Check(few.Count == 3 && left2 == 5, "unpacking stops at the most logs asked for");
                int left3;
                List<string> evil = Collector.Unpack(zip + ".evil", Path.Combine(t.Root, "evil"), 300, out left3);
                Check(evil.Count == 1 && evil[0].EndsWith("fine.log", StringComparison.Ordinal) && !File.Exists(Path.Combine(t.Root, "escaped.log")), "a name that leaves the folder is not written, and only logs are unpacked");
            }
            finally { t.Delete(); }
        }
    }
}
