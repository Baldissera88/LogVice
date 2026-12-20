namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // The one window of 4.0: which parts show, how narrow it is, what the pill says, the filter model, F6 and the settings move.
    static partial class Program
    {
        static void LayoutTests()
        {
            LayoutViewMode();
            LayoutNarrow();
            LayoutPill();
            LayoutFilterModel();
            LayoutFilterTabs();
            LayoutPanes();
            LayoutTabLabels();
            LayoutMigration();
            LayoutSources();
        }

        static void LayoutViewMode()
        {
            // policy, saved choice, --layout, in a screenshot -> diagnosis, fixed
            object[][] table =
            {
                new object[] { null, null, null, false, true, false },
                new object[] { null, "1", null, false, true, false },
                new object[] { null, "0", null, false, false, false },
                new object[] { null, "0", "new", false, true, true },
                new object[] { null, "1", "classic", false, false, true },
                new object[] { "classic", "1", "new", false, false, true },
                new object[] { "new", "0", "classic", false, true, true },
                new object[] { "classic", "1", "new", true, true, true },
                new object[] { "answer", "0", null, false, true, true },
                new object[] { "lines", "1", null, false, false, true },
                new object[] { "junk", "0", null, false, false, false },
                new object[] { "  NEW ", null, null, false, true, true },
                new object[] { null, " 0 ", null, false, false, false }
            };
            bool ok = true;
            string bad = "";
            for (int i = 0; i < table.Length; i++)
            {
                object[] r = table[i];
                ViewMode m = ViewMode.Resolve((string)r[0], (string)r[1], (string)r[2], (bool)r[3]);
                if (m.Diagnosis != (bool)r[4] || m.Fixed != (bool)r[5]) { ok = false; bad += " " + i; }
            }
            Check(ok, "the view mode: policy, then --layout, then the saved choice (rows" + (bad.Length == 0 ? " all ok" : bad) + ")");
            FakeReg reg = new FakeReg();
            string key = UpdateGate.PolicyKey + "|" + ViewMode.PolicyValue;
            Check(ViewMode.FromPolicy(reg) == null && ViewMode.FromPolicy(null) == null, "no policy is no choice");
            reg.Values[key] = "Classic";
            Check(ViewMode.FromPolicy(reg) == "lines", "the policy Classic means lines only");
            reg.Values[key] = " NEW";
            Check(ViewMode.FromPolicy(reg) == "answer", "the policy New means the diagnosis is always on");
            reg.Values[key] = "x";
            Check(ViewMode.FromPolicy(reg) == null, "a policy value that is not known is not set");
        }

        static void LayoutNarrow()
        {
            float[] scales = { 1f, 1.25f, 1.5f, 2f };
            int[] limit = { 1100, 1375, 1650, 2200 };
            bool ok = true;
            for (int i = 0; i < scales.Length; i++)
                if (!Narrow.Is(limit[i] - 1, scales[i]) || Narrow.Is(limit[i], scales[i])) ok = false;
            Check(ok, "narrow is under 1100 px at 100 %, and follows the scale at 125, 150 and 200 %");
            Check(Narrow.Is(1000, 0f) && !Narrow.Is(1200, -1f), "a scale that is not set counts as 100 %");
            Check(Narrow.Tiny(759, 1f) && !Narrow.Tiny(760, 1f) && Narrow.Tiny(949, 1.25f) && !Narrow.Tiny(950, 1.25f), "tiny is under 760 px at 100 %");
            Check(Narrow.ProblemsWidth(0, 1600, 1f) == 300, "the problem list is 300 px by default");
            Check(Narrow.ProblemsWidth(100, 1600, 1f) == 240 && Narrow.ProblemsWidth(900, 1600, 1f) == 420, "the problem list is dragged between 240 and 420 px");
            Check(Narrow.ProblemsWidth(420, 800, 1f) == 320 && Narrow.ProblemsWidth(420, 500, 1f) == 240, "it never takes more than 40 % of the width, nor less than 240 px");
            Check(Narrow.ProblemsWidth(0, 2000, 2f) == 600, "the list scales with the window");
            Check(CardRules.MaxHeight(800) == 320 && CardRules.MaxHeight(0) == 0, "the card takes at most 40 % of the height");
            Check(CardRules.Folded("1", true) && !CardRules.Folded("0", false) && CardRules.Folded(null, false) && !CardRules.Folded(null, true) && CardRules.Folded("", false), "the card is folded as the person left it, else only when nothing is wrong");
        }

        static void LayoutPill()
        {
            string[] none = new string[0];
            Check(LogsPill.For(false, "X", none, "PC", null, null, 0, 0) == "No logs open", "the pill says that no logs are open");
            string[] one = { @"C:\Logs\AppEnforce.log" };
            Check(LogsPill.For(false, "X", one, "CONTOSO-LT0417", null, null, 0, 0) == "AppEnforce.log \u00B7 CONTOSO-LT0417", "one log: its name and the computer");
            Check(LogsPill.For(false, "X", one, "", null, null, 0, 0) == "AppEnforce.log \u00B7 This PC", "no computer name says This PC");
            string[] nine = new string[9];
            for (int i = 0; i < 9; i++) nine[i] = @"C:\Logs\f" + i + ".log";
            Check(LogsPill.For(false, "X", nine, "CONTOSO-LT0417", null, null, 0, 0) == "9 logs \u00B7 CONTOSO-LT0417", "several logs: how many and the computer");
            Check(LogsPill.For(true, "CONTOSO-LT0417", nine, "ignored", null, null, 0, 0) == "9 logs \u00B7 CONTOSO-LT0417", "the demo logs show the made-up computer");
            Check(LogsPill.For(false, "X", nine, "PC", null, null, 3, 9) == "Reading 3 of 9 logs\u2026", "reading: how far");
            Check(LogsPill.For(false, "X", one, "PC", null, null, 0, 1) == "Reading 0 of 1 log\u2026", "reading one log is singular");
            Check(LogsPill.For(false, "X", nine, "PC", "A.log", "B.log", 0, 0) == "Comparing A.log with B.log", "comparing: both names");
            Check(LogsPill.For(false, "X", new string[] { "evt:Application" }, "PC", null, null, 0, 0) == "Application \u00B7 PC", "an event log shows its channel");
            Check(LogsPill.Clickable(one, 0) && LogsPill.Clickable(none, 2) && !LogsPill.Clickable(none, 0) && !LogsPill.Clickable(null, 0), "the pill can be clicked when logs are open or being read");
            Check(LogsPill.NameOf(@"C:\a\b.log") == "b.log" && LogsPill.NameOf("/var/x/c.log") == "c.log" && LogsPill.DirOf(@"C:\a\b.log") == @"C:\a" && LogsPill.DirOf("b.log") == "", "the name and the folder of a path");
        }

        static void LayoutFilterModel()
        {
            FilterState f = new FilterState();
            Check(!f.Any && f.Chips(false).Count == 0 && f.Tab == FilterState.TabAll && f.Thread == -1, "a new filter has no chips and shows All");
            f.Text = "install failed";
            f.Component = "AppEnforce";
            f.Thread = 5096;
            f.Types = 6;
            f.From = new DateTime(2026, 3, 1, 9, 0, 0).Ticks;
            f.To = new DateTime(2026, 3, 1, 10, 30, 0).Ticks;
            f.Bookmarks = true;
            f.Highlight = "Errors in red";
            List<FilterChip> chips = f.Chips(false);
            ChipKind[] want = { ChipKind.Text, ChipKind.Component, ChipKind.Thread, ChipKind.Level, ChipKind.From, ChipKind.To, ChipKind.Bookmarks, ChipKind.Highlight };
            bool order = chips.Count == want.Length;
            for (int i = 0; order && i < want.Length; i++) if (chips[i].Kind != want[i]) order = false;
            Check(f.Any && order, "every filter that is on has a chip, in a fixed order (" + chips.Count + ")");
            Check(chips[0].Text == "contains: install failed" && chips[1].Text == "comp: AppEnforce" && chips[2].Text == "thread 5096" && chips[3].Text == "errors + warnings" && chips[6].Text == "bookmarked rows" && chips[7].Text == "highlight: Errors in red", "the chips say what they filter");
            f.Exclude = true;
            Check(f.Chips(false)[0].Kind == ChipKind.Exclude && f.Chips(false)[0].Text == "not: install failed", "an exclude filter says not");
            f.Highlight = "*";
            Check(f.Chips(false)[7].Text == "highlighted rows", "any highlight says highlighted rows");
            f.Text = new string('x', 80);
            Check(f.Chips(false)[0].Text.Length < 40 && f.Chips(false)[0].Text.EndsWith("\u2026", StringComparison.Ordinal), "a long text is shortened in its chip");
            f.Text = "install failed";

            // each chip takes its own filter away
            foreach (ChipKind k in want)
            {
                FilterState g = new FilterState();
                g.Text = "t"; g.Component = "c"; g.Thread = 1; g.Types = 4; g.From = 5; g.To = 9; g.Bookmarks = true; g.Highlight = "h";
                int before = g.Chips(false).Count;
                g.Remove(k);
                List<FilterChip> after = g.Chips(false);
                bool gone = after.Count == before - 1;
                foreach (FilterChip c in after) if (c.Kind == k) gone = false;
                Check(gone, "removing the chip " + k + " takes away that filter and no other");
            }

            f.Regex = true;
            SessionFilter s = f.ToSession();
            FilterState back = new FilterState();
            back.FromSession(s, false);
            Check(back.Text == f.Text && back.Regex && back.Exclude && back.Component == "AppEnforce" && back.Thread == 5096 && back.Types == 6 && back.From == f.From && back.To == f.To && back.Highlight == "*", "a filter survives a session round trip");
            Check(s.Thread == "5096" && s.Severities == 6, "the session keeps the thread as text and the levels as bits");
            FilterState err = new FilterState();
            err.FromSession(new SessionFilter(), true);
            Check(err.Types == 4, "a session saved with errors only shows errors");
            FilterState empty = new FilterState();
            empty.FromSession(null, false);
            Check(!empty.Any && empty.Types == 7, "no saved filter is no filter");
            SessionFilter odd = new SessionFilter();
            odd.Severities = 0;
            odd.Thread = "0x1F4";
            FilterState o = new FilterState();
            o.FromSession(odd, false);
            Check(o.Types == 7 && o.Thread == 500, "no level bit means all levels, and a hex thread is read");
            Check(FilterState.ParseThread("12") == 12 && FilterState.ParseThread("0x10") == 16 && FilterState.ParseThread("zz") == -1 && FilterState.ParseThread("") == -1 && FilterState.ParseThread(null) == -1 && FilterState.ParseThread("-3") == -1, "a thread is read as decimal or 0x hex");

            f.Tab = FilterState.TabErrors;
            f.Find = "needle";
            f.Clear();
            Check(!f.Any && f.Chips(false).Count == 0 && f.Types == 7 && f.Thread == -1 && f.Component == null && f.From == long.MinValue && f.To == long.MaxValue && !f.Exclude && !f.Regex, "Clear all takes every chip away");
            Check(f.Tab == FilterState.TabErrors && f.Find == "needle", "Clear all keeps the tab and the search text");
            Check(FilterState.LevelText(7) == "errors + warnings + information" && FilterState.LevelText(4) == "errors" && FilterState.LevelText(0) == "nothing", "the level chip text");
        }

        static void LayoutFilterTabs()
        {
            FilterState f = new FilterState();
            HashSet<int> rows = new HashSet<int>();
            rows.Add(3); rows.Add(7);
            f.ProblemRows = rows;
            f.Types = 2;
            Check(f.EffectiveTypes(FilterState.TabErrors) == 4 && f.EffectiveTypes(FilterState.TabAll) == 2 && f.EffectiveTypes(FilterState.TabProblem) == 2, "the Errors tab shows errors whatever the level chip says");
            Check(f.EffectiveRows(FilterState.TabProblem) == rows && f.EffectiveRows(FilterState.TabAll) == null && f.EffectiveRows(FilterState.TabErrors) == null, "only This problem is limited to the rows of the problem");
            f.Tab = FilterState.TabErrors;
            Check(f.EffectiveTypes() == 4 && f.EffectiveRows() == null, "the tab of the filter decides when none is given");
            f.Tab = FilterState.TabProblem;
            Check(f.EffectiveRows() == rows, "This problem takes the problem rows");
            f.ProblemRows = null;
            Check(f.EffectiveRows(FilterState.TabProblem) == null, "no rows yet means no limit");
            f.Types = 4;
            Check(f.Chips(false).Count == 1 && f.Chips(false)[0].Kind == ChipKind.Level, "the level chip stays while the Errors tab is on");
        }

        static bool PaneIn(Pane p, params Pane[] there)
        {
            return Array.IndexOf(there, p) >= 0;
        }

        static void LayoutPanes()
        {
            Pane[] order = { Pane.TopBar, Pane.Card, Pane.Problems, Pane.Tabs, Pane.Lines, Pane.Explanation };
            Check(PaneOrder.All.Length == 6 && Array.IndexOf(PaneOrder.All, Pane.TopBar) == 0, "F6 has six panes, the top bar first");
            Pane at = Pane.TopBar;
            bool fwd = true;
            for (int i = 1; i < order.Length; i++) { at = PaneOrder.Next(at, 1, null); if (at != order[i]) fwd = false; }
            Check(fwd && PaneOrder.Next(at, 1, null) == Pane.TopBar, "F6 goes top bar, card, problems, tabs, lines, explanation, and wraps");
            Check(PaneOrder.Next(Pane.TopBar, -1, null) == Pane.Explanation && PaneOrder.Next(Pane.Lines, -1, null) == Pane.Tabs, "Shift+F6 goes the other way and wraps");
            Func<Pane, bool> noCard = delegate (Pane p) { return p != Pane.Card && p != Pane.Problems; };
            Check(PaneOrder.Next(Pane.TopBar, 1, noCard) == Pane.Tabs && PaneOrder.Next(Pane.Tabs, -1, noCard) == Pane.TopBar, "a pane that is not shown is skipped");
            Func<Pane, bool> onlyLines = delegate (Pane p) { return p == Pane.Lines || p == Pane.TopBar; };
            Check(PaneOrder.Next(Pane.Lines, 1, onlyLines) == Pane.TopBar && PaneOrder.Next(Pane.TopBar, 1, onlyLines) == Pane.Lines, "with the lines alone F6 goes between the top bar and the lines");
            Func<Pane, bool> nothing = delegate (Pane p) { return false; };
            Check(PaneOrder.Next(Pane.Tabs, 1, nothing) == Pane.Tabs, "with nothing else to go to the pane stays");
        }

        static void LayoutTabLabels()
        {
            string[] a = TabText.Labels(true, true, 14, 3, 1204);
            Check(a.Length == 3 && a[0] == "This problem 14" && a[1] == "Errors 3" && a[2] == "All 1,204", "the tabs with a problem");
            string[] b = TabText.Labels(true, false, 0, 3, 10);
            Check(b.Length == 2 && b[0] == "Errors 3" && b[1] == "All 10", "no problem, no first tab");
            string[] c = TabText.Labels(false, true, 5, 1, 2);
            Check(c.Length == 2 && c[0].StartsWith("Errors", StringComparison.Ordinal), "the lines alone have no problem tab");
            Check(TabText.TabAt(0, true) == 0 && TabText.TabAt(0, false) == 1 && TabText.TabAt(1, false) == 2, "a place of the strip maps to its tab");
        }

        static void LayoutMigration()
        {
            MemorySettingStore m = new MemorySettingStore();
            m.Set("Layout", "new");
            m.Set("SidebarFolded", "1");
            m.Set("StoryFolded", "1");
            m.Set("StoryOn", "0");
            m.Set("Theme", "dark");
            Settings.Migrate400(m);
            Check(m.Get("Layout") == null && m.Get("SidebarFolded") == null, "the layout choice and the sidebar fold are gone");
            Check(m.Get("DiagFolded") == "1" && m.Get("StoryFolded") == null, "the fold of the story card is the fold of the diagnosis card");
            Check(m.Get("StoryOn") == "0" && m.Get("Theme") == "dark", "what stays is kept");
            Check(m.Get("Migrated400") == "1", "the move is marked as done");
            m.Set("Layout", "classic");
            m.Set("DiagFolded", "0");
            m.Set("StoryFolded", "1");
            Settings.Migrate400(m);
            Check(m.Get("Layout") == "classic" && m.Get("DiagFolded") == "0" && m.Get("StoryFolded") == "1", "it runs once");
            MemorySettingStore fresh = new MemorySettingStore();
            Settings.Migrate400(fresh);
            Check(fresh.Get("DiagFolded") == null && fresh.Get("Migrated400") == "1", "a new install has nothing to move");
            MemorySettingStore keep = new MemorySettingStore();
            keep.Set("StoryFolded", "1");
            keep.Set("DiagFolded", "0");
            Settings.Migrate400(keep);
            Check(keep.Get("DiagFolded") == "0", "a fold that is already set is not overwritten");
        }

        // The source of the new window, with comments and string literals taken out.
        static string CodeOnly(string src)
        {
            StringBuilder b = new StringBuilder();
            int i = 0, n = src.Length;
            while (i < n)
            {
                char c = src[i];
                if (c == '/' && i + 1 < n && src[i + 1] == '/') { while (i < n && src[i] != '\n') i++; continue; }
                if (c == '/' && i + 1 < n && src[i + 1] == '*') { i += 2; while (i + 1 < n && !(src[i] == '*' && src[i + 1] == '/')) i++; i += 2; continue; }
                if (c == '@' && i + 1 < n && src[i + 1] == '"')
                {
                    i += 2;
                    while (i < n) { if (src[i] == '"') { if (i + 1 < n && src[i + 1] == '"') { i += 2; continue; } break; } i++; }
                    i++;
                    b.Append("\"\"");
                    continue;
                }
                if (c == '"')
                {
                    i++;
                    while (i < n && src[i] != '"') { if (src[i] == '\\') i++; i++; }
                    i++;
                    b.Append("\"\"");
                    continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (i < n && src[i] != '\'') { if (src[i] == '\\') i++; i++; }
                    i++;
                    b.Append("' '");
                    continue;
                }
                b.Append(c);
                i++;
            }
            return b.ToString();
        }

        static string[] AllSource()
        {
            return Directory.GetFiles("src", "*.cs");
        }

        static void LayoutSources()
        {
            string all = "";
            foreach (string p in AllSource()) all += File.ReadAllText(p) + "\n";
            string[] gone = { "ShellSidebar", "ShellTopBar", "HeaderBar", "ChipRow", "IShellPage", "newLayout", "ShellHost", "HeaderFold" };
            string left = "";
            foreach (string g in gone) if (Regex.IsMatch(all, @"\b" + g + @"\b")) left += " " + g;
            Check(left.Length == 0, "the old chrome is gone from the source" + (left.Length > 0 ? " (still there:" + left + ")" : ""));
            foreach (string f in new string[] { "Ui.Header.cs", "Ui.Shell.cs", "Ui.ShellHost.cs", "Ui.ShellContract.cs", "ShellModel.cs", "Ui.V3Home.cs", "Ui.Story.cs" })
                if (File.Exists(Path.Combine("src", f))) { Check(false, "the old file " + f + " is deleted"); }
            string build = File.ReadAllText("build.sh") + File.ReadAllText("build.ps1");
            Check(!build.Contains("Ui.Header.cs") && !build.Contains("Ui.ShellHost.cs") && !build.Contains("ShellModel.cs") && build.Contains("LayoutModel.cs") && build.Contains("FilterState.cs") && build.Contains("Ui.TopBar.cs"), "the build lists name the new files and not the old ones");

            // painted controls of the new window have an accessible name or role
            string[] painted = { "Ui.TopBar.cs", "Ui.ProblemList.cs", "Ui.DiagnosisCard.cs", "Ui.LinesPane.cs", "Ui.LineDetail.cs" };
            string noName = "";
            foreach (string f in painted)
            {
                string text = File.ReadAllText(Path.Combine("src", f));
                MatchCollection ms = Regex.Matches(text, @"class\s+(\w+)\s*:\s*(FluentControl|FlatControl)\b");
                for (int k = 0; k < ms.Count; k++)
                {
                    int a = ms[k].Index;
                    int b = k + 1 < ms.Count ? ms[k + 1].Index : text.Length;
                    string body = text.Substring(a, b - a);
                    if (!body.Contains("AccessibleName") && !body.Contains("PaintedAccessible") && !body.Contains("CreateAccessibilityInstance")) noName += " " + ms[k].Groups[1].Value;
                }
            }
            Check(noName.Length == 0, "every painted control of the window has an accessible name" + (noName.Length > 0 ? " (missing:" + noName + ")" : ""));

            // C# 5 only
            string newer = "";
            string[] mine = { "LayoutModel.cs", "FilterState.cs", "Ui.Accessible.cs", "Ui.TopBar.cs", "Ui.ProblemList.cs", "Ui.DiagnosisCard.cs", "Ui.LinesPane.cs", "Ui.LineDetail.cs", "Ui.Diagnosis.cs", "Ui.MainForm.cs", "Ui.Findings.cs" };
            foreach (string f in mine)
            {
                string code = CodeOnly(File.ReadAllText(Path.Combine("src", f)));
                if (code.Contains("$\"") || code.Contains("$@\"")) newer += " " + f + ":interpolation";
                if (Regex.IsMatch(code, @"\w\?\.\w") || Regex.IsMatch(code, @"\w\?\[")) newer += " " + f + ":?.";
                if (Regex.IsMatch(code, @"\bnameof\s*\(")) newer += " " + f + ":nameof";
                if (Regex.IsMatch(code, @"(?m)^\s*(public|private|internal|protected|static|override)[^;{=]*\)\s*=>")) newer += " " + f + ":=> method";
                if (Regex.IsMatch(code, @"(?m)^\s*(public|private|internal|protected|static|override)[^;{=(]*\s=>")) newer += " " + f + ":=> property";
                if (Regex.IsMatch(code, @"\bout\s+var\b")) newer += " " + f + ":out var";
                if (Regex.IsMatch(code, @"\bis\s+\w+\s+\w+\s*\)")) newer += " " + f + ":is pattern";
                if (Regex.IsMatch(code, @"\{\s*get;\s*\}\s*=")) newer += " " + f + ":property initializer";
                if (Regex.IsMatch(code, @"\bawait\b|\basync\b")) newer += " " + f + ":async";
                if (Regex.IsMatch(code, @"\b\w+\s*\?\?=")) newer += " " + f + ":??=";
                if (Regex.IsMatch(code, @"[=(,]\s*default\s*[,;)]")) newer += " " + f + ":default literal";
                if (Regex.IsMatch(code, @"\bstring\s+\w+\s*\{\s*get;\s*(private\s+)?set;\s*\}\s*=")) newer += " " + f + ":initializer";
            }
            Check(newer.Length == 0, "the new files use C# 5 only" + (newer.Length > 0 ? " (" + newer.Trim() + ")" : ""));

            // Words that must not be in the program, the tests or the docs. They are put together from pieces, so that this file
            // does not hold them either, and the file checks itself.
            string[] banned = { "A" + "I", "A\\.I\\.", "L" + "LM", "G" + "PT", "Chat" + "G" + "PT", "Open" + "A" + "I", "Anthro" + "pic", "Cla" + "ude", "Co" + "pilot", "chat" + "bot",
                "artificial " + "intelligence", "language " + "model", "machine " + "learning" };
            Regex banWords = new Regex(@"\b(" + string.Join("|", banned) + @")\b", RegexOptions.IgnoreCase);
            string hits = "";
            List<string> files = new List<string>();
            foreach (string p in AllSource()) files.Add(p);
            foreach (string p in Directory.GetFiles("tests", "*.cs")) files.Add(p);
            foreach (string p in new string[] { "README.md", "CHANGELOG.md", "ROADMAP.md", Path.Combine("docs", "GUIDE.md") }) if (File.Exists(p)) files.Add(p);
            foreach (string p in files)
            {
                string text = File.ReadAllText(p);
                MatchCollection ms = banWords.Matches(text);
                foreach (Match m in ms)
                {
                    // The two-letter word counts only in capitals; the rest ignore case.
                    if (m.Value.Length == 2 && m.Value != banned[0]) continue;
                    hits += " " + Path.GetFileName(p) + ":" + m.Value;
                    break;
                }
            }
            Check(hits.Length == 0, "nothing in the program, tests or docs uses the banned words" + (hits.Length > 0 ? " (" + hits.Trim() + ")" : ""));
            string licHits = "";
            string licence = @"\b" + "M" + "IT" + @"\b";
            foreach (string p in files) if (Regex.IsMatch(File.ReadAllText(p), licence)) licHits += " " + Path.GetFileName(p);
            Check(licHits.Length == 0, "the licence name is not written anywhere" + (licHits.Length > 0 ? " (" + licHits.Trim() + ")" : ""));
        }
    }
}
