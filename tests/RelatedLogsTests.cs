namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The search for installer logs, with a probe that holds files in memory. Made-up names only.
    static partial class Program
    {
        sealed class FakeProbe : IFileProbe
        {
            public readonly Dictionary<string, byte[]> Files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, DateTime> Times = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            public readonly List<string> Listed = new List<string>();
            public readonly List<string> Opened = new List<string>();
            public long FakeSize = -1;
            public Func<bool> OnOpen;
            public bool Local = true;

            public void Add(string path, byte[] data, DateTime written)
            {
                Files[path] = data;
                Times[path] = written;
            }

            public List<ProbeFile> List(string folder, int depth)
            {
                Listed.Add(folder);
                List<ProbeFile> l = new List<ProbeFile>();
                string f = MsiMatch.Norm(folder);
                foreach (KeyValuePair<string, byte[]> kv in Files)
                {
                    string d = MsiMatch.Norm(MsiMatch.Dir(kv.Key));
                    if (d == f || d.StartsWith(f + "\\", StringComparison.Ordinal))
                    {
                        ProbeFile p = new ProbeFile();
                        p.Path = kv.Key;
                        p.Size = FakeSize >= 0 ? FakeSize : kv.Value.Length;
                        p.Written = Times[kv.Key];
                        l.Add(p);
                    }
                }
                return l;
            }

            public Stream Open(string path)
            {
                Opened.Add(path);
                if (OnOpen != null) OnOpen();
                byte[] b;
                return Files.TryGetValue(path, out b) ? new MemoryStream(b) : null;
            }

            public ProbeFile Stat(string path)
            {
                byte[] b;
                if (!Files.TryGetValue(path, out b)) return null;
                ProbeFile p = new ProbeFile();
                p.Path = path;
                p.Size = FakeSize >= 0 ? FakeSize : b.Length;
                p.Written = Times[path];
                return p;
            }

            public bool IsLocalDrive(string path) { return Local && !MsiMatch.IsUnc(path); }
            public string WindowsFolder { get { return "C:\\Windows"; } }
            public string ProgramData { get { return "C:\\ProgramData"; } }
            public string TempFolder { get { return "C:\\Users\\ana\\AppData\\Local\\Temp"; } }
        }

        // Two failed attempts of Contoso Timesheet 4.2 at 09:41 and 09:46, the last with /l*v to the given file.
        // Logs are named as in a case folder: not in a live folder of this PC.
        static Store RlStore(string folder, string logArg)
        {
            string cmd = "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart" + (logArg.Length > 0 ? " /l*v \"" + logArg + "\"" : "");
            List<string> rows = new List<string>();
            rows.AddRange(RlTry(folder, "09:41:00", "09:41:30", cmd));
            rows.AddRange(RlTry(folder, "09:46:00", "09:46:30", cmd));
            return StoryStore(rows.ToArray());
        }

        static List<string> RlTry(string folder, string t0, string t1, string cmd)
        {
            List<string> r = new List<string>();
            string log = folder + "\\AppEnforce.log";
            string app = DxApp("Contoso Timesheet 4.2", "aa11");
            r.Add(log + "|cm|AppEnforce|" + t0 + "|i|+++ Starting Install enforcement for " + app);
            r.Add(log + "|cm|AppEnforce|" + t0 + "|i|    Command line: " + cmd);
            r.Add(log + "|cm|AppEnforce|" + t0 + "|i|    Process 6944 created for the command line.");
            r.Add(log + "|cm|AppEnforce|" + t1 + "|i|    Process 6944 terminated with exitcode: 1603");
            r.Add(log + "|cm|AppEnforce|" + t1 + "|e|    Unmatched exit code (1603) is considered an execution failure.");
            r.Add(log + "|cm|AppEnforce|" + t1 + "|e|++++++ App enforcement completed (30 seconds) for App DT \"Contoso Timesheet 4.2\" [" + DxScope + "/DeploymentType_aa11], Revision: 3, User SID: ] ++++++");
            return r;
        }

        static byte[] RlMsi(string product, string name, string errorLine)
        {
            return DxUtf16(DxMsi(product, name, true,
                "Property(S): ProductCode = {5C1E9D0A-2B3C-4D5E-8F90-A1B2C3D4E5F6}",
                "Action start 9:46:07: CheckRuntime.",
                errorLine,
                "Action ended 9:46:08: CheckRuntime. Return value 3."));
        }

        const string RlErr = "MSI (s) (A8:5C) [09:46:08:120]: Product: Contoso Timesheet 4.2 -- Error 1722. A program run as part of the setup did not finish as expected.";

        // The same line for another product: Windows Installer writes the name of the product it installs.
        static string RlErrFor(string name)
        {
            return RlErr.Replace("Contoso Timesheet 4.2", name);
        }

        static Problem RlProblem(Story s)
        {
            return DxApp1(s, "Contoso Timesheet 4.2");
        }

        static RelatedOptions RlOpt()
        {
            RelatedOptions o = new RelatedOptions();
            o.Now = new DateTime(2026, 12, 5, 12, 0, 0);
            return o;
        }

        static void RelatedLogsTests()
        {
            RlMatching();
            RlNeverGuess();
            RlLimits();
            RlLive();
            RlFlags();
            RlInputUnchanged();
        }

        static void RlMatching()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);

            // (a) the exact /l*v path is on the PC of the case: found by its full path, or by its leaf in a case folder.
            Store st = RlStore(folder, "C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log");
            Story s = StoryOf(st, null);
            Check(RlProblem(s) != null && RlProblem(s).Cause == null, "related: before the search the app has no cause");
            FakeProbe fp = new FakeProbe();
            fp.Add(folder + "\\ContosoTimesheet42_C91D.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            Story r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            Problem p = RlProblem(r);
            Check(r != null && !object.ReferenceEquals(r, s), "related: Find returns a new story");
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1722" && p.Cause.Certain, "related: the leaf of /l*v is found in the case folder (" + (p == null || p.Cause == null ? "none" : p.Cause.Rule) + ")");
            Check(p != null && p.Log != null && !p.Log.Open && p.Log.Path.EndsWith("ContosoTimesheet42_C91D.log", StringComparison.Ordinal) && p.Log.Why.Length > 0, "related: the problem names the file and why");
            Check(p != null && p.Cause != null && p.Cause.LogLine > 0 && p.Cause.LogPath == p.Log.Path && p.Cause.LogText.Contains("Error 1722"), "related: the cause has the line number and text");
            Check(p != null && p.Cause != null && p.Cause.Entry == -1, "related: a cause in a closed file has no entry");
            Check(p != null && p.Fallback.Length == 0, "related: with a cause there is no fallback");

            // UTF-8 works in the same way.
            fp = new FakeProbe();
            string text = DxMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", true, "Action start 9:46:07: CheckRuntime.", RlErr, "Action ended 9:46:08: CheckRuntime. Return value 3.");
            fp.Add(folder + "\\ContosoTimesheet42_C91D.log", new UTF8Encoding(false).GetBytes(text), inWin);
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1722", "related: a UTF-8 log is read");

            // (b) no /l*v: the MSI named on the command line and the time window.
            st = RlStore(folder, "");
            s = StoryOf(st, null);
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1722", "related: the MSI name and the time find the log (" + (p == null || p.Cause == null ? "none" : p.Cause.Rule) + ")");
            Check(p != null && p.Log != null && p.Log.Why.Length > 0, "related: the reason is given");

            // (c) the product name equals the app name.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\Setup.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1722", "related: the product name equal to the app name finds the log");
        }

        static void RlNeverGuess()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore(folder, "");
            Story s = StoryOf(st, null);

            // A wrong product.
            FakeProbe fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\9\\FabrikamReports30.msi", "Fabrikam Reports 3.0", RlErrFor("Fabrikam Reports 3.0")), inWin);
            Story r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            Problem p = RlProblem(r);
            Check(p != null && p.Cause == null && p.Log == null && p.Fallback.Length > 0, "never guess: a log of another product is not used (" + (p == null ? "no problem" : (p.Cause == null ? "no cause" : p.Cause.Rule + " " + p.Cause.Text) + " log=" + (p.Log == null ? "" : p.Log.Path + " " + p.Log.Why) + " fb=" + p.Fallback) + ")");

            // The right product but the time is outside the window.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), new DateTime(2026, 12, 5, 11, 30, 0));
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            Check(p != null && p.Cause == null && p.Log == null, "never guess: a log written long after the install is not used");

            // The same, with a time before the run.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), new DateTime(2026, 12, 5, 8, 0, 0));
            p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null && p.Log == null, "never guess: a log written long before the install is not used");

            // An ambiguous date in the log: the time of the file is used, and when that is outside the window nothing is used.
            string amb = DxMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", true, "Action start 9:46:07: CheckRuntime.", RlErr, "Action ended 9:46:08: CheckRuntime. Return value 3.").Replace("12/5/2026", "5/12/2026");
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", DxUtf16(amb), new DateTime(2026, 12, 6, 15, 0, 0));
            p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null, "never guess: an ambiguous date and a file time outside the window give nothing");

            // A log that is not an MSI log.
            fp = new FakeProbe();
            fp.Add(folder + "\\other.log", Encoding.UTF8.GetBytes("2026-12-05 09:46:00 ContosoTimesheet42.msi service started\r\nError 1722. not from msi\r\n"), inWin);
            p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null && p.Log == null, "never guess: a log that is not an MSI log is not used");

            // An MSI log of the right product that did not fail: nothing is said.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", DxUtf16(DxMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", false, "Action ended 9:46:08: INSTALL. Return value 1.")), inWin);
            p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null, "never guess: an MSI log without Return value 3 gives no cause");

            // A log in the temp folder of the PC with the exact name, but the open logs are in a case folder: system folders are not searched.
            st = RlStore(folder, "C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log");
            s = StoryOf(st, null);
            fp = new FakeProbe();
            fp.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            fp.Add("C:\\Windows\\Logs\\x.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            bool touched = false;
            foreach (string l in fp.Listed) if (l.StartsWith("C:\\Windows", StringComparison.OrdinalIgnoreCase) || l.StartsWith("C:\\ProgramData", StringComparison.OrdinalIgnoreCase)) touched = true;
            foreach (string o in fp.Opened) if (o.StartsWith("C:\\Windows", StringComparison.OrdinalIgnoreCase)) touched = true;
            Check(p != null && p.Cause == null && !touched, "never guess: logs of a case folder never read the system folders of this PC (" + string.Join(",", fp.Listed.ToArray()) + ")");

            // Network paths are never read.
            st = RlStore("\\\\FS01\\cases\\CONTOSO-LT0417", "\\\\FS01\\cases\\ContosoTimesheet42_C91D.log");
            s = StoryOf(st, null);
            fp = new FakeProbe();
            fp.Add("\\\\FS01\\cases\\ContosoTimesheet42_C91D.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            p = RlProblem(r);
            Check(p != null && p.Cause == null && fp.Opened.Count == 0, "never guess: a network path is never opened");
            Check(!RelatedLogs.IsLive(st, fp), "a case on a share is not a live PC");

            // The /l*v path in a system folder, from case logs: not used (rule a needs the leaf only in a case folder, and the full path is not equal).
            st = RlStore(folder, "C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log");
            s = StoryOf(st, null);
            fp = new FakeProbe();
            fp.Add(folder + "\\ContosoTimesheet42_OTHER.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), new DateTime(2026, 12, 5, 13, 0, 0));
            p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause == null, "never guess: a similar name is not the same name");
        }

        static void RlLimits()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore(folder, "");
            Story s = StoryOf(st, null);

            // 500 files, each of the same wrong product: at most 300 are looked at.
            FakeProbe fp = new FakeProbe();
            byte[] other = RlMsi("C:\\Windows\\ccmcache\\9\\FabrikamReports30.msi", "Fabrikam Reports 3.0", RlErrFor("Fabrikam Reports 3.0"));
            for (int i = 0; i < 500; i++) fp.Add(folder + "\\f" + i.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".log", other, inWin);
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            Story r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            sw.Stop();
            Check(new HashSet<string>(fp.Opened, StringComparer.OrdinalIgnoreCase).Count <= 300, "limit: at most 300 files are looked at (" + fp.Opened.Count + " opens)");
            Check(sw.ElapsedMilliseconds < 2500, "limit: 300 files are searched within the budget (" + sw.ElapsedMilliseconds + " ms)");
            Check(RlProblem(r).Cause == null, "limit: nothing is found in files of another product (" + (RlProblem(r).Cause == null ? "" : RlProblem(r).Cause.Text + " " + RlProblem(r).Log.Path + " " + RlProblem(r).Log.Why) + ")");

            // Big files: the matched file is read only up to the limit.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            RelatedOptions o = RlOpt();
            o.MaxBytes = 300;
            Story small = RelatedLogs.Find(s, st, fp, o, null);
            Problem p = RlProblem(small);
            Check(p != null && (p.Cause == null || p.Cause.Rule == "msi-1722"), "limit: a file over the byte limit never gives a false cause");

            // The time budget: opening is slow and the budget is 0.
            fp = new FakeProbe();
            for (int i = 0; i < 50; i++) fp.Add(folder + "\\f" + i.ToString("000", System.Globalization.CultureInfo.InvariantCulture) + ".log", other, inWin);
            fp.OnOpen = delegate { System.Threading.Thread.Sleep(20); return true; };
            o = RlOpt();
            o.BudgetMs = 100;
            sw = System.Diagnostics.Stopwatch.StartNew();
            RelatedLogs.Find(s, st, fp, o, null);
            sw.Stop();
            Check(fp.Opened.Count < 50 && sw.ElapsedMilliseconds < 1500, "limit: the time budget stops the search (" + fp.Opened.Count + " opened, " + sw.ElapsedMilliseconds + " ms)");

            // Cancelling gives null.
            fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            Check(RelatedLogs.Find(s, st, fp, RlOpt(), delegate { return true; }) == null, "cancel: a cancelled search returns null");
        }

        static void RlLive()
        {
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            // The live logs of this PC: the system folders are searched, and the exact path is used.
            Store st = RlStore("C:\\Windows\\CCM\\Logs", "C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log");
            Story s = StoryOf(st, null);
            FakeProbe fp = new FakeProbe();
            Check(RelatedLogs.IsLive(st, fp), "live: logs in CCM\\Logs are the live logs");
            fp.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            Problem p = RlProblem(RelatedLogs.Find(s, st, fp, RlOpt(), null));
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1722", "live: the exact /l*v path in the temp folder is read");

            // A mix of live and case logs is not live.
            List<string> rows = new List<string>();
            rows.Add("C:\\Windows\\CCM\\Logs\\AppEnforce.log|cm|AppEnforce|09:00:00|i|x");
            rows.Add("D:\\Cases\\smsts.log|cm|TSManager|09:00:00|i|y");
            Check(!RelatedLogs.IsLive(StoryStore(rows.ToArray()), fp), "live: one log from a case folder makes the search a case search");
            rows = new List<string>();
            rows.Add("C:\\ProgramData\\Microsoft\\IntuneManagementExtension\\Logs\\IntuneManagementExtension.log|cm|IME|09:00:00|i|x");
            rows.Add("C:\\Windows\\Logs\\CBS\\CBS.log|cm|CBS|09:00:00|i|y");
            Check(RelatedLogs.IsLive(StoryStore(rows.ToArray()), fp), "live: the Intune logs and the Windows logs are live logs");
        }

        static void RlFlags()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore(folder, "");
            Story s = StoryOf(st, null);
            FakeProbe fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);

            RelatedOptions o = RlOpt();
            o.Enabled = false;
            Story r = RelatedLogs.Find(s, st, fp, o, null);
            Check(object.ReferenceEquals(r, s) && fp.Opened.Count == 0 && fp.Listed.Count == 0, "setting off: nothing is read");

            o = RlOpt();
            o.PolicyOff = true;
            r = RelatedLogs.Find(s, st, fp, o, null);
            Check(object.ReferenceEquals(r, s) && fp.Opened.Count == 0 && fp.Listed.Count == 0, "policy off: nothing is read");

            o = RlOpt();
            r = RelatedLogs.Find(s, st, fp, o, null);
            Check(RlProblem(r).Cause != null, "setting on, no policy: the log is read");

            // No problems to explain: the same story.
            Store ok = StoryStore("AppEnforce.log|cm|AppEnforce|09:00:00|i|Nothing to see");
            Story good = StoryOf(ok, null);
            Check(object.ReferenceEquals(RelatedLogs.Find(good, ok, fp, RlOpt(), null), good), "nothing to find: the same story");

            // An open MSI log is used without any search.
            List<string> rows = new List<string>();
            rows.AddRange(RlTry(folder, "09:41:00", "09:41:30", "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart /l*v \"C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log\""));
            rows.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log|plain|msi|09:41:02|i|=== Verbose logging started: 12/5/2026  9:41:02  Build type: SHIP UNICODE 5.00.10011.00  Calling process: C:\\Windows\\system32\\msiexec.exe ===");
            rows.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log|plain|msi|09:41:03|i|******* Product: C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi");
            rows.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log|plain|msi|09:41:05|e|MSI (s) (A8:5C) [09:41:05:120]: Product: Contoso Timesheet 4.2 -- Error 1925. You do not have sufficient privileges to complete this installation.");
            rows.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log|plain|msi|09:41:06|i|Action ended 9:41:06: INSTALL. Return value 3.");
            rows.Add("C:\\Windows\\Temp\\ContosoTimesheet42_C91D.log|plain|msi|09:41:07|i|MSI (s) (A8:5C) [09:41:07:010]: MainEngineThread is returning 1603");
            Store open = StoryStore(rows.ToArray());
            Story os = StoryOf(open, null);
            Problem p = RlProblem(os);
            Check(p != null && p.Cause != null && p.Cause.Rule == "msi-1925" && p.Cause.Entry >= 0, "open MSI log: its cause is on the app problem, with an entry (" + StoryDump(os) + ")");
            int msiProblems = 0;
            foreach (Problem q in os.Problems) if (q.Kind == "msi") msiProblems++;
            Check(msiProblems == 0, "open MSI log: it is folded into the app problem, not a second one (" + msiProblems + ")");
        }

        static void RlInputUnchanged()
        {
            string folder = "D:\\Cases\\CONTOSO-LT0417";
            DateTime inWin = new DateTime(2026, 12, 5, 9, 46, 12);
            Store st = RlStore(folder, "");
            Story s = StoryOf(st, null);
            Problem before = RlProblem(s);
            string sentence = before.Sentence, fallback = before.Fallback;
            int count = s.Problems.Count;
            FakeProbe fp = new FakeProbe();
            fp.Add(folder + "\\MSI4ab12.log", RlMsi("C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi", "Contoso Timesheet 4.2", RlErr), inWin);
            Story r = RelatedLogs.Find(s, st, fp, RlOpt(), null);
            Check(RlProblem(s) == before && before.Cause == null && before.Log == null && before.Sentence == sentence && before.Fallback == fallback && s.Problems.Count == count, "Find does not change the story it is given");
            Problem after = RlProblem(r);
            Check(after != null && after.Id == before.Id && after != before, "the new story has the same ids");
            Check(r.ToText().Contains("Most likely cause:") && !s.ToText().Contains("Most likely cause:"), "only the new story tells the cause");
        }
    }
}
