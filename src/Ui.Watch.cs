namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The content of the Watch window: the name of the logs, the counts since it opened, the last hour as bars and the newest rows.
    public sealed class WatchView : FluentControl
    {
        public readonly FlatButton Pin, Open, Stop;
        public Store Data;
        public TimelineData Hour = new TimelineData();
        public int Errors, Warnings, RowsWanted = WatchOptions.DefaultRows;
        public DateTime Since = DateTime.Now;
        public bool Paused;
        public string Names = "";
        public int Selected = -1;
        public event Action<int> OpenAt;
        readonly List<KeyValuePair<Rectangle, int>> rowRects = new List<KeyValuePair<Rectangle, int>>();

        public WatchView()
        {
            TabStop = true;
            SetStyle(ControlStyles.Selectable, true);
            Pin = new FlatButton("", Glyph.Pin);
            Pin.Name = "WatchPin";
            Open = new FlatButton("Open in LogVice", Glyph.Open);
            Open.Name = "WatchOpen";
            Stop = new FlatButton("Stop watching", Glyph.Stop);
            Stop.Name = "WatchStop";
            Stop.Outline = true;
            Controls.Add(Pin);
            Controls.Add(Open);
            Controls.Add(Stop);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
        }

        int Pad
        {
            get { return Dpi.S(14); }
        }

        // The top of the strip of buttons, the counts, the hour and the rows.
        int ButtonsY { get { return Pad + Fonts.UiSemibold.Height + Fonts.Small.Height + Dpi.S(8); } }
        int CountsY { get { return ButtonsY + Dpi.S(34); } }
        int HourY { get { return CountsY + Dpi.S(34); } }
        int HourH { get { return Height < Dpi.S(330) ? Dpi.S(30) : Dpi.S(40); } }
        int RowsY { get { return HourY + Fonts.Small.Height + Dpi.S(4) + HourH + Dpi.S(10); } }

        int RowH
        {
            get { return Math.Max(Dpi.S(22), Fonts.Mono.Height + Dpi.S(6)); }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Pin == null) return;
            int x = Pad, y = ButtonsY;
            Pin.Height = Open.Height = Stop.Height = Dpi.S(28);
            Pin.Width = Dpi.S(34);
            Open.AutoWidth();
            Stop.AutoWidth();
            Pin.Location = new Point(x, y);
            x += Pin.Width + Dpi.S(6);
            Open.Location = new Point(x, y);
            x += Open.Width + Dpi.S(6);
            Stop.Location = new Point(x, y);
        }

        // The rows that fit under the hour, newest last.
        int[] ShownRows()
        {
            int fit = Math.Max(1, (Height - RowsY - Pad) / RowH);
            return WatchData.LastRows(Data, Math.Min(RowsWanted, fit));
        }

        int RowAt(Point p)
        {
            foreach (KeyValuePair<Rectangle, int> kv in rowRects) if (kv.Key.Contains(p)) return kv.Value;
            return -1;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            Focus();
            int r = RowAt(e.Location);
            if (r >= 0) { Selected = r; Invalidate(); }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int r = RowAt(e.Location);
            if (r >= 0 && OpenAt != null) OpenAt(r);
        }

        // Up and Down move through the rows shown.
        public bool Step(int dir)
        {
            int[] rows = ShownRows();
            if (rows.Length == 0) return false;
            int at = Array.IndexOf(rows, Selected);
            at = at < 0 ? rows.Length - 1 : Math.Max(0, Math.Min(rows.Length - 1, at + dir));
            Selected = rows[at];
            Invalidate();
            return true;
        }

        Color Fg(byte sev)
        {
            return sev >= 3 ? theme.ErrFg : sev == 2 ? theme.WarnFg : theme.Text3;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            int w = Width - Pad * 2;
            Draw.Text(g, "Watching" + (Paused ? "  \u00B7  alerts paused" : ""), Fonts.UiSemibold, new Rectangle(Pad, Pad, w, Fonts.UiSemibold.Height), theme.Text, Draw.Line);
            Draw.Text(g, Names, Fonts.Small, new Rectangle(Pad, Pad + Fonts.UiSemibold.Height, w, Fonts.Small.Height + 2), theme.Text2, Draw.Line);

            // The counts since the window opened.
            string errs = Errors.ToString("N0") + (Errors == 1 ? " error" : " errors");
            string warns = Warnings.ToString("N0") + (Warnings == 1 ? " warning" : " warnings");
            int x = Pad, cy = CountsY, ch = Dpi.S(26);
            int ew = Draw.Measure(errs, Fonts.UiSemibold).Width + Dpi.S(22);
            Draw.Fill(g, new RectangleF(x, cy, ew, ch), Dpi.F(6), Errors > 0 ? theme.ErrBg : theme.Card);
            Draw.Text(g, errs, Fonts.UiSemibold, new Rectangle(x + Dpi.S(11), cy, ew - Dpi.S(14), ch), Errors > 0 ? theme.ErrFg : theme.Text2, Draw.Line);
            x += ew + Dpi.S(8);
            int ww = Draw.Measure(warns, Fonts.UiSemibold).Width + Dpi.S(22);
            Draw.Fill(g, new RectangleF(x, cy, ww, ch), Dpi.F(6), Warnings > 0 ? theme.WarnBg : theme.Card);
            Draw.Text(g, warns, Fonts.UiSemibold, new Rectangle(x + Dpi.S(11), cy, ww - Dpi.S(14), ch), Warnings > 0 ? theme.WarnFg : theme.Text2, Draw.Line);
            x += ww + Dpi.S(10);
            if (x < Width - Pad)
                Draw.Text(g, "since " + Since.ToString("HH:mm:ss"), Fonts.Small, new Rectangle(x, cy, Width - Pad - x, ch), theme.Text3, Draw.Line);

            // The last hour, a bar for each minute.
            int hy = HourY;
            Draw.Text(g, "Last hour", Fonts.SmallSemibold, new Rectangle(Pad, hy, w / 2, Fonts.Small.Height + 2), theme.Text3, Draw.Line);
            if (Hour.HasTimes)
                Draw.Text(g, Hour.Label(Hour.End), Fonts.Small, new Rectangle(Pad + w / 2, hy, w - w / 2, Fonts.Small.Height + 2), theme.Text3, Draw.Line | TextFormatFlags.Right);
            Rectangle strip = new Rectangle(Pad, hy + Fonts.Small.Height + Dpi.S(4), w, HourH);
            Draw.Fill(g, strip, Dpi.F(5), theme.Card);
            if (Hour.HasTimes && Hour.Peak > 0)
            {
                float bw = (float)(strip.Width - Dpi.S(8)) / Hour.Buckets;
                for (int b = 0; b < Hour.Buckets; b++)
                {
                    int n = Hour.Errors[b] + Hour.Warnings[b];
                    if (n == 0) continue;
                    float full = strip.Height - Dpi.S(8);
                    float eh = Math.Max(Dpi.F(2), full * Hour.Errors[b] / Hour.Peak);
                    float wh = Hour.Warnings[b] > 0 ? Math.Max(Dpi.F(2), full * Hour.Warnings[b] / Hour.Peak) : 0;
                    float bx = strip.X + Dpi.S(4) + b * bw;
                    float bottom = strip.Bottom - Dpi.S(4);
                    using (SolidBrush br = new SolidBrush(theme.ErrFg)) if (Hour.Errors[b] > 0) g.FillRectangle(br, bx, bottom - eh, Math.Max(1f, bw - 1f), eh);
                    using (SolidBrush br = new SolidBrush(theme.WarnFg)) if (wh > 0) g.FillRectangle(br, bx, bottom - eh - wh, Math.Max(1f, bw - 1f), wh);
                }
            }
            else
            {
                Draw.Text(g, Hour.HasTimes ? "No errors or warnings in the last hour." : "These logs have no times.", Fonts.Small, strip, theme.Text3, Draw.Line | TextFormatFlags.HorizontalCenter);
            }

            // The newest rows.
            int y = RowsY;
            rowRects.Clear();
            int[] rows = Data == null ? new int[0] : ShownRows();
            if (rows.Length == 0)
            {
                Draw.Text(g, "Nothing yet. New rows show here as they are written.", Fonts.Ui, new Rectangle(Pad, y, w, RowH), theme.Text3, Draw.Line);
                return;
            }
            int rh = RowH;
            int tw = Draw.Measure("00:00:00", Fonts.Mono).Width + Dpi.S(8);
            for (int k = 0; k < rows.Length; k++)
            {
                int i = rows[k];
                byte sv = Data.Sev[i];
                Rectangle r = new Rectangle(Pad, y, w, rh);
                rowRects.Add(new KeyValuePair<Rectangle, int>(r, i));
                Color bg = sv >= 3 ? theme.ErrBg : sv == 2 ? theme.WarnBg : ((k & 1) == 1 ? theme.Zebra : theme.Card);
                if (i == Selected) bg = Theme.Mix(bg, theme.Accent, theme.IsDark ? 0.24f : 0.14f);
                Draw.Fill(g, r, Dpi.F(3), bg);
                if (sv >= 2) using (SolidBrush br = new SolidBrush(Fg(sv))) g.FillRectangle(br, r.X, r.Y + Dpi.S(3), Dpi.S(3), rh - Dpi.S(6));
                long t = Data.Time[i];
                string ts = t == Store.NoTime ? "" : Fmt.Time(t).Substring(11, 8);
                Draw.Text(g, ts, Fonts.Mono, new Rectangle(r.X + Dpi.S(8), r.Y, tw, rh), theme.Text3, Draw.Line);
                string msg = IdNames.Display(Fmt.Display(Data.Msg[i], false));
                Draw.Text(g, msg, Fonts.Mono, new Rectangle(r.X + Dpi.S(8) + tw, r.Y, r.Width - tw - Dpi.S(14), rh), sv >= 3 ? theme.ErrFg : theme.Text, Draw.Line);
                y += rh + Dpi.S(1);
            }
        }
    }

    // The small window that follows the open logs. Closing it hides it: watching goes on, and the tray icon shows it again.
    public sealed class WatchForm : Form
    {
        public const string BoundsPref = "WatchBounds";
        public readonly WatchView View;
        Theme theme;
        public event EventHandler OpenRequested, StopRequested, CloseRequested;
        public bool Quit;

        public WatchForm(Theme t)
        {
            theme = t;
            Text = "LogVice watch";
            Font = Fonts.Ui;
            Icon appIcon = Program.AppIcon();
            if (appIcon != null) Icon = appIcon;
            FormBorderStyle = FormBorderStyle.SizableToolWindow;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            MinimizeBox = false;
            MaximizeBox = false;
            Size = new Size(Dpi.S(500), Dpi.S(420));
            MinimumSize = new Size(Dpi.S(360), Dpi.S(330));
            StartPosition = FormStartPosition.Manual;
            View = new WatchView();
            View.Dock = DockStyle.Fill;
            Controls.Add(View);
            View.Pin.Checked = true;
            View.Pin.Click += delegate { TopMost = !TopMost; View.Pin.Checked = TopMost; View.Pin.Invalidate(); };
            View.Open.Click += delegate { if (OpenRequested != null) OpenRequested(this, EventArgs.Empty); };
            View.Stop.Click += delegate { if (StopRequested != null) StopRequested(this, EventArgs.Empty); };
            View.OpenAt += delegate (int entry) { if (OpenRequested != null) OpenRequested(entry, EventArgs.Empty); };
            ApplyTheme(t);
            HandleCreated += delegate { NativeMethods.StyleWindow(Handle, theme); };
            ResizeEnd += delegate { SaveBounds(); };
            FormClosing += delegate (object s, FormClosingEventArgs e)
            {
                if (Quit) return;
                if (e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true;
                    SaveBounds();
                    Hide();
                    if (CloseRequested != null) CloseRequested(this, EventArgs.Empty);
                }
            };
            RestoreSaved();
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            View.ApplyTheme(t);
            if (IsHandleCreated) NativeMethods.StyleWindow(Handle, t);
            Invalidate(true);
        }

        void RestoreSaved()
        {
            int x, y, w, h;
            if (WatchData.ParseBounds(Settings.Get(BoundsPref), out x, out y, out w, out h))
            {
                Rectangle r = new Rectangle(x, y, Math.Max(w, MinimumSize.Width), Math.Max(h, MinimumSize.Height));
                foreach (Screen sc in Screen.AllScreens)
                {
                    if (sc.WorkingArea.IntersectsWith(new Rectangle(r.X + Dpi.S(40), r.Y, Math.Max(1, r.Width - Dpi.S(80)), Dpi.S(40))))
                    {
                        Bounds = r;
                        return;
                    }
                }
            }
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(Math.Max(wa.Left, wa.Right - Width - Dpi.S(24)), Math.Max(wa.Top, wa.Bottom - Height - Dpi.S(24)));
        }

        public void SaveBounds()
        {
            if (WindowState != FormWindowState.Normal) return;
            Settings.Set(BoundsPref, WatchData.BoundsText(Left, Top, Width, Height));
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == (Keys.Control | Keys.Shift | Keys.W)) { Close(); return true; }
            if (keyData == Keys.Enter) { if (OpenRequested != null) OpenRequested(this, EventArgs.Empty); return true; }
            if (keyData == Keys.Up && View.Step(-1)) return true;
            if (keyData == Keys.Down && View.Step(1)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The icon in the notification area while LogVice watches, and the balloons of the alerts.
    public sealed class WatchTray : IDisposable
    {
        readonly NotifyIcon icon = new NotifyIcon();
        ContextMenuStrip menu;
        readonly ToolStripMenuItem pause;
        public event EventHandler ShowLogVice, ShowWatch, PauseToggled, StopRequested, BalloonClicked;

        // Icons that are shown now. The icon must go when the process ends for any reason, or it stays in the notification
        // area until the pointer passes over it.
        static readonly List<WatchTray> live = new List<WatchTray>();
        static bool hooked;

        static void HideAll()
        {
            WatchTray[] all;
            lock (live) all = live.ToArray();
            foreach (WatchTray w in all)
            {
                try { w.icon.Visible = false; } catch (Exception) { }
            }
        }

        public WatchTray(Theme t, bool paused)
        {
            lock (live)
            {
                if (!hooked)
                {
                    hooked = true;
                    AppDomain.CurrentDomain.ProcessExit += delegate { HideAll(); };
                    AppDomain.CurrentDomain.UnhandledException += delegate { HideAll(); };
                    Application.ApplicationExit += delegate { HideAll(); };
                }
                live.Add(this);
            }
            menu = Menus.New(t);
            Menus.Add(menu, "Show LogVice", delegate { if (ShowLogVice != null) ShowLogVice(this, EventArgs.Empty); });
            Menus.Add(menu, "Show the watch window", delegate { if (ShowWatch != null) ShowWatch(this, EventArgs.Empty); });
            pause = Menus.Add(menu, "Pause alerts", delegate { if (PauseToggled != null) PauseToggled(this, EventArgs.Empty); });
            pause.Checked = paused;
            menu.ShowCheckMargin = true;
            Menus.Separator(menu);
            Menus.Add(menu, "Stop watching", delegate { if (StopRequested != null) StopRequested(this, EventArgs.Empty); });
            icon.ContextMenuStrip = menu;
            Icon appIcon = Program.AppIcon();
            icon.Icon = appIcon ?? SystemIcons.Application;
            icon.Text = "LogVice watch";
            icon.MouseClick += delegate (object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && ShowLogVice != null) ShowLogVice(this, EventArgs.Empty);
            };
            icon.BalloonTipClicked += delegate { if (BalloonClicked != null) BalloonClicked(this, EventArgs.Empty); };
            icon.Visible = true;
        }

        public void ApplyTheme(Theme t)
        {
            MenuRenderer r = menu.Renderer as MenuRenderer;
            if (r != null) r.Theme = t;
            menu.BackColor = t.Card;
            menu.ForeColor = t.Text;
        }

        public void SetPaused(bool paused)
        {
            pause.Checked = paused;
        }

        // The tooltip of the icon holds 63 characters at most.
        public void SetText(string text)
        {
            if (text.Length > 63) text = text.Substring(0, 62) + "\u2026";
            try { icon.Text = text; } catch (Exception) { }
        }

        public void Balloon(string title, string text, string kind)
        {
            ToolTipIcon ti = kind == WatchKinds.Error ? ToolTipIcon.Error : kind == WatchKinds.Warning ? ToolTipIcon.Warning : ToolTipIcon.Info;
            try { icon.ShowBalloonTip(8000, title, text, ti); } catch (Exception) { }
        }

        public void Dispose()
        {
            lock (live) live.Remove(this);
            try { icon.Visible = false; icon.Dispose(); } catch (Exception) { }
            try { menu.Dispose(); } catch (Exception) { }
        }
    }

    public sealed partial class MainForm
    {
        FlatButton bWatch;
        WatchForm watchForm;
        WatchTray watchTray;
        Timer watchTick;
        readonly AlertThrottle alertGate = new AlertThrottle();
        bool watching, watchPaused, watchAtStart, hiddenToTray;
        int watchErrors, watchWarnings, watchDrawn = -1;
        DateTime watchSince;
        Store alertStore, watchStore, hourStore;
        int hourAt;
        int alertEntry = -1, shownEntry = -1;
        WatchOptions wopts = new WatchOptions();
        int woptsAt;

        // The header button and the timer. The button is made here and put in the header by BuildHeader.
        FlatButton MakeWatchButton()
        {
            bWatch = Flat(HeaderFold.Watch, Glyph.Watch, "Watch", "A small window that follows the open logs live, with alerts for new errors (Ctrl+Shift+W)", delegate { ToggleWatchWindow(); });
            return bWatch;
        }

        void InitWatch()
        {
            watchTick = new Timer();
            watchTick.Interval = 1000;
            watchTick.Tick += delegate { Safe.Run(WatchTick); };
            // The window that opens for the easter egg is a second MainForm: it must neither take over the alerts nor end them.
            Action<string, string> sink = delegate (string kind, string text) { SafeInvoke(delegate { WatchRaise(kind, text, -1); }); };
            if (!eggMode) WatchAlerts.Sink = sink;
            FormClosed += delegate
            {
                if (ReferenceEquals(WatchAlerts.Sink, sink)) WatchAlerts.Sink = null;
                watchTick.Stop();
                watchTick.Dispose();
                if (watchTray != null) { watchTray.Dispose(); watchTray = null; }
                if (watchForm != null) { watchForm.Quit = true; watchForm.Close(); watchForm.Dispose(); watchForm = null; }
            };
        }

        WatchOptions Opts()
        {
            int now = Environment.TickCount;
            if (woptsAt == 0 || now - woptsAt > 1000 || now - woptsAt < 0)
            {
                wopts = WatchOptions.Load(new PrefsSettingStore());
                woptsAt = now == 0 ? 1 : now;
            }
            return wopts;
        }

        // --watch: the main window starts minimised and watching begins when the logs are read.
        void WatchAtStart()
        {
            if (!Program.Options.Watch || Program.Options.Shot != null) return;
            if (startPaths.Length == 0 && Program.Options.SessionPath == null && !Program.Options.Demo)
            {
                Note("--watch needs logs to open. Give a log file or evt:<channel>.");
                return;
            }
            watchAtStart = true;
            WindowState = FormWindowState.Minimized;
        }

        // Called when the logs are read.
        void WatchAfterLoad()
        {
            if (!watchAtStart) return;
            watchAtStart = false;
            StartWatch();
            ShowWatchWindow();
            if (Opts().Tray && watchTray != null)
            {
                hiddenToTray = true;
                ShowInTaskbar = false;
                Hide();
            }
        }

        void ToggleWatchWindow()
        {
            if (watching && watchForm != null && watchForm.Visible) { watchForm.Close(); return; }
            if (!watching && !StartWatch()) return;
            ShowWatchWindow();
        }

        // Starts watching: Live is turned on, and the icon is shown in the notification area.
        bool StartWatch()
        {
            if (watching) return true;
            if (st.Sources.Count == 0)
            {
                Note("Open a log first, then press Watch.");
                return false;
            }
            Telemetry.Count("watch_open");
            SetLive(true);
            watching = true;
            watchPaused = false;
            watchErrors = watchWarnings = 0;
            watchSince = DateTime.Now;
            alertGate.Reset();
            alertEntry = shownEntry = -1;
            Check(bWatch, true);
            SyncShell();
            try
            {
                watchTray = new WatchTray(theme, false);
                watchTray.ShowLogVice += delegate { ShowLogViceWindow(); };
                watchTray.ShowWatch += delegate { ShowWatchWindow(); };
                watchTray.PauseToggled += delegate { watchPaused = !watchPaused; watchTray.SetPaused(watchPaused); WatchRefresh(true); };
                watchTray.StopRequested += delegate { StopWatch(); };
                watchTray.BalloonClicked += delegate { GoToEntry(ReferenceEquals(alertStore, st) ? shownEntry : -1, true); };
            }
            catch (Exception) { watchTray = null; }
            watchTick.Start();
            WatchRefresh(true);
            return true;
        }

        void StopWatch()
        {
            if (!watching) return;
            watching = false;
            watchTick.Stop();
            Check(bWatch, false);
            SyncShell();
            if (watchTray != null) { watchTray.Dispose(); watchTray = null; }
            if (watchForm != null && watchForm.Visible) watchForm.Hide();
            if (hiddenToTray) ShowLogViceWindow();
            Note("Stopped watching.");
        }

        void ShowWatchWindow()
        {
            if (watchForm == null || watchForm.IsDisposed)
            {
                watchForm = new WatchForm(theme);
                watchForm.OpenRequested += delegate (object s, EventArgs e) { OpenFromWatch(s is int ? (int)s : -1); };
                watchForm.StopRequested += delegate { StopWatch(); };
                watchForm.CloseRequested += delegate { };
            }
            watchForm.ApplyTheme(theme);
            WatchRefresh(true);
            if (!watchForm.Visible) watchForm.Show();
            watchForm.TopMost = watchForm.View.Pin.Checked;
            watchForm.Activate();
        }

        void ShowLogViceWindow()
        {
            hiddenToTray = false;
            if (!Visible) Show();
            ShowInTaskbar = true;
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Front.Bring(this);
        }

        // The newest row, or the one the person picked in the Watch window.
        void OpenFromWatch(int entry)
        {
            Telemetry.Count("watch_goto");
            if (entry < 0 || entry >= st.Count) entry = watchForm != null && watchForm.View.Selected >= 0 && watchForm.View.Selected < st.Count ? watchForm.View.Selected : NewestEntry();
            GoToEntry(entry, true);
        }

        int NewestEntry()
        {
            if (st.Count == 0) return -1;
            return st.Order != null && st.Order.Length >= st.Count ? st.Order[st.Count - 1] : st.Count - 1;
        }

        // Brings LogVice to the front on a row. A row that a filter hides is not shown, and the status line says so.
        void GoToEntry(int entry, bool front)
        {
            if (front) ShowLogViceWindow();
            if (entry < 0 || entry >= st.Count) return;
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            if (homeMode) LeaveHome();
            if (viewCount == 0) return;
            int p = NearestPos(entry);
            SelectPos(p, 2);
            if (view[p] != entry) Note("That row is hidden by a filter. Showing the nearest one.");
        }

        // The new rows of Live: counts, and the alerts the settings ask for.
        void WatchRows(int from)
        {
            if (!watching) return;
            WatchOptions o = Opts();
            int to = st.Count;
            for (int i = from; i < to; i++)
            {
                byte sv = st.Sev[i];
                if (sv >= 3) watchErrors++;
                else if (sv == 2) watchWarnings++;
                bool hl = marks != null && i < marks.Length && marks[i] != 0;
                string kind = WatchAlerts.Classify(sv, hl, o);
                if (kind == null || watchPaused) continue;
                string log = st.Sources[st.Src[i]].Name;
                AlertDecision d = alertGate.Offer(DateTime.Now, kind, WatchAlerts.Title(kind, log), WatchAlerts.Summary(st.Msg[i]));
                alertStore = st;
                if (d.Show) { shownEntry = i; Balloon(d); }
                else if (alertGate.Held == 1) alertEntry = i;
            }
            WatchRefresh(false);
        }

        // An alert from another part of LogVice, through the same limit.
        void WatchRaise(string kind, string text, int entry)
        {
            if (!watching || watchPaused) return;
            AlertDecision d = alertGate.Offer(DateTime.Now, kind, WatchAlerts.Title(kind, null), WatchAlerts.Summary(text));
            if (d.Show) { shownEntry = entry; Balloon(d); }
            else if (alertGate.Held == 1) alertEntry = entry;
        }

        void Balloon(AlertDecision d)
        {
            if (!d.Show) return;
            Telemetry.Count("watch_alert");
            if (watchTray != null) watchTray.Balloon(d.Title, d.Text, d.Kind);
            if (Opts().Sound)
            {
                try { System.Media.SystemSounds.Asterisk.Play(); } catch (Exception) { }
            }
        }

        void WatchTick()
        {
            if (!watching) return;
            AlertDecision d = alertGate.Tick(DateTime.Now);
            if (d.Show) { shownEntry = alertEntry; Balloon(d); }
            WatchRefresh(false);
        }

        // The window and the tooltip of the icon show the counts and the rows.
        void WatchRefresh(bool force)
        {
            string tip = "LogVice watch: " + watchErrors + (watchErrors == 1 ? " error, " : " errors, ") + watchWarnings + (watchWarnings == 1 ? " warning" : " warnings") + (watchPaused ? " (paused)" : "");
            if (watchTray != null) watchTray.SetText(tip);
            if (watchForm == null || watchForm.IsDisposed || !watchForm.Visible && !force) return;
            WatchView v = watchForm.View;
            int sig = st.Count * 31 + watchErrors * 7 + watchWarnings + (watchPaused ? 1 : 0);
            if (!force && sig == watchDrawn && ReferenceEquals(watchStore, st)) return;
            watchStore = st;
            // watchDrawn stays unset while the hour is old, so the next tick draws again with a fresh one.
            watchDrawn = -1;
            v.Data = st;
            // The last hour is counted again at most every two seconds: on a busy log it reads many rows.
            int hourNow = Environment.TickCount;
            if (force || !ReferenceEquals(hourStore, st) || hourNow - hourAt > 2000 || hourNow - hourAt < 0)
            {
                v.Hour = WatchData.LastHour(st);
                hourAt = hourNow;
                hourStore = st;
                watchDrawn = sig;
            }
            v.Errors = watchErrors;
            v.Warnings = watchWarnings;
            v.Since = watchSince;
            v.Paused = watchPaused;
            v.RowsWanted = Opts().Rows;
            v.Names = WatchData.LogNames(st);
            v.Invalidate();
        }

        // A picture of the Watch window for --page watch: made-up counts, no icon and no balloons.
        void ShotWatch()
        {
            SetLive(true);
            watching = true;
            watchSince = DateTime.Now.AddMinutes(-18);
            int n = Math.Min(st.Count, 4000);
            for (int i = st.Count - n; i < st.Count; i++)
            {
                if (st.Sev[i] >= 3) watchErrors++;
                else if (st.Sev[i] == 2) watchWarnings++;
            }
            watchForm = new WatchForm(theme);
            watchForm.StartPosition = FormStartPosition.Manual;
            WatchRefresh(true);
            watchForm.View.Selected = NewestEntry();
            ShowShotPage(watchForm, true);
        }
    }

    // The Watch page of Settings.
    public sealed partial class SettingsDialog
    {
        static readonly int[] WatchRowChoices = { 3, 5, 8, 12, 20 };

        void BuildWatch(List<Control> l)
        {
            l.Add(Bind("watcherrors", new SettingRow(Glyph.Warning, "Alert on errors", null, Toggle("WatchErrors", true, null))));
            l.Add(Bind("watchfindings", new SettingRow(Glyph.Search, "Alert on findings", null, Toggle("WatchFindings", true, null))));
            l.Add(Bind("watchwarnings", new SettingRow(Glyph.Warning, "Alert on warnings", null, Toggle("WatchWarnings", false, null))));
            l.Add(Bind("watchhighlights", new SettingRow(Glyph.Highlight, "Alert on highlight matches", null, Toggle("WatchHighlights", false, null))));
            l.Add(Bind("watchsound", new SettingRow(Glyph.Live, "Play a sound with an alert", null, Toggle("WatchSound", false, null))));
            string[] labels = new string[WatchRowChoices.Length];
            for (int i = 0; i < labels.Length; i++) labels[i] = WatchRowChoices[i].ToString();
            Segmented seg = new Segmented(labels);
            int cur = WatchOptions.Load(store).Rows, at = 0;
            for (int i = 0; i < WatchRowChoices.Length; i++) if (WatchRowChoices[i] <= cur) at = i;
            seg.SetSilently(at);
            seg.Changed += Safe.Wrap(delegate { Settings.Set("WatchRows", WatchRowChoices[seg.Selected].ToString()); Changed(); });
            l.Add(Bind("watchrows", new SettingRow(Glyph.Rows, "Rows in the Watch window", null, seg)));
            l.Add(Bind("watchtray", new SettingRow(Glyph.Computer, "Start minimised to the tray", null, Toggle("WatchTray", false, null))));
        }
    }
}
