namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The places of the new layout, in the order of the sidebar.
    public static class ShellPlaces
    {
        public const string Home = "home", Logs = "logs", Findings = "findings", Views = "views", Browse = "browse",
            Recent = "recent", Settings = "settings";
        public static readonly string[] All = { Home, Logs, Findings, Views, Browse, Recent, Settings };

        public static bool Is(string id)
        {
            return id != null && Array.IndexOf(All, id) >= 0;
        }

        // The places that are a page of their own over the window. Logs and Browse are the classic controls.
        public static bool HasPage(string id)
        {
            return id == Home || id == Findings || id == Views || id == Recent || id == Settings;
        }

        public static string Label(string id)
        {
            switch (id)
            {
                case Home: return "Home";
                case Logs: return "Logs";
                case Findings: return "Findings";
                case Views: return "Views";
                case Browse: return "Browse";
                case Recent: return "Recent";
                case Settings: return "Settings";
                default: return id ?? "";
            }
        }
    }

    // The sidebar rows that are not places: tools that open their own window, Help and Fold.
    public static class ShellTools
    {
        public const string Follow = "follow", Compare = "compare", Collect = "collect", Lookup = "lookup",
            Tools = "tools", Help = "help", Fold = "fold";
    }

    // Which layout the window shows: the classic one, or the new one with a sidebar.
    public static class LayoutChoice
    {
        public const string Classic = "classic", New = "new";
        public const string PrefKey = "Layout";
        public const string PolicyValue = "Layout";
        public const string PolicyKey = UpdateGate.PolicyKey;

        // "classic" / "new" / null (missing, empty or not known).
        public static string FromPolicy(IRegSource reg)
        {
            if (reg == null) return null;
            try { return Norm(reg.Value(PolicyKey, PolicyValue)); }
            catch (Exception) { return null; }
        }

        static string Norm(string s)
        {
            if (s == null) return null;
            s = s.Trim();
            if (string.Equals(s, Classic, StringComparison.OrdinalIgnoreCase)) return Classic;
            if (string.Equals(s, New, StringComparison.OrdinalIgnoreCase)) return New;
            return null;
        }

        // Screenshots (--shot with --layout) win; then the policy; then --layout for this run; then the saved choice; else classic.
        public static string Resolve(string policy, string pref, string cli, bool shot)
        {
            string c = Norm(cli);
            if (shot && c != null) return c;
            string p = Norm(policy);
            if (p != null) return p;
            if (c != null) return c;
            return Norm(pref) ?? Classic;
        }

        // The layout to switch to after the saved choice changed (a reset), or null when the window already shows it.
        public static string Picked(string now, string saved)
        {
            string want = Norm(saved) ?? Classic;
            return want == (Norm(now) ?? Classic) ? null : want;
        }

        public static bool CanSwitch(string policy)
        {
            return Norm(policy) == null;
        }

        public static string Normalized(string s)
        {
            return Norm(s);
        }
    }

    // The state a page keeps for Back: "key=value;key=value". Values have no semicolon.
    public static class PlaceState
    {
        public static string Get(string state, string key)
        {
            if (string.IsNullOrEmpty(state) || key == null) return null;
            foreach (string part in state.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0 && string.Equals(part.Substring(0, eq), key, StringComparison.Ordinal))
                {
                    string v = part.Substring(eq + 1);
                    return v.Length == 0 ? null : v;
                }
            }
            return null;
        }

        public static string Make(params string[] keyValues)
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i + 1 < keyValues.Length; i += 2)
            {
                if (string.IsNullOrEmpty(keyValues[i + 1])) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(keyValues[i]).Append('=').Append(keyValues[i + 1].Replace(';', ','));
            }
            return sb.Length == 0 ? null : sb.ToString();
        }
    }

    // When the sidebar folds to icons by itself.
    public static class ShellFold
    {
        public const int AutoBelow = 1200;

        public static bool ShouldFold(int clientWidth, bool saved, double scale)
        {
            return ShouldFold(clientWidth, saved, scale, false);
        }

        // openedNarrow: Ctrl+B opened the sidebar in a narrow window, for this session.
        public static bool ShouldFold(int clientWidth, bool saved, double scale, bool openedNarrow)
        {
            if (IsNarrow(clientWidth, scale)) return !openedNarrow;
            return saved;
        }

        public static bool IsNarrow(int clientWidth, double scale)
        {
            if (scale <= 0) scale = 1;
            return clientWidth < AutoBelow * scale;
        }
    }

    // What was shown, for Back and Forward in the new layout: a page, or the open logs.
    public sealed class PlaceEntry
    {
        public const string Page = "page", Logs = "logs";
        public string Kind, PageId, State;
        public Session Session;
        public string[] Paths = new string[0];

        public string Key
        {
            get
            {
                if (Kind == Page) return "page|" + (PageId ?? "");
                string[] low = new string[Paths.Length];
                for (int i = 0; i < low.Length; i++) low[i] = (Paths[i] ?? "").ToLowerInvariant();
                return "logs|" + string.Join("|", low);
            }
        }

        public static PlaceEntry ForPage(string id, string state)
        {
            PlaceEntry e = new PlaceEntry();
            e.Kind = Page;
            e.PageId = id;
            e.State = state;
            return e;
        }

        public static PlaceEntry ForLogs(string[] paths, Session snapshot)
        {
            PlaceEntry e = new PlaceEntry();
            e.Kind = Logs;
            e.Paths = paths ?? new string[0];
            e.Session = snapshot;
            return e;
        }
    }

    // A browser-like history of the places. Visiting a new place drops what was ahead; the place already shown is replaced.
    public sealed class PlaceHistory
    {
        public const int Max = 50;
        readonly List<PlaceEntry> items = new List<PlaceEntry>();
        int pos = -1;

        public PlaceEntry Current
        {
            get { return pos >= 0 && pos < items.Count ? items[pos] : null; }
        }

        public int Count
        {
            get { return items.Count; }
        }

        public bool CanBack
        {
            get { return pos > 0; }
        }

        public bool CanForward
        {
            get { return pos >= 0 && pos < items.Count - 1; }
        }

        public void Visit(PlaceEntry e)
        {
            if (e == null) return;
            PlaceEntry cur = Current;
            if (cur != null && cur.Key == e.Key) { items[pos] = e; return; }
            if (pos < items.Count - 1) items.RemoveRange(pos + 1, items.Count - pos - 1);
            items.Add(e);
            while (items.Count > Max) items.RemoveAt(0);
            pos = items.Count - 1;
        }

        public PlaceEntry Back()
        {
            if (!CanBack) return null;
            pos--;
            return Current;
        }

        public PlaceEntry Forward()
        {
            if (!CanForward) return null;
            pos++;
            return Current;
        }

        public void Clear()
        {
            items.Clear();
            pos = -1;
        }

        public void RemoveKind(string kind)
        {
            int newPos = -1;
            List<PlaceEntry> keep = new List<PlaceEntry>();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == kind) { if (i <= pos && keep.Count > 0) newPos = keep.Count - 1; continue; }
                keep.Add(items[i]);
                if (i <= pos) newPos = keep.Count - 1;
            }
            items.Clear();
            items.AddRange(keep);
            pos = items.Count == 0 ? -1 : Math.Max(0, newPos);
        }
    }

    // One part of the path of the open logs in the top bar.
    public sealed class CrumbPart
    {
        // "pc", "folder", "files", "compare" or "none".
        public string Text, Kind, Target;

        public CrumbPart(string text, string kind, string target)
        {
            Text = text;
            Kind = kind;
            Target = target;
        }
    }

    // What the top bar says about the open logs: computer, folder, files.
    public static class Breadcrumb
    {
        public const string ThisPc = "This PC";

        public static List<CrumbPart> For(bool demo, string demoComputer, string[] paths, string compareA, string compareB)
        {
            List<CrumbPart> l = new List<CrumbPart>();
            if (compareA != null)
            {
                l.Add(new CrumbPart("Comparing", "compare", null));
                l.Add(new CrumbPart(compareA + " with " + (compareB ?? ""), "compare", null));
                return l;
            }
            if (paths == null || paths.Length == 0)
            {
                l.Add(new CrumbPart("No logs open", "none", null));
                return l;
            }
            int more = paths.Length - 1;
            if (demo)
            {
                l.Add(new CrumbPart("Demo", "pc", null));
                l.Add(new CrumbPart(demoComputer ?? "", "pc", demoComputer));
                l.Add(new CrumbPart(paths.Length == 1 ? NameOf(paths[0]) : paths.Length.ToString(CultureInfo.InvariantCulture) + " logs merged", "files", null));
                return l;
            }
            string first = paths[0];
            string rest = more > 0 ? " + " + more.ToString(CultureInfo.InvariantCulture) + " more" : "";
            if (EventLogs.IsChannel(first))
            {
                string computer, channel;
                EventLogs.Split(first, out computer, out channel);
                l.Add(new CrumbPart(string.IsNullOrEmpty(computer) ? ThisPc : computer, "pc", string.IsNullOrEmpty(computer) ? null : computer));
                l.Add(new CrumbPart("Event logs", "folder", null));
                l.Add(new CrumbPart(EventLogs.Short(channel ?? "") + rest, "files", null));
                return l;
            }
            string dir = DirOf(first);
            string pc = null;
            if (first.StartsWith(@"\\", StringComparison.Ordinal))
            {
                int slash = first.IndexOf('\\', 2);
                if (slash > 2)
                {
                    pc = first.Substring(2, slash - 2);
                    dir = dir.Length > slash + 1 ? dir.Substring(slash + 1) : "";
                }
            }
            l.Add(new CrumbPart(pc ?? ThisPc, "pc", pc));
            if (dir.Length > 0) l.Add(new CrumbPart(Demo.Show(dir), "folder", DirOf(first)));
            l.Add(new CrumbPart(NameOf(first) + rest, "files", null));
            return l;
        }

        static int LastSlash(string p)
        {
            return p.LastIndexOfAny(new char[] { '\\', '/' });
        }

        public static string NameOf(string p)
        {
            p = p ?? "";
            int i = LastSlash(p);
            return i < 0 ? p : p.Substring(i + 1);
        }

        public static string DirOf(string p)
        {
            p = p ?? "";
            int i = LastSlash(p);
            return i <= 0 ? "" : p.Substring(0, i);
        }

        public static string Text(List<CrumbPart> parts)
        {
            string[] t = new string[parts.Count];
            for (int i = 0; i < t.Length; i++) t[i] = parts[i].Text;
            return string.Join(" > ", t);
        }
    }

    // How the sidebar fits the height of the window.
    public static class SidebarFit
    {
        // Rows: 10 in the list (6 places and 4 tools), 3 at the bottom, the brand on top and the label of the tools.
        public static void Fit(int height, float scale, out int rowH, out bool toolsCollapsed)
        {
            if (scale <= 0) scale = 1;
            toolsCollapsed = false;
            rowH = (int)Math.Round(40 * scale);
            if (Need(rowH, 10, scale, true) <= height) return;
            rowH = (int)Math.Round(34 * scale);
            if (Need(rowH, 10, scale, true) <= height) return;
            toolsCollapsed = true;
        }

        public static int Need(int rowH, int topRows, float scale, bool label)
        {
            return (int)Math.Round((14 + 28 + 14) * scale) + topRows * rowH + (label ? (int)Math.Round(26 * scale) : 0) + 3 * rowH + (int)Math.Round(10 * scale);
        }
    }

    // How much of the top bar shows at a width.
    public static class TopBarFit
    {
        public const int Full = 0, Compact = 1, Tight = 2;

        public static int Mode(int width, float scale)
        {
            if (scale <= 0) scale = 1;
            if (width >= 1000 * scale) return Full;
            if (width >= 760 * scale) return Compact;
            return Tight;
        }
    }

    // The keys of the new layout. System.Windows.Forms.Keys values, so this file needs no reference to Windows Forms.
    public static class ShellKeys
    {
        const int Control = 0x20000, Shift = 0x10000, Alt = 0x40000, Home = 0x24;
        const int F2 = 0x71, F3 = 0x72, F7 = 0x76, F8 = 0x77;
        const int G = 0x47, M = 0x4D, C = 0x43;

        // The place of Alt+1 to Alt+6 and Alt+Home, or null.
        public static string PlaceOf(int keyData)
        {
            if ((keyData & ~0xFFFF) != Alt) return null;
            int code = keyData & 0xFFFF;
            if (code == Home) return ShellPlaces.Home;
            if (code >= 0x31 && code <= 0x36) return ShellPlaces.All[code - 0x31];
            return null;
        }

        // The keys that act on the log list: on a page they first go to the Logs place.
        public static bool IsListKey(int keyData)
        {
            int mods = keyData & ~0xFFFF;
            int code = keyData & 0xFFFF;
            if (code == F2 || code == F3 || code == F7 || code == F8) return mods == 0 || mods == Shift || (code == F2 && mods == Control);
            if (code == G) return mods == Control;
            if (code == M || code == C) return mods == (Control | Shift);
            return false;
        }
    }

    // What the Home page shows, read from the window.
    public sealed class HomeModel
    {
        public bool HasLogs, Loading, Comparing, Live, Watching;
        public string FilesLabel = "", Where = "", Span = "";
        public int Entries, Errors, Warnings, FindingsTotal;
        public string FindingsSummary = "";
        // title, tone ("err", "warn", "info"), count, rule id. At most three.
        public List<string[]> TopFindings = new List<string[]>();
        public List<RecentEntry> Recent = new List<RecentEntry>();
        public List<SavedView> Views = new List<SavedView>();
        public List<LogLocation> Places = new List<LogLocation>();
    }
}
