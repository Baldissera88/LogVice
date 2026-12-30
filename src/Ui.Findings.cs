namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Text;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The look of a finding in every part of the window: its colour and its word.
    static class FindingLook
    {
        public static Color Tint(Theme t, FindingSeverity s)
        {
            return s == FindingSeverity.Problem ? t.ErrFg : s == FindingSeverity.Warning ? t.WarnFg : t.Text3;
        }

        // The tone of a count chip: 2 red, 1 amber, 3 grey.
        public static int Tone(FindingSeverity s)
        {
            return s == FindingSeverity.Problem ? 2 : s == FindingSeverity.Warning ? 1 : 3;
        }
    }

    // One finding as a card in the findings panel: the title, how often and when, what it means, what to check and two buttons.
    public sealed class FindingCard : FluentControl, IMeasured
    {
        public readonly Finding Item;
        public bool Active;
        readonly FlatButton bShow, bFirst;
        public event EventHandler ShowRows, GoFirst, Chosen, EscapePressed;
        public event Action<int> Stepped;

        public FindingCard(Finding f)
        {
            Item = f;
            TabStop = true;
            Cursor = Cursors.Hand;
            bShow = new FlatButton("Show rows", Glyph.None);
            bFirst = new FlatButton("Go to first", Glyph.None);
            foreach (FlatButton b in new FlatButton[] { bShow, bFirst })
            {
                b.Compact = true;
                b.Outline = true;
                b.Height = Dpi.S(28);
                b.AutoWidth();
                b.Cursor = Cursors.Hand;
                Controls.Add(b);
            }
            bShow.Click += delegate { if (ShowRows != null) ShowRows(this, EventArgs.Empty); };
            bFirst.Click += delegate { if (GoFirst != null) GoFirst(this, EventArgs.Empty); };
        }

        public FlatButton[] Buttons
        {
            get { return new FlatButton[] { bShow, bFirst }; }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            bShow.ApplyTheme(t);
            bFirst.ApplyTheme(t);
        }

        string TimeText()
        {
            string when = FindingsText.When(Item);
            string seen = Item.Seen.Length > 0 && Item.Rule.SeenLabel != null ? Item.Rule.SeenLabel + ": " + string.Join(", ", Item.Seen) : "";
            if (when.Length > 0 && seen.Length > 0) return when + "\n" + seen;
            return when.Length > 0 ? when : seen;
        }

        string StepsText()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < Item.Rule.Next.Length; i++)
            {
                if (i > 0) sb.Append('\n');
                sb.Append(i + 1).Append(". ").Append(Item.Rule.Next[i]);
            }
            return sb.ToString();
        }

        sealed class Lay
        {
            public int Pad, Left, Tw, Head, Title, Time, MeanLabel, Mean, NextLabel, Next, Buttons, Height;
        }

        Lay Compute(int width)
        {
            Lay l = new Lay();
            l.Pad = Dpi.S(12);
            l.Left = Dpi.S(16);
            l.Tw = Math.Max(Dpi.S(80), width - l.Left - l.Pad);
            int y = Dpi.S(10);
            l.Head = y;
            y += Fonts.SmallSemibold.Height + Dpi.S(4);
            l.Title = y;
            y += Draw.WrapHeight(Item.Rule.Title, Fonts.UiSemibold, l.Tw) + Dpi.S(2);
            string tt = TimeText();
            l.Time = y;
            if (tt.Length > 0) y += Draw.WrapHeight(tt, Fonts.Small, l.Tw) + Dpi.S(8);
            else y += Dpi.S(4);
            l.MeanLabel = y;
            y += Fonts.SmallSemibold.Height + Dpi.S(2);
            l.Mean = y;
            y += Draw.WrapHeight(Item.Rule.Meaning, Fonts.Small, l.Tw) + Dpi.S(8);
            l.NextLabel = y;
            y += Fonts.SmallSemibold.Height + Dpi.S(2);
            l.Next = y;
            y += Draw.WrapHeight(StepsText(), Fonts.Small, l.Tw) + Dpi.S(10);
            l.Buttons = y;
            y += Dpi.S(28) + Dpi.S(12);
            l.Height = y;
            return l;
        }

        public int Measure(int width)
        {
            return Compute(width).Height;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            Lay l = Compute(Width);
            int x = l.Left;
            foreach (FlatButton b in new FlatButton[] { bShow, bFirst })
            {
                b.AutoWidth();
                b.Location = new Point(x, l.Buttons);
                x += b.Width + Dpi.S(6);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Focus();
            if (Chosen != null) Chosen(this, EventArgs.Empty);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; if (Chosen != null) Chosen(this, EventArgs.Empty); }
            else if (e.KeyCode == Keys.Down) { e.Handled = true; if (Stepped != null) Stepped(1); }
            else if (e.KeyCode == Keys.Up) { e.Handled = true; if (Stepped != null) Stepped(-1); }
            else if (e.KeyCode == Keys.Escape) { e.Handled = true; if (EscapePressed != null) EscapePressed(this, EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Lay l = Compute(Width);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            Color tint = FindingLook.Tint(theme, Item.Rule.Severity);
            Color fill = Active ? Theme.Mix(theme.CardAlt, tint, theme.IsDark ? 0.12f : 0.07f) : theme.CardAlt;
            if (hot) fill = Theme.Over(fill, theme.Hover);
            Draw.Fill(g, r, Dpi.F(7), fill);
            Draw.Stroke(g, r, Dpi.F(7), Active ? Theme.Mix(theme.Divider, tint, 0.7f) : theme.Divider, 1f);
            Draw.Fill(g, new RectangleF(Dpi.S(6), Dpi.S(10), Dpi.S(3), Math.Max(Dpi.S(8), Height - Dpi.S(20))), Dpi.F(1.5f), tint);

            int x = l.Left;
            FindingSeverity sev = Item.Rule.Severity;
            int icon = Dpi.S(14);
            RectangleF ir = new RectangleF(x, l.Head + (Fonts.SmallSemibold.Height - icon) / 2f, icon, icon);
            if (sev == FindingSeverity.Problem) Draw.Severity(g, 3, ir, theme);
            else if (sev == FindingSeverity.Warning) Draw.Severity(g, 2, ir, theme);
            else Draw.Fill(g, new RectangleF(ir.X + icon / 2f - Dpi.S(3), ir.Y + icon / 2f - Dpi.S(3), Dpi.S(6), Dpi.S(6)), Dpi.S(3), tint);
            string count = FindingsText.Times(Item.Count) + (Item.Capped && Item.Count >= FindingScanner.MaxCount ? " or more" : "");
            int cw = Draw.Measure(count, Fonts.Small).Width + 2;
            Draw.Text(g, FindingsText.SeverityName(sev), Fonts.SmallSemibold, new Rectangle(x + icon + Dpi.S(6), l.Head, Math.Max(0, l.Tw - icon - cw - Dpi.S(12)), Fonts.SmallSemibold.Height), tint, Draw.Line);
            Draw.Text(g, count, Fonts.Small, new Rectangle(Width - l.Pad - cw, l.Head, cw, Fonts.SmallSemibold.Height), theme.Text2, Draw.Line);
            Draw.Text(g, Item.Rule.Title, Fonts.UiSemibold, new Rectangle(x, l.Title, l.Tw, l.Time - l.Title), theme.Text, Draw.Wrap);
            string tt = TimeText();
            if (tt.Length > 0) Draw.Text(g, tt, Fonts.Small, new Rectangle(x, l.Time, l.Tw, l.MeanLabel - l.Time), theme.Text3, Draw.Wrap);
            Draw.Text(g, "What it means", Fonts.SmallSemibold, new Rectangle(x, l.MeanLabel, l.Tw, Fonts.SmallSemibold.Height), theme.Text3, Draw.Line);
            Draw.Text(g, Item.Rule.Meaning, Fonts.Small, new Rectangle(x, l.Mean, l.Tw, l.NextLabel - l.Mean), theme.Text, Draw.Wrap);
            Draw.Text(g, "Check next", Fonts.SmallSemibold, new Rectangle(x, l.NextLabel, l.Tw, Fonts.SmallSemibold.Height), theme.Text3, Draw.Line);
            Draw.Text(g, StepsText(), Fonts.Small, new Rectangle(x, l.Next, l.Tw, l.Buttons - l.Next), theme.Text, Draw.Wrap);
            if (Focused && ShowFocusCues) Draw.Stroke(g, r, Dpi.F(7), theme.Accent, Dpi.F(1.5f));
        }
    }

    // The grip on the left edge of the panel: drag it to change the width.
    sealed class FindingsGrip : FluentControl
    {
        int startX, startW;
        bool dragging;
        public Action<int> WidthWanted;
        public Action Released;
        Func<int> currentWidth;

        public FindingsGrip(Func<int> width)
        {
            currentWidth = width;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Cursor = Cursors.SizeWE;
            Width = Dpi.S(8);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            dragging = true;
            startX = Control.MousePosition.X;
            startW = currentWidth();
            Capture = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!dragging || WidthWanted == null) return;
            WidthWanted(startW - (Control.MousePosition.X - startX));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Capture = false;
            if (Released != null) Released();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            int w = Dpi.S(3), h = Dpi.S(36);
            Draw.Fill(g, new RectangleF((Width - w) / 2f, (Height - h) / 2f, w, h), w / 2f, hot || dragging ? theme.Accent : theme.Divider);
        }
    }

    // A line of text in the panel: what it says when there is nothing to show.
    sealed class FindingsNote : FluentControl, IMeasured
    {
        public FindingsNote()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public int Measure(int width)
        {
            return Draw.WrapHeight(Text, Fonts.Ui, Math.Max(Dpi.S(60), width - Dpi.S(8))) + Dpi.S(16);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Surface);
            Draw.Text(e.Graphics, Text, Fonts.Ui, new Rectangle(Dpi.S(4), Dpi.S(4), Math.Max(0, Width - Dpi.S(8)), Math.Max(0, Height - Dpi.S(4))), theme.Text2, Draw.Wrap);
        }
    }

    // The findings of the open logs, to the right of the log list. Hidden until F6 or the Findings count is chosen.
    public sealed class FindingsPanel : FluentControl
    {
        public const string Title = "Findings";
        readonly FindingsGrip grip;
        readonly FlatButton bClose;
        readonly Panel scroll = new Panel();
        readonly Panel col = new Panel();
        readonly FindingsNote note = new FindingsNote();
        readonly List<FindingCard> cards = new List<FindingCard>();
        readonly HashSet<Control> hooked = new HashSet<Control>();
        FindingsResult result = FindingsResult.None;
        int shownVersion = -1;
        string active;
        bool busy, off;
        public event Action<Finding> ShowRows, GoFirst, Chosen;
        public event EventHandler CloseRequested;
        public event Action<int> WidthWanted;
        public event EventHandler WidthSettled;

        public FindingsPanel()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Padding = new Padding(0);
            grip = new FindingsGrip(delegate { return Width; });
            grip.Dock = DockStyle.Left;
            grip.WidthWanted = delegate (int w) { if (WidthWanted != null) WidthWanted(w); };
            grip.Released = delegate { if (WidthSettled != null) WidthSettled(this, EventArgs.Empty); };
            bClose = new FlatButton("", Glyph.Close);
            bClose.Compact = true;
            bClose.Size = new Size(Dpi.S(28), Dpi.S(28));
            bClose.Click += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
            scroll.AutoScroll = true;
            scroll.Resize += delegate { Relayout(); };
            scroll.HandleCreated += delegate { NativeMethods.ScrollTheme(scroll, theme.IsDark); };
            scroll.Controls.Add(col);
            note.Visible = false;
            col.Controls.Add(note);
            Controls.Add(scroll);
            Controls.Add(bClose);
            Controls.Add(grip);
            Visible = false;
            HookWheel(scroll);
            HookWheel(note);
            ThemedScroll.Attach(scroll, delegate { return theme; });
        }

        bool pageMode;

        // On the Findings page of the new layout: no grip, no close button, no header and no card; the column is centred.
        public bool PageMode
        {
            get { return pageMode; }
            set
            {
                if (pageMode == value) return;
                pageMode = value;
                grip.Visible = !value;
                bClose.Visible = !value;
                ApplyTheme(theme);
                PerformLayout();
                Relayout();
                Invalidate();
            }
        }

        public string ActiveRule
        {
            get { return active; }
        }

        int GripWidth
        {
            get { return pageMode ? 0 : grip.Width; }
        }

        public int HeaderHeight
        {
            get { return pageMode ? 0 : Dpi.S(58); }
        }

        public IList<FindingCard> Cards
        {
            get { return cards; }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            BackColor = pageMode ? t.Bg : t.Card;
            scroll.BackColor = col.BackColor = pageMode ? t.Bg : t.Card;
            bClose.ApplyTheme(t);
            grip.ApplyTheme(t);
            note.ApplyTheme(t);
            foreach (FindingCard c in cards) c.ApplyTheme(t);
            if (scroll.IsHandleCreated) NativeMethods.ScrollTheme(scroll, t.IsDark);
            Invalidate();
        }

        // Shows what a scan found. busy: more rows are still being read. off: the feature is turned off.
        public void SetResult(FindingsResult r, bool isBusy, bool isOff)
        {
            bool same = r.Version == shownVersion && ReferenceEquals(r.Items, result.Items);
            result = r;
            busy = isBusy;
            off = isOff;
            if (!same) Rebuild();
            else UpdateNote();
            Invalidate(new Rectangle(0, 0, Width, HeaderHeight));
        }

        public void SetActive(string ruleId)
        {
            active = ruleId;
            foreach (FindingCard c in cards) { bool a = c.Item.Rule.Id == ruleId; if (c.Active != a) { c.Active = a; c.Invalidate(); } }
        }

        public void Reveal(string ruleId)
        {
            SetActive(ruleId);
            foreach (FindingCard c in cards)
            {
                if (c.Item.Rule.Id != ruleId) continue;
                Relayout();
                scroll.AutoScrollPosition = new Point(0, Math.Max(0, c.Top - Dpi.S(8)));
                break;
            }
        }

        public void FocusFirst()
        {
            if (cards.Count > 0) cards[0].Focus();
            else bClose.Focus();
        }

        void UpdateNote()
        {
            string text = null;
            if (off) text = "Known problems are turned off. Turn on Look for known problems in Settings > Reading.";
            else if (cards.Count == 0) text = busy ? "Looking for known problems\u2026" : "No known problems found in the open logs. LogVice looks for failed installs, download errors, update errors and other problems it knows. It does not look at rows it cannot read.";
            if (text == null) { if (note.Visible) { note.Visible = false; Relayout(); } return; }
            if (note.Text != text) note.Text = text;
            if (!note.Visible) note.Visible = true;
            Relayout();
        }

        void Rebuild()
        {
            int keep = -scroll.AutoScrollPosition.Y;
            col.SuspendLayout();
            foreach (FindingCard c in cards) { col.Controls.Remove(c); c.Dispose(); }
            cards.Clear();
            foreach (Finding f in result.Items)
            {
                FindingCard c = new FindingCard(f);
                c.Active = f.Rule.Id == active;
                c.ApplyTheme(theme);
                Finding item = f;
                c.ShowRows += delegate { if (ShowRows != null) ShowRows(item); };
                c.GoFirst += delegate { if (GoFirst != null) GoFirst(item); };
                c.Chosen += delegate { if (Chosen != null) Chosen(item); };
                c.Stepped += delegate (int dir) { Step(item, dir); };
                c.EscapePressed += delegate { if (CloseRequested != null) CloseRequested(this, EventArgs.Empty); };
                cards.Add(c);
                col.Controls.Add(c);
                HookWheel(c);
            }
            col.ResumeLayout(false);
            shownVersion = result.Version;
            UpdateNote();
            Relayout();
            if (keep > 0) scroll.AutoScrollPosition = new Point(0, keep);
        }

        void Step(Finding from, int dir)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Item != from) continue;
                int j = i + dir;
                if (j < 0 || j >= cards.Count) return;
                cards[j].Focus();
                Relayout();
                int top = cards[j].Top + scroll.AutoScrollPosition.Y;
                if (top < 0 || top + cards[j].Height > scroll.ClientSize.Height) scroll.AutoScrollPosition = new Point(0, Math.Max(0, cards[j].Top - Dpi.S(8)));
                return;
            }
        }

        void HookWheel(Control c)
        {
            if (!hooked.Add(c)) return;
            c.MouseWheel += delegate (object s, MouseEventArgs e)
            {
                if (s == scroll) return;
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
                int y = -scroll.AutoScrollPosition.Y - e.Delta / 120 * Dpi.S(70);
                scroll.AutoScrollPosition = new Point(0, Math.Max(0, y));
            };
            foreach (FlatButton b in new FlatButton[0]) HookWheel(b);
            FindingCard fc = c as FindingCard;
            if (fc != null) foreach (FlatButton b in fc.Buttons) HookWheel(b);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (scroll == null || bClose == null) return;
            bClose.Location = new Point(Width - Dpi.S(10) - bClose.Width, Dpi.S(10));
            scroll.SetBounds(GripWidth, HeaderHeight, Math.Max(0, Width - GripWidth - (pageMode ? 0 : Dpi.S(4))), Math.Max(0, Height - HeaderHeight - (pageMode ? 0 : Dpi.S(6))));
        }

        void Relayout()
        {
            int pad = Dpi.S(8);
            int w = Math.Max(Dpi.S(160), scroll.Width - pad * 2);
            if (pageMode) w = Math.Min(w, Dpi.S(760));
            int y = Dpi.S(2);
            int need = Dpi.S(12);
            if (note.Visible) need += note.Measure(w) + Dpi.S(4);
            foreach (FindingCard c in cards) need += c.Measure(w) + Dpi.S(8);
            // With a scroll bar the cards are narrower, so they never need a sideways scroll bar.
            if (need > scroll.Height) w = Math.Max(Dpi.S(160), w - SystemInformation.VerticalScrollBarWidth);
            col.SuspendLayout();
            if (note.Visible)
            {
                int nh = note.Measure(w);
                note.SetBounds(0, y, w, nh);
                y += nh + Dpi.S(4);
            }
            foreach (FindingCard c in cards)
            {
                int h = c.Measure(w);
                c.SetBounds(0, y, w, h);
                y += h + Dpi.S(8);
            }
            col.ResumeLayout(true);
            int colX = pad;
            if (pageMode)
            {
                colX = Math.Max(pad, (scroll.ClientSize.Width - w) / 2);
            }
            col.SetBounds(colX, scroll.AutoScrollPosition.Y, w, y + Dpi.S(8));
            foreach (FindingCard c in cards) c.Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) Relayout();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : theme.Bg);
            if (pageMode) return;
            RectangleF r = new RectangleF(grip.Width, 0, Width - grip.Width - 1, Height - 1);
            Draw.Fill(g, r, Dpi.F(7), theme.Card);
            Draw.Stroke(g, r, Dpi.F(7), theme.Divider, 1f);
            int x = grip.Width + Dpi.S(16);
            int tw = Math.Max(0, Width - x - bClose.Width - Dpi.S(20));
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(x, Dpi.S(10), tw, Fonts.UiSemibold.Height + 2), theme.Text, Draw.Line);
            string sub = off ? "Off" : busy && !result.Any ? "Looking\u2026" : result.KindsSummary();
            if (busy && result.Any) sub += ". Still looking\u2026";
            Draw.Text(g, sub, Fonts.Small, new Rectangle(x, Dpi.S(12) + Fonts.UiSemibold.Height, tw, Fonts.Small.Height + 2), theme.Text2, Draw.Line);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, grip.Width + Dpi.S(8), HeaderHeight - 1, Width - Dpi.S(8), HeaderHeight - 1);
        }
    }

    // In the detail pane of a row that a finding matched: the title of the finding, as a link to its card.
    public sealed class FindingLine : FluentControl
    {
        Finding item;
        int more;
        public event EventHandler Clicked;

        public FindingLine()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            Height = Dpi.S(30);
            Visible = false;
        }

        public Finding Item
        {
            get { return item; }
        }

        public void SetFinding(Finding f, int others)
        {
            item = f;
            more = others;
            Invalidate();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (Clicked != null) Clicked(this, EventArgs.Empty);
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
            if (item == null) return;
            Color tint = FindingLook.Tint(theme, item.Rule.Severity);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - Dpi.S(5));
            Draw.Fill(g, r, Dpi.F(6), Theme.Mix(theme.Card, tint, 0.12f));
            Draw.Stroke(g, r, Dpi.F(6), Theme.Mix(theme.Card, tint, 0.5f), 1f);
            int h = (int)r.Height + 1;
            Draw.Text(g, "Finding", Fonts.SmallSemibold, new Rectangle(Dpi.S(14), 0, Dpi.S(60), h), tint, Draw.Line);
            int x = Dpi.S(14) + Draw.Measure("Finding", Fonts.SmallSemibold).Width + Dpi.S(10);
            string tail = more > 0 ? "  and " + more + " more" : "";
            int tw = Draw.Measure(tail, Fonts.Small).Width;
            Draw.Text(g, item.Rule.Title, Fonts.Ui, new Rectangle(x, 0, Math.Max(0, Width - x - tw - Dpi.S(16)), h), theme.Accent, Draw.Line);
            if (tail.Length > 0)
            {
                int w = Math.Min(Draw.Measure(item.Rule.Title, Fonts.Ui).Width, Math.Max(0, Width - x - tw - Dpi.S(16)));
                Draw.Text(g, tail, Fonts.Small, new Rectangle(x + w + Dpi.S(2), 0, tw + 4, h), theme.Text2, Draw.Line);
            }
            if (Focused && ShowFocusCues) Draw.Stroke(g, r, Dpi.F(6), theme.Accent, Dpi.F(1.5f));
        }
    }

    // The main window's side of findings: the scan, the count, the panel, the filter and the line in the detail pane.
    public sealed partial class MainForm
    {
        StatChip cFindings;
        FindingsPanel fdPanel;
        FindingLine fdLine;
        FluentButton bFdFilter;
        FindingScanner fdScan;
        readonly FindingAlerts fdAlerts = new FindingAlerts();
        FindingsResult fdResult = FindingsResult.None;
        bool fdOpen, fdWidthSaved;
        int fdBusy;
        HashSet<int> fdFilter;
        string fdFilterId;

        static bool FindingsOn
        {
            get { return Settings.GetBool("Findings", true); }
        }

        void BuildFindingsChip()
        {
            cFindings = Chip("Findings", 3, "Known problems found in the open logs. Click, or press F6, to show them", delegate { ToggleFindings(); });
            cFindings.Selected = true;
        }

        void BuildFindingsPanel()
        {
            fdPanel = new FindingsPanel();
            fdPanel.Dock = DockStyle.Right;
            fdWidthSaved = Settings.Get("FindingsWidth") != null;
            fdPanel.Width = Settings.GetInt("FindingsWidth", Dpi.S(380), Dpi.S(240), Dpi.S(900));
            content.Controls.Add(fdPanel);
            fdPanel.CloseRequested += delegate { CloseFindings(); };
            fdPanel.ShowRows += delegate (Finding f) { LeaveFindingsPage(); FindingShowRows(f); };
            fdPanel.GoFirst += delegate (Finding f) { LeaveFindingsPage(); FindingGoFirst(f, true); };
            fdPanel.Chosen += delegate (Finding f)
            {
                fdPanel.SetActive(f.Rule.Id);
                if (!fdInPage) FindingGoFirst(f, false);
                else
                {
                    // On the Findings page the chosen card is what Back comes back to.
                    FindingsPage page = activePage as FindingsPage;
                    if (page != null) page.SetRule(f.Rule.Id);
                }
            };
            fdPanel.WidthWanted += delegate (int w) { SetFindingsWidth(w); };
            fdPanel.WidthSettled += delegate { fdWidthSaved = true; Settings.Set("FindingsWidth", fdPanel.Width.ToString(CultureInfo.InvariantCulture)); };
        }

        FluentButton MakeFindingFilterButton()
        {
            bFdFilter = Btn(ButtonKind.Subtle, Glyph.None, "", "Show every row again", delegate { ClearFindingFilter(); filterBar.PerformLayout(); RebuildView(false); });
            bFdFilter.Toggle = false;
            bFdFilter.Trailing = Glyph.Close;
            bFdFilter.Visible = false;
            return bFdFilter;
        }

        int MaxFindingsWidth()
        {
            int total = content != null ? content.ClientSize.Width : 0;
            return Math.Max(Dpi.S(240), (int)(total * 0.6));
        }

        void SetFindingsWidth(int w)
        {
            int clamped = Math.Max(Dpi.S(240), Math.Min(MaxFindingsWidth(), w));
            if (fdPanel.Width != clamped) fdPanel.Width = clamped;
        }

        // The window got smaller: the panel never takes more than most of the list's width.
        void FitFindings()
        {
            if (fdPanel == null || !fdPanel.Visible) return;
            SetFindingsWidth(fdPanel.Width);
        }

        // What shows follows the setting, the logs and the view: the count, the panel and the line in the detail pane.
        void SyncFindings()
        {
            if (fdPanel == null) return;
            bool usable = FindingsOn && cmp == null && st.Sources.Count > 0 && !loading;
            bool show = fdInPage || (fdOpen && usable && viewKind == ViewKind.Logs && !start.Visible && !LogsHidden);
            if (fdPanel.Visible != show)
            {
                fdPanel.Visible = show;
                if (show)
                {
                    // Until the user drags the edge, the panel takes a bit over a third of the window.
                    if (!fdWidthSaved) fdPanel.Width = Math.Max(Dpi.S(280), Math.Min(Dpi.S(400), content.ClientSize.Width * 38 / 100));
                    SetFindingsWidth(fdPanel.Width);
                }
            }
            bool chip = usable && (fdResult.Any || fdOpen);
            chipRow.ShowFindings = chip;
            cFindings.Emphasis = fdOpen && usable;
            cFindings.Tone = fdResult.Any ? FindingLook.Tone(fdResult.Worst) : 3;
            cFindings.SetCount(fdResult.Items.Count, fdResult.Any);
            cFindings.Invalidate();
            tips.SetToolTip(cFindings, fdResult.Any ? fdResult.KindsSummary() + ". Click, or press F6, to show or hide them" : "No known problems found. Click, or press F6, to show the panel");
            fdPanel.SetResult(fdResult, fdBusy > 0 || loading, !FindingsOn);
            SyncStory();
            if (newLayout)
            {
                SyncShell();
                if (fdInPage && activePage != null) activePage.RefreshPage();
            }
        }

        void ToggleFindings()
        {
            if (viewKind != ViewKind.Logs) return;
            if (!FindingsOn) { Note("Known problems are turned off. Turn on Look for known problems in Settings > Reading."); return; }
            if (st.Sources.Count == 0 || loading || cmp != null) { Note("Open some logs first, then press F6 to see the known problems in them."); return; }
            if (start.Visible) LeaveHome();
            fdOpen = !fdOpen;
            if (fdOpen) Telemetry.Count("findings_open");
            SyncFindings();
            if (fdOpen) fdPanel.FocusFirst();
            else if (grid.Visible) grid.Focus();
        }

        void CloseFindings()
        {
            if (!fdOpen) return;
            fdOpen = false;
            SyncFindings();
            if (grid.Visible) grid.Focus();
        }

        // ---------- scanning ----------

        // New logs were read: look for the rules from the start.
        void FindingsStart()
        {
            StoryBegin();
            FindingsClear();
            fdAlerts.Reset();
            if (!FindingsOn || cmp != null || st.Count == 0 || st.Sources.Count == 0) return;
            fdScan = new FindingScanner(st);
            RunFindings();
            SyncFindings();
        }

        // The rows of the old logs are gone or about to be: forget what was found.
        void FindingsClear()
        {
            if (fdScan != null) fdScan.Cancel();
            fdScan = null;
            fdResult = FindingsResult.None;
            ClearFindingFilter();
            if (fdPanel != null) SyncFindings();
            if (fdLine != null && fdLine.Visible) { fdLine.Visible = false; FitDetail(); }
        }

        // A new problem while watching is an alert in the Watch window.
        void FindingsAlert(FindingsResult r)
        {
            foreach (string title in fdAlerts.Next(r))
                if (Opts().Findings) WatchAlerts.Raise(WatchKinds.Finding, title);
        }

        void FindingsAppended()
        {
            if (fdScan == null || fdScan.Store != st || cmp != null) return;
            RunFindings();
        }

        void RunFindings()
        {
            FindingScanner sc = fdScan;
            if (sc == null) return;
            int n = st.Count;
            fdBusy++;
            Task.Factory.StartNew(delegate
            {
                try { sc.ScanTo(n); }
                catch (Exception) { }
                SafeInvoke(delegate
                {
                    fdBusy = Math.Max(0, fdBusy - 1);
                    if (sc != fdScan) return;
                    ApplyFindings(sc.Result);
                });
            });
        }

        void ApplyFindings(FindingsResult r)
        {
            try { ApplyFindingsNow(r); }
            finally { StoryAfterFindings(); }
        }

        void ApplyFindingsNow(FindingsResult r)
        {
            bool changed = r.Version != fdResult.Version || !ReferenceEquals(r.Items, fdResult.Items);
            fdResult = r;
            FindingsAlert(r);
            if (fdFilterId != null)
            {
                Finding f = r.Find(fdFilterId);
                if (f != null) fdFilter = f.RowSet();
            }
            SyncFindings();
            if (changed) UpdateFindingLine();
        }

        // The setting was changed in Settings.
        void FindingsSettingChanged()
        {
            if (fdPanel == null) return;
            bool on = FindingsOn;
            if (!on) { FindingsClear(); SyncFindings(); }
            else if (fdScan == null && st.Sources.Count > 0 && !loading) FindingsStart();
        }

        // ---------- what a card does ----------

        void ClearFindingFilter()
        {
            fdFilter = null;
            fdFilterId = null;
            if (bFdFilter != null && bFdFilter.Visible) bFdFilter.Visible = false;
            if (fdPanel != null) fdPanel.SetActive(null);
        }

        void FindingShowRows(Finding f)
        {
            if (viewKind != ViewKind.Logs || loading) return;
            Telemetry.Count("finding_rows");
            fdFilter = f.RowSet();
            fdFilterId = f.Rule.Id;
            string title = f.Rule.Title;
            int most = ClientSize.Width < Dpi.S(1100) ? 12 : 34;
            if (title.Length > most) title = title.Substring(0, most - 1) + "\u2026";
            bFdFilter.Text = "Finding: " + title;
            bFdFilter.Visible = true;
            filterBar.PerformLayout();
            fdPanel.SetActive(f.Rule.Id);
            int entry = f.FirstEntry;
            afterView = delegate { SelectEntry(entry); };
            RebuildView(false);
            Note("Showing the " + f.Rows.Length.ToString("N0", CultureInfo.CurrentCulture) + (f.Rows.Length == 1 ? " row" : " rows") + " of this finding. Clear filters shows every row again.");
        }

        // Selects a row by its entry. False when a filter hides it.
        bool SelectEntry(int entry)
        {
            if (entry < 0 || entry >= st.Count || viewCount == 0) return false;
            int p = NearestPos(entry);
            if (p < 0 || view[p] != entry) return false;
            SelectPos(p, 1);
            return true;
        }

        // Selects the first row of a finding. When a filter hides the row and clear is set, the filters end first.
        void FindingGoFirst(Finding f, bool clear)
        {
            if (viewKind != ViewKind.Logs || loading) return;
            if (clear) Telemetry.Count("finding_first");
            int entry = f.FirstEntry;
            if (entry < 0) return;
            if (SelectEntry(entry)) { grid.Focus(); return; }
            if (!clear) { Note("The first row of this finding is hidden by a filter. Choose Go to first, or Clear filters."); return; }
            afterView = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
            ClearFilters();
        }

        // ---------- the line in the detail pane ----------

        void BuildFindingLine()
        {
            fdLine = new FindingLine();
            fdLine.Dock = DockStyle.Top;
            fdLine.Clicked += delegate
            {
                if (fdLine.Item == null) return;
                string id = fdLine.Item.Rule.Id;
                if (!fdOpen) { fdOpen = true; Telemetry.Count("findings_open"); }
                SyncFindings();
                fdPanel.Reveal(id);
            };
            body.Controls.Add(fdLine);
        }

        void ShowFindingLine(int entry)
        {
            List<Finding> list = entry >= 0 && FindingsOn && cmp == null && fdScan != null && fdScan.Store == st ? fdResult.For(entry) : null;
            if (list == null || list.Count == 0)
            {
                if (fdLine.Visible) { fdLine.Visible = false; FitDetail(); }
                return;
            }
            fdLine.SetFinding(list[0], list.Count - 1);
            int lineH = ClientSize.Height < Dpi.S(780) ? Dpi.S(26) : Dpi.S(30);
            if (fdLine.Height != lineH) { fdLine.Height = lineH; FitDetail(); }
            if (!fdLine.Visible) { fdLine.Visible = true; FitDetail(); }
        }

        void UpdateFindingLine()
        {
            if (fdLine == null && fdResult.Items.Count == 0) return;
            int p = CurPos();
            ShowFindingLine(p >= 0 ? view[p] : -1);
            FitDetail();
        }

        int FindingLineHeight
        {
            get { return fdLine != null && fdLine.Visible ? fdLine.Height : 0; }
        }

        // ---------- ticket and report ----------

        // The findings that touch these rows, for Copy for ticket and the HTML report. Null when there are none.
        List<Finding> FindingsForRows(int[] rows)
        {
            if (!FindingsOn || cmp != null || fdScan == null || fdScan.Store != st || !fdResult.Any) return null;
            List<Finding> l = fdResult.ForRows(rows);
            return l.Count == 0 ? null : l;
        }

        // For screenshots: the panel open, and the first problem chosen.
        void ShotFindings(bool rows)
        {
            fdOpen = true;
            SyncFindings();
            Finding pick = null;
            foreach (Finding f in fdResult.Items) if (f.Rule.Id == "msi-1603") pick = f;
            if (pick == null && fdResult.Items.Count > 0) pick = fdResult.Items[0];
            if (pick != null)
            {
                fdPanel.Reveal(pick.Rule.Id);
                SelectEntry(pick.FirstEntry);
                if (rows) FindingShowRows(pick);
            }
        }
    }
}
