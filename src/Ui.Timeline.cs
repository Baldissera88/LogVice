namespace LogVice
{
    using System;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.Windows.Forms;

    // The thin strip under the counts: errors and warnings over the time of the rows shown. Click a bar to jump to its
    // first error, drag over bars to limit the list to that time.
    public sealed class ErrorTimeline : FluentControl
    {
        // One bucket for every this many pixels.
        public const int Pitch = 4;

        Store store;
        int[] view;
        int count;
        // What the buckets were made for.
        Store dataStore;
        int[] dataView;
        int dataCount, dataBuckets;
        bool dataLong;
        TimelineData data = new TimelineData();
        long min, max;
        int timed;
        long selected = Store.NoTime;
        int hoverBucket = -1, dragFrom = -1, dragTo = -1;
        bool dragging;
        int downX;
        string tipText = "";
        public Action<string> SetTip;

        public event Action<int> Jump;
        public event Action<long, long> RangeChosen;

        public ErrorTimeline()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Height = Dpi.S(28);
            Cursor = Cursors.Hand;
        }

        public bool HasTimes
        {
            get { return timed > 0; }
        }

        public TimelineData Data
        {
            get { return data; }
        }

        // The rows shown now. Cheap when nothing changed: the buckets are made again only for other rows or another width.
        public void Bind(Store s, int[] v, int n, long selectedTime)
        {
            bool same = s == store && v == view && n == count;
            store = s;
            view = v;
            count = n;
            if (selectedTime != selected) { selected = selectedTime; Invalidate(); }
            if (same && data != null && dataStore == s) return;
            if (dragging) CancelDrag();
            timed = TimelineData.Span(s, v, n, out min, out max);
            dataStore = null;
            Invalidate();
        }

        // A screenshot: draws a drag over the part of the strip from a to b (0 to 1) without a mouse.
        public void ShowDragForShot(double a, double b)
        {
            Ensure();
            if (!data.HasTimes) return;
            dragging = true;
            dragFrom = (int)Math.Round(a * (data.Buckets - 1));
            dragTo = (int)Math.Round(b * (data.Buckets - 1));
            Invalidate();
        }

        // The buckets for a part of the strip from a to b (0 to 1): the first and last moment, for a screenshot.
        public bool RangeForShot(double a, double b, out long from, out long to)
        {
            Ensure();
            from = to = 0;
            if (!data.HasTimes) return false;
            from = data.BucketStart((int)Math.Round(a * (data.Buckets - 1)));
            to = data.BucketEnd((int)Math.Round(b * (data.Buckets - 1)));
            return true;
        }

        public bool Dragging
        {
            get { return dragging; }
        }

        public void CancelDrag()
        {
            if (!dragging) return;
            dragging = false;
            dragFrom = dragTo = -1;
            Capture = false;
            Invalidate();
        }

        int Pad
        {
            get { return Dpi.S(12); }
        }

        Rectangle CardRect
        {
            get { return new Rectangle(Pad, Dpi.S(1), Math.Max(0, Width - Pad * 2), Math.Max(0, Height - Dpi.S(3))); }
        }

        // The bars: between the two time labels.
        Rectangle BarsRect(bool longSpan)
        {
            Rectangle c = CardRect;
            int inner = Dpi.S(10), gap = Dpi.S(8);
            int lw = Draw.Measure(longSpan ? "0000-00-00 00:00:00" : "00:00:00", Fonts.Small).Width;
            int x0 = c.X + inner + lw + gap, x1 = c.Right - inner - lw - gap;
            return new Rectangle(x0, c.Y + Dpi.S(3), Math.Max(0, x1 - x0), Math.Max(0, c.Height - Dpi.S(6)));
        }

        // Makes the buckets for the width the strip has now.
        void Ensure()
        {
            if (timed == 0 || store == null) return;
            bool longSpan = new DateTime(max).Date != new DateTime(min).Date;
            Rectangle bars = BarsRect(longSpan);
            int buckets = Math.Max(1, bars.Width / Dpi.S(Pitch));
            if (dataStore == store && dataView == view && dataCount == count && dataBuckets == buckets && dataLong == longSpan) return;
            data = TimelineData.Compute(store, view, count, buckets, min, max, timed);
            dataStore = store;
            dataView = view;
            dataCount = count;
            dataBuckets = buckets;
            dataLong = longSpan;
            hoverBucket = -1;
        }

        int BucketAtX(int x)
        {
            Rectangle bars = BarsRect(data.Long);
            if (data.Buckets == 0 || bars.Width <= 0) return -1;
            int b = (x - bars.X) * data.Buckets / bars.Width;
            return b < 0 ? 0 : b >= data.Buckets ? data.Buckets - 1 : b;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            dataStore = null;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Rectangle c = CardRect;
            if (c.Width <= 0) return;
            Draw.Fill(g, c, Dpi.F(6), theme.Card);
            Draw.Stroke(g, c, Dpi.F(6), theme.Divider, 1f);
            Ensure();
            if (!data.HasTimes) return;
            Rectangle bars = BarsRect(data.Long);
            int inner = Dpi.S(10);
            int lh = Fonts.Small.Height;
            Draw.Text(g, data.Label(data.Start), Fonts.Small, new Rectangle(c.X + inner, c.Y, bars.X - c.X - inner, c.Height), theme.Text3, Draw.Line);
            Draw.Text(g, data.Label(data.End), Fonts.Small, new Rectangle(bars.Right + Dpi.S(8), c.Y, c.Right - inner - bars.Right - Dpi.S(8), c.Height), theme.Text3, Draw.Line | TextFormatFlags.Right);
            if (bars.Width <= 0) return;
            float step = bars.Width / (float)data.Buckets;
            float bw = Math.Max(1f, step - Dpi.F(1));
            // The range being dragged and the bucket under the pointer.
            if (dragging && dragFrom >= 0)
            {
                int lo = Math.Min(dragFrom, dragTo), hi = Math.Max(dragFrom, dragTo);
                RectangleF r = new RectangleF(bars.X + lo * step - 1, c.Y + Dpi.F(2), (hi - lo + 1) * step + 1, c.Height - Dpi.F(4));
                Draw.Fill(g, r, Dpi.F(3), theme.AccentSoft);
                Draw.Stroke(g, r, Dpi.F(3), theme.Accent, 1f);
            }
            else if (hoverBucket >= 0 && hoverBucket < data.Buckets)
            {
                Draw.Fill(g, new RectangleF(bars.X + hoverBucket * step - 1, c.Y + Dpi.F(2), step + 1, c.Height - Dpi.F(4)), Dpi.F(3), theme.Hover);
            }
            int baseY = bars.Bottom;
            using (Pen p = new Pen(Color.FromArgb(120, theme.Divider)))
                g.DrawLine(p, bars.X, baseY, bars.Right, baseY);
            int peak = Math.Max(1, data.Peak);
            int maxH = Math.Max(Dpi.S(4), bars.Height - Dpi.S(1));
            using (SolidBrush eb = new SolidBrush(theme.ErrFg))
            using (SolidBrush wb = new SolidBrush(theme.WarnFg))
            {
                for (int b = 0; b < data.Buckets; b++)
                {
                    int ne = data.Errors[b], nw = data.Warnings[b];
                    if (ne + nw == 0) continue;
                    float x = bars.X + b * step;
                    int total = (int)Math.Max(Dpi.S(2), Math.Round((double)(ne + nw) * maxH / peak));
                    int eh = ne == 0 ? 0 : Math.Max(Dpi.S(2), (int)Math.Round((double)total * ne / (ne + nw)));
                    int wh = nw == 0 ? 0 : Math.Max(Dpi.S(2), total - eh);
                    if (eh > 0) g.FillRectangle(eb, x, baseY - eh, bw, eh);
                    if (wh > 0) g.FillRectangle(wb, x, baseY - eh - wh, bw, wh);
                }
            }
            if (selected != Store.NoTime && selected >= data.Start && selected <= data.End)
            {
                float sx = bars.X + (selected - data.Start) * (float)bars.Width / Math.Max(1, data.End - data.Start);
                using (Pen p = new Pen(theme.Accent, Math.Max(1f, Dpi.F(1.5f))))
                    g.DrawLine(p, sx, c.Y + Dpi.F(2), sx, c.Bottom - Dpi.F(2));
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!data.HasTimes) return;
            int b = BucketAtX(e.X);
            Rectangle bars = BarsRect(data.Long);
            bool inside = e.X >= bars.X - Dpi.S(4) && e.X <= bars.Right + Dpi.S(4);
            if (!inside && !dragging) b = -1;
            if (dragging)
            {
                if (b >= 0 && b != dragTo)
                {
                    dragTo = b;
                    SetTipText(data.DescribeRange(Math.Min(dragFrom, dragTo), Math.Max(dragFrom, dragTo)));
                    Invalidate();
                }
                return;
            }
            if (b != hoverBucket)
            {
                hoverBucket = b;
                SetTipText(b >= 0 ? data.Describe(b) : "");
                Invalidate();
            }
        }

        void SetTipText(string text)
        {
            if (text == tipText) return;
            tipText = text;
            if (SetTip != null) SetTip(text);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hoverBucket != -1) { hoverBucket = -1; Invalidate(); }
            SetTipText("");
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !data.HasTimes) return;
            int b = BucketAtX(e.X);
            if (b < 0) return;
            dragging = true;
            dragFrom = dragTo = b;
            downX = e.X;
            Capture = true;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            int from = dragFrom, to = dragTo;
            bool moved = Math.Abs(e.X - downX) >= Dpi.S(3) && from != to;
            dragging = false;
            dragFrom = dragTo = -1;
            Capture = false;
            Invalidate();
            if (e.Button != MouseButtons.Left) return;
            if (moved)
            {
                int lo = Math.Min(from, to), hi = Math.Max(from, to);
                if (RangeChosen != null) RangeChosen(data.BucketStart(lo), data.BucketEnd(hi));
            }
            else
            {
                int pos = data.JumpPos(from);
                if (pos >= 0 && Jump != null) Jump(pos);
            }
        }
    }
}
