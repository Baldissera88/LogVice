namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The quiet line about a check of this PC: what it covers, what it missed, and the one thing to do about that.
    public sealed class CheckBar : FluentControl
    {
        public readonly FlatButton Restart = new FlatButton("Restart as administrator", Glyph.Shield);
        public readonly FlatButton Browse = new FlatButton("Browse logs", Glyph.Browse);
        public readonly FlatButton Dismiss = new FlatButton("", Glyph.Close);
        string message = "";
        bool offerRestart, offerBrowse;

        public CheckBar()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = "Check this PC";
            Height = Dpi.S(36);
            foreach (FlatButton b in new FlatButton[] { Restart, Browse }) { b.Compact = true; b.Outline = true; b.AutoWidth(); b.Height = Dpi.S(28); }
            Dismiss.Compact = true;
            Dismiss.AccessibleName = "Close";
            Dismiss.Height = Dpi.S(28);
            Controls.Add(Restart);
            Controls.Add(Browse);
            Controls.Add(Dismiss);
        }

        public string Message
        {
            get { return message; }
        }

        public bool OffersRestart
        {
            get { return offerRestart; }
        }

        public bool OffersBrowse
        {
            get { return offerBrowse; }
        }

        public void Set(string text, bool restart, bool browse)
        {
            message = text ?? "";
            offerRestart = restart;
            offerBrowse = browse;
            Restart.Visible = restart;
            Browse.Visible = browse;
            AccessibleDescription = message;
            Fit();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Restart.ApplyTheme(t);
            Browse.ApplyTheme(t);
            Dismiss.ApplyTheme(t);
        }

        int TextWidth
        {
            get
            {
                int w = Width - Dpi.S(30) - Dismiss.Width - Dpi.S(12);
                if (offerRestart) w -= Restart.Width + Dpi.S(8);
                if (offerBrowse) w -= Browse.Width + Dpi.S(8);
                return Math.Max(Dpi.S(120), w);
            }
        }

        // One line, or two or three in a narrow window.
        void Fit()
        {
            if (Width <= 0) return;
            int h = Math.Max(Dpi.S(36), Draw.WrapHeight(message, Fonts.Ui, TextWidth) + Dpi.S(14));
            if (Height != h) Height = h;
            int y = (Height - Dismiss.Height) / 2;
            int x = Width - Dpi.S(14) - Dismiss.Width;
            Dismiss.Location = new Point(x, y);
            foreach (FlatButton b in new FlatButton[] { Browse, Restart })
            {
                if (b == Browse ? !offerBrowse : !offerRestart) continue;
                x -= b.Width + Dpi.S(8);
                b.Location = new Point(x, y);
            }
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Fit();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            RectangleF r = new RectangleF(Dpi.S(12), Dpi.S(1), Width - Dpi.S(24) - 1, Height - Dpi.S(5));
            Draw.Fill(g, r, Dpi.F(6), theme.Card);
            int w = TextWidth;
            int th = Draw.WrapHeight(message, Fonts.Ui, w);
            Draw.Text(g, message, Fonts.Ui, new Rectangle(Dpi.S(24), (Height - th) / 2 - Dpi.S(1), w, th + 2), theme.Text2, Draw.Wrap);
        }
    }

    // "Check this PC".
    public sealed partial class MainForm
    {
        CheckBar checkBar;
        // The check whose logs are open (or that found nothing), and the last one that was read, for Back and Forward.
        CheckRun check, lastCheck;
        bool checkPlanning;
        // Counts what the user opens. A refresh of the view or a reload is not counted.
        int pickGen;
        // What the check reads. Tests give their own.
        Func<CheckRun> checkPlan = delegate { return CheckPc.Plan(new CheckEnv()); };

        void BuildCheckBar()
        {
            checkBar = new CheckBar();
            checkBar.Dock = DockStyle.Top;
            checkBar.Visible = false;
            checkBar.Restart.Click += Safe.Wrap(delegate { if (Program.RestartElevated(this, new string[] { "--check-pc" })) Close(); });
            checkBar.Browse.Click += Safe.Wrap(delegate { OpenBrowse(null); });
            checkBar.Dismiss.Click += Safe.Wrap(delegate { checkBar.Set("", false, false); SyncCheckBar(); });
        }

        // Finds the logs in the background, then reads them like any others.
        void CheckThisPc()
        {
            if (checkPlanning) return;
            checkPlanning = true;
            int gen = pickGen;
            object compared = cmp;
            status.LeftText = "Looking for the logs of this PC\u2026";
            status.Progress = 0.5f;
            status.Invalidate();
            noteTimer.Stop();
            Task.Factory.StartNew(delegate
            {
                CheckRun run;
                try { run = checkPlan(); }
                catch (Exception) { run = new CheckRun(); }
                SafeInvoke(delegate
                {
                    checkPlanning = false;
                    status.Progress = -1f;
                    UpdateStatus();
                    // Something else was opened in the meantime.
                    if (gen == pickGen && compared == cmp) OpenCheck(run);
                });
            });
        }

        void OpenCheck(CheckRun run)
        {
            if (run.Paths.Count == 0)
            {
                // What is open stays open.
                if (st.Sources.Count == 0 && !loading) check = null;
                ShowCheckNothing(run);
                return;
            }
            if (cmp != null) EndCompare();
            demoNext = false;
            checkFolded = false;
            OpenFiles(run.Paths.ToArray(), false, false, run);
        }

        void ShowCheckNothing(CheckRun run)
        {
            checkBar.Set(CheckPc.NothingText(run), run.AllRefused > 0 && !Program.IsAdmin, true);
            SyncCheckBar();
        }

        // The load of a check has ended. False when it gave no rows, so there is nothing to show.
        bool CheckLoaded(Store s, LoadToken tok)
        {
            check.Count(s.Sources, tok.State == 1 || tok.Oom);
            if (s.Count > 0)
            {
                lastCheck = check;
                // The title already says which logs these are, so the line is only for what was missed.
                checkBar.Set(check.Incomplete ? CheckPc.Line(check) : "", check.AllRefused > 0 && !Program.IsAdmin, false);
                return true;
            }
            ShowCheckNothing(check);
            check = null;
            return false;
        }

        void SyncCheckBar()
        {
            if (checkBar == null) return;
            bool show = checkBar.Message.Length > 0 && cmp == null && !loading && viewKind == ViewKind.Logs
                && (!LogsHidden || (activePage.Id == ShellPlaces.Home && check == null));
            if (checkBar.Visible != show) checkBar.Visible = show;
        }

        // The headline of a check with nothing wrong says which days it covers, and what it could not read.
        void CheckStory(Story s)
        {
            if (check == null || s == Story.None || s.Verdict != StoryVerdict.Healthy) return;
            s.Headline = CheckPc.HealthyHeadline(check);
            // Not green when something was missed.
            if (check.Incomplete) s.Verdict = StoryVerdict.Unknown;
        }
    }
}
