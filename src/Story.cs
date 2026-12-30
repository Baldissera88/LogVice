namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    public enum StoryVerdict
    {
        Unknown = 0, Healthy = 1, Warnings = 2, Problems = 3
    }

    public enum FactSeverity
    {
        Good = 0, Info = 1, Warning = 2, Problem = 3
    }

    // One thing that happened, in a line: what, when, and where to look.
    public sealed class StoryFact
    {
        public FactSeverity Severity;
        // The time it happened, or Store.NoTime.
        public long Time = Store.NoTime;
        public string Text = "";
        // What to check, or "".
        public string Why = "";
        // A shorter text for the headline, such as "Contoso VPN (1603)".
        public string Short = "";
        // The entry of the store that the fact points to, or -1.
        public int Entry = -1;
        // Which extractor made it: "app", "msi", "ts", "update", "script", "policy", "health", "cluster", "first", "gap", "restart", "finding", "good".
        public string Kind = "";
        // Tie-break when the severity is the same: higher goes first.
        public int Weight;
        // Entries that the fact is about, so a finding about the same rows is not told twice.
        public int[] Covers = new int[0];
        // A fact that stands for several things (codes of one log): how many, and the log they are in.
        public int Members;
        public string Log = "";
    }

    // A stretch of the logs that belongs to one thing, such as one install. "Explain this line" uses these.
    public sealed class StoryItem
    {
        public string Kind = "", Name = "", Verb = "";
        // The positions in the merged list of the first and the last row.
        public int FromRank, ToRank;
        public long Start = Store.NoTime, End = Store.NoTime;
        // The row that says how it ended, and what it said in words.
        public int OutcomeEntry = -1;
        public string Outcome = "";
        public FactSeverity Severity;
        public string Command = "";
        // The log the rows come from, or -1 when they may come from any log.
        public int Src = -1;
    }

    // What the open logs say, in a few lines. Never changed after it is made.
    public sealed class Story
    {
        public static readonly Story None = new Story();
        public StoryVerdict Verdict = StoryVerdict.Unknown;
        public string Headline = "";
        public readonly List<StoryFact> Facts = new List<StoryFact>();
        // Facts that did not fit under the limit.
        public int More;
        public int Logs, Entries;
        public long From = Store.NoTime, To = Store.NoTime;
        public bool MultiDay;
        // The logs span more than one calendar year, so dates are written with the year.
        public bool Years;
        public readonly List<StoryItem> Items = new List<StoryItem>();
        // The facts as problems, ordered Problem, Warning, Note; and one row for what went well, or null.
        public readonly List<Problem> Problems = new List<Problem>();
        public Problem Good;
        public int Version;
        // How many rows were read, and how long it took.
        public int Scanned;
        public long Milliseconds;

        public string Range
        {
            get { return StoryText.Range(From, To, MultiDay, Years); }
        }

        // The item that a row belongs to: the smallest one whose rows hold it. Null when none.
        public StoryItem ItemAt(int rank)
        {
            return ItemAt(rank, -1);
        }

        // The same, for a row of the log src: an item of another log does not hold it, even when its rows are around it.
        public StoryItem ItemAt(int rank, int src)
        {
            StoryItem best = null;
            foreach (StoryItem it in Items)
            {
                if (rank < it.FromRank || rank > it.ToRank) continue;
                if (src >= 0 && it.Src >= 0 && it.Src != src) continue;
                if (best == null || it.ToRank - it.FromRank < best.ToRank - best.FromRank) best = it;
            }
            return best;
        }

        // The first problem, or null.
        public Problem Top
        {
            get { return Problems.Count > 0 ? Problems[0] : null; }
        }

        // The problem with this id, or null. The good row is found by "good".
        public Problem Find(string id)
        {
            if (id == null) return null;
            foreach (Problem p in Problems) if (p.Id == id) return p;
            if (Good != null && Good.Id == id) return Good;
            return null;
        }

        public string Time(long t)
        {
            return StoryText.Clock(t, MultiDay, false, Years);
        }

        // A copy to change: the problems are copies too. The facts and items are shared, they are never changed.
        public Story Copy()
        {
            Story c = new Story();
            c.Verdict = Verdict; c.Headline = Headline; c.More = More; c.Logs = Logs; c.Entries = Entries; c.From = From; c.To = To;
            c.MultiDay = MultiDay; c.Years = Years; c.Version = Version; c.Scanned = Scanned; c.Milliseconds = Milliseconds;
            c.Facts.AddRange(Facts);
            c.Items.AddRange(Items);
            foreach (Problem p in Problems) c.Problems.Add(p.Clone());
            c.Good = Good == null ? null : Good.Clone();
            return c;
        }

        // The problems that are not the good row: every one is listed, up to the limit.
        const int TextLimit = 8;

        // The story as plain text, for Copy and for the ticket: the problems first, with their causes.
        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Headline).Append("\r\n");
            if (Problems.Count > 0 || Good != null)
            {
                int shown = 0;
                // A quiet stretch in the logs is only worth a line in a ticket when there is nothing else to tell.
                List<Problem> told = new List<Problem>();
                foreach (Problem p in Problems) if (p.Id != "gap") told.Add(p);
                if (told.Count == 0) told.AddRange(Problems);
                // A finding's sentence is long: when the headline is that sentence, it is not written twice.
                string top = told.Count > 0 && told[0].Kind == "finding" ? told[0].Sentence : "";
                if (top.Length > 0 && Headline.StartsWith(top, StringComparison.Ordinal))
                {
                    string rest0 = Headline.Substring(top.Length).Trim();
                    sb.Length = 0;
                    if (rest0.Length > 0) sb.Append(rest0).Append("\r\n");
                }
                foreach (Problem p in told)
                {
                    if (shown >= TextLimit) break;
                    shown++;
                    string tm = p.Last == Store.NoTime ? "" : Time(p.Last);
                    sb.Append("- ").Append(tm.Length > 0 ? tm + "  " : "").Append(p.Sentence.Length > 0 ? p.Sentence : p.Title);
                    if (p.Age.Length > 0) sb.Append(" (").Append(p.Age).Append(')');
                    sb.Append("\r\n");
                    // The time is already in front of the sentence.
                    if (p.Meta.Length > 0 && p.Meta != p.Sentence && p.Meta != tm) sb.Append("    ").Append(p.Meta).Append("\r\n");
                    if (p.Cause != null && p.Cause.Text.Length > 0)
                    {
                        sb.Append("    ").Append(p.Cause.Certain ? "Most likely cause: " : "Where it failed: ").Append(p.Cause.Text);
                        if (!string.IsNullOrEmpty(p.Cause.LogPath) && p.Cause.LogLine > 0) sb.Append(" (").Append(MsiMatch.Leaf(p.Cause.LogPath)).Append(", line ").Append(p.Cause.LogLine.ToString("N0", CultureInfo.InvariantCulture)).Append(")");
                        sb.Append("\r\n");
                    }
                    else if (p.Fallback.Length > 0) sb.Append("    ").Append(p.Fallback).Append("\r\n");
                    if (p.Also.Length > 0) sb.Append("    ").Append(p.Also).Append("\r\n");
                    if (p.Rule.Length > 0) sb.Append("    ").Append(p.Rule).Append("\r\n");
                    foreach (string c in p.Checks) sb.Append("    Check: ").Append(c).Append("\r\n");
                }
                int rest = told.Count - shown;
                if (rest > 0) sb.Append("- and ").Append(rest.ToString(CultureInfo.InvariantCulture)).Append(" more\r\n");
                if (Good != null) sb.Append("- ").Append(Good.Sentence.Length > 0 ? Good.Sentence : Good.Title).Append("\r\n");
                return sb.ToString();
            }
            foreach (StoryFact f in Facts)
            {
                string tm = f.Time == Store.NoTime ? "" : Time(f.Time);
                sb.Append("- ").Append(tm.Length > 0 ? tm + "  " : "").Append(f.Text).Append("\r\n");
                if (f.Why.Length > 0) sb.Append("    Check: ").Append(f.Why).Append("\r\n");
            }
            if (More > 0) sb.Append("- and ").Append(More.ToString(CultureInfo.InvariantCulture)).Append(" more").Append("\r\n");
            return sb.ToString();
        }

        // For the ticket: a block with a title.
        public string ForTicket()
        {
            if (Verdict == StoryVerdict.Unknown && Facts.Count == 0 && Problems.Count == 0) return "";
            return "What happened\r\n" + ToText();
        }

        public string ToHtml()
        {
            if (Verdict == StoryVerdict.Unknown && Facts.Count == 0 && Problems.Count == 0) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("<h2>What happened</h2>\r\n<p><b>").Append(Exporter.Escape(Headline)).Append("</b></p>\r\n");
            if (Problems.Count > 0 || Good != null)
            {
                sb.Append("<ul>\r\n");
                int shown = 0;
                foreach (Problem p in Problems)
                {
                    if (shown >= TextLimit) break;
                    shown++;
                    sb.Append("<li>");
                    if (p.Last != Store.NoTime) sb.Append("<b>").Append(Exporter.Escape(Time(p.Last))).Append("</b> ");
                    sb.Append(Exporter.Escape(p.Sentence.Length > 0 ? p.Sentence : p.Title));
                    if (p.Age.Length > 0) sb.Append(" (").Append(Exporter.Escape(p.Age)).Append(')');
                    if (p.Meta.Length > 0 && p.Meta != p.Sentence) sb.Append("<br>").Append(Exporter.Escape(p.Meta));
                    if (p.Cause != null && p.Cause.Text.Length > 0)
                    {
                        sb.Append("<br>").Append(p.Cause.Certain ? "Most likely cause: " : "Where it failed: ").Append(Exporter.Escape(p.Cause.Text));
                        if (!string.IsNullOrEmpty(p.Cause.LogPath) && p.Cause.LogLine > 0) sb.Append(" (").Append(Exporter.Escape(MsiMatch.Leaf(p.Cause.LogPath))).Append(", line ").Append(p.Cause.LogLine.ToString("N0", CultureInfo.InvariantCulture)).Append(")");
                    }
                    else if (p.Fallback.Length > 0) sb.Append("<br>").Append(Exporter.Escape(p.Fallback));
                    if (p.Also.Length > 0) sb.Append("<br>").Append(Exporter.Escape(p.Also));
                    if (p.Rule.Length > 0) sb.Append("<br>").Append(Exporter.Escape(p.Rule));
                    foreach (string c in p.Checks) sb.Append(" <i>Check: ").Append(Exporter.Escape(c)).Append("</i>");
                    sb.Append("</li>\r\n");
                }
                int rest = Problems.Count - shown;
                if (rest > 0) sb.Append("<li>and ").Append(rest.ToString(CultureInfo.InvariantCulture)).Append(" more</li>\r\n");
                if (Good != null) sb.Append("<li>").Append(Exporter.Escape(Good.Sentence.Length > 0 ? Good.Sentence : Good.Title)).Append("</li>\r\n");
                sb.Append("</ul>\r\n");
                return sb.ToString();
            }
            if (Facts.Count > 0)
            {
                sb.Append("<ul>\r\n");
                foreach (StoryFact f in Facts)
                {
                    sb.Append("<li>");
                    if (f.Time != Store.NoTime) sb.Append("<b>").Append(Exporter.Escape(Time(f.Time))).Append("</b> ");
                    sb.Append(Exporter.Escape(f.Text));
                    if (f.Why.Length > 0) sb.Append(" <i>Check: ").Append(Exporter.Escape(f.Why)).Append("</i>");
                    sb.Append("</li>\r\n");
                }
                if (More > 0) sb.Append("<li>and ").Append(More.ToString(CultureInfo.InvariantCulture)).Append(" more</li>\r\n");
                sb.Append("</ul>\r\n");
            }
            return sb.ToString();
        }
    }

    public static class StoryText
    {
        public static string Clock(long t, bool withDate)
        {
            if (t == Store.NoTime) return "";
            DateTime d = new DateTime(t);
            return d.ToString(withDate ? "d MMM HH:mm" : "HH:mm", CultureInfo.InvariantCulture);
        }

        // "at 08:44:31" or "from 08:44 to 08:52": seconds when both ends fall in the same minute.
        public static string Span(long from, long to, bool withDate)
        {
            if (from == Store.NoTime && to == Store.NoTime) return "";
            if (to == Store.NoTime || to <= from) return "at " + Clock(from == Store.NoTime ? to : from, withDate, true);
            if (from == Store.NoTime) return "at " + Clock(to, withDate, true);
            if (withDate && from != Store.NoTime && to != Store.NoTime && new DateTime(from).Year != new DateTime(to).Year) return "from " + Clock(from, true, false, true) + " to " + Clock(to, true, false, true);
            if (Clock(from, withDate) != Clock(to, withDate)) return "from " + Clock(from, withDate) + " to " + Clock(to, withDate);
            string a = Clock(from, withDate, true), b = Clock(to, withDate, true);
            return a == b ? "at " + a : "from " + a + " to " + b;
        }

        public static string Clock(long t, bool withDate, bool seconds)
        {
            if (!seconds) return Clock(t, withDate);
            if (t == Store.NoTime) return "";
            return new DateTime(t).ToString(withDate ? "d MMM HH:mm:ss" : "HH:mm:ss", CultureInfo.InvariantCulture);
        }

        // The same, with the year when year is true.
        public static string Clock(long t, bool withDate, bool seconds, bool year)
        {
            if (!year || !withDate || t == Store.NoTime) return Clock(t, withDate, seconds);
            return new DateTime(t).ToString(seconds ? "d MMM yyyy HH:mm:ss" : "d MMM yyyy HH:mm", CultureInfo.InvariantCulture);
        }

        public static string Range(long from, long to, bool withDate)
        {
            return Range(from, to, withDate, false);
        }

        public static string Range(long from, long to, bool withDate, bool year)
        {
            if (from == Store.NoTime || to == Store.NoTime) return "";
            string a = Clock(from, withDate, false, year), b = Clock(to, withDate, false, year);
            return a == b ? a : a + (year && withDate ? " \u2013 " : "\u2013") + b;
        }

        // "10 months before the newest line" for a time more than 30 days before it, else "".
        public static string Age(long t, long newest)
        {
            if (t == Store.NoTime || newest == Store.NoTime || newest - t <= 30 * TimeSpan.TicksPerDay) return "";
            DateTime a = new DateTime(t), b = new DateTime(newest);
            int months = (b.Year - a.Year) * 12 + b.Month - a.Month;
            if (a.AddMonths(months) > b) months--;
            string what = months < 2 ? Plural((int)((b - a).TotalDays), "day", "days") : months < 24 ? Plural(months, "month", "months") : Plural(months / 12, "year", "years");
            return what + " before the newest line";
        }

        public static string Duration(long ticks)
        {
            double s = ticks / (double)TimeSpan.TicksPerSecond;
            if (s < 1) return "under a second";
            if (s < 90) return Math.Round(s).ToString("0", CultureInfo.InvariantCulture) + " s";
            double m = s / 60;
            if (m < 90) return Math.Round(m).ToString("0", CultureInfo.InvariantCulture) + " min";
            return (m / 60).ToString("0.#", CultureInfo.InvariantCulture) + " h";
        }

        public static string Times(int n)
        {
            return n == 1 ? "once" : n.ToString("N0", CultureInfo.InvariantCulture) + " times";
        }

        public static string Plural(int n, string one, string many)
        {
            return n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }

        // "msiexec /i ContosoVpn.msi /qn" from the command line a log shows, without the folders, cut at 70 characters.
        public static string Command(string cmd)
        {
            if (string.IsNullOrEmpty(cmd)) return "";
            string s = cmd.Trim();
            int w = s.IndexOf(" with user context", StringComparison.OrdinalIgnoreCase);
            if (w > 0) s = s.Substring(0, w);
            StringBuilder sb = new StringBuilder();
            int i = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"')
                {
                    int e = s.IndexOf('"', i + 1);
                    if (e < 0) e = s.Length - 1;
                    string q = s.Substring(i + 1, e - i - 1);
                    sb.Append(q.IndexOfAny(new char[] { '\\', '/' }) >= 0 && q.IndexOf(' ') < 0 ? Leaf(q) : q.IndexOfAny(new char[] { '\\', '/' }) >= 0 && IsFile(q) ? Leaf(q) : q);
                    i = e + 1;
                    continue;
                }
                int j = i;
                while (j < s.Length && s[j] != ' ' && s[j] != '"') j++;
                string word = s.Substring(i, j - i);
                sb.Append(word.Length > 3 && (word[1] == ':' || word.StartsWith("\\\\", StringComparison.Ordinal)) && word.IndexOf('\\') >= 0 ? Leaf(word) : word);
                i = j;
                while (i < s.Length && s[i] == ' ') { sb.Append(' '); i++; }
            }
            string r = sb.ToString().Trim();
            return r.Length > 70 ? r.Substring(0, 69) + "\u2026" : r;
        }

        static bool IsFile(string q)
        {
            string l = Leaf(q);
            return l.IndexOf('.') > 0 && q.Length > 3;
        }

        static string Leaf(string path)
        {
            int k = path.LastIndexOfAny(new char[] { '\\', '/' });
            return k >= 0 && k < path.Length - 1 ? path.Substring(k + 1) : path;
        }

        // A phrase for the table text of a code, such as "fatal error during installation".
        public static string Phrase(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string s = text.Trim();
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(s, @"^(?:MSI|WinHTTP(?: / WinINet)?|[A-Z][A-Z0-9_]{2,}):\s+");
            if (m.Success) s = s.Substring(m.Length);
            while (s.EndsWith(".", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 1);
            if (s.Length > 1 && char.IsUpper(s[0]) && char.IsLower(s[1])) s = char.ToLowerInvariant(s[0]) + s.Substring(1);
            return s;
        }

        // What LogVice's tables say about an exit code of an installer, as a phrase. Null when they say nothing.
        public static string ExitMeaning(long code)
        {
            if (code == 0 || code == 1707) return "success";
            // The tables give 2250 an Office meaning for the Office CSP. From any other installer it means nothing known.
            if (code == 2250) return null;
            uint u = Convert(code);
            string t = Codes.TableText(u);
            if (t == null)
            {
                t = ErrorAdvice.Meaning(u);
            }
            return Phrase(t);
        }

        // What the tables say about an error code, as a phrase.
        public static string CodeMeaning(uint u)
        {
            string t = Codes.TableText(u);
            if (t == null) t = ErrorAdvice.Meaning(u);
            return Phrase(t);
        }

        public static string Label(uint u)
        {
            return u < 0x10000 ? u.ToString(CultureInfo.InvariantCulture) : "0x" + u.ToString("X8", CultureInfo.InvariantCulture);
        }

        public static bool Known(uint u)
        {
            return Codes.TableText(u) != null || ErrorAdvice.Meaning(u) != null;
        }

        public static uint Convert(long code)
        {
            if (code < 0 && code >= int.MinValue) return unchecked((uint)(int)code);
            return unchecked((uint)code);
        }

        // "1603", or "0x80072EE7" for the big ones.
        public static string CodeLabel(long code)
        {
            if (code < 0 || code > 0xFFFFFF) return "0x" + Convert(code).ToString("X8", CultureInfo.InvariantCulture);
            return code.ToString(CultureInfo.InvariantCulture);
        }

        // "exit code 1603 (fatal error during installation)", or a plain statement that the code is not known.
        public static string ExitText(long code)
        {
            string label = "exit code " + CodeLabel(code);
            string m = ExitMeaning(code);
            if (m != null) return label + " (" + m + ")";
            return label + " (not in LogVice's tables, search it with Lookup)";
        }

        // "0x80072EE7 (the server name or address could not be resolved)".
        public static string HresultText(uint u)
        {
            string label = "0x" + u.ToString("X8", CultureInfo.InvariantCulture);
            string m = CodeMeaning(u);
            return m != null ? label + " (" + m + ")" : label;
        }

        public static string Trim(string s, int max)
        {
            if (s == null) return "";
            s = s.Replace("\r\n", " ").Replace('\n', ' ').Replace('\t', ' ').Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            return s.Length > max ? s.Substring(0, max - 1) + "\u2026" : s;
        }
    }

    // Reads codes and names out of a line, without regular expressions: it runs for many rows.
    public static class StoryScan
    {
        static readonly string[] ExitMarkers = { "xit code", "xitcode", "xited with code", "xit win32 code", "xited with exit code", "lpExitCode", "xitCode" };

        // The exit code in a line such as "terminated with exitcode: 1603", "exit code (3010)" or "exited with code 0".
        public static bool Exit(string m, out long code)
        {
            code = 0;
            foreach (string mk in ExitMarkers)
            {
                int k = m.IndexOf(mk, StringComparison.Ordinal);
                if (k < 0) continue;
                if (Number(m, k + mk.Length, out code)) return true;
            }
            return false;
        }

        // "Powershell exit code is 1" in a script log: a code that the script chose. Windows codes (large ones) are not meant.
        public static bool ScriptExit(string m, string logName, string comp, out long code)
        {
            code = 0;
            string where = (logName ?? "") + " " + (comp ?? "");
            bool script = where.IndexOf("AgentExecutor", StringComparison.OrdinalIgnoreCase) >= 0 || where.IndexOf("HealthScripts", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf("Powershell exit code", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("remediation script", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf("detection script", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("policy result", StringComparison.Ordinal) >= 0;
            if (!script) return false;
            int k = m.IndexOf("xit code", StringComparison.Ordinal);
            if (k < 0) return false;
            k += 8;
            if (string.CompareOrdinal(m, k, " is", 0, 3) == 0) k += 3;
            return Number(m, k, out code) && code >= 0 && code < 256;
        }

        // A number after up to a few separators: " : = (". Decimal with an optional minus, or 0x hex.
        public static bool Number(string m, int at, out long value)
        {
            value = 0;
            int i = at, skipped = 0;
            while (i < m.Length && (m[i] == ' ' || m[i] == ':' || m[i] == '=' || m[i] == '(' || m[i] == '\t' || m[i] == '[') && skipped < 12) { i++; skipped++; }
            if (i >= m.Length) return false;
            if (i + 2 < m.Length && m[i] == '0' && (m[i + 1] == 'x' || m[i + 1] == 'X'))
            {
                int j = i + 2;
                long v = 0;
                int n = 0;
                while (j < m.Length && n < 8 && Hex(m[j]) >= 0) { v = v * 16 + Hex(m[j]); j++; n++; }
                if (n == 0) return false;
                value = v;
                return true;
            }
            bool neg = false;
            if (m[i] == '-') { neg = true; i++; }
            long d = 0;
            int digits = 0;
            while (i < m.Length && m[i] >= '0' && m[i] <= '9' && digits < 10) { d = d * 10 + (m[i] - '0'); i++; digits++; }
            if (digits == 0) return false;
            // 12abc is not a number.
            if (i < m.Length && (char.IsLetter(m[i]) || m[i] == '_')) return false;
            value = neg ? -d : d;
            return true;
        }

        public static int Hex(char c)
        {
            if (c >= '0' && c <= '9') return c - '0';
            if (c >= 'a' && c <= 'f') return c - 'a' + 10;
            if (c >= 'A' && c <= 'F') return c - 'A' + 10;
            return -1;
        }

        // The first 0x code of 8 hex digits that is an error (the top bit is set), or false.
        public static bool Hresult(string m, out uint code)
        {
            int end;
            return HresultAt(m, out code, out end);
        }

        // The same, and where the code ends.
        public static bool HresultAt(string m, out uint code, out int end)
        {
            code = 0;
            end = 0;
            int from = 0;
            for (int tries = 0; tries < 6; tries++)
            {
                int k = m.IndexOf("0x", from, StringComparison.Ordinal);
                if (k < 0) k = m.IndexOf("0X", from, StringComparison.Ordinal);
                if (k < 0 || k + 10 > m.Length) return false;
                uint v = 0;
                int n = 0;
                while (n < 8 && Hex(m[k + 2 + n]) >= 0) { v = v * 16 + (uint)Hex(m[k + 2 + n]); n++; }
                bool isEnd = k + 10 >= m.Length || Hex(m[k + 10]) < 0;
                if (n == 8 && isEnd && v >= 0x80000000u) { code = v; end = k + 10; return true; }
                from = k + 2;
            }
            return false;
        }

        // The words that a log writes right after a code, such as "Authorization grant failed for this assertion" in
        // "[1098] Error: 0xCAA20003 Authorization grant failed for this assertion.": the first sentence, at most max characters.
        // Null when no words follow the code.
        public static string Following(string m, int end, int max)
        {
            if (m == null || end >= m.Length) return null;
            int i = end;
            while (i < m.Length && (m[i] == ' ' || m[i] == ':' || m[i] == '-' || m[i] == ',' || m[i] == '\t')) i++;
            if (i >= m.Length || !char.IsLetter(m[i])) return null;
            int e = m.IndexOfAny(new char[] { '\r', '\n' }, i);
            string s = e < 0 ? m.Substring(i) : m.Substring(i, e - i);
            int dot = s.IndexOf(". ", StringComparison.Ordinal);
            if (dot > 0) s = s.Substring(0, dot);
            s = s.Trim().TrimEnd('.', ' ', '\u21B5', '\u23CE');
            // Words that read as a sentence: a capital, and at least three words. "for dp01" is not a description.
            if (s.Length < 12 || !char.IsUpper(s[0]) || s.Split(' ').Length < 3) return null;
            return StoryText.Trim(s, max);
        }

        // The text between the first pair of double quotes after a marker, or null.
        public static string Quoted(string m, string marker)
        {
            int k = m.IndexOf(marker, StringComparison.Ordinal);
            if (k < 0) return null;
            int a = m.IndexOf('"', k + marker.Length - 1 >= 0 ? k + marker.Length - 1 : k);
            if (a < 0) return null;
            int b = m.IndexOf('"', a + 1);
            if (b < 0) return null;
            return m.Substring(a + 1, b - a - 1);
        }

        // "KB5099001" in a line, or null.
        public static string Kb(string m)
        {
            int from = 0;
            while (from < m.Length)
            {
                int k = m.IndexOf("KB", from, StringComparison.Ordinal);
                if (k < 0) return null;
                int j = k + 2, n = 0;
                while (j < m.Length && m[j] >= '0' && m[j] <= '9') { j++; n++; }
                if (n >= 6 && n <= 8 && (k == 0 || !char.IsLetterOrDigit(m[k - 1]))) return m.Substring(k, 2 + n);
                from = k + 2;
            }
            return null;
        }

        // The first GUID in a line (36 characters), lower case, or null.
        public static string Guid(string m, out int at)
        {
            at = -1;
            for (int i = 0; i + 36 <= m.Length; i++)
            {
                if (m[i + 8] != '-') continue;
                if (m[i + 13] != '-' || m[i + 18] != '-' || m[i + 23] != '-') continue;
                bool ok = true;
                for (int k = 0; k < 36 && ok; k++)
                {
                    if (k == 8 || k == 13 || k == 18 || k == 23) continue;
                    ok = Hex(m[i + k]) >= 0;
                }
                if (!ok) continue;
                at = i;
                return m.Substring(i, 36).ToLowerInvariant();
            }
            return null;
        }

        // The text in parentheses right after position at (spaces allowed), or null.
        public static string Paren(string m, int at)
        {
            int i = at;
            while (i < m.Length && m[i] == ' ') i++;
            if (i >= m.Length || m[i] != '(') return null;
            int e = m.IndexOf(')', i + 1);
            if (e < 0 || e - i < 3 || e - i > 110) return null;
            string s = m.Substring(i + 1, e - i - 1).Trim();
            if (s.Length < 2) return null;
            return s;
        }

        public static bool Has(string m, string word)
        {
            return m.IndexOf(word, StringComparison.Ordinal) >= 0;
        }

        public static bool HasAny(string m, string[] words)
        {
            foreach (string w in words) if (m.IndexOf(w, StringComparison.Ordinal) >= 0) return true;
            return false;
        }
    }
}
