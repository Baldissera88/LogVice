namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Text;

    // What happened for an event log that repeats a few codes (made-up device management events): the layout of the time
    // column, the words of the log, repeated codes as warnings and in one row, the count of hidden rows, Explain this line.
    static partial class Program
    {
        static void StoryFormatTests()
        {
            FormatFollowing();
            FormatDescriptions();
            FormatUnknownCodes();
            FormatGroups();
            FormatRanking();
            FormatTimeColumn();
            FormatMoreCount();
            FormatExplain();
        }

        const string AadLog = "AAD/Operational";
        const string AadComp = "Microsoft-Windows-AAD";

        // A row of the made-up event log: the day (0 is the first day of the test), the time, and the text.
        static string Aad(int day, string time, string text)
        {
            return AadLog + "|evt|" + AadComp + "|" + day.ToString(CultureInfo.InvariantCulture) + "." + time + "|e|" + text;
        }

        // n rows of one code, spread over the days from day0 to day1.
        static void AadRows(List<string> rows, string code, string words, int n, int day0, int day1)
        {
            for (int k = 0; k < n; k++)
            {
                int day = n == 1 ? day0 : day0 + (day1 - day0) * k / (n - 1);
                int minute = (k * 7) % 50;
                rows.Add(Aad(day, "09:" + (10 + minute / 2).ToString("00", CultureInfo.InvariantCulture) + ":" + (k % 60).ToString("00", CultureInfo.InvariantCulture), "[1098] Error: " + code + (words.Length > 0 ? " " + words : "")));
            }
        }

        static Story AadStory(out Store st, params string[] extra)
        {
            List<string> rows = new List<string>();
            AadRows(rows, "0xCAA5001C", "Token broker operation failed.", 99, 0, 3);
            AadRows(rows, "0xCAA100D8", "", 20, 0, 3);
            AadRows(rows, "0xCAA70004", "The server or proxy was not found.", 202, 0, 3);
            AadRows(rows, "0xC000023C", "", 50, 0, 3);
            AadRows(rows, "0xCAA20003", "Authorization grant failed for this assertion.", 20, 0, 3);
            AadRows(rows, "0x8AA5015A", "A user parameter probably because the resource tenant changed, we are resetting the authentication context parameters.", 24, 0, 3);
            foreach (string e in extra) rows.Add(e);
            st = AadStore(rows.ToArray());
            return StoryOf(st, null);
        }

        // The log of a row that has a folder in its name is named like an event log: "AAD/Operational".
        static Store AadStore(params string[] rows)
        {
            Store st = StoryStore(rows);
            foreach (LogSource src in st.Sources) if (src.Path.Contains("/")) src.Name = src.Path;
            return st;
        }

        static int Shown(Story s)
        {
            int n = 0;
            foreach (Problem p in s.Problems) if (p.Status != ProblemStatus.Note) n++;
            return n;
        }

        static void FormatFollowing()
        {
            int end = "[1098] Error: 0xCAA20003".Length;
            Check(StoryScan.Following("[1098] Error: 0xCAA20003 Authorization grant failed for this assertion.", end, 90) == "Authorization grant failed for this assertion", "the words after the code are read, without the full stop");
            string long1 = "[1097] Error: 0x8AA5015A A user parameter probably because the resource tenant changed, we are resetting the authentication context parameters.";
            string w = StoryScan.Following(long1, "[1097] Error: 0x8AA5015A".Length, 90);
            Check(w != null && w.Length <= 90 && w.StartsWith("A user parameter probably because the resource tenant changed", StringComparison.Ordinal) && w.EndsWith("\u2026", StringComparison.Ordinal), "long words are cut at 90 characters (" + w + ")");
            Check(StoryScan.Following("Request failed with 0x8FFF1234 for dp01", "Request failed with 0x8FFF1234".Length, 90) == null, "a host name after the code is not a description");
            Check(StoryScan.Following("Failed with error 0x80072EE7", "Failed with error 0x80072EE7".Length, 90) == null, "nothing after the code is nothing");
            Check(StoryScan.Following("Code (0x8FFF1234) was returned by the service on this device", "Code (0x8FFF1234".Length, 90) == null, "a bracket after the code is not a description");
            Check(StoryScan.Following("0xCAA20003 Authorization grant failed for this assertion. More text follows here.", "0xCAA20003".Length, 90) == "Authorization grant failed for this assertion", "only the first sentence is used");
        }

        static void FormatDescriptions()
        {
            List<string> rows = new List<string>();
            AadRows(rows, "0xCAA20003", "Authorization grant failed for this assertion.", 20, 0, 3);
            Store st = AadStore(rows.ToArray());
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "cluster", "0xCAA20003");
            Check(f != null && f.Text.StartsWith("0xCAA20003 Authorization grant failed for this assertion \u2014 20 times, 5 Dec ", StringComparison.Ordinal) && f.Text.Contains(" \u2013 8 Dec "), "an unknown code with the same words on every line is told in the words of the log (" + (f == null ? StoryDump(s) : f.Text) + ")");
            Check(f != null && f.Severity == FactSeverity.Warning && f.Why.Length == 0, "an unknown code is a warning, with no check");
            Check(f != null && !f.Text.Contains("unknown") && !f.Text.Contains("Lookup") && !s.Headline.Contains("Lookup") && !s.Headline.Contains("unknown"), "no 'unknown code' and no Lookup in the row or the headline (" + s.Headline + ")");

            // Other words on some lines: the most common ones, and a note.
            rows.Clear();
            AadRows(rows, "0xCAA20003", "Authorization grant failed for this assertion.", 5, 0, 1);
            AadRows(rows, "0xCAA20003", "Authorization grant was refused by the broker.", 2, 0, 1);
            st = AadStore(rows.ToArray());
            s = StoryOf(st, null);
            f = StoryFind(s, "cluster", "0xCAA20003");
            Check(f != null && f.Text.StartsWith("0xCAA20003 Authorization grant failed for this assertion (and other messages) \u2014 7 times", StringComparison.Ordinal), "with different words the most common are used, and it says there are others (" + (f == null ? "" : f.Text) + ")");

            // A code that LogVice knows keeps the words of its table, not the words of the line.
            rows.Clear();
            AadRows(rows, "0x80072EE7", "The wording of the log is not used here.", 5, 0, 1);
            st = AadStore(rows.ToArray());
            s = StoryOf(st, null);
            f = StoryFind(s, "cluster", "0x80072EE7");
            Check(f != null && f.Text.StartsWith("0x80072EE7 (the server name or address could not be resolved) \u2014 5 times", StringComparison.Ordinal) && !f.Text.Contains("wording"), "a known code is told from LogVice's tables (" + (f == null ? "" : f.Text) + ")");
        }

        static void FormatUnknownCodes()
        {
            List<string> rows = new List<string>();
            AadRows(rows, "0xC000023C", "", 24, 0, 1);
            Store st = AadStore(rows.ToArray());
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "cluster", "0xC000023C");
            Check(f != null && f.Text.StartsWith("0xC000023C \u2014 24 times", StringComparison.Ordinal) && !f.Text.Contains("unknown"), "an unknown code with no words is its code and its count (" + (f == null ? "" : f.Text) + ")");
            Problem p = s.Problems.Count > 0 ? s.Problems[0] : null;
            Check(p != null && p.Severity == FactSeverity.Warning && p.Fallback == "Not in LogVice's tables." && p.Checks.Count == 0 && p.Cause == null, "the problem has one short note and no cause and no check");
            string ticket = p == null ? "" : ProblemText.Ticket(p, s);
            Check(ticket.IndexOf("does not know", StringComparison.Ordinal) < 0 && ticket.IndexOf("unknown code", StringComparison.Ordinal) < 0 && ticket.IndexOf("Search it with Lookup", StringComparison.Ordinal) < 0, "the ticket says it once (" + ticket.Replace("\r\n", " / ") + ")");
            Check(s.Headline.IndexOf("Lookup", StringComparison.Ordinal) < 0 && s.Headline.IndexOf("unknown", StringComparison.Ordinal) < 0 && s.Verdict == StoryVerdict.Warnings, "the headline names no Lookup, and the verdict is warnings (" + s.Headline + ")");
        }

        static void FormatGroups()
        {
            Store st;
            Story s = AadStory(out st);
            Check(Shown(s) == 1 && s.Problems[0].Id == "group|" + AadLog, "six repeated codes in one log are one row (" + Shown(s) + ": " + StoryDump(s) + ")");
            Problem g = s.Problems.Count > 0 ? s.Problems[0] : null;
            Check(g != null && g.Members == 6 && g.Codes.Count == 6 && g.Attempts == 415 && g.Severity == FactSeverity.Warning, "the group knows its codes and its lines (" + (g == null ? "" : g.Members + "/" + g.Codes.Count + "/" + g.Attempts) + ")");
            Check(g != null && g.Sentence.StartsWith(AadComp + " wrote 6 different error codes 415 times (5 Dec ", StringComparison.Ordinal) && g.Sentence.Contains(" \u2013 8 Dec ") && g.Sentence.EndsWith(")", StringComparison.Ordinal), "the row names the provider, the codes, the lines and the days (" + (g == null ? "" : g.Sentence) + ")");
            Check(g != null && g.Codes[0] == "0xCAA70004" && g.Codes[1] == "0xCAA5001C", "the codes are listed by their count");
            Check(s.Headline == "No failures, but 6 warnings in " + AadLog + ".", "the headline counts the warnings and says where (" + s.Headline + ")");
            Check(s.Verdict == StoryVerdict.Warnings, "repeated unknown codes are warnings, not problems");
            // The lines that Show them opens.
            HashSet<int> rows = g == null ? new HashSet<int>() : ProblemRows.For(st, g, null);
            int expect = 0;
            for (int i = 0; i < st.Count; i++) if (st.Msg[i].Contains("0x")) expect++;
            Check(rows.Count == expect && expect == 415, "the group opens every line with one of its codes (" + rows.Count + " of " + expect + ")");

            // Three codes are three rows, four are one.
            List<string> three = new List<string>();
            AadRows(three, "0xCAA5001C", "Token broker operation failed.", 5, 0, 1);
            AadRows(three, "0xCAA100D8", "", 5, 0, 1);
            AadRows(three, "0xCAA70004", "The server or proxy was not found.", 5, 0, 1);
            s = StoryOf(AadStore(three.ToArray()), null);
            Check(Shown(s) == 3 && s.Problems[0].Id.StartsWith("code|", StringComparison.Ordinal), "three codes stay three rows (" + Shown(s) + ")");
            AadRows(three, "0xC000023C", "", 5, 0, 1);
            s = StoryOf(AadStore(three.ToArray()), null);
            Check(Shown(s) == 1 && s.Problems[0].Members == 4, "four codes of one log are one row (" + Shown(s) + ")");

            // The codes of two logs are not mixed.
            List<string> two = new List<string>();
            AadRows(two, "0xCAA5001C", "Token broker operation failed.", 5, 0, 1);
            AadRows(two, "0xCAA100D8", "", 5, 0, 1);
            for (int k = 0; k < 5; k++) two.Add("Other/Operational|evt|Contoso-Agent|0.10:0" + k + ":00|e|[3] Error: 0xCAA70004 The agent was not found.");
            s = StoryOf(AadStore(two.ToArray()), null);
            Check(Shown(s) == 3, "codes of different logs stay apart (" + Shown(s) + ")");
        }

        static void FormatRanking()
        {
            string app = "App DT \"Contoso VPN 5.1\" ApplicationDeliveryType - ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_5c1d2e3f, Revision - 3, Execution Context - System";
            Store st;
            Story s = AadStory(out st,
                Enf("0.10:09:00", "+++ Starting Install enforcement for " + app, "i"),
                Enf("0.10:09:02", "    Process 6944 created for the command line.", "i"),
                Enf("0.10:12:10", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("0.10:12:11", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("0.10:12:12", "++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [ScopeId_8B1F6A2C/DeploymentType_5c1d2e3f], Revision: 3, User SID: ] ++++++", "e"));
            Check(s.Top != null && s.Top.Kind == "app" && s.Verdict == StoryVerdict.Problems, "a failed install is above the repeated codes (" + StoryDump(s) + ")");
            Check(Shown(s) == 2 && s.Problems[1].Id.StartsWith("group|", StringComparison.Ordinal), "the repeated codes are one row after it (" + Shown(s) + ")");
            Check(s.Headline == "Contoso VPN 5.1 failed to install. Also 6 warnings in " + AadLog + ".", "the headline counts the problem and the warnings apart (" + s.Headline + ")");

            // A code that LogVice knows as an error that matters is a problem, but it still comes after a real one.
            List<string> rows = new List<string>();
            AadRows(rows, "0x80072EE7", "", 40, 0, 2);
            AadRows(rows, "0xCAA5001C", "Token broker operation failed.", 5, 0, 1);
            foreach (string r in new string[] {
                Enf("0.10:09:00", "+++ Starting Install enforcement for " + app, "i"),
                Enf("0.10:09:02", "    Process 6944 created for the command line.", "i"),
                Enf("0.10:12:10", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("0.10:12:11", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("0.10:12:12", "++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [ScopeId_8B1F6A2C/DeploymentType_5c1d2e3f], Revision: 3, User SID: ] ++++++", "e") }) rows.Add(r);
            s = StoryOf(AadStore(rows.ToArray()), null);
            Check(Shown(s) == 3 && s.Problems[0].Kind == "app" && s.Problems[1].Id.StartsWith("code|0x80072EE7", StringComparison.Ordinal) && s.Problems[1].Severity == FactSeverity.Problem && s.Problems[2].Severity == FactSeverity.Warning, "order: install, known repeated error, unknown repeated code (" + string.Join(" > ", Ids(s)) + ")");
            Check(s.Headline.StartsWith("Contoso VPN 5.1 failed to install. 1 other problem.", StringComparison.Ordinal), "the known repeated error is counted as a problem (" + s.Headline + ")");
        }

        static List<string> Ids(Story s)
        {
            List<string> l = new List<string>();
            foreach (Problem p in s.Problems) l.Add(p.Id);
            return l;
        }

        static void FormatTimeColumn()
        {
            if (Fonts.Ui == null) Fonts.Init();
            List<string> day = new List<string>();
            AadRows(day, "0xCAA5001C", "Token broker operation failed.", 5, 0, 0);
            AadRows(day, "0xCAA100D8", "", 5, 0, 0);
            AadRows(day, "0xCAA70004", "The server or proxy was not found.", 5, 0, 0);
            AadRows(day, "0xC000023C", "", 5, 0, 0);
            Story s = StoryOf(AadStore(day.ToArray()), null);
            // All the rows are from one day: the time alone.
            StoryPanel one = PanelFor(s, 1400);
            Check(one.RowTimeText(0).Length == 5 && one.RowTimeText(0)[2] == ':', "rows from one day show the time alone (" + one.RowTimeText(0) + ")");

            // Rows from different days: the date and the time, and the column is as wide as the widest of them.
            Story m = new Story();
            m.Verdict = StoryVerdict.Warnings;
            m.Headline = "Test";
            long t1 = new DateTime(2026, 12, 21, 9, 39, 0).Ticks, t2 = new DateTime(2026, 12, 19, 9, 44, 0).Ticks;
            m.Problems.Add(TestProblem("code|0xCAA5001C", "0xCAA5001C Token broker operation failed \u2014 99 times, 18 Dec 06:52 \u2013 21 Dec 09:39", t1));
            m.Problems.Add(TestProblem("code|0xC000023C", "0xC000023C \u2014 24 times, 18 Dec 09:21 \u2013 19 Dec 09:44", t2));
            m.MultiDay = true;
            foreach (int w in new int[] { 1400, 900, 600 })
            {
                StoryPanel p = PanelFor(m, w);
                string a = p.RowTimeText(0), b = p.RowTimeText(1);
                Check(a == "21 Dec 09:39" && b == "19 Dec 09:44", "rows from different days show the date and the time at " + w + " px (" + a + " / " + b + ")");
                int need = System.Windows.Forms.TextRenderer.MeasureText("21 Dec 09:39", Fonts.Small, new Size(1000, 100), System.Windows.Forms.TextFormatFlags.NoPadding).Width;
                Check(p.TextStart - p.TimeStart >= need, "the text starts after the widest time at " + w + " px (" + (p.TextStart - p.TimeStart) + " px for " + need + " px)");
                Check(p.TimeWidth >= need, "the column is measured from the label (" + p.TimeWidth + " >= " + need + ")");
            }
            StoryPanel oneDay = PanelFor(OneDay(), 1400);
            Check(oneDay.RowTimeText(0) == "09:39" && oneDay.TextStart - oneDay.TimeStart >= Dpi.S(44), "a one-day story keeps the narrow column (" + oneDay.RowTimeText(0) + ")");
        }

        static Story OneDay()
        {
            Story m = new Story();
            m.Verdict = StoryVerdict.Warnings;
            m.Headline = "Test";
            m.Problems.Add(TestProblem("code|0xCAA5001C", "0xCAA5001C Token broker operation failed \u2014 99 times", new DateTime(2026, 12, 21, 9, 39, 0).Ticks));
            m.Problems.Add(TestProblem("code|0xC000023C", "0xC000023C \u2014 24 times", new DateTime(2026, 12, 21, 8, 44, 0).Ticks));
            return m;
        }

        static Problem TestProblem(string id, string sentence, long time)
        {
            Problem p = new Problem();
            p.Id = id; p.Kind = "cluster"; p.Severity = FactSeverity.Warning; p.Status = ProblemStatus.Warning;
            p.Title = sentence; p.Sentence = sentence; p.First = time; p.Last = time; p.Attempts = 3;
            p.HasCode = true; p.CodeText = id.Substring(5);
            return p;
        }

        static StoryPanel PanelFor(Story s, int width)
        {
            StoryPanel p = new StoryPanel();
            p.Width = width;
            p.MaxHeight = 4000;
            p.SetStory(s, false);
            p.SetCollapsed(false);
            return p;
        }

        static void FormatMoreCount()
        {
            Story s = new Story();
            s.Verdict = StoryVerdict.Warnings;
            s.Headline = "Test";
            for (int k = 0; k < 10; k++) s.Problems.Add(TestProblem("code|0xCAA5" + k.ToString("0000", CultureInfo.InvariantCulture), "0xCAA5" + k.ToString("0000", CultureInfo.InvariantCulture) + " Token broker operation failed \u2014 9 times", new DateTime(2026, 12, 21, 9, 10 + k, 0).Ticks));
            // Facts that are not rows must not be added to the rows that did not fit.
            s.More = 5;
            StoryPanel p = new StoryPanel();
            p.Width = 900;
            p.MaxHeight = Dpi.S(300);
            p.SetStory(s, false);
            p.SetCollapsed(false);
            Check(p.VisibleCount > 0 && p.VisibleCount < 10 && p.HiddenCount == 10 - p.VisibleCount, "the hidden count is the rows that are not shown (" + p.VisibleCount + " shown, " + p.HiddenCount + " hidden of 10)");
            Check(p.MoreText == "and " + p.HiddenCount + " more problems and warnings", "the line says the same number (" + p.MoreText + ")");
            p.MaxHeight = 4000;
            p.Relayout();
            Check(p.VisibleCount == 10 && p.HiddenCount == 0, "all the rows are shown when there is room (" + p.VisibleCount + "/" + p.HiddenCount + ")");
        }

        static void FormatExplain()
        {
            Store st;
            Story s = AadStory(out st);
            int a = -1, b = -1, c = -1;
            for (int i = 0; i < st.Count; i++)
            {
                if (a < 0 && st.Msg[i].Contains("0xCAA20003")) a = i;
                if (b < 0 && st.Msg[i].Contains("0xC000023C")) b = i;
                if (c < 0 && st.Msg[i].Contains("0x8AA5015A")) c = i;
            }
            Explanation x = Explainer.For(st, a, s, null, null);
            Check(x.Codes.Count == 1 && x.Codes[0] == "0xCAA20003 (not in LogVice's tables)", "Explain names the code once (" + string.Join(";", x.Codes.ToArray()) + ")");
            Check(x.Means.Contains("The log says: Authorization grant failed for this assertion."), "Explain uses the words of the line (" + string.Join(" | ", x.Means.ToArray()) + ")");
            Check(x.Check.Count == 0, "no check for a code that LogVice does not know");
            Check(x.ProblemLine.StartsWith("This line is part of: 0xCAA20003 Authorization grant failed for this assertion \u2014 20 times", StringComparison.Ordinal), "the line is part of its own code, not of an anonymous group (" + x.ProblemLine + ")");
            string all = x.ToText();
            Check(all.IndexOf("unknown code", StringComparison.Ordinal) < 0 && all.IndexOf("does not know", StringComparison.Ordinal) < 0 && all.IndexOf("Search it with Lookup", StringComparison.Ordinal) < 0, "Explain has no 'unknown code' text (" + all.Replace("\r\n", " / ") + ")");
            Explanation y = Explainer.For(st, c, s, null, null);
            string w = "";
            foreach (string m in y.Means) if (m.StartsWith("The log says:", StringComparison.Ordinal)) w = m;
            Check(w.Length > 0 && w.Length < 200 && w.Contains("A user parameter probably because the resource tenant changed"), "a long description is cut (" + w + ")");
            Explanation z = Explainer.For(st, b, s, null, null);
            Check(z.Codes.Count == 1 && z.Codes[0] == "0xC000023C (not in LogVice's tables)" && z.Means.Count == 1 && z.Means[0].StartsWith("LogVice has no text for event 1098", StringComparison.Ordinal) && z.Check.Count == 0 && z.CodeValues.Count == 1, "a code with no words is named once, and Look up is the way on (" + string.Join(";", z.Codes.ToArray()) + " / " + string.Join(";", z.Means.ToArray()) + " / " + z.Check.Count + " / " + z.CodeValues.Count + ")");
        }
    }
}
