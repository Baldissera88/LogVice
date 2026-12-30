namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The row under the counts while two logs are compared: which log is A and which is B, how they differ, and which
    // rows to show.
    public sealed class CompareBar : FluentControl
    {
        public readonly Segmented Modes = new Segmented("All", "Only differences", "Only in A", "Only in B");
        public readonly FluentButton Back = new FluentButton(ButtonKind.Standard, Glyph.Back, "Back to the logs");
        string nameA = "", nameB = "", summary = "";

        public CompareBar()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Height = Dpi.S(54);
            Controls.Add(Modes);
            Controls.Add(Back);
        }

        public void SetResult(CompareResult r)
        {
            nameA = r.NameA;
            nameB = r.NameB;
            summary = r.Summary() + (r.Note.Length > 0 ? ". " + r.Note : "");
            Invalidate();
        }

        public static int RowHeight(int clientHeight)
        {
            return clientHeight < Dpi.S(740) ? Dpi.S(46) : Dpi.S(54);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            BackColor = t.Bg;
            Modes.ApplyTheme(t);
            Back.ApplyTheme(t);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PerformLayout();
        }

        // In a narrow window the two names go one above the other, and the counts are left to the status bar.
        bool Narrow
        {
            get { return Width < Dpi.S(1150); }
        }

        int TextRight
        {
            get { return Modes.Left - Dpi.S(14); }
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int pad = Dpi.S(18);
            string want = Narrow ? "Back" : "Back to the logs";
            if (Back.Text != want) Back.Text = want;
            Back.Width = Back.GetPreferredSize(Size.Empty).Width;
            Back.Location = new Point(Width - pad - Back.Width, (Height - Back.Height) / 2);
            Modes.Location = new Point(Back.Left - Dpi.S(8) - Modes.Width, (Height - Modes.Height) / 2);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int pad = Dpi.S(20);
            int right = Math.Max(pad + Dpi.S(60), TextRight);
            int room = right - pad;
            int half = Math.Max(Dpi.S(40), (room - Dpi.S(14)) / 2);
            bool low = Height < Dpi.S(50);
            int y1 = low ? Dpi.S(3) : Dpi.S(7);
            int lineH = Fonts.UiSemibold.Height + 2;
            if (Narrow)
            {
                int y0 = (Height - lineH * 2 - Dpi.S(3)) / 2;
                Side(g, "A", theme.OkFg, nameA, new Rectangle(pad, y0, Math.Max(Dpi.S(40), room), lineH));
                Side(g, "B", theme.ErrFg, nameB, new Rectangle(pad, y0 + lineH + Dpi.S(3), Math.Max(Dpi.S(40), room), lineH));
                return;
            }
            Side(g, "A", theme.OkFg, nameA, new Rectangle(pad, y1, half, lineH));
            Side(g, "B", theme.ErrFg, nameB, new Rectangle(pad + half + Dpi.S(14), y1, half, lineH));
            Draw.Text(g, summary, Fonts.Small, new Rectangle(pad, y1 + lineH + Dpi.S(low ? 0 : 2), Math.Max(0, room), Fonts.Small.Height + 2), theme.Text2, Draw.Line);
        }

        // A coloured letter and the name of the log.
        void Side(Graphics g, string letter, Color c, string name, Rectangle r)
        {
            int s = r.Height;
            RectangleF box = new RectangleF(r.X, r.Y, s, s);
            Draw.Fill(g, box, Dpi.F(4), c);
            Draw.Text(g, letter, Fonts.UiSemibold, new Rectangle(r.X, r.Y, s, s), theme.OnSeverity, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            Draw.Text(g, name, Fonts.UiSemibold, new Rectangle(r.X + s + Dpi.S(8), r.Y, Math.Max(0, r.Width - s - Dpi.S(8)), r.Height), theme.Text, Draw.Line);
        }
    }

    // Compare two logs: choose log A (the one that works) and log B (the one that fails), then read and line them up.
    public sealed class CompareForm : PageForm
    {
        public static bool DemoMode;

        readonly string[][] picked = new string[2][];
        readonly SettingRow[] rows = new SettingRow[2];
        readonly List<string[]> recent = new List<string[]>();
        readonly string[] openNow;
        readonly WorkCard work = new WorkCard();
        FlatButton bCompare;
        LoadToken token;
        bool running, workShown;
        // What the window that opened this form shows.
        public CompareResult Result;

        public CompareForm(Theme t, string[] openPaths, List<RecentEntry> recents, string[] first) : base("Compare two logs", t)
        {
            Size = new Size(Dpi.S(860), Dpi.S(520));
            openNow = openPaths != null && openPaths.Length > 0 ? openPaths : null;
            if (recents != null) foreach (RecentEntry r in recents) { if (recent.Count >= 8) break; if (r.Paths.Length > 0 && !Session.IsSessionFile(r.Paths[0])) recent.Add(r.Paths); }
            Add(new SectionTitle("Compare two logs"));
            Add(new SettingRow(Glyph.Merge, "See what is different", "Pick a log from a PC where it works (A) and one from a PC where it fails (B). LogVice lines them up by their messages and leaves out what always differs: times, dates, GUIDs, addresses, process and thread numbers, long numbers and temp file names.", null));
            for (int k = 0; k < 2; k++)
            {
                int side = k;
                FluentButton choose = new FluentButton(ButtonKind.Standard, Glyph.Open, "Choose\u2026");
                choose.Click += delegate { ChooseMenu(side, (Control)choose); };
                rows[k] = new SettingRow(Glyph.File, k == 0 ? "Log A: the one that works" : "Log B: the one that fails", "Not chosen yet.", choose);
                Add(rows[k]);
            }
            if (first != null && first.Length > 0 && !Session.IsSessionFile(first[0])) Pick(0, first);
            CloseAs("Close", false);
            bCompare = Footer("Compare", true, delegate { Start(); });
            UpdateButtons();
            if (DemoMode) Shown += delegate { ShotFill(); };
        }

        // Two made-up logs for a screenshot.
        void ShotFill()
        {
            string a, b;
            Demo.WriteCompare(Demo.Folder, DateTime.Today, out a, out b);
            Pick(0, new string[] { a });
            Pick(1, new string[] { b });
        }

        void ChooseMenu(int side, Control at)
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Open a log file\u2026", delegate { PickFile(side); });
            if (openNow != null) Menus.Add(m, "The logs open now (" + Label(openNow) + ")", delegate { Pick(side, openNow); });
            if (recent.Count > 0)
            {
                Menus.Separator(m);
                foreach (string[] r in recent)
                {
                    string[] paths = r;
                    ToolStripMenuItem mi = Menus.Add(m, Label(paths), delegate { Pick(side, paths); });
                    mi.ToolTipText = string.Join("\r\n", paths);
                }
            }
            m.Show(at, new Point(0, at.Height));
        }

        void PickFile(int side)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = side == 0 ? "Log A: the one that works" : "Log B: the one that fails";
                d.Filter = "Log files (*.log;*.lo_;*.etl;*.evtx;*.json;*.jsonl;*.ndjson;*.txt)|*.log;*.lo_;*.etl;*.evtx;*.json;*.jsonl;*.ndjson;*.txt|All files (*.*)|*.*";
                d.Multiselect = true;
                if (d.ShowDialog(this) == DialogResult.OK && d.FileNames.Length > 0) Pick(side, d.FileNames);
            }
        }

        // The name of a log, or of a set: the first file and how many more.
        public static string Label(string[] paths)
        {
            if (paths == null || paths.Length == 0) return "";
            string first = EventLogs.IsChannel(paths[0]) ? EventLogs.DisplayName(paths[0]) : Path.GetFileName(paths[0]);
            return paths.Length == 1 ? first : first + " and " + (paths.Length - 1) + " more";
        }

        void Pick(int side, string[] paths)
        {
            picked[side] = paths;
            string shown = string.Join("; ", Array.ConvertAll(paths, delegate (string p) { return Demo.Show(p); }));
            rows[side].Desc = Label(paths) + "  " + shown;
            rows[side].Invalidate();
            Relayout();
            UpdateButtons();
        }

        void UpdateButtons()
        {
            bCompare.Enabled = picked[0] != null && picked[1] != null && !running;
            bCompare.Invalidate();
        }

        // The names the two sides get in the list: the file name, and the folder too when both are the same.
        public static void Names(string[] a, string[] b, out string nameA, out string nameB)
        {
            nameA = Label(a);
            nameB = Label(b);
            if (!string.Equals(nameA, nameB, StringComparison.OrdinalIgnoreCase)) return;
            string fa = FolderOf(a), fb = FolderOf(b);
            if (fa.Length > 0 && fb.Length > 0 && !string.Equals(fa, fb, StringComparison.OrdinalIgnoreCase)) { nameA += " (" + fa + ")"; nameB += " (" + fb + ")"; }
            else { nameA += " (A)"; nameB += " (B)"; }
        }

        static string FolderOf(string[] paths)
        {
            try
            {
                if (EventLogs.IsChannel(paths[0])) return "";
                string dir = Path.GetDirectoryName(paths[0]);
                return string.IsNullOrEmpty(dir) ? "" : Path.GetFileName(dir.TrimEnd('\\', '/'));
            }
            catch (Exception) { return ""; }
        }

        void ShowWork(string title, string detail, float progress)
        {
            work.Title = title;
            work.Detail = detail;
            work.Progress = progress;
            if (!workShown) { Add(work); workShown = true; }
            work.Invalidate();
            Relayout();
            ScrollToEnd();
        }

        void SafeUi(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void Start()
        {
            if (running || picked[0] == null || picked[1] == null) return;
            Telemetry.Count("compare");
            running = true;
            token = new LoadToken();
            LoadToken tok = token;
            string[] pa = picked[0], pb = picked[1];
            string nameA, nameB;
            Names(pa, pb, out nameA, out nameB);
            CloseAs("Cancel", false);
            UpdateButtons();
            ShowWork("Comparing the two logs", "Reading " + nameA + "\u2026", 0.05f);
            Task.Factory.StartNew(delegate
            {
                CompareResult r = null;
                string err = null;
                try
                {
                    Store a = Read(pa, tok, delegate (long d, long total) { SafeUi(delegate { if (running) { work.Progress = total > 0 ? 0.45f * d / total : 0f; work.Detail = "Reading " + nameA + "  \u00B7  " + Fmt.Size(d); work.Invalidate(); } }); });
                    SafeUi(delegate { if (running) { work.Progress = 0.5f; work.Detail = "Reading " + nameB + "\u2026"; work.Invalidate(); } });
                    Store b = tok.State == 0 ? Read(pb, tok, delegate (long d, long total) { SafeUi(delegate { if (running) { work.Progress = 0.5f + (total > 0 ? 0.4f * d / total : 0f); work.Detail = "Reading " + nameB + "  \u00B7  " + Fmt.Size(d); work.Invalidate(); } }); }) : null;
                    if (tok.State == 0 && b != null)
                    {
                        SafeUi(delegate { if (running) { work.Progress = 0.92f; work.Detail = "Lining up " + a.Count.ToString("N0", CultureInfo.CurrentCulture) + " and " + b.Count.ToString("N0", CultureInfo.CurrentCulture) + " rows\u2026"; work.Invalidate(); } });
                        r = LogCompare.Build(a, b, nameA, nameB, pa[0], pb[0]);
                    }
                }
                catch (Exception ex) { err = ex.Message; }
                SafeUi(delegate { Finished(r, err, tok); });
            });
        }

        // A log or a set of logs in one store, merged by time. Used by the window and the tests.
        public static Store Read(string[] paths, LoadToken tok, Action<long, long> progress)
        {
            Store st = new Store();
            long total = 0;
            foreach (string p in paths) { try { if (!EventLogs.IsChannel(p)) total += new FileInfo(p).Length; } catch (Exception) { } }
            long done = 0;
            foreach (string p in paths)
            {
                if (tok.State != 0) break;
                LogSource s = new LogSource(p, st.Sources.Count);
                st.Sources.Add(s);
                long baseDone = done;
                try { Loader.ReadAll(st, s, tok, delegate (long pos) { if (progress != null) progress(baseDone + pos, total); }); }
                catch (Exception ex) { s.Error = ex.Message; if (paths.Length == 1) throw; }
                finally { s.Dispose(); }
                done += Math.Max(s.Size, s.Pos);
            }
            st.BuildOrder();
            return st;
        }

        void Finished(CompareResult r, string err, LoadToken tok)
        {
            running = false;
            CloseAs("Close", false);
            UpdateButtons();
            if (tok.State != 0) { ShowWork("Cancelled", "Nothing was compared.", 0); return; }
            if (err != null || r == null) { ShowWork("The logs could not be compared", err ?? "Nothing was read.", 0); return; }
            Result = r;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (running && token != null) token.State = 2;
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && running) { token.State = 2; return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    public sealed partial class MainForm
    {
        CompareResult cmp;
        CompareBar cmpBar;
        // 0 all rows, 1 only differences, 2 only in A, 3 only in B.
        int cmpMode;
        // A row to land on instead of the first difference, for screenshots.
        string cmpSelect;

        void BuildCompareBar()
        {
            cmpBar = new CompareBar();
            cmpBar.Dock = DockStyle.Top;
            cmpBar.Visible = false;
            cmpBar.Modes.Changed += delegate { SetCompareMode(cmpBar.Modes.Selected); };
            cmpBar.Back.Click += delegate { LeaveCompare(); };
            tips.SetToolTip(cmpBar.Back, "Back to the logs you had open before (Alt+Left)");
        }

        void SyncCompareBar()
        {
            if (cmpBar == null) return;
            bool on = cmp != null && chipRow.Visible;
            if (cmpBar.Visible != on) cmpBar.Visible = on;
        }

        // Compare two logs: choose them in a page, read and line them up, and show the result in the list.
        void ShowCompare(string[] first)
        {
            if (loading) { Note("Wait until the logs are read, then compare."); return; }
            CompareResult r;
            using (CompareForm f = new CompareForm(theme, cmp == null && st.Sources.Count > 0 ? OpenPaths() : null, Settings.RecentEntries(), first))
            {
                f.ShowDialog(this);
                r = f.Result;
            }
            if (r != null) ApplyCompare(r);
        }

        void ApplyCompare(CompareResult r)
        {
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            homeMode = false;
            if (cmp == null && !skipHistory) RecordHistory();
            skipHistory = false;
            tailTimer.Stop();
            CloseSources(st);
            ResetMarks();
            compName = null;
            threadF = -1;
            fromK = long.MinValue;
            toK = long.MaxValue;
            suppress = true;
            tThread.Text = "";
            tThread.Invalid = false;
            suppress = false;
            bFrom.Visible = bTo.Visible = false;
            types = 7;
            SyncChips();
            selEntry = -1;
            landing = null;
            afterView = null;
            sessionLoad = null;
            reloading = false;
            cmp = r;
            cmpMode = 0;
            cmpBar.Modes.SetSilently(0);
            cmpBar.SetResult(r);
            tips.SetToolTip(cmpBar, r.Summary());
            Check(bLive, false);
            SyncShell();
            bLive.Enabled = false;
            check = null;
            if (checkBar != null) { checkBar.Set("", false, false); SyncCheckBar(); }
            Store s = r.Store;
            st = s;
            grid.Data = s;
            grid.Cmp = r;
            viewGen++;
            findGen++;
            filtering = false;
            view = new int[16];
            viewCount = 0;
            hitMask = null;
            hitCount = 0;
            grid.Hits = null;
            marks = null;
            grid.Marks = null;
            markCounts = new int[markRules.Length];
            markAny = 0;
            grid.ResetSelection();
            grid.SetView(view, 0);
            loading = false;
            loadTok = null;
            loadSummary = r.Summary();
            grid.Busy = false;
            grid.MultiFile = true;
            SetLoadingUi(false);
            RefreshFilesUi();
            RefreshCounts();
            UpdateCompButton();
            ShowStart();
            SyncCompareBar();
            FitRows();
            // Land on the first row that is different.
            string pick = cmpSelect;
            cmpSelect = null;
            afterView = delegate
            {
                for (int p = 0; p < viewCount; p++)
                {
                    if (cmp == null) break;
                    bool hit = pick != null ? st.Msg[view[p]].IndexOf(pick, StringComparison.OrdinalIgnoreCase) >= 0 : cmp.Side[view[p]] != LogCompare.Both;
                    if (hit) { SelectPos(p, 1); break; }
                }
            };
            RebuildView(false);
            RebuildMarks();
            if (r.Note.Length > 0) Note(r.Note);
            else Note("Compared " + r.NameA + " with " + r.NameB + ": " + r.Summary() + ".");
        }

        void SetCompareMode(int mode)
        {
            if (cmp == null || mode == cmpMode) return;
            cmpMode = mode;
            Telemetry.Count("filter");
            RebuildView(false);
        }

        // Leaves the comparison: back to the logs that were open before, or to the start page when there were none.
        void LeaveCompare()
        {
            if (cmp == null) return;
            if (history.CanBack) { NavGo(false); return; }
            EndCompare();
            CloseSources(st);
            st = new Store();
            grid.Data = st;
            viewGen++;
            findGen++;
            filtering = false;
            view = new int[16];
            viewCount = 0;
            hitMask = null;
            hitCount = 0;
            grid.Hits = null;
            marks = null;
            grid.Marks = null;
            grid.MultiFile = false;
            ResetMarks();
            grid.ResetSelection();
            grid.SetView(view, 0);
            selEntry = -1;
            loadSummary = "";
            RefreshFilesUi();
            RefreshCounts();
            ShowStart();
            ShowDetails();
        }

        // The compare view ends: other logs are being opened.
        void EndCompare()
        {
            if (cmp == null) return;
            cmp = null;
            cmpMode = 0;
            grid.Cmp = null;
            if (cmpBar != null) cmpBar.Visible = false;
        }

        // The ticket rows say which log they come from.
        string CompareLine()
        {
            return cmp == null ? null : "A: " + cmp.NameA + "  \u00B7  B: " + cmp.NameB;
        }

        // Screenshots of the compare view: two made-up logs, one that works and one that fails.
        void ShotCompare()
        {
            string a, b;
            Demo.WriteCompare(Demo.Folder, DateTime.Today, out a, out b);
            string na, nb;
            CompareForm.Names(new string[] { a }, new string[] { b }, out na, out nb);
            Store sa = CompareForm.Read(new string[] { a }, new LoadToken(), null);
            Store sb = CompareForm.Read(new string[] { b }, new LoadToken(), null);
            cmpSelect = Program.Options.Select;
            ApplyCompare(LogCompare.Build(sa, sb, na, nb, a, b));
        }
    }
}
