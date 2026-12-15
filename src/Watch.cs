namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The Watch window and its alerts: the rules that are free of any window, so they can be tested.

    public static class WatchKinds
    {
        public const string Error = "error", Warning = "warning", Highlight = "highlight", Finding = "finding";
    }

    // What the Watch settings say.
    public sealed class WatchOptions
    {
        public const int MinRows = 3, MaxRows = 20, DefaultRows = 8;
        public bool Errors = true, Warnings, Highlights, Sound, Tray, Findings = true;
        public int Rows = DefaultRows;

        public static int ClampRows(int n)
        {
            return n < MinRows ? MinRows : n > MaxRows ? MaxRows : n;
        }

        public static WatchOptions Load(ISettingStore s)
        {
            WatchOptions o = new WatchOptions();
            o.Errors = On(s.Get("WatchErrors"), true);
            o.Warnings = On(s.Get("WatchWarnings"), false);
            o.Highlights = On(s.Get("WatchHighlights"), false);
            o.Sound = On(s.Get("WatchSound"), false);
            o.Tray = On(s.Get("WatchTray"), false);
            o.Findings = On(s.Get("WatchFindings"), true);
            int n;
            string r = s.Get("WatchRows");
            o.Rows = r != null && int.TryParse(r.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) ? ClampRows(n) : DefaultRows;
            return o;
        }

        static bool On(string v, bool def)
        {
            if (v == null) return def;
            v = v.Trim();
            if (v == "1" || string.Equals(v, "true", StringComparison.OrdinalIgnoreCase)) return true;
            if (v == "0" || string.Equals(v, "false", StringComparison.OrdinalIgnoreCase)) return false;
            return def;
        }
    }

    // What a balloon says, how often, and what raises one.
    public static class WatchAlerts
    {
        // Where Raise sends an alert. Set by the window while it watches. Raise may be called from any thread.
        public static Action<string, string> Sink;

        // The hook for other parts of LogVice, such as known problems: an alert of this kind with this text, through the same
        // limit of one balloon in 10 seconds. Nothing happens when nobody is watching.
        public static void Raise(string kind, string text)
        {
            Action<string, string> s = Sink;
            if (s != null) s(kind, text);
        }

        // The kind of alert a new row raises, or null for none. An error is 3 and a warning is 2. An error always counts
        // as an error, even when it also matches a highlight rule.
        public static string Classify(byte sev, bool highlighted, WatchOptions o)
        {
            if (sev >= 3 && o.Errors) return WatchKinds.Error;
            if (sev == 2 && o.Warnings) return WatchKinds.Warning;
            if (highlighted && o.Highlights) return WatchKinds.Highlight;
            return null;
        }

        // The first 120 characters of a message on one line.
        public static string Summary(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "";
            StringBuilder b = new StringBuilder();
            bool space = true;
            foreach (char c in msg)
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c))
                {
                    if (!space) b.Append(' ');
                    space = true;
                }
                else
                {
                    b.Append(c);
                    space = false;
                }
                if (b.Length > 121) break;
            }
            string t = b.ToString().Trim();
            return t.Length > 120 ? t.Substring(0, 119).TrimEnd() + "\u2026" : t;
        }

        public static string Title(string kind, string log)
        {
            string what = kind == WatchKinds.Error ? "Error" : kind == WatchKinds.Warning ? "Warning" : kind == WatchKinds.Highlight ? "Highlighted row" : "Known problem";
            return string.IsNullOrEmpty(log) ? what : what + " in " + log;
        }
    }

    // Which known problems are new. The first result after logs are read is the starting point: what it holds is not new.
    // After that, each problem-severity finding is new once.
    public sealed class FindingAlerts
    {
        readonly HashSet<string> seen = new HashSet<string>();
        bool started;

        public List<string> Next(FindingsResult r)
        {
            List<string> titles = new List<string>();
            if (r == null) return titles;
            foreach (Finding f in r.Items)
            {
                if (f.Rule.Severity != FindingSeverity.Problem) continue;
                if (seen.Add(f.Rule.Id) && started) titles.Add(f.Rule.Title);
            }
            started = true;
            return titles;
        }

        public void Reset()
        {
            seen.Clear();
            started = false;
        }
    }

    public sealed class AlertDecision
    {
        public bool Show;
        public string Kind, Title, Text;
    }

    // At most one balloon in ten seconds. Alerts that come in between are held, and the first of them is shown when the time is up,
    // with "and N more" for the others.
    public sealed class AlertThrottle
    {
        public static readonly TimeSpan Gap = TimeSpan.FromSeconds(10);
        DateTime last = DateTime.MinValue;
        int held;
        string heldKind, heldTitle, heldText;

        public int Held
        {
            get { return held; }
        }

        public void Reset()
        {
            last = DateTime.MinValue;
            held = 0;
        }

        public AlertDecision Offer(DateTime now, string kind, string title, string text)
        {
            AlertDecision d = new AlertDecision();
            if (held == 0 && now - last >= Gap)
            {
                last = now;
                d.Show = true;
                d.Kind = kind;
                d.Title = title;
                d.Text = text;
                return d;
            }
            if (held == 0) { heldKind = kind; heldTitle = title; heldText = text; }
            held++;
            return d;
        }

        // Called now and then: shows what was held once the ten seconds are over.
        public AlertDecision Tick(DateTime now)
        {
            AlertDecision d = new AlertDecision();
            if (held == 0 || now - last < Gap) return d;
            last = now;
            d.Show = true;
            d.Kind = heldKind;
            d.Title = heldTitle;
            d.Text = held > 1 ? heldText + " and " + (held - 1) + " more" : heldText;
            held = 0;
            return d;
        }
    }

    // What the Watch window shows of a store.
    public static class WatchData
    {
        public const int Buckets = 60;
        public static readonly long Hour = TimeSpan.TicksPerHour;

        // The newest n rows by time, oldest first, as entry numbers.
        public static int[] LastRows(Store st, int n)
        {
            if (st == null || st.Count == 0 || n < 1) return new int[0];
            int count = Math.Min(n, st.Count);
            int[] rows = new int[count];
            int[] order = st.Order;
            for (int k = 0; k < count; k++)
            {
                int o = st.Count - count + k;
                rows[k] = order != null && o < order.Length ? order[o] : o;
            }
            return rows;
        }

        // The errors and warnings of the hour before the newest row with a time, in minutes. HasTimes is false when no row has a time.
        public static TimelineData LastHour(Store st)
        {
            if (st == null || st.Count == 0) return new TimelineData();
            int[] order = st.Order;
            int n = st.Count;
            long newest = Store.NoTime;
            for (int o = n - 1; o >= 0 && o >= n - 5000; o--)
            {
                int i = order != null && o < order.Length ? order[o] : o;
                if (st.Time[i] != Store.NoTime) { newest = st.Time[i]; break; }
            }
            if (newest == Store.NoTime) return new TimelineData();
            long from = newest - Hour;
            List<int> rows = new List<int>();
            for (int o = n - 1; o >= 0 && rows.Count < 300000; o--)
            {
                int i = order != null && o < order.Length ? order[o] : o;
                long t = st.Time[i];
                if (t == Store.NoTime) continue;
                if (t < from) break;
                rows.Add(i);
            }
            int[] view = rows.ToArray();
            Array.Reverse(view);
            return TimelineData.Compute(st, view, view.Length, Buckets, from, newest, view.Length);
        }

        // The names of the open logs for the title: the first two and a count of the rest.
        public static string LogNames(Store st)
        {
            if (st == null || st.Sources.Count == 0) return "No logs open";
            List<string> names = new List<string>();
            foreach (LogSource s in st.Sources) names.Add(s.Name);
            string text = names[0];
            if (names.Count > 1) text += names.Count == 2 ? ", " + names[1] : ", " + names[1] + " and " + (names.Count - 2) + " more";
            return text;
        }

        public static string BoundsText(int x, int y, int w, int h)
        {
            return string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3}", x, y, w, h);
        }

        // The saved place of the window, or false when there is none or it makes no sense.
        public static bool ParseBounds(string text, out int x, out int y, out int w, out int h)
        {
            x = y = w = h = 0;
            if (string.IsNullOrEmpty(text)) return false;
            string[] p = text.Split(',');
            if (p.Length != 4) return false;
            if (!int.TryParse(p[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out x) || !int.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out y)) return false;
            if (!int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out w) || !int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out h)) return false;
            return w >= 200 && h >= 150 && w <= 4000 && h <= 3000;
        }
    }
}
