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
        // The text in the detail pane while no row is selected. The new layout has other keys for places.
        static string DetailHelp(bool newLayout)
        {
            return "Select a row to see the full entry. Error codes in the message are links to Error lookup.\r\n\r\n" +
                "Ctrl+O  open logs          Ctrl+Shift+O  merge in\r\n" +
                (newLayout ? "Alt+5   browse logs        Ctrl+,         settings\r\n" : "Ctrl+B  browse logs        Ctrl+,         settings\r\n") +
                "Ctrl+F  find               F3 / Shift+F3  next / previous match\r\n" +
                "F8      next error         Shift+F8       previous error\r\n" +
                "F7      next highlight     Shift+F7       previous highlight\r\n" +
                "Ctrl+G  go to line         Alt+Home       " + (newLayout ? "home" : "start page") + "\r\n" +
                "Ctrl+L  error lookup       F5             reload\r\n" +
                "Ctrl+I  follow an item    Ctrl+S         save session\r\n" +
                "Alt+Left / Alt+Right  back / forward    Ctrl+Shift+C  copy for ticket\r\n" +
                "Ctrl+F2  bookmark rows     F2 / Shift+F2  next / previous bookmark\r\n" +
                "Ctrl+Shift+M  add a note   Esc            show all times again\r\n" +
                "Ctrl+C  copy rows          Ctrl+A         select all rows\r\n" +
                "Ctrl+K  commands" + (newLayout ? "           Ctrl+B         fold the sidebar" : "");
        }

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
        int hlFilter = -1;
        int partsAdded;
        string[] chosenPaths;
        List<Codes.Span> links = new List<Codes.Span>();
        Font linkFont;
        int tipLink = -2;
        LoadToken loadTok;
        string lastDir;
        string loadSummary = "";
        int types = 7;
        string compName;
        int threadF = -1;
        long fromK = long.MinValue, toK = long.MaxValue;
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

        HeaderBar header;
        ChipRow chipRow;
        BarPanel filterBar;
        FlatButton bBack, bForward, bHome, bOpen, bBrowse, bFollow, bLive, bStop, bReload, bLookup, bTheme, bSettings, bHelp;
        FlatButton bFindPrev, bFindNext, bErrPrev, bErrNext;
        StatChip cEntries, cErr, cWarn, cInfo;
        FluentButton bExcl, bRegex, bComp, bHl, bFrom, bTo, bClear;
        FluentTextBox tFind, tFilter, tThread;
        Panel content;
        SplitContainer split;
        LogGrid grid;
        StartPage start;
        DropOverlay drop;
        CardPanel detailCard;
        FlowLayoutPanel metaFlow, actFlow;
        SeverityBadge badge;
        MetaItem mTime, mDelta, mLine, mComp, mThread, mSource, mFile, mHl;
        FluentButton aThread, aComp, aFrom, aTo, aCopy, aExplain;
        Panel body;
        RichTextBox tMsg;
        CodePanel codes;
        StatusBar status;
        ToolTip tips;
        MenuRenderer renderer;
        ContextMenuStrip compMenu, rowMenu, hlMenu;
        LookupForm lookup;
        BrowseView browse;
        enum ViewKind { Logs, Browse }
        ViewKind viewKind = ViewKind.Logs;
        List<LogLocation> localLocations;
        volatile int discoverGen;
        readonly Timer tailTimer = new Timer();
        readonly Timer filterTimer = new Timer();
        readonly Timer findTimer = new Timer();
        readonly Timer threadTimer = new Timer();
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
            BuildHeader();
            BuildChipRow();
            BuildTimeline();
            BuildCompareBar();
            BuildFilterBar();
            BuildContent();
            BuildCheckBar();
            status = new StatusBar();
            status.Dock = DockStyle.Bottom;

            info = new InfoBar();
            info.Dock = DockStyle.Top;
            info.Visible = false;
            info.SetTips(tips);
            info.Action.Click += delegate { ShowWhatsNew(); };

            Controls.Add(content);
            Controls.Add(checkBar);
            Controls.Add(filterBar);
            Controls.Add(timeline);
            Controls.Add(cmpBar);
            Controls.Add(chipRow);
            Controls.Add(info);
            Controls.Add(header);
            Controls.Add(status);
            BuildShell();
            BuildPalette();

            compMenu = NewMenu();
            rowMenu = NewMenu();
            hlMenu = NewMenu();
            rules = HighlightRule.Load();

            // Registered after the first paint (OnLoad).
            start.AllowDrop = false;
            grid.Tint = Settings.GetBool("Tint", true);
            grid.ShowLines = Settings.GetBool("LineNumbers", true);
            grid.SetDensity(Settings.GetInt("Density", 1, 0, 2));
            grid.Bm = bm;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += OnUserPreference;
            RecentCheck.Changed += delegate { SafeInvoke(delegate { start.UpdateFound(); }); };

            tailTimer.Interval = 1000;
            tailTimer.Tick += delegate { TailTick(); };
            filterTimer.Interval = 300;
            filterTimer.Tick += delegate { filterTimer.Stop(); if (tFilter.Text.Length > 0) Telemetry.Count("filter"); ApplyFilterText(); };
            findTimer.Interval = 250;
            findTimer.Tick += delegate { findTimer.Stop(); if (tFind.Text.Length > 0) Telemetry.Count("find"); ApplyFindText(); };
            threadTimer.Interval = 350;
            threadTimer.Tick += delegate { threadTimer.Stop(); if (tThread.Text.Length > 0) Telemetry.Count("filter"); ApplyThreadText(); };
            noteTimer.Interval = 4000;
            noteTimer.Tick += delegate { noteTimer.Stop(); UpdateStatus(); };

            InitSessions();
            InitNames();
            InitWatch();
            Resize += delegate { FitRows(); FitDetail(); };
            FitRows();
            FormClosing += delegate { if (!eggMode) SaveWindow(); };
            FormClosed += delegate
            {
                Microsoft.Win32.SystemEvents.UserPreferenceChanged -= OnUserPreference;
                tailTimer.Stop();
                StoryStop();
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

        FlatButton Flat(string name, Glyph glyph, string text, string tip, EventHandler click)
        {
            FlatButton b = new FlatButton(text, glyph);
            b.Name = name;
            if (click != null) b.Click += Safe.Wrap(click);
            if (!string.IsNullOrEmpty(tip)) tips.SetToolTip(b, tip);
            return b;
        }

        StatChip Chip(string label, int tone, string tip, EventHandler click)
        {
            StatChip c = new StatChip(label, tone);
            c.Click += Safe.Wrap(click);
            tips.SetToolTip(c, tip);
            return c;
        }

        void BuildHeader()
        {
            header = new HeaderBar();
            header.Dock = DockStyle.Top;
            bBack = Flat(HeaderFold.Back, Glyph.Back, "", "Back to the logs you had open before (Alt+Left)", delegate { NavGo(false); });
            bBack.Enabled = false;
            bForward = Flat(HeaderFold.Forward, Glyph.Forward, "", "Forward to the logs you left with Back (Alt+Right)", delegate { NavGo(true); });
            bForward.Enabled = false;
            bHome = Flat(HeaderFold.Start, Glyph.Home, "Start", "The start page (Alt+Home)", delegate { ToggleHome(); });
            bOpen = Flat(HeaderFold.Open, Glyph.Open, "Open", "Open log files (Ctrl+O), merge more in, open a recent file or look around with made-up logs", delegate { OpenMenu().Show(bOpen, new Point(0, bOpen.Height)); });
            bOpen.Trailing = Glyph.Chevron;
            BuildViewsButton();
            bBrowse = Flat(HeaderFold.Browse, Glyph.Browse, "Browse", "Find ConfigMgr, Intune and Windows logs on this or another computer (Ctrl+B)", delegate { if (viewKind == ViewKind.Browse) ShowView(ViewKind.Logs); else OpenBrowse(null); });
            bFollow = Flat(HeaderFold.Follow, Glyph.Follow, "Follow", "Pick an app, update, package or baseline from the ConfigMgr client and see every log line about it in one timeline (Ctrl+I)", delegate { FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); });
            bLive = Flat(HeaderFold.Live, Glyph.Live, "Live", "Follow the files as new lines are written, or pause", delegate { if (!bLive.Checked) Telemetry.Count("live_on"); SetLive(!bLive.Checked); });
            bLive.LiveDot = true;
            bSave = Flat(HeaderFold.Save, Glyph.Save, "Save", "Save the open logs and filters as a session (Ctrl+S), copy rows for a ticket (Ctrl+Shift+C), or export the rows shown as CSV or an HTML report", delegate { SaveMenu().Show(bSave, new Point(0, bSave.Height)); });
            bSave.Trailing = Glyph.Chevron;
            bStop = Flat(HeaderFold.Stop, Glyph.Stop, "Stop", "Stop reading and show what has been read so far", delegate { if (loadTok != null) loadTok.State = 1; });
            bStop.Outline = true;
            bStop.Wanted = false;
            bReload = Flat(HeaderFold.Reload, Glyph.Reload, "Reload", "Read the open files again (F5)", delegate { Reload(); });
            bLookup = Flat(HeaderFold.Lookup, Glyph.Lookup, "Lookup", "Explain an error code (Ctrl+L)", delegate { ShowLookup(null); });
            bTheme = Flat(HeaderFold.Theme, Glyph.Palette, "", "Change the theme", delegate { CycleTheme(); });
            bSettings = Flat(HeaderFold.Settings, Glyph.Gear, "", "Settings (Ctrl+,)", delegate { OpenSettings(null); });
            bHelp = Flat(HeaderFold.Help, Glyph.Help, "", "Help: the start page, what's new, keyboard shortcuts, the command line and About LogVice (F1)", delegate { HelpMenu().Show(bHelp, new Point(bHelp.Width, bHelp.Height), ToolStripDropDownDirection.BelowLeft); });
            header.AddButtons(bBack, bForward, bHome, bOpen, bViews, bBrowse, bFollow, bLive, MakeWatchButton(), bSave, bStop, bReload, bLookup, bTheme, bSettings, bHelp);
            header.More.Click += Safe.Wrap(delegate { MoreMenu().Show(header.More, new Point(header.More.Width, header.More.Height), ToolStripDropDownDirection.BelowLeft); });
            tips.SetToolTip(header.More, "More: the buttons that do not fit in the window");
            SetLive(Settings.GetBool("Live", true));
        }

        void BuildChipRow()
        {
            cEntries = Chip("Entries", 0, "Every entry in the open logs. Click to show all severities again", delegate { types = 7; SyncChips(); RebuildView(false); });
            cErr = Chip("Errors", 2, "Show or hide errors", delegate { ToggleSeverity(3); });
            cWarn = Chip("Warnings", 1, "Show or hide warnings", delegate { ToggleSeverity(2); });
            cInfo = Chip("Info", 3, "Show or hide information rows", delegate { ToggleSeverity(1); });
            tFind = new FluentTextBox(Glyph.Search, "Find (Ctrl+F)");
            tFind.Width = Dpi.S(280);
            tFind.TextChanged += delegate { if (!suppress) { findTimer.Stop(); findTimer.Start(); } };
            tFind.Box.KeyDown += OnFindKey;
            bFindPrev = Flat("FindPrev", Glyph.Up, "", "Previous match (Shift+F3)", delegate { FindStep(-1); });
            bFindNext = Flat("FindNext", Glyph.Down, "", "Next match (F3)", delegate { FindStep(1); });
            bErrPrev = Flat("ErrPrev", Glyph.ErrUp, "", "Previous error (Shift+F8)", delegate { ErrStep(-1); });
            bErrNext = Flat("ErrNext", Glyph.ErrDown, "", "Next error (F8)", delegate { ErrStep(1); });
            BuildMarkedChip();
            BuildFindingsChip();
            chipRow = new ChipRow(cEntries, cErr, cWarn, cInfo, cMarked, cFindings, tFind, bFindPrev, bFindNext, bErrPrev, bErrNext);
            chipRow.Dock = DockStyle.Top;
        }

        void ToggleSeverity(int sev)
        {
            types ^= 1 << (sev - 1);
            if (!suppress) Telemetry.Count("filter");
            SyncChips();
            if (!suppress) RebuildView(false);
        }

        // The severity chips show which kinds of rows are in the list.
        void SyncChips()
        {
            cErr.Selected = (types & 4) != 0;
            cWarn.Selected = (types & 2) != 0;
            cInfo.Selected = (types & 1) != 0;
            cEntries.Selected = types == 7;
            cErr.Emphasis = cWarn.Emphasis = cInfo.Emphasis = types != 7;
            chipRow.Invalidate(true);
        }

        // In a low window the row of counts is shorter.
        void FitRows()
        {
            if (chipRow == null) return;
            int h = ChipRow.RowHeight(ClientSize.Height);
            if (chipRow.Height != h) chipRow.Height = h;
            if (cmpBar != null) { int ch = CompareBar.RowHeight(ClientSize.Height); if (cmpBar.Height != ch) cmpBar.Height = ch; }
            if (timeline != null)
            {
                int th = ClientSize.Height < Dpi.S(740) ? Dpi.S(22) : Dpi.S(28);
                if (timeline.Height != th) timeline.Height = th;
            }
        }

        bool detailLow;

        // The detail pane under the list fits a low window: the meta row and the buttons get tighter, the message keeps
        // at least two lines (and the codes card room to show) and the list keeps at least 8 rows.
        void FitDetail()
        {
            if (split == null || detailCard == null || grid == null || !split.IsHandleCreated) return;
            bool low = ClientSize.Height < Dpi.S(780);
            if (low != detailLow)
            {
                detailLow = low;
                int right = Dpi.S(low ? 14 : 22), bottom = Dpi.S(low ? 2 : 6);
                foreach (Control c in metaFlow.Controls) c.Margin = new Padding(0, c == badge ? Dpi.S(low ? 2 : 5) : 0, right, bottom);
                foreach (Control c in actFlow.Controls)
                {
                    c.Height = Dpi.S(low ? 26 : 30);
                    c.Margin = new Padding(0, 0, Dpi.S(6), Dpi.S(low ? 2 : 4));
                }
                detailCard.Padding = low ? new Padding(Dpi.S(16), Dpi.S(8), Dpi.S(14), Dpi.S(6)) : new Padding(Dpi.S(16), Dpi.S(12), Dpi.S(14), Dpi.S(10));
                metaFlow.PerformLayout();
                actFlow.PerformLayout();
            }
            int meta = metaFlow.Height + (noteCard != null && noteCard.Visible ? noteCard.Height : 0) + FindingLineHeight, act = actFlow.Visible ? actFlow.Height : 0;
            int bodyMin = Math.Max(tMsg.Font.Height * 2 + Dpi.S(14), Dpi.S(124));
            int need = detailCard.Padding.Vertical + meta + act + Dpi.S(2) + bodyMin;
            int listMin = grid.HeightFor(8) + StoryHeight;
            int total = split.Height;
            int gap = split.SplitterWidth;
            int p2 = Math.Min(need, Math.Max(Dpi.S(120), total - listMin - gap));
            int p1 = Math.Max(Dpi.S(60), Math.Min(listMin, total - p2 - gap));
            try
            {
                if (split.Panel2MinSize != p2) split.Panel2MinSize = p2;
                if (split.Panel1MinSize != p1) split.Panel1MinSize = p1;
                int want = total - p2 - gap;
                if (split.Panel2.Height < p2 && want >= p1) split.SplitterDistance = want;
            }
            catch (Exception) { }
        }

        void SetLive(bool on)
        {
            bLive.Checked = on;
            bLive.Text = on ? "Live" : "Paused";
            bLive.Invalidate();
            SyncShell();
            if (on && !loading && st.Sources.Count > 0) tailTimer.Start();
            else tailTimer.Stop();
            if (liveGone != null) UpdateStatus();
        }

        void BuildFilterBar()
        {
            filterBar = new BarPanel();
            filterBar.Dock = DockStyle.Top;
            filterBar.Height = Dpi.S(48);
            filterBar.Padding = new Padding(Dpi.S(12), 0, Dpi.S(12), Dpi.S(4));
            tFilter = new FluentTextBox(Glyph.Filter, "Filter rows");
            tFilter.TextChanged += delegate { if (!suppress) { filterTimer.Stop(); filterTimer.Start(); } };
            filterBar.Flex = tFilter;
            filterBar.FlexMin = Dpi.S(120);
            filterBar.FlexMax = Dpi.S(420);
            bExcl = Btn(ButtonKind.Standard, Glyph.None, "Exclude", "Hide matching rows instead of showing only them", null);
            bExcl.Toggle = true;
            bExcl.CheckedChanged += delegate { if (!suppress && filterRx != null) RebuildView(false); };
            bRegex = Btn(ButtonKind.Standard, Glyph.None, ".*", "Use regular expressions in filter and find", null);
            bRegex.Font = Fonts.Mono;
            bRegex.Width = bRegex.GetPreferredSize(Size.Empty).Width;
            bRegex.Toggle = true;
            bRegex.CheckedChanged += delegate { if (!suppress) { ApplyFilterText(); ApplyFindText(); } };
            bComp = Btn(ButtonKind.Standard, Glyph.None, "All components", "Show one component", delegate { ShowCompMenu(); });
            bComp.Trailing = Glyph.Chevron;
            bHl = Btn(ButtonKind.Standard, Glyph.Highlight, "Highlights", "Show only the rows of one highlight rule", delegate { ShowHlMenu(); });
            bHl.Trailing = Glyph.Chevron;
            bHl.Visible = false;
            tThread = new FluentTextBox(Glyph.None, "Thread");
            tThread.Width = Dpi.S(96);
            tThread.TextChanged += delegate { if (!suppress) { threadTimer.Stop(); threadTimer.Start(); } };
            bFrom = Btn(ButtonKind.Subtle, Glyph.None, "", "Remove this time limit", delegate { fromK = long.MinValue; bFrom.Visible = false; filterBar.PerformLayout(); RebuildView(false); });
            bTo = Btn(ButtonKind.Subtle, Glyph.None, "", "Remove this time limit", delegate { toK = long.MaxValue; bTo.Visible = false; filterBar.PerformLayout(); RebuildView(false); });
            foreach (FluentButton b in new FluentButton[] { bFrom, bTo })
            {
                b.Toggle = false;
                b.Trailing = Glyph.Close;
                b.Visible = false;
            }
            bClear = Btn(ButtonKind.Subtle, Glyph.Close, "Clear filters", "Show every entry again", delegate { ClearFilters(); });
            bClear.CanCompact = true;
            filterBar.AddLeft(tFilter, bExcl, bRegex, new BarSep(), bComp, bHl, tThread, bFrom, bTo, MakeFindingFilterButton());
            filterBar.AddRight(bClear);
        }

        void BuildContent()
        {
            content = new Panel();
            content.Dock = DockStyle.Fill;
            content.Padding = new Padding(Dpi.S(12), Dpi.S(2), Dpi.S(12), Dpi.S(4));

            grid = new LogGrid();
            grid.Dock = DockStyle.Fill;
            grid.SelectionChanged += delegate { if (!suppress) OnSelChanged(); };
            grid.RowMenu += delegate (object s, MouseEventArgs e) { ShowRowMenu(e.Location); };

            start = new StartPage();
            start.Dock = DockStyle.Fill;
            start.OpenRequested += delegate { PickFiles(false, null); };
            start.CheckRequested += delegate { CheckThisPc(); };
            start.BrowseRequested += delegate { OpenBrowse(null); };
            start.FollowRequested += delegate { FollowItemDialog(null); };
            start.CollectRequested += delegate { ShowCollect(null); };
            start.CompareRequested += delegate (string[] p) { ShowCompare(p); };
            start.DemoRequested += delegate { OpenDemo(); };
            start.ViewChosen += delegate (SavedView v) { OpenView(v); };
            start.OpenLocation += delegate (LogLocation l) { OpenBrowse(l); };
            start.OpenRecent += delegate (string[] p) { OpenAny(p, false); };
            start.PinToggled += delegate (RecentEntry en) { Settings.PinRecent(en.Paths, !en.Pinned); RefreshRecent(); };
            start.RecentRemoved += delegate (RecentEntry en) { Settings.RemoveRecent(en.Paths); RefreshRecent(); };
            start.ResumeRequested += delegate { LeaveHome(); };
            start.TryNewLayout += delegate { SetLayoutLater(true, true); };
            start.SetVersion(NewVersionChip(), NewVersionBar());

            split = new SplitContainer();
            split.Dock = DockStyle.Fill;
            split.Orientation = Orientation.Horizontal;
            split.FixedPanel = FixedPanel.Panel2;
            split.SplitterWidth = Dpi.S(8);
            split.TabStop = false;
            split.Panel1.Controls.Add(grid);
            split.Panel1.Controls.Add(start);
            split.Paint += delegate (object s, PaintEventArgs e)
            {
                Rectangle r = split.SplitterRectangle;
                int w = Dpi.S(36), h = Dpi.S(3);
                Draw.Fill(e.Graphics, new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h), h / 2f, theme.Divider);
            };

            detailCard = new CardPanel();
            detailCard.Dock = DockStyle.Fill;
            detailCard.Padding = new Padding(Dpi.S(16), Dpi.S(12), Dpi.S(14), Dpi.S(10));

            metaFlow = new FlowLayoutPanel();
            metaFlow.Dock = DockStyle.Top;
            metaFlow.AutoSize = true;
            metaFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            metaFlow.WrapContents = true;
            metaFlow.Margin = Padding.Empty;
            metaFlow.Tag = "card";
            badge = new SeverityBadge();
            badge.Margin = new Padding(0, Dpi.S(5), Dpi.S(22), Dpi.S(6));
            mTime = new MetaItem("Time", true);
            mDelta = new MetaItem("Since previous row", true);
            mLine = new MetaItem("Line", true);
            mHl = new MetaItem("Highlight", false);
            mComp = new MetaItem("Component", false);
            mThread = new MetaItem("Thread", true);
            mSource = new MetaItem("Source", true);
            mFile = new MetaItem("Log file", false);
            metaFlow.Controls.AddRange(new Control[] { badge, mTime, mDelta, mLine, mComp, mThread, mSource, mFile, mHl });

            actFlow = new FlowLayoutPanel();
            actFlow.Dock = DockStyle.Top;
            actFlow.AutoSize = true;
            actFlow.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            actFlow.WrapContents = true;
            actFlow.Tag = "card";
            aThread = Btn(ButtonKind.Standard, Glyph.Filter, "Only this thread", "Show only rows from this thread", delegate { OnlyThread(); });
            aComp = Btn(ButtonKind.Standard, Glyph.Filter, "Only this component", "Show only rows from this component", delegate { OnlyComp(); });
            aFrom = Btn(ButtonKind.Standard, Glyph.Up, "Hide earlier", "Hide rows before this one", delegate { HideBefore(true); });
            aTo = Btn(ButtonKind.Standard, Glyph.Down, "Hide later", "Hide rows after this one", delegate { HideBefore(false); });
            aCopy = Btn(ButtonKind.Standard, Glyph.Copy, "Copy", "Copy the selected rows (Ctrl+C)", delegate { CopySelection(false); });
            aTicket = Btn(ButtonKind.Standard, Glyph.File, "Copy for ticket", "Copy the selected rows, with the rows around a single one and the error codes in them, as plain text for a ticket (Ctrl+Shift+C)", delegate { CopyTicket(); });
            aExplain = Btn(ButtonKind.Standard, Glyph.Info, "Explain", "Say in plain words what this line means and what to check (Ctrl+E)", delegate { ExplainThisLine(); });
            foreach (FluentButton b in new FluentButton[] { aThread, aComp, aFrom, aTo, aCopy, aTicket, aExplain })
            {
                b.Height = Dpi.S(30);
                b.Width = b.GetPreferredSize(Size.Empty).Width;
                b.Margin = new Padding(0, 0, Dpi.S(6), Dpi.S(4));
                actFlow.Controls.Add(b);
            }

            HLine line = new HLine();
            line.Dock = DockStyle.Top;

            body = new Panel();
            body.Dock = DockStyle.Fill;
            body.Tag = "card";
            tMsg = new RichTextBox();
            tMsg.ReadOnly = true;
            tMsg.BorderStyle = BorderStyle.None;
            tMsg.ScrollBars = RichTextBoxScrollBars.Vertical;
            tMsg.WordWrap = true;
            tMsg.DetectUrls = false;
            tMsg.Dock = DockStyle.Fill;
            tMsg.Font = Fonts.Detail;
            tMsg.MaxLength = int.MaxValue;
            tMsg.HideSelection = false;
            tMsg.ShortcutsEnabled = true;
            tMsg.HandleCreated += delegate { NativeMethods.ScrollTheme(tMsg, theme.IsDark); };
            tMsg.MouseMove += delegate (object s, MouseEventArgs e)
            {
                int k = LinkAt(e.Location);
                tMsg.Cursor = k >= 0 ? Cursors.Hand : Cursors.IBeam;
                if (k != tipLink)
                {
                    tipLink = k;
                    tips.SetToolTip(tMsg, k >= 0 ? "Look up " + Codes.Describe(links[k].Code).Title : "");
                }
            };
            tMsg.MouseUp += delegate (object s, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left || tMsg.SelectionLength > 0) return;
                int k = LinkAt(e.Location);
                if (k >= 0) ShowLookup(Codes.Describe(links[k].Code).Title);
            };
            codes = new CodePanel();
            codes.CodeClicked += delegate (uint u) { ShowLookup(Codes.Describe(u).Title); };
            codes.Dock = DockStyle.Right;
            codes.Width = Dpi.S(340);
            codes.Visible = false;
            body.Controls.Add(tMsg);
            body.Controls.Add(codes);
            noteCard = new NoteCard();
            noteCard.Dock = DockStyle.Top;
            noteCard.EditRequested += delegate { AddNote(); };
            noteCard.RemoveRequested += delegate { RemoveNote(); };
            body.Controls.Add(noteCard);
            BuildFindingLine();
            body.Resize += delegate { if (noteCard.Visible) noteCard.Height = noteCard.Measure(body.Width); };

            detailCard.Controls.Add(body);
            detailCard.Controls.Add(line);
            detailCard.Controls.Add(actFlow);
            detailCard.Controls.Add(metaFlow);
            split.Panel2.Controls.Add(detailCard);

            drop = new DropOverlay();
            drop.Dock = DockStyle.Fill;
            drop.Visible = false;

            browse = new BrowseView(tips);
            browse.Dock = DockStyle.Fill;
            browse.Visible = false;
            browse.CustomFolders = delegate { return Settings.GetList("Folders"); };
            browse.BackRequested += delegate { if (newLayout) LeaveEmbedded(); else ShowView(ViewKind.Logs); };
            browse.OpenRequested += delegate (string[] paths, bool merge)
            {
                if (!newLayout) ShowView(ViewKind.Logs);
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

            content.Controls.Add(split);
            content.Controls.Add(browse);
            content.Controls.Add(drop);
            BuildFindingsPanel();
            BuildStoryPanel();
        }

        // ---------- views and settings ----------

        void ShowView(ViewKind v)
        {
            viewKind = v;
            SuspendLayout();
            browse.Visible = v == ViewKind.Browse && !LogsHidden;
            split.Visible = v == ViewKind.Logs && !LogsHidden;
            filterBar.Visible = chipRow.Visible = v == ViewKind.Logs && !LogsHidden;
            SyncCompareBar();
            if (v == ViewKind.Browse) browse.BringToFront();
            Check(bBrowse, v == ViewKind.Browse);
            Check(bHome, v == ViewKind.Logs && start.Visible);
            tFind.Enabled = v == ViewKind.Logs;
            ResumeLayout(true);
            SyncTimeline();
            if (v == ViewKind.Logs) ShowStart();
            SyncCheckBar();
            if (LogsHidden) { }
            else if (v == ViewKind.Logs) { if (grid.Visible && st.Sources.Count > 0 && !homeMode) grid.Focus(); }
            else if (v == ViewKind.Browse) browse.FocusList();
            if (newLayout) SyncShell();
        }

        void OpenBrowse(LogLocation select)
        {
            if (newLayout)
            {
                pendingBrowse = select;
                ShowPlace(ShellPlaces.Browse, null, true);
                return;
            }
            OpenBrowseNow(select);
        }

        void OpenBrowseNow(LogLocation select)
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
                    start.SetLocations(list);
                    if (newLayout && activePage != null) activePage.RefreshPage();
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
            timelineOn = Settings.GetBool("ShowTimeline", true);
            grid.Invalidate();
            SyncTimeline();
            FindingsSettingChanged();
            StorySettingChanged();
            ShowDetails();
            metaFlow.PerformLayout();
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
            foreach (ContextMenuStrip m in new ContextMenuStrip[] { compMenu, rowMenu })
            {
                if (m == null) continue;
                m.BackColor = t.Card;
                m.ForeColor = t.Text;
            }
            bErrPrev.GlyphColor = bErrNext.GlyphColor = t.ErrFg;
            tips.SetToolTip(bTheme, "Theme: " + t.Name + ". Click for the next one.");
            ResumeLayout(true);
            if (IsHandleCreated) NativeMethods.StyleWindow(Handle, t);
            NativeMethods.ScrollTheme(tMsg, t.IsDark);
            if (lookup != null && !lookup.IsDisposed) lookup.ApplyTheme(t);
            ThemeNames(t);
            Invalidate(true);
            ApplyShellTheme();
            if (mHl != null) ShowDetails();
        }

        static void ThemeTree(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
                else if (c is Panel || c is SplitterPanel || c is SplitContainer || c is FlowLayoutPanel)
                    c.BackColor = (c.Tag as string) == "card" ? t.Card : t.Bg;
                if (!(c is StartPage) && !(c is BrowseView) && !(c is ShellPage)) ThemeTree(c, t);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            StartTiming.Mark("Window handle made");
            base.OnHandleCreated(e);
            StartTiming.Mark("Handle events");
            NativeMethods.StyleWindow(Handle, theme);
            StartTiming.Mark("Window styled");
        }

        protected override void OnLoad(EventArgs e)
        {
            StartTiming.Mark("Load begins");
            base.OnLoad(e);
            StartTiming.Mark("Load events");
            if (!eggMode && Program.Options.Size.IsEmpty && Program.Options.Shot == null) RestoreWindow();
            try
            {
                split.Panel1MinSize = Dpi.S(160);
                split.Panel2MinSize = Dpi.S(150);
                split.SplitterDistance = Math.Max(Dpi.S(160), (int)(split.Height * 0.66));
            }
            catch (Exception) { }
            FitDetail();
            StartTiming.Mark("Window placed");
            lastDir = Settings.Get("LastFolder");
            // A screenshot shows nothing from this PC: no recent files and no folders found on it.
            bool shot = Program.Options.Shot != null;
            RefreshRecent();
            StartTiming.Mark("Recent list");
            if (shot) start.SetLocations(new List<LogLocation>());
            else if (!eggMode) Discover();
            StartTiming.Mark("Folder search started");
            if (!eggMode && !shot) CheckUpgraded();
            StartTiming.Mark("Upgrade note");
            if (!eggMode) StartUpdateCheck();
            StartTiming.Mark("Update check prepared");
            AfterFirstPaint(delegate
            {
                foreach (Control c in new Control[] { this, header, chipRow, timeline, filterBar, grid, start, detailCard, tMsg, drop, status }) HookDrop(c);
                StartTiming.Mark("Drag and drop registered");
            });
            RefreshCounts();
            StartTiming.Mark("Counts");
            ShowStart();
            StartTiming.Mark("Start page shown");
            ShowDetails();
            UpdateSubtitle();
            UpdateStatus();
            // The new layout starts on Home when nothing is about to be opened.
            StartOptions so = Program.Options;
            if (newLayout && !eggMode && startPaths.Length == 0 && !so.Demo && so.View == null && so.SessionPath == null) ShowPlace(ShellPlaces.Home, null, true);
            StartTiming.Mark("Load ends");
        }

        // Runs once, when the window has been painted and has nothing else waiting.
        void AfterFirstPaint(Action a)
        {
            EventHandler idle = null;
            idle = delegate
            {
                Application.Idle -= idle;
                if (!IsDisposed) Safe.Run(a);
            };
            Application.Idle += idle;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            StartTiming.Mark("Window shown");
            if (StartTiming.On)
            {
                EventHandler idle = null;
                idle = delegate { Application.Idle -= idle; StartTiming.Mark("Ready (first idle)"); StartTiming.Done(); };
                Application.Idle += idle;
            }
            ShotAtStart();
            WatchAtStart();
            if (eggMode) StartEgg();
            else if (Program.Options.CheckPc) { CheckThisPc(); if (Program.Options.Shot != null) StartShot(); }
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
            start.Visible = showStart;
            if (showStart) start.BringToFront(); else grid.BringToFront();
            split.Panel2Collapsed = showStart;
            filterBar.Visible = chipRow.Visible = viewKind == ViewKind.Logs && !showStart && !LogsHidden;
            SyncCompareBar();
            bReload.Enabled = has && cmp == null;
            SyncToolbar();
            Check(bHome, viewKind == ViewKind.Logs && showStart);
            SyncTimeline();
            SyncFindings();
            ResumeLayout(true);
            content.PerformLayout();
            content.Invalidate(true);
        }

        // Live, Watch and Save are greyed while nothing is open. Their settings stay, so they come back by themselves.
        void SyncToolbar()
        {
            bool open = st.Sources.Count > 0;
            bool live = cmp == null && (open || loading);
            bool save = open && !loading;
            bool watch = watching || open && !loading && cmp == null;
            if (bLive.Enabled != live) { bLive.Enabled = live; bLive.Invalidate(); }
            if (bSave.Enabled != save) { bSave.Enabled = save; bSave.Invalidate(); }
            if (bWatch != null && bWatch.Enabled != watch) { bWatch.Enabled = watch; bWatch.Invalidate(); }
            if (topBar == null) return;
            if (topBar.Live.Enabled != live) { topBar.Live.Enabled = live; topBar.Live.Invalidate(); }
            if (topBar.Save.Enabled != save) { topBar.Save.Enabled = save; topBar.Save.Invalidate(); }
            if (topBar.Watch.Enabled != watch) { topBar.Watch.Enabled = watch; topBar.Watch.Invalidate(); }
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
            if (palette != null && palette.IsOpen && PaletteKey(keyData)) return true;
            if (keyData == (Keys.Control | Keys.K) || keyData == (Keys.Control | Keys.P)) { TogglePalette(); return true; }
            if (newLayout && NewLayoutKey(keyData)) return true;
            int viewKey = ViewKey(keyData);
            if (viewKey >= 0 && OpenViewIndex(viewKey)) return true;
            switch (keyData)
            {
                case Keys.Alt | Keys.Home: ToggleHome(); return true;
                case Keys.Control | Keys.F2: if (viewKind == ViewKind.Logs) { ToggleBookmark(); return true; } break;
                case Keys.F2: if (viewKind == ViewKind.Logs) { NextBookmark(1); return true; } break;
                case Keys.Shift | Keys.F2: if (viewKind == ViewKind.Logs) { NextBookmark(-1); return true; } break;
                case Keys.Control | Keys.Shift | Keys.M: if (viewKind == ViewKind.Logs) { AddNote(); return true; } break;
                case Keys.Control | Keys.Shift | Keys.W: ToggleWatchWindow(); return true;
                case Keys.F1: ShowHelpMenu(); return true;
                case Keys.Escape:
                    if (timeline != null && timeline.Dragging) { timeline.CancelDrag(); return true; }
                    if (viewKind == ViewKind.Logs && !homeMode && TimeLimited && !(tFind.Box.Focused && tFind.Text.Length > 0)) { ClearTimeLimits(); return true; }
                    if (viewKind == ViewKind.Logs && homeMode) { LeaveHome(); return true; }
                    break;
                case Keys.Alt | Keys.Left: NavGo(false); return true;
                case Keys.Alt | Keys.Right: NavGo(true); return true;
                case Keys.Control | Keys.S: SaveSession(); return true;
                case Keys.Control | Keys.Shift | Keys.C: CopyTicket(); return true;
                case Keys.Control | Keys.G: GoToLine(); return true;
                case Keys.F6: if (viewKind == ViewKind.Logs) { ToggleFindings(); return true; } break;
                case Keys.Control | Keys.E: if (viewKind == ViewKind.Logs && grid.Visible) { ExplainThisLine(); return true; } break;
                case Keys.F7: HlStep(1); return true;
                case Keys.Shift | Keys.F7: HlStep(-1); return true;
                case Keys.Control | Keys.O: PickFiles(false, null); return true;
                case Keys.Control | Keys.B: if (viewKind == ViewKind.Browse) ShowView(ViewKind.Logs); else OpenBrowse(null); return true;
                case Keys.Control | Keys.I: FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); return true;
                case Keys.Control | Keys.Oemcomma: OpenSettings(null); return true;
                case Keys.Control | Keys.Shift | Keys.O: if (st.Sources.Count > 0) PickFiles(true, null); return true;
                case Keys.Control | Keys.F: if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs); tFind.Box.Focus(); tFind.Box.SelectAll(); return true;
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
            suppress = true;
            try
            {
                bRegex.Checked = true;
                tFilter.Text = r.Pattern;
            }
            finally { suppress = false; }
            ApplyFilterText();
            tFilter.Badge = "Following";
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

        void OpenFiles(string[] paths, bool merge, bool keep)
        {
            OpenFiles(paths, merge, keep, null);
        }

        // run: the logs are those of a check of this PC.
        void OpenFiles(string[] paths, bool merge, bool keep, CheckRun run)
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
            bool skip = skipHistory;
            skipHistory = false;
            int gen = ++openGen;
            if (!keep) pickGen++;
            bool back = navigating;
            if (!PathCheck.AnySlow(paths))
            {
                OpenFound(PathCheck.Run(paths), merge, keep, wasCompare, skip, land, recentSession, false, run, back);
                return;
            }
            // Files on another computer are looked for in the background, so the window stays usable.
            tailTimer.Stop();
            if (!keep && land == null) afterView = null;
            status.LeftText = "Looking for the logs\u2026";
            status.Invalidate();
            string[] asked = (string[])paths.Clone();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Found there = PathCheck.Run(asked);
                SafeInvoke(delegate { if (gen == openGen && cmp == null) OpenFound(there, merge, keep, wasCompare, skip, land, recentSession, true, run, back); });
            });
        }

        // Each open counts up, so an older one that is still looking for its files is dropped.
        int openGen;

        void OpenFound(Found there, bool merge, bool keep, bool wasCompare, bool skip, Landing land, string recentSession, bool later, CheckRun run, bool back)
        {
            List<string> found = there.Paths;
            if (found.Count == 0)
            {
                if (later && bLive.Checked && st.Sources.Count > 0) tailTimer.Start();
                if (later) UpdateStatus();
                MessageBox.Show(this, "None of those logs could be found.", "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            // A check stays with its logs: read again, merged into, or reached with Back.
            if (run == null) run = keep || merge ? check : back && lastCheck != null && lastCheck.Matches(found) ? lastCheck : null;
            check = run;
            if (checkBar != null && !merge && !keep)
            {
                checkBar.Set(run != null && back && run.Incomplete ? CheckPc.Line(run) : "", false, false);
                SyncCheckBar();
            }
            liveGone = null;
            if (newLayout && (activePage != null || viewKind != ViewKind.Logs)) ShowPlace(ShellPlaces.Logs, OpenState, true);
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            homeMode = false;
            if (loading)
            {
                if (merge) return;
                if (loadTok != null) loadTok.State = 2;
            }
            if (!keep && !skip && !wasCompare) RecordHistory();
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
                    compName = null;
                    threadF = -1;
                    fromK = long.MinValue;
                    toK = long.MaxValue;
                    suppress = true;
                    tThread.Text = "";
                    tThread.Invalid = false;
                    suppress = false;
                    bFrom.Visible = bTo.Visible = false;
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
            else if (!keep && !later) afterView = null;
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
            long total = there.Bytes;
            grid.Busy = true;
            grid.BusyTitle = "Reading " + EventLogs.DisplayName(found[0]);
            grid.BusyText = "0 of " + Fmt.Size(total);
            grid.BusyProgress = 0;
            SetLoadingUi(true);
            string[] ps = found.ToArray();
            chosenPaths = ps;
            partsAdded = 0;
            // A check has picked its own parts, by their date.
            bool expand = AutoMerge && (run == null || merge);
            // Only the logs of the check are cut at its first day; a file merged in by hand is read whole.
            Dictionary<string, long> since = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            if (run != null) foreach (string p in run.Paths) since[p] = run.From;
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
                LoadAll(target, list, tok, size, since);
            }, TaskCreationOptions.LongRunning)
                .ContinueWith(delegate (Task t)
                {
                    string err = t.Exception != null ? t.Exception.GetBaseException().Message : null;
                    TimeSpan el = sw.Elapsed;
                    SafeInvoke(delegate { LoadDone(target, tok, el, err); });
                });
        }

        void LoadAll(Store s, string[] paths, LoadToken tok, long total, Dictionary<string, long> since)
        {
            long done = 0, lastTick = -1000;
            Stopwatch clock = Stopwatch.StartNew();
            LogSource[] srcs = new LogSource[paths.Length];
            for (int k = 0; k < paths.Length; k++)
            {
                srcs[k] = new LogSource(paths[k], s.Sources.Count);
                long from;
                if (since.TryGetValue(paths[k], out from)) srcs[k].NotBefore = from;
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
            src.Started = true;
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
            CheckRun run = check;
            bool checking = run != null;
            if (checking && !CheckLoaded(s, tok))
            {
                // Nothing from the period: leave the window empty, with the message.
                CloseSources(s);
                st = s = new Store();
                grid.Data = s;
            }
            try { s.Trim(1 << 16); } catch (OutOfMemoryException) { }
            s.BuildOrder();
            StringBuilder errs = new StringBuilder();
            long bytes = 0;
            List<string> ok = new List<string>();
            foreach (LogSource src in s.Sources)
            {
                if (src.Error != null) { if (check == null || !check.Has(src.Path)) errs.Append(src.Name).Append(": ").Append(src.Error).Append("\r\n"); }
                else ok.Add(src.Path);
                bytes += src.Pos;
            }
            loadSummary = Fmt.Size(bytes) + " read in " + el.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s" +
                (tok.State == 1 ? ", stopped early" : "") + (tok.Oom ? ", out of memory" : "");
            if (!reloading && !eggMode && !demoMode && !checking && ok.Count > 0)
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
            if (compName != null && s.CompIndex(compName) < 0) compName = null;
            UpdateCompButton();
            RebuildView(true);
            RebuildMarks();
            FindingsStart();
            NamesLearn(0);
            WatchAfterLoad();
            VisitLogs();
            if (checking && s.Sources.Count == 0 && newLayout) ShowPlace(ShellPlaces.Home, null, false);
            SyncCheckBar();
            if (bLive.Checked) tailTimer.Start();
            if (notes.Length > 0) Note(notes.ToString().Trim());
            else if (partsAdded > 0 && !reloading) Note(string.Format("Auto-merge added {0} more part{1} of the same log.", partsAdded, partsAdded == 1 ? "" : "s"));
            partsAdded = 0;
            if (tok.Oom)
                MessageBox.Show(this, "Windows ran out of memory for this process while reading. Showing what was read.\r\n\r\nClose other large apps, or open fewer files at once.", "LogVice", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            List<string> denied = new List<string>();
            foreach (LogSource src in s.Sources) if (src.Denied) denied.Add(src.Path);
            // What a check could not read is in its own line, with no questions. A file merged in by hand is told as usual.
            if (checking) denied.RemoveAll(run.Has);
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
            bStop.Wanted = on;
            header.PerformLayout();
            status.Progress = on ? 0f : -1f;
            if (on) { FindingsClear(); StoryClear(); }
            ShowStart();
            SyncCheckBar();
            UpdateStatus();
            SyncShell();
        }

        // ---------- live tail ----------

        // The name of a followed log that is no longer there, shown in the status bar while Live is on.
        string liveGone;

        void TailTick()
        {
            if (loading || st.Sources.Count == 0) return;
            int before = st.Count;
            bool rolled = false;
            string gone = null;
            foreach (LogSource src in st.Sources)
            {
                if (src.EventChannel)
                {
                    try { EventLogs.ReadMore(st, src); } catch (Exception) { }
                    continue;
                }
                if (src.Enc == null) continue;
                try
                {
                    TailState now = TailCheck.Look(src);
                    if (now == TailState.Reload) { rolled = true; break; }
                    if (now == TailState.Gone) gone = src.Name;
                    else if (now == TailState.Grown) Loader.ReadMore(st, src);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            if (rolled)
            {
                Note("A log changed. Reloading.");
                Reload();
                return;
            }
            if (gone != liveGone)
            {
                liveGone = gone;
                UpdateStatus();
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
            Spec f = new Spec();
            f.Types = types;
            f.Thread = threadF;
            f.From = fromK;
            f.To = toK;
            f.Rx = filterRx;
            f.Exclude = bExcl.Checked;
            f.Comp = -1;
            if (compName != null)
            {
                int id = st.CompIndex(compName);
                f.Comp = id >= 0 ? id : -2;
            }
            f.Hl = markRules.Length > 0 ? hlFilter : -1;
            f.Marks = marks;
            if (bmOnly) f.Bm = bm.Keys();
            f.Fd = fdFilter;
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
            grid.EmptyText = st.Count == 0 ? "The file is empty or is not a text log." : "Loosen a filter, or select Clear filters to show every entry again.";
            if (target >= 0) SelectPos(target, goEnd ? 2 : 1);
            else ShowDetails();
            SyncFilterUi();
            if (fromK != long.MinValue || toK != long.MaxValue) RefreshLimitLabels();
            RebuildFind();
            UpdateStatus();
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

        Regex MakeRx(string text, out bool bad)
        {
            bad = false;
            if (string.IsNullOrEmpty(text)) return null;
            try
            {
                return IdNames.Widen(new Regex(bRegex.Checked ? text : Regex.Escape(text), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled));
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
            Regex rx = MakeRx(tFilter.Text, out bad);
            tFilter.Invalid = bad;
            tFilter.Badge = bad ? "Invalid pattern" : "";
            if (bad) return;
            filterRx = rx;
            RebuildView(false);
        }

        void ApplyThreadText()
        {
            string s = tThread.Text.Trim();
            int v = -1;
            bool bad = false;
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                if (!int.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) bad = true;
            }
            else if (s.Length > 0 && !int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out v)) bad = true;
            if (s.Length == 0) v = -1;
            tThread.Invalid = bad;
            if (bad) return;
            threadF = v;
            RebuildView(false);
        }

        void ClearFilters()
        {
            suppress = true;
            try
            {
                types = 7;
                SyncChips();
                compName = null;
                threadF = -1;
                tThread.Text = "";
                tThread.Invalid = false;
                fromK = long.MinValue;
                toK = long.MaxValue;
                bFrom.Visible = bTo.Visible = false;
                tFilter.Text = "";
                tFilter.Invalid = false;
                tFilter.Badge = "";
                filterRx = null;
                bExcl.Checked = false;
                hlFilter = -1;
                bmOnly = false;
                ClearFindingFilter();
            }
            finally { suppress = false; }
            RefreshMarks();
            UpdateCompButton();
            UpdateHlButton();
            filterBar.PerformLayout();
            RebuildView(false);
        }

        void SyncFilterUi()
        {
            UpdateCompButton();
        }

        void UpdateCompButton()
        {
            string t = compName ?? "All components";
            if (t.Length > 28) t = t.Substring(0, 27) + "\u2026";
            bComp.Text = t;
            bComp.Checked = compName != null;
            bComp.Width = bComp.GetPreferredSize(Size.Empty).Width;
            filterBar.PerformLayout();
        }

        void ShowCompMenu()
        {
            compMenu.Items.Clear();
            ToolStripMenuItem all = Item("All components", "", true, delegate { compName = null; UpdateCompButton(); RebuildView(false); });
            all.Checked = compName == null;
            compMenu.ShowCheckMargin = true;
            compMenu.Items.Add(all);
            int n = st.CompNames.Count;
            if (n > 0) compMenu.Items.Add(new ToolStripSeparator());
            int[] ids = new int[n];
            for (int k = 0; k < n; k++) ids[k] = k;
            int[] cnt = st.CompCount.ToArray();
            Array.Sort(ids, delegate (int a, int b) { int c = cnt[b].CompareTo(cnt[a]); return c != 0 ? c : a.CompareTo(b); });
            foreach (int id in ids)
            {
                string name = st.CompNames[id];
                // All its rows were older than a check looks.
                if (cnt[id] == 0) continue;
                ToolStripMenuItem mi = Item(name, cnt[id].ToString("N0"), true, delegate { compName = name; UpdateCompButton(); RebuildView(false); });
                mi.Checked = name == compName;
                compMenu.Items.Add(mi);
            }
            compMenu.Show(bComp, new Point(0, bComp.Height + Dpi.S(2)));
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
            threadF = th;
            suppress = true;
            tThread.Text = th.ToString(CultureInfo.InvariantCulture);
            tThread.Invalid = false;
            suppress = false;
            RebuildView(false);
        }

        void OnlyComp()
        {
            int p = CurPos();
            if (p < 0) return;
            int c = st.Comp[view[p]];
            if (c < 0) return;
            compName = st.CompNames[c];
            UpdateCompButton();
            RebuildView(false);
        }

        void HideBefore(bool earlier)
        {
            int p = CurPos();
            if (p < 0) return;
            int i = view[p];
            if (st.Time[i] == Store.NoTime) return;
            string label = Fmt.Time(st.Time[i]).Substring(11);
            if (earlier)
            {
                fromK = st.Key[i];
                bFrom.Text = "From " + label;
                bFrom.Checked = false;
                bFrom.Visible = true;
            }
            else
            {
                toK = st.Key[i];
                bTo.Text = "Until " + label;
                bTo.Visible = true;
            }
            filterBar.PerformLayout();
            RebuildView(false);
        }

        // ---------- find ----------

        void OnFindKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                if (findTimer.Enabled) { findTimer.Stop(); ApplyFindText(); }
                FindStep(e.Shift ? -1 : 1);
            }
            else if (e.KeyCode == Keys.Escape && tFind.Text.Length > 0)
            {
                e.SuppressKeyPress = true;
                tFind.Text = "";
                findTimer.Stop();
                ApplyFindText();
            }
        }

        void ApplyFindText()
        {
            bool bad;
            Regex rx = MakeRx(tFind.Text, out bad);
            tFind.Invalid = bad;
            if (bad) { tFind.Badge = "Invalid"; return; }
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
            tFind.Badge = "Searching\u2026";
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
            if (findRx == null) { tFind.Box.Focus(); return; }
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
            if (findRx == null) { tFind.Badge = ""; return; }
            if (hitCount == 0) { tFind.Badge = "No matches"; return; }
            int cur = CurPos(), lo = 0, hi = hitCount;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (hitPos[mid] < cur) lo = mid + 1; else hi = mid;
            }
            tFind.Badge = lo < hitCount && hitPos[lo] == cur
                ? string.Format("{0:N0} / {1:N0}", lo + 1, hitCount)
                : string.Format("{0:N0} matches", hitCount);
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

        void ShowDetails()
        {
            int p = CurPos();
            bool has = p >= 0;
            metaFlow.SuspendLayout();
            foreach (FluentButton b in new FluentButton[] { aThread, aComp, aFrom, aTo, aCopy, aTicket, aExplain }) b.Enabled = has;
            if (!has)
            {
                badge.Visible = false;
                foreach (MetaItem m in new MetaItem[] { mTime, mDelta, mLine, mComp, mThread, mSource, mFile, mHl }) m.Set("", "");
                metaFlow.ResumeLayout(true);
                actFlow.Visible = false;
                links = new List<Codes.Span>();
                tMsg.Text = loading ? "" : DetailHelp(newLayout);
                tMsg.ForeColor = theme.Text3;
                codes.Visible = false;
                ShowIdNames(null);
                ShowNoteCard(-1);
                ShowFindingLine(-1);
                return;
            }
            actFlow.Visible = true;
            int i = view[p];
            byte sv = st.Sev[i];
            long t = st.Time[i];
            badge.Set(sv);
            badge.Visible = true;
            short b0 = st.Bias[i];
            mTime.Set(t != Store.NoTime && b0 != Store.NoBias ? "Time \u00B7 " + Fmt.Utc(b0) : "Time", t == Store.NoTime ? "\u2014" : Fmt.Time(t));
            int pv = p > 0 ? view[p - 1] : -1;
            mDelta.Set("Since previous row", cmp == null && pv >= 0 && t != Store.NoTime && st.Time[pv] != Store.NoTime ? Fmt.Delta(t - st.Time[pv]) : "");
            int ln = st.Line[i];
            string fmt = st.Sources[st.Src[i]].Format;
            mLine.Set(fmt == "etl" ? "Event" : fmt == "evt" ? "Record" : "Line", ln > 0 ? ln.ToString("N0", CultureInfo.CurrentCulture) : "");
            HighlightRule hr = grid.MarkAt(i);
            mHl.Set("Highlight", hr != null ? hr.Name : "");
            int c = st.Comp[i];
            mComp.Set("Component", c >= 0 ? st.CompNames[c] : "");
            int th = st.Thread[i];
            mThread.Set("Thread", th >= 0 ? string.Format(CultureInfo.InvariantCulture, "{0} (0x{0:X4})", th) : "");
            int cf = st.CFile[i];
            mSource.Set("Source", cf >= 0 ? st.CFNames[cf] : "");
            if (cmp != null) mFile.Set("Side", CompareResult.SideName(cmp.Side[i]) + (cmp.Side[i] == LogCompare.OnlyB ? " \u00B7 " + cmp.NameB : cmp.Side[i] == LogCompare.OnlyA ? " \u00B7 " + cmp.NameA : ""));
            else mFile.Set("Log file", st.Sources.Count > 1 ? st.Sources[st.Src[i]].Name : "");
            metaFlow.ResumeLayout(true);
            aThread.Enabled = th >= 0;
            aComp.Enabled = c >= 0;
            aFrom.Enabled = aTo.Enabled = t != Store.NoTime && cmp == null;
            aCopy.Text = grid.SelHi > grid.SelLo ? string.Format("Copy {0:N0} rows", grid.SelHi - grid.SelLo + 1) : "Copy";
            aCopy.Width = aCopy.GetPreferredSize(Size.Empty).Width;
            ShowNoteCard(i);
            ShowFindingLine(i);
            string msg = cmp != null ? cmp.Detail(i) : st.Msg[i];
            tMsg.ForeColor = theme.Text;
            tMsg.Text = msg.IndexOf('\n') >= 0 ? msg.Replace("\r\n", "\n").Replace("\n", "\r\n") : msg;
            MarkLinks();
            List<uint> found = Codes.Find(msg);
            codes.SetCodes(found);
            codes.Visible = found.Count > 0;
            ShowIdNames(msg);
            FitDetail();
        }

        void MarkLinks()
        {
            string shown = tMsg.Text;
            links = Codes.Spans(shown);
            tipLink = -2;
            if (links.Count == 0) return;
            if (linkFont == null || linkFont.Name != tMsg.Font.Name || Math.Abs(linkFont.Size - tMsg.Font.Size) > 0.01f)
                linkFont = new Font(tMsg.Font, FontStyle.Underline);
            foreach (Codes.Span sp in links)
            {
                if (sp.Start + sp.Length > shown.Length) continue;
                tMsg.Select(sp.Start, sp.Length);
                tMsg.SelectionColor = theme.Accent;
                tMsg.SelectionFont = linkFont;
            }
            tMsg.Select(0, 0);
        }

        int LinkAt(Point p)
        {
            if (links.Count == 0 || tMsg.TextLength == 0) return -1;
            int idx = tMsg.GetCharIndexFromPosition(p);
            Point cp = tMsg.GetPositionFromCharIndex(idx);
            if (p.X < cp.X && idx > 0)
            {
                Point prev = tMsg.GetPositionFromCharIndex(idx - 1);
                if (prev.Y == cp.Y) { idx--; cp = prev; }
            }
            int cw = Math.Max(1, Draw.Measure("0", tMsg.Font).Width);
            if (p.Y < cp.Y - 1 || p.Y > cp.Y + tMsg.Font.Height + 1 || p.X < cp.X - 1 || p.X > cp.X + cw + 1) return -1;
            for (int k = 0; k < links.Count; k++)
                if (idx >= links[k].Start && idx < links[k].Start + links[k].Length) return k;
            return -1;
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
            if (hlFilter > rs.Length) hlFilter = -1;
            if (rs.Length == 0 || st.Count == 0)
            {
                bool wasFiltered = hlFilter >= 0;
                marks = null;
                grid.Marks = null;
                markCounts = new int[rs.Length];
                markAny = 0;
                if (rs.Length == 0) hlFilter = -1;
                UpdateHlButton();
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
                    UpdateHlButton();
                    if (hlFilter >= 0) RebuildView(false);
                    else { grid.Invalidate(); ShowDetails(); }
                });
            });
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
            if (to > from) UpdateHlButton();
        }

        void UpdateHlButton()
        {
            bool show = markRules.Length > 0;
            string t = hlFilter < 0 ? "Highlights" : hlFilter == 0 ? "Any highlight" : markRules[hlFilter - 1].Name;
            if (t.Length > 24) t = t.Substring(0, 23) + "\u2026";
            bHl.Text = t;
            bHl.Count = show ? markAny.ToString("N0") : "";
            bHl.Checked = hlFilter >= 0;
            bHl.Width = bHl.GetPreferredSize(Size.Empty).Width;
            if (bHl.Visible != show) bHl.Visible = show;
            bHl.Invalidate();
            filterBar.PerformLayout();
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

        void ShowHlMenu()
        {
            hlMenu.Items.Clear();
            hlMenu.ShowCheckMargin = true;
            hlMenu.ShowImageMargin = true;
            ToolStripMenuItem all = Item("All rows", "", true, delegate { SetHlFilter(-1); });
            all.Checked = hlFilter < 0;
            hlMenu.Items.Add(all);
            ToolStripMenuItem any = Item("Rows with any highlight", markAny.ToString("N0"), true, delegate { SetHlFilter(0); });
            any.Checked = hlFilter == 0;
            hlMenu.Items.Add(any);
            if (markRules.Length > 0) hlMenu.Items.Add(new ToolStripSeparator());
            for (int k = 0; k < markRules.Length; k++)
            {
                int idx = k + 1;
                ToolStripMenuItem mi = Item(markRules[k].Name, (k < markCounts.Length ? markCounts[k] : 0).ToString("N0"), true, delegate { SetHlFilter(idx); });
                mi.Image = Dot(markRules[k].Color);
                mi.Checked = hlFilter == idx;
                hlMenu.Items.Add(mi);
            }
            hlMenu.Items.Add(new ToolStripSeparator());
            hlMenu.Items.Add(Item("Edit highlight rules\u2026", "", true, delegate { OpenSettings(SettingsCatalog.Highlights); }));
            hlMenu.Show(bHl, new Point(0, bHl.Height + Dpi.S(2)));
        }

        void SetHlFilter(int v)
        {
            hlFilter = v;
            UpdateHlButton();
            RebuildView(false);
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
            SetEntriesChip();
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
                if (liveGone != null && bLive.Checked) text = liveGone + " is gone or out of reach. Live waits for it.";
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
            cErr.SetCount(st.SevCount[3], st.SevCount[3] > 0);
            cWarn.SetCount(st.SevCount[2], st.SevCount[2] > 0);
            cInfo.SetCount(st.SevCount[1] + st.SevCount[0], false);
            SetEntriesChip();
            SyncShell();
            filterBar.PerformLayout();
            SyncFindings();
        }

        void RefreshFilesUi()
        {
            int n = st.Sources.Count;
            if (cmp != null) Text = TitlePrefix + "Compare - LogVice";
            else if (n == 0) Text = TitlePrefix + "LogVice";
            else if (n == 1) Text = TitlePrefix + st.Sources[0].Name + " - LogVice";
            else Text = TitlePrefix + n + " files - LogVice";
            UpdateSubtitle();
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
