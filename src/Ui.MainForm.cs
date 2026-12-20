namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    public sealed partial class MainForm : Form
    {
        Theme theme;
        Store st = new Store();
        int[] view = new int[16];
        int viewCount;
        volatile int viewGen, findGen;
        byte[] hitMask;
        int[] hitPos = new int[16];
        int hitCount;
        bool jumpOnFind;
        int selEntry = -1;
        bool loading, filtering, suppress, reloading, homeMode;
        List<HighlightRule> rules = new List<HighlightRule>();
        HighlightRule[] markRules = new HighlightRule[0];
        byte[] marks;
        int[] markCounts = new int[0];
        int markAny;
        volatile int markGen;
        int partsAdded;
        string[] chosenPaths;
        List<Codes.Span> links = new List<Codes.Span>();
        Font linkFont;
        int tipLink = -2;
        LoadToken loadTok;
        string lastDir;
        string loadSummary = "";
        Regex filterRx, findRx;
        readonly string[] startPaths;
        readonly bool eggMode;
        string eggPath;
        DateTime eggStart;
        int eggLine, konamiPos;
        Timer eggTimer;
        static readonly Keys[] Konami = { Keys.Up, Keys.Up, Keys.Down, Keys.Down, Keys.Left, Keys.Right, Keys.Left, Keys.Right, Keys.B, Keys.A };
        static readonly string[][] EggText =
        {
            new string[] { "1", "LogVice", "Starting the LogVice credits. Thank you for reading logs with us." },
            new string[] { "1", "Credits", "Design and development by Daniel L. Baldissera." },
            new string[] { "1", "Credits", "Built for everyone who has scrolled CcmExec.log at two in the morning." },
            new string[] { "1", "PolicyAgent", "Evaluating policy \"Read logs faster\". Result: compliant." },
            new string[] { "1", "AppEnforce", "Executing command line: msiexec /i \"Patience.msi\" /qn /norestart" },
            new string[] { "1", "AppEnforce", "Process 1337 terminated with exitcode: 3010. Patience is installed and needs a restart." },
            new string[] { "2", "CoffeeMaker", "Coffee level at 12 percent. Refill recommended before the next maintenance window." },
            new string[] { "3", "CoffeeMaker", "Brewing failed with error 0x00C0FFEE. Developer productivity degraded." },
            new string[] { "1", "CoffeeMaker", "Retry 1 of 1: fresh pot brewed. Productivity restored." },
            new string[] { "1", "LocationServices", "Current location: right where the logs are." },
            new string[] { "3", "MemoryCheck", "Freed memory still reads 0xDEADBEEF. Nobody knows who wrote it." },
            new string[] { "2", "WUAHandler", "Scan found 1 applicable update: more coffee." },
            new string[] { "1", "Credits", "Thanks to every admin who reads the logs so users never have to." },
            new string[] { "1", "Credits", "Tip: press F8 to jump between errors. This log has exactly two." },
            new string[] { "1", "LogVice", "Credits complete. You found the Easter egg. Now go find that bug." }
        };

        FlatButton bLive;
        Panel content;
        SplitContainer split;
        LogGrid grid;
        StartPage start;
        DropOverlay drop;
        Panel body;
        RichTextBox tMsg;
        StatusBar status;
        ToolTip tips;
        MenuRenderer renderer;
        ContextMenuStrip rowMenu;
        LookupForm lookup;
        BrowseView browse;
        enum ViewKind { Logs, Browse }
        ViewKind viewKind = ViewKind.Logs;
        List<LogLocation> localLocations;
        volatile int discoverGen;
        readonly Timer tailTimer = new Timer();
        readonly Timer noteTimer = new Timer();

        public MainForm(string[] paths) : this(paths, false)
        {
        }

        public MainForm(string[] paths, bool egg)
        {
            startPaths = paths ?? new string[0];
            eggMode = egg;
            theme = WantedTheme();
            Fonts.SetLogSize(Settings.GetInt("TextSize", 1, 0, 2));

            Text = TitlePrefix + "LogVice";
            Font = Fonts.Ui;
            KeyPreview = true;
            AllowDrop = true;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(Dpi.S(1360), Dpi.S(880));
            MinimumSize = new Size(Dpi.S(760), Dpi.S(520));
            if (!Program.Options.Size.IsEmpty)
            {
                StartPosition = FormStartPosition.Manual;
                Location = new Point(0, 0);
                Size = Program.Options.Size;
            }
            Icon appIcon = Program.AppIcon();
            if (appIcon != null) Icon = appIcon;

            renderer = new MenuRenderer();
            tips = new ToolTip();
            tips.OwnerDraw = true;
            tips.InitialDelay = 500;
            tips.Popup += delegate (object s, PopupEventArgs e)
            {
                Size sz = Draw.Measure(tips.GetToolTip(e.AssociatedControl), Fonts.Small);
                e.ToolTipSize = new Size(sz.Width + Dpi.S(18), sz.Height + Dpi.S(12));
            };
            tips.Draw += delegate (object s, DrawToolTipEventArgs e)
            {
                e.Graphics.Clear(theme.Card);
                using (Pen p = new Pen(theme.IsDark ? Theme.Hex(0x454545) : Theme.Hex(0xD6D6D6)))
                    e.Graphics.DrawRectangle(p, 0, 0, e.Bounds.Width - 1, e.Bounds.Height - 1);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, Fonts.Small, e.Bounds, theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };

            Safe.Reporter = delegate (Exception ex) { Note("That did not work: " + ex.Message); };
            Safe.Status = delegate (string text) { Note(text); };
            ResolveViewMode();
            BuildTopBar();
            BuildTimeline();
            BuildCompareBar();
            BuildDiagnosis();
            BuildContent();
            status = new StatusBar();
            status.Dock = DockStyle.Bottom;

            info = new InfoBar();
            info.Dock = DockStyle.Top;
            info.Visible = false;
            info.SetTips(tips);
            info.Action.Click += delegate { ShowWhatsNew(); };

            Controls.Add(content);
            Controls.Add(info);
            Controls.Add(topBar);
            Controls.Add(status);
            topBar.SetChip(NewVersionChip());

            rowMenu = NewMenu();
            rules = HighlightRule.Load();

            foreach (Control c in new Control[] { this, topBar, lines, timeline, cmpBar, grid, start, detail, tMsg, drop, status, card, plist, psel, probCol, logsHost }) HookDrop(c);
            grid.Tint = Settings.GetBool("Tint", true);
            grid.ShowLines = Settings.GetBool("LineNumbers", true);
            grid.SetDensity(Settings.GetInt("Density", 1, 0, 2));
            grid.Bm = bm;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreference;
            RecentCheck.Changed += delegate { SafeInvoke(delegate { start.UpdateFound(); }); };

            tailTimer.Interval = 1000;
            tailTimer.Tick += delegate { TailTick(); };
            noteTimer.Interval = 4000;
            noteTimer.Tick += delegate { noteTimer.Stop(); UpdateStatus(); };

            InitSessions();
            InitNames();
            InitWatch();
            Resize += delegate { OnWindowResize(); };
            SetLive(Settings.GetBool("Live", true));
            FormClosing += delegate { if (!eggMode) SaveWindow(); };
            FormClosed += delegate
            {
                Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreference;
                tailTimer.Stop();
                StoryStop();
                searchTimer.Stop();
                if (eggTimer != null) eggTimer.Stop();
                if (loadTok != null) loadTok.State = 2;
                Store closing = st;
                System.Threading.Thread cleanup = new System.Threading.Thread(delegate ()
                {
                    CloseSources(closing);
                    try { RemoteLogin.DisconnectAll(); } catch (Exception) { }
                });
                cleanup.IsBackground = true;
                cleanup.Start();
                if (Updates.HandedOff)
                {
                    cleanup.Join(3000);
                    Environment.Exit(0);
                }
                cleanup.Join();
                if (eggPath != null)
                {
                    try { File.Delete(eggPath); Directory.Delete(Path.GetDirectoryName(eggPath)); } catch (Exception) { }
                }
            };
            ApplyTheme(theme);
        }

        // ---------- building ----------

        FluentButton Btn(ButtonKind kind, Glyph glyph, string text, string tip, EventHandler click)
        {
            FluentButton b = new FluentButton(kind, glyph, text);
            b.Tip = tip;
            if (!string.IsNullOrEmpty(tip)) tips.SetToolTip(b, tip);
            if (click != null) b.Click += click;
            return b;
        }

        // The window got another size: the narrow layout, the card, the detail and the top bar follow.
        void OnWindowResize()
        {
            if (topBar == null || card == null) return;
            if (Narrow.Is(ClientSize.Width, Dpi.Scale) != narrowNow) SyncDiagnosis();
            else
            {
                if (probCol.Visible)
                {
                    int w = Narrow.ProblemsWidth(Settings.GetInt("ProblemsWidth", 0, 0, 2000), logsHost.Width, Dpi.Scale);
                    if (probCol.Width != w) probCol.Width = w;
                }
                FitCard();
            }
            FitRows();
            FitDetail();
        }

        // In a low window the compare bar and the timeline are shorter.
        void FitRows()
        {
            if (cmpBar != null) { int ch = CompareBar.RowHeight(ClientSize.Height); if (cmpBar.Height != ch) cmpBar.Height = ch; }
            if (timeline != null)
            {
                int th = ClientSize.Height < Dpi.S(740) ? Dpi.S(22) : Dpi.S(24);
                if (timeline.Height != th) timeline.Height = th;
            }
        }

        // The "=" of the tabs: how the lines look, and where to go in them.
        void ShowLinesMenu(Point at)
        {
            ContextMenuStrip m = Menus.New(theme);
            int dens = Settings.GetInt("Density", 1, 0, 2);
            string[] names = { "Compact rows", "Standard rows", "Relaxed rows" };
            for (int k = 0; k < 3; k++)
            {
                int level = k;
                ToolStripMenuItem mi = Menus.Add(m, names[k], delegate { Settings.Set("Density", level.ToString(CultureInfo.InvariantCulture)); ApplySettings(); });
                mi.Checked = dens == k;
            }
            m.ShowCheckMargin = true;
            Menus.Separator(m);
            bool numbers = Settings.GetBool("LineNumbers", true);
            ToolStripMenuItem ln = Menus.Add(m, "Line numbers", delegate { Settings.SetBool("LineNumbers", !numbers); ApplySettings(); });
            ln.Checked = numbers;
            Menus.Separator(m);
            Menus.Add(m, "Rows with a highlight\u2026", delegate { ShowHlMenu(PointToScreen(new Point(at.X, at.Y))); }).Enabled = LogsOpen;
            Menus.Add(m, "Go to line\u2026", "Ctrl+G", delegate { GoToLine(); }).Enabled = LogsOpen;
            Menus.Add(m, "Next error", "F8", delegate { ErrStep(1); }).Enabled = LogsOpen;
            Menus.Add(m, "Previous error", "Shift+F8", delegate { ErrStep(-1); }).Enabled = LogsOpen;
            m.Show(this, PointToClient(at));
        }

        void SetLive(bool on)
        {
            bLive.Checked = on;
            bLive.Invalidate();
            SyncTopBar();
            if (on && !loading && st.Sources.Count > 0) tailTimer.Start();
            else tailTimer.Stop();
        }

        void BuildContent()
        {
            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(Dpi.S(12), Dpi.S(8), Dpi.S(12), Dpi.S(4));

            grid = new LogGrid();
            grid.Dock = DockStyle.Fill;
            grid.SelectionChanged += delegate { if (!suppress) OnSelChanged(); };
            grid.RowMenu += delegate (object s, MouseEventArgs e) { ShowRowMenu(e.Location); };

            start = new StartPage();
            start.Dock = DockStyle.Fill;
            start.OpenRequested += delegate { PickFiles(false, null); };
            start.BrowseRequested += delegate { OpenBrowse(null); };
            start.DemoRequested += delegate { OpenDemo(); };
            start.OpenRecent += delegate (string[] p) { OpenAny(p, false); };
            start.MergeRecent += delegate (string[] p) { OpenAny(p, true); };
            start.CompareRecent += delegate (string[] p) { ShowCompare(p); };
            start.PinToggled += delegate (RecentEntry en) { Settings.PinRecent(en.Paths, !en.Pinned); RefreshRecent(); };
            start.RecentRemoved += delegate (RecentEntry en) { Settings.RemoveRecent(en.Paths); RefreshRecent(); };
            start.ResumeRequested += delegate { LeaveHome(); };
            start.SetVersion(NewVersionChip(), NewVersionBar());

            split = new SplitContainer();
            split.Orientation = Orientation.Horizontal;
            split.FixedPanel = FixedPanel.Panel2;
            split.SplitterWidth = Dpi.S(8);
            split.TabStop = false;
            split.Panel1.Controls.Add(grid);
            split.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = split.SplitterRectangle;
                int w = Dpi.S(36), h = Dpi.S(3);
                Draw.Fill(e.Graphics, new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h), h / 2f, theme.Divider);
            };

            BuildDetail();
            split.Panel2.Controls.Add(detail);
            detail.Dock = DockStyle.Fill;

            lines = new LinesPane();
            lines.Tabs.TabPicked += delegate (int tab) { SelectTab(tab); };
            lines.Tabs.TimelineToggled += delegate { SetTimeline(!timelineOn); };
            lines.Tabs.MenuRequested += delegate (Point at) { ShowLinesMenu(at); };
            lines.Chips.Tips = tips;
            lines.Chips.ChipRemoved += delegate (FilterChip c) { ChipRemoved(c); };
            lines.Chips.ClearAll += delegate { ClearFilters(); };
            lines.Compose(split, cmpBar, timeline);

            logsHost = new Panel();
            logsHost.Dock = DockStyle.Fill;
            lines.Dock = DockStyle.Fill;
            logsHost.Controls.Add(lines);
            logsHost.Controls.Add(probSplit);
            logsHost.Controls.Add(probCol);
            logsHost.Controls.Add(psel);
            logsHost.Controls.Add(card);
            logsHost.Resize += delegate { FitCard(); };

            drop = new DropOverlay();
            drop.Dock = DockStyle.Fill;
            drop.Visible = false;

            browse = new BrowseView(tips);
            browse.Dock = DockStyle.Fill;
            browse.Visible = false;
            browse.CustomFolders = delegate { return Settings.GetList("Folders"); };
            browse.BackRequested += delegate { ShowView(ViewKind.Logs); };
            browse.OpenRequested += delegate (string[] paths, bool merge)
            {
                ShowView(ViewKind.Logs);
                OpenFiles(paths, merge && st.Sources.Count > 0, false);
            };
            browse.ElevateRequested += delegate { Elevate(OpenPaths()); };
            browse.Notice += delegate (string text) { Note(text); };
            browse.FollowRequested += delegate (string pc) { FollowItemDialog(pc); };
            browse.CollectRequested += delegate (string pc) { ShowCollect(pc); };
            browse.HistoryChanged += delegate
            {
                Settings.SetBool("AutoMerge", browse.IncludeHistory);
            };

            content.Controls.Add(logsHost);
            content.Controls.Add(start);
            content.Controls.Add(browse);
            content.Controls.Add(drop);
        }

        // ---------- views and settings ----------

        void ShowView(ViewKind v)
        {
            viewKind = v;
            SuspendLayout();
            browse.Visible = v == ViewKind.Browse;
            if (v == ViewKind.Browse) browse.BringToFront();
            topBar.Search.Field.Enabled = true;
            ResumeLayout(true);
            ShowStart();
            if (v == ViewKind.Logs) { if (grid.Visible && st.Sources.Count > 0 && !homeMode) grid.Focus(); }
            else if (v == ViewKind.Browse) browse.FocusList();
            SyncTopBar();
        }

        void OpenBrowse(LogLocation select)
        {
            Telemetry.Count("browse");
            browse.CanMerge = st.Sources.Count > 0 && !loading;
            browse.IncludeHistory = AutoMerge;
            browse.SetLocalCache(localLocations);
            ShowView(ViewKind.Browse);
            browse.ShowFor("", localLocations, select);
        }

        void Discover()
        {
            int g = ++discoverGen;
            List<string> custom = Settings.GetList("Folders");
            Task.Factory.StartNew(delegate
            {
                List<LogLocation> list;
                try { list = LogLocations.Discover(null, custom); }
                catch (Exception) { list = new List<LogLocation>(); }
                SafeInvoke(delegate
                {
                    if (g != discoverGen) return;
                    localLocations = list;
                    if (settingsOpen != null && !settingsOpen.IsDisposed) settingsOpen.SetLocations(list);
                    browse.SetLocalCache(list);
                });
            });
        }

        Theme WantedTheme()
        {
            return Theme.Chosen();
        }

        // The header button: the next theme in the list of choices, without System.
        void CycleTheme()
        {
            List<string> order = new List<string>();
            foreach (string c in Palettes.Choices) if (c != "System") order.Add(c);
            string next = order[(order.IndexOf(theme.Name) + 1) % order.Count];
            Theme.Override = null;
            Settings.Set("Theme", next);
            ApplySettings();
            Note("Theme: " + next + ". Settings has the others, and System to follow Windows.");
        }

        void ApplySettings()
        {
            Theme t = WantedTheme();
            if (t.Name != theme.Name) ApplyTheme(t);
            int size = Settings.GetInt("TextSize", 1, 0, 2);
            if (size != Fonts.LogSize)
            {
                Fonts.SetLogSize(size);
                tMsg.Font = Fonts.Detail;
            }
            grid.SetDensity(Settings.GetInt("Density", 1, 0, 2));
            grid.Tint = Settings.GetBool("Tint", true);
            grid.ShowLines = Settings.GetBool("LineNumbers", true);
            SetTimeline(Settings.GetBool("ShowTimeline", false));
            grid.Invalidate();
            FindingsSettingChanged();
            StorySettingChanged();
            ShowDetails();
        }

        void OnUserPreference(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs e)
        {
            if (e.Category != Microsoft.Win32.UserPreferenceCategory.General) return;
            SafeInvoke(delegate
            {
                if (Theme.SavedName() != "System") return;
                Theme t = WantedTheme();
                if (t.IsDark != theme.IsDark) ApplyTheme(t);
            });
        }

        ContextMenuStrip NewMenu()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            m.Renderer = renderer;
            m.ShowImageMargin = false;
            m.ShowCheckMargin = false;
            m.Font = Fonts.Ui;
            m.Padding = new Padding(0, Dpi.S(4), 0, Dpi.S(4));
            m.Opened += delegate { NativeMethods.RoundPopup(m.Handle); };
            return m;
        }

        ToolStripMenuItem Item(string text, string shortcut, bool enabled, EventHandler click)
        {
            ToolStripMenuItem mi = new ToolStripMenuItem(text);
            mi.Padding = new Padding(Dpi.S(4), Dpi.S(5), Dpi.S(4), Dpi.S(5));
            if (!string.IsNullOrEmpty(shortcut)) mi.ShortcutKeyDisplayString = shortcut;
            mi.Enabled = enabled;
            if (click != null) mi.Click += click;
            return mi;
        }

        // ---------- theme and window ----------

        void ApplyTheme(Theme t)
        {
            theme = t;
            t.Activate();
            renderer.Theme = t;
            SuspendLayout();
            BackColor = t.Bg;
            ThemeTree(this, t);
            tMsg.BackColor = t.Card;
            tMsg.ForeColor = t.Text;
            if (rowMenu != null)
            {
                rowMenu.BackColor = t.Card;
                rowMenu.ForeColor = t.Text;
            }
            if (probSplit != null) probSplit.BackColor = t.Bg;
            ResumeLayout(true);
            if (IsHandleCreated) NativeMethods.StyleWindow(Handle, t);
            NativeMethods.ScrollTheme(tMsg, t.IsDark);
            if (lookup != null && !lookup.IsDisposed) lookup.ApplyTheme(t);
            ThemeNames(t);
            Invalidate(true);
            if (detail != null) ShowDetails();
            SyncDiagnosis();
        }

        static void ThemeTree(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
                else if (c is Panel || c is SplitterPanel || c is SplitContainer || c is FlowLayoutPanel)
                    c.BackColor = (c.Tag as string) == "card" ? t.Card : t.Bg;
                if (!(c is StartPage) && !(c is BrowseView)) ThemeTree(c, t);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.StyleWindow(Handle, theme);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!eggMode && Program.Options.Size.IsEmpty && Program.Options.Shot == null) RestoreWindow();
            try
            {
                split.Panel1MinSize = Dpi.S(160);
                split.Panel2MinSize = Dpi.S(150);
                split.SplitterDistance = Math.Max(Dpi.S(160), (int)(split.Height * 0.66));
            }
            catch (Exception) { }
            split.SplitterMoved += delegate { if (!fitting) splitUser = true; };
            FitDetail();
            SyncDiagnosis();
            lastDir = Settings.Get("LastFolder");
            // A screenshot shows nothing from this PC: no recent files and no folders found on it.
            bool shot = Program.Options.Shot != null;
            RefreshRecent();
            if (!eggMode && !shot) Discover();
            if (!eggMode && !shot) CheckUpgraded();
            if (!eggMode) StartUpdateCheck();
            RefreshCounts();
            ShowStart();
            ShowDetails();
            UpdateStatus();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            StartTiming.Mark("Window shown");
            if (StartTiming.On)
            {
                EventHandler idle = null;
                idle = delegate { Application.Idle -= idle; StartTiming.Mark("Ready (first idle)"); };
                Application.Idle += idle;
            }
            ShotAtStart();
            WatchAtStart();
            if (eggMode) StartEgg();
            else if (Program.Options.SessionPath != null) OpenSession(Program.Options.SessionPath, Landing.From(Program.Options));
            else if (Program.Options.View != null) { OpenStartView(Program.Options.View, startPaths); if (Program.Options.Shot != null) StartShot(); }
            else if (Program.Options.Demo) { landing = Landing.From(Program.Options); OpenDemo(); }
            else if (startPaths.Length > 0)
            {
                landing = Landing.From(Program.Options);
                OpenFiles(startPaths, false, false);
            }
            else if (Settings.GetBool("ReopenLast", false) && Program.Options.Shot == null)
            {
                List<string[]> r = Settings.Recent();
                if (r.Count > 0)
                {
                    // Checked in the background: a log on a computer that is off can take half a minute to answer.
                    string[] last = r[0];
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate
                    {
                        bool all = true;
                        foreach (string p in last) { if (!EventLogs.Available(p)) all = false; }
                        if (all) SafeInvoke(delegate { if (st.Sources.Count == 0 && !loading) OpenAny(last, false); });
                    });
                }
            }
            if (st.Sources.Count == 0 && !loading)
            {
                Landing l = Landing.From(Program.Options);
                if (l != null && l.Note != null) Note(l.Note);
            }
        }

        void RestoreWindow()
        {
            string s = Settings.Get("Window");
            if (string.IsNullOrEmpty(s)) return;
            string[] p = s.Split(',');
            int x, y, w, h;
            if (p.Length < 5 || !int.TryParse(p[0], out x) || !int.TryParse(p[1], out y) || !int.TryParse(p[2], out w) || !int.TryParse(p[3], out h)) return;
            Rectangle r = new Rectangle(x, y, Math.Max(w, MinimumSize.Width), Math.Max(h, MinimumSize.Height));
            foreach (Screen sc in Screen.AllScreens)
            {
                if (sc.WorkingArea.IntersectsWith(new Rectangle(r.X + Dpi.S(40), r.Y, Math.Max(1, r.Width - Dpi.S(80)), Dpi.S(40))))
                {
                    StartPosition = FormStartPosition.Manual;
                    Bounds = r;
                    if (p[4] == "1") WindowState = FormWindowState.Maximized;
                    return;
                }
            }
        }

        void SaveWindow()
        {
            Rectangle r = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            Settings.Set("Window", string.Format(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4}", r.X, r.Y, r.Width, r.Height, WindowState == FormWindowState.Maximized ? 1 : 0));
            if (lastDir != null) Settings.Set("LastFolder", lastDir);
        }

        void ShowStart()
        {
            bool has = st.Sources.Count > 0 && !loading;
            if (!has && !loading) homeMode = false;
            bool showStart = (st.Sources.Count == 0 && !loading) || (homeMode && has);
            SuspendLayout();
            start.SetResume(homeMode && has ? FilesLabel() : null);
            start.Visible = showStart && viewKind == ViewKind.Logs;
            if (showStart) start.BringToFront(); else logsHost.BringToFront();
            logsHost.Visible = viewKind == ViewKind.Logs && !showStart;
            if (viewKind == ViewKind.Browse) browse.BringToFront();
            SyncCompareBar();
            SyncTimeline();
            SyncDiagnosis();
            SyncChips();
            SyncTopBar();
            ResumeLayout(true);
            content.PerformLayout();
            content.Invalidate(true);
        }

        string FilesLabel()
        {
            int n = st.Sources.Count;
            if (n == 0) return null;
            return n == 1 ? st.Sources[0].Name : n.ToString(CultureInfo.InvariantCulture) + " merged files";
        }

        static string TitlePrefix
        {
            get { return Program.IsAdmin ? "Administrator: " : ""; }
        }

        string[] OpenPaths()
        {
            List<string> p = new List<string>();
            foreach (LogSource src in st.Sources) p.Add(src.Path);
            return p.ToArray();
        }

        void Elevate(string[] paths)
        {
            if (Program.IsAdmin) { Note("LogVice already runs as administrator."); return; }
            if (Program.RestartElevated(this, paths)) Close();
        }

        void ToggleHome()
        {
            if (viewKind != ViewKind.Logs)
            {
                ShowView(ViewKind.Logs);
                if (st.Sources.Count > 0 && !loading) { homeMode = true; ShowStart(); }
                return;
            }
            if (homeMode) { LeaveHome(); return; }
            if (st.Sources.Count == 0 || loading) return;
            homeMode = true;
            ShowStart();
        }

        void LeaveHome()
        {
            if (!homeMode) return;
            homeMode = false;
            ShowStart();
            if (grid.Visible) grid.Focus();
        }

        bool AutoMerge
        {
            get { return Settings.GetBool("AutoMerge", Settings.GetBool("History", true)); }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Konami[konamiPos])
            {
                konamiPos++;
                if (konamiPos == Konami.Length)
                {
                    konamiPos = 0;
                    ShowEgg();
                    return true;
                }
            }
            else konamiPos = keyData == Konami[0] ? 1 : 0;
            int viewKey = ViewKey(keyData);
            if (viewKey >= 0 && OpenViewIndex(viewKey)) return true;
            switch (keyData)
            {
                case Keys.Control | Keys.K: FocusSearch(true); return true;
                case Keys.Control | Keys.P: FocusSearch(false); return true;
                case Keys.Control | Keys.F: FocusSearch(false); return true;
                case Keys.Alt | Keys.D1: SelectTab(0); return true;
                case Keys.Alt | Keys.D2: SelectTab(1); return true;
                case Keys.Alt | Keys.D3: SelectTab(2); return true;
                case Keys.F6: CyclePanes(1); return true;
                case Keys.Shift | Keys.F6: CyclePanes(-1); return true;
                case Keys.Alt | Keys.Home: ToggleHome(); return true;
                case Keys.Control | Keys.F2: if (viewKind == ViewKind.Logs) { ToggleBookmark(); return true; } break;
                case Keys.F2: if (viewKind == ViewKind.Logs) { NextBookmark(1); return true; } break;
                case Keys.Shift | Keys.F2: if (viewKind == ViewKind.Logs) { NextBookmark(-1); return true; } break;
                case Keys.Control | Keys.Shift | Keys.M: if (viewKind == ViewKind.Logs) { AddNote(); return true; } break;
                case Keys.Control | Keys.Shift | Keys.W: ToggleWatchWindow(); return true;
                case Keys.F1: ShowHelpMenu(); return true;
                case Keys.Escape:
                    if (timeline != null && timeline.Dragging) { timeline.CancelDrag(); return true; }
                    if (viewKind == ViewKind.Logs && !homeMode && TimeLimited && !(topBar.Search.Field.Box.Focused && topBar.Search.Field.Text.Length > 0)) { ClearTimeLimits(); return true; }
                    if (viewKind == ViewKind.Logs && homeMode) { LeaveHome(); return true; }
                    if (viewKind == ViewKind.Browse) { ShowView(ViewKind.Logs); return true; }
                    break;
                case Keys.Alt | Keys.Left: NavGo(false); return true;
                case Keys.Alt | Keys.Right: NavGo(true); return true;
                case Keys.Control | Keys.S: SaveSession(); return true;
                case Keys.Control | Keys.Shift | Keys.C:
                    if (card != null && (card.ContainsFocus || (plist != null && plist.Focused))) CopyProblemTicket(); else CopyTicket();
                    return true;
                case Keys.Control | Keys.G: GoToLine(); return true;
                case Keys.Control | Keys.E: if (viewKind == ViewKind.Logs && grid.Visible) { ExplainThisLine(); return true; } break;
                case Keys.F7: HlStep(1); return true;
                case Keys.Shift | Keys.F7: HlStep(-1); return true;
                case Keys.Control | Keys.O: PickFiles(false, null); return true;
                case Keys.Control | Keys.B: ToggleBrowse(); return true;
                case Keys.Control | Keys.I: FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); return true;
                case Keys.Control | Keys.Oemcomma: OpenSettings(null); return true;
                case Keys.Control | Keys.Shift | Keys.O: if (st.Sources.Count > 0) PickFiles(true, null); return true;
                case Keys.F3: FindStep(1); return true;
                case Keys.Shift | Keys.F3: FindStep(-1); return true;
                case Keys.F8: ErrStep(1); return true;
                case Keys.Shift | Keys.F8: ErrStep(-1); return true;
                case Keys.Control | Keys.L: ShowLookup(null); return true;
                case Keys.F5: Reload(); return true;
                case Keys.Control | Keys.C:
                    if (grid.Focused) { CopySelection(false); return true; }
                    break;
                case Keys.Control | Keys.A:
                    if (grid.Focused) { grid.SelectAll(); return true; }
                    break;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Note(string text)
        {
            status.LeftText = text;
            status.Invalidate();
            noteTimer.Stop();
            noteTimer.Start();
        }

        void FollowItemDialog(string pc)
        {
            using (FollowForm f = new FollowForm(pc))
            {
                f.ApplyTheme(theme);
                if (f.ShowDialog(this) != DialogResult.OK || f.Result == null || f.Result.Files.Count == 0) return;
                ShowFollow(f.ChosenItems, f.Result);
            }
        }

        void ShowFollow(List<FollowItem> items, FollowResult r)
        {
            Telemetry.Count("follow");
            RecordHistory();
            skipHistory = true;
            fs.Text = r.Pattern;
            fs.Regex = true;
            fs.Exclude = false;
            ApplyFilterText();
            OpenFiles(r.Files.ToArray(), false, false);
            skipHistory = false;
            int channels = 0;
            foreach (string f in r.Files) if (EventLogs.IsChannel(f)) channels++;
            int logs = r.Files.Count - channels;
            string what = items.Count == 1 ? items[0].Name : items.Count + " items";
            string where = (logs > 0 ? logs + (logs == 1 ? " log" : " logs") : "") + (logs > 0 && channels > 0 ? " and " : "") + (channels > 0 ? channels + (channels == 1 ? " event log" : " event logs") : "");
            Note("Following " + what + ": " + r.Total.ToString("N0") + (r.Total == 1 ? " line in " : " lines in ") + where + ". Clear the filter to see everything around it." + (r.Note != null ? " " + r.Note : ""));
        }

        InfoBar info;
        string notesSince;

        void CheckUpgraded()
        {
            string last = Settings.Get("LastVersion");
            bool known = !string.IsNullOrEmpty(last) || Settings.Get("UpdateChecked") != null || Settings.Recent().Count > 0;
            if (last != Program.Version)
            {
                Settings.Set("LastVersion", Program.Version);
                System.Threading.ThreadPool.QueueUserWorkItem(delegate { NativeMethods.RefreshFileIcons(); });
            }
            if (!known || last == Program.Version) return;
            if (!string.IsNullOrEmpty(last) && !Updates.IsNewer(Program.Version, last)) return;
            notesSince = string.IsNullOrEmpty(last) ? null : last;
            info.Message = "LogVice was updated to " + Program.Version + (notesSince != null ? " from " + notesSince : "") + ".";
            info.Visible = true;
        }

        void ShowWhatsNew()
        {
            info.Visible = false;
            string md = notesSince != null ? ReleaseNotes.Sections(ReleaseNotes.Changelog, notesSince, Program.Version) : ReleaseNotes.Section(ReleaseNotes.Changelog, Program.Version);
            ShowNotes("What's new", "What's new in LogVice " + Program.Version, notesSince != null ? "Everything that changed since " + notesSince + "." : "", md);
        }

        void ShowAllNotes()
        {
            ShowNotes("What's new", "What's new in LogVice", "You have " + Program.Version + ". The newest versions are listed first.", ReleaseNotes.Sections(ReleaseNotes.Changelog, null, Program.Version));
        }

        void ShowNotes(string caption, string title, string text, string md)
        {
            using (NotesForm f = new NotesForm(theme, caption, title, text, md))
            {
                f.AddButton("Full changelog", DialogResult.Retry, false);
                if (f.ShowDialog(this) == DialogResult.Retry) try { Process.Start(ReleaseNotes.ChangelogUrl); } catch (Exception) { }
            }
        }

        void SafeInvoke(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        // ---------- easter egg ----------

        void ShowEgg()
        {
            try
            {
                MainForm f = new MainForm(new string[0], true);
                f.StartPosition = FormStartPosition.Manual;
                f.Size = new Size(Math.Max(MinimumSize.Width, Width - Dpi.S(160)), Math.Max(MinimumSize.Height, Height - Dpi.S(120)));
                f.Location = new Point(Left + Dpi.S(80), Top + Dpi.S(60));
                f.Show();
            }
            catch (Exception) { }
        }

        void StartEgg()
        {
            try
            {
                string dir = Path.Combine(Path.GetTempPath(), "LogVice-" + Guid.NewGuid().ToString("N").Substring(0, 8));
                Directory.CreateDirectory(dir);
                eggPath = Path.Combine(dir, "LogVice-credits.log");
                eggStart = DateTime.Now;
                File.WriteAllText(eggPath, EggEntry(0), new UTF8Encoding(false));
                eggLine = 1;
            }
            catch (Exception)
            {
                eggPath = null;
                return;
            }
            SetLive(true);
            tailTimer.Interval = 250;
            OpenFiles(new string[] { eggPath }, false, false);
            eggTimer = new Timer();
            eggTimer.Interval = 700;
            eggTimer.Tick += delegate
            {
                if (loading) return;
                if (eggLine >= EggText.Length)
                {
                    eggTimer.Stop();
                    tailTimer.Interval = 1000;
                    Note("You found the Easter egg. Thanks for using LogVice.");
                    return;
                }
                try { File.AppendAllText(eggPath, EggEntry(eggLine), new UTF8Encoding(false)); } catch (Exception) { }
                eggLine++;
            };
            eggTimer.Start();
        }

        string EggEntry(int i)
        {
            DateTime t = eggStart.AddMilliseconds(i * 700);
            int bias = -(int)Math.Round(TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes);
            string time = t.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + (bias >= 0 ? "+" : "") + bias.ToString(CultureInfo.InvariantCulture);
            string date = t.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
            string[] e = EggText[i];
            return "<![LOG[" + e[2] + "]LOG]!><time=\"" + time + "\" date=\"" + date + "\" component=\"" + e[1] + "\" context=\"\" type=\"" + e[0] +
                "\" thread=\"4242\" file=\"credits.cpp:" + (100 + i * 7).ToString(CultureInfo.InvariantCulture) + "\">\r\n";
        }

        // ---------- drag and drop ----------

        void HookDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += OnDragEnterAny;
            c.DragOver += OnDragOverAny;
            c.DragLeave += OnDragLeaveAny;
            c.DragDrop += OnDragDropAny;
        }

        static bool HasFiles(DragEventArgs e)
        {
            return e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop);
        }

        void OnDragEnterAny(object sender, DragEventArgs e)
        {
            if (!HasFiles(e)) { e.Effect = DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Copy;
            if (!drop.Visible)
            {
                drop.TwoZones = st.Sources.Count > 0 && !loading;
                drop.HotZone = -1;
                drop.Visible = true;
                drop.BringToFront();
            }
        }

        void OnDragOverAny(object sender, DragEventArgs e)
        {
            if (!HasFiles(e)) { e.Effect = DragDropEffects.None; return; }
            e.Effect = DragDropEffects.Copy;
            if (drop.Visible)
            {
                Point p = drop.PointToClient(new Point(e.X, e.Y));
                drop.HotZone = drop.ClientRectangle.Contains(p) ? drop.ZoneAt(p) : -1;
            }
        }

        void OnDragLeaveAny(object sender, EventArgs e)
        {
            if (!drop.Visible) return;
            Point p = drop.PointToClient(MousePosition);
            if (sender != drop && drop.ClientRectangle.Contains(p)) return;
            Point f = PointToClient(MousePosition);
            if (sender == drop && ClientRectangle.Contains(f) && !drop.ClientRectangle.Contains(p)) return;
            drop.Visible = false;
        }

        void OnDragDropAny(object sender, DragEventArgs e)
        {
            int zone = drop.Visible ? drop.HotZone : -1;
            drop.Visible = false;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            bool merge = st.Sources.Count > 0 && !loading && ((e.KeyState & 8) != 0 || (drop.TwoZones && zone == 1));
            OpenAny(files, merge);
        }

        // ---------- loading ----------

        void PickFiles(bool merge, string folder)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Multiselect = true;
                d.Title = merge ? "Merge in log files" : "Open log files";
                d.Filter = "Log files (*.log;*.lo_;*.etl;*.evtx;*.json;*.jsonl;*.ndjson)|*.log;*.lo_;*.etl;*.evtx;*.json;*.jsonl;*.ndjson|Text logs (*.log;*.lo_;*.txt)|*.log;*.lo_;*.txt|JSON logs (*.json;*.jsonl;*.ndjson)|*.json;*.jsonl;*.ndjson|ETW traces (*.etl)|*.etl|Event logs (*.evtx)|*.evtx|All files (*.*)|*.*";
                string dir = folder ?? StartDir();
                if (dir != null) d.InitialDirectory = dir;
                if (d.ShowDialog(this) == DialogResult.OK) OpenFiles(d.FileNames, merge && st.Sources.Count > 0, false);
            }
        }

        string StartDir()
        {
            try { if (lastDir != null && Directory.Exists(lastDir)) return lastDir; } catch (Exception) { }
            string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string[] candidates = { Path.Combine(win, @"CCM\Logs"), Path.Combine(data, @"Microsoft\IntuneManagementExtension\Logs"), Path.Combine(win, "Logs") };
            foreach (string c in candidates)
            {
                try { if (Directory.Exists(c)) return c; } catch (Exception) { }
            }
            return null;
        }

        void Reload()
        {
            if (st.Sources.Count == 0 || loading) return;
            if (cmp != null) { Note("Compare the logs again to read them again."); return; }
            string[] paths = new string[st.Sources.Count];
            for (int k = 0; k < paths.Length; k++) paths[k] = st.Sources[k].Path;
            OpenFiles(paths, false, true);
        }

        static void CloseSources(Store s)
        {
            if (s == null) return;
            foreach (LogSource src in s.Sources.ToArray()) src.Dispose();
        }

        // The installer log of a made-up case is part of the made-up case.
        bool keepDemo;

        void OpenFiles(string[] paths, bool merge, bool keep)
        {
            bool wasCompare = cmp != null;
            if (wasCompare) { merge = false; EndCompare(); }
            Landing land = keep ? null : landing;
            landing = null;
            string recentSession = keep ? null : sessionRecent;
            sessionRecent = null;
            if (!keep) demoMode = (demoNext && !merge) || (merge && keepDemo);
            keepDemo = false;
            demoNext = false;
            List<string> found = new List<string>();
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (EventLogs.IsChannel(p)) { found.Add(p); continue; }
                try { if (File.Exists(p)) found.Add(Path.GetFullPath(p)); } catch (Exception) { }
            }
            if (found.Count == 0)
            {
                MessageBox.Show(this, "None of those logs could be found.", "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            homeMode = false;
            if (loading)
            {
                if (merge) return;
                if (loadTok != null) loadTok.State = 2;
            }
            if (!keep && !skipHistory && !wasCompare) RecordHistory();
            skipHistory = false;
            tailTimer.Stop();
            Store target;
            if (merge && st.Sources.Count > 0) target = st;
            else
            {
                CloseSources(st);
                target = new Store();
                if (!keep) ResetMarks();
                if (!keep)
                {
                    fs.Component = null;
                    fs.Thread = -1;
                    fs.From = long.MinValue;
                    fs.To = long.MaxValue;
                    fs.Tab = 2;
                    fs.ProblemId = null;
                    fs.ProblemRows = null;
                    StoryClear();
                }
                selEntry = -1;
                if (land != null)
                {
                    SessionFilter sf = land.State != null ? land.State.Filter : new SessionFilter();
                    ApplyFilterState(sf, land.Errors, land.Filter);
                }
            }
            if (land != null)
            {
                afterView = delegate { Landed(land); };
            }
            else if (!keep) afterView = null;
            if (!keep) sessionLoad = recentSession;
            reloading = keep;
            st = target;
            grid.Data = target;
            foreach (string p in found)
                if (!EventLogs.IsChannel(p)) { try { lastDir = Path.GetDirectoryName(p); } catch (Exception) { } break; }
            viewGen++;
            findGen++;
            filtering = false;
            view = new int[16];
            viewCount = 0;
            hitMask = null;
            hitCount = 0;
            grid.Hits = null;
            if (!merge) { marks = null; grid.Marks = null; markCounts = new int[markRules.Length]; markAny = 0; }
            grid.ResetSelection();
            grid.SetView(view, 0);
            LoadToken tok = new LoadToken();
            loadTok = tok;
            loading = true;
            long total = 0;
            foreach (string p in found)
            {
                if (EventLogs.IsChannel(p)) continue;
                try { total += new FileInfo(p).Length; } catch (Exception) { }
            }
            grid.Busy = true;
            grid.BusyTitle = "Reading " + EventLogs.DisplayName(found[0]);
            grid.BusyText = "0 of " + Fmt.Size(total);
            grid.BusyProgress = 0;
            SetLoadingUi(true);
            string[] ps = found.ToArray();
            chosenPaths = ps;
            partsAdded = 0;
            bool expand = AutoMerge;
            List<string> already = new List<string>();
            if (merge) foreach (LogSource src0 in target.Sources) already.Add(src0.Path);
            Stopwatch sw = Stopwatch.StartNew();
            ShowDetails();
            Task.Factory.StartNew(delegate
            {
                string[] list = ps;
                long size = total;
                foreach (string p in ps) if (EventLogs.IsChannel(p)) size += EventLogs.Size(p);
                if (expand)
                {
                    int added;
                    List<string> all = LogLocations.Spanned(ps, out added);
                    all.RemoveAll(delegate (string x) { return already.Exists(delegate (string y) { return string.Equals(x, y, StringComparison.OrdinalIgnoreCase); }); });
                    if (all.Count > ps.Length)
                    {
                        list = all.ToArray();
                        size = 0;
                        foreach (string p in list) { if (EventLogs.IsChannel(p)) { size += EventLogs.Size(p); continue; } try { size += new FileInfo(p).Length; } catch (Exception) { } }
                        int extra = list.Length - ps.Length;
                        SafeInvoke(delegate { if (tok == loadTok) partsAdded = extra; });
                    }
                }
                LoadAll(target, list, tok, size);
            }, TaskCreationOptions.LongRunning)
                .ContinueWith(delegate (Task t)
                {
                    string err = t.Exception != null ? t.Exception.GetBaseException().Message : null;
                    TimeSpan el = sw.Elapsed;
                    SafeInvoke(delegate { LoadDone(target, tok, el, err); });
                });
        }

        void LoadAll(Store s, string[] paths, LoadToken tok, long total)
        {
            long done = 0, lastTick = -1000;
            Stopwatch clock = Stopwatch.StartNew();
            LogSource[] srcs = new LogSource[paths.Length];
            for (int k = 0; k < paths.Length; k++)
            {
                srcs[k] = new LogSource(paths[k], s.Sources.Count);
                s.Sources.Add(srcs[k]);
            }
            int workers = Math.Max(1, Math.Min(Environment.ProcessorCount, 6));
            if (paths.Length == 1 || workers == 1)
            {
                foreach (LogSource src in srcs)
                {
                    if (tok.State != 0 || tok.Oom) break;
                    long baseDone = done;
                    string name = src.Name;
                    ReadOne(s, src, tok, delegate (long pos)
                    {
                        long now = clock.ElapsedMilliseconds;
                        if (now - lastTick < 100) return;
                        lastTick = now;
                        long b = baseDone + pos;
                        int cnt = s.Count;
                        SafeInvoke(delegate { Progress(tok, name, b, total, cnt); });
                    });
                    done += Math.Max(src.Size, src.Pos);
                }
                return;
            }
            long[] pos2 = new long[srcs.Length];
            int entries = 0;
            object gate = new object();
            ParallelOptions po = new ParallelOptions();
            po.MaxDegreeOfParallelism = workers;
            Parallel.For(0, srcs.Length, po, delegate (int k, ParallelLoopState state)
            {
                if (tok.State != 0 || tok.Oom) { state.Stop(); return; }
                LogSource src = srcs[k];
                Store part = new Store();
                string name = src.Name;
                ReadOne(part, src, tok, delegate (long pos)
                {
                    System.Threading.Interlocked.Exchange(ref pos2[k], pos);
                    long now = clock.ElapsedMilliseconds;
                    if (now - System.Threading.Interlocked.Read(ref lastTick) < 100) return;
                    System.Threading.Interlocked.Exchange(ref lastTick, now);
                    long b = 0;
                    for (int q = 0; q < pos2.Length; q++) b += System.Threading.Interlocked.Read(ref pos2[q]);
                    int cnt = System.Threading.Volatile.Read(ref entries) + part.Count;
                    SafeInvoke(delegate { Progress(tok, name, b, total, cnt); });
                });
                System.Threading.Interlocked.Exchange(ref pos2[k], Math.Max(src.Size, src.Pos));
                lock (gate)
                {
                    try { s.Absorb(part); }
                    catch (OutOfMemoryException) { src.Partial = true; tok.Oom = true; }
                    System.Threading.Volatile.Write(ref entries, s.Count);
                }
            });
        }

        static void ReadOne(Store s, LogSource src, LoadToken tok, Action<long> progress)
        {
            try
            {
                Loader.ReadAll(s, src, tok, progress);
            }
            catch (UnauthorizedAccessException ex)
            {
                src.Error = ex.Message;
                src.Denied = true;
                src.Dispose();
            }
            catch (OutOfMemoryException)
            {
                src.Partial = true;
                tok.Oom = true;
            }
            catch (Exception ex)
            {
                src.Error = ex.Message;
                src.Dispose();
            }
        }

        void Progress(LoadToken tok, string name, long b, long total, int cnt)
        {
            if (tok != loadTok) return;
            float f = total > 0 ? (float)Math.Min(1.0, (double)b / total) : 0f;
            grid.BusyTitle = "Reading " + name;
            grid.BusyText = string.Format("{0} of {1}  \u00B7  {2:N0} entries", Fmt.Size(b), Fmt.Size(total), cnt);
            grid.BusyProgress = f;
            grid.Invalidate();
            status.Progress = f;
            status.LeftText = grid.BusyText;
            status.Invalidate();
        }

        void LoadDone(Store s, LoadToken tok, TimeSpan el, string err)
        {
            StartTiming.Mark("Logs loaded in " + (long)el.TotalMilliseconds + " ms (" + (s == null ? 0 : s.Sources.Count) + " source(s))");
            if (tok.State == 2 || s != st)
            {
                if (s != st) CloseSources(s);
                return;
            }
            loading = false;
            loadTok = null;
            try { s.Trim(1 << 16); } catch (OutOfMemoryException) { }
            s.BuildOrder();
            StringBuilder errs = new StringBuilder();
            long bytes = 0;
            List<string> ok = new List<string>();
            foreach (LogSource src in s.Sources)
            {
                if (src.Error != null) errs.Append(src.Name).Append(": ").Append(src.Error).Append("\r\n");
                else ok.Add(src.Path);
                bytes += src.Pos;
            }
            loadSummary = Fmt.Size(bytes) + " read in " + el.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" +
                (tok.State == 1 ? ", stopped early" : "") + (tok.Oom ? ", out of memory" : "");
            if (!reloading && !eggMode && !demoMode && ok.Count > 0)
            {
                bool single = s.Sources.Count == ok.Count && partsAdded > 0 && chosenPaths != null && chosenPaths.Length + partsAdded == ok.Count;
                Settings.AddRecent(sessionLoad != null ? new string[] { sessionLoad } : single ? chosenPaths : ok.ToArray());
                RefreshRecent();
            }
            if (!reloading && !eggMode && !demoMode && !navigating) CountOpened(s, ok);
            StringBuilder notes = new StringBuilder();
            foreach (LogSource src in s.Sources)
            {
                if (src.Note == null) continue;
                if (src.Entries == 0 && src.Error == null) errs.Append(src.Note).Append("\r\n");
                else notes.Append(src.Note).Append(". ");
            }
            sessionLoad = null;
            reloading = false;
            grid.Busy = false;
            grid.MultiFile = s.Sources.Count > 1;
            SetLoadingUi(false);
            RefreshFilesUi();
            RefreshCounts();
            if (fs.Component != null && s.CompIndex(fs.Component) < 0) fs.Component = null;
            RebuildView(true);
            RebuildMarks();
            FindingsStart();
            NamesLearn(0);
            WatchAfterLoad();
            if (bLive.Checked) tailTimer.Start();
            if (notes.Length > 0) Note(notes.ToString().Trim());
            else if (partsAdded > 0 && !reloading) Note(string.Format("Auto-merge added {0} more part{1} of the same log.", partsAdded, partsAdded == 1 ? "" : "s"));
            partsAdded = 0;
            if (tok.Oom)
                MessageBox.Show(this, "Windows ran out of memory for this process while reading. Showing what was read.\r\n\r\nClose other large apps, or open fewer files at once.", "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            List<string> denied = new List<string>();
            foreach (LogSource src in s.Sources) if (src.Denied) denied.Add(src.Path);
            if (denied.Count > 0 && !Program.IsAdmin && !eggMode)
            {
                StringBuilder names = new StringBuilder();
                for (int k = 0; k < denied.Count && k < 8; k++) names.Append("  ").Append(EventLogs.DisplayName(denied[k])).Append("\r\n");
                if (denied.Count > 8) names.Append("  and ").Append(denied.Count - 8).Append(" more\r\n");
                if (MessageBox.Show(this, "Windows needs administrator rights to read:\r\n\r\n" + names + "\r\nRestart LogVice as administrator and open the logs again?", "Administrator rights needed", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                {
                    List<string> all = new List<string>();
                    foreach (LogSource src in s.Sources) all.Add(src.Path);
                    Elevate(all.ToArray());
                }
                return;
            }
            if (errs.Length > 0)
                MessageBox.Show(this, "Some logs could not be read:\r\n\r\n" + errs, "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            if (err != null)
                MessageBox.Show(this, "Reading stopped: " + err, "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // Usage data: which formats were opened, and whether the set was merged or came from another computer.
        static void CountOpened(Store s, List<string> paths)
        {
            foreach (LogSource src in s.Sources) if (src.Error == null) Telemetry.Count(UsageNames.FormatCounter(src.Format));
            if (paths.Count > 1) Telemetry.Count("open_merged");
            foreach (string p in paths) if (Telemetry.IsRemote(p)) { Telemetry.Count("open_remote"); break; }
        }

        void SetLoadingUi(bool on)
        {
            status.Progress = on ? 0f : -1f;
            if (on) { FindingsClear(); StoryClear(); }
            ShowStart();
            UpdateStatus();
        }

        // ---------- live tail ----------

        void TailTick()
        {
            if (loading || st.Sources.Count == 0) return;
            int before = st.Count;
            bool rolled = false;
            foreach (LogSource src in st.Sources)
            {
                if (src.EventChannel)
                {
                    try { EventLogs.ReadMore(st, src); } catch (Exception) { }
                    continue;
                }
                if (src.Fs == null || src.Enc == null) continue;
                try
                {
                    long len = src.Fs.Length;
                    if (len < src.Pos) { rolled = true; break; }
                    FileInfo fi = new FileInfo(src.Path);
                    if (fi.Exists && fi.Length < src.Pos) { rolled = true; break; }
                    if (len > src.Pos) Loader.ReadMore(st, src);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (rolled)
            {
                Note("A log rolled over. Reloading.");
                Reload();
                return;
            }
            if (st.Count > before) OnAppended(before);
        }

        void OnAppended(int from)
        {
            st.AppendOrder(from);
            MarkRange(from, st.Count);
            FindingsAppended();
            StoryAppended();
            NamesLearn(from);
            WatchRows(from);
            bLive.Pulse();
            RefreshCounts();
            RefreshFilesUi();
            if (filtering) { UpdateStatus(); return; }
            int old = viewCount;
            int cur = CurPos();
            bool followSel = cur >= 0 && cur == old - 1;
            bool atEnd = old == 0 || grid.LastRowVisible();
            CatchUp(from, true);
            if (viewCount != old)
            {
                grid.SetView(view, viewCount);
                grid.Hits = hitMask;
                if (followSel || old == 0) SelectPos(viewCount - 1, 2);
                else if (atEnd) grid.ScrollToEnd();
            }
            UpdateStatus();
            UpdateFindCount();
        }

        // ---------- filtering ----------

        sealed class Spec
        {
            public int Types;
            public int Comp;
            public int Thread;
            public long From;
            public long To;
            public Regex Rx;
            public bool Exclude;
            public bool Any;
            public int Hl;
            public byte[] Marks;
            // The bookmarked rows when the list shows only those, else null.
            public HashSet<long> Bm;
            // The rows of one finding when the list shows only those, else null.
            public HashSet<int> Fd;
            // The compare view: which side each row is from, and which rows to show (0 all).
            public byte[] Side;
            public int SideMode;
        }

        Spec MakeSpec()
        {
            return MakeSpec(fs.Tab);
        }

        // The filter of a tab. Tab -1 is the filters that do not belong to a tab (the rows the tab counts are taken from).
        Spec MakeSpec(int tab)
        {
            Spec f = new Spec();
            f.Types = tab < 0 ? 7 : fs.EffectiveTypes(tab);
            f.Thread = fs.Thread;
            f.From = fs.From;
            f.To = fs.To;
            f.Rx = filterRx;
            f.Exclude = fs.Exclude;
            f.Comp = -1;
            if (fs.Component != null)
            {
                int id = st.CompIndex(fs.Component);
                f.Comp = id >= 0 ? id : -2;
            }
            f.Hl = -1;
            if (fs.Highlight != null && markRules.Length > 0)
            {
                if (fs.Highlight == "*") f.Hl = 0;
                else
                    for (int k = 0; k < markRules.Length; k++)
                        if (string.Equals(markRules[k].Name, fs.Highlight, StringComparison.OrdinalIgnoreCase)) { f.Hl = k + 1; break; }
            }
            f.Marks = marks;
            if (fs.Bookmarks) f.Bm = bm.Keys();
            f.Fd = tab < 0 ? null : fs.EffectiveRows(tab);
            if (cmp != null && cmpMode > 0) { f.Side = cmp.Side; f.SideMode = cmpMode; }
            f.Any = f.Bm != null || f.Fd != null || f.Side != null || f.Types != 7 || f.Comp != -1 || f.Thread >= 0 || f.From != long.MinValue || f.To != long.MaxValue || f.Rx != null || f.Hl >= 0;
            return f;
        }

        static bool Pass(Spec f, int i, byte[] sev, int[] comp, int[] thr, long[] key, string[] msg, ushort[] src, int[] line)
        {
            if ((f.Types & (1 << (sev[i] - 1))) == 0) return false;
            if (f.Comp != -1 && comp[i] != f.Comp) return false;
            if (f.Thread >= 0 && thr[i] != f.Thread) return false;
            long k = key[i];
            if (k < f.From || k > f.To) return false;
            if (f.Hl >= 0)
            {
                byte[] m = f.Marks;
                int hk = m != null && i < m.Length ? m[i] : 0;
                if (f.Hl == 0 ? hk == 0 : hk != f.Hl) return false;
            }
            if (f.Side != null && !CompareResult.Passes(f.Side[i], f.SideMode)) return false;
            if (f.Bm != null && (line[i] <= 0 || !f.Bm.Contains(Bookmarks.Key(src[i], line[i])))) return false;
            if (f.Fd != null && !f.Fd.Contains(i)) return false;
            if (f.Rx != null && f.Rx.IsMatch(msg[i]) == f.Exclude) return false;
            return true;
        }

        void RebuildView(bool goEnd)
        {
            if (loading) return;
            int gen = ++viewGen;
            Spec f = MakeSpec();
            Store s = st;
            int n = s.Count;
            int[] order = s.Order;
            if (!f.Any)
            {
                int[] all = new int[Math.Max(n, 16)];
                Array.Copy(order, all, n);
                ApplyView(gen, all, n, n, goEnd);
                return;
            }
            filtering = true;
            UpdateStatus();
            byte[] sev = s.Sev;
            int[] comp = s.Comp, thr = s.Thread;
            long[] key = s.Key;
            string[] msg = s.Msg;
            ushort[] srcA = s.Src;
            int[] lineA = s.Line;
            Task.Factory.StartNew(delegate
            {
                int count;
                int[] v = ViewFilter.Run(n, delegate (int a, int b, int[] o)
                {
                    int m = 0;
                    for (int k = a; k < b; k++)
                    {
                        int i = order[k];
                        if (Pass(f, i, sev, comp, thr, key, msg, srcA, lineA)) o[m++] = i;
                    }
                    return m;
                }, delegate { return gen != viewGen; }, out count);
                if (v == null) return;
                SafeInvoke(delegate { ApplyView(gen, v, count, n, goEnd); });
            });
        }

        void ApplyView(int gen, int[] v, int m, int n0, bool goEnd)
        {
            if (gen != viewGen || loading) return;
            filtering = false;
            view = v;
            viewCount = m;
            CatchUp(n0, false);
            int target;
            if (goEnd) target = viewCount - 1;
            else if (selEntry >= 0 && selEntry < st.Count) target = NearestPos(selEntry);
            else target = viewCount > 0 ? 0 : -1;
            suppress = true;
            grid.ResetSelection();
            grid.SetView(view, viewCount);
            suppress = false;
            grid.EmptyTitle = st.Count == 0 ? "No log entries found" : "No entries match the current filters";
            grid.EmptyText = st.Count == 0 ? "The file is empty or is not a text log." : "Loosen a filter, or select Clear all to show every entry again.";
            if (target >= 0) SelectPos(target, goEnd ? 2 : 1);
            else ShowDetails();
            SyncChips();
            RecountTabs();
            RebuildFind();
            UpdateStatus();
            Action rows = afterRows;
            afterRows = null;
            if (rows != null) rows();
            Action after = afterView;
            afterView = null;
            if (after != null) after();
        }

        void CatchUp(int from, bool live)
        {
            int n = st.Count;
            if (from >= n) return;
            Spec f = MakeSpec();
            for (int o = from; o < n; o++)
            {
                int i = st.Order[o];
                if (f.Any && !Pass(f, i, st.Sev, st.Comp, st.Thread, st.Key, st.Msg, st.Src, st.Line)) continue;
                if (viewCount == view.Length) Array.Resize(ref view, Math.Max(16, view.Length * 2));
                view[viewCount] = i;
                if (live) MarkHit(viewCount);
                viewCount++;
            }
        }

        void MarkHit(int p)
        {
            if (findRx == null || hitMask == null) return;
            int i = view[p];
            if (!findRx.IsMatch(st.Msg[i])) return;
            if (i >= hitMask.Length) Array.Resize(ref hitMask, Math.Max(st.Cap, i + 1));
            hitMask[i] = 1;
            if (hitCount == hitPos.Length) Array.Resize(ref hitPos, Math.Max(16, hitPos.Length * 2));
            hitPos[hitCount++] = p;
        }

        int NearestPos(int e)
        {
            int[] rank = st.Rank;
            int r = rank[e], lo = 0, hi = viewCount;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (rank[view[mid]] < r) lo = mid + 1; else hi = mid;
            }
            return Math.Min(lo, viewCount - 1);
        }

        Regex MakeRx(string text, bool regex, out bool bad)
        {
            bad = false;
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                return IdNames.Widen(new Regex(regex ? text : Regex.Escape(text), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled));
            }
            catch (ArgumentException)
            {
                bad = true;
                return null;
            }
        }

        void ApplyFilterText()
        {
            bool bad;
            Regex rx = MakeRx(fs.Text, fs.Regex, out bad);
            if (bad)
            {
                fs.Text = "";
                fs.Regex = fs.Exclude = false;
                Note("That pattern is not valid, so no filter was set.");
                return;
            }
            filterRx = rx;
            RebuildView(false);
        }

        // Takes every filter chip away. The tab and the search text stay.
        void ClearFilters()
        {
            fs.Clear();
            filterRx = null;
            RebuildView(false);
        }

        void ShowRowMenu(Point at)
        {
            int p = CurPos();
            if (p < 0) return;
            int i = view[p];
            rowMenu.Items.Clear();
            int n = grid.SelHi - grid.SelLo + 1;
            rowMenu.Items.Add(Item(n > 1 ? string.Format("Copy {0:N0} rows", n) : "Copy row", "Ctrl+C", true, delegate { CopySelection(false); }));
            rowMenu.Items.Add(Item("Copy message text", "", true, delegate { CopySelection(true); }));
            rowMenu.Items.Add(Item("Copy for ticket", "Ctrl+Shift+C", true, delegate { CopyTicket(); }));
            rowMenu.Items.Add(new ToolStripSeparator());
            rowMenu.Items.Add(Item("Explain this line", "Ctrl+E", true, delegate { ExplainThisLine(); }));
            bool markable = CanMarkRow(i);
            bool marked = markable && bm.Has(st.Src[i], st.Line[i]);
            rowMenu.Items.Add(Item(marked ? "Remove bookmark" : n > 1 ? "Bookmark " + n.ToString("N0") + " rows" : "Bookmark", "Ctrl+F2", markable, delegate { ToggleBookmark(); }));
            rowMenu.Items.Add(Item(markable && bm.NoteOf(st.Src[i], st.Line[i]) != null ? "Edit note\u2026" : "Add note\u2026", "Ctrl+Shift+M", markable, delegate { AddNote(); }));
            rowMenu.Items.Add(new ToolStripSeparator());
            int th = st.Thread[i];
            int ci = st.Comp[i];
            rowMenu.Items.Add(Item(th >= 0 ? "Show only thread " + th.ToString(CultureInfo.InvariantCulture) : "Show only this thread", "", th >= 0, delegate { OnlyThread(); }));
            rowMenu.Items.Add(Item(ci >= 0 ? "Show only " + st.CompNames[ci] : "Show only this component", "", ci >= 0, delegate { OnlyComp(); }));
            bool hasTime = st.Time[i] != Store.NoTime;
            rowMenu.Items.Add(Item("Hide rows before this one", "", hasTime, delegate { HideBefore(true); }));
            rowMenu.Items.Add(Item("Hide rows after this one", "", hasTime, delegate { HideBefore(false); }));
            List<uint> found = Codes.Find(st.Msg[i]);
            if (found.Count > 0)
            {
                rowMenu.Items.Add(new ToolStripSeparator());
                uint u = found[0];
                string code = Codes.Describe(u).Title;
                rowMenu.Items.Add(Item("Look up " + code, "", true, delegate { ShowLookup(code); }));
            }
            rowMenu.Items.Add(new ToolStripSeparator());
            rowMenu.Items.Add(Item(ci >= 0 ? "Highlight " + st.CompNames[ci] + "\u2026" : "Add highlight rule\u2026", "", true, delegate { AddHighlightFromRow(); }));
            rowMenu.Items.Add(Item("Clear filters", "", true, delegate { ClearFilters(); }));
            rowMenu.Show(grid, at);
        }

        void OnlyThread()
        {
            int p = CurPos();
            if (p < 0) return;
            int th = st.Thread[view[p]];
            if (th < 0) return;
            ApplyThreadFilter(th);
        }

        void OnlyComp()
        {
            int p = CurPos();
            if (p < 0) return;
            int c = st.Comp[view[p]];
            if (c < 0) return;
            ApplyComponentFilter(st.CompNames[c]);
        }

        void HideBefore(bool earlier)
        {
            int p = CurPos();
            if (p < 0) return;
            int i = view[p];
            if (st.Time[i] == Store.NoTime) return;
            if (earlier) fs.From = st.Key[i]; else fs.To = st.Key[i];
            RebuildView(false);
        }

        // ---------- find ----------

        void ApplyFindText()
        {
            bool bad;
            Regex rx = MakeRx(fs.Find, regexMode, out bad);
            if (bad) { SyncSearchBadge("Invalid pattern", false); return; }
            findRx = rx;
            jumpOnFind = rx != null;
            RebuildFind();
        }

        void RebuildFind()
        {
            int gen = ++findGen;
            Regex rx = findRx;
            grid.Highlight = rx;
            if (rx == null)
            {
                hitMask = null;
                hitCount = 0;
                grid.Hits = null;
                grid.Invalidate();
                UpdateFindCount();
                return;
            }
            int[] v = view;
            int m = viewCount;
            string[] msg = st.Msg;
            int cap = Math.Max(st.Cap, 1);
            SyncSearchBadge("Searching\u2026", false);
            Task.Factory.StartNew(delegate
            {
                byte[] mask = new byte[cap];
                int found;
                int[] hits = ViewFilter.Run(m, delegate (int a, int b, int[] o)
                {
                    int c = 0;
                    for (int p = a; p < b; p++)
                    {
                        int i = v[p];
                        if (!rx.IsMatch(msg[i])) continue;
                        mask[i] = 1;
                        o[c++] = p;
                    }
                    return c;
                }, delegate { return gen != findGen; }, out found);
                if (hits == null) return;
                SafeInvoke(delegate { ApplyFind(gen, mask, hits, found, m); });
            });
        }

        void ApplyFind(int gen, byte[] mask, int[] pos, int k, int scanned)
        {
            if (gen != findGen || loading) return;
            hitMask = mask;
            hitPos = pos;
            hitCount = k;
            for (int p = scanned; p < viewCount; p++) MarkHit(p);
            grid.Hits = hitMask;
            grid.Invalidate();
            if (jumpOnFind)
            {
                jumpOnFind = false;
                int cur = CurPos();
                bool onHit = cur >= 0 && hitMask != null && view[cur] < hitMask.Length && hitMask[view[cur]] != 0;
                if (hitCount > 0 && !onHit) FindStep(1);
            }
            UpdateFindCount();
        }

        void FindStep(int dir)
        {
            if (findRx == null) { FocusSearch(false); return; }
            if (hitCount == 0) { Note("No matches in the current view."); return; }
            int cur = CurPos(), lo = 0, hi = hitCount;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (hitPos[mid] <= cur) lo = mid + 1; else hi = mid;
            }
            int k;
            if (dir > 0) k = lo < hitCount ? lo : 0;
            else
            {
                k = lo - 1;
                if (k >= 0 && hitPos[k] == cur) k--;
                if (k < 0) k = hitCount - 1;
            }
            SelectPos(hitPos[k], 1);
        }

        void ErrStep(int dir)
        {
            int n = viewCount;
            if (n == 0) return;
            int cur = CurPos();
            int start0 = cur < 0 ? (dir > 0 ? -1 : n) : cur;
            for (int s = 1; s <= n; s++)
            {
                int p = (int)((((long)start0 + (long)dir * s) % n + n) % n);
                if (st.Sev[view[p]] == 3) { SelectPos(p, 1); return; }
            }
            Note("No errors in the current view.");
        }

        void UpdateFindCount()
        {
            if (findRx == null) { SyncSearchBadge("", false); return; }
            if (hitCount == 0) { SyncSearchBadge("No matches", false); return; }
            int cur = CurPos(), lo = 0, hi = hitCount;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (hitPos[mid] < cur) lo = mid + 1; else hi = mid;
            }
            SyncSearchBadge(lo < hitCount && hitPos[lo] == cur
                ? string.Format("{0:N0} / {1:N0}", lo + 1, hitCount)
                : string.Format("{0:N0} matches", hitCount), true);
        }

        // ---------- selection and details ----------

        int CurPos()
        {
            int c = grid.Cur;
            return c >= 0 && c < viewCount ? c : -1;
        }

        void SelectPos(int p, int align)
        {
            if (viewCount == 0) return;
            grid.Select(p, false, align);
        }

        void OnSelChanged()
        {
            int p = CurPos();
            if (p >= 0) selEntry = view[p];
            ShowDetails();
            UpdateStatus();
            UpdateFindCount();
        }

        // ---------- highlights ----------

        void RebuildMarks()
        {
            int gen = ++markGen;
            List<HighlightRule> active = new List<HighlightRule>();
            foreach (HighlightRule r in rules) if (r.On && r.Rx != null && active.Count < 250) active.Add(r);
            HighlightRule[] rs = active.ToArray();
            markRules = rs;
            grid.MarkRules = rs;
            if (fs.Highlight != null && fs.Highlight != "*" && !HasRule(rs, fs.Highlight)) fs.Highlight = null;
            if (rs.Length == 0 || st.Count == 0)
            {
                bool wasFiltered = fs.Highlight != null;
                marks = null;
                grid.Marks = null;
                markCounts = new int[rs.Length];
                markAny = 0;
                if (rs.Length == 0) fs.Highlight = null;
                grid.Invalidate();
                if (wasFiltered && rs.Length == 0) RebuildView(false);
                else ShowDetails();
                return;
            }
            Store s = st;
            int n = s.Count, cap = Math.Max(s.Cap, n);
            string[] msg = s.Msg;
            int[] comp = s.Comp;
            string[] names = s.CompNames.ToArray();
            Task.Factory.StartNew(delegate
            {
                byte[] m = new byte[cap];
                int chunks = ViewFilter.Chunks(n);
                int[][] partCounts = new int[chunks][];
                int[] partAny = new int[chunks];
                bool ok = ViewFilter.ForChunks(n, delegate (int ch, int a, int b)
                {
                    int[] cc = new int[rs.Length];
                    int an = 0;
                    for (int i = a; i < b; i++)
                    {
                        int c = comp[i];
                        string cn = c >= 0 && c < names.Length ? names[c] : null;
                        for (int k = 0; k < rs.Length; k++)
                        {
                            if (rs[k].Matches(msg[i], cn)) { m[i] = (byte)(k + 1); cc[k]++; an++; break; }
                        }
                    }
                    partCounts[ch] = cc;
                    partAny[ch] = an;
                }, delegate { return gen != markGen; });
                if (!ok) return;
                int[] counts = new int[rs.Length];
                int any = 0;
                for (int ch = 0; ch < chunks; ch++)
                {
                    any += partAny[ch];
                    for (int k = 0; k < rs.Length; k++) counts[k] += partCounts[ch][k];
                }
                SafeInvoke(delegate
                {
                    if (gen != markGen || s != st) return;
                    marks = m;
                    markCounts = counts;
                    markAny = any;
                    MarkRange(n, st.Count);
                    grid.Marks = marks;
                    if (fs.Highlight != null) RebuildView(false);
                    else { grid.Invalidate(); ShowDetails(); }
                });
            });
        }

        static bool HasRule(HighlightRule[] rs, string name)
        {
            foreach (HighlightRule r in rs) if (string.Equals(r.Name, name, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        void MarkRange(int from, int to)
        {
            if (marks == null || markRules.Length == 0) return;
            if (marks.Length < to) { Array.Resize(ref marks, Math.Max(st.Cap, to)); grid.Marks = marks; }
            for (int i = from; i < to; i++)
            {
                int c = st.Comp[i];
                string cn = c >= 0 && c < st.CompNames.Count ? st.CompNames[c] : null;
                for (int k = 0; k < markRules.Length; k++)
                {
                    if (markRules[k].Matches(st.Msg[i], cn))
                    {
                        marks[i] = (byte)(k + 1);
                        if (k < markCounts.Length) markCounts[k]++;
                        markAny++;
                        break;
                    }
                }
            }
        }

        static Bitmap Dot(Color c)
        {
            int s = Dpi.S(16);
            Bitmap b = new Bitmap(s, s);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                using (SolidBrush br = new SolidBrush(c)) g.FillEllipse(br, s * 0.2f, s * 0.2f, s * 0.6f, s * 0.6f);
            }
            return b;
        }

        // The highlight rules as a filter: all rows, the rows of any rule, or one rule's rows.
        void ShowHlMenu(Point at)
        {
            ContextMenuStrip m = NewMenu();
            m.ShowCheckMargin = true;
            m.ShowImageMargin = true;
            int cur = fs.Highlight == null ? -1 : fs.Highlight == "*" ? 0 : 1;
            ToolStripMenuItem all = Item("All rows", "", true, delegate { SetHlFilter(-1); });
            all.Checked = cur < 0;
            m.Items.Add(all);
            ToolStripMenuItem any = Item("Rows with any highlight", markAny.ToString("N0"), markRules.Length > 0, delegate { SetHlFilter(0); });
            any.Checked = cur == 0;
            m.Items.Add(any);
            if (markRules.Length > 0) m.Items.Add(new ToolStripSeparator());
            for (int k = 0; k < markRules.Length; k++)
            {
                int idx = k + 1;
                ToolStripMenuItem mi = Item(markRules[k].Name, (k < markCounts.Length ? markCounts[k] : 0).ToString("N0"), true, delegate { SetHlFilter(idx); });
                mi.Image = Dot(markRules[k].Color);
                mi.Checked = string.Equals(fs.Highlight, markRules[k].Name, StringComparison.OrdinalIgnoreCase);
                m.Items.Add(mi);
            }
            m.Items.Add(new ToolStripSeparator());
            m.Items.Add(Item("Edit highlight rules\u2026", "", true, delegate { OpenSettings(SettingsCatalog.Highlights); }));
            m.Show(this, PointToClient(at));
        }

        void HlStep(int dir)
        {
            int n = viewCount;
            if (n == 0) return;
            if (marks == null || markRules.Length == 0) { Note("No highlight rules match. Add rules under Settings > Highlights."); return; }
            int cur = CurPos();
            int start0 = cur < 0 ? (dir > 0 ? -1 : n) : cur;
            for (int k = 1; k <= n; k++)
            {
                int p = (int)((((long)start0 + (long)dir * k) % n + n) % n);
                int i = view[p];
                if (i < marks.Length && marks[i] != 0) { SelectPos(p, 1); return; }
            }
            Note("No highlighted rows in the current view.");
        }

        void AddHighlightFromRow()
        {
            int p = CurPos();
            string seed = tMsg.SelectionLength > 0 && tMsg.SelectionLength < 200 ? tMsg.SelectedText.Trim() : null;
            if (string.IsNullOrEmpty(seed) && p >= 0)
            {
                int c = st.Comp[view[p]];
                if (c >= 0) seed = st.CompNames[c];
            }
            HighlightRule r = new HighlightRule();
            r.Pattern = seed ?? "";
            r.Label = seed ?? "";
            OpenSettingsWithRule(r);
        }

        void GoToLine()
        {
            if (viewKind != ViewKind.Logs || st.Count == 0 || loading) return;
            LeaveHome();
            int p0 = CurPos();
            int src = p0 >= 0 ? st.Src[view[p0]] : 0;
            string name = st.Sources[src].Name;
            using (LineForm f = new LineForm(name, theme))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                int want = f.Value;
                int found = SelectLine(src, want);
                if (found == 0) { Note("Line " + want.ToString("N0") + " is past the end of " + name + " or hidden by filters."); return; }
                grid.Focus();
                if (found == 2) Note("Line " + want.ToString("N0") + " has no entry of its own in this view. Showing the next one.");
            }
        }

        void UpdateStatus()
        {
            if (loading)
            {
                status.LeftText = "Reading\u2026";
            }
            else if (!noteTimer.Enabled)
            {
                string text = "";
                if (st.Sources.Count == 0) text = "No log open";
                else if (filtering) text = "Filtering\u2026";
                else
                {
                    int n = viewCount > 0 && grid.Cur >= 0 ? grid.SelHi - grid.SelLo + 1 : 0;
                    int p = CurPos();
                    string sel = n > 1 ? string.Format("{0:N0} rows selected", n) : p >= 0 ? string.Format("Row {0:N0}", p + 1) : "";
                    text = sel.Length > 0 && loadSummary.Length > 0 ? sel + "   \u00b7   " + loadSummary : sel + loadSummary;
                }
                status.LeftText = text;
            }
            status.RightText = StatusRight();
            status.Invalidate();
            SyncTimeline();
        }

        // N entries, the files, their size and the version, with a dot between.
        string StatusRight()
        {
            List<string> parts = new List<string>();
            int n = st.Sources.Count;
            if (n > 0)
            {
                parts.Add(viewCount == st.Count ? string.Format("{0:N0} {1}", st.Count, st.Count == 1 ? "entry" : "entries") : string.Format("{0:N0} of {1:N0} entries", viewCount, st.Count));
                long size = 0;
                foreach (LogSource s in st.Sources) size += Math.Max(s.Pos, s.Size);
                if (n == 1)
                {
                    LogSource s0 = st.Sources[0];
                    parts.Add(s0.Name + " (" + Parser.FormatName(s0.Format) + (s0.Partial ? ", partial" : "") + ")");
                }
                else if (cmp != null) parts.Add("A and B lined up by their messages");
                else parts.Add(n + " files merged by time");
                if (cmp == null) parts.Add(Fmt.Size(size));
            }
            parts.Add("LogVice " + UpdatesUi.Have);
            return string.Join("  \u00b7  ", parts.ToArray());
        }

        void RefreshCounts()
        {
            RecountTabs();
            SyncTopBar();
        }

        void RefreshFilesUi()
        {
            int n = st.Sources.Count;
            if (cmp != null) Text = TitlePrefix + "Compare - LogVice";
            else if (n == 0) Text = TitlePrefix + "LogVice";
            else if (n == 1) Text = TitlePrefix + st.Sources[0].Name + " - LogVice";
            else Text = TitlePrefix + n + " files - LogVice";
            SyncTopBar();
            UpdateStatus();
        }

        void CopySelection(bool messageOnly)
        {
            if (viewCount == 0 || grid.Cur < 0) return;
            int lo = grid.SelLo, hi = grid.SelHi;
            int cnt = hi - lo + 1;
            const int limit = 50000;
            StringBuilder sb = new StringBuilder();
            for (int p = lo; p <= hi && p - lo < limit; p++)
            {
                if (p < 0 || p >= viewCount) continue;
                int i = view[p];
                if (messageOnly)
                {
                    sb.Append(st.Msg[i]).Append("\r\n");
                    continue;
                }
                int c = st.Comp[i], th = st.Thread[i];
                sb.Append(Fmt.Time(st.Time[i])).Append('\t')
                  .Append(c >= 0 ? st.CompNames[c] : "").Append('\t')
                  .Append(th >= 0 ? th.ToString(CultureInfo.InvariantCulture) : "").Append('\t')
                  .Append(st.Msg[i]).Append("\r\n");
            }
            if (sb.Length == 0) return;
            try
            {
                Clipboard.SetText(sb.ToString());
                Note(cnt > limit ? string.Format("Copied the first {0:N0} of {1:N0} rows.", limit, cnt) : string.Format("Copied {0:N0} row{1}.", cnt, cnt == 1 ? "" : "s"));
            }
            catch (Exception)
            {
                Note("The clipboard is busy. Try again.");
            }
        }

        void ShowLookup(string code)
        {
            Telemetry.Count("error_lookup");
            if (lookup == null || lookup.IsDisposed)
            {
                lookup = new LookupForm();
                lookup.Owner = this;
                lookup.ApplyTheme(theme);
                lookup.StartPosition = FormStartPosition.Manual;
                lookup.Location = new Point(Left + Math.Max(0, (Width - lookup.Width) / 2), Top + Dpi.S(150));
            }
            if (code != null) lookup.SetCode(code);
            if (!lookup.Visible) lookup.Show();
            lookup.Activate();
            lookup.FocusInput();
        }
    }
}
