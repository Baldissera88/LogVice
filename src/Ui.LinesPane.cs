namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // The tabs over the lines: This problem, Errors, All, with their counts. At the right, the thin timeline and the menu
    // of the lines pane.
    public sealed class LinesTabs : FlatControl
    {
        string[] labels = new string[0];
        int[] tabIds = new int[0];
        int selected;
        readonly List<Rectangle> hits = new List<Rectangle>();
        Rectangle rTimeline, rMenu;
        int hotAt = -2;
        bool timelineOn;
        public event Action<int> TabPicked;
        public event EventHandler TimelineToggled;
        public event Action<Point> MenuRequested;

        public LinesTabs()
        {
            Height = Dpi.S(38);
            TabStop = true;
            AccessibleName = "Lines";
            AccessibleRole = AccessibleRole.PageTabList;
            SetStyle(ControlStyles.Selectable, true);
        }

        // ids: the tab number (0 This problem, 1 Errors, 2 All) of every label.
        public void SetTabs(string[] texts, int[] ids, int selectedTab)
        {
            labels = texts;
            tabIds = ids;
            selected = Math.Max(0, Array.IndexOf(ids, selectedTab));
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
            Invalidate();
        }

        public int SelectedTab
        {
            get { return selected >= 0 && selected < tabIds.Length ? tabIds[selected] : 2; }
        }

        public int Count
        {
            get { return labels.Length; }
        }

        public string LabelOf(int tab)
        {
            int i = Array.IndexOf(tabIds, tab);
            return i >= 0 ? labels[i] : "";
        }

        public bool TimelineOn
        {
            get { return timelineOn; }
            set { if (timelineOn == value) return; timelineOn = value; Invalidate(); }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.PageTabList);
            a.ItemRole = AccessibleRole.PageTab;
            a.Count = delegate { return labels.Length; };
            a.ItemName = delegate (int i) { return i >= 0 && i < labels.Length ? labels[i] : ""; };
            a.ItemBounds = delegate (int i) { return i >= 0 && i < hits.Count ? hits[i] : Rectangle.Empty; };
            a.ItemSelected = delegate (int i) { return i == selected; };
            a.Pick = delegate (int i) { if (i >= 0 && i < tabIds.Length && TabPicked != null) TabPicked(tabIds[i]); };
            return a;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            hits.Clear();
            int x = Dpi.S(4), pad = Dpi.S(18);
            for (int i = 0; i < labels.Length; i++)
            {
                Font f = i == selected ? Fonts.UiSemibold : Fonts.Ui;
                int w = Draw.Measure(labels[i], f).Width + pad;
                Rectangle r = new Rectangle(x, 0, w, Height);
                hits.Add(r);
                if (i == hotAt && i != selected) Draw.Fill(g, new RectangleF(r.X, Dpi.S(4), r.Width, Height - Dpi.S(10)), Dpi.F(5), Theme.Over(Surface, T.Hover));
                Draw.Text(g, labels[i], f, new Rectangle(r.X, 0, r.Width, Height - Dpi.S(4)), i == selected ? T.Text : T.Text2, Draw.Line | TextFormatFlags.HorizontalCenter);
                if (i == selected) Draw.Fill(g, new RectangleF(r.X + Dpi.S(8), Height - Dpi.S(5), r.Width - Dpi.S(16), Dpi.S(3)), Dpi.F(1.5f), T.Accent);
                x += w + Dpi.S(2);
            }
            int s = Dpi.S(28);
            rMenu = new Rectangle(Width - Dpi.S(6) - s, (Height - s) / 2 - Dpi.S(2), s, s);
            rTimeline = new Rectangle(rMenu.X - Dpi.S(2) - s, rMenu.Y, s, s);
            ToolIcon(g, rTimeline, hotAt == -3, timelineOn);
            Lines(g, rTimeline, true);
            ToolIcon(g, rMenu, hotAt == -4, false);
            Lines(g, rMenu, false);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            if (Focused && ShowFocusCues && selected >= 0 && selected < hits.Count)
                Draw.Stroke(g, new RectangleF(hits[selected].X + 1.5f, Dpi.S(4) + 0.5f, hits[selected].Width - 3f, Height - Dpi.S(10)), Dpi.F(5), T.Accent, 1.5f);
        }

        void ToolIcon(Graphics g, Rectangle r, bool isHot, bool on)
        {
            if (on) { Draw.Fill(g, r, Dpi.F(5), T.AccentSoft); Draw.Stroke(g, r, Dpi.F(5), T.Accent, 1f); }
            else if (isHot) Draw.Fill(g, r, Dpi.F(5), Theme.Over(Surface, T.Hover));
        }

        // The wavy line of the timeline, and the three bars of the menu.
        void Lines(Graphics g, Rectangle r, bool wave)
        {
            Color c = wave && timelineOn ? T.Accent : T.Text2;
            using (Pen pen = new Pen(c, Math.Max(1.5f, Dpi.F(1.6f))))
            {
                pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                float x0 = r.X + r.Width * 0.27f, x1 = r.Right - r.Width * 0.27f, cy = r.Y + r.Height / 2f;
                if (wave)
                {
                    float w = x1 - x0, u = r.Height * 0.18f;
                    g.DrawCurve(pen, new PointF[] { new PointF(x0, cy), new PointF(x0 + w * 0.25f, cy - u), new PointF(x0 + w * 0.5f, cy + u), new PointF(x0 + w * 0.75f, cy - u), new PointF(x1, cy) });
                }
                else
                {
                    float d = r.Height * 0.2f;
                    g.DrawLine(pen, x0, cy - d, x1, cy - d);
                    g.DrawLine(pen, x0, cy, x1, cy);
                    g.DrawLine(pen, x0, cy + d, x1, cy + d);
                }
            }
        }

        int HitAt(Point p)
        {
            if (rTimeline.Contains(p)) return -3;
            if (rMenu.Contains(p)) return -4;
            for (int i = 0; i < hits.Count; i++) if (hits[i].Contains(p)) return i;
            return -2;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != hotAt) { hotAt = h; Cursor = h != -2 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotAt = -2;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h == -3) { if (TimelineToggled != null) TimelineToggled(this, EventArgs.Empty); }
            else if (h == -4) { if (MenuRequested != null) MenuRequested(new Point(rMenu.Right, rMenu.Bottom)); }
            else if (h >= 0 && h < tabIds.Length && TabPicked != null) TabPicked(tabIds[h]);
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = tabIds.Length;
            if (n > 0 && e.KeyCode == Keys.Left && selected > 0 && TabPicked != null) { TabPicked(tabIds[selected - 1]); e.Handled = true; }
            else if (n > 0 && e.KeyCode == Keys.Right && selected < n - 1 && TabPicked != null) { TabPicked(tabIds[selected + 1]); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The filters that are on, one chip each with a cross, and "Clear all" when there are two or more. Only there while a
    // filter is on.
    public sealed class ChipStrip : FlatControl
    {
        List<FilterChip> chips = new List<FilterChip>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        Rectangle rClear;
        int hotAt = -2, focus = -1;
        public ToolTip Tips;
        public event Action<FilterChip> ChipRemoved;
        public event EventHandler ClearAll;

        public ChipStrip()
        {
            Height = Dpi.S(34);
            TabStop = true;
            AccessibleName = "Filters that are on";
            AccessibleRole = AccessibleRole.List;
            SetStyle(ControlStyles.Selectable, true);
        }

        public List<FilterChip> Chips
        {
            get { return chips; }
        }

        public void SetChips(List<FilterChip> list)
        {
            chips = list ?? new List<FilterChip>();
            if (focus >= chips.Count) focus = chips.Count - 1;
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
            Invalidate();
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.ItemRole = AccessibleRole.ListItem;
            a.Count = delegate { return chips.Count; };
            a.ItemName = delegate (int i) { return i >= 0 && i < chips.Count ? chips[i].Text + ". Press Delete to take this filter away" : ""; };
            a.ItemBounds = delegate (int i) { return i >= 0 && i < rects.Count ? rects[i] : Rectangle.Empty; };
            a.Pick = delegate (int i) { if (i >= 0 && i < chips.Count && ChipRemoved != null) ChipRemoved(chips[i]); };
            return a;
        }

        void Measure()
        {
            rects.Clear();
            int x = Dpi.S(4), h = Dpi.S(24), y = (Height - h) / 2;
            int clearW = chips.Count > 1 ? Draw.Measure("Clear all", Fonts.Small).Width + Dpi.S(20) : 0;
            int limit = Width - Dpi.S(8) - (clearW > 0 ? clearW + Dpi.S(8) : 0);
            foreach (FilterChip c in chips)
            {
                int w = Draw.Measure(c.Text, Fonts.Small).Width + Dpi.S(36);
                if (x + w > limit && rects.Count > 0) { rects.Add(Rectangle.Empty); continue; }
                rects.Add(new Rectangle(x, y, Math.Min(w, Math.Max(Dpi.S(80), limit - x)), h));
                x += w + Dpi.S(6);
            }
            rClear = clearW > 0 ? new Rectangle(Math.Min(x + Dpi.S(2), Width - clearW - Dpi.S(4)), y, clearW, h) : Rectangle.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Measure();
            for (int i = 0; i < chips.Count && i < rects.Count; i++)
            {
                Rectangle r = rects[i];
                if (r.IsEmpty) continue;
                bool isHot = i == hotAt;
                Draw.Fill(g, r, r.Height / 2f, isHot ? Theme.Mix(T.AccentSoft, T.Accent, 0.15f) : T.AccentSoft);
                Draw.Stroke(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), r.Height / 2f, i == focus && Focused && ShowFocusCues ? T.Accent : Theme.Mix(T.AccentSoft, T.Accent, 0.5f), i == focus && Focused ? 1.5f : 1f);
                Draw.Text(g, chips[i].Text, Fonts.Small, new Rectangle(r.X + Dpi.S(12), r.Y, Math.Max(0, r.Width - Dpi.S(34)), r.Height), T.Text, Draw.Line);
                int cs = Dpi.S(9);
                Draw.Icon(g, Glyph.Close, new RectangleF(r.Right - Dpi.S(10) - cs, r.Y + (r.Height - cs) / 2f, cs, cs), T.Text2);
            }
            if (!rClear.IsEmpty)
            {
                if (hotAt == -3) Draw.Fill(g, rClear, rClear.Height / 2f, Theme.Over(Surface, T.Hover));
                Draw.Text(g, "Clear all", Fonts.Small, rClear, T.Accent, Draw.Line | TextFormatFlags.HorizontalCenter);
            }
        }

        int HitAt(Point p)
        {
            Measure();
            if (!rClear.IsEmpty && rClear.Contains(p)) return -3;
            for (int i = 0; i < rects.Count; i++) if (!rects[i].IsEmpty && rects[i].Contains(p)) return i;
            return -2;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != hotAt)
            {
                hotAt = h;
                Cursor = h != -2 ? Cursors.Hand : Cursors.Default;
                if (Tips != null) Tips.SetToolTip(this, h >= 0 && h < chips.Count ? chips[h].Tip : h == -3 ? "Take every filter away" : "");
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotAt = -2;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h == -3) { if (ClearAll != null) ClearAll(this, EventArgs.Empty); }
            else if (h >= 0 && h < chips.Count && ChipRemoved != null) ChipRemoved(chips[h]);
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (chips.Count > 0)
            {
                if (e.KeyCode == Keys.Right) { focus = Math.Min(chips.Count - 1, focus + 1); Invalidate(); e.Handled = true; }
                else if (e.KeyCode == Keys.Left) { focus = Math.Max(0, focus - 1); Invalidate(); e.Handled = true; }
                else if ((e.KeyCode == Keys.Delete || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Back) && focus >= 0 && focus < chips.Count && ChipRemoved != null)
                {
                    ChipRemoved(chips[focus]);
                    e.Handled = true;
                }
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { if (focus < 0 && chips.Count > 0) focus = 0; Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The right side of the window: the tabs, the chips, the thin timeline, the compare bar, then the lines and what a line says.
    public sealed class LinesPane : Panel
    {
        public readonly LinesTabs Tabs = new LinesTabs();
        public readonly ChipStrip Chips = new ChipStrip();

        public LinesPane()
        {
            DoubleBuffered = true;
            Tabs.Dock = DockStyle.Top;
            Chips.Dock = DockStyle.Top;
            Chips.Visible = false;
        }

        // Fills the pane from the bottom up: what is added last is docked first, at the top.
        public void Compose(Control fill, Control compareBar, Control timeline)
        {
            fill.Dock = DockStyle.Fill;
            compareBar.Dock = DockStyle.Top;
            timeline.Dock = DockStyle.Top;
            Controls.Add(fill);
            Controls.Add(compareBar);
            Controls.Add(timeline);
            Controls.Add(Chips);
            Controls.Add(Tabs);
        }
    }
}
