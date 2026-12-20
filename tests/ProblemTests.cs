namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;

    // The problem model and the stand-in that makes problems from facts.
    static partial class Program
    {
        static void ProblemTests()
        {
            ProblemFromEngine();
            ProblemTextEscapes();
            ProblemRowsTiny();
        }

        static void ProblemFromEngine()
        {
            string app = "App DT \"Contoso VPN 5.1\" ApplicationDeliveryType - ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_5c1d2e3f, Revision - 3, Execution Context - System";
            Store st = StoryStore(
                Enf("10:09:00", "+++ Starting Install enforcement for " + app, "i"),
                Enf("10:09:02", "    Process 6944 created for the command line.", "i"),
                Enf("10:12:10", "    Process 6944 terminated with exitcode: 1603", "i"),
                Enf("10:12:11", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("10:12:12", "++++++ App enforcement completed (190 seconds) for App DT \"Contoso VPN 5.1\" [ScopeId_8B1F6A2C/DeploymentType_5c1d2e3f], Revision: 3, User SID: ] ++++++", "e"));
            Story s = StoryOf(st, null);
            StoryFact f = StoryFind(s, "app", "Contoso VPN 5.1");
            Problem p = s.Top;
            Check(f != null && p != null, "the engine makes a top problem from the failed app (" + StoryDump(s) + ")");
            if (f == null || p == null) return;
            Check(p.Fact == f && p.Sentence == "Contoso VPN 5.1 failed to install." && p.Kind == "app" && p.Severity == FactSeverity.Problem, "the problem carries the fact, its sentence, kind and severity");
            Check(p.Status == ProblemStatus.Failed, "a failed app is Failed (" + p.Status + ")");
            Check(p.Id.StartsWith("app|", StringComparison.Ordinal) && s.Find(p.Id) == p && s.Find("nope") == null, "the id is stable and Find returns the problem");
            Check(p.KeyEntry == f.Entry && p.Evidence.Contains(f.Entry), "the evidence holds the fact's entry, which is also the key entry");
            Check(s.Problems.Count == s.Facts.Count && s.Good == null, "one problem for the one failed app");

            Story none = StoryOf(StoryStore(Enf("10:00:00", "Nothing to see", "i")), null);
            Check(none.Top == null && none.Problems.Count == 0, "no facts, no top problem");

            Story mixed = new Story();
            StoryFact a = new StoryFact(); a.Severity = FactSeverity.Warning; a.Kind = "gap"; a.Text = "No entries between 10:00 and 10:30."; mixed.Facts.Add(a);
            StoryFact b = new StoryFact(); b.Severity = FactSeverity.Good; b.Kind = "good"; b.Text = "12 apps installed."; mixed.Facts.Add(b);
            StoryFact c = new StoryFact(); c.Severity = FactSeverity.Good; c.Kind = "good"; c.Text = "2 Windows updates installed."; mixed.Facts.Add(c);
            StoryFact d = new StoryFact(); d.Severity = FactSeverity.Info; d.Kind = "first"; d.Text = "The first error is at 10:01."; mixed.Facts.Add(d);
            ProblemBuilder.FromStory(mixed);
            Check(mixed.Problems.Count == 2 && mixed.Problems[0].Status == ProblemStatus.Warning && mixed.Problems[1].Status == ProblemStatus.Note, "warnings and notes map to their statuses");
            Check(mixed.Good != null && mixed.Good.Status == ProblemStatus.Good && mixed.Good.Title.Contains("12 apps installed") && mixed.Good.Title.Contains("2 Windows updates installed"), "good facts merge into one row (" + (mixed.Good == null ? "null" : mixed.Good.Title) + ")");
            Check(mixed.Find("good") == mixed.Good, "Find reaches the good row");
        }

        static void ProblemTextEscapes()
        {
            Problem p = new Problem();
            p.Id = "app|install|x";
            p.Title = "A <b>&";
            p.Sentence = "Contoso <Tool> \"4.2\" failed & stopped.";
            p.Meta = "1 attempt";
            p.Checks.Add("Open <the> log");
            p.Cause = new Cause();
            p.Cause.Text = "Rule <1920> & more";
            p.Cause.LogText = "x < y";
            p.Command = "msiexec /i \"a.msi\"";
            Story s = new Story();
            string h = ProblemText.Html(p, s);
            Check(!h.Contains("<Tool>") && h.Contains("&lt;Tool&gt;") && h.Contains("&amp; stopped") && h.Contains("&quot;4.2&quot;"), "ProblemText.Html escapes the sentence (" + h + ")");
            Check(!h.Contains("<the>") && !h.Contains("<1920>") && h.Contains("x &lt; y"), "ProblemText.Html escapes checks, cause and line");
            string t = ProblemText.Ticket(p, s);
            Check(t.Contains("Contoso <Tool> \"4.2\" failed & stopped.") && t.Contains("Check: Open <the> log") && t.Contains("Cause: Rule <1920> & more"), "ProblemText.Ticket is plain text (" + t + ")");
            p.Cause.Certain = false;
            Check(ProblemText.Ticket(p, s).Contains("Where it failed: "), "an uncertain cause says where it failed");
            Check(ProblemText.Ticket(null, s) == "" && ProblemText.Html(null, s) == "", "no problem, no text");
        }

        static void ProblemRowsTiny()
        {
            Store st = StoryStore(
                "A.log|cm|X|10:00:00|i|alpha",
                "B.log|cm|X|10:00:01|i|beta error 0x80070005",
                "A.log|cm|X|10:00:02|i|gamma",
                "B.log|cm|X|10:00:03|i|delta",
                "A.log|cm|X|10:00:04|i|epsilon 0x80070005 again");
            Problem p = new Problem();
            p.Id = "step|one";
            p.Evidence.Add(4);
            ProblemRange r = new ProblemRange();
            r.Src = 1; r.FromRank = 0; r.ToRank = 3;
            p.Ranges.Add(r);
            HashSet<int> rows = ProblemRows.For(st, p, null);
            bool ok = rows.Count == 3 && rows.Contains(1) && rows.Contains(3) && rows.Contains(4);
            Check(ok, "a range of one log plus the evidence (" + string.Join(",", new List<int>(rows).ConvertAll<string>(delegate (int i) { return i.ToString(); }).ToArray()) + ")");
            p.Ranges[0].Src = -1;
            Check(ProblemRows.For(st, p, null).Count == 5, "a range of any log takes every log");

            Problem c = new Problem();
            c.Id = "code|0x80070005";
            c.CodeText = "0x80070005";
            HashSet<int> cr = ProblemRows.For(st, c, null);
            Check(cr.Count == 2 && cr.Contains(1) && cr.Contains(4), "a code problem takes every row with the code");
            Check(ProblemRows.For(st, c, delegate { return true; }) == null, "cancelling returns null");
        }
    }
}
