namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Text;
    using System.Windows.Forms;

    // The answer above the lines: what failed, the most likely cause with the line that says so, what to check, and the
    // buttons. Its height is measured from its text, never more than the room it is given, and the middle scrolls then.
    public sealed class DiagnosisCard : FlatControl
    {
        public const int KindNone = 0, KindProblem = 1, KindHealthy = 2, KindUnknown = 3, KindBusy = 4, KindOff = 5;

        int kind = KindNone;
        Problem p;
        string sentence = "", meta = "";
        int others;
        List<string> items = new List<string>();
        bool folded, narrow, checksMore, linesShown;
        int maxHeight = int.MaxValue / 2;
        int scroll, bodyH, contentH, wantedH;
        string extraAction;
        readonly FlatButton bShow, bCopy, bLog, bExtra;
        Rectangle rFold, rCause, rMoreChecks, rLines;
        int hotLink = -1;
        public ToolTip Tips;

        public event EventHandler ShowLinesClicked, CopyClicked, FoldClicked, LogClicked, ExtraClicked, CauseClicked;
        // The height the card wants has changed.
        public event EventHandler WantedChanged;

        public DiagnosisCard()
        {
            TabStop = true;
            AccessibleName = "Diagnosis";
            AccessibleRole = AccessibleRole.Grouping;
            bShow = Make("Show the lines", true);
            bCopy = Make("Copy for ticket", false);
            bLog = Make("Open the MSI log", false);
            bExtra = Make("Look for the MSI log", false);
            bShow.Click += delegate { if (ShowLinesClicked != null) ShowLinesClicked(this, EventArgs.Empty); };
            bCopy.Click += delegate { if (CopyClicked != null) CopyClicked(this, EventArgs.Empty); };
            bLog.Click += delegate { if (LogClicked != null) LogClicked(this, EventArgs.Empty); };
            bExtra.Click += delegate { if (ExtraClicked != null) ExtraClicked(this, EventArgs.Empty); };
            Height = Collapsed;
        }

        FlatButton Make(string text, bool primary)
        {
            FlatButton b = new FlatButton(text, Glyph.None);
            b.Compact = true;
            b.Outline = !primary;
            b.Primary = primary;
            b.Height = Dpi.S(28);
            b.AutoWidth();
            b.TabStop = true;
            b.Visible = false;
            Controls.Add(b);
            return b;
        }

        // The height of the one-line card.
        public static int Collapsed
        {
            get { return Dpi.S(48); }
        }

        public int Kind
        {
            get { return kind; }
        }

        public Problem Shown
        {
            get { return p; }
        }

        public string Sentence
        {
            get { return sentence; }
        }

        public bool Folded
        {
            get { return folded; }
        }

        public bool CanFold
        {
            get { return kind == KindProblem || (kind == KindHealthy && items.Count > 0); }
        }

        public int WantedHeight
        {
            get { return wantedH; }
        }

        public bool Narrow
        {
            get { return narrow; }
            set { if (narrow == value) return; narrow = value; checksMore = false; Relayout(); }
        }

        public void SetFolded(bool f)
        {
            if (folded == f) return;
            folded = f;
            scroll = 0;
            Relayout();
        }

        public int MaxHeight
        {
            get { return maxHeight; }
            set { if (maxHeight == value) return; maxHeight = value; Relayout(); }
        }

        // ---------- what it shows ----------

        public void SetNone()
        {
            kind = KindNone;
            p = null;
            sentence = meta = "";
            Relayout();
        }

        // "Reading..." and "Working out what happened...": one line, so nothing jumps when the answer comes.
        public void SetBusy(string text)
        {
            kind = KindBusy;
            p = null;
            sentence = text;
            meta = "";
            Relayout();
        }

        public void SetUnknown(string text)
        {
            kind = KindUnknown;
            p = null;
            sentence = text;
            meta = "";
            Relayout();
        }

        // The diagnosis is off, or there is nothing to say: no card. A text shows as one muted line.
        public void SetOff(string text)
        {
            kind = KindOff;
            p = null;
            sentence = text ?? "";
            meta = "";
            Relayout();
        }

        public void SetHealthy(string text, List<string> installed)
        {
            kind = KindHealthy;
            p = null;
            sentence = text;
            meta = "";
            items = installed ?? new List<string>();
            Relayout();
        }

        // others: how many other problems there are, said after the sentence of the first one.
        public void SetProblem(Problem problem, int otherProblems, string extra)
        {
            bool same = p != null && problem != null && p.Id == problem.Id;
            kind = KindProblem;
            p = problem;
            sentence = problem.Sentence.Length > 0 ? problem.Sentence : problem.Title;
            meta = problem.Meta;
            others = otherProblems;
            extraAction = extra;
            if (!same) { scroll = 0; checksMore = false; linesShown = false; }
            Relayout();
        }

        // ---------- layout ----------

        sealed class Run
        {
            public string Text;
            public Font Font;
            public Color Color;
            public Rectangle Rect;
            public TextFormatFlags Flags = Draw.Wrap;
        }

        readonly List<Run> runs = new List<Run>();
        int pad { get { return Dpi.S(16); } }
        int textX { get { return pad + Dpi.S(30); } }
        int labelW { get { return Dpi.S(124); } }

        Color KindColor()
        {
            if (kind == KindProblem && p != null) return ProblemLook.Tint(T, p);
            if (kind == KindHealthy) return T.OkFg;
            return T.Text3;
        }

        string HeadText()
        {
            if (kind == KindProblem && others > 0) return sentence + " " + others.ToString(CultureInfo.InvariantCulture) + (others == 1 ? " other problem." : " other problems.");
            return sentence;
        }

        bool TwoLineHead
        {
            get { return !folded && (kind == KindProblem || kind == KindHealthy); }
        }

        // For a picture: the last lines of the step are open.
        public void ShowLastLines()
        {
            linesShown = true;
            Relayout();
            scroll = Math.Max(0, contentH - bodyH);
            Invalidate();
        }

        public void Relayout()
        {
            runs.Clear();
            rFold = rCause = rMoreChecks = rLines = Rectangle.Empty;
            int w = Math.Max(Dpi.S(200), Width);
            int right = w - pad;
            bool full = (kind == KindProblem || kind == KindHealthy) && !folded;
            bool buttons = kind == KindProblem && !folded;
            // Header: icon and sentence.
            int x = textX;
            int headW = Math.Max(Dpi.S(80), right - x - (CanFold ? Dpi.S(34) : 0));
            Font hf = kind == KindProblem || kind == KindHealthy ? Fonts.Title : Fonts.Ui;
            string head = HeadText();
            int headH = full ? Draw.WrapHeight(head, hf, headW) + Dpi.S(2) : hf.Height + Dpi.S(2);
            int top = Dpi.S(12);
            Run hr = new Run();
            hr.Text = head;
            hr.Font = hf;
            hr.Color = kind == KindProblem || kind == KindHealthy ? T.Text : T.Text2;
            hr.Rect = new Rectangle(x, top, headW, headH);
            hr.Flags = full ? Draw.Wrap : Draw.Line;
            runs.Add(hr);
            if (kind == KindOff && sentence.Length > 0)
            {
                runs[0].Color = T.Text3;
                runs[0].Font = Fonts.Small;
                runs[0].Rect = new Rectangle(pad, Dpi.S(3), Math.Max(Dpi.S(80), right - pad), Fonts.Small.Height + Dpi.S(2));
                SetWanted(Fonts.Small.Height + Dpi.S(10));
                return;
            }
            if (kind == KindOff || kind == KindNone) { SetWanted(0); return; }
            int y = top + headH;
            int fixedTop = y;
            if (CanFold) rFold = new Rectangle(right - Dpi.S(28), top - Dpi.S(2), Dpi.S(28), Dpi.S(28));
            int footer = buttons ? Dpi.S(44) : 0;
            // The body: everything under the sentence until the buttons. It is the part that scrolls.
            List<Run> body = new List<Run>();
            int by = Dpi.S(4);
            if (full && kind == KindProblem && p != null)
            {
                if (meta.Length > 0)
                {
                    int mh = Draw.WrapHeight(meta, Fonts.Small, headW) + Dpi.S(2);
                    body.Add(Body(meta, Fonts.Small, T.Text2, new Rectangle(x, by, headW, mh), Draw.Wrap));
                    by += mh + Dpi.S(8);
                }
                int tx = x + labelW, tw = Math.Max(Dpi.S(80), right - tx);
                if (p.Cause != null && p.Cause.Text.Length > 0)
                {
                    body.Add(Body(p.Cause.Certain ? "Most likely cause" : "Where it failed", Fonts.SmallSemibold, T.Text3, new Rectangle(x, by + Dpi.S(2), labelW - Dpi.S(6), Fonts.Small.Height + Dpi.S(2)), Draw.Line));
                    int ch = Draw.WrapHeight(p.Cause.Text, Fonts.Ui, tw) + Dpi.S(2);
                    body.Add(Body(p.Cause.Text, Fonts.Ui, T.Text, new Rectangle(tx, by, tw, ch), Draw.Wrap));
                    by += ch;
                    string where = CauseWhere(p);
                    if (where.Length > 0)
                    {
                        int wh = Fonts.Small.Height + Dpi.S(4);
                        Run wr = Body(where + "  \u203A", Fonts.Small, T.Accent, new Rectangle(tx, by + Dpi.S(2), tw, wh), Draw.Line);
                        body.Add(wr);
                        rCause = wr.Rect;
                        by += wh + Dpi.S(2);
                    }
                    by += Dpi.S(8);
                }
                else if (p.Fallback.Length > 0)
                {
                    body.Add(Body("What LogVice knows", Fonts.SmallSemibold, T.Text3, new Rectangle(x, by + Dpi.S(2), labelW - Dpi.S(6), Fonts.Small.Height + Dpi.S(2)), Draw.Line));
                    int fh = Draw.WrapHeight(p.Fallback, Fonts.Ui, tw) + Dpi.S(2);
                    body.Add(Body(p.Fallback, Fonts.Ui, T.Text2, new Rectangle(tx, by, tw, fh), Draw.Wrap));
                    by += fh + Dpi.S(8);
                }
                // What the detection rule looks for, and a download error seen before that is not called the cause.
                foreach (string extra in new string[] { p.Rule, p.Also })
                {
                    if (string.IsNullOrEmpty(extra)) continue;
                    int eh = Draw.WrapHeight(extra, Fonts.Small, tw) + Dpi.S(2);
                    body.Add(Body(extra, Fonts.Small, T.Text2, new Rectangle(tx, by - Dpi.S(4), tw, eh), Draw.Wrap));
                    by += eh + Dpi.S(4);
                }
                if (p.Checks.Count > 0)
                {
                    body.Add(Body("What to check", Fonts.SmallSemibold, T.Text3, new Rectangle(x, by + Dpi.S(2), labelW - Dpi.S(6), Fonts.Small.Height + Dpi.S(2)), Draw.Line));
                    int shown = narrow && !checksMore ? 1 : p.Checks.Count;
                    for (int i = 0; i < shown; i++)
                    {
                        string t = (i + 1).ToString(CultureInfo.InvariantCulture) + ". " + p.Checks[i];
                        int h = Draw.WrapHeight(t, Fonts.Ui, tw) + Dpi.S(2);
                        body.Add(Body(t, Fonts.Ui, T.Text, new Rectangle(tx, by, tw, h), Draw.Wrap));
                        by += h;
                    }
                    if (shown < p.Checks.Count)
                    {
                        int left = p.Checks.Count - shown;
                        string more = "Show " + left.ToString(CultureInfo.InvariantCulture) + " more " + (left == 1 ? "step" : "steps") + "  \u203A";
                        Run mr = Body(more, Fonts.Small, T.Accent, new Rectangle(tx, by + Dpi.S(2), tw, Fonts.Small.Height + Dpi.S(4)), Draw.Line);
                        body.Add(mr);
                        rMoreChecks = mr.Rect;
                        by += mr.Rect.Height + Dpi.S(2);
                    }
                    by += Dpi.S(6);
                }
                if (p.Lines.Count > 0)
                {
                    Run lr = Body((linesShown ? "Hide the last lines of the step" : "Last lines of the step") + (linesShown ? "" : "  \u203A"), Fonts.Small, T.Accent, new Rectangle(tx, by, tw, Fonts.Small.Height + Dpi.S(6)), Draw.Line);
                    body.Add(lr);
                    rLines = lr.Rect;
                    by += lr.Rect.Height + Dpi.S(2);
                    if (linesShown)
                    {
                        foreach (string ln in p.Lines)
                        {
                            string t = ln.Length > 400 ? ln.Substring(0, 399) + "\u2026" : ln;
                            int h = Draw.WrapHeight(t, Fonts.MonoSmall, tw) + Dpi.S(1);
                            body.Add(Body(t, Fonts.MonoSmall, T.Text2, new Rectangle(tx, by, tw, h), Draw.Wrap));
                            by += h;
                        }
                        by += Dpi.S(4);
                    }
                }
            }
            else if (full && kind == KindHealthy)
            {
                foreach (string it in items)
                {
                    int h = Draw.WrapHeight(it, Fonts.Ui, headW) + Dpi.S(2);
                    body.Add(Body(it, Fonts.Ui, T.Text2, new Rectangle(x, by, headW, h), Draw.Wrap));
                    by += h;
                }
            }
            contentH = by;
            int wanted = fixedTop + contentH + footer + Dpi.S(10);
            if (!full) wanted = Math.Max(Collapsed, hf.Height + top * 2);
            int shownH = Math.Max(Collapsed, Math.Min(wanted, maxHeight));
            bodyH = Math.Max(0, shownH - fixedTop - footer - Dpi.S(10));
            int maxScroll = Math.Max(0, contentH - bodyH);
            scroll = Math.Max(0, Math.Min(maxScroll, scroll));
            foreach (Run r in body) { r.Rect.Offset(0, fixedTop); runs.Add(r); }
            if (rCause != Rectangle.Empty) rCause.Offset(0, fixedTop);
            if (rMoreChecks != Rectangle.Empty) rMoreChecks.Offset(0, fixedTop);
            if (rLines != Rectangle.Empty) rLines.Offset(0, fixedTop);
            bodyTop = fixedTop;
            // The buttons stay at the bottom.
            bool showLog = buttons && p != null && p.Log != null && p.Log.Path.Length > 0 && !p.Log.Open;
            bool showExtra = buttons && !string.IsNullOrEmpty(extraAction) && !showLog;
            bShow.Visible = bCopy.Visible = buttons;
            bLog.Visible = showLog;
            bExtra.Visible = showExtra;
            if (showLog)
            {
                string lt = LogButtonText(p);
                if (bLog.Text != lt) { bLog.Text = lt; bLog.AutoWidth(); }
            }
            if (showExtra && bExtra.Text != extraAction) { bExtra.Text = extraAction; bExtra.AutoWidth(); }
            if (buttons)
            {
                int by2 = shownH - footer + Dpi.S(4) - Dpi.S(4);
                int bx = x;
                bShow.Location = new Point(bx, by2);
                bx = bShow.Right + Dpi.S(8);
                bCopy.Location = new Point(bx, by2);
                bx = bCopy.Right + Dpi.S(12);
                if (showLog) { bLog.Location = new Point(bx, by2); }
                if (showExtra) { bExtra.Location = new Point(bx, by2); }
            }
            SetWanted(shownH);
            Invalidate();
        }

        int bodyTop;

        static string LogButtonText(Problem p)
        {
            string leaf = System.IO.Path.GetFileName(p.Log.Path);
            if (leaf.Equals("AgentExecutor.log", StringComparison.OrdinalIgnoreCase)) return "Open AgentExecutor.log";
            return "Open the MSI log";
        }

        // "ContosoTimesheet42_C91D.log, line 2,114" for the line that says why, or an empty text.
        public static string CauseWhere(Problem p)
        {
            if (p == null || p.Cause == null) return "";
            string leaf = p.Cause.LogPath != null && p.Cause.LogPath.Length > 0 ? System.IO.Path.GetFileName(p.Cause.LogPath) : "";
            if (p.Cause.LogLine > 0)
                return (leaf.Length > 0 ? leaf + ", " : "") + "line " + p.Cause.LogLine.ToString("N0", CultureInfo.CurrentCulture);
            if (p.Cause.Entry >= 0) return "Show the line that says so";
            return "";
        }

        Run Body(string text, Font f, Color c, Rectangle r, TextFormatFlags flags)
        {
            Run run = new Run();
            run.Text = text;
            run.Font = f;
            run.Color = c;
            run.Rect = r;
            run.Flags = flags;
            return run;
        }

        void SetWanted(int h)
        {
            h = Math.Min(h, maxHeight);
            bool changed = h != wantedH;
            wantedH = h;
            if (changed && WantedChanged != null) WantedChanged(this, EventArgs.Empty);
            if (!changed) Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 0) Relayout();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            bShow.ApplyTheme(t);
            bCopy.ApplyTheme(t);
            bLog.ApplyTheme(t);
            bExtra.ApplyTheme(t);
            Relayout();
        }

        // ---------- what it says to a screen reader ----------

        public string Spoken()
        {
            StringBuilder sb = new StringBuilder(sentence);
            if (kind == KindProblem && p != null)
            {
                if (meta.Length > 0) sb.Append(". ").Append(meta);
                if (p.Cause != null && p.Cause.Text.Length > 0) sb.Append(". ").Append(p.Cause.Certain ? "Most likely cause: " : "Where it failed: ").Append(p.Cause.Text);
                else if (p.Fallback.Length > 0) sb.Append(". ").Append(p.Fallback);
                if (p.Rule.Length > 0) sb.Append(". ").Append(p.Rule);
                if (p.Also.Length > 0) sb.Append(". ").Append(p.Also);
                for (int i = 0; i < p.Checks.Count; i++) sb.Append(". Check ").Append(i + 1).Append(": ").Append(p.Checks[i]);
            }
            return sb.ToString();
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.Grouping);
            a.ValueText = delegate { return Spoken(); };
            a.States = delegate { return folded ? AccessibleStates.Collapsed : AccessibleStates.Expanded; };
            return a;
        }

        // ---------- input ----------

        int LinkAt(Point pt)
        {
            if (rFold.Contains(pt) && CanFold) return 0;
            if (rCause.Contains(new Point(pt.X, pt.Y + scroll)) && rCause != Rectangle.Empty && pt.Y > bodyTop && pt.Y < bodyTop + bodyH) return 1;
            if (rMoreChecks != Rectangle.Empty && rMoreChecks.Contains(new Point(pt.X, pt.Y + scroll)) && pt.Y > bodyTop && pt.Y < bodyTop + bodyH) return 2;
            if (rLines != Rectangle.Empty && rLines.Contains(new Point(pt.X, pt.Y + scroll)) && pt.Y > bodyTop && pt.Y < bodyTop + bodyH) return 3;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = LinkAt(e.Location);
            if (h != hotLink) { hotLink = h; Cursor = h >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotLink = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            base.OnMouseDown(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int h = LinkAt(e.Location);
            if (h == 0) ToggleFold();
            else if (h == 1 && CauseClicked != null) CauseClicked(this, EventArgs.Empty);
            else if (h == 2) { checksMore = true; Relayout(); }
            else if (h == 3) { linesShown = !linesShown; Relayout(); }
            else if (e.Y < Collapsed && CanFold && kind != KindProblem) ToggleFold();
            base.OnMouseClick(e);
        }

        void ToggleFold()
        {
            if (FoldClicked != null) FoldClicked(this, EventArgs.Empty);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int max = Math.Max(0, contentH - bodyH);
            if (max == 0) { base.OnMouseWheel(e); return; }
            scroll = Math.Max(0, Math.Min(max, scroll - Math.Sign(e.Delta) * Dpi.S(40)));
            Invalidate();
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && kind == KindProblem) { if (ShowLinesClicked != null) ShowLinesClicked(this, EventArgs.Empty); e.Handled = true; }
            else if ((e.KeyCode == Keys.Space || e.KeyCode == Keys.Left || e.KeyCode == Keys.Right) && CanFold) { ToggleFold(); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { scroll = Math.Min(Math.Max(0, contentH - bodyH), scroll + Dpi.S(30)); Invalidate(); e.Handled = true; }
            else if (e.KeyCode == Keys.Up) { scroll = Math.Max(0, scroll - Dpi.S(30)); Invalidate(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            if (kind == KindNone) return;
            if (kind == KindOff)
            {
                if (runs.Count > 0 && sentence.Length > 0) Draw.Text(g, runs[0].Text, runs[0].Font, runs[0].Rect, runs[0].Color, runs[0].Flags);
                return;
            }
            Rectangle card = new Rectangle(Dpi.S(1), Dpi.S(1), Width - Dpi.S(2), Height - Dpi.S(2));
            Color tint = KindColor();
            Color fill = kind == KindProblem || kind == KindHealthy ? Theme.Mix(T.Card, tint, T.IsDark ? 0.09f : 0.05f) : T.Card;
            Draw.Fill(g, card, Dpi.F(8), fill);
            bool focus = Focused && ShowFocusCues;
            Draw.Stroke(g, new RectangleF(card.X + 0.5f, card.Y + 0.5f, card.Width - 1f, card.Height - 1f), Dpi.F(8), focus ? T.Accent : kind == KindProblem || kind == KindHealthy ? Theme.Mix(T.Divider, tint, 0.45f) : T.Divider, focus ? 1.5f : 1f);
            // The mark of the verdict.
            int ic = Dpi.S(22);
            RectangleF ib = new RectangleF(pad, Dpi.S(12) + (Fonts.Title.Height - ic) / 2f + Dpi.S(1), ic, ic);
            if (kind == KindProblem && p != null) ProblemLook.Icon(g, T, p, ib);
            else if (kind == KindHealthy)
            {
                Problem ok = new Problem();
                ok.Status = ProblemStatus.Good;
                ProblemLook.Icon(g, T, ok, ib);
            }
            else if (kind == KindUnknown || kind == KindBusy)
            {
                Problem n = new Problem();
                n.Status = ProblemStatus.Note;
                ProblemLook.Icon(g, T, n, new RectangleF(ib.X + Dpi.S(2), ib.Y + Dpi.S(2), ic - Dpi.S(4), ic - Dpi.S(4)));
            }
            Run head = runs.Count > 0 ? runs[0] : null;
            if (head != null) Draw.Text(g, head.Text, head.Font, head.Rect, head.Color, head.Flags);
            if (CanFold)
            {
                int cs = Dpi.S(12);
                if (hotLink == 0) Draw.Fill(g, rFold, Dpi.F(5), Theme.Over(fill, T.Hover));
                // Chevron: down when folded, up when open.
                Draw.Icon(g, folded ? Glyph.Down : Glyph.Up, new RectangleF(rFold.X + (rFold.Width - cs) / 2f, rFold.Y + (rFold.Height - cs) / 2f, cs, cs), T.Text2);
            }
            if (runs.Count > 1)
            {
                g.SetClip(new Rectangle(0, bodyTop, Width, Math.Max(0, bodyH)));
                for (int i = 1; i < runs.Count; i++)
                {
                    Run r = runs[i];
                    Rectangle rr = new Rectangle(r.Rect.X, r.Rect.Y - scroll, r.Rect.Width, r.Rect.Height);
                    Color c = r.Color;
                    Font f = r.Font;
                    Draw.Text(g, r.Text, f, rr, c, r.Flags);
                }
                g.ResetClip();
                int max = Math.Max(0, contentH - bodyH);
                if (max > 0)
                {
                    float th = Math.Max(Dpi.S(20), bodyH * (float)bodyH / contentH);
                    float ty = bodyTop + (bodyH - th) * scroll / max;
                    Draw.Fill(g, new RectangleF(Width - Dpi.S(8), ty, Dpi.S(3), th), Dpi.F(1.5f), T.Thumb);
                }
            }
        }
    }
}
