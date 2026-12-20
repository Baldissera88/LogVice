namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    public enum ChipKind
    {
        Text, Exclude, Component, Thread, Level, From, To, Bookmarks, Highlight
    }

    // One filter that is on, as the chip of the lines pane shows it.
    public sealed class FilterChip
    {
        public ChipKind Kind;
        public string Text = "";
        public string Tip = "";

        public FilterChip(ChipKind kind, string text, string tip)
        {
            Kind = kind;
            Text = text;
            Tip = tip;
        }
    }

    // Every filter of the lines in one plain model: the text, the component, the thread, the severities, the time limits,
    // the bookmarks, the highlight rule, the search text that is marked, and which tab and problem the list shows.
    public sealed class FilterState
    {
        public const int TabProblem = 0, TabErrors = 1, TabAll = 2;
        public const int AllLevels = 7;

        // Bit 1 information, 2 warnings, 4 errors.
        public int Types = AllLevels;
        public string Text = "";
        public bool Regex, Exclude;
        public string Component;
        // -1: any thread.
        public int Thread = -1;
        public long From = long.MinValue, To = long.MaxValue;
        public bool Bookmarks;
        // Null: no rule, "*": any highlighted row, else the name of the rule.
        public string Highlight;
        // The text the matches are marked for. It does not take rows away.
        public string Find = "";
        public int Tab = TabAll;
        // The problem the tab "This problem" shows, and its rows once they are worked out (null while they are not).
        public string ProblemId;
        public HashSet<int> ProblemRows;

        public bool HasText
        {
            get { return !string.IsNullOrEmpty(Text); }
        }

        public bool Limited
        {
            get { return From != long.MinValue || To != long.MaxValue; }
        }

        // Any filter that shows as a chip is on. The tab and the search text are not filters.
        public bool Any
        {
            get
            {
                return HasText || Types != AllLevels || Component != null || Thread >= 0 || Limited || Bookmarks || Highlight != null;
            }
        }

        // The severities that show in a tab: Errors shows errors only, the other tabs follow the level chip.
        public int EffectiveTypes(int tab)
        {
            return tab == TabErrors ? 4 : Types;
        }

        public int EffectiveTypes()
        {
            return EffectiveTypes(Tab);
        }

        // The rows of the problem for the tab This problem, else null (no limit).
        public HashSet<int> EffectiveRows(int tab)
        {
            return tab == TabProblem ? ProblemRows : null;
        }

        public HashSet<int> EffectiveRows()
        {
            return EffectiveRows(Tab);
        }

        public void Clear()
        {
            Types = AllLevels;
            Text = "";
            Regex = Exclude = false;
            Component = null;
            Thread = -1;
            From = long.MinValue;
            To = long.MaxValue;
            Bookmarks = false;
            Highlight = null;
        }

        // The chips, in a fixed order. Times show with their date when the logs cover more than one day.
        public List<FilterChip> Chips(bool spansDays)
        {
            List<FilterChip> l = new List<FilterChip>();
            if (HasText)
            {
                string t = Shorten(Text, 28);
                if (Exclude) l.Add(new FilterChip(ChipKind.Exclude, "not: " + t, "Rows without " + (Regex ? "the pattern " : "") + Text + ". Click to show them again"));
                else l.Add(new FilterChip(ChipKind.Text, "contains: " + t, "Rows with " + (Regex ? "the pattern " : "") + Text + ". Click to show every row again"));
            }
            if (Component != null) l.Add(new FilterChip(ChipKind.Component, "comp: " + Shorten(Component, 24), "Only rows from " + Component));
            if (Thread >= 0) l.Add(new FilterChip(ChipKind.Thread, "thread " + Thread.ToString(CultureInfo.InvariantCulture), "Only rows from thread " + Thread.ToString(CultureInfo.InvariantCulture)));
            if (Types != AllLevels) l.Add(new FilterChip(ChipKind.Level, LevelText(Types), "Only these kinds of rows"));
            if (From != long.MinValue) l.Add(new FilterChip(ChipKind.From, "from " + Fmt.LimitLabel(From, spansDays), "Rows before this time are hidden. Esc shows all times"));
            if (To != long.MaxValue) l.Add(new FilterChip(ChipKind.To, "to " + Fmt.LimitLabel(To, spansDays), "Rows after this time are hidden. Esc shows all times"));
            if (Bookmarks) l.Add(new FilterChip(ChipKind.Bookmarks, "bookmarked rows", "Only the bookmarked rows"));
            if (Highlight != null) l.Add(new FilterChip(ChipKind.Highlight, Highlight == "*" ? "highlighted rows" : "highlight: " + Shorten(Highlight, 22), "Only rows a highlight rule coloured"));
            return l;
        }

        // Takes one chip's filter away.
        public void Remove(ChipKind kind)
        {
            switch (kind)
            {
                case ChipKind.Text: case ChipKind.Exclude: Text = ""; Exclude = false; Regex = false; break;
                case ChipKind.Component: Component = null; break;
                case ChipKind.Thread: Thread = -1; break;
                case ChipKind.Level: Types = AllLevels; break;
                case ChipKind.From: From = long.MinValue; break;
                case ChipKind.To: To = long.MaxValue; break;
                case ChipKind.Bookmarks: Bookmarks = false; break;
                case ChipKind.Highlight: Highlight = null; break;
            }
        }

        public static string LevelText(int types)
        {
            List<string> p = new List<string>();
            if ((types & 4) != 0) p.Add("errors");
            if ((types & 2) != 0) p.Add("warnings");
            if ((types & 1) != 0) p.Add("information");
            return p.Count == 0 ? "nothing" : string.Join(" + ", p.ToArray());
        }

        static string Shorten(string s, int max)
        {
            s = (s ?? "").Replace("\r", " ").Replace("\n", " ");
            return s.Length <= max ? s : s.Substring(0, max - 1) + "\u2026";
        }

        // ---------- sessions ----------

        // What the session keeps of the filter. The thread is kept as text, like the thread box had it.
        public SessionFilter ToSession()
        {
            SessionFilter f = new SessionFilter();
            f.Text = Text ?? "";
            f.Regex = Regex;
            f.Exclude = Exclude;
            f.Severities = Types;
            f.Component = Component;
            f.Thread = Thread >= 0 ? Thread.ToString(CultureInfo.InvariantCulture) : null;
            f.From = From;
            f.To = To;
            f.Highlight = Highlight;
            return f;
        }

        public void FromSession(SessionFilter f, bool errorsOnly)
        {
            Clear();
            if (f == null) f = new SessionFilter();
            Text = f.Text ?? "";
            Regex = f.Regex;
            Exclude = f.Exclude;
            Types = errorsOnly ? 4 : (f.Severities & 7) == 0 ? AllLevels : f.Severities & 7;
            Component = string.IsNullOrEmpty(f.Component) ? null : f.Component;
            Thread = ParseThread(f.Thread);
            From = f.From;
            To = f.To;
            Highlight = string.IsNullOrEmpty(f.Highlight) ? null : f.Highlight;
        }

        // A thread as typed: decimal, or hexadecimal with 0x. -1 for nothing or what is not a number.
        public static int ParseThread(string s)
        {
            if (string.IsNullOrEmpty(s)) return -1;
            s = s.Trim();
            int v;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v) && v >= 0 ? v : -1;
            return int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v) ? v : -1;
        }
    }
}
