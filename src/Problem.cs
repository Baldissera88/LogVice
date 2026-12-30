namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    public enum ProblemStatus
    {
        Failed = 0, NotDetected = 1, StillThere = 2, Retrying = 3, Recovered = 4, RestartNeeded = 5, Warning = 6, Note = 7, Good = 8
    }

    // A stretch of the merged list that belongs to a problem. Src -1 means any log.
    public sealed class ProblemRange
    {
        public int Src = -1;
        public int FromRank, ToRank;
    }

    // Why it failed, in one sentence, and the line that says so.
    public sealed class Cause
    {
        // "msi-1920", "msi-ca", "download-chain", "detect-rule", "detect-productcode", "ts-step", ...
        public string Rule = "";
        // One sentence, no guessing.
        public string Text = "";
        // False means "Where it failed".
        public bool Certain = true;
        // The evidence line in the open logs, or -1.
        public int Entry = -1;
        // Or the related log it is in.
        public string LogPath;
        // 1-based line in that log.
        public int LogLine;
        // The evidence line, trimmed to 300.
        public string LogText = "";
    }

    public sealed class RelatedLog
    {
        public string Path = "", Why = "";
        public bool Open;
    }

    // One try of an install, with the command it ran and when. The related-log search matches logs against these.
    public sealed class ProblemTry
    {
        public long Start = Store.NoTime, Finish = Store.NoTime;
        public string Command = "";
        public bool Failed;
    }

    // One thing that went wrong (or worth knowing) in the open logs.
    public sealed class Problem
    {
        // Stable: "app|install|<id or name>", "ts|<log>", "step|<name>", "update|KB...", "script|<name>", "code|0x...", "finding|<rule>", "first", "gap".
        public string Id = "";
        // StoryFact.Kind words plus "download".
        public string Kind = "";
        public FactSeverity Severity;
        public ProblemStatus Status;
        // List row 1.
        public string Title = "";
        // List row 2: "1603 . 2 attempts . 09:46".
        public string Sub = "";
        // Card: "Contoso Timesheet 4.2 failed to install."
        public string Sentence = "";
        // Card: "2 attempts, last at 09:46 . exit code 1603 (...)"
        public string Meta = "";
        public int Attempts;
        public long First = Store.NoTime, Last = Store.NoTime;
        public bool HasCode;
        public long Code;
        public string CodeText = "";
        // Null means no certain cause.
        public Cause Cause;
        // 1-3 things to check.
        public readonly List<string> Checks = new List<string>();
        public string Command = "";
        // Entries that show it, capped at 400.
        public readonly List<int> Evidence = new List<int>();
        public readonly List<ProblemRange> Ranges = new List<ProblemRange>();
        // Other problem ids.
        public readonly List<string> Related = new List<string>();
        // Task sequence: the last 10 lines of the step.
        public readonly List<string> Lines = new List<string>();
        // The MSI log or AgentExecutor.log that was found.
        public RelatedLog Log;
        // "LogVice can't tell the cause from these logs. Open the MSI log to see more."
        public string Fallback = "";
        // The line that Show the lines selects, or -1.
        public int KeyEntry = -1;
        // "10 months before the newest line" for what is old in logs that span more than a month, else "".
        public string Age = "";
        // The fact it came from.
        public StoryFact Fact;
        // The app name, for an app problem; "" otherwise.
        public string App = "";
        // Each try, oldest first. Empty for problems that are not installs.
        public readonly List<ProblemTry> Tries = new List<ProblemTry>();
        // A line under the card that is not a cause, such as "Also: a download error happened 4 min before (0x80072EE7)".
        public string Also = "";
        // The detection rule the app was checked with, in words, or "".
        public string Rule = "";
        // The MSI product code that the detection rule or AppDiscovery names, or "".
        public string RuleProductCode = "";
        // A service problem: the display name of the service and, in a sentence, what the Service Control Manager says about it.
        public string Service = "", Reason = "";
        // The event ID the reason comes from, such as 7038.
        public string EventId = "";
        // A problem that stands for several repeated codes of one log: how many, the codes, and for each "code|sentence".
        public int Members;
        public readonly List<string> Codes = new List<string>();
        public readonly List<string> Parts = new List<string>();

        // A copy that can be changed without touching this one. The fact is shared, it is never changed.
        public Problem Clone()
        {
            Problem c = new Problem();
            c.Id = Id; c.Kind = Kind; c.Severity = Severity; c.Status = Status; c.Title = Title; c.Sub = Sub; c.Sentence = Sentence; c.Meta = Meta;
            c.Attempts = Attempts; c.First = First; c.Last = Last; c.HasCode = HasCode; c.Code = Code; c.CodeText = CodeText;
            if (Cause != null)
            {
                Cause k = new Cause();
                k.Rule = Cause.Rule; k.Text = Cause.Text; k.Certain = Cause.Certain; k.Entry = Cause.Entry; k.LogPath = Cause.LogPath; k.LogLine = Cause.LogLine; k.LogText = Cause.LogText;
                c.Cause = k;
            }
            c.Checks.AddRange(Checks);
            c.Command = Command;
            c.Evidence.AddRange(Evidence);
            foreach (ProblemRange r in Ranges)
            {
                ProblemRange n = new ProblemRange();
                n.Src = r.Src; n.FromRank = r.FromRank; n.ToRank = r.ToRank;
                c.Ranges.Add(n);
            }
            c.Related.AddRange(Related);
            c.Lines.AddRange(Lines);
            if (Log != null)
            {
                RelatedLog l = new RelatedLog();
                l.Path = Log.Path; l.Why = Log.Why; l.Open = Log.Open;
                c.Log = l;
            }
            c.Fallback = Fallback; c.KeyEntry = KeyEntry; c.Fact = Fact;
            c.Age = Age;
            c.App = App; c.Also = Also; c.Rule = Rule; c.RuleProductCode = RuleProductCode;
            c.Service = Service; c.Reason = Reason; c.EventId = EventId;
            c.Members = Members; c.Codes.AddRange(Codes); c.Parts.AddRange(Parts);
            foreach (ProblemTry t in Tries)
            {
                ProblemTry n = new ProblemTry();
                n.Start = t.Start; n.Finish = t.Finish; n.Command = t.Command; n.Failed = t.Failed;
                c.Tries.Add(n);
            }
            return c;
        }
    }

    // The entries a problem is about. Runs on a background thread.
    public static class ProblemRows
    {
        public static bool HasAnyCode(string m, List<string> codes)
        {
            foreach (string c in codes) if (m.IndexOf(c, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // The entries inside the ranges plus the evidence; for "code|" ids every entry that holds the code.
        // Null when cancelled returns true.
        public static HashSet<int> For(Store st, Problem p, Func<bool> cancelled)
        {
            HashSet<int> set = new HashSet<int>();
            if (st == null || p == null) return set;
            int n = st.Count;
            foreach (int e in p.Evidence) if (e >= 0 && e < n) set.Add(e);
            if (p.KeyEntry >= 0 && p.KeyEntry < n) set.Add(p.KeyEntry);
            bool ordered = st.Order.Length >= n;
            foreach (ProblemRange r in p.Ranges)
            {
                int from = Math.Max(0, r.FromRank), to = Math.Min(n - 1, r.ToRank);
                for (int k = from; k <= to; k++)
                {
                    if ((k & 4095) == 0 && cancelled != null && cancelled()) return null;
                    int e = ordered ? st.Order[k] : k;
                    if (e < 0 || e >= n) continue;
                    if (r.Src >= 0 && st.Src[e] != r.Src) continue;
                    set.Add(e);
                }
            }
            if (p.Id.StartsWith("group|", StringComparison.Ordinal) && p.Codes.Count > 0)
            {
                for (int e = 0; e < n; e++)
                {
                    if ((e & 4095) == 0 && cancelled != null && cancelled()) return null;
                    string m = st.Msg[e];
                    if (m != null && HasAnyCode(m, p.Codes)) set.Add(e);
                }
            }
            if (p.Id.StartsWith("code|", StringComparison.Ordinal))
            {
                string needle = p.CodeText.Length > 0 ? p.CodeText : p.Id.Substring(5);
                if (needle.Length > 0)
                {
                    for (int e = 0; e < n; e++)
                    {
                        if ((e & 4095) == 0 && cancelled != null && cancelled()) return null;
                        string m = st.Msg[e];
                        if (m != null && m.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0) set.Add(e);
                    }
                }
            }
            return set;
        }
    }

    // A problem as text for a ticket and as HTML.
    public static class ProblemText
    {
        // The sentence of a problem as a row shows it: with its code and what the code means, when the sentence has not got it.
        public static string RowText(Problem p)
        {
            string s = p.Sentence.Length > 0 ? p.Sentence : p.Title;
            if (!p.HasCode || p.CodeText.Length == 0 || s.IndexOf(p.CodeText, StringComparison.OrdinalIgnoreCase) >= 0) return s;
            uint u = StoryText.Convert(p.Code);
            string code = u >= 0x10000 ? StoryText.HresultText(u) : StoryText.ExitText(p.Code);
            int dot = s.IndexOf(". ", StringComparison.Ordinal);
            string head = (dot > 0 ? s.Substring(0, dot) : s).TrimEnd('.');
            string rest = dot > 0 ? s.Substring(dot + 1) : "";
            bool failed = head.EndsWith("failed to install", StringComparison.Ordinal) || head.EndsWith("could not be removed", StringComparison.Ordinal)
                || head.EndsWith("failed", StringComparison.Ordinal) || head.IndexOf("failed at step '", StringComparison.Ordinal) >= 0;
            return head + (failed ? " with " + code : " \u2014 " + code) + "." + rest;
        }

        public static string Ticket(Problem p, Story story)
        {
            if (p == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append(p.Sentence.Length > 0 ? p.Sentence : p.Title).Append("\r\n");
            if (p.Meta.Length > 0) sb.Append(p.Meta).Append("\r\n");
            if (p.Cause != null && p.Cause.Text.Length > 0)
                sb.Append(p.Cause.Certain ? "Cause: " : "Where it failed: ").Append(p.Cause.Text).Append("\r\n");
            else if (p.Fallback.Length > 0) sb.Append(p.Fallback).Append("\r\n");
            if (p.Also.Length > 0) sb.Append(p.Also).Append("\r\n");
            if (p.Rule.Length > 0) sb.Append(p.Rule).Append("\r\n");
            foreach (string c in p.Checks) sb.Append("Check: ").Append(c).Append("\r\n");
            if (p.Command.Length > 0) sb.Append("Command: ").Append(p.Command).Append("\r\n");
            if (p.Log != null && p.Log.Path.Length > 0) sb.Append("Log: ").Append(Demo.Show(p.Log.Path)).Append("\r\n");
            if (p.Cause != null && p.Cause.LogText.Length > 0)
            {
                sb.Append("Line: ");
                if (!string.IsNullOrEmpty(p.Cause.LogPath) && p.Cause.LogLine > 0) sb.Append(MsiMatch.Leaf(p.Cause.LogPath)).Append(", line ").Append(p.Cause.LogLine.ToString("N0", CultureInfo.InvariantCulture)).Append(": ");
                sb.Append(p.Cause.LogText).Append("\r\n");
            }
            if (p.Lines.Count > 0)
            {
                sb.Append("Last lines of the step:\r\n");
                foreach (string l in p.Lines) sb.Append("  ").Append(l).Append("\r\n");
            }
            if (p.Last != Store.NoTime && story != null) sb.Append("Last seen: ").Append(story.Time(p.Last)).Append("\r\n");
            return sb.ToString();
        }

        public static string Html(Problem p, Story story)
        {
            if (p == null) return "";
            StringBuilder sb = new StringBuilder();
            sb.Append("<h2>").Append(Exporter.Escape(p.Title.Length > 0 ? p.Title : p.Sentence)).Append("</h2>\r\n");
            sb.Append("<p><b>").Append(Exporter.Escape(p.Sentence)).Append("</b>");
            if (p.Meta.Length > 0) sb.Append("<br>").Append(Exporter.Escape(p.Meta));
            sb.Append("</p>\r\n");
            if (p.Cause != null && p.Cause.Text.Length > 0)
                sb.Append("<p>").Append(p.Cause.Certain ? "Cause: " : "Where it failed: ").Append(Exporter.Escape(p.Cause.Text)).Append("</p>\r\n");
            else if (p.Fallback.Length > 0) sb.Append("<p>").Append(Exporter.Escape(p.Fallback)).Append("</p>\r\n");
            if (p.Also.Length > 0) sb.Append("<p>").Append(Exporter.Escape(p.Also)).Append("</p>\r\n");
            if (p.Rule.Length > 0) sb.Append("<p>").Append(Exporter.Escape(p.Rule)).Append("</p>\r\n");
            if (p.Checks.Count > 0)
            {
                sb.Append("<ul>\r\n");
                foreach (string c in p.Checks) sb.Append("<li><i>Check:</i> ").Append(Exporter.Escape(c)).Append("</li>\r\n");
                sb.Append("</ul>\r\n");
            }
            if (p.Command.Length > 0) sb.Append("<p>Command: <code>").Append(Exporter.Escape(p.Command)).Append("</code></p>\r\n");
            if (p.Log != null && p.Log.Path.Length > 0) sb.Append("<p>Log: ").Append(Exporter.Escape(p.Log.Path)).Append("</p>\r\n");
            if (p.Cause != null && p.Cause.LogText.Length > 0) sb.Append("<pre>").Append(Exporter.Escape(p.Cause.LogText)).Append("</pre>\r\n");
            if (p.Lines.Count > 0)
            {
                sb.Append("<p>Last lines of the step:</p>\r\n<pre>");
                foreach (string l in p.Lines) sb.Append(Exporter.Escape(l)).Append("\r\n");
                sb.Append("</pre>\r\n");
            }
            if (p.Last != Store.NoTime && story != null) sb.Append("<p>Last seen: ").Append(Exporter.Escape(story.Time(p.Last))).Append("</p>\r\n");
            return sb.ToString();
        }
    }

    // Stand-in until the diagnosis engine makes real problems: one problem per fact.
    public static class ProblemBuilder
    {
        // Fills story.Problems (problems, then warnings, then notes) and story.Good (the good facts in one row, or null).
        public static void FromStory(Story story)
        {
            story.Problems.Clear();
            story.Good = null;
            Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
            List<string> good = new List<string>();
            StoryFact firstGood = null;
            foreach (StoryFact f in story.Facts)
            {
                if (f.Severity == FactSeverity.Good)
                {
                    if (firstGood == null) firstGood = f;
                    good.Add(f.Text.TrimEnd('.'));
                    continue;
                }
                Problem p = new Problem();
                p.Kind = f.Kind;
                p.Severity = f.Severity;
                p.Status = StatusOf(f);
                p.Title = f.Short.Length > 0 ? f.Short : StoryText.Trim(f.Text, 80);
                string key = f.Kind + "|" + p.Title;
                int n;
                seen.TryGetValue(key, out n);
                seen[key] = n + 1;
                p.Id = n == 0 ? key : key + "#" + (n + 1).ToString(CultureInfo.InvariantCulture);
                string tm = f.Time == Store.NoTime ? "" : story.Time(f.Time);
                p.Sub = tm;
                p.Sentence = f.Text;
                p.Meta = f.Why.Length > 0 ? (tm.Length > 0 ? tm + " . " : "") + f.Why : tm;
                p.Attempts = 1;
                p.First = f.Time;
                p.Last = f.Time;
                if (f.Why.Length > 0) p.Checks.Add(f.Why);
                if (f.Entry >= 0) p.Evidence.Add(f.Entry);
                p.KeyEntry = f.Entry;
                p.Fact = f;
                story.Problems.Add(p);
            }
            if (firstGood != null)
            {
                Problem g = new Problem();
                g.Id = "good";
                g.Kind = "good";
                g.Severity = FactSeverity.Good;
                g.Status = ProblemStatus.Good;
                g.Title = string.Join(" \u00B7 ", good.ToArray());
                g.Sentence = g.Title + ".";
                g.Attempts = 0;
                g.First = firstGood.Time;
                g.Last = firstGood.Time;
                if (firstGood.Entry >= 0) g.Evidence.Add(firstGood.Entry);
                g.KeyEntry = firstGood.Entry;
                g.Fact = firstGood;
                story.Good = g;
            }
        }

        static ProblemStatus StatusOf(StoryFact f)
        {
            if (f.Severity == FactSeverity.Info) return ProblemStatus.Note;
            if (f.Severity == FactSeverity.Warning) return f.Kind == "restart" ? ProblemStatus.RestartNeeded : ProblemStatus.Warning;
            string t = f.Text.ToLowerInvariant();
            if (f.Kind == "restart" || t.Contains("restart")) return ProblemStatus.RestartNeeded;
            if (t.Contains("not detected")) return ProblemStatus.NotDetected;
            if (t.Contains("still ")) return ProblemStatus.StillThere;
            if (t.Contains("try again") || t.Contains("will retry") || t.Contains("retry")) return ProblemStatus.Retrying;
            return ProblemStatus.Failed;
        }
    }
}
