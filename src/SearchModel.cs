namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text.RegularExpressions;

    // What the search needs to know about the window, so the ranking can be tested without one.
    public sealed class SearchContext
    {
        // Logs are open and not still being read: finding and filtering work.
        public bool LogsOpen;
        // The command lines: actions, open, help, views and recent logs, as the window offers them now.
        public List<CommandEntry> Commands = new List<CommandEntry>();
        // The components of the open logs, such as AppEnforce, and the names of the highlight rules.
        public List<string> Components = new List<string>();
        public List<string> RuleNames = new List<string>();
        // The settings that match the words. Null: the catalog of LogVice.
        public Func<string, List<SettingDef>> Settings;
        // Whether the Regular expression toggle of the drop-down is on.
        public bool Regex;
        public int MaxSettings = 6;
        // Opens Settings at one setting.
        public Action<SettingDef> OpenSetting;
    }

    // Turns what is typed in the search box into the lines of the drop-down. Without text it shows the first few of each
    // group. With text: Find first, then what the text can filter (rows, a component, a thread, a level), a code to
    // look up, then the commands, views, recent logs and settings that match. Ctrl+K (commandsFirst) puts the best
    // command before the find.
    public static class SearchModel
    {
        public const int MaxTextShown = 40;

        // Levels as a bit set, as SessionFilter.Severities keeps them: 1 information, 2 warnings, 4 errors. 7 is all.
        public const int LevelInfo = 1, LevelWarning = 2, LevelError = 4;

        public static readonly string[] Prefixes = { "comp:", "component:", "thread:", "level:" };

        public static List<CommandEntry> Rank(string text, bool commandsFirst, SearchContext ctx, int max)
        {
            if (ctx == null) return new List<CommandEntry>();
            string q = (text ?? "").Trim();
            List<CommandEntry> all = new List<CommandEntry>();
            if (q.Length > 0) AddTyped(all, q, ctx);
            all.AddRange(ctx.Commands);
            if (CommandSearch.Words(q).Length > 0 && !HasPrefix(q)) AddSettings(all, q, ctx);
            return CommandSearch.Search(q, all, max, commandsFirst);
        }

        public static bool HasPrefix(string q)
        {
            string p, v;
            return SplitPrefix(q, out p, out v);
        }

        // "comp:AppEnforce" gives comp and AppEnforce. The prefix is lower case and without its colon.
        public static bool SplitPrefix(string q, out string prefix, out string value)
        {
            prefix = value = "";
            if (q == null) return false;
            string t = q.TrimStart();
            foreach (string p in Prefixes)
            {
                if (t.StartsWith(p, StringComparison.OrdinalIgnoreCase))
                {
                    prefix = p.Substring(0, p.Length - 1).ToLowerInvariant();
                    if (prefix == "component") prefix = "comp";
                    value = t.Substring(p.Length).Trim();
                    return true;
                }
            }
            return false;
        }

        // A number, 0x and hex digits, or an 8-digit hex code from 8: something to look up. Words such as "bad" are not.
        public static bool LooksLikeCode(string q, out uint code)
        {
            code = 0;
            if (q == null) return false;
            string t = q.Trim();
            if (t.Length == 0 || t.Length > 10) return false;
            bool ok = Regex.IsMatch(t, @"^0[xX][0-9a-fA-F]{1,8}$") || Regex.IsMatch(t, @"^\d{1,10}$") || Regex.IsMatch(t, "^8[0-9a-fA-F]{7}$");
            if (!ok) return false;
            uint? u = Codes.ParseCode(t);
            if (u == null) return false;
            code = u.Value;
            return true;
        }

        static string Shorten(string s)
        {
            return s.Length > MaxTextShown ? s.Substring(0, MaxTextShown - 1) + "\u2026" : s;
        }

        static CommandEntry Line(string group, string title, string detail, SearchKind kind, string arg, int top, Glyph glyph)
        {
            CommandEntry e = new CommandEntry();
            e.Group = group;
            e.Title = title;
            e.Detail = detail;
            e.Kind = kind;
            e.Arg = arg;
            e.Top = top;
            e.Glyph = glyph;
            return e;
        }

        static void AddTyped(List<CommandEntry> all, string q, SearchContext ctx)
        {
            string shown = Shorten(q);
            string prefix, value;
            if (SplitPrefix(q, out prefix, out value))
            {
                AddPrefixed(all, prefix, value, ctx);
                return;
            }
            CommandEntry f = Line(CommandGroups.Find, "Find \u201C" + shown + "\u201D in the logs", ctx.LogsOpen ? "Search the open logs, starting at the selected row" : "Open some logs first", SearchKind.FindText, q, 1, Glyph.Search);
            f.Hint = "Enter";
            f.Enabled = ctx.LogsOpen;
            all.Add(f);
            uint code;
            if (LooksLikeCode(q, out code))
            {
                CommandEntry c = Line(CommandGroups.Find, "Look up " + q.Trim(), "What the error code means and what to check", SearchKind.Code, q.Trim(), 2, Glyph.Lookup);
                all.Add(c);
            }
            string how = ctx.Regex ? "Regular expression" : null;
            CommandEntry r = Line(CommandGroups.Filter, "Filter rows to \u201C" + shown + "\u201D", ctx.LogsOpen ? how ?? "Only show the rows that contain it" : "Open some logs first", SearchKind.FilterText, q, 10, Glyph.Filter);
            r.Hint = "Ctrl+Enter";
            r.Enabled = ctx.LogsOpen;
            all.Add(r);
            CommandEntry x = Line(CommandGroups.Filter, "Hide rows with \u201C" + shown + "\u201D", ctx.LogsOpen ? how ?? "Leave out the rows that contain it" : "Open some logs first", SearchKind.ExcludeText, q, 11, Glyph.Filter);
            x.Enabled = ctx.LogsOpen;
            all.Add(x);
            int top = 12;
            if (ctx.LogsOpen)
            {
                foreach (string name in MatchComponents(ctx.Components, q, 2))
                    all.Add(Line(CommandGroups.Filter, "Only rows from " + name, "Show one component of the logs", SearchKind.Component, name, top++, Glyph.Rows));
                int n = 0;
                foreach (string rule in ctx.RuleNames)
                {
                    if (rule.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    CommandEntry h = Line(CommandGroups.Filter, "Only highlight \u201C" + Shorten(rule) + "\u201D", "Show the rows this highlight rule coloured", SearchKind.Highlight, rule, top++, Glyph.Highlight);
                    h.Number = ctx.RuleNames.IndexOf(rule) + 1;
                    all.Add(h);
                    if (++n >= 2) break;
                }
            }
        }

        // Components that start with the text, then that have it inside it (from three letters), at most max.
        public static List<string> MatchComponents(List<string> names, string q, int max)
        {
            List<string> hits = new List<string>();
            if (names == null || q == null) return hits;
            string t = q.Trim();
            if (t.Length < 2) return hits;
            foreach (string n in names)
                if (n.StartsWith(t, StringComparison.OrdinalIgnoreCase) && !hits.Contains(n)) hits.Add(n);
            if (t.Length >= 3)
                foreach (string n in names)
                    if (n.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 && !hits.Contains(n)) hits.Add(n);
            if (hits.Count > max) hits.RemoveRange(max, hits.Count - max);
            return hits;
        }

        static void AddPrefixed(List<CommandEntry> all, string prefix, string value, SearchContext ctx)
        {
            string why = ctx.LogsOpen ? null : "Open some logs first";
            int top = 1;
            if (prefix == "comp")
            {
                List<string> hits = new List<string>();
                if (value.Length == 0) { foreach (string n in ctx.Components) { if (hits.Count < 6) hits.Add(n); } }
                else
                {
                    foreach (string n in ctx.Components) if (n.StartsWith(value, StringComparison.OrdinalIgnoreCase)) hits.Add(n);
                    foreach (string n in ctx.Components) if (!hits.Contains(n) && n.IndexOf(value, StringComparison.OrdinalIgnoreCase) >= 0) hits.Add(n);
                    if (hits.Count > 6) hits.RemoveRange(6, hits.Count - 6);
                }
                if (hits.Count == 0 && value.Length > 0 && ctx.Components.Count == 0) hits.Add(value);
                foreach (string name in hits)
                {
                    CommandEntry e = Line(CommandGroups.Filter, "Only rows from " + name, why ?? "Show one component of the logs", SearchKind.Component, name, top++, Glyph.Rows);
                    e.Enabled = ctx.LogsOpen;
                    all.Add(e);
                }
                if (hits.Count == 0)
                {
                    CommandEntry none = Line(CommandGroups.Filter, value.Length == 0 ? "Type a component, such as comp:AppEnforce" : "No component \u201C" + Shorten(value) + "\u201D in these logs", "", SearchKind.Component, value, top, Glyph.Rows);
                    none.Enabled = false;
                    all.Add(none);
                }
                return;
            }
            if (prefix == "thread")
            {
                int id;
                bool ok = int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out id);
                CommandEntry e = Line(CommandGroups.Filter, ok ? "Only thread " + id.ToString(CultureInfo.InvariantCulture) : "Type a thread number, such as thread:5096", why ?? "Show the rows of one thread", SearchKind.Thread, ok ? id.ToString(CultureInfo.InvariantCulture) : "", top, Glyph.Rows);
                e.Number = ok ? id : 0;
                e.Enabled = ok && ctx.LogsOpen;
                all.Add(e);
                return;
            }
            // level:
            string[] names = { "errors", "warnings", "information" };
            int[] levels = { LevelError, LevelWarning, LevelInfo };
            for (int i = 0; i < names.Length; i++)
            {
                string key = value.ToLowerInvariant();
                bool match = key.Length == 0 || names[i].StartsWith(key, StringComparison.Ordinal) || names[i].Substring(0, names[i].Length - 1).StartsWith(key, StringComparison.Ordinal) || (i == 2 && "info".StartsWith(key, StringComparison.Ordinal));
                if (!match) continue;
                CommandEntry e = Line(CommandGroups.Filter, "Show only " + names[i], why ?? "Hide the other rows", SearchKind.Level, names[i], top++, Glyph.Filter);
                e.Number = levels[i];
                e.Enabled = ctx.LogsOpen;
                all.Add(e);
            }
            if (top == 1)
            {
                CommandEntry none = Line(CommandGroups.Filter, "No level \u201C" + Shorten(value) + "\u201D. Use level:error, level:warning or level:info", "", SearchKind.Level, "", top, Glyph.Filter);
                none.Enabled = false;
                all.Add(none);
            }
        }

        static void AddSettings(List<CommandEntry> all, string q, SearchContext ctx)
        {
            List<SettingDef> found = ctx.Settings != null ? ctx.Settings(q) : SettingsCatalog.Search(q);
            int n = 0;
            foreach (SettingDef d in found)
            {
                if (++n > ctx.MaxSettings) break;
                SettingDef def = d;
                SettingPage sp = SettingsCatalog.Page(d.Page);
                CommandEntry e = new CommandEntry();
                e.Group = CommandGroups.Settings;
                e.Title = d.Title;
                e.Detail = sp != null ? sp.Title : "";
                e.Glyph = Glyph.Gear;
                e.Found = n;
                e.Arg = d.Id;
                e.Tag = (Action)delegate { if (ctx.OpenSetting != null) ctx.OpenSetting(def); };
                all.Add(e);
            }
        }
    }
}
