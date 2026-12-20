namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Windows.Forms;

    // TEMPORARY. Compile stubs for what builder B provides in the new window (13.2 of the design), mapped to what the 3.x
    // window does so this branch builds and runs alone. Deleted at merge, together with the old-window helpers at the end.
    public sealed partial class MainForm
    {
        // ---------- B: the signatures of 13.2 ----------

        public const int TabProblem = 0, TabErrors = 1, TabAll = 2;

        bool LogsOpen
        {
            get { return st.Sources.Count > 0 && !loading; }
        }

        void ApplyFind(string text)
        {
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            tFind.Text = text;
            findTimer.Stop();
            ApplyFindText();
        }

        // regex: the pattern is a regular expression. exclude: hide the rows that match instead of keeping them.
        void ApplyTextFilter(string text, bool regex, bool exclude)
        {
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            bRegex.Checked = regex;
            bExcl.Checked = exclude;
            tFilter.Text = text;
            filterTimer.Stop();
            ApplyFilterText();
        }

        void ApplyComponentFilter(string name)
        {
            compName = name;
            UpdateCompButton();
            RebuildView(false);
        }

        void ApplyThreadFilter(int thread)
        {
            threadF = thread;
            suppress = true;
            tThread.Text = thread.ToString(CultureInfo.InvariantCulture);
            tThread.Invalid = false;
            suppress = false;
            RebuildView(false);
        }

        // types: the levels to keep as a bit set, 1 information, 2 warnings, 4 errors.
        void ApplyLevelFilter(int levels)
        {
            types = levels;
            SyncChips();
            RebuildView(false);
        }

        void ApplyBookmarkFilter(bool on)
        {
            bmOnly = on;
            RefreshMarks();
            RebuildView(false);
        }

        // -1 ends it, 0 any highlighted row, k the k-th highlight rule that is on (1-based).
        void ApplyHighlightFilter(int rule)
        {
            hlFilter = rule < 0 ? -1 : rule;
            UpdateHlButton();
            RebuildView(false);
        }

        // 0 This problem, 1 Errors, 2 All.
        void SelectTab(int tab)
        {
            if (tab == 1) ApplyLevelFilter(4);
            else ApplyLevelFilter(7);
        }

        void SelectProblem(string id)
        {
        }

        void ShowStartPage()
        {
            ShowWelcome();
        }

        void ShotDiagnosis(string page)
        {
        }

        void ToggleDiagnosis()
        {
            ToggleStoryShown();
        }

        void CopyDiagnosis()
        {
            CopyStory();
        }

        // ---------- the old window: what its code still asks of the files that changed ----------

        ContextMenuStrip OpenMenu()
        {
            return MainMenu();
        }

        // Made-up recent entries, for the Home and Recent pages of the new layout.
        void ShotRecentData()
        {
            try
            {
                string[] all = Demo.Write();
                string[] cm = Demo.CmPaths(all);
                List<RecentEntry> list = new List<RecentEntry>();
                RecentEntry merged = new RecentEntry();
                merged.Paths = cm;
                merged.Pinned = true;
                RecentEntry cbs = new RecentEntry();
                cbs.Paths = new string[] { Array.Find(all, delegate (string p) { return Path.GetFileName(p) == "CBS.log"; }) };
                RecentEntry app = new RecentEntry();
                app.Paths = new string[] { "evt:Application" };
                RecentEntry one = new RecentEntry();
                one.Paths = new string[] { cm[0] };
                list.Add(one);
                list.Add(merged);
                list.Add(cbs);
                list.Add(app);
                shotRecent = list;
            }
            catch (Exception) { shotRecent = new List<RecentEntry>(); }
            localLocations = DemoLocations();
        }


        void ShowWelcome()
        {
            if (newLayout) { ShowPlace(ShellPlaces.Home, null, true); return; }
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            if (st.Sources.Count > 0 && !loading) { homeMode = true; ShowStart(); }
        }

        void UpdateSubtitle()
        {
            if (newLayout && topBar != null) topBar.SetCrumb(Breadcrumb.For(demoMode, Demo.Computer, OpenPaths(), cmp != null ? cmp.NameA : null, cmp != null ? cmp.NameB : null));
            if (cmp != null) { header.Subtitle = "Comparing " + cmp.NameA + " with " + cmp.NameB; return; }
            header.Subtitle = HeaderText.Subtitle(demoMode, Demo.Computer, OpenPaths());
        }

        void SetEntriesChip()
        {
            cEntries.Value = viewCount.ToString("N0");
            cEntries.Label = viewCount == st.Count ? "Entries" : "of " + st.Count.ToString("N0") + " entries";
            cEntries.Fit();
            cEntries.Invalidate();
        }

        ContextMenuStrip MoreMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            foreach (FlatButton b in header.Folded)
            {
                FlatButton button = b;
                string text = string.IsNullOrEmpty(b.Text) ? "Theme" : b.Text;
                string tip = tips.GetToolTip(b);
                if (b.Name == HeaderFold.Save)
                {
                    ToolStripMenuItem save = Menus.Sub(m, "Save");
                    StyleSub(save, m);
                    FillSave(save.DropDown);
                    continue;
                }
                if (b.Name == HeaderFold.Views)
                {
                    ToolStripMenuItem vm = Menus.Sub(m, "Views");
                    StyleSub(vm, m);
                    FillViews(vm.DropDown);
                    continue;
                }
                ToolStripMenuItem mi = Menus.Add(m, text, delegate { button.PerformClick(); });
                mi.Checked = b.Checked && (b.Name == HeaderFold.Live || b.Name == HeaderFold.Watch);
                mi.Enabled = b.Enabled;
                if (b.Name == HeaderFold.Live || b.Name == HeaderFold.Watch) m.ShowCheckMargin = true;
                if (!string.IsNullOrEmpty(tip)) mi.ToolTipText = tip;
            }
            return m;
        }

        // ---------- a search box, since the old window has none ----------

        sealed class StubPalette
        {
            public bool IsOpen;
            public Action Close;
            public void Dismiss() { if (Close != null) Close(); }
        }

        void OpenPalette(string text)
        {
            if (!palette.IsOpen) ShowStubSearch(text, false);
        }

        StubPalette palette = new StubPalette();
        TextBox stubSearch;

        void BuildPalette()
        {
            palette.Close = CloseStub;
            stubSearch = new TextBox();
            stubSearch.Visible = false;
            stubSearch.Font = new Font(Fonts.Ui.FontFamily, 11f);
            stubSearch.TextChanged += delegate { if (palette.IsOpen) SearchTextChanged(stubSearch.Text); };
            stubSearch.KeyDown += delegate (object sender, KeyEventArgs e)
            {
                bool handled = false;
                SearchKey(e.KeyData, ref handled);
                if (handled) e.Handled = e.SuppressKeyPress = true;
            };
            stubSearch.LostFocus += delegate { CloseStub(); };
            Controls.Add(stubSearch);
        }

        void CloseStub()
        {
            if (!palette.IsOpen) return;
            palette.IsOpen = false;
            stubSearch.Visible = false;
            SearchClosed();
        }

        void TogglePalette()
        {
            if (palette.IsOpen) { CloseStub(); return; }
            ShowStubSearch("", true);
        }

        void ShowStubSearch(string text, bool commandsFirst)
        {
            stubSearch.Text = text;
            stubSearch.Width = Dpi.S(420);
            stubSearch.Location = new Point((ClientSize.Width - stubSearch.Width) / 2, Dpi.S(70));
            stubSearch.Visible = true;
            stubSearch.BringToFront();
            palette.IsOpen = true;
            stubSearch.Focus();
            SearchOpened(text, commandsFirst);
        }

        bool PaletteKey(Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.P) || keyData == Keys.Escape) { CloseStub(); return true; }
            return false;
        }

        partial void ShotSearchText(string text)
        {
            if (stubSearch == null) return;
            ShowStubSearch(text, false);
        }

        partial void FocusSearchBox()
        {
            if (!palette.IsOpen) ShowStubSearch("", true);
        }
    }

    // The start page of 3.x asked for these; the window of 3.x still wires them.
    public sealed partial class StartPage
    {
#pragma warning disable 67
        public event EventHandler FollowRequested, CollectRequested, TryNewLayout;
        public event Action<string[]> CompareRequested;
        public event Action<LogLocation> OpenLocation;
#pragma warning restore 67
        public bool TryShown;

        public void SetLocations(List<LogLocation> list)
        {
        }
    }
}

namespace LogVice
{
    // Set by the 3.x window: whether the shortcuts page lists the keys of its sidebar. Not used any more.
    public sealed partial class AboutForm
    {
        public static bool LayoutKeys;
    }
}
