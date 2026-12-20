namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // How the start page lays out, without a window: the width of the column, how many cards sit in a row, and whether the
    // recent rows still show where the logs are.
    public static class StartLayout
    {
        // Below this the three cards stand one under the other.
        public const int StackBelow = 760;
        // Below this the recent rows show only the name.
        public const int NamesOnlyBelow = 820;

        public static int ColumnWidth(int width, int scale100)
        {
            int cw = Math.Min(900 * scale100 / 100, width - 64 * scale100 / 100);
            if (cw < 200 * scale100 / 100) cw = Math.Max(0, width - 32 * scale100 / 100);
            return cw;
        }

        // Three cards in a row, or one per row. width and the limits are in device pixels at the same scale (100 = 100%).
        public static int CardColumns(int width, int scale100)
        {
            return width >= StackBelow * scale100 / 100 ? 3 : 1;
        }

        public static bool ShowWhere(int width, int scale100)
        {
            return width >= NamesOnlyBelow * scale100 / 100;
        }
    }

    // The page shown when nothing is open, and for Start: the name and version, three big ways to begin, and the recent logs.
    // Follow, Compare, Collect, the views and the folders found here moved to the "..." menu and to Browse.
    public sealed partial class StartPage : FluentControl, IScrollHost
    {
        public const string HeadTitle = "LogVice";
        public const string HeadDesc = "Read ConfigMgr, Intune and Windows logs. They are opened read-only and stay on this computer.";
        public const int MaxRecent = 8;

        readonly WelcomeHead head = new WelcomeHead(HeadTitle, HeadDesc);
        Vice.Shared.VersionChip versionChip;
        Vice.Shared.VersionBar versionBar;
        readonly WelcomeCard cOpen, cBrowse, cLook;
        public readonly FlatButton ResumeButton;
        readonly FlatButton bClear;
        // The question about usage data. Null when it is not asked.
        UsagePrompt usage;
        readonly List<RecentRow> rows = new List<RecentRow>();
        List<RecentEntry> allRecent = new List<RecentEntry>();
        public event Action<string[]> OpenRecent;
        public event Action<RecentEntry> PinToggled, RecentRemoved;
        public event EventHandler OpenRequested, BrowseRequested, DemoRequested, ResumeRequested;
        // The menu of a recent row also offers these two when the window listens: add the logs to the open ones, and
        // compare them with others.
        public event Action<string[]> MergeRecent, CompareRecent;
        int recentY, emptyY, contentH, scrollY;
        bool hasResume;

        public StartPage()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AllowDrop = true;
            AccessibleName = "Start page";
            cOpen = new WelcomeCard(Glyph.Open, "Open logs", "Choose log files, or drop them in this window. Several files are merged by time.");
            cOpen.Hint = "Ctrl+O";
            cBrowse = new WelcomeCard(Glyph.Browse, "Browse this PC", "ConfigMgr, Intune and Windows logs found here, or on another computer you connect to.");
            cBrowse.Hint = "Ctrl+B";
            cLook = new WelcomeCard(Glyph.Rows, "Look around", "Open made-up ConfigMgr and Intune logs from a made-up laptop. Nothing on this PC is read.");
            cOpen.AccessibleName = "Open logs";
            cBrowse.AccessibleName = "Browse this PC";
            cLook.AccessibleName = "Look around";
            cOpen.Click += delegate { if (OpenRequested != null) OpenRequested(this, EventArgs.Empty); };
            cBrowse.Click += delegate { if (BrowseRequested != null) BrowseRequested(this, EventArgs.Empty); };
            cLook.Click += delegate { if (DemoRequested != null) DemoRequested(this, EventArgs.Empty); };
            ResumeButton = new FlatButton("Back to the log", Glyph.Back);
            ResumeButton.Outline = true;
            ResumeButton.Visible = false;
            ResumeButton.Click += delegate { if (ResumeRequested != null) ResumeRequested(this, EventArgs.Empty); };
            bClear = new FlatButton("Clear", Glyph.Close);
            bClear.Outline = true;
            bClear.AccessibleName = "Clear the recent list";
            bClear.Click += delegate { ClearRecent(); };
            Controls.Add(head);
            Controls.Add(cOpen);
            Controls.Add(cBrowse);
            Controls.Add(cLook);
            Controls.Add(ResumeButton);
            Controls.Add(bClear);
            if (Telemetry.CanAsk) AddUsageQuestion();
            ThemedScroll.Attach(this, new PageScroll(this), delegate { return theme; });
        }

        // The version chip after the title and the bar for a newer release under it. Set once by the window.
        public void SetVersion(Vice.Shared.VersionChip chip, Vice.Shared.VersionBar bar)
        {
            if (versionChip != null || chip == null || bar == null) return;
            versionChip = chip;
            versionBar = bar;
            chip.Relayout += delegate { PerformLayout(); };
            bar.Relayout += delegate { PerformLayout(); };
            Controls.Add(chip);
            Controls.Add(bar);
            PerformLayout();
        }

        // Asked once: either answer hides it for good.
        void AddUsageQuestion()
        {
            usage = new UsagePrompt();
            usage.TurnedOn += delegate { Telemetry.Data.SetOn(true); RemoveUsageQuestion(); };
            usage.Declined += delegate { Telemetry.Data.SetOn(false); RemoveUsageQuestion(); };
            usage.WhatRequested += delegate
            {
                using (UsageForm f = new UsageForm(theme, Telemetry.Data, Telemetry.ShotDemo ? UsageData.SampleId : null)) f.ShowDialog(FindForm());
            };
            usage.ApplyTheme(theme);
            Controls.Add(usage);
        }

        void RemoveUsageQuestion()
        {
            if (usage == null) return;
            Controls.Remove(usage);
            usage.Dispose();
            usage = null;
            PerformLayout();
            Invalidate();
        }

        public void SetResume(string label)
        {
            hasResume = !string.IsNullOrEmpty(label);
            if (!hasResume)
            {
                ResumeButton.Visible = false;
            }
            else
            {
                if (label.Length > 44) label = label.Substring(0, 43) + "\u2026";
                ResumeButton.Text = "Back to " + label;
                ResumeButton.Visible = true;
            }
            PerformLayout();
            Invalidate();
        }

        // Where the start page is scrolled to, for the themed scroll bar.
        sealed class PageScroll : IScrollSource
        {
            readonly StartPage page;
            public PageScroll(StartPage page) { this.page = page; }
            public int ScrollView { get { return page.Height; } }
            public int ScrollContent { get { return page.contentH; } }
            public int ScrollPos { get { return page.scrollY; } }
            public bool ScrollShown { get { return page.Visible; } }
            public void ScrollTo(int pos) { page.ScrollToPos(pos); }
        }

        void ScrollToPos(int pos)
        {
            int n = Math.Max(0, Math.Min(Math.Max(0, contentH - Height), pos));
            if (n == scrollY) return;
            scrollY = n;
            PerformLayout();
        }

        public void ScrollBy(int delta)
        {
            int max = Math.Max(0, contentH - Height);
            int n = Math.Max(0, Math.Min(max, scrollY - delta / 120 * Dpi.S(60)));
            if (n == scrollY) return;
            scrollY = n;
            PerformLayout();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            ScrollBy(e.Delta);
            base.OnMouseWheel(e);
        }

        public void SetRecent(List<RecentEntry> list)
        {
            allRecent = RecentList.Ordered(list ?? new List<RecentEntry>());
            List<string> paths = new List<string>();
            foreach (RecentEntry e in allRecent) paths.AddRange(e.Paths);
            RecentCheck.Check(paths);
            Refill();
        }

        // The background check has new results.
        public void UpdateFound()
        {
            foreach (RecentRow r in rows) r.UpdateFound();
        }

        // Clear removes the entries that are not pinned, as Settings > Data and privacy does.
        void ClearRecent()
        {
            Settings.ClearRecent();
            RecentCheck.Reset();
            SetRecent(Settings.RecentEntries());
        }

        void Refill()
        {
            SuspendLayout();
            foreach (RecentRow r in rows) { Controls.Remove(r); r.Dispose(); }
            rows.Clear();
            int n = 0;
            foreach (RecentEntry entry in allRecent)
            {
                if (n++ >= MaxRecent) break;
                RecentRow row = new RecentRow(entry);
                row.ApplyTheme(theme);
                row.AccessibleName = entry.Label + (entry.Pinned ? ", pinned" : "");
                row.ShowWhere = StartLayout.ShowWhere(Width, Scale100);
                RecentEntry en = entry;
                row.Click += delegate { if (OpenRecent != null) OpenRecent(en.Paths); };
                row.PinClicked += delegate { if (PinToggled != null) PinToggled(en); };
                row.MenuRequested += delegate { ShowRowMenu(en); };
                rows.Add(row);
                Controls.Add(row);
            }
            bClear.Visible = allRecent.Count > 0;
            ResumeLayout(true);
            PerformLayout();
            Invalidate();
        }

        void ShowRowMenu(RecentEntry en)
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Open", delegate { if (OpenRecent != null) OpenRecent(en.Paths); });
            bool session = en.Paths.Length == 1 && Session.IsSessionFile(en.Paths[0]);
            if (MergeRecent != null && !session) Menus.Add(m, "Merge in", delegate { MergeRecent(en.Paths); });
            Menus.Add(m, en.Pinned ? "Unpin" : "Pin to the top", delegate { if (PinToggled != null) PinToggled(en); });
            if (CompareRecent != null && !session) Menus.Add(m, "Compare with\u2026", delegate { CompareRecent(en.Paths); });
            Menus.Add(m, "Copy the paths", delegate { Menus.Copy(string.Join("\r\n", en.Paths)); });
            Menus.Separator(m);
            Menus.Add(m, "Remove from the list", delegate { if (RecentRemoved != null) RecentRemoved(en); });
            m.Show(Cursor.Position);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            BackColor = t.Bg;
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
            if (versionChip != null) { versionChip.Invalidate(); versionBar.Invalidate(); }
        }

        int Scale100
        {
            get { return Math.Max(100, (int)Math.Round(Dpi.Scale * 100)); }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (cOpen == null || Width <= 0) return;
            int cw = StartLayout.ColumnWidth(Width, Scale100);
            int x0 = (Width - cw) / 2;
            int cols = StartLayout.CardColumns(Width, Scale100);
            int gap = Dpi.S(12);
            int colW = (cw - gap * (cols - 1)) / cols;
            int headH = head.Measure(cw);
            int barH0 = versionBar != null && versionBar.Wanted ? versionBar.Measure(cw) : 0;
            int vcH = barH0 > 0 ? barH0 + Dpi.S(16) : 0;
            WelcomeCard[] wc = { cOpen, cBrowse, cLook };
            int[] heights = new int[wc.Length];
            int cardsH = 0;
            for (int i = 0; i < wc.Length; i += cols)
            {
                int h = 0;
                for (int k = i; k < i + cols && k < wc.Length; k++) h = Math.Max(h, wc[k].Measure(colW));
                for (int k = i; k < i + cols && k < wc.Length; k++) heights[k] = h;
                cardsH += h + gap;
            }
            cardsH -= gap;
            int resumeH = hasResume ? ResumeButton.Height + Dpi.S(16) : 0;
            int itemH = Dpi.S(38);
            int labelH = Fonts.SmallSemibold.Height;
            int recentHead = Math.Max(bClear.Height, labelH) + Dpi.S(8);
            int recentBody = rows.Count > 0 ? rows.Count * itemH : Fonts.Ui.Height + Dpi.S(8);
            int usageH = usage != null ? usage.Measure(cw) : 0;
            int total = headH + Dpi.S(20) + vcH + resumeH + cardsH + Dpi.S(32) + recentHead + recentBody + (usageH > 0 ? usageH + Dpi.S(28) : 0);
            contentH = total + Dpi.S(56);
            int max = Math.Max(0, contentH - Height);
            if (scrollY > max) scrollY = max;
            int y = Math.Max(Dpi.S(28), (Height - total) / 3) - scrollY;
            head.SetBounds(x0, y, cw, headH);
            if (versionChip != null)
            {
                Size cs = versionChip.Measure();
                int cx = x0 + head.TitleRight + Dpi.S(12);
                // Below 760 px the chip is not drawn: the title is enough.
                versionChip.Visible = Width >= Dpi.S(StartLayout.StackBelow);
                versionChip.SetBounds(Math.Min(cx, x0 + cw - cs.Width), y + (Fonts.Title.Height - cs.Height) / 2 + Dpi.S(1), cs.Width, cs.Height);
                versionChip.BringToFront();
            }
            y += headH + Dpi.S(20);
            if (vcH > 0)
            {
                versionBar.SetBounds(x0, y - Dpi.S(4), cw, barH0);
                y += vcH;
            }
            if (hasResume)
            {
                ResumeButton.SetBounds(x0, y, Math.Min(ResumeButton.Width, cw), ResumeButton.Height);
                y += resumeH;
            }
            for (int i = 0; i < wc.Length; i++)
            {
                int c = i % cols, r = i / cols;
                int ry = y;
                for (int k = 0; k < r * cols; k += cols) ry += heights[k] + gap;
                wc[i].SetBounds(x0 + c * (colW + gap), ry, colW, heights[i]);
            }
            y += cardsH + Dpi.S(32);
            recentY = y;
            bClear.AutoWidth();
            bClear.SetBounds(x0 + cw - bClear.Width, y - Dpi.S(4), bClear.Width, bClear.Height);
            y += recentHead;
            emptyY = y;
            bool where = StartLayout.ShowWhere(Width, Scale100);
            foreach (RecentRow r in rows)
            {
                r.ShowWhere = where;
                r.SetBounds(x0 - Dpi.S(10), y, cw + Dpi.S(20), itemH);
                y += itemH;
            }
            if (rows.Count == 0) y += recentBody;
            y += Dpi.S(28);
            if (usageH > 0) usage.SetBounds(x0, y - Dpi.S(12), cw, usageH);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int cw = StartLayout.ColumnWidth(Width, Scale100);
            int x0 = (Width - cw) / 2;
            Draw.Text(g, "Recent", Fonts.SmallSemibold, new Rectangle(x0, recentY, cw / 2, Fonts.SmallSemibold.Height + 2), theme.Text3, Draw.Line);
            if (rows.Count == 0)
                Draw.Text(g, "Nothing opened yet. The logs you open are listed here, and you can pin the ones you come back to.", Fonts.Ui, new Rectangle(x0, emptyY, cw, Fonts.Ui.Height + 2), theme.Text2, Draw.Line);
        }
    }
}
