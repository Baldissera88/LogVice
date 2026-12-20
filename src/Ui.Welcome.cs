namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // A large choice on the start page: a glyph, a title and one or two plain sentences.
    public sealed class WelcomeCard : FlatControl
    {
        public Glyph Glyph;
        public string Title, Desc;
        // The key that does the same, such as Ctrl+O. Drawn small under the text.
        public string Hint = "";

        public WelcomeCard(Glyph glyph, string title, string desc)
        {
            Glyph = glyph;
            Title = title;
            Desc = desc;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        int TextX
        {
            get { return Dpi.S(64); }
        }

        public int Measure(int width)
        {
            int tw = Math.Max(Dpi.S(80), width - TextX - Dpi.S(20));
            int hint = Hint.Length > 0 ? Fonts.Small.Height + Dpi.S(8) : 0;
            return Math.Max(Dpi.S(96), Dpi.S(20) + Fonts.UiSemibold.Height + Dpi.S(6) + Draw.WrapHeight(Desc, Fonts.Ui, tw) + hint + Dpi.S(20));
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            IScrollHost sp = Parent as IScrollHost;
            if (sp != null) sp.ScrollBy(e.Delta);
            base.OnMouseWheel(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            RectangleF r = new RectangleF(0, 0, Width, Height);
            Draw.Fill(g, r, Dpi.F(8), down ? Theme.Over(T.Card, T.Pressed) : hover ? Theme.Mix(T.Card, T.Accent, T.IsDark ? 0.08f : 0.05f) : T.Card);
            Draw.Stroke(g, r, Dpi.F(8), hover || (Focused && ShowFocusCues) ? T.Accent : T.Divider, 1f);
            int s = Dpi.S(26);
            Draw.Icon(g, Glyph, new RectangleF(Dpi.S(20), Dpi.S(20), s, s), T.Accent);
            int x = TextX, tw = Math.Max(0, Width - x - Dpi.S(20));
            int y = Dpi.S(20);
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(x, y, tw, Fonts.UiSemibold.Height + 2), T.Text, Draw.Line);
            y += Fonts.UiSemibold.Height + Dpi.S(6);
            int hint = Hint.Length > 0 ? Fonts.Small.Height + Dpi.S(8) : 0;
            Draw.Text(g, Desc, Fonts.Ui, new Rectangle(x, y, tw, Math.Max(0, Height - y - hint)), T.Text2, Draw.Wrap);
            if (hint > 0) Draw.Text(g, Hint, Fonts.Small, new Rectangle(x, Height - Dpi.S(14) - Fonts.Small.Height, tw, Fonts.Small.Height + 2), T.Text3, Draw.Line);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The heading of the start page: the LogVice mark, a title and a line under it.
    public sealed class WelcomeHead : FlatControl
    {
        public string Title, Desc;

        public WelcomeHead(string title, string desc)
        {
            Title = title;
            Desc = desc;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        int TextX
        {
            get { return Dpi.S(76); }
        }

        // Where the title ends, in the coordinates of the head: the version chip goes right after it.
        public int TitleRight
        {
            get { return TextX + TextRenderer.MeasureText(Title, Fonts.Title, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width; }
        }

        public int Measure(int width)
        {
            return Math.Max(Dpi.S(64), Fonts.Title.Height + Dpi.S(6) + Draw.WrapHeight(Desc, Fonts.Ui, Math.Max(Dpi.S(80), width - TextX)) + Dpi.S(4));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Draw.AppMark(g, new RectangleF(0, 0, Dpi.S(60), Dpi.S(60)), T);
            int x = TextX, tw = Math.Max(0, Width - x);
            Draw.Text(g, Title, Fonts.Title, new Rectangle(x, 0, tw, Fonts.Title.Height + 2), T.Text, Draw.Line);
            int y = Fonts.Title.Height + Dpi.S(6);
            Draw.Text(g, Desc, Fonts.Ui, new Rectangle(x, y, tw, Math.Max(0, Height - y)), T.Text2, Draw.Wrap);
        }
    }

    // One recent entry on the start page: click to open, the pin at the right, a menu on right click.
    public sealed class RecentRow : FluentControl
    {
        public readonly RecentEntry Entry;
        readonly string name, detail;
        bool exists;
        bool pinHot;
        // The place of the logs after the name. A narrow page shows the name only.
        public bool ShowWhere = true;
        public event EventHandler PinClicked, MenuRequested;

        public RecentRow(RecentEntry entry)
        {
            Entry = entry;
            name = entry.Label;
            detail = entry.Detail;
            exists = Found();
            Height = Dpi.S(38);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        bool Found()
        {
            foreach (string p in Entry.Paths) if (RecentCheck.Missing(p)) return false;
            return true;
        }

        // Shows the entry as not found once the background check says so.
        public void UpdateFound()
        {
            bool f = Found();
            if (f != exists) { exists = f; Invalidate(); }
        }

        Rectangle PinRect()
        {
            int s = Dpi.S(28);
            return new Rectangle(Width - Dpi.S(8) - s, (Height - s) / 2, s, s);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            IScrollHost sp = Parent as IScrollHost;
            if (sp != null) sp.ScrollBy(e.Delta);
            base.OnMouseWheel(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = PinRect().Contains(e.Location);
            if (h != pinHot) { pinHot = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            pinHot = false;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button == MouseButtons.Right && MenuRequested != null) MenuRequested(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e)
        {
            Point p = PointToClient(MousePosition);
            if (MouseButtons == MouseButtons.None && PinRect().Contains(p) && hot)
            {
                if (PinClicked != null) PinClicked(this, EventArgs.Empty);
                return;
            }
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color surface = Surface;
            g.Clear(surface);
            RectangleF r = new RectangleF(0, 0, Width, Height);
            if (hot || pressed) Draw.Fill(g, r, Dpi.F(5), Theme.Over(surface, pressed ? theme.Pressed : theme.Hover));
            int s = Dpi.S(16);
            Draw.Icon(g, EventLogs.IsChannel(Entry.Paths[0]) ? Glyph.Events : Entry.Paths.Length == 1 && Session.IsSessionFile(Entry.Paths[0]) ? Glyph.Session : Glyph.Recent, new RectangleF(Dpi.S(12), (Height - s) / 2f, s, s), theme.Text3);
            int x = Dpi.S(12) + s + Dpi.S(12);
            int right = Width - Dpi.S(44);
            int nw = Math.Min(Draw.Measure(name, Fonts.Ui).Width + 2, Math.Max(0, (right - x) * 2 / 3));
            Draw.Text(g, name, Fonts.Ui, new Rectangle(x, 0, nw, Height), exists ? theme.Text : theme.Text3, Draw.Line);
            x += nw + Dpi.S(12);
            if (ShowWhere || !exists) Draw.Text(g, exists ? detail : "Not found \u00b7 " + detail, Fonts.Small, new Rectangle(x, 0, Math.Max(0, right - x), Height), theme.Text3, Draw.Line | TextFormatFlags.PathEllipsis);
            if (Entry.Pinned || hot)
            {
                Rectangle pr = PinRect();
                if (pinHot) Draw.Fill(g, pr, Dpi.F(5), Theme.Over(surface, theme.Hover));
                int ps = Dpi.S(14);
                Draw.Icon(g, Glyph.Pin, new RectangleF(pr.X + (pr.Width - ps) / 2f, pr.Y + (pr.Height - ps) / 2f, ps, ps), Entry.Pinned ? theme.Accent : theme.Text3);
            }
            if (Focused && ShowFocusCues) Draw.Stroke(g, r, Dpi.F(5), theme.Accent, Dpi.F(1.5f));
        }
    }
}
