namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;
    using Vice.Shared;

    // The mark and the name. A click goes to the start page.
    public sealed class TopBrand : FlatControl
    {
        public TopBrand()
        {
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "LogVice, the start page";
            Size = new Size(Dpi.S(124), Dpi.S(32));
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            int m = Dpi.S(26);
            Draw.AppMark(g, new RectangleF(Dpi.S(2), (Height - m) / 2f, m, m), T);
            Draw.Text(g, "LogVice", Fonts.Title, new Rectangle(Dpi.S(2) + m + Dpi.S(8), 0, Math.Max(0, Width - m - Dpi.S(12)), Height), hover ? T.Accent : T.Text, Draw.Line);
            if (Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Dpi.F(6), T.Accent, 1.5f);
        }
    }

    // The open logs in the top bar: "9 logs . CONTOSO-LT0417". A click opens the menu of the logs. While LogVice reads, the
    // pill says how far it is and has Stop in it.
    public sealed class LogsPillView : FlatControl
    {
        string text = "No logs open";
        bool clickable;
        public readonly FlatButton Stop = new FlatButton("Stop", Glyph.None);
        bool reading;

        public LogsPillView()
        {
            Cursor = Cursors.Default;
            TabStop = true;
            Height = Dpi.S(32);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "Open logs";
            Stop.Compact = true;
            Stop.Outline = true;
            Stop.Height = Dpi.S(24);
            Stop.AutoWidth();
            Stop.Visible = false;
            Stop.AccessibleName = "Stop reading";
            Controls.Add(Stop);
        }

        public string PillText
        {
            get { return text; }
        }

        public bool Reading
        {
            get { return reading; }
        }

        public void Set(string t, bool canClick, bool isReading)
        {
            if (t == text && canClick == clickable && isReading == reading) return;
            text = t;
            clickable = canClick;
            reading = isReading;
            Stop.Visible = isReading;
            Cursor = canClick ? Cursors.Hand : Cursors.Default;
            AccessibleName = t;
            AccessibleDefaultActionDescription = canClick ? "Show the open logs" : null;
            Place();
            Invalidate();
        }

        public int WantedWidth()
        {
            int w = Draw.Measure(text, Fonts.UiSemibold).Width + Dpi.S(36);
            if (clickable && !reading) w += Dpi.S(20);
            if (reading) w += Stop.Width + Dpi.S(12);
            return w;
        }

        void Place()
        {
            Stop.Location = new Point(Width - Stop.Width - Dpi.S(4), (Height - Stop.Height) / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.PushButton);
            a.ValueText = delegate { return text; };
            return a;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (clickable && (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down)) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnClick(EventArgs e)
        {
            if (!clickable) return;
            base.OnClick(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            float rad = Math.Min(Height / 2f, Dpi.F(16));
            Draw.Fill(g, r, rad, clickable && hover ? Theme.Over(T.Card, T.Hover) : T.Card);
            bool focus = Focused && ShowFocusCues;
            Draw.Stroke(g, r, rad, focus ? T.Accent : T.Divider, focus ? 1.5f : 1f);
            int right = Width - Dpi.S(14);
            if (reading) right = Stop.Left - Dpi.S(6);
            else if (clickable)
            {
                int cs = Dpi.S(12);
                Draw.Icon(g, Glyph.Chevron, new RectangleF(Width - Dpi.S(14) - cs, (Height - cs) / 2f, cs, cs), T.Text3);
                right -= Dpi.S(18);
            }
            Draw.Text(g, text, clickable || reading ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(Dpi.S(14), 0, Math.Max(0, right - Dpi.S(14)), Height), clickable || reading ? T.Text : T.Text3, Draw.Line);
        }
    }

    // The search box. It is a plain text box: what the drop-down and the keys do is the window's business, through events.
    public sealed class SearchBox : FluentControl
    {
        public const string Cue = "Search lines, codes, commands...  Ctrl+K";
        public readonly FluentTextBox Field = new FluentTextBox(Glyph.Search, Cue);
        public readonly FlatButton Prev = new FlatButton("", Glyph.Up);
        public readonly FlatButton Next = new FlatButton("", Glyph.Down);
        bool stepping;

        public event EventHandler Entered, Leave2, TextEdited;
        // Every key of the box, before it acts.
        public event KeyEventHandler KeyPressedRaw;

        public SearchBox()
        {
            Height = Dpi.S(32);
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = "Search";
            AccessibleRole = AccessibleRole.Grouping;
            Field.Dock = DockStyle.Fill;
            Field.AccessibleName = "Search lines, codes and commands";
            Field.Box.AccessibleName = "Search lines, codes and commands";
            Field.Box.GotFocus += delegate { if (Entered != null) Entered(this, EventArgs.Empty); };
            Field.Box.LostFocus += delegate { if (Leave2 != null) Leave2(this, EventArgs.Empty); };
            Field.Box.TextChanged += delegate { if (TextEdited != null) TextEdited(this, EventArgs.Empty); };
            Field.Box.KeyDown += delegate (object s, KeyEventArgs e) { if (KeyPressedRaw != null) KeyPressedRaw(this, e); };
            foreach (FlatButton b in new FlatButton[] { Prev, Next })
            {
                b.Compact = true;
                b.Width = Dpi.S(26);
                b.Height = Dpi.S(24);
                b.Visible = false;
                b.TabStop = false;
                Controls.Add(b);
            }
            Prev.AccessibleName = "Previous match";
            Next.AccessibleName = "Next match";
            Controls.Add(Field);
        }

        public override string Text
        {
            get { return Field.Text; }
            set { Field.Text = value; }
        }

        public TextBox Box
        {
            get { return Field.Box; }
        }

        public string Badge
        {
            get { return Field.Badge; }
            set { Field.Badge = value; }
        }

        public bool Invalid
        {
            get { return Field.Invalid; }
            set { Field.Invalid = value; }
        }

        public bool HasFocus
        {
            get { return Field.Box.Focused; }
        }

        // Sets the text without raising TextEdited.
        public void SetText(string t)
        {
            bool was = silent;
            silent = true;
            try { Field.Text = t ?? ""; }
            finally { silent = was; }
        }

        bool silent;

        public new bool Focus()
        {
            return Field.Box.Focus();
        }

        public void FocusAndSelect()
        {
            Field.Box.Focus();
            Field.Box.SelectAll();
        }

        // The two arrows that step through the matches show while a search is marked.
        public void ShowSteps(bool on)
        {
            if (stepping == on) return;
            stepping = on;
            Prev.Visible = Next.Visible = on;
            PlaceSteps();
        }

        void PlaceSteps()
        {
            if (stepping)
            {
                int y = (Height - Prev.Height) / 2;
                Next.Location = new Point(Width - Dpi.S(6) - Next.Width, y);
                Prev.Location = new Point(Next.Left - Prev.Width, y);
                Prev.BringToFront();
                Next.BringToFront();
                Field.Padding = new Padding(0, 0, Dpi.S(56), 0);
            }
            else Field.Padding = Padding.Empty;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceSteps();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Field.ApplyTheme(t);
            Prev.ApplyTheme(t);
            Next.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Surface);
        }
    }

    // The bar over the window: the mark, the version chip, the open logs, the search, Live, the Watch indicator and "...".
    public sealed class TopBar : Panel, IThemed
    {
        public readonly TopBrand Brand = new TopBrand();
        public readonly FlatButton Back = new FlatButton("", Glyph.Back);
        public readonly LogsPillView Pill = new LogsPillView();
        public readonly SearchBox Search = new SearchBox();
        public readonly FlatButton Live = new FlatButton("Live", Glyph.Live);
        public readonly FlatButton Watch = new FlatButton("Watch", Glyph.Watch);
        public readonly FlatButton More = new FlatButton("", Glyph.More);
        VersionChip chip;
        Theme theme = Theme.Light();
        bool placing, tiny;
        readonly ToolTip tip = new ToolTip();

        public TopBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(52);
            DoubleBuffered = true;
            AccessibleName = "Top bar";
            AccessibleRole = AccessibleRole.ToolBar;
            Back.Compact = true;
            Back.AccessibleName = "Back";
            Back.Visible = false;
            Live.Compact = true;
            Live.LiveDot = true;
            Live.Outline = true;
            Live.AccessibleName = "Live";
            Live.AutoWidth();
            Watch.Compact = true;
            Watch.Checked = true;
            Watch.Visible = false;
            Watch.AutoWidth();
            More.Compact = true;
            More.AccessibleName = "More: open, save, views, tools, settings and help";
            More.AutoWidth();
            tip.SetToolTip(Brand, "The start page (Alt+Home)");
            tip.SetToolTip(Back, "Back to the logs you had open before (Alt+Left)");
            tip.SetToolTip(Pill, "The open logs: open the folder, copy a path, merge more in, reload");
            tip.SetToolTip(Live, "Follow the files as new lines are written, or pause");
            tip.SetToolTip(Watch, "The Watch window is open (Ctrl+Shift+W)");
            tip.SetToolTip(More, "Open, save, views, tools, settings and help");
            Controls.Add(Brand);
            Controls.Add(Back);
            Controls.Add(Pill);
            Controls.Add(Search);
            Controls.Add(Live);
            Controls.Add(Watch);
            Controls.Add(More);
            Place();
        }

        public void SetChip(VersionChip c)
        {
            if (chip != null || c == null) return;
            chip = c;
            c.Relayout += delegate { Place(); };
            Controls.Add(c);
            Place();
        }

        public bool Tiny
        {
            get { return tiny; }
        }

        // The pill and the buttons follow the state of the window.
        public void SetState(string pillText, bool pillClickable, bool reading, bool hasBack, bool live, bool watching)
        {
            Pill.Set(pillText, pillClickable, reading);
            Back.Visible = hasBack;
            Watch.Visible = watching;
            string t = tiny ? "" : live ? "Live" : "Paused";
            if (Live.Checked != live) Live.Checked = live;
            if (Live.Text != t) Live.Text = t;
            Live.Invalidate();
            Place();
        }

        public void SetLiveEnabled(bool on)
        {
            Live.Enabled = on;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        public void Place()
        {
            if (placing || Width <= 0) return;
            placing = true;
            try
            {
                tiny = Narrow.Tiny(Width, Dpi.Scale);
                string live = tiny ? "" : Live.Checked ? "Live" : "Paused";
                if (Live.Text != live) { Live.Text = live; Live.AutoWidth(); }
                if (Watch.Text != (tiny ? "" : "Watch")) { Watch.Text = tiny ? "" : "Watch"; Watch.AutoWidth(); }
                int pad = Dpi.S(16), gap = Dpi.S(8);
                int cy = Height / 2;
                int x = pad;
                Brand.Location = new Point(x, cy - Brand.Height / 2);
                x = Brand.Right + Dpi.S(2);
                if (chip != null)
                {
                    bool show = !tiny;
                    chip.Visible = show;
                    if (show)
                    {
                        Size cs = chip.Measure();
                        chip.SetBounds(x, cy - cs.Height / 2, cs.Width, cs.Height);
                        x = chip.Right + gap;
                    }
                }
                else x += gap;
                if (Back.Visible)
                {
                    Back.Location = new Point(x, cy - Back.Height / 2);
                    x = Back.Right + Dpi.S(2);
                }
                int right = Width - pad;
                More.Location = new Point(right - More.Width, cy - More.Height / 2);
                right = More.Left - Dpi.S(2);
                Live.Location = new Point(right - Live.Width, cy - Live.Height / 2);
                right = Live.Left - Dpi.S(2);
                if (Watch.Visible)
                {
                    Watch.Location = new Point(right - Watch.Width, cy - Watch.Height / 2);
                    right = Watch.Left - Dpi.S(2);
                }
                right -= gap;
                int room = Math.Max(0, right - x);
                int minSearch = Dpi.S(150), minPill = Dpi.S(120);
                int pillW = Math.Min(Pill.WantedWidth(), Math.Max(minPill, room * 45 / 100));
                int searchW = Math.Min(Dpi.S(440), room - pillW - gap);
                if (searchW < minSearch)
                {
                    searchW = Math.Min(room, minSearch);
                    pillW = Math.Max(0, room - searchW - gap);
                }
                bool pillShown = pillW >= Dpi.S(90);
                Pill.Visible = pillShown;
                if (pillShown) Pill.SetBounds(x, cy - Pill.Height / 2, pillW, Pill.Height);
                int sx = pillShown ? x + pillW + gap : x;
                Search.SetBounds(sx, cy - Search.Height / 2, Math.Max(Dpi.S(80), right - sx), Search.Height);
                Invalidate();
            }
            finally { placing = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
            Pill.Stop.ApplyTheme(t);
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // The window's side of the top bar: the pill, the "..." button and the search box with its fallbacks.
    public sealed partial class MainForm
    {
        TopBar topBar;
        // Set by the argument of a seam call, which is only evaluated when the seam has a body.
        bool menuSeam, filesSeam, searchSeam;
        Timer searchTimer = new Timer();

        Control ClaimMenu(Control c) { menuSeam = true; return c; }
        Control ClaimFiles(Control c) { filesSeam = true; return c; }
        string ClaimSearch(string t) { searchSeam = true; return t; }

        void BuildTopBar()
        {
            topBar = new TopBar();
            topBar.Brand.Click += Safe.Wrap(delegate { ShowStartPage(); });
            topBar.Back.Click += Safe.Wrap(delegate { NavGo(false); });
            topBar.Live.Click += Safe.Wrap(delegate { if (!bLive.Checked) Telemetry.Count("live_on"); SetLive(!bLive.Checked); });
            topBar.Watch.Click += Safe.Wrap(delegate { ToggleWatchWindow(); });
            topBar.More.Click += Safe.Wrap(delegate { PopMainMenu(); });
            topBar.Pill.Click += Safe.Wrap(delegate { PopFilesMenu(); });
            topBar.Pill.Stop.Click += Safe.Wrap(delegate { if (loadTok != null) loadTok.State = 1; });
            topBar.Search.Entered += delegate { SearchEntered(); };
            topBar.Search.Leave2 += delegate { SearchLeft(); };
            topBar.Search.TextEdited += delegate { SearchEdited(); };
            topBar.Search.KeyPressedRaw += delegate (object s, KeyEventArgs e) { SearchKeyDown(e); };
            topBar.Search.Prev.Click += Safe.Wrap(delegate { FindStep(-1); });
            topBar.Search.Next.Click += Safe.Wrap(delegate { FindStep(1); });
            searchTimer.Interval = 250;
            searchTimer.Tick += delegate { searchTimer.Stop(); if (!searchSeam) SearchLive(); };
            bLive = topBar.Live;
        }

        // The text of the pill, and what is clickable, follow the logs.
        void SyncTopBar()
        {
            if (topBar == null) return;
            string[] paths = OpenPaths();
            int total = 0, done = 0;
            if (loading && chosenPaths != null)
            {
                total = chosenPaths.Length + partsAdded;
                done = Math.Min(total, st.Sources.Count);
            }
            string computer = Ticket.ComputerFor(paths, demoMode ? Demo.Computer : Environment.MachineName);
            string text = LogsPill.For(demoMode, Demo.Computer, paths, computer, cmp != null ? cmp.NameA : null, cmp != null ? cmp.NameB : null, done, total);
            if (cmp != null) paths = new string[] { "compare" };
            topBar.SetState(text, LogsPill.Clickable(paths, total), loading, history.CanBack || (viewKind == ViewKind.Browse), bLive.Checked, bWatch != null && bWatch.Checked);
        }

        // ---------- the "..." button and the pill ----------

        void PopMainMenu()
        {
            menuSeam = false;
            Point at = new Point(topBar.More.Width, topBar.More.Height);
            ShowMainMenu(ClaimMenu(topBar.More), at);
            if (!menuSeam) PlainMainMenu().Show(topBar.More, at, ToolStripDropDownDirection.BelowLeft);
        }

        void PopFilesMenu()
        {
            filesSeam = false;
            Point at = new Point(0, topBar.Pill.Height + Dpi.S(2));
            ShowFilesMenu(ClaimFiles(topBar.Pill), at);
            if (!filesSeam) PlainFilesMenu().Show(topBar.Pill, at);
        }

        // Until the full menu is there: every group of commands, one level deep.
        ContextMenuStrip PlainMainMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            bool has = LogsOpen;
            Menus.Add(m, "Open files\u2026", "Ctrl+O", delegate { PickFiles(false, null); });
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = has;
            Menus.Add(m, "Open session\u2026", delegate { PickSession(); });
            ToolStripMenuItem recent = Menus.Sub(m, "Recent");
            StyleSub(recent, m);
            FillRecent(recent, m);
            Menus.Add(m, "Look around with demo logs", delegate { OpenDemo(); });
            Menus.Separator(m);
            Menus.Add(m, "Start page", "Alt+Home", delegate { ShowStartPage(); });
            Menus.Add(m, "Browse this PC\u2026", "Ctrl+B", delegate { ToggleBrowse(); });
            Menus.Add(m, "Reload", "F5", delegate { Reload(); }).Enabled = has && cmp == null;
            Menus.Add(m, "Back", "Alt+Left", delegate { NavGo(false); }).Enabled = history.CanBack;
            Menus.Add(m, "Forward", "Alt+Right", delegate { NavGo(true); }).Enabled = history.CanForward;
            Menus.Separator(m);
            ToolStripMenuItem views = Menus.Sub(m, "Views");
            StyleSub(views, m);
            FillViews(views.DropDown);
            ToolStripMenuItem save = Menus.Sub(m, "Save and export");
            StyleSub(save, m);
            FillSave(save.DropDown);
            ToolStripMenuItem tools = Menus.Sub(m, "Tools");
            StyleSub(tools, m);
            Menus.Add(tools.DropDown, "Follow an item\u2026", "Ctrl+I", delegate { FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); });
            Menus.Add(tools.DropDown, "Compare two logs\u2026", delegate { ShowCompare(null); });
            Menus.Add(tools.DropDown, "Collect logs\u2026", delegate { ShowCollect(null); });
            Menus.Add(tools.DropDown, "Error lookup", "Ctrl+L", delegate { ShowLookup(null); });
            Menus.Add(m, "Watch window", "Ctrl+Shift+W", delegate { ToggleWatchWindow(); });
            Menus.Add(m, "Theme: next", delegate { CycleTheme(); });
            Menus.Add(m, "Regular expressions in search", delegate { SetRegexMode(!regexMode); }).Checked = regexMode;
            Menus.Separator(m);
            Menus.Add(m, "Settings\u2026", "Ctrl+,", delegate { OpenSettings(null); });
            Menus.Add(m, "Help\u2026", "F1", delegate { ShowHelpMenu(); });
            return m;
        }

        void ShowHelpMenu()
        {
            HelpMenu().Show(topBar.More, new Point(topBar.More.Width, topBar.More.Height), ToolStripDropDownDirection.BelowLeft);
        }

        // Until the full menu is there: the logs, and what can be done with them.
        ContextMenuStrip PlainFilesMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            int n = 0;
            foreach (LogSource s in st.Sources)
            {
                if (n++ >= 12) { Menus.Add(m, "and " + (st.Sources.Count - 12) + " more", null).Enabled = false; break; }
                Menus.Add(m, s.Name, null).Enabled = false;
            }
            if (st.Sources.Count > 0) Menus.Separator(m);
            Menus.Add(m, "Reload", "F5", delegate { Reload(); }).Enabled = LogsOpen && cmp == null;
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = LogsOpen;
            Menus.Add(m, "Save session\u2026", "Ctrl+S", delegate { SaveSession(); }).Enabled = LogsOpen;
            Menus.Add(m, "Copy the paths", delegate { Menus.Copy(string.Join("\r\n", OpenPaths())); }).Enabled = st.Sources.Count > 0;
            Menus.Add(m, "Browse this PC\u2026", "Ctrl+B", delegate { ToggleBrowse(); });
            return m;
        }

        // ---------- the search box ----------

        bool regexMode;

        bool RegexMode
        {
            get { return regexMode; }
        }

        // Regular expressions in the search text: for Find and for the text filter.
        void SetRegexMode(bool on)
        {
            if (regexMode == on) return;
            regexMode = on;
            fs.Regex = on && fs.HasText;
            if (findRx != null) ApplyFindText();
            if (fs.HasText) ApplyFilterText();
            Note(on ? "Search reads regular expressions." : "Search reads plain text.");
        }

        // Ctrl+K focuses the box and puts the best command first; Ctrl+F, Ctrl+P and a click focus it for Find.
        bool searchCommands;

        void FocusSearch(bool commands)
        {
            searchCommands = commands;
            if (viewKind != ViewKind.Logs && viewKind != ViewKind.Browse) ShowView(ViewKind.Logs);
            topBar.Search.FocusAndSelect();
        }

        void SearchEntered()
        {
            searchSeam = false;
            string t = topBar.Search.Text;
            SearchOpened(ClaimSearch(t), searchCommands);
            searchCommands = false;
        }

        void SearchLeft()
        {
            SearchClosed();
        }

        void SearchEdited()
        {
            if (suppress || topBarSilent) return;
            SearchTextChanged(topBar.Search.Text);
            if (!searchSeam)
            {
                searchTimer.Stop();
                searchTimer.Start();
            }
        }

        bool topBarSilent;

        // Without the drop-down the search box marks matches while the text is typed.
        void SearchLive()
        {
            if (!LogsOpen || viewKind != ViewKind.Logs) return;
            string t = topBar.Search.Text;
            if (t.Length > 0) Telemetry.Count("find");
            ApplyFindNow(t, false);
        }

        void SearchKeyDown(KeyEventArgs e)
        {
            Keys k = e.KeyData;
            bool handled = false;
            if (searchSeam && (k == Keys.Up || k == Keys.Down || k == Keys.Enter || k == (Keys.Control | Keys.Enter) || k == Keys.Escape || k == Keys.Tab || k == (Keys.Shift | Keys.Tab)))
            {
                SearchKey(k, ref handled);
                if (handled) { e.Handled = true; e.SuppressKeyPress = true; return; }
            }
            string text = topBar.Search.Text;
            if (k == Keys.Enter || k == (Keys.Shift | Keys.Enter))
            {
                e.Handled = e.SuppressKeyPress = true;
                if (text.Length == 0) return;
                if (!LogsOpen) { Note("Open some logs first, then search them."); return; }
                searchTimer.Stop();
                if (findRx != null && string.Equals(fs.Find, text, StringComparison.Ordinal)) FindStep(e.Shift ? -1 : 1);
                else ApplyFindNow(text, true);
            }
            else if (k == (Keys.Control | Keys.Enter))
            {
                e.Handled = e.SuppressKeyPress = true;
                if (text.Length == 0) return;
                if (!LogsOpen) { Note("Open some logs first, then filter them."); return; }
                searchTimer.Stop();
                ApplyTextFilter(text, regexMode, false);
                ApplyFind("");
                topBarSilent = true;
                topBar.Search.SetText("");
                topBarSilent = false;
                Note("Showing only rows with " + text + ". The chip under the tabs takes the filter away.");
            }
            else if (k == Keys.Escape)
            {
                e.Handled = e.SuppressKeyPress = true;
                searchTimer.Stop();
                if (text.Length > 0 || fs.Find.Length > 0)
                {
                    topBarSilent = true;
                    topBar.Search.SetText("");
                    topBarSilent = false;
                    ApplyFind("");
                }
                else if (grid.Visible) grid.Focus();
            }
        }

        // The find box shows the number of matches, and its arrows, while a search is marked.
        void SyncSearchBadge(string badge, bool active)
        {
            if (topBar == null) return;
            topBar.Search.Badge = badge;
            topBar.Search.ShowSteps(active);
        }
    }
}
