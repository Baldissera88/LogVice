namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The window's side of the diagnosis: the engine and the related-logs stage, the card, the list of problems, the tabs,
    // the filters as one model, and the methods the search and the menus call to change what the lines show.
    public sealed partial class MainForm
    {
        public const int TabProblem = 0, TabErrors = 1, TabAll = 2;

        // Every filter of the lines.
        readonly FilterState fs = new FilterState();
        ViewMode viewMode = new ViewMode();
        DiagnosisCard card;
        ProblemList plist;
        ProblemSelector psel;
        Panel probCol, logsHost;
        Splitter probSplit;
        LinesPane lines;
        Story story = Story.None;
        Problem selProblem;
        string selProblemId;
        int storyGen, relatedGen, rowsGen;
        bool storyBusy, storyWaitFindings, storyShownCounted, relatedOnce, narrowNow;
        readonly Timer storyTimer = new Timer();
        int[] tabCount = new int[3];
        volatile int countGen;

        // Logs are open and read.
        bool LogsOpen
        {
            get { return st.Sources.Count > 0 && !loading; }
        }

        // The setting "Show problems and the diagnosis", unless a policy or --layout decides.
        bool DiagnosisOn
        {
            get { return viewMode.Diagnosis; }
        }

        static bool StoryOn
        {
            get { return Settings.GetBool("StoryOn", true); }
        }

        void ResolveViewMode()
        {
            string policy = null;
            try { policy = ViewMode.FromPolicy(new LiveRegistry()); }
            catch (Exception) { }
            viewMode = ViewMode.Resolve(policy, Settings.Get("StoryOn"), Program.Options.Layout, Program.Options.Shot != null);
        }

        // The related logs: the setting, and the policy DisableRelatedLogs.
        static bool RelatedSetting
        {
            get { return Settings.GetBool("RelatedLogs", true); }
        }

        static bool RelatedPolicyOff
        {
            get
            {
                return ReadingPolicy.RelatedLogsDisabled(new LiveRegistry());
            }
        }

        // The stage after the engine, on a background thread: it looks for the installer logs the problems point at and
        // returns a story with the causes filled in. Returns the story it was given when there is nothing to add.
        // Null when it was cancelled: the old story stays. force: the person asked for it with the button, whatever the setting says.
        static Story RunRelated(Story s, Store store, bool force, Func<bool> cancelled)
        {
            RelatedOptions o = new RelatedOptions();
            o.Enabled = RelatedSetting || force;
            o.PolicyOff = RelatedPolicyOff;
            return RelatedLogs.Find(s, store, new FileProbe(), o, cancelled);
        }

        // The problems that got an installer log from the search, which is not open in the window.
        static int RelatedFoundCount(Story before, Story after)
        {
            int n = 0;
            foreach (Problem p in after.Problems)
            {
                if (p.Log == null || p.Log.Open) continue;
                Problem was = before.Find(p.Id);
                if (was == null || was.Log == null) n++;
            }
            return n;
        }

        // ---------- building ----------

        void BuildDiagnosis()
        {
            card = new DiagnosisCard();
            card.Dock = DockStyle.Top;
            card.Tips = tips;
            card.WantedChanged += delegate { FitCard(); };
            card.FoldClicked += delegate
            {
                bool fold = !card.Folded;
                Settings.Set("DiagFolded", fold ? "1" : "0");
                card.SetFolded(fold);
                FitCard();
            };
            card.ShowLinesClicked += delegate { ShowTheLines(selProblem); };
            card.CopyClicked += delegate { CopyProblemTicket(); };
            card.CauseClicked += delegate { GoToCause(selProblem); };
            card.LogClicked += delegate { OpenRelatedLog(selProblem); };
            card.ExtraClicked += delegate { relatedOnce = true; StoryRelated(story, storyGen); };
            plist = new ProblemList();
            plist.Dock = DockStyle.Fill;
            plist.Selected += delegate (Problem p) { Telemetry.Count("problem_select"); ChooseProblem(p, true, false); };
            plist.Activated += delegate (Problem p) { ShowTheLines(p); };
            psel = new ProblemSelector();
            psel.Dock = DockStyle.Top;
            psel.Visible = false;
            psel.Step += delegate (int dir) { StepProblem(dir); };
            psel.ListRequested += delegate (Point at) { ShowProblemMenu(at); };
            probCol = new Panel();
            probCol.Dock = DockStyle.Left;
            probCol.Controls.Add(plist);
            probCol.Width = Narrow.ProblemsWidth(Settings.GetInt("ProblemsWidth", 0, 0, 2000), 1400, Dpi.Scale);
            probSplit = new Splitter();
            probSplit.Dock = DockStyle.Left;
            probSplit.Width = Dpi.S(6);
            probSplit.MinSize = (int)Math.Round(240 * Narrow.Fix(Dpi.Scale));
            probSplit.SplitterMoved += delegate { Settings.Set("ProblemsWidth", probCol.Width.ToString(CultureInfo.InvariantCulture)); };
            storyTimer.Interval = 2000;
            storyTimer.Tick += delegate { storyTimer.Stop(); StoryRun(); };
        }

        // ---------- what shows ----------

        // The card, the list and the selector follow the setting, the logs, the verdict and the width.
        void SyncDiagnosis()
        {
            if (card == null) return;
            bool logs = viewKind == ViewKind.Logs && !start.Visible && cmp == null && (LogsOpen || loading);
            bool on = DiagnosisOn && logs;
            bool known = story.Verdict != StoryVerdict.Unknown;
            bool anyList = on && story != Story.None && known && (story.Problems.Count > 0 || story.Good != null);
            narrowNow = Narrow.Is(ClientSize.Width, Dpi.Scale);
            card.Narrow = narrowNow;
            // The card.
            if (!logs) card.SetOff("");
            else if (!DiagnosisOn)
                card.SetOff(viewMode.Fixed ? "" : "Problems and diagnosis are off. Turn them on in Settings > Log list.");
            else if (loading) card.SetBusy("Reading\u2026");
            else if (storyBusy || story == Story.None) card.SetBusy("Working out what happened\u2026");
            else if (story.Verdict == StoryVerdict.Unknown) card.SetUnknown("LogVice has no rules for these logs, so it can't say what happened. The lines are below.");
            else if (selProblem != null && selProblem.Status != ProblemStatus.Good && story.Verdict != StoryVerdict.Healthy)
            {
                card.SetProblem(selProblem, selProblem == story.Top ? Math.Max(0, ProblemCount() - 1) : 0, ExtraActionFor(selProblem));
                // In a very low window the card is a line, so that the lines keep their room, unless the person opened it.
                bool tight = logsHost != null && logsHost.Height < Dpi.S(500) && Settings.Get("DiagFolded") != "0";
                card.SetFolded(tight || CardRules.Folded(Settings.Get("DiagFolded"), true));
            }
            else
            {
                card.SetHealthy(HealthyText(), HealthyItems());
                card.SetFolded(CardRules.Folded(Settings.Get("DiagFolded"), story.Verdict == StoryVerdict.Problems || story.Verdict == StoryVerdict.Warnings));
            }
            card.Visible = logs && card.Kind != DiagnosisCard.KindNone && !(card.Kind == DiagnosisCard.KindOff && card.WantedHeight == 0);
            // The list, or the selector in a narrow window.
            plist.SetItems(ListItems(), selProblemId);
            probCol.Visible = anyList && !narrowNow;
            probSplit.Visible = probCol.Visible;
            psel.Visible = anyList && narrowNow && selProblem != null;
            if (psel.Visible)
            {
                List<Problem> items = ListItems();
                psel.Set(selProblem, Math.Max(0, items.IndexOf(selProblem)), items.Count);
            }
            if (probCol.Visible)
            {
                int w = Narrow.ProblemsWidth(Settings.GetInt("ProblemsWidth", 0, 0, 2000), logsHost.Width, Dpi.Scale);
                if (probCol.Width != w) probCol.Width = w;
            }
            SyncTabs();
            FitCard();
            if (on && !storyShownCounted && !storyBusy && known && story != Story.None)
            {
                storyShownCounted = true;
                Telemetry.Count("story_shown");
            }
        }

        int ProblemCount()
        {
            int n = 0;
            foreach (Problem p in story.Problems) if (p.Status != ProblemStatus.Note) n++;
            return n;
        }

        List<Problem> ListItems()
        {
            List<Problem> l = new List<Problem>();
            if (story == Story.None || story.Verdict == StoryVerdict.Unknown) return l;
            l.AddRange(story.Problems);
            if (story.Good != null) l.Add(story.Good);
            return l;
        }

        string HealthyText()
        {
            int n = Math.Max(1, story.Logs);
            string r = story.Range;
            string text = "No problems found in " + n.ToString(CultureInfo.InvariantCulture) + (n == 1 ? " log" : " logs") + (r.Length > 0 ? " (" + r + ")" : "") + ".";
            if (story.Good != null && story.Good.Title.Length > 0) text += " " + story.Good.Title.Replace(" \u00B7 ", ", ") + ".";
            return text;
        }

        List<string> HealthyItems()
        {
            List<string> l = new List<string>();
            if (story.Good != null) foreach (string part in story.Good.Title.Split(new string[] { " \u00B7 " }, StringSplitOptions.RemoveEmptyEntries)) l.Add(part.Trim());
            foreach (Problem p in story.Problems) if (p.Status == ProblemStatus.Note) l.Add(p.Sentence.Length > 0 ? p.Sentence : p.Title);
            return l;
        }

        // The button under a problem that has no cause, when the search for related logs is off and may be run once.
        string ExtraActionFor(Problem p)
        {
            if (p == null || p.Cause != null || p.Log != null) return null;
            if (RelatedPolicyOff || RelatedSetting) return null;
            if (p.Fallback.IndexOf("MSI log", StringComparison.OrdinalIgnoreCase) < 0) return null;
            return "Look for the MSI log";
        }

        // The card never takes more than 40 % of the room under the top bar.
        void FitCard()
        {
            if (card == null || logsHost == null) return;
            int room = Math.Max(Dpi.S(200), logsHost.Height);
            int most = Math.Max(DiagnosisCard.Collapsed, CardRules.MaxHeight(room));
            card.MaxHeight = most;
            int h = card.WantedHeight;
            if (card.Kind == DiagnosisCard.KindNone) h = 0;
            if (card.Height != h) card.Height = h;
            FitDetail();
        }

        // Which tabs there are, with their counts. The tab "This problem" only while a problem is chosen.
        bool ProblemTab
        {
            get { return DiagnosisOn && selProblem != null && story != Story.None && story.Verdict != StoryVerdict.Unknown && story.Verdict != StoryVerdict.Healthy && (story.Problems.Count > 0); }
        }

        void SyncTabs()
        {
            if (lines == null) return;
            bool pt = ProblemTab;
            if (!pt && fs.Tab == TabProblem) fs.Tab = TabAll;
            string[] labels = TabText.Labels(DiagnosisOn, pt, tabCount[TabProblem], tabCount[TabErrors], tabCount[TabAll]);
            int[] ids = pt ? new int[] { TabProblem, TabErrors, TabAll } : new int[] { TabErrors, TabAll };
            lines.Tabs.SetTabs(labels, ids, fs.Tab);
            lines.Tabs.TimelineOn = timelineOn;
        }

        // ---------- the story ----------

        // The rows of the old logs are gone, or new logs were read: start again.
        void StoryBegin()
        {
            storyGen++;
            relatedGen++;
            rowsGen++;
            storyTimer.Stop();
            story = Story.None;
            selProblem = null;
            selProblemId = null;
            fs.ProblemRows = null;
            fs.ProblemId = null;
            fs.Tab = TabAll;
            storyShownCounted = false;
            storyBusy = st.Sources.Count > 0 && cmp == null && DiagnosisOn;
            storyWaitFindings = storyBusy && FindingsOn && st.Count > 0;
            SyncDiagnosis();
            if (storyBusy && !storyWaitFindings) StoryRun();
        }

        void StoryClear()
        {
            storyGen++;
            relatedGen++;
            rowsGen++;
            storyTimer.Stop();
            story = Story.None;
            selProblem = null;
            selProblemId = null;
            fs.ProblemRows = null;
            storyBusy = false;
            storyWaitFindings = false;
            SyncDiagnosis();
        }

        // New rows came in while Live is on. With the scan for known problems on, its answer starts the story again;
        // without it, the story follows every 2 seconds at most.
        void StoryAppended()
        {
            if (FindingsOn && fdScan != null && fdScan.Store == st) return;
            if (!DiagnosisOn || cmp != null || st.Sources.Count == 0 || loading) return;
            if (!storyTimer.Enabled) storyTimer.Start();
        }

        void StoryStop()
        {
            storyGen++;
            relatedGen++;
            storyTimer.Stop();
            storyTimer.Dispose();
        }

        // The scan for known problems has an answer: the first one starts the story, later ones follow every 2 seconds at most.
        void StoryAfterFindings()
        {
            if (!DiagnosisOn || cmp != null || st.Sources.Count == 0 || loading || fdBusy > 0) return;
            if (storyWaitFindings) { storyWaitFindings = false; StoryRun(); return; }
            if (!storyTimer.Enabled) storyTimer.Start();
        }

        static string StoryNameOf(string id)
        {
            if (!IdNames.Enabled) return null;
            NameEntry e = IdNames.Book.Find(id);
            return e != null ? e.Name : null;
        }

        void StoryRun()
        {
            if (!DiagnosisOn || cmp != null || st.Sources.Count == 0 || loading) return;
            int gen = ++storyGen;
            Store s = st;
            int n = st.Count;
            FindingsResult fr = FindingsOn && fdScan != null && fdScan.Store == st ? fdResult : FindingsResult.None;
            bool first = story == Story.None;
            storyBusy = first;
            if (first) SyncDiagnosis();
            Task.Factory.StartNew(delegate
            {
                Story r = null;
                bool failed = false;
                try { r = StoryEngine.Build(s, n, fr, StoryNameOf, delegate { return gen != storyGen; }); }
                catch (Exception) { failed = true; }
                SafeInvoke(delegate
                {
                    if (gen != storyGen) return;
                    storyBusy = false;
                    if (r != null)
                    {
                        // Live: what the search for related logs found stays with the problems that did not change.
                        if (!first) RelatedLogs.Carry(story, r);
                        ApplyPins(r);
                        story = r;
                    }
                    else if (failed && story == Story.None) story = StoryEngine.Unreadable();
                    ApplyStory(true);
                    StoryRelated(story, gen);
                });
            });
        }

        // The stage after the engine. A newer engine run, or other logs, make its answer stale.
        void StoryRelated(Story s, int gen)
        {
            shotRelatedBusy = false;
            if (s == Story.None || s.Problems.Count == 0) return;
            if (RelatedPolicyOff || (!RelatedSetting && !relatedOnce)) return;
            bool force = relatedOnce;
            relatedOnce = false;
            int rg = ++relatedGen;
            shotRelatedBusy = true;
            Store store = st;
            Task.Factory.StartNew(delegate
            {
                Story r = null;
                try { r = RunRelated(s, store, force, delegate { return rg != relatedGen || gen != storyGen; }); }
                catch (Exception) { }
                SafeInvoke(delegate
                {
                    if (rg == relatedGen) shotRelatedBusy = false;
                    if (rg != relatedGen || gen != storyGen || r == null || ReferenceEquals(r, s)) return;
                    int found = RelatedFoundCount(s, r);
                    for (int i = 0; i < found; i++) Telemetry.Count("related_found");
                    story = r;
                    ApplyStory(false);
                });
            });
        }

        // A story is there: the list is made again and the chosen problem stays chosen, by its id.
        void ApplyStory(bool engine)
        {
            Problem keep = null;
            if (engine && wantProblemId != null)
            {
                // The installer log was opened for this problem: it stays the chosen one.
                keep = story.Find(wantProblemId);
                wantProblemId = null;
                if (keep != null) { selProblem = keep; selProblemId = keep.Id; }
            }
            if (keep == null && selProblemId != null) keep = story.Find(selProblemId) ?? (story.Good != null && story.Good.Id == selProblemId ? story.Good : null);
            bool firstChoice = selProblemId == null;
            if (keep == null && DiagnosisOn && story.Verdict != StoryVerdict.Unknown)
            {
                keep = story.Top;
                firstChoice = true;
            }
            selProblem = keep;
            selProblemId = keep != null ? keep.Id : null;
            SyncDiagnosis();
            // The explanation under the line says how the line belongs to the problem: it follows the new story.
            if (viewKind == ViewKind.Logs && detailEntry >= 0 && CurPos() >= 0) ShowDetails();
            if (keep != null && ProblemTab) ComputeRows(keep);
            if (firstChoice && keep != null && ProblemTab && engine)
            {
                // The first answer: the tab shows the problem, and the line that says it is selected.
                fs.Tab = TabProblem;
                SyncTabs();
                if (viewKind == ViewKind.Logs && keep.KeyEntry >= 0) afterRows = delegate { SelectEntry(keep.KeyEntry); };
                RebuildView(false);
            }
        }

        Action afterRows;
        string wantProblemId;
        // Installer logs opened from a problem's card: path (normalised) to { path, problem id, why it was found }.
        readonly Dictionary<string, string[]> pins = new Dictionary<string, string[]>(StringComparer.Ordinal);

        // The installer logs opened from a card stay with their problem while they are open.
        void ApplyPins(Story s)
        {
            if (pins.Count == 0) return;
            foreach (string key in new List<string>(pins.Keys))
            {
                string[] pin = pins[key];
                if (SourceIndex(pin[0]) < 0) { pins.Remove(key); continue; }
                RelatedLogs.Pin(s, pin[0], pin[1], pin[2]);
            }
        }

        void StorySettingChanged()
        {
            ResolveViewMode();
            if (card == null) return;
            if (!DiagnosisOn) { StoryClear(); if (fs.Tab == TabProblem) fs.Tab = TabAll; RebuildView(false); }
            else if (story == Story.None && st.Sources.Count > 0 && !loading && cmp == null) StoryBegin();
            else SyncDiagnosis();
        }

        // ---------- problems ----------

        // The rows of the problem are worked out in the background; the tab shows them when they are there.
        void ComputeRows(Problem p)
        {
            int gen = ++rowsGen;
            Store s = st;
            string id = p.Id;
            Task.Factory.StartNew(delegate
            {
                HashSet<int> rows = null;
                try { rows = ProblemRows.For(s, p, delegate { return gen != rowsGen; }); }
                catch (Exception) { rows = new HashSet<int>(); }
                if (rows == null) return;
                SafeInvoke(delegate
                {
                    if (gen != rowsGen || s != st || selProblemId != id) return;
                    fs.ProblemId = id;
                    fs.ProblemRows = rows;
                    tabCount[TabProblem] = rows.Count;
                    SyncTabs();
                    if (fs.Tab == TabProblem) RebuildView(false);
                    else RecountTabs();
                });
            });
        }

        // A problem is chosen: the card, the list and the tab follow. fromList: the click was in the list.
        void ChooseProblem(Problem p, bool showTab, bool fromApi)
        {
            if (p == null) return;
            selProblem = p;
            selProblemId = p.Id;
            fs.ProblemId = p.Id;
            fs.ProblemRows = null;
            Telemetry.Count("story_click");
            bool tab = ProblemTab;
            if (showTab && tab) fs.Tab = TabProblem;
            SyncDiagnosis();
            plist.Select(p.Id, false);
            if (p.KeyEntry >= 0 && viewKind == ViewKind.Logs && !loading)
            {
                int entry = p.KeyEntry;
                afterRows = delegate { SelectEntry(entry); };
            }
            if (tab || p.Status == ProblemStatus.Good) ComputeRows(p);
            else RebuildView(false);
            if (!fromApi) plist.Focus();
        }

        void StepProblem(int dir)
        {
            List<Problem> items = ListItems();
            if (items.Count == 0) return;
            int at = Math.Max(0, items.IndexOf(selProblem));
            int next = ((at + dir) % items.Count + items.Count) % items.Count;
            Telemetry.Count("problem_select");
            ChooseProblem(items[next], true, true);
        }

        void ShowProblemMenu(Point at)
        {
            ContextMenuStrip m = Menus.New(theme);
            foreach (Problem p in ListItems())
            {
                Problem pick = p;
                ToolStripMenuItem mi = Menus.Add(m, p.Title, p.Sub, delegate { Telemetry.Count("problem_select"); ChooseProblem(pick, true, true); });
                mi.Checked = p == selProblem;
            }
            m.ShowCheckMargin = true;
            m.Show(psel, at);
        }

        // Show the lines: the tab shows the problem, and the line that says it is selected and has the keyboard.
        void ShowTheLines(Problem p)
        {
            if (p == null || viewKind != ViewKind.Logs) return;
            if (selProblem != p) ChooseProblem(p, true, true);
            else if (ProblemTab && fs.Tab != TabProblem) { fs.Tab = TabProblem; SyncTabs(); RebuildView(false); }
            if (p.KeyEntry >= 0 && SelectEntry(p.KeyEntry)) grid.Focus();
            else if (p.KeyEntry >= 0)
            {
                int entry = p.KeyEntry;
                afterRows = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
            }
            else if (grid.Visible) grid.Focus();
        }

        // The line that says why: one of the open logs, or a log that was found next to them.
        void GoToCause(Problem p)
        {
            if (p == null || p.Cause == null) return;
            if (p.Cause.Entry >= 0 && p.Cause.Entry < st.Count)
            {
                int entry = p.Cause.Entry;
                if (SelectEntry(entry)) { grid.Focus(); return; }
                afterView = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
                fs.Tab = TabAll;
                ClearFilters();
                return;
            }
            OpenRelatedLog(p);
        }

        // Opens the installer log that was found: merged in, read-only, with the line that says why selected.
        void OpenRelatedLog(Problem p)
        {
            if (p == null || p.Log == null || p.Log.Path.Length == 0) return;
            string path = p.Log.Path;
            wantProblemId = p.Id;
            keepDemo = demoMode;
            pins[MsiMatch.Norm(path)] = new string[] { path, p.Id, p.Log.Why };
            int line = p.Cause != null ? p.Cause.LogLine : 0;
            if (!File.Exists(path)) { Note("The log " + Path.GetFileName(path) + " is not there any more."); return; }
            OpenFiles(new string[] { path }, st.Sources.Count > 0 && !loading, false);
            afterView = delegate
            {
                int src = SourceIndex(path);
                if (src >= 0 && line > 0) { SelectLine(src, line); if (grid.Visible) grid.Focus(); }
            };
        }

        // Copy for ticket from the card or the list: the problem first, then its rows.
        void CopyProblemTicket()
        {
            Problem p = selProblem;
            if (p == null) { Note("There is no problem to copy."); return; }
            StringBuilder sb = new StringBuilder(ProblemText.Ticket(p, story));
            List<int> rows = new List<int>();
            foreach (int e in p.Evidence) if (e >= 0 && e < st.Count && rows.Count < 40) rows.Add(e);
            if (rows.Count > 0)
            {
                rows.Sort(delegate (int a, int b) { return st.Rank[a].CompareTo(st.Rank[b]); });
                int r, c;
                string t = TicketTextFor(rows.ToArray(), -1, Math.Max(0, p.Evidence.Count - rows.Count), false, out r, out c);
                sb.Append("\r\n").Append(t);
            }
            try
            {
                Clipboard.SetText(sb.ToString());
                Telemetry.Count("story_copy");
                Note("Copied the problem for a ticket.");
            }
            catch (Exception) { Note("The clipboard is busy. Try again."); }
        }

        // "Copy the diagnosis": the story as text.
        void CopyStory()
        {
            if (story == Story.None || story.Verdict == StoryVerdict.Unknown && story.Facts.Count == 0) { Note("There is nothing to copy yet."); return; }
            try
            {
                Clipboard.SetText(story.ToText());
                Telemetry.Count("story_copy");
                Note("Copied what happened as text.");
            }
            catch (Exception) { Note("The clipboard is busy. Try again."); }
        }

        void ToggleStoryShown()
        {
            Settings.SetBool("StoryOn", !StoryOn);
            StorySettingChanged();
            Note(StoryOn ? "Problems and the diagnosis show above the lines." : "Problems and the diagnosis are hidden. Turn them on in Settings, or from the search.");
        }

        // The story for the ticket and the report, or null.
        Story StoryForText()
        {
            if (!DiagnosisOn || cmp != null || storyBusy || story == Story.None || story.Entries == 0) return null;
            return story;
        }

        static string StoryText(Story s)
        {
            return s == null ? "" : s.ToText();
        }

        // ---------- Explain this line ----------

        Explanation ExplainEntry(int entry)
        {
            Func<string, string> names = StoryNameOf;
            FindingsResult fr = FindingsOn && fdScan != null && fdScan.Store == st ? fdResult : null;
            return Explainer.For(st, entry, story == Story.None ? null : story, fr, names);
        }

        // ---------- the tabs and the filters ----------

        // The tab: "This problem", "Errors" or "All". The first needs a problem.
        void SelectTab(int tab)
        {
            if (tab == TabProblem && !ProblemTab)
            {
                if (story != Story.None && story.Top != null && DiagnosisOn) ChooseProblem(story.Top, true, true);
                else { Note("There is no problem to show. All and Errors are here."); return; }
                return;
            }
            if (tab < TabProblem || tab > TabAll || tab == fs.Tab) { SyncTabs(); return; }
            fs.Tab = tab;
            Telemetry.Count("filter");
            SyncTabs();
            RebuildView(false);
        }

        // Selects a problem by its id (the card and the list follow, and the tab shows its lines).
        void SelectProblem(string id)
        {
            if (story == Story.None || id == null) return;
            Problem p = story.Find(id) ?? (story.Good != null && story.Good.Id == id ? story.Good : null);
            if (p == null) return;
            Telemetry.Count("problem_select");
            ChooseProblem(p, true, true);
        }

        // The filter chips follow the filters.
        void SyncChips()
        {
            if (lines == null) return;
            List<FilterChip> chips = fs.Chips(SpansDays(st));
            lines.Chips.SetChips(chips);
            bool show = chips.Count > 0 && viewKind == ViewKind.Logs && !start.Visible;
            if (lines.Chips.Visible != show) { lines.Chips.Visible = show; FitDetail(); }
        }

        void ChipRemoved(FilterChip c)
        {
            if (c.Kind == ChipKind.Text || c.Kind == ChipKind.Exclude) { ApplyTextFilter("", false, false); return; }
            if (c.Kind == ChipKind.Highlight) { SetHlFilter(-1); return; }
            if (c.Kind == ChipKind.Bookmarks) { SetMarkedFilter(false); return; }
            if (c.Kind == ChipKind.Component) { ApplyComponentFilter(null); return; }
            if (c.Kind == ChipKind.Thread) { ApplyThreadFilter(-1); return; }
            if (c.Kind == ChipKind.Level) { ApplyLevelFilter(7); return; }
            fs.Remove(c.Kind);
            RebuildView(false);
        }

        // Find: marks the matches of the text in the rows shown, and selects the first one at or after the selected row.
        // An empty text ends it.
        void ApplyFind(string text)
        {
            ApplyFindNow(text ?? "", true);
        }

        void ApplyFindNow(string text, bool jump)
        {
            fs.Find = text ?? "";
            if (topBar != null && topBar.Search.Text != fs.Find)
            {
                topBarSilent = true;
                try { topBar.Search.SetText(fs.Find); }
                finally { topBarSilent = false; }
            }
            if (viewKind != ViewKind.Logs && viewKind != ViewKind.Browse) ShowView(ViewKind.Logs);
            ApplyFindText();
            jumpOnFind = jump && findRx != null;
            if (jumpOnFind && hitMask != null) { }
        }

        // Only rows that contain the text, or (exclude) do not contain it. An empty text ends the text filter.
        void ApplyTextFilter(string text, bool regex, bool exclude)
        {
            fs.Text = text ?? "";
            fs.Regex = regex;
            fs.Exclude = exclude && fs.Text.Length > 0;
            if (fs.Text.Length > 0) Telemetry.Count("filter");
            ApplyFilterText();
        }

        // Only the rows of one component. Null or empty ends it.
        void ApplyComponentFilter(string name)
        {
            fs.Component = string.IsNullOrEmpty(name) ? null : name;
            RebuildView(false);
        }

        // Only the rows of one thread. A negative number ends it.
        void ApplyThreadFilter(int thread)
        {
            fs.Thread = thread < 0 ? -1 : thread;
            RebuildView(false);
        }

        // Which severities show: bit 1 information, bit 2 warnings, bit 4 errors. 7 and 0 are all.
        void ApplyLevelFilter(int levels)
        {
            fs.Types = (levels & 7) == 0 ? 7 : levels & 7;
            RebuildView(false);
        }

        void ApplyBookmarkFilter(bool on)
        {
            SetMarkedFilter(on);
        }

        // -1 ends it, 0 is any highlighted row, k is the k-th highlight rule that is on (1-based).
        void ApplyHighlightFilter(int rule)
        {
            SetHlFilter(rule);
        }

        void SetHlFilter(int v)
        {
            fs.Highlight = v < 0 ? null : v == 0 ? "*" : v - 1 < markRules.Length ? markRules[v - 1].Name : null;
            RebuildView(false);
        }

        // The start page over the window (Alt+Home). Esc, or Resume, goes back to the logs.
        void ShowStartPage()
        {
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            if (!LogsOpen) { ShowStart(); return; }
            homeMode = true;
            ShowStart();
        }

        // Ctrl+B: Browse, and back.
        void ToggleBrowse()
        {
            if (viewKind == ViewKind.Browse) ShowView(ViewKind.Logs);
            else OpenBrowse(null);
        }

        // F6 and Shift+F6: the next part of the window, in order.
        Control PaneControl(Pane p)
        {
            switch (p)
            {
                case Pane.TopBar: return topBar.Search;
                case Pane.Card: return card.Visible && card.Kind != DiagnosisCard.KindOff ? card : null;
                case Pane.Problems: return probCol.Visible ? (Control)plist : psel.Visible ? psel : null;
                case Pane.Tabs: return lines.Tabs.Visible ? lines.Tabs : null;
                case Pane.Lines: return grid.Visible ? grid : null;
                default: return detail != null && explainHas ? detail.Explain : null;
            }
        }

        Pane CurrentPane()
        {
            Control f = ActiveControl;
            while (f is ContainerControl && ((ContainerControl)f).ActiveControl != null) f = ((ContainerControl)f).ActiveControl;
            if (f == null) return Pane.Lines;
            if (topBar.Contains(f)) return Pane.TopBar;
            if (card.Contains(f)) return Pane.Card;
            if (probCol.Contains(f) || psel.Contains(f)) return Pane.Problems;
            if (lines.Tabs.Contains(f) || lines.Chips.Contains(f)) return Pane.Tabs;
            if (detail != null && detail.Contains(f)) return Pane.Explanation;
            return Pane.Lines;
        }

        void CyclePanes(int dir)
        {
            if (viewKind == ViewKind.Browse) { browse.FocusList(); return; }
            Pane next = PaneOrder.Next(CurrentPane(), dir, delegate (Pane p) { return PaneControl(p) != null; });
            Control c = PaneControl(next);
            if (c == null) return;
            if (c == topBar.Search) topBar.Search.FocusAndSelect();
            else c.Focus();
        }

        // ---------- tabs, counts ----------

        // The counts of the three tabs, under the filters that are not about the tab.
        void RecountTabs()
        {
            int gen = ++countGen;
            Store s = st;
            int n = s.Count;
            if (n == 0) { tabCount[0] = tabCount[1] = tabCount[2] = 0; SyncTabs(); return; }
            Spec f = MakeSpec(-1);
            HashSet<int> rows = fs.ProblemRows;
            int types = fs.Types;
            if (!f.Any && types == 7)
            {
                tabCount[TabAll] = n;
                tabCount[TabErrors] = s.SevCount[3];
                tabCount[TabProblem] = rows != null ? rows.Count : 0;
                SyncTabs();
                return;
            }
            byte[] sev = s.Sev;
            int[] comp = s.Comp, thr = s.Thread;
            long[] key = s.Key;
            string[] msg = s.Msg;
            ushort[] srcA = s.Src;
            int[] lineA = s.Line;
            Task.Factory.StartNew(delegate
            {
                int c0 = 0, c1 = 0, c2 = 0;
                for (int i = 0; i < n; i++)
                {
                    if ((i & 8191) == 0 && gen != countGen) return;
                    if (!Pass(f, i, sev, comp, thr, key, msg, srcA, lineA)) continue;
                    if (sev[i] == 3) c1++;
                    if ((types & (1 << (sev[i] - 1))) == 0) continue;
                    c2++;
                    if (rows != null && rows.Contains(i)) c0++;
                }
                SafeInvoke(delegate
                {
                    if (gen != countGen) return;
                    tabCount[TabProblem] = c0;
                    tabCount[TabErrors] = c1;
                    tabCount[TabAll] = c2;
                    SyncTabs();
                });
            });
        }

        // ---------- screenshots ----------

        // The pages of the new window for --page: returns true when the page is one of them.
        // The problem whose title starts with the text, or the first one of the kind.
        Problem ShotProblem(string title, string kind)
        {
            foreach (Problem p in story.Problems)
                if ((title != null && p.Title.StartsWith(title, StringComparison.OrdinalIgnoreCase)) || (title == null && p.Kind == kind)) return p;
            return null;
        }

        bool shotRelatedBusy;

        bool ShotDiagnosis(string page)
        {
            string pick = null, kind = null;
            switch (page)
            {
                case "main": case "main-narrow": case "narrow": case "lines-only": case "main-folded": case "card-folded": pick = "Contoso Timesheet"; break;
                case "line-explained": pick = "Contoso Timesheet"; break;
                case "problem-download": pick = "Woodgrove VPN"; break;
                case "problem-detect": pick = "Northwind Notes"; break;
                case "problem-wu": kind = "update"; break;
                case "problem-unknown": kind = "script"; break;
                case "problem-ts": kind = "ts"; break;
                case "main-healthy": case "timeline": case "problem-list": break;
                default: return false;
            }
            string pk = pick, kd = kind;
            bool timeline = page == "timeline";
            if (timeline) { if (!timelineOn) SetTimeline(true); pk = "Contoso Timesheet"; }
            if (pk != null || kd != null)
                shotQueue.Enqueue(delegate
                {
                    Problem p = ShotProblem(pk, kd);
                    if (p != null) ChooseProblem(p, true, true);
                    if (page == "main-folded" || page == "card-folded") { card.SetFolded(true); FitCard(); }
                    if (page == "problem-ts") { card.ShowLastLines(); FitCard(); }
                    if (timeline)
                    {
                        fs.Tab = TabAll;
                        SyncTabs();
                        RebuildView(false);
                    }
                    if (page == "line-explained" && p != null) GoToCause(p);
                });
            return true;
        }
    }
}
