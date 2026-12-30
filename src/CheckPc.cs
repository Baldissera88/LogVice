namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Security;
    using System.Text.RegularExpressions;

    public sealed class CheckFile
    {
        public string Path;
        public long Size;
        public DateTime Written;
    }

    // What "Check this PC" needs from the computer. The real one reads this PC; tests give their own.
    public sealed class CheckEnv
    {
        public ViewEnv Env = ViewEnv.Local();
        public DateTime Now = DateTime.Now;
        public int Days = CheckPc.Days;
        public int MaxFiles = 60;
        public long MaxBytes = 200L << 20;
        // The files of a folder that match a name with * and ?. Empty when the folder is not there; throws when Windows refuses it.
        public Func<string, string, CheckFile[]> List = CheckPc.ListFiles;
        // False when Windows refuses to read the file.
        public Func<string, bool> Readable = CheckPc.CanRead;
    }

    // What the check reads, and what it could not.
    public sealed class CheckRun
    {
        public List<string> Paths = new List<string>();
        // Rows older than this are not loaded.
        public long From;
        public List<string> RefusedFiles = new List<string>();
        public List<string> RefusedFolders = new List<string>();
        public List<string> LeftOut = new List<string>();
        // Set when the logs have been read.
        public int Read, Failed, Refused;
        public bool Stopped;

        // What the load gave. A log that Stop left unread, or read in part, keeps the check stopped after a later merge too.
        public void Count(IEnumerable<LogSource> sources, bool stopped)
        {
            Read = Failed = Refused = 0;
            Stopped = stopped;
            foreach (LogSource src in sources)
            {
                if (!Has(src.Path)) continue;
                if (src.Denied) Refused++;
                else if (src.Error != null) Failed++;
                else if (!src.Started) Stopped = true;
                else
                {
                    Read++;
                    if (src.Partial) Stopped = true;
                }
            }
        }

        // Every log that is open is one of the check's: none was merged in by hand.
        public bool Holds(List<LogSource> sources)
        {
            foreach (LogSource src in sources) if (!Has(src.Path)) return false;
            return true;
        }

        public bool Has(string path)
        {
            foreach (string p in Paths) if (string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // The same set of logs, in any order.
        public bool Matches(List<string> paths)
        {
            if (paths.Count != Paths.Count) return false;
            foreach (string p in paths) if (!Has(p)) return false;
            return true;
        }

        public int AllRefused
        {
            get { return RefusedFiles.Count + Refused + RefusedFolders.Count; }
        }

        // Something was not looked at, so "no problems" is not the whole answer.
        public bool Incomplete
        {
            get { return AllRefused > 0 || Failed > 0 || LeftOut.Count > 0 || Stopped; }
        }
    }

    // "Check this PC": the logs of the built-in views and the System and Application event logs, from the last days only.
    public static class CheckPc
    {
        public const int Days = 7;
        public const string Period = "the last 7 days";
        public static readonly string[] Channels = { "System", "Application" };

        // The file patterns of the built-in views, without the ETL traces (slow to decode) and their event logs. ConfigMgr
        // rolls a log over into a .lo_ file, so those are looked for too.
        public static List<string> Patterns()
        {
            List<string> l = new List<string>();
            foreach (SavedView v in BuiltInViews.All())
                foreach (string s in v.Logs)
                {
                    if (EventLogs.IsChannel(s) || s.EndsWith(".etl", StringComparison.OrdinalIgnoreCase)) continue;
                    if (!l.Contains(s)) l.Add(s);
                    if (s.IndexOf(@"\CCM\Logs\", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        string rolled = s.Substring(0, s.Length - 4) + ".lo_";
                        if (!l.Contains(rolled)) l.Add(rolled);
                    }
                }
            return l;
        }

        public static CheckFile[] ListFiles(string dir, string pattern)
        {
            List<CheckFile> list = new List<CheckFile>();
            try
            {
                Regex rx = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                foreach (FileInfo f in new DirectoryInfo(dir).GetFiles(pattern))
                {
                    if (!rx.IsMatch(f.Name)) continue;
                    // The folder's own list can be behind for a log that a service keeps open. Refresh asks the file.
                    f.Refresh();
                    CheckFile c = new CheckFile();
                    c.Path = f.FullName;
                    c.Size = f.Length;
                    c.Written = f.LastWriteTime;
                    list.Add(c);
                }
            }
            catch (UnauthorizedAccessException) { throw; }
            catch (SecurityException) { throw new UnauthorizedAccessException(); }
            catch (Exception) { }
            return list.ToArray();
        }

        public static bool CanRead(string path)
        {
            try
            {
                using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) { }
            }
            catch (UnauthorizedAccessException) { return false; }
            // Anything else is told when the log is read.
            catch (Exception) { }
            return true;
        }

        sealed class Candidate
        {
            public CheckFile File;
            public bool Newest;
        }

        public static CheckRun Plan(CheckEnv env)
        {
            CheckRun run = new CheckRun();
            DateTime from = env.Now.AddDays(-env.Days);
            run.From = from.Ticks;
            List<Candidate> found = new List<Candidate>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string entry in Patterns())
            {
                string full = ViewPaths.Expand(entry, env.Env.Var);
                if (full == null) continue;
                full = full.Replace('\\', env.Env.Sep);
                int cut = full.LastIndexOf(env.Env.Sep);
                if (cut <= 0) continue;
                string dir = full.Substring(0, cut);
                if (run.RefusedFolders.Contains(dir)) continue;
                CheckFile[] files;
                try { files = env.List(dir, full.Substring(cut + 1)); }
                catch (UnauthorizedAccessException) { run.RefusedFolders.Add(dir); continue; }
                Candidate newest = null;
                foreach (CheckFile f in files)
                {
                    if (f.Written < from || !seen.Add(f.Path)) continue;
                    Candidate c = new Candidate();
                    c.File = f;
                    found.Add(c);
                    if (newest == null || f.Written > newest.File.Written) newest = c;
                }
                if (newest != null) newest.Newest = true;
            }
            // The log that is written now of every kind comes before the older parts.
            found.Sort(delegate (Candidate a, Candidate b)
            {
                if (a.Newest != b.Newest) return a.Newest ? -1 : 1;
                int c = b.File.Written.CompareTo(a.File.Written);
                return c != 0 ? c : string.Compare(a.File.Path, b.File.Path, StringComparison.OrdinalIgnoreCase);
            });
            long bytes = 0;
            foreach (Candidate c in found)
            {
                if (!env.Readable(c.File.Path)) { run.RefusedFiles.Add(c.File.Path); continue; }
                if (run.Paths.Count >= env.MaxFiles || bytes + c.File.Size > env.MaxBytes) { run.LeftOut.Add(c.File.Path); continue; }
                bytes += c.File.Size;
                run.Paths.Add(c.File.Path);
            }
            foreach (string ch in Channels)
            {
                string p = EventLogs.Make(null, ch);
                // On Windows both are always there: one that cannot be opened is told as not read, not left out in silence.
                if (env.Env.Channel(p) || Environment.OSVersion.Platform == PlatformID.Win32NT) run.Paths.Add(p);
            }
            return run;
        }

        static string N(int n, string one, string many)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }

        // "2 logs need administrator rights." or null.
        public static string RefusedText(CheckRun r)
        {
            int files = r.RefusedFiles.Count + r.Refused, folders = r.RefusedFolders.Count;
            if (files + folders == 0) return null;
            string what = files > 0 ? N(files, "log", "logs") : "";
            if (folders > 0) what += (what.Length > 0 ? " and " : "") + N(folders, "log folder", "log folders");
            return what + (files + folders == 1 ? " needs" : " need") + " administrator rights.";
        }

        static string Gaps(CheckRun r)
        {
            string s = "";
            string refused = RefusedText(r);
            if (refused != null) s += " " + refused;
            if (r.Failed > 0) s += " " + N(r.Failed, "log", "logs") + " could not be read.";
            if (r.LeftOut.Count > 0)
            {
                string names = System.IO.Path.GetFileName(r.LeftOut[0]);
                if (r.LeftOut.Count > 1) names += " and " + (r.LeftOut.Count - 1) + " more";
                s += " Left out to keep it fast: " + names + ".";
            }
            if (r.Stopped) s += " Reading was stopped early.";
            return s;
        }

        // The line over the list after a check.
        public static string Line(CheckRun r)
        {
            return "This PC, " + Period + ": " + N(r.Read, "log", "logs") + " read. Older lines are not loaded." + Gaps(r);
        }

        public static string NothingText(CheckRun r)
        {
            return "No logs with lines from " + Period + " were " + (r.AllRefused + r.Failed + r.LeftOut.Count > 0 || r.Stopped ? "read" : "found") + " on this PC." + Gaps(r);
        }

        // The headline when nothing is wrong: it names the period, and does not sound like an all-clear when logs were missed.
        public static string HealthyHeadline(CheckRun r)
        {
            if (!r.Incomplete) return "No problems found in " + N(r.Read, "log", "logs") + " from " + Period + ".";
            string missed = r.AllRefused + r.Failed + r.LeftOut.Count > 0 ? " Not all logs were checked." : " Reading was stopped early.";
            return "No problems in the " + N(r.Read, "log", "logs") + " that could be read from " + Period + "." + missed;
        }
    }
}
