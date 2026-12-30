namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Windows.Forms;

    // A card of the Home page: a rounded surface that holds its own children and passes the wheel on to the page.
    public abstract class HomeCard : FluentControl, IScrollHost
    {
        protected const int Pad = 18;

        protected HomeCard()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public abstract int Measure(int width);

        public void ScrollBy(int delta)
        {
            IScrollHost h = Parent as IScrollHost;
            if (h != null) h.ScrollBy(delta);
        }

        protected void Surface2(Graphics g)
        {
            g.Clear(Surface);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Draw.Fill(g, r, Dpi.F(8), theme.Card);
            Draw.Stroke(g, r, Dpi.F(8), theme.Divider, 1f);
        }

        protected void Label(Graphics g, string text, int x, int y, int w)
        {
            Draw.Text(g, text, Fonts.SmallSemibold, new Rectangle(x, y, w, Fonts.SmallSemibold.Height + 2), theme.Text3, Draw.Line);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (Control c in Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
        }
    }

    // What is open now: the files, where they are, the counts, and the buttons that go on from here.
    public sealed class OpenNowCard : HomeCard
    {
        HomeModel m = new HomeModel();
        readonly FlatButton bGo = new FlatButton("Go to the logs  Alt+2", Glyph.None);
        readonly FlatButton bReload = new FlatButton("Reload", Glyph.Reload);
        readonly FlatButton bSave = new FlatButton("Save\u2026", Glyph.Save);
        public event EventHandler GoRequested, ReloadRequested, SaveRequested;

        public OpenNowCard()
        {
            bGo.Primary = true;
            bReload.Outline = true;
            bSave.Outline = true;
            bGo.Click += delegate { if (GoRequested != null) GoRequested(this, EventArgs.Empty); };
            bReload.Click += delegate { if (ReloadRequested != null) ReloadRequested(this, EventArgs.Empty); };
            bSave.Click += delegate { if (SaveRequested != null) SaveRequested(this, EventArgs.Empty); };
            Controls.Add(bGo);
            Controls.Add(bReload);
            Controls.Add(bSave);
        }

        public void Show(HomeModel model)
        {
            m = model;
            bReload.Enabled = !m.Loading && !m.Comparing;
            bSave.Enabled = !m.Loading && !m.Comparing;
            PerformLayout();
            Invalidate();
        }

        public override int Measure(int width)
        {
            return Dpi.S(Pad) * 2 + Fonts.SmallSemibold.Height + Dpi.S(8) + Fonts.Title.Height + Dpi.S(4) + Fonts.Small.Height + Dpi.S(12) + Fonts.Ui.Height + Dpi.S(4) + Fonts.Small.Height + Dpi.S(16) + Dpi.S(32);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int x = Dpi.S(Pad), y = Height - Dpi.S(Pad) - bGo.Height;
            bGo.AutoWidth();
            bReload.AutoWidth();
            bSave.AutoWidth();
            bGo.Location = new Point(x, y);
            x = bGo.Right + Dpi.S(8);
            bReload.Location = new Point(x, y);
            x = bReload.Right + Dpi.S(8);
            bSave.Location = new Point(x, y);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Surface2(g);
            int x = Dpi.S(Pad), w = Width - x * 2, y = Dpi.S(Pad);
            Label(g, m.Loading ? "READING" : "OPEN NOW", x, y, w);
            y += Fonts.SmallSemibold.Height + Dpi.S(8);
            Draw.Text(g, m.FilesLabel, Fonts.Title, new Rectangle(x, y, w, Fonts.Title.Height + 2), theme.Text, Draw.Line);
            y += Fonts.Title.Height + Dpi.S(4);
            Draw.Text(g, m.Where, Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), theme.Text2, Draw.Line | TextFormatFlags.PathEllipsis);
            y += Fonts.Small.Height + Dpi.S(12);
            int cx = x;
            string entries = m.Entries.ToString("N0", CultureInfo.CurrentCulture) + (m.Entries == 1 ? " entry" : " entries");
            cx += Stat(g, entries, theme.Text, cx, y, Fonts.UiSemibold);
            if (m.Errors > 0) cx += Stat(g, m.Errors.ToString("N0", CultureInfo.CurrentCulture) + (m.Errors == 1 ? " error" : " errors"), theme.ErrFg, cx, y, Fonts.UiSemibold);
            if (m.Warnings > 0) cx += Stat(g, m.Warnings.ToString("N0", CultureInfo.CurrentCulture) + (m.Warnings == 1 ? " warning" : " warnings"), theme.WarnFg, cx, y, Fonts.UiSemibold);
            y += Fonts.Ui.Height + Dpi.S(4);
            Draw.Text(g, m.Span, Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), theme.Text2, Draw.Line);
        }

        static int Stat(Graphics g, string text, Color c, int x, int y, Font f)
        {
            int w = Draw.Measure(text, f).Width + 2;
            Draw.Text(g, text, f, new Rectangle(x, y, w, f.Height + 2), c, Draw.Line);
            return w + Dpi.S(18);
        }
    }

    // Nothing is open: the four ways to begin, and the two tools that start somewhere else.
    public sealed class StartCard : HomeCard
    {
        readonly WelcomeCard cCheck, cOpen, cBrowse, cFollow;
        readonly FlatButton bDemo = new FlatButton("Try with demo logs", Glyph.Rows);
        readonly FlatButton bCompare = new FlatButton("Compare two logs\u2026", Glyph.Merge);
        readonly FlatButton bCollect = new FlatButton("Collect logs for a case\u2026", Glyph.Save);
        public event EventHandler OpenRequested, BrowseRequested, FollowRequested, DemoRequested, CompareRequested, CollectRequested, CheckRequested;

        public StartCard()
        {
            cCheck = WelcomeCard.CheckPcCard();
            cOpen = new WelcomeCard(Glyph.Open, "Open a log", "Choose log files, or drop them in this window. Several files are merged by time.");
            cBrowse = new WelcomeCard(Glyph.Browse, "Browse logs", "ConfigMgr, Intune and Windows logs found on this PC, or on another computer you connect to.");
            cFollow = new WelcomeCard(Glyph.Follow, "Follow an item", "Pick an app, update or package and see every client log line about it in one timeline.");
            cOpen.Click += delegate { if (OpenRequested != null) OpenRequested(this, EventArgs.Empty); };
            cBrowse.Click += delegate { if (BrowseRequested != null) BrowseRequested(this, EventArgs.Empty); };
            cFollow.Click += delegate { if (FollowRequested != null) FollowRequested(this, EventArgs.Empty); };
            cCheck.Click += delegate { if (CheckRequested != null) CheckRequested(this, EventArgs.Empty); };
            bDemo.Outline = true;
            bDemo.Click += delegate { if (DemoRequested != null) DemoRequested(this, EventArgs.Empty); };
            bCompare.Outline = true;
            bCollect.Outline = true;
            bCompare.Click += delegate { if (CompareRequested != null) CompareRequested(this, EventArgs.Empty); };
            bCollect.Click += delegate { if (CollectRequested != null) CollectRequested(this, EventArgs.Empty); };
            foreach (Control c in new Control[] { cCheck, cOpen, cBrowse, cFollow, bDemo, bCompare, bCollect }) Controls.Add(c);
        }

        int Cols(int width)
        {
            return width >= Dpi.S(560) ? 2 : 1;
        }

        public override int Measure(int width)
        {
            int pad = Dpi.S(Pad), gap = Dpi.S(12);
            int cols = Cols(width);
            int colW = (width - pad * 2 - gap * (cols - 1)) / cols;
            WelcomeCard[] wc = { cCheck, cOpen, cBrowse, cFollow };
            int h = 0;
            for (int i = 0; i < wc.Length; i += cols)
            {
                int rowH = 0;
                for (int k = i; k < i + cols && k < wc.Length; k++) rowH = Math.Max(rowH, wc[k].Measure(colW));
                h += rowH + gap;
            }
            int x = pad, rowsH = bCompare.Height;
            foreach (FlatButton b in new FlatButton[] { bDemo, bCompare, bCollect })
            {
                b.AutoWidth();
                if (x > pad && x + b.Width > width - pad) { x = pad; rowsH += b.Height + Dpi.S(8); }
                x += b.Width + Dpi.S(8);
            }
            return pad * 2 + Fonts.SmallSemibold.Height + Dpi.S(10) + h + rowsH;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (cOpen == null || Width <= 0) return;
            int pad = Dpi.S(Pad), gap = Dpi.S(12);
            int cols = Cols(Width);
            int colW = (Width - pad * 2 - gap * (cols - 1)) / cols;
            WelcomeCard[] wc = { cCheck, cOpen, cBrowse, cFollow };
            int y = pad + Fonts.SmallSemibold.Height + Dpi.S(10);
            for (int i = 0; i < wc.Length; i += cols)
            {
                int rowH = 0;
                for (int k = i; k < i + cols && k < wc.Length; k++) rowH = Math.Max(rowH, wc[k].Measure(colW));
                for (int k = i; k < i + cols && k < wc.Length; k++) wc[k].SetBounds(pad + (k - i) * (colW + gap), y, colW, rowH);
                y += rowH + gap;
            }
            int x = pad;
            foreach (FlatButton b in new FlatButton[] { bDemo, bCompare, bCollect })
            {
                b.AutoWidth();
                if (x > pad && x + b.Width > Width - pad) { x = pad; y += b.Height + Dpi.S(8); }
                b.Location = new Point(x, y);
                x = b.Right + Dpi.S(8);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Surface2(e.Graphics);
            Label(e.Graphics, "START", Dpi.S(Pad), Dpi.S(Pad), Width - Dpi.S(Pad) * 2);
        }
    }

    // The known problems at a glance: the top three, and a way to all of them.
    public sealed class FindingsCard : HomeCard
    {
        sealed class Row : FluentControl
        {
            public string Id, Title, Tone, Count;
            public event EventHandler Chosen;

            public Row(string id, string title, string tone, string count)
            {
                Id = id;
                Title = title;
                Tone = tone;
                Count = count;
                TabStop = true;
                Cursor = Cursors.Hand;
                Height = Dpi.S(32);
            }

            protected override void OnMouseWheel(MouseEventArgs e)
            {
                IScrollHost h = Parent as IScrollHost;
                if (h != null) h.ScrollBy(e.Delta);
                base.OnMouseWheel(e);
            }

            protected override void OnClick(EventArgs e)
            {
                base.OnClick(e);
                if (Chosen != null) Chosen(this, EventArgs.Empty);
            }

            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
                base.OnKeyDown(e);
            }

            protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
            protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Surface);
                RectangleF r = new RectangleF(0, 0, Width, Height);
                if (hot || pressed) Draw.Fill(g, r, Dpi.F(5), Theme.Over(theme.Card, pressed ? theme.Pressed : theme.Hover));
                Color c = Tone == "err" ? theme.ErrFg : Tone == "warn" ? theme.WarnFg : theme.Text3;
                int d = Dpi.S(8);
                Draw.Fill(g, new RectangleF(Dpi.S(10), (Height - d) / 2f, d, d), d / 2f, c);
                int cw = Draw.Measure(Count, Fonts.UiSemibold).Width + Dpi.S(4);
                Draw.Text(g, Count, Fonts.UiSemibold, new Rectangle(Width - cw - Dpi.S(10), 0, cw, Height), theme.Text2, Draw.Line | TextFormatFlags.Right);
                Draw.Text(g, Title, Fonts.Ui, new Rectangle(Dpi.S(28), 0, Math.Max(0, Width - Dpi.S(28) - cw - Dpi.S(20)), Height), theme.Text, Draw.Line);
                if (Focused && ShowFocusCues) Draw.Stroke(g, r, Dpi.F(5), theme.Accent, Dpi.F(1.5f));
            }
        }

        HomeModel m = new HomeModel();
        readonly List<Row> rows = new List<Row>();
        readonly FlatButton bAll = new FlatButton("", Glyph.None);
        public event Action<string> RowChosen;
        public event EventHandler AllRequested;

        public FindingsCard()
        {
            bAll.Compact = true;
            bAll.Click += delegate { if (AllRequested != null) AllRequested(this, EventArgs.Empty); };
            Controls.Add(bAll);
        }

        public void Show(HomeModel model)
        {
            m = model;
            foreach (Row r in rows) { Controls.Remove(r); r.Dispose(); }
            rows.Clear();
            foreach (string[] f in m.TopFindings)
            {
                string id = f[3];
                Row r = new Row(id, f[0], f[1], f[2]);
                r.ApplyTheme(theme);
                r.Chosen += delegate { if (RowChosen != null) RowChosen(id); };
                rows.Add(r);
                Controls.Add(r);
            }
            bAll.Visible = m.FindingsTotal > 0;
            bAll.Text = "Show all " + m.FindingsTotal + (m.FindingsTotal == 1 ? " finding" : " findings") + "  Alt+3";
            bAll.AutoWidth();
            PerformLayout();
            Invalidate();
        }

        public override int Measure(int width)
        {
            int h = Dpi.S(Pad) * 2 + Fonts.SmallSemibold.Height + Dpi.S(8);
            if (rows.Count == 0) return h + Draw.WrapHeight(m.FindingsSummary, Fonts.Ui, Math.Max(Dpi.S(80), width - Dpi.S(Pad) * 2)) + Dpi.S(4);
            return h + Fonts.Small.Height + Dpi.S(8) + rows.Count * Dpi.S(34) + Dpi.S(6) + Dpi.S(28);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (bAll == null || Width <= 0) return;
            int y = Dpi.S(Pad) + Fonts.SmallSemibold.Height + Dpi.S(8) + Fonts.Small.Height + Dpi.S(8);
            foreach (Row r in rows)
            {
                r.SetBounds(Dpi.S(Pad) - Dpi.S(8), y, Width - Dpi.S(Pad) * 2 + Dpi.S(16), Dpi.S(32));
                y += Dpi.S(34);
            }
            bAll.Location = new Point(Dpi.S(Pad) - Dpi.S(8), y + Dpi.S(2));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Surface2(g);
            int x = Dpi.S(Pad), w = Width - x * 2, y = Dpi.S(Pad);
            Label(g, "FINDINGS", x, y, w);
            y += Fonts.SmallSemibold.Height + Dpi.S(8);
            if (rows.Count == 0) Draw.Text(g, m.FindingsSummary, Fonts.Ui, new Rectangle(x, y, w, Draw.WrapHeight(m.FindingsSummary, Fonts.Ui, w) + 2), theme.Text2, Draw.Wrap);
            else Draw.Text(g, m.FindingsSummary, Fonts.Small, new Rectangle(x, y, w, Fonts.Small.Height + 2), theme.Text2, Draw.Line);
        }
    }

    // Home: what is open, the findings at a glance, the recent logs, the views and the folders found on this PC.
    public sealed class HomePage : ScrollPage
    {
        readonly OpenNowCard now = new OpenNowCard();
        readonly StartCard startCard = new StartCard();
        readonly FindingsCard findings = new FindingsCard();
        readonly FlatButton bClassic = new FlatButton("Classic layout", Glyph.None);
        readonly FlatButton lRecent = new FlatButton("All recent  Alt+6", Glyph.None);
        readonly FlatButton lViews = new FlatButton("Manage views  Alt+4", Glyph.None);
        readonly FlatButton lPlaces = new FlatButton("Browse  Alt+5", Glyph.None);
        readonly ViewsStrip views = new ViewsStrip();
        readonly List<RecentRow> rows = new List<RecentRow>();
        readonly List<LocationCard> cards = new List<LocationCard>();
        readonly Func<HomeModel> build;
        readonly Func<bool> canSwitch;
        HomeModel model = new HomeModel();
        Vice.Shared.VersionChip versionChip;
        Vice.Shared.VersionBar versionBar;
        int headY, recentY, viewsY, placesY, emptyY;

        public event Action<string> Go;
        public event EventHandler OpenRequested, BrowseRequested, FollowRequested, DemoRequested, CollectRequested, CompareRequested,
            ReloadRequested, SaveRequested, ClassicRequested, CheckRequested;
        public event Action<string[]> OpenRecent;
        public event Action<RecentEntry> PinToggled;
        public event Action<SavedView> ViewChosen;
        public event Action<LogLocation> OpenLocation;
        public event Action<string> FindingChosen;

        public HomePage(Func<HomeModel> build, Func<bool> canSwitch)
        {
            this.build = build;
            this.canSwitch = canSwitch;
            AccessibleName = "Home";
            AccessibleRole = AccessibleRole.Pane;
            foreach (FlatButton b in new FlatButton[] { bClassic, lRecent, lViews, lPlaces }) { b.Compact = true; b.AutoWidth(); }
            bClassic.Click += delegate { if (ClassicRequested != null) ClassicRequested(this, EventArgs.Empty); };
            lRecent.Click += delegate { Raise("recent"); };
            lViews.Click += delegate { Raise("views"); };
            lPlaces.Click += delegate { Raise("browse"); };
            now.GoRequested += delegate { Raise("logs"); };
            now.ReloadRequested += delegate { if (ReloadRequested != null) ReloadRequested(this, EventArgs.Empty); };
            now.SaveRequested += delegate { if (SaveRequested != null) SaveRequested(this, EventArgs.Empty); };
            startCard.CheckRequested += delegate { if (CheckRequested != null) CheckRequested(this, EventArgs.Empty); };
            startCard.OpenRequested += delegate { if (OpenRequested != null) OpenRequested(this, EventArgs.Empty); };
            startCard.BrowseRequested += delegate { if (BrowseRequested != null) BrowseRequested(this, EventArgs.Empty); };
            startCard.FollowRequested += delegate { if (FollowRequested != null) FollowRequested(this, EventArgs.Empty); };
            startCard.DemoRequested += delegate { if (DemoRequested != null) DemoRequested(this, EventArgs.Empty); };
            startCard.CompareRequested += delegate { if (CompareRequested != null) CompareRequested(this, EventArgs.Empty); };
            startCard.CollectRequested += delegate { if (CollectRequested != null) CollectRequested(this, EventArgs.Empty); };
            findings.RowChosen += delegate (string id) { if (FindingChosen != null) FindingChosen(id); };
            findings.AllRequested += delegate { Raise("findings"); };
            views.ShowLabel = false;
            views.Chosen += delegate (SavedView v) { if (ViewChosen != null) ViewChosen(v); };
            foreach (Control c in new Control[] { bClassic, lRecent, lViews, lPlaces, now, startCard, findings, views }) Controls.Add(c);
            Track(this);
            foreach (Control c in Controls) Track(c);
        }

        void Raise(string id)
        {
            if (Go != null) Go(id);
        }

        // The version chip after the heading and the bar for a newer release under it. Set once by the window.
        public void SetVersion(Vice.Shared.VersionChip chip, Vice.Shared.VersionBar bar)
        {
            if (versionChip != null || chip == null || bar == null) return;
            versionChip = chip;
            versionBar = bar;
            chip.Relayout += delegate { PerformLayout(); };
            bar.Relayout += delegate { PerformLayout(); };
            Controls.Add(chip);
            Controls.Add(bar);
            Track(chip);
            Track(bar);
            PerformLayout();
        }

        public override string Id { get { return ShellPlaces.Home; } }
        public override string Title { get { return "Home"; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            ScrollY = 0;
            RefreshPage();
        }

        public override void RefreshPage()
        {
            model = build();
            SuspendLayout();
            bClassic.Visible = canSwitch();
            now.Visible = model.HasLogs;
            findings.Visible = model.HasLogs;
            startCard.Visible = !model.HasLogs;
            now.Show(model);
            findings.Show(model);
            RefillRecent();
            views.SetViews(model.Views, true);
            views.ApplyTheme(Theme);
            Track(views);
            foreach (Control b in views.Buttons) Track(b);
            RefillPlaces();
            ResumeLayout(true);
            PerformLayout();
            Invalidate();
        }

        void RefillRecent()
        {
            foreach (RecentRow r in rows) { Controls.Remove(r); r.Dispose(); }
            rows.Clear();
            foreach (RecentEntry entry in model.Recent)
            {
                RecentRow row = new RecentRow(entry);
                row.ApplyTheme(Theme);
                RecentEntry en = entry;
                row.Click += delegate { if (OpenRecent != null) OpenRecent(en.Paths); };
                row.PinClicked += delegate { if (PinToggled != null) PinToggled(en); };
                rows.Add(row);
                Controls.Add(row);
                Track(row);
            }
        }

        void RefillPlaces()
        {
            foreach (LocationCard c in cards) { Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            foreach (LogLocation l in model.Places)
            {
                LocationCard card = new LocationCard(l);
                card.ApplyTheme(Theme);
                LogLocation loc = l;
                card.Click += delegate { if (OpenLocation != null) OpenLocation(loc); };
                cards.Add(card);
                Controls.Add(card);
                Track(card);
            }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (Control c in Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            if (versionChip != null) { versionChip.Invalidate(); versionBar.Invalidate(); }
        }

        // The page is what it is: nothing more to set for a screenshot.
        public override void Shot(ShotRequest r)
        {
            RefreshPage();
        }

        public override void FocusFirst()
        {
            if (startCard.Visible) startCard.Focus();
            else now.Focus();
        }

        protected override int LayoutContent()
        {
            int W = Width;
            int cw = Math.Min(W - Dpi.S(48), Dpi.S(1080));
            if (cw < Dpi.S(280)) cw = Math.Max(Dpi.S(100), W - Dpi.S(24));
            int x0 = (W - cw) / 2, gap = Dpi.S(16);
            int y = Dpi.S(20) - ScrollY;
            headY = y;
            bClassic.Location = new Point(x0 + cw - bClassic.Width, y + (Fonts.Title.Height - bClassic.Height) / 2 + Dpi.S(2));
            if (versionChip != null)
            {
                Size cs = versionChip.Measure();
                int tw = TextRenderer.MeasureText("Home", Fonts.Title, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                int cx = Math.Min(x0 + tw + Dpi.S(12), bClassic.Left - Dpi.S(8) - cs.Width);
                versionChip.SetBounds(cx, headY + (Fonts.Title.Height - cs.Height) / 2 + Dpi.S(1), cs.Width, cs.Height);
            }
            y += Fonts.Title.Height + Dpi.S(18);
            if (versionBar != null && versionBar.Wanted)
            {
                int vch = versionBar.Measure(cw);
                versionBar.SetBounds(x0, y, cw, vch);
                y += vch + gap;
            }
            if (model.HasLogs)
            {
                bool two = W >= Dpi.S(900);
                if (two)
                {
                    int lw = (cw - gap) * 58 / 100, rw = cw - gap - lw;
                    int h = Math.Max(now.Measure(lw), findings.Measure(rw));
                    now.SetBounds(x0, y, lw, h);
                    findings.SetBounds(x0 + lw + gap, y, rw, h);
                    y += h;
                }
                else
                {
                    int h1 = now.Measure(cw);
                    now.SetBounds(x0, y, cw, h1);
                    y += h1 + gap;
                    int h2 = findings.Measure(cw);
                    findings.SetBounds(x0, y, cw, h2);
                    y += h2;
                }
            }
            else
            {
                int h = startCard.Measure(cw);
                startCard.SetBounds(x0, y, cw, h);
                y += h;
            }
            y += Dpi.S(28);
            recentY = y;
            lRecent.Location = new Point(x0 + cw - lRecent.Width, y - Dpi.S(2));
            y += Dpi.S(30);
            emptyY = y;
            foreach (RecentRow r in rows)
            {
                r.SetBounds(x0 - Dpi.S(10), y, cw + Dpi.S(20), Dpi.S(38));
                y += Dpi.S(38);
            }
            if (rows.Count == 0) y += Fonts.Ui.Height + Dpi.S(8);
            y += Dpi.S(22);
            viewsY = y;
            lViews.Location = new Point(x0 + cw - lViews.Width, y - Dpi.S(2));
            y += Dpi.S(30);
            int vh = views.Measure(cw);
            views.SetBounds(x0, y, cw, Math.Max(vh, 1));
            y += vh + Dpi.S(22);
            placesY = y;
            lPlaces.Location = new Point(x0 + cw - lPlaces.Width, y - Dpi.S(2));
            lPlaces.Visible = cards.Count > 0;
            y += Dpi.S(30);
            int cols = cw >= Dpi.S(560) ? 2 : 1, cardH = Dpi.S(62), cg = Dpi.S(12);
            int colW = (cw - cg * (cols - 1)) / cols;
            for (int i = 0; i < cards.Count; i++) cards[i].SetBounds(x0 + (i % cols) * (colW + cg), y + (i / cols) * (cardH + cg), colW, cardH);
            int cardRows = (cards.Count + cols - 1) / cols;
            y += cards.Count > 0 ? cardRows * (cardH + cg) - cg : Fonts.Ui.Height + Dpi.S(8);
            y += Dpi.S(28);
            return y + ScrollY;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int W = Width;
            int cw = Math.Min(W - Dpi.S(48), Dpi.S(1080));
            if (cw < Dpi.S(280)) cw = Math.Max(Dpi.S(100), W - Dpi.S(24));
            int x0 = (W - cw) / 2;
            Draw.Text(g, "Home", Fonts.Title, new Rectangle(x0, headY, cw / 2, Fonts.Title.Height + 2), Theme.Text, Draw.Line);
            Section(g, "RECENT", x0, recentY);
            if (rows.Count == 0)
                Draw.Text(g, "Nothing opened yet. The logs you open are listed here, and you can pin the ones you come back to.", Fonts.Ui, new Rectangle(x0, emptyY, cw, Fonts.Ui.Height + 2), Theme.Text2, Draw.Line);
            Section(g, "VIEWS", x0, viewsY);
            if (cards.Count > 0) Section(g, "ON THIS PC", x0, placesY);
            PaintScrollBar(g);
        }

        void Section(Graphics g, string text, int x, int y)
        {
            Draw.Text(g, text, Fonts.SmallSemibold, new Rectangle(x, y, Dpi.S(300), Fonts.SmallSemibold.Height + 2), Theme.Text3, Draw.Line);
        }
    }

    public sealed partial class MainForm
    {
        // The recent list: made-up in a screenshot, else the saved one.
        List<RecentEntry> RecentNow()
        {
            if (shotRecent != null) return shotRecent;
            if (Program.Options.Shot != null) return new List<RecentEntry>();
            return Settings.RecentEntries();
        }

        List<RecentEntry> shotRecent;

        IShellPage MakeHomePage()
        {
            HomePage p = new HomePage(HomeModelNow, delegate { return LayoutChoice.CanSwitch(layoutPolicy); });
            p.SetVersion(NewVersionChip(), NewVersionBar());
            p.Go += delegate (string id) { ShowPlace(id, null, true); };
            p.OpenRequested += delegate { PickFiles(false, null); };
            p.CheckRequested += delegate { CheckThisPc(); };
            p.BrowseRequested += delegate { ShowPlace(ShellPlaces.Browse, null, true); };
            p.FollowRequested += delegate { FollowItemDialog(null); };
            p.DemoRequested += delegate { OpenDemo(); };
            p.CollectRequested += delegate { ShowCollect(null); };
            p.CompareRequested += delegate { ShowCompare(null); };
            p.ReloadRequested += delegate { Reload(); };
            p.SaveRequested += delegate { SaveMenu().Show(p, p.PointToClient(Cursor.Position)); };
            p.ClassicRequested += delegate { SetLayoutLater(false, true); };
            p.OpenRecent += delegate (string[] paths) { OpenAny(paths, false); };
            p.PinToggled += delegate (RecentEntry en) { Settings.PinRecent(en.Paths, !en.Pinned); RefreshRecent(); p.RefreshPage(); };
            p.ViewChosen += delegate (SavedView v) { OpenView(v); };
            p.OpenLocation += delegate (LogLocation l) { OpenBrowse(l); };
            p.FindingChosen += delegate (string id)
            {
                ShowPlace(ShellPlaces.Findings, null, true);
                if (fdPanel != null && fdInPage) fdPanel.Reveal(id);
            };
            return p;
        }

        // What the Home page shows, read from the window now.
        HomeModel HomeModelNow()
        {
            HomeModel m = new HomeModel();
            m.HasLogs = st.Sources.Count > 0 || loading || cmp != null;
            m.Loading = loading;
            m.Comparing = cmp != null;
            m.Live = bLive != null && bLive.Checked;
            m.Watching = watching;
            if (m.HasLogs)
            {
                string[] paths = OpenPaths();
                if (cmp != null) m.FilesLabel = "Comparing " + cmp.NameA + " with " + cmp.NameB;
                else if (loading && paths.Length == 0) m.FilesLabel = "Reading\u2026";
                else
                {
                    string first = st.Sources.Count > 0 ? st.Sources[0].Name : "";
                    int more = st.Sources.Count - 1;
                    m.FilesLabel = first + (more > 0 ? " + " + more + " more, merged by time" : "");
                }
                List<CrumbPart> parts = Breadcrumb.For(demoMode, Demo.Computer, paths, cmp != null ? cmp.NameA : null, cmp != null ? cmp.NameB : null);
                List<string> where = new List<string>();
                foreach (CrumbPart p in parts) if (p.Kind == "pc" || p.Kind == "folder") where.Add(p.Text);
                m.Where = string.Join(" \u00B7 ", where.ToArray());
                m.Entries = st.Count;
                m.Errors = st.SevCount[3];
                m.Warnings = st.SevCount[2];
                m.Span = SpanText(m.Live, m.Watching, m.Loading);
                bool fOn = FindingsOn && st.Sources.Count > 0 && !loading && cmp == null;
                m.FindingsTotal = fOn ? fdResult.Items.Count : 0;
                if (!FindingsOn) m.FindingsSummary = "Known problems are turned off. Settings > Reading has the switch.";
                else if (cmp != null) m.FindingsSummary = "Findings are not looked for while two logs are compared.";
                else if (loading || fdBusy > 0) m.FindingsSummary = "Looking for known problems\u2026";
                else if (!fdResult.Any) m.FindingsSummary = "No known problems found in the open logs.";
                else m.FindingsSummary = fdResult.KindsSummary();
                if (fOn)
                {
                    foreach (Finding f in fdResult.Items)
                    {
                        if (m.TopFindings.Count >= 3) break;
                        int tone = FindingLook.Tone(f.Rule.Severity);
                        m.TopFindings.Add(new string[] { f.Rule.Title, tone == 2 ? "err" : tone == 1 ? "warn" : "info", f.Rows.Length.ToString("N0", CultureInfo.CurrentCulture), f.Rule.Id });
                    }
                }
            }
            List<RecentEntry> recent = RecentList.Ordered(RecentNow());
            for (int i = 0; i < recent.Count && i < 6; i++) m.Recent.Add(recent[i]);
            List<SavedView> all = viewStore.All();
            for (int i = 0; i < all.Count && i < 9; i++) m.Views.Add(all[i]);
            List<LogLocation> locs = Program.Options.Shot != null ? DemoLocations() : localLocations;
            if (locs != null) for (int i = 0; i < locs.Count && m.Places.Count < 4; i++) m.Places.Add(locs[i]);
            return m;
        }

        // "24 Nov 21:02 to 23:48 \u00B7 Live on \u00B7 Watching".
        string SpanText(bool live, bool watch, bool reading)
        {
            long lo = long.MaxValue, hi = long.MinValue;
            for (int i = 0; i < st.Count; i++)
            {
                long t = st.Time[i];
                if (t == Store.NoTime) continue;
                if (t < lo) lo = t;
                if (t > hi) hi = t;
            }
            List<string> parts = new List<string>();
            if (hi >= lo && lo != long.MaxValue)
            {
                DateTime a = new DateTime(lo), b = new DateTime(hi);
                // Over two years the dates say which.
                string date = a.Year != b.Year ? "d MMM yyyy HH:mm" : "d MMM HH:mm";
                string from = a.ToString(date, CultureInfo.InvariantCulture);
                string to = a.Date == b.Date ? b.ToString("HH:mm", CultureInfo.InvariantCulture) : b.ToString(date, CultureInfo.InvariantCulture);
                parts.Add(from + " to " + to);
            }
            if (reading) parts.Add("Still reading");
            parts.Add(live ? "Live on" : "Live paused");
            if (watch) parts.Add("Watching");
            return string.Join(" \u00B7 ", parts.ToArray());
        }
    }
}
