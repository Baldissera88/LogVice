namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics.Eventing.Reader;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // A saved view: which logs to open, how to filter them and whether Live is on.
    public sealed class SavedView
    {
        public const int MaxLogs = 40;
        public const int MaxName = 60;

        public string Name = "";
        // What the view is for. Only the built-in views have one.
        public string About = "";
        public bool BuiltIn;
        // Paths, wildcards in the file name and evt: channels. %WINDIR%-style variables are allowed. Empty keeps the open logs.
        public List<string> Logs = new List<string>();
        public SessionFilter Filter = new SessionFilter();
        // Only the rows of the last N minutes before the newest row. 0 is no limit.
        public int LastMinutes;
        public bool Live = true;

        public SavedView Clone()
        {
            SavedView v = new SavedView();
            v.Name = Name;
            v.About = About;
            v.Logs.AddRange(Logs);
            v.Filter = CloneFilter(Filter);
            v.LastMinutes = LastMinutes;
            v.Live = Live;
            return v;
        }

        public static SessionFilter CloneFilter(SessionFilter f)
        {
            SessionFilter c = new SessionFilter();
            if (f == null) return c;
            c.Text = f.Text;
            c.Regex = f.Regex;
            c.Exclude = f.Exclude;
            c.Severities = f.Severities;
            c.Component = f.Component;
            c.Thread = f.Thread;
            c.Highlight = f.Highlight;
            return c;
        }

        // A short line for lists: the logs and the filter in words.
        public string Summary()
        {
            List<string> parts = new List<string>();
            if (Logs.Count == 0) parts.Add("the logs that are open");
            else
            {
                List<string> names = new List<string>();
                foreach (string l in Logs)
                {
                    string n = ViewPaths.ShortName(l);
                    if (!names.Contains(n)) names.Add(n);
                }
                string head = string.Join(", ", names.GetRange(0, Math.Min(3, names.Count)).ToArray());
                parts.Add(head + (names.Count > 3 ? " and " + (names.Count - 3) + " more" : ""));
            }
            string f = Ticket.Describe(Filter);
            if (f != null) parts.Add(f);
            if (LastMinutes > 0) parts.Add("last " + ViewJson.LimitText(LastMinutes));
            return string.Join(" \u00B7 ", parts.ToArray());
        }
    }

    // The five views that come with LogVice. They cannot be changed, only copied.
    public static class BuiltInViews
    {
        const string Ccm = @"%WINDIR%\CCM\Logs\";
        const string Ime = @"%ProgramData%\Microsoft\IntuneManagementExtension\Logs\";

        static SavedView Make(string name, string about, int severities, params string[] logs)
        {
            SavedView v = new SavedView();
            v.Name = name;
            v.About = about;
            v.BuiltIn = true;
            v.Logs.AddRange(logs);
            v.Filter.Severities = severities;
            return v;
        }

        public static List<SavedView> All()
        {
            List<SavedView> l = new List<SavedView>();
            l.Add(Make("App install failures", "The client logs that install and detect apps, and the Intune app logs. Errors and warnings.", 6,
                Ccm + "AppEnforce*.log", Ccm + "AppDiscovery*.log", Ccm + "AppIntentEval*.log", Ccm + "CAS*.log", Ccm + "ContentTransferManager*.log",
                Ime + "AppWorkload*.log", Ime + "IntuneManagementExtension*.log"));
            l.Add(Make("Task sequence errors", "Every smsts log in the places LogVice looks. Errors only.", 4,
                Ccm + "smsts*.log", Ccm + @"SMSTSLog\smsts*.log", @"%SystemDrive%\_SMSTaskSequence\Logs\smsts*.log", @"%SystemDrive%\_SMSTaskSequence\Logs\Smstslog\smsts*.log", @"%SystemDrive%\SMSTSLog\smsts*.log"));
            l.Add(Make("Windows Update problems", "Windows Update, servicing and the client's update logs. Errors and warnings.", 6,
                @"%WINDIR%\Logs\WindowsUpdate\WindowsUpdate*.etl", @"%WINDIR%\Logs\CBS\CBS*.log", Ccm + "WUAHandler*.log", Ccm + "UpdatesDeployment*.log", Ccm + "UpdatesHandler*.log"));
            l.Add(Make("Intune policy and scripts", "The Intune Management Extension logs, the script logs and the device management event log.", 7,
                Ime + "IntuneManagementExtension*.log", Ime + "AppWorkload*.log", Ime + "AgentExecutor*.log", Ime + "HealthScripts*.log",
                "evt:Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin"));
            l.Add(Make("Client health", "Client identity, messaging, location and the client service. Errors only.", 4,
                Ccm + "ClientIDManagerStartup*.log", Ccm + "CcmMessaging*.log", Ccm + "LocationServices*.log", Ccm + "CcmExec*.log"));
            return l;
        }
    }

    // Where the logs of a view are looked for: this PC, another computer, or the made-up demo folder.
    public sealed class ViewEnv
    {
        public string Computer;
        public string DemoFolder;
        public char Sep = Path.DirectorySeparatorChar;
        public Func<string, string> Var = delegate (string n) { return Environment.GetEnvironmentVariable(n); };
        public Func<string, string, string[]> Files = ViewPaths.ListFiles;
        public Func<string, bool> Channel = delegate (string p) { return ViewChannels.There(p); };

        public static ViewEnv Local()
        {
            return new ViewEnv();
        }

        // A computer on the network: %WINDIR% and the other variables are the usual places on drive C, and the files are read from its admin shares.
        public static ViewEnv Remote(string computer)
        {
            ViewEnv e = new ViewEnv();
            e.Computer = computer;
            e.Sep = '\\';
            e.Var = RemoteVar;
            return e;
        }

        // The demo logs are all in one folder, so a file is found by its name.
        public static ViewEnv Demo(string folder)
        {
            ViewEnv e = new ViewEnv();
            e.DemoFolder = folder;
            e.Channel = delegate (string p) { return false; };
            return e;
        }

        static string RemoteVar(string name)
        {
            switch ((name ?? "").ToUpperInvariant())
            {
                case "WINDIR":
                case "SYSTEMROOT": return @"C:\Windows";
                case "PROGRAMDATA":
                case "ALLUSERSPROFILE": return @"C:\ProgramData";
                case "SYSTEMDRIVE": return "C:";
                case "PROGRAMFILES":
                case "PROGRAMW6432": return @"C:\Program Files";
                case "PROGRAMFILES(X86)": return @"C:\Program Files (x86)";
                default: return null;
            }
        }
    }

    // Whether an event log channel is there. The Eventing types stay in these small methods, inside try.
    static class ViewChannels
    {
        public static bool There(string path)
        {
            try
            {
                string computer, channel;
                EventLogs.Split(path, out computer, out channel);
                return Exists(computer, channel);
            }
            catch (Exception) { return false; }
        }

        static bool Exists(string computer, string channel)
        {
            using (EventLogSession s = EventLogs.Session(computer))
            {
                EventLogConfiguration c = new EventLogConfiguration(channel, s);
                c.Dispose();
                return true;
            }
        }
    }

    // What a view opens on a computer, and what it had to leave out.
    public sealed class ViewPlan
    {
        public List<string> Paths = new List<string>();
        public List<string> Skipped = new List<string>();
        public string Computer;

        // A sentence about the logs that were not found, or null when all were.
        public string Note()
        {
            if (Skipped.Count == 0) return null;
            int show = Math.Min(4, Skipped.Count);
            string list = string.Join(", ", Skipped.GetRange(0, show).ToArray());
            if (Skipped.Count > show) list += " and " + (Skipped.Count - show) + " more";
            string where = string.IsNullOrEmpty(Computer) ? "this PC" : Computer;
            return "Not found on " + where + ", so skipped: " + list + ".";
        }
    }

    // Resolves the logs of a view in the background, one thread per computer, so a computer that does not answer holds up
    // neither the window nor the logs on the other computers.
    public static class ViewResolver
    {
        // done is called once, on a background thread, with the plan.
        public static void Start(SavedView v, ViewEnv env, Action<ViewPlan> done)
        {
            List<string> hosts = new List<string>();
            Dictionary<string, SavedView> parts = new Dictionary<string, SavedView>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in v.Logs)
            {
                string h = HostOf((raw ?? "").Trim(), env);
                SavedView part;
                if (!parts.TryGetValue(h, out part))
                {
                    part = new SavedView();
                    part.Name = v.Name;
                    parts[h] = part;
                    hosts.Add(h);
                }
                part.Logs.Add(raw);
            }
            if (hosts.Count == 0) hosts.Add("");
            if (!parts.ContainsKey(hosts[0])) parts[hosts[0]] = new SavedView();
            ViewPlan[] plans = new ViewPlan[hosts.Count];
            int left = hosts.Count;
            for (int i = 0; i < hosts.Count; i++)
            {
                int index = i;
                SavedView part = parts[hosts[i]];
                ThreadPool.QueueUserWorkItem(delegate
                {
                    ViewPlan plan;
                    try { plan = ViewPaths.Resolve(part, env); }
                    catch (Exception) { plan = new ViewPlan(); plan.Computer = env.Computer; }
                    plans[index] = plan;
                    if (Interlocked.Decrement(ref left) == 0) done(Merge(plans, env));
                });
            }
        }

        static ViewPlan Merge(ViewPlan[] plans, ViewEnv env)
        {
            ViewPlan all = new ViewPlan();
            all.Computer = env.Computer;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (ViewPlan p in plans)
            {
                foreach (string f in p.Paths) if (seen.Add(f)) all.Paths.Add(f);
                foreach (string s in p.Skipped) if (!all.Skipped.Contains(s)) all.Skipped.Add(s);
            }
            return all;
        }

        // The computer an entry is read from: the view's computer, the one named in an event log or UNC path, or "" for this PC.
        static string HostOf(string entry, ViewEnv env)
        {
            if (!string.IsNullOrEmpty(env.Computer)) return env.Computer;
            if (entry.Length == 0 || env.DemoFolder != null) return "";
            if (EventLogs.IsChannel(entry))
            {
                string comp, chan;
                EventLogs.Split(entry, out comp, out chan);
                return comp ?? "";
            }
            return RecentCheck.Host(entry);
        }
    }

    public static class ViewPaths
    {
        public const int MaxPerEntry = 20;

        static readonly Regex VarRx = new Regex("%([^%]+)%", RegexOptions.CultureInvariant);

        // The text after the last backslash or slash, for lists.
        public static string ShortName(string entry)
        {
            if (string.IsNullOrEmpty(entry)) return "";
            if (EventLogs.IsChannel(entry)) return EventLogs.DisplayName(entry);
            int i = Math.Max(entry.LastIndexOf('\\'), entry.LastIndexOf('/'));
            return i >= 0 && i < entry.Length - 1 ? entry.Substring(i + 1) : entry;
        }

        // %NAME% replaced with its value. Null when a name has no value.
        public static string Expand(string text, Func<string, string> vars)
        {
            bool missing = false;
            string r = VarRx.Replace(text, delegate (Match m)
            {
                string v = vars(m.Groups[1].Value);
                if (string.IsNullOrEmpty(v)) { missing = true; return m.Value; }
                return v.TrimEnd('\\', '/');
            });
            return missing ? null : r;
        }

        static Regex WildRx(string pattern)
        {
            return new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // The files of a folder that match a name with * and ?, newest first. An empty list when the folder is not there.
        public static string[] ListFiles(string dir, string pattern)
        {
            List<string> result = new List<string>();
            try
            {
                DirectoryInfo d = new DirectoryInfo(dir);
                if (!d.Exists) return new string[0];
                Regex rx = WildRx(pattern);
                List<FileInfo> files = new List<FileInfo>();
                foreach (FileInfo f in d.GetFiles(pattern)) if (rx.IsMatch(f.Name)) files.Add(f);
                files.Sort(delegate (FileInfo a, FileInfo b)
                {
                    int c = b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                    return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
                });
                foreach (FileInfo f in files) result.Add(f.FullName);
            }
            catch (Exception) { }
            return result.ToArray();
        }

        // The paths a view opens. A log that is not there is left out and named in Skipped.
        public static ViewPlan Resolve(SavedView v, ViewEnv env)
        {
            ViewPlan plan = new ViewPlan();
            plan.Computer = env.Computer;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> foundNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string raw in v.Logs)
            {
                string entry = (raw ?? "").Trim();
                if (entry.Length == 0) continue;
                if (EventLogs.IsChannel(entry))
                {
                    string comp, chan;
                    EventLogs.Split(entry, out comp, out chan);
                    if (string.IsNullOrEmpty(comp)) comp = env.Computer;
                    string p = EventLogs.Make(comp, chan);
                    if (env.Channel(p)) { if (seen.Add(p)) plan.Paths.Add(p); }
                    else AddSkipped(plan, ShortName(entry));
                    continue;
                }
                string name = ShortName(entry);
                string[] found = FindFiles(entry, env);
                if (found.Length == 0) { AddSkipped(plan, name); continue; }
                foundNames.Add(name);
                foreach (string f in found) if (seen.Add(f)) plan.Paths.Add(f);
            }
            // A kind of log that was found in one folder is not missing because another folder of the list lacks it.
            plan.Skipped.RemoveAll(delegate (string n) { return foundNames.Contains(n); });
            return plan;
        }

        // Several folders can hold the same kind of file (smsts*.log), and the note should name it once.
        static void AddSkipped(ViewPlan plan, string name)
        {
            if (!plan.Skipped.Contains(name)) plan.Skipped.Add(name);
        }

        static string[] FindFiles(string entry, ViewEnv env)
        {
            // The demo files are all in one folder: only the name counts.
            if (env.DemoFolder != null)
            {
                int cutDemo = Math.Max(entry.LastIndexOf('\\'), entry.LastIndexOf('/'));
                string[] demo = env.Files(env.DemoFolder, cutDemo >= 0 ? entry.Substring(cutDemo + 1) : entry);
                if (demo.Length <= MaxPerEntry) return demo;
                string[] capped = new string[MaxPerEntry];
                Array.Copy(demo, capped, MaxPerEntry);
                return capped;
            }
            string expanded = Expand(entry, env.Var);
            if (expanded == null) return new string[0];
            string norm = expanded.Replace('\\', env.Sep).Replace('/', env.Sep);
            int cut = norm.LastIndexOf(env.Sep);
            if (cut <= 0 || cut >= norm.Length - 1) return new string[0];
            string dir = norm.Substring(0, cut), pattern = norm.Substring(cut + 1);
            if (!string.IsNullOrEmpty(env.Computer))
            {
                if (!Regex.IsMatch(dir, @"^[A-Za-z]:(\\|$)")) return new string[0];
                SessionSource s = new SessionSource();
                s.Computer = env.Computer;
                s.Path = dir;
                dir = s.ToPath();
            }
            string[] hits = env.Files(dir, pattern);
            if (hits.Length <= MaxPerEntry) return hits;
            string[] cap = new string[MaxPerEntry];
            Array.Copy(hits, cap, MaxPerEntry);
            return cap;
        }

        // A path written with %WINDIR% and %ProgramData% where it starts with those folders, so a saved view also works on another PC.
        public static string Compact(string path, Func<string, string> vars)
        {
            if (string.IsNullOrEmpty(path) || EventLogs.IsChannel(path)) return path;
            string[] names = { "WINDIR", "ProgramData" };
            foreach (string n in names)
            {
                string v = vars(n);
                if (string.IsNullOrEmpty(v)) continue;
                v = v.TrimEnd('\\', '/');
                if (path.Length > v.Length + 1 && path.StartsWith(v, StringComparison.OrdinalIgnoreCase) && (path[v.Length] == '\\' || path[v.Length] == '/'))
                    return "%" + n + "%" + path.Substring(v.Length);
            }
            return path;
        }
    }

    // The time limit of a view: the last N minutes before the newest row of the logs.
    public static class ViewTime
    {
        public static long Newest(Store st)
        {
            long newest = Store.NoTime;
            for (int i = 0; i < st.Count; i++)
            {
                long t = st.Time[i];
                if (t != Store.NoTime && t > newest) newest = t;
            }
            return newest;
        }

        // The start of the limit, or NoTime when there is no limit or no row has a time.
        public static long From(long newest, int minutes)
        {
            if (minutes <= 0 || newest == Store.NoTime) return Store.NoTime;
            return newest - TimeSpan.FromMinutes(minutes).Ticks;
        }

        // How many minutes a From limit reaches back from the newest row. At least 1, at most a year.
        public static int Minutes(long newest, long from)
        {
            if (newest == Store.NoTime || from == long.MinValue || from >= newest) return 0;
            long m = (long)Math.Ceiling(new TimeSpan(newest - from).TotalMinutes);
            return (int)Math.Max(1, Math.Min(m, 60 * 24 * 365));
        }
    }

    // Views as versioned JSON: the Views setting and the .logviceview files.
    public static class ViewJson
    {
        public const string Extension = ".logviceview";
        public const int FormatVersion = 1;

        public static string ToJson(IList<SavedView> list)
        {
            JsonWriter w = new JsonWriter();
            w.Begin(null);
            w.Num("logviceviews", FormatVersion);
            w.BeginArray("views");
            foreach (SavedView v in list)
            {
                w.Begin(null);
                w.Str("name", v.Name);
                w.BeginArray("logs");
                foreach (string l in v.Logs) w.Str(null, l);
                w.End();
                SessionFilter f = v.Filter ?? new SessionFilter();
                w.Begin("filter");
                w.Str("text", f.Text ?? "");
                w.Bool("regex", f.Regex);
                w.Bool("exclude", f.Exclude);
                w.BeginArray("severities");
                if ((f.Severities & 4) != 0) w.Str(null, "error");
                if ((f.Severities & 2) != 0) w.Str(null, "warning");
                if ((f.Severities & 1) != 0) w.Str(null, "info");
                w.End();
                w.Str("component", string.IsNullOrEmpty(f.Component) ? null : f.Component);
                w.Str("thread", string.IsNullOrEmpty(f.Thread) ? null : f.Thread);
                w.Str("highlight", string.IsNullOrEmpty(f.Highlight) ? null : f.Highlight);
                w.End();
                w.Num("lastMinutes", v.LastMinutes);
                w.Bool("live", v.Live);
                w.End();
            }
            w.End();
            w.End();
            return w.ToString() + "\n";
        }

        // Reads views. Throws FormatException with a sentence for the user when the text is not a list of views.
        public static List<SavedView> Parse(string text)
        {
            bool complete;
            Dictionary<string, object> root = Json.Parse(text ?? "", out complete) as Dictionary<string, object>;
            long? ver = root == null || !complete ? null : Json.Long(Json.Get(root, "logviceviews"));
            if (!ver.HasValue) throw new FormatException("This is not a LogVice view file.");
            if (ver.Value > FormatVersion) throw new FormatException("This view file was made by a newer LogVice. Update LogVice to read it.");
            List<SavedView> list = new List<SavedView>();
            List<object> items = Json.Get(root, "views") as List<object>;
            if (items == null) return list;
            foreach (object o in items)
            {
                SavedView v = One(o as Dictionary<string, object>);
                if (v != null) list.Add(v);
            }
            return list;
        }

        static string Clean(string s, int max)
        {
            if (s == null) return null;
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        static string NullIfEmpty(string s)
        {
            return string.IsNullOrEmpty(s) ? null : s;
        }

        static SavedView One(Dictionary<string, object> d)
        {
            if (d == null) return null;
            SavedView v = new SavedView();
            v.Name = Clean(Json.Text(Json.Get(d, "name")), SavedView.MaxName) ?? "";
            if (v.Name.Length == 0) return null;
            List<object> logs = Json.Get(d, "logs") as List<object>;
            if (logs != null)
            {
                foreach (object o in logs)
                {
                    string p = Clean(Json.Text(o), 520);
                    if (!string.IsNullOrEmpty(p) && v.Logs.Count < SavedView.MaxLogs) v.Logs.Add(p);
                }
            }
            Dictionary<string, object> f = Json.Get(d, "filter") as Dictionary<string, object>;
            if (f != null)
            {
                v.Filter.Text = Json.Text(Json.Get(f, "text")) ?? "";
                v.Filter.Regex = Json.Get(f, "regex") is bool && (bool)Json.Get(f, "regex");
                v.Filter.Exclude = Json.Get(f, "exclude") is bool && (bool)Json.Get(f, "exclude");
                List<object> sev = Json.Get(f, "severities") as List<object>;
                if (sev != null && sev.Count > 0)
                {
                    int bits = 0;
                    foreach (object o in sev)
                    {
                        string n = (Json.Text(o) ?? "").ToLowerInvariant();
                        if (n == "error" || n == "errors") bits |= 4;
                        else if (n == "warning" || n == "warnings") bits |= 2;
                        else if (n == "info" || n == "information") bits |= 1;
                    }
                    if (bits != 0) v.Filter.Severities = bits;
                }
                v.Filter.Component = NullIfEmpty(Clean(Json.Text(Json.Get(f, "component")), 200));
                v.Filter.Thread = NullIfEmpty(Clean(Json.Text(Json.Get(f, "thread")), 20));
                v.Filter.Highlight = NullIfEmpty(Clean(Json.Text(Json.Get(f, "highlight")), 100));
            }
            long? last = Json.Long(Json.Get(d, "lastMinutes"));
            if (last.HasValue && last.Value > 0) v.LastMinutes = (int)Math.Min(last.Value, 60 * 24 * 365);
            object live = Json.Get(d, "live");
            v.Live = !(live is bool) || (bool)live;
            return v;
        }

        // 90 minutes, 6 hours, 2 days: the limit in the unit that fits.
        public static string LimitText(int minutes)
        {
            if (minutes % 1440 == 0) return (minutes / 1440).ToString(CultureInfo.InvariantCulture) + (minutes == 1440 ? " day" : " days");
            if (minutes % 60 == 0) return (minutes / 60).ToString(CultureInfo.InvariantCulture) + (minutes == 60 ? " hour" : " hours");
            return minutes.ToString(CultureInfo.InvariantCulture) + (minutes == 1 ? " minute" : " minutes");
        }
    }

    // The views of the user, kept as JSON in the Views setting. The built-in views are not stored.
    public sealed class ViewStore
    {
        public const string Key = "Views";
        public const int MaxViews = 200;
        readonly ISettingStore store;
        public readonly List<SavedView> User = new List<SavedView>();

        public ViewStore(ISettingStore store)
        {
            this.store = store;
            Load();
        }

        void Load()
        {
            User.Clear();
            string text = store.Get(Key);
            if (string.IsNullOrEmpty(text)) return;
            try
            {
                foreach (SavedView v in ViewJson.Parse(text))
                {
                    if (FindIn(User, v.Name) == null && User.Count < MaxViews) User.Add(v);
                }
            }
            catch (FormatException) { }
        }

        public void Persist()
        {
            store.Set(Key, User.Count == 0 ? null : ViewJson.ToJson(User));
        }

        // The built-in views first, then the user's: the order of the menu and of Ctrl+1 to Ctrl+9.
        public List<SavedView> All()
        {
            List<SavedView> l = BuiltInViews.All();
            l.AddRange(User);
            return l;
        }

        static SavedView FindIn(List<SavedView> list, string name)
        {
            foreach (SavedView v in list) if (string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) return v;
            return null;
        }

        public SavedView Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            return FindIn(All(), name.Trim());
        }

        public bool NameTaken(string name, SavedView except)
        {
            foreach (SavedView v in All())
                if (!ReferenceEquals(v, except) && string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        // The name, or the name with (2), (3) and so on when it is taken.
        public string UniqueName(string name, SavedView except)
        {
            name = Clean(name);
            if (name.Length == 0) name = "View";
            if (!NameTaken(name, except)) return name;
            for (int n = 2; n < 1000; n++)
            {
                string tail = " (" + n.ToString(CultureInfo.InvariantCulture) + ")";
                string cand = (name.Length + tail.Length > SavedView.MaxName ? name.Substring(0, SavedView.MaxName - tail.Length) : name) + tail;
                if (!NameTaken(cand, except)) return cand;
            }
            return name;
        }

        static string Clean(string name)
        {
            name = (name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
            return name.Length > SavedView.MaxName ? name.Substring(0, SavedView.MaxName).Trim() : name;
        }

        // Adds a view, or replaces the user view it came from. Returns the stored view.
        public SavedView Save(SavedView v, SavedView replaces)
        {
            SavedView s = v.Clone();
            s.BuiltIn = false;
            s.About = "";
            s.Name = UniqueName(v.Name, replaces);
            int i = replaces != null ? User.IndexOf(replaces) : -1;
            if (i >= 0) User[i] = s;
            else if (User.Count < MaxViews) User.Add(s);
            Persist();
            return s;
        }

        // A copy of any view, added to the user's views.
        public SavedView Copy(SavedView v)
        {
            SavedView c = v.Clone();
            c.Name = v.Name + " (copy)";
            return Save(c, null);
        }

        public void Remove(SavedView v)
        {
            if (User.Remove(v)) Persist();
        }

        // Moves a user view up (-1) or down (1) among the user's views.
        public bool Move(SavedView v, int dir)
        {
            int i = User.IndexOf(v), j = i + dir;
            if (i < 0 || j < 0 || j >= User.Count) return false;
            User.RemoveAt(i);
            User.Insert(j, v);
            Persist();
            return true;
        }

        // Adds the views of a file. Names that are taken get (2). Returns how many were added.
        public int Import(string text)
        {
            int n = 0;
            foreach (SavedView v in ViewJson.Parse(text))
            {
                if (User.Count >= MaxViews) break;
                Save(v, null);
                n++;
            }
            return n;
        }

        public static string Export(SavedView v)
        {
            return ViewJson.ToJson(new SavedView[] { v });
        }
    }
}
