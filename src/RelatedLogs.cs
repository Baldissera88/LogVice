namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;

    public sealed class ProbeFile
    {
        public string Path = "";
        public long Size;
        public DateTime Written;
    }

    // What the related-log search needs from the file system. The real one reads this PC; tests and the demo use fakes.
    public interface IFileProbe
    {
        // The *.log files in folder and in the folders below it, down to depth levels (0 is the folder alone). Never throws.
        List<ProbeFile> List(string folder, int depth);
        // Opens a file to read. Null when it can't be opened.
        Stream Open(string path);
        // The size and write time of a file, or null when there is none.
        ProbeFile Stat(string path);
        // False for a path on a network drive.
        bool IsLocalDrive(string path);
        // The folders of this PC: C:\Windows, C:\ProgramData and the temp folder of the user.
        string WindowsFolder { get; }
        string ProgramData { get; }
        string TempFolder { get; }
    }

    public sealed class RelatedOptions
    {
        // The setting "Look for related logs".
        public bool Enabled = true;
        // The policy DisableRelatedLogs.
        public bool PolicyOff;
        public int BudgetMs = 2000;
        public int MaxFiles = 300;
        public long MaxBytes = 64L << 20;
        public DateTime Now = DateTime.Now;
    }

    // Reads the real file system, read-only.
    public sealed class FileProbe : IFileProbe
    {
        public List<ProbeFile> List(string folder, int depth)
        {
            List<ProbeFile> list = new List<ProbeFile>();
            try { Walk(folder, depth, list); }
            catch (Exception) { }
            return list;
        }

        static void Walk(string folder, int depth, List<ProbeFile> list)
        {
            if (string.IsNullOrEmpty(folder) || list.Count > 2000) return;
            try
            {
                foreach (string f in Directory.GetFiles(folder, "*.log"))
                {
                    try
                    {
                        FileInfo fi = new FileInfo(f);
                        ProbeFile p = new ProbeFile();
                        p.Path = f; p.Size = fi.Length; p.Written = fi.LastWriteTime;
                        list.Add(p);
                    }
                    catch (Exception) { }
                }
                if (depth <= 0) return;
                foreach (string d in Directory.GetDirectories(folder))
                {
                    try
                    {
                        if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    }
                    catch (Exception) { continue; }
                    Walk(d, depth - 1, list);
                }
            }
            catch (Exception) { }
        }

        public Stream Open(string path)
        {
            try { return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16, FileOptions.SequentialScan); }
            catch (Exception) { return null; }
        }

        public ProbeFile Stat(string path)
        {
            try
            {
                FileInfo fi = new FileInfo(path);
                if (!fi.Exists) return null;
                ProbeFile p = new ProbeFile();
                p.Path = path; p.Size = fi.Length; p.Written = fi.LastWriteTime;
                return p;
            }
            catch (Exception) { return null; }
        }

        public bool IsLocalDrive(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path) || path.Length < 2 || path[1] != ':') return true;
                DriveInfo d = new DriveInfo(path.Substring(0, 2));
                return d.DriveType != DriveType.Network;
            }
            catch (Exception) { return true; }
        }

        public string WindowsFolder
        {
            get { return Environment.GetEnvironmentVariable("windir") ?? ""; }
        }

        public string ProgramData
        {
            get { return Environment.GetEnvironmentVariable("ProgramData") ?? ""; }
        }

        public string TempFolder
        {
            get { return (Environment.GetEnvironmentVariable("TEMP") ?? "").TrimEnd('\\', '/'); }
        }
    }

    // The rules that say whether a log belongs to a run. Pure functions, each tested on its own.
    public static class MsiMatch
    {
        public static string Leaf(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string p = path.Trim().Trim('"');
            int k = p.LastIndexOfAny(new char[] { '\\', '/' });
            return k >= 0 ? p.Substring(k + 1) : p;
        }

        public static string Dir(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            int k = path.LastIndexOfAny(new char[] { '\\', '/' });
            return k > 0 ? path.Substring(0, k) : "";
        }

        public static string Norm(string path)
        {
            return (path ?? "").Trim().Trim('"').Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();
        }

        public static bool SamePath(string a, string b)
        {
            return a != null && b != null && a.Length > 0 && Norm(a) == Norm(b);
        }

        public static bool SameLeaf(string a, string b)
        {
            string x = Leaf(a), y = Leaf(b);
            return x.Length > 0 && string.Equals(x, y, StringComparison.OrdinalIgnoreCase);
        }

        // A path that the install command named and that may be read on this PC: a full local path with a drive letter
        // ("C:\Windows\Temp\x.log"), no ".." parts, no network share and a log or text file. A relative path would be read
        // from LogVice's own folder, so it is never used.
        public static bool SafeLogArg(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Trim().Trim('"');
            if (p.Length < 4 || !char.IsLetter(p[0]) || p[1] != ':' || (p[2] != '\\' && p[2] != '/')) return false;
            if (IsUnc(p) || p.IndexOfAny(new char[] { '*', '?', '<', '>', '|', '"', '%' }) >= 0 || p.IndexOf(':', 2) >= 0) return false;
            foreach (string part in p.Split('\\', '/')) if (part == ".." || part == ".") return false;
            string leaf = Leaf(p).ToLowerInvariant();
            return leaf.EndsWith(".log", StringComparison.Ordinal) || leaf.EndsWith(".txt", StringComparison.Ordinal);
        }

        // \\server\share, //server/share and admin shares such as C$.
        public static bool IsUnc(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string p = path.Trim().Trim('"');
            if (p.StartsWith("\\\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)) return true;
            if (p.IndexOf("$\\", StringComparison.Ordinal) > 0 || p.IndexOf("$/", StringComparison.Ordinal) > 0) return true;
            return false;
        }

        // The words of a command line, with the quotes taken off.
        public static List<string> Words(string cmd)
        {
            List<string> words = new List<string>();
            if (string.IsNullOrEmpty(cmd)) return words;
            int i = 0, n = cmd.Length;
            while (i < n)
            {
                while (i < n && cmd[i] == ' ') i++;
                if (i >= n) break;
                System.Text.StringBuilder sb = new System.Text.StringBuilder();
                bool q = false;
                while (i < n && (q || cmd[i] != ' '))
                {
                    if (cmd[i] == '"') q = !q;
                    else sb.Append(cmd[i]);
                    i++;
                }
                words.Add(sb.ToString());
                if (words.Count > 80) break;
            }
            return words;
        }

        // The path after /l*v, /lv, /l*vx, /l*v!, /log or /l (any case, with / or -), or "". Only for an installer command.
        public static string LogArg(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            if (cmd.IndexOf("msiexec", StringComparison.OrdinalIgnoreCase) < 0 && cmd.IndexOf(".msi", StringComparison.OrdinalIgnoreCase) < 0) return "";
            List<string> w = Words(cmd);
            for (int i = 0; i + 1 < w.Count; i++)
            {
                string t = w[i].ToLowerInvariant();
                if (t.Length < 2 || (t[0] != '/' && t[0] != '-')) continue;
                string o = t.Substring(1);
                bool log = o == "log";
                if (!log && o[0] == 'l')
                {
                    log = true;
                    for (int k = 1; k < o.Length; k++) if ("iwearucmopvx+!*".IndexOf(o[k]) < 0) log = false;
                }
                if (!log) continue;
                string next = w[i + 1];
                if (next.Length == 0 || next[0] == '/' || (next[0] == '-' && next.Length > 1 && char.IsLetter(next[1]))) continue;
                return next;
            }
            return "";
        }

        // The leaf of the MSI file named on a command line, or "".
        public static string MsiName(string cmd)
        {
            foreach (string w in Words(cmd))
            {
                if (w.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) || w.EndsWith(".msp", StringComparison.OrdinalIgnoreCase)) return Leaf(w);
            }
            return "";
        }

        // Is t from two minutes before the run started to two minutes after it ended?
        public static bool InWindow(long t, ProblemTry run)
        {
            if (t == Store.NoTime || run == null) return false;
            long from = run.Start != Store.NoTime ? run.Start : run.Finish;
            long to = run.Finish != Store.NoTime ? run.Finish : run.Start;
            if (from == Store.NoTime || to == Store.NoTime) return false;
            return t >= from - 2 * TimeSpan.TicksPerMinute && t <= to + 2 * TimeSpan.TicksPerMinute;
        }

        // The rules (a), (b) and (c) of the design. how is "path", "leaf", "msi" or "product" when the log belongs to the run.
        // exactOnly: the log is in a folder of this PC that is not the user's case folder, so only its full path counts.
        // names is what the log says for "Product: name --"; a null verdict is a header only, which can't prove (c).
        public static string Matches(ProblemTry run, string app, string path, bool exactOnly, MsiVerdict v, long logTime)
        {
            string arg = LogArg(run.Command);
            if (arg.Length > 0)
            {
                if (SamePath(arg, path)) return "path";
                if (!exactOnly && SameLeaf(arg, path)) return "leaf";
            }
            if (!InWindow(logTime, run)) return "";
            string msi = MsiName(run.Command);
            if (msi.Length > 0 && v != null && string.Equals(v.ProductLeaf, msi, StringComparison.OrdinalIgnoreCase)) return "msi";
            if (!string.IsNullOrEmpty(app) && v != null)
            {
                foreach (string n in v.Names) if (string.Equals(n, app, StringComparison.OrdinalIgnoreCase)) return "product";
            }
            return "";
        }
    }

    public static class RelatedLogs
    {
        sealed class Cand
        {
            public string Path;
            public DateTime Written;
            public int Group;
        }

        // Are all the open logs this PC's own live logs (and local event channels)? Only then are the system folders searched.
        public static bool IsLive(Store st, IFileProbe probe)
        {
            if (st == null || probe == null) return false;
            int files = 0;
            foreach (LogSource s in st.Sources)
            {
                string p = s.Path ?? "";
                if (EventLogs.IsChannel(p))
                {
                    string computer, channel;
                    EventLogs.Split(p, out computer, out channel);
                    if (!string.IsNullOrEmpty(computer) && !LogLocations.IsLocal(computer)) return false;
                    continue;
                }
                if (MsiMatch.IsUnc(p)) return false;
                files++;
                if (!InLiveFolder(p, probe)) return false;
            }
            return files > 0 || st.Sources.Count > 0;
        }

        static bool InLiveFolder(string path, IFileProbe probe)
        {
            string dir = MsiMatch.Norm(MsiMatch.Dir(path));
            string win = MsiMatch.Norm(probe.WindowsFolder), pd = MsiMatch.Norm(probe.ProgramData);
            if (win.Length > 0 && (Under(dir, win + "\\ccm\\logs") || Under(dir, win + "\\logs") || Under(dir, win + "\\temp"))) return true;
            if (pd.Length > 0 && Under(dir, pd + "\\microsoft\\intunemanagementextension\\logs")) return true;
            return false;
        }

        // The folder of an open log may be searched two levels down: not a drive root, and not a folder of Windows or of the
        // programs unless all the open logs are this PC's live logs (then their folders are the live log folders).
        static bool CaseFolderOk(string dir, IFileProbe probe, bool live)
        {
            string d = MsiMatch.Norm(dir);
            if (d.Length <= 3 || (d.Length == 2 && d[1] == ':')) return false;
            if (live) return true;
            string win = MsiMatch.Norm(probe.WindowsFolder), pd = MsiMatch.Norm(probe.ProgramData);
            if (win.Length > 0 && Under(d, win)) return false;
            if (pd.Length > 0 && Under(d, pd)) return false;
            if (d.Length > 3 && d[1] == ':' && (Under(d, d.Substring(0, 2) + "\\program files") || Under(d, d.Substring(0, 2) + "\\program files (x86)"))) return false;
            return true;
        }

        static bool Under(string dir, string root)
        {
            return dir == root || dir.StartsWith(root + "\\", StringComparison.Ordinal);
        }

        // Does this problem want an installer log?
        static bool Wants(Problem p)
        {
            if (p.Kind != "app" && p.Kind != "ts") return false;
            if (p.Log != null) return false;
            if (p.Status == ProblemStatus.NotDetected) return p.RuleProductCode.Length > 0;
            if (p.Status != ProblemStatus.Failed) return false;
            return p.Cause == null || !p.Cause.Certain;
        }

        // Looks for the installer logs of failed installs next to the open logs and, for this PC's live logs, in its log folders.
        // Returns a NEW story with causes and logs filled; the story given is not changed. When nothing is found, or the search is
        // off, the same story is returned. Null when cancelled returns true. Reads only; never leaves this PC.
        public static Story Find(Story story, Store st, IFileProbe probe, RelatedOptions opt, Func<bool> cancelled)
        {
            if (story == null) return null;
            if (opt == null) opt = new RelatedOptions();
            if (!opt.Enabled || opt.PolicyOff || probe == null || st == null) return story;
            List<Problem> targets = new List<Problem>();
            List<Problem> scripts = new List<Problem>();
            foreach (Problem p in story.Problems)
            {
                if (Wants(p)) targets.Add(p);
                else if (p.Kind == "script" && p.Log == null) scripts.Add(p);
            }
            if (targets.Count == 0 && scripts.Count == 0) return story;
            Stopwatch sw = Stopwatch.StartNew();
            Func<bool> user = delegate { return cancelled != null && cancelled(); };
            Func<bool> stop = delegate { return user() || sw.ElapsedMilliseconds > opt.BudgetMs; };

            bool live = IsLive(st, probe);
            Story result = story.Copy();
            int found = 0;
            if (scripts.Count > 0) found += FindAgentLog(result, scripts, st, probe, live);
            if (targets.Count == 0) return found > 0 ? result : story;
            long minStart = long.MaxValue;
            foreach (Problem p in targets)
            {
                foreach (ProblemTry t in p.Tries) if (t.Start != Store.NoTime && t.Start < minStart) minStart = t.Start;
                if (p.First != Store.NoTime && p.First < minStart) minStart = p.First;
            }
            DateTime oldest = minStart == long.MaxValue ? DateTime.MinValue : new DateTime(minStart).AddMinutes(-10);

            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (LogSource s in st.Sources) seen.Add(MsiMatch.Norm(s.Path));
            List<Cand> cands = new List<Cand>();
            // 1. The path of /l*v, only on this PC where the path is real.
            if (live)
            {
                foreach (Problem p in targets)
                    foreach (ProblemTry t in p.Tries)
                    {
                        string arg = MsiMatch.LogArg(t.Command).Trim().Trim('"');
                        if (!MsiMatch.SafeLogArg(arg) || !probe.IsLocalDrive(arg)) continue;
                        if (seen.Contains(MsiMatch.Norm(arg))) continue;
                        ProbeFile f = probe.Stat(arg);
                        if (f == null) continue;
                        seen.Add(MsiMatch.Norm(arg));
                        Cand c = new Cand();
                        c.Path = arg; c.Written = f.Written; c.Group = 0;
                        cands.Add(c);
                    }
            }
            // 3. The folders of the open logs, two levels down.
            List<string> folders = new List<string>();
            foreach (LogSource s in st.Sources)
            {
                if (EventLogs.IsChannel(s.Path ?? "") || EventLogs.IsEvent(s.Path ?? "")) continue;
                string dir = MsiMatch.Dir(s.Path);
                if (dir.Length == 0 || MsiMatch.IsUnc(dir) || !probe.IsLocalDrive(dir)) continue;
                if (!CaseFolderOk(dir, probe, live)) continue;
                if (!folders.Contains(MsiMatch.Norm(dir))) { folders.Add(MsiMatch.Norm(dir)); AddFolder(cands, seen, probe, dir, 2, 1, oldest); }
                if (stop()) break;
            }
            // 4. Only this PC's own live logs: its log and temp folders.
            if (live && !stop())
            {
                string win = probe.WindowsFolder, pd = probe.ProgramData, tmp = probe.TempFolder;
                if (win.Length > 0) { AddFolder(cands, seen, probe, win + "\\Temp", 0, 2, oldest); AddFolder(cands, seen, probe, win + "\\CCM\\Logs", 0, 2, oldest); }
                if (tmp.Length > 0) AddFolder(cands, seen, probe, tmp, 0, 2, oldest);
                if (pd.Length > 0) AddFolder(cands, seen, probe, pd + "\\Microsoft\\IntuneManagementExtension\\Logs", 0, 2, oldest);
            }
            if (user()) return null;
            // Exact paths first, then case folders, then system folders; newest first inside a group.
            cands.Sort(delegate (Cand a, Cand b)
            {
                int c = a.Group.CompareTo(b.Group);
                return c != 0 ? c : b.Written.CompareTo(a.Written);
            });
            if (cands.Count > opt.MaxFiles) cands.RemoveRange(opt.MaxFiles, cands.Count - opt.MaxFiles);

            List<Problem> mine = new List<Problem>();
            foreach (Problem p in targets) mine.Add(result.Find(p.Id));
            foreach (Cand c in cands)
            {
                if (stop()) break;
                bool open = false;
                foreach (Problem p in mine) if (p != null && p.Log == null && Wants2(p)) open = true;
                if (!open) break;
                MsiVerdict header = null;
                try
                {
                    using (Stream s = probe.Open(c.Path))
                    {
                        if (s == null) continue;
                        header = MsiLog.Scan(s, 8192, stop);
                    }
                }
                catch (Exception) { continue; }
                if (header == null || !header.IsMsi) continue;
                bool amb;
                long t = MsiLog.ParseStart(header.StartText, out amb);
                if (t == Store.NoTime) t = c.Written.Ticks;
                MsiVerdict full = null;
                foreach (Problem p in mine)
                {
                    if (p == null || p.Log != null || !Wants2(p)) continue;
                    string how = Match(p, c, header, t);
                    if (how.Length == 0)
                    {
                        // Rule (c) needs the product names of the whole log, so read it when the time fits.
                        bool timeFits = false;
                        foreach (ProblemTry r in p.Tries) if (MsiMatch.InWindow(t, r)) timeFits = true;
                        if (!timeFits || p.App.Length == 0) continue;
                        if (full == null) full = ScanFull(probe, c.Path, opt, stop);
                        if (full == null) break;
                        how = Match(p, c, full, t);
                        if (how.Length == 0) continue;
                    }
                    if (full == null) full = ScanFull(probe, c.Path, opt, stop);
                    if (full == null) break;
                    Apply(p, c.Path, false, how, full);
                    found++;
                }
                if (user()) return null;
            }
            if (found > 0) { EventLinks.Link(result); return result; }
            return story;
        }

        // With Live on, the engine makes a new story every few seconds from the same logs. What the search found for a problem
        // that has not changed since (same id, status, attempts and last time) is carried into the new story, so the cause
        // does not come and go and the files are not read again. Returns how many problems got it.
        public static int Carry(Story from, Story to)
        {
            if (from == null || to == null || ReferenceEquals(from, to)) return 0;
            int n = 0;
            foreach (Problem p in to.Problems)
            {
                if (p.Log != null) continue;
                Problem o = from.Find(p.Id);
                if (o == null || o.Log == null || o.Log.Open) continue;
                if (o.Status != p.Status || o.Attempts != p.Attempts || o.Last != p.Last || o.Kind != p.Kind) continue;
                RelatedLog log = new RelatedLog();
                log.Path = o.Log.Path; log.Why = o.Log.Why; log.Open = false;
                p.Log = log;
                // Only a cause that the found log gave; the engine's own causes are in the new story already.
                if (o.Cause != null && MsiMatch.SamePath(o.Cause.LogPath, o.Log.Path))
                {
                    Cause k = new Cause();
                    k.Rule = o.Cause.Rule; k.Text = o.Cause.Text; k.Certain = o.Cause.Certain; k.Entry = -1;
                    k.LogPath = o.Cause.LogPath; k.LogLine = o.Cause.LogLine; k.LogText = o.Cause.LogText;
                    p.Cause = k;
                    p.Checks.Clear();
                    p.Checks.AddRange(o.Checks);
                }
                p.Fallback = o.Fallback;
                n++;
            }
            EventLinks.Link(to);
            return n;
        }

        // The person opened the installer log that the search had found for a problem. The engine links an open log to an
        // install only by its path, its name or a date it can read; a log found by its product and the time of the file
        // (a date such as 12/5/2026 can be read two ways) is not linked again, and its cause would move to a problem of its own.
        // The link the search proved is kept: the open log's problem folds into the app's problem, with its cause on the line of
        // the open log. Returns true when it did. Runs on the window's thread before the story is shown.
        public static bool Pin(Story s, string path, string problemId, string why)
        {
            if (s == null || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(problemId)) return false;
            Problem app = s.Find(problemId);
            if (app == null || (app.Kind != "app" && app.Kind != "ts")) return false;
            if (app.Log != null && app.Log.Open) return false;
            if (app.Cause != null && app.Cause.Certain) return false;
            Problem msi = null;
            foreach (Problem q in s.Problems)
                if (q.Kind == "msi" && q.Log != null && q.Log.Open && MsiMatch.SamePath(q.Log.Path, path)) { msi = q; break; }
            if (msi == null || msi.Cause == null) return false;
            RelatedLog log = new RelatedLog();
            log.Path = msi.Log.Path;
            log.Open = true;
            log.Why = (string.IsNullOrEmpty(why) ? "it was found for this install" : why) + " (open)";
            app.Log = log;
            app.Cause = msi.Cause;
            app.Fallback = "";
            app.Checks.Clear();
            app.Checks.AddRange(msi.Checks);
            foreach (int e in msi.Evidence) if (app.Evidence.Count < 400 && !app.Evidence.Contains(e)) app.Evidence.Add(e);
            app.Ranges.AddRange(msi.Ranges);
            if (app.Cause.Entry >= 0) app.KeyEntry = app.Cause.Entry;
            s.Problems.Remove(msi);
            EventLinks.Link(s);
            return true;
        }

        // AgentExecutor.log, when it is in the folder of an open log or in this PC's Intune log folder, and not open yet.
        static int FindAgentLog(Story result, List<Problem> scripts, Store st, IFileProbe probe, bool live)
        {
            List<string> paths = new List<string>();
            HashSet<string> open = new HashSet<string>(StringComparer.Ordinal);
            foreach (LogSource s in st.Sources) open.Add(MsiMatch.Norm(s.Path));
            foreach (LogSource s in st.Sources)
            {
                if (EventLogs.IsEvent(s.Path ?? "")) continue;
                string dir = MsiMatch.Dir(s.Path);
                if (dir.Length == 0 || MsiMatch.IsUnc(dir) || !probe.IsLocalDrive(dir)) continue;
                string p = dir + "\\AgentExecutor.log";
                if (!paths.Contains(p)) paths.Add(p);
            }
            if (live && probe.ProgramData.Length > 0) paths.Add(probe.ProgramData + "\\Microsoft\\IntuneManagementExtension\\Logs\\AgentExecutor.log");
            string hit = null;
            foreach (string p in paths)
            {
                if (open.Contains(MsiMatch.Norm(p))) return 0;
                if (hit == null && probe.Stat(p) != null) hit = p;
            }
            if (hit == null) return 0;
            int n = 0;
            foreach (Problem sp in scripts)
            {
                Problem mine = result.Find(sp.Id);
                if (mine == null || mine.Log != null) continue;
                RelatedLog log = new RelatedLog();
                log.Path = hit;
                log.Why = "AgentExecutor.log has the script's output";
                mine.Log = log;
                n++;
            }
            return n;
        }

        static bool Wants2(Problem p)
        {
            return p.Kind == "app" || p.Kind == "ts";
        }

        static string Match(Problem p, Cand c, MsiVerdict v, long t)
        {
            // Newest try first.
            for (int i = p.Tries.Count - 1; i >= 0; i--)
            {
                string how = MsiMatch.Matches(p.Tries[i], p.App, c.Path, c.Group == 2, v, t);
                if (how.Length > 0) return how;
            }
            return "";
        }

        static MsiVerdict ScanFull(IFileProbe probe, string path, RelatedOptions opt, Func<bool> stop)
        {
            try
            {
                using (Stream s = probe.Open(path))
                {
                    if (s == null) return null;
                    MsiVerdict v = MsiLog.Scan(s, opt.MaxBytes, stop);
                    if (v == null || v.Cancelled) return null;
                    return v;
                }
            }
            catch (Exception) { return null; }
        }

        static void AddFolder(List<Cand> cands, HashSet<string> seen, IFileProbe probe, string folder, int depth, int group, DateTime oldest)
        {
            if (string.IsNullOrEmpty(folder) || MsiMatch.IsUnc(folder) || !probe.IsLocalDrive(folder)) return;
            foreach (ProbeFile f in probe.List(folder, depth))
            {
                if (f.Written < oldest) continue;
                if (MsiMatch.IsUnc(f.Path)) continue;
                string key = MsiMatch.Norm(f.Path);
                if (seen.Contains(key)) continue;
                seen.Add(key);
                Cand c = new Cand();
                c.Path = f.Path; c.Written = f.Written; c.Group = group;
                cands.Add(c);
            }
        }

        // Puts the log and its cause on the problem. open: the log is one of the open logs, so the cause line is an entry of the store.
        public static void Apply(Problem p, string path, bool open, string how, MsiVerdict v)
        {
            RelatedLog log = new RelatedLog();
            log.Path = path;
            log.Open = open;
            log.Why = how == "path" ? "the install command wrote its log to this file" : how == "leaf" ? "it has the file name that the install command logs to" : how == "msi" ? "it is the log of the same MSI file, written while the install ran" : "it is the log of the same product, written while the install ran";
            p.Log = log;
            string leaf = MsiMatch.Leaf(path);
            if (p.Status == ProblemStatus.NotDetected)
            {
                if (v.ProductCode.Length > 0 && p.RuleProductCode.Length > 0 && !string.Equals(v.ProductCode, p.RuleProductCode, StringComparison.OrdinalIgnoreCase))
                {
                    Cause k = new Cause();
                    k.Rule = "detect-productcode";
                    k.Text = "The package installed product code " + v.ProductCode + "; the detection rule looks for " + p.RuleProductCode + ".";
                    k.Certain = true;
                    k.LogPath = path;
                    k.Entry = open ? v.ProductCodeTag : -1;
                    k.LogLine = v.ProductCodeLine;
                    k.LogText = "ProductCode = " + v.ProductCode;
                    p.Cause = k;
                    p.Checks.Clear();
                    p.Checks.Add("Change the detection rule to the product code of this package, " + v.ProductCode + ", or use a rule that does not depend on it.");
                    p.Checks.Add("Check that the right version of the package was uploaded.");
                }
                return;
            }
            if (v.Hit != null)
            {
                Cause k = new Cause();
                k.Rule = v.Hit.Rule.Id;
                k.Text = v.Hit.Text;
                k.Certain = true;
                k.LogPath = path;
                k.Entry = open ? v.HitTag : -1;
                k.LogLine = v.HitLine;
                k.LogText = Trim(v.Hit.Line);
                p.Cause = k;
                p.Fallback = "";
                p.Checks.Clear();
                foreach (string c in v.Hit.Checks) if (p.Checks.Count < 3) p.Checks.Add(c);
            }
            else if (v.Failed)
            {
                Cause k = new Cause();
                k.Rule = "msi-where";
                k.Certain = false;
                k.Entry = open ? v.FailTag : -1;
                k.Text = (v.Action.Length > 0 ? "The action " + v.Action : "An action") + " failed (Return value 3) in " + leaf + ", line " + v.FailLine.ToString("N0", CultureInfo.InvariantCulture) + ".";
                k.LogPath = path;
                k.LogLine = v.FailLine;
                k.LogText = v.FailText;
                p.Cause = k;
                p.Fallback = "";
                p.Checks.Clear();
                p.Checks.Add("Read the 20 lines above line " + v.FailLine.ToString("N0", CultureInfo.InvariantCulture) + " in " + leaf + ".");
            }
            else
            {
                p.Fallback = "LogVice can't tell the cause from these logs. Open the MSI log to see more.";
            }
        }

        static string Trim(string s)
        {
            if (s == null) return "";
            s = s.Trim();
            return s.Length > 300 ? s.Substring(0, 299) + "\u2026" : s;
        }
    }
}
