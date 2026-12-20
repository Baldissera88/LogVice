namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // How a problem is told apart in the list and the selector: an icon colour and a word for screen readers.
    static class ProblemLook
    {
        public static Color Tint(Theme t, Problem p)
        {
            switch (p.Status)
            {
                case ProblemStatus.Good: return t.OkFg;
                case ProblemStatus.Note: return t.Text3;
                case ProblemStatus.Warning: case ProblemStatus.RestartNeeded: case ProblemStatus.Retrying: case ProblemStatus.Recovered: return t.WarnFg;
                default: return t.ErrFg;
            }
        }

        public static string Word(Problem p)
        {
            switch (p.Status)
            {
                case ProblemStatus.Failed: return "failed";
                case ProblemStatus.NotDetected: return "installed, not detected";
                case ProblemStatus.StillThere: return "still there";
                case ProblemStatus.Retrying: return "will retry";
                case ProblemStatus.Recovered: return "recovered";
                case ProblemStatus.RestartNeeded: return "restart needed";
                case ProblemStatus.Warning: return "warning";
                case ProblemStatus.Good: return "fine";
                default: return "note";
            }
        }

        // The mark in front of a row: an error, a warning, a note or a check.
        public static void Icon(Graphics g, Theme t, Problem p, RectangleF box)
        {
            Color c = Tint(t, p);
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float s = Math.Min(box.Width, box.Height);
            RectangleF r = new RectangleF(box.X + (box.Width - s) / 2f, box.Y + (box.Height - s) / 2f, s, s);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, r);
            using (Pen pen = new Pen(t.OnSeverity, Math.Max(1.5f, s / 9f)))
            {
                pen.StartCap = pen.EndCap = System.Drawing.Drawing2D.LineCap.Round;
                float cx = r.X + s / 2f, cy = r.Y + s / 2f, u = s / 5f;
                switch (p.Status)
                {
                    case ProblemStatus.Good:
                        g.DrawLines(pen, new PointF[] { new PointF(cx - u * 1.1f, cy), new PointF(cx - u * 0.2f, cy + u * 0.9f), new PointF(cx + u * 1.3f, cy - u * 0.9f) });
                        break;
                    case ProblemStatus.Note:
                        g.DrawLine(pen, cx, cy - u * 0.2f, cx, cy + u * 1.1f);
                        g.DrawLine(pen, cx, cy - u * 1.1f, cx, cy - u * 1.0f);
                        break;
                    case ProblemStatus.Warning: case ProblemStatus.RestartNeeded: case ProblemStatus.Retrying: case ProblemStatus.Recovered:
                        g.DrawLine(pen, cx, cy - u * 1.2f, cx, cy + u * 0.3f);
                        g.DrawLine(pen, cx, cy + u * 1.0f, cx, cy + u * 1.05f);
                        break;
                    default:
                        g.DrawLine(pen, cx - u, cy - u, cx + u, cy + u);
                        g.DrawLine(pen, cx - u, cy + u, cx + u, cy - u);
                        break;
                }
            }
        }
    }

    // The list of problems at the left: two lines for each, the title and what it is about. Up and Down move, Enter shows
    // the lines of the problem.
    public sealed class ProblemList : FlatControl
    {
        List<Problem> items = new List<Problem>();
        int selected = -1, hotRow = -1, scroll;
        string header = "PROBLEMS";
        public event Action<Problem> Selected;
        public event Action<Problem> Activated;

        public ProblemList()
        {
            TabStop = true;
            AccessibleName = "Problems";
            AccessibleRole = AccessibleRole.List;
            SetStyle(ControlStyles.Selectable, true);
        }

        public List<Problem> Items
        {
            get { return items; }
        }

        public Problem Current
        {
            get { return selected >= 0 && selected < items.Count ? items[selected] : null; }
        }

        int RowH
        {
            get { return Dpi.S(54); }
        }

        int HeadH
        {
            get { return Dpi.S(28); }
        }

        // Puts a new list in. The row with the same id stays selected; none selected stays none.
        public void SetItems(List<Problem> list, string keepId)
        {
            items = list ?? new List<Problem>();
            selected = -1;
            if (keepId != null)
                for (int i = 0; i < items.Count; i++) if (items[i].Id == keepId) { selected = i; break; }
            ClampScroll();
            AccessibilityNotifyClients(AccessibleEvents.Reorder, -1);
            Invalidate();
        }

        public void Select(string id, bool raise)
        {
            int at = -1;
            for (int i = 0; i < items.Count; i++) if (items[i].Id == id) { at = i; break; }
            Choose(at, raise);
        }

        void Choose(int at, bool raise)
        {
            if (at < 0 || at >= items.Count) return;
            bool changed = at != selected;
            selected = at;
            EnsureVisible(at);
            Invalidate();
            if (changed)
            {
                AccessibilityNotifyClients(AccessibleEvents.Focus, at + 1);
                AccessibilityNotifyClients(AccessibleEvents.SelectionAdd, at + 1);
            }
            if (raise && changed && Selected != null) Selected(items[at]);
        }

        int ViewH
        {
            get { return Math.Max(0, Height - HeadH); }
        }

        void ClampScroll()
        {
            int max = Math.Max(0, items.Count * RowH - ViewH);
            scroll = Math.Max(0, Math.Min(max, scroll));
        }

        void EnsureVisible(int at)
        {
            int top = at * RowH, bottom = top + RowH;
            if (top < scroll) scroll = top;
            else if (bottom > scroll + ViewH) scroll = bottom - ViewH;
            ClampScroll();
        }

        int RowAt(Point p)
        {
            if (p.Y < HeadH) return -1;
            int i = (p.Y - HeadH + scroll) / RowH;
            return i >= 0 && i < items.Count ? i : -1;
        }

        public static string SpokenName(int index, int count, Problem p)
        {
            string code = p.HasCode && p.CodeText.Length > 0 ? ", " + p.CodeText : "";
            return "Problem " + (index + 1).ToString(CultureInfo.InvariantCulture) + " of " + count.ToString(CultureInfo.InvariantCulture) + ", " + p.Title + ", " + ProblemLook.Word(p) + code;
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.ItemRole = AccessibleRole.ListItem;
            a.Count = delegate { return items.Count; };
            a.ItemName = delegate (int i) { return i >= 0 && i < items.Count ? SpokenName(i, items.Count, items[i]) : ""; };
            a.ItemBounds = delegate (int i) { return new Rectangle(0, HeadH + i * RowH - scroll, Width, RowH); };
            a.ItemSelected = delegate (int i) { return i == selected; };
            a.Pick = delegate (int i) { Choose(i, true); };
            a.FocusedItem = delegate { return selected; };
            return a;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int r = RowAt(e.Location);
            if (r != hotRow) { hotRow = r; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotRow = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int r = RowAt(e.Location);
            if (r >= 0) Choose(r, true);
            base.OnMouseDown(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            int r = RowAt(e.Location);
            if (r >= 0 && Activated != null) Activated(items[r]);
            base.OnMouseDoubleClick(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            scroll -= Math.Sign(e.Delta) * RowH;
            ClampScroll();
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData & Keys.KeyCode)
            {
                case Keys.Up: case Keys.Down: case Keys.Home: case Keys.End: case Keys.PageUp: case Keys.PageDown: return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int n = items.Count;
            if (n == 0) { base.OnKeyDown(e); return; }
            int page = Math.Max(1, ViewH / RowH - 1);
            switch (e.KeyCode)
            {
                case Keys.Down: Choose(Math.Min(n - 1, Math.Max(0, selected + 1)), true); e.Handled = true; break;
                case Keys.Up: Choose(Math.Max(0, selected - 1), true); e.Handled = true; break;
                case Keys.Home: Choose(0, true); e.Handled = true; break;
                case Keys.End: Choose(n - 1, true); e.Handled = true; break;
                case Keys.PageDown: Choose(Math.Min(n - 1, Math.Max(0, selected) + page), true); e.Handled = true; break;
                case Keys.PageUp: Choose(Math.Max(0, selected - page), true); e.Handled = true; break;
                case Keys.Enter: if (Current != null && Activated != null) Activated(Current); e.Handled = true; break;
            }
            base.OnKeyDown(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ClampScroll();
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Draw.Text(g, header, Fonts.SmallSemibold, new Rectangle(Dpi.S(12), 0, Width - Dpi.S(24), HeadH), T.Text3, Draw.Line);
            g.SetClip(new Rectangle(0, HeadH, Width, Math.Max(0, Height - HeadH)));
            int pad = Dpi.S(8);
            for (int i = 0; i < items.Count; i++)
            {
                int y = HeadH + i * RowH - scroll;
                if (y + RowH < HeadH || y > Height) continue;
                Problem p = items[i];
                Rectangle row = new Rectangle(pad, y + Dpi.S(1), Width - pad * 2, RowH - Dpi.S(2));
                bool sel = i == selected;
                if (sel)
                {
                    Draw.Fill(g, row, Dpi.F(6), T.AccentSoft);
                    Draw.Fill(g, new RectangleF(row.X, row.Y + Dpi.S(8), Dpi.S(3), row.Height - Dpi.S(16)), Dpi.F(1.5f), T.Accent);
                }
                else if (i == hotRow) Draw.Fill(g, row, Dpi.F(6), Theme.Over(Surface, T.Hover));
                int ic = Dpi.S(16);
                ProblemLook.Icon(g, T, p, new RectangleF(row.X + Dpi.S(12), row.Y + Dpi.S(11), ic, ic));
                int tx = row.X + Dpi.S(12) + ic + Dpi.S(10), tw = Math.Max(0, row.Right - tx - Dpi.S(8));
                Draw.Text(g, p.Title, sel ? Fonts.UiSemibold : Fonts.Ui, new Rectangle(tx, row.Y + Dpi.S(6), tw, Fonts.Ui.Height + Dpi.S(4)), T.Text, Draw.Line);
                Draw.Text(g, p.Sub, Fonts.Small, new Rectangle(tx, row.Y + Dpi.S(8) + Fonts.Ui.Height + Dpi.S(3), tw, Fonts.Small.Height + Dpi.S(4)), T.Text3, Draw.Line);
                if (sel && Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(row.X + 0.5f, row.Y + 0.5f, row.Width - 1f, row.Height - 1f), Dpi.F(6), T.Accent, 1.5f);
            }
            g.ResetClip();
            if (items.Count == 0) Draw.Text(g, "Nothing to list.", Fonts.Small, new Rectangle(Dpi.S(12), HeadH, Width - Dpi.S(24), Dpi.S(24)), T.Text3, Draw.Line);
        }
    }

    // The narrow window's way to pick a problem: "Problem 1 of 5: (x) Contoso Timesheet 4.2 . 1603  [<] [>]  [All problems v]".
    public sealed class ProblemSelector : FlatControl
    {
        Problem current;
        int index, count;
        Rectangle rPrev, rNext, rAll;
        int hotAt = -1;
        public event Action<int> Step;
        public event Action<Point> ListRequested;

        public ProblemSelector()
        {
            TabStop = true;
            Height = Dpi.S(40);
            AccessibleName = "Problem selector";
            AccessibleRole = AccessibleRole.Grouping;
        }

        public void Set(Problem p, int at, int total)
        {
            current = p;
            index = at;
            count = total;
            AccessibleName = p == null ? "Problems" : ProblemList.SpokenName(at, total, p);
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        void Place()
        {
            int s = Dpi.S(28), pad = Dpi.S(12);
            int allW = Math.Min(Dpi.S(130), Math.Max(Dpi.S(90), Width / 4));
            rAll = new Rectangle(Width - pad - allW, (Height - s) / 2, allW, s);
            rNext = new Rectangle(rAll.X - Dpi.S(6) - s, rAll.Y, s, s);
            rPrev = new Rectangle(rNext.X - Dpi.S(2) - s, rAll.Y, s, s);
        }

        int HitAt(Point p)
        {
            Place();
            if (rPrev.Contains(p)) return 0;
            if (rNext.Contains(p)) return 1;
            if (rAll.Contains(p)) return 2;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h != hotAt) { hotAt = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotAt = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = HitAt(e.Location);
            if (h == 0 && Step != null) Step(-1);
            else if (h == 1 && Step != null) Step(1);
            else if (h == 2 && ListRequested != null) ListRequested(new Point(rAll.Right, rAll.Bottom));
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Left || k == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Up) { if (Step != null) Step(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Down) { if (Step != null) Step(1); e.Handled = true; }
            else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && ListRequested != null) { Place(); ListRequested(new Point(rAll.Right, rAll.Bottom)); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Place();
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            int x = Dpi.S(14);
            if (current != null)
            {
                string lead = "Problem " + (index + 1).ToString(CultureInfo.InvariantCulture) + " of " + count.ToString(CultureInfo.InvariantCulture) + ":";
                int lw = Draw.Measure(lead, Fonts.Small).Width + Dpi.S(6);
                Draw.Text(g, lead, Fonts.Small, new Rectangle(x, 0, lw, Height), T.Text3, Draw.Line);
                x += lw;
                int ic = Dpi.S(16);
                ProblemLook.Icon(g, T, current, new RectangleF(x, (Height - ic) / 2f, ic, ic));
                x += ic + Dpi.S(8);
                string t = current.Title + (current.Sub.Length > 0 ? "  \u00B7  " + current.Sub : "");
                Draw.Text(g, t, Fonts.UiSemibold, new Rectangle(x, 0, Math.Max(0, rPrev.X - x - Dpi.S(8)), Height), T.Text, Draw.Line);
            }
            Button(g, rPrev, Glyph.Back, hotAt == 0, count > 1);
            Button(g, rNext, Glyph.Forward, hotAt == 1, count > 1);
            Draw.Fill(g, rAll, Dpi.F(5), hotAt == 2 ? Theme.Over(T.Card, T.Hover) : T.Card);
            Draw.Stroke(g, rAll, Dpi.F(5), T.Divider, 1f);
            Draw.Text(g, "All problems", Fonts.Small, new Rectangle(rAll.X + Dpi.S(8), rAll.Y, rAll.Width - Dpi.S(26), rAll.Height), T.Text, Draw.Line);
            int cs = Dpi.S(10);
            Draw.Icon(g, Glyph.Chevron, new RectangleF(rAll.Right - Dpi.S(8) - cs, rAll.Y + (rAll.Height - cs) / 2f, cs, cs), T.Text3);
            if (Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 2f), Dpi.F(5), T.Accent, 1.5f);
        }

        void Button(Graphics g, Rectangle r, Glyph glyph, bool hover, bool enabled)
        {
            if (hover && enabled) Draw.Fill(g, r, Dpi.F(5), Theme.Over(Surface, T.Hover));
            int s = Dpi.S(14);
            Draw.Icon(g, glyph, new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), enabled ? T.Text2 : T.Divider);
        }
    }
}
