namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Text;
    using System.Windows.Forms;

    // One paragraph of the explanation under a line.
    public sealed class ExplainPara
    {
        // "h" first sentence, "p" text, "l" label, "b" bullet.
        public string Kind, Text;

        public ExplainPara(string kind, string text)
        {
            Kind = kind;
            Text = text;
        }
    }

    // What the explanation under a line says: the problem the line belongs to first, then what LogVice knows about the line.
    public static class ExplainText
    {
        public static List<ExplainPara> Build(Explanation x, Problem tie, int entry)
        {
            List<ExplainPara> l = new List<ExplainPara>();
            if (tie != null && tie.Kind != "good")
            {
                string what = tie.Title.Length > 0 ? tie.Title : tie.Sentence;
                if (tie.Cause != null && tie.Cause.Entry == entry && tie.Cause.Text.Length > 0)
                    l.Add(new ExplainPara("h", tie.Cause.Certain ? "This line is the cause of " + what + ": " + tie.Cause.Text : "This line shows where it failed: " + tie.Cause.Text));
                else if (tie.KeyEntry == entry)
                    l.Add(new ExplainPara("h", "This line is the outcome of " + what + "."));
                else if (tie.Evidence.Contains(entry))
                    l.Add(new ExplainPara("h", "This line is part of " + what + "."));
            }
            if (x == null) return l;
            if (x.Belongs.Length > 0) l.Add(new ExplainPara("p", x.Belongs));
            else if (x.Origin.Length > 0) l.Add(new ExplainPara("p", x.Origin));
            // The heading already says the cause of the problem.
            string said = tie != null && tie.Cause != null && tie.Cause.Entry == entry ? tie.Cause.Text : "";
            foreach (string m in x.Means) if (m != said) l.Add(new ExplainPara("p", m));
            if (x.Codes.Count > 0)
            {
                l.Add(new ExplainPara("l", x.Codes.Count == 1 ? "Code" : "Codes"));
                foreach (string c in x.Codes) l.Add(new ExplainPara("b", c));
            }
            if (x.Names.Count > 0)
            {
                l.Add(new ExplainPara("l", "Names"));
                foreach (string c in x.Names) l.Add(new ExplainPara("b", c));
            }
            if (x.Next.Length > 0) l.Add(new ExplainPara("p", x.Next));
            if (x.Check.Count > 0)
            {
                l.Add(new ExplainPara("l", "What to check"));
                foreach (string c in x.Check) l.Add(new ExplainPara("b", c));
            }
            return l;
        }

        public static string Plain(List<ExplainPara> paras)
        {
            StringBuilder sb = new StringBuilder();
            foreach (ExplainPara p in paras)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append(p.Kind == "b" ? "- " : "").Append(p.Text);
            }
            return sb.ToString();
        }
    }

    // The explanation of the selected line, under it. Folded to three lines when it would push the lines below eight rows.
    public sealed class ExplainBlock : FlatControl
    {
        List<ExplainPara> paras = new List<ExplainPara>();
        bool folded = true, forceOpen;
        Rectangle rMore;
        int hotMore;
        public event EventHandler FoldChanged;

        public ExplainBlock()
        {
            TabStop = true;
            AccessibleName = "Explanation of the selected line";
            AccessibleRole = AccessibleRole.StaticText;
            SetStyle(ControlStyles.Selectable, true);
            Visible = false;
        }

        public List<ExplainPara> Paras
        {
            get { return paras; }
        }

        public void SetParas(List<ExplainPara> list)
        {
            paras = list ?? new List<ExplainPara>();
            AccessibleDefaultActionDescription = "Show more";
            Invalidate();
        }

        // The person opened it (Ctrl+E or More): it stays open until they close it.
        public bool ForceOpen
        {
            get { return forceOpen; }
            set { forceOpen = value; Invalidate(); }
        }

        // Drawn as three lines.
        public bool Folded
        {
            get { return folded && !forceOpen; }
            set { if (folded == value) return; folded = value; Invalidate(); }
        }

        int W
        {
            get { return Math.Max(Dpi.S(100), Width - Dpi.S(28)); }
        }

        Font FontOf(ExplainPara p)
        {
            return p.Kind == "l" ? Fonts.SmallSemibold : p.Kind == "h" ? Fonts.UiSemibold : Fonts.Ui;
        }

        int ParaH(ExplainPara p, int width)
        {
            int w = p.Kind == "b" ? width - Dpi.S(14) : width;
            return Draw.WrapHeight(p.Text, FontOf(p), Math.Max(Dpi.S(40), w)) + (p.Kind == "l" ? Dpi.S(1) : Dpi.S(2));
        }

        public int FullHeight(int width)
        {
            int w = Math.Max(Dpi.S(100), width - Dpi.S(28));
            int h = Dpi.S(8);
            foreach (ExplainPara p in paras) h += ParaH(p, w) + (p.Kind == "l" ? 0 : Dpi.S(2));
            return h + Dpi.S(8);
        }

        // Three lines of text and the line with More.
        public int FoldedHeight(int width)
        {
            int w = Math.Max(Dpi.S(100), width - Dpi.S(28));
            int h = Dpi.S(8), budget = 3;
            foreach (ParaLines pl in LinesOf(w))
            {
                if (budget <= 0) break;
                int take = Math.Min(budget, pl.Lines);
                h += pl.Lines <= budget ? pl.Height + (pl.Kind == "l" ? 0 : Dpi.S(2)) : take * pl.LineHeight;
                budget -= take;
            }
            return Math.Min(FullHeight(width), h + Dpi.S(8) + Fonts.Small.Height + Dpi.S(6));
        }

        struct ParaLines
        {
            public int Lines, Height, LineHeight;
            public string Kind;
        }

        List<ParaLines> LinesOf(int w)
        {
            List<ParaLines> l = new List<ParaLines>();
            foreach (ExplainPara p in paras)
            {
                ParaLines pl = new ParaLines();
                pl.Kind = p.Kind;
                pl.Height = ParaH(p, w);
                pl.LineHeight = FontOf(p).Height;
                pl.Lines = Math.Max(1, (pl.Height - (p.Kind == "l" ? Dpi.S(1) : Dpi.S(2)) + pl.LineHeight / 2) / Math.Max(1, pl.LineHeight));
                l.Add(pl);
            }
            return l;
        }

        // Whether it needs folding at this width: more than three lines.
        public bool Foldable(int width)
        {
            return FullHeight(width) > FoldedHeight(width) + Dpi.S(2);
        }

        public int Wanted(int width)
        {
            return Folded && Foldable(width) ? FoldedHeight(width) : FullHeight(width) + (Foldable(width) && !Folded ? Fonts.Small.Height + Dpi.S(6) : 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Draw.Fill(g, new RectangleF(Dpi.S(8), Dpi.S(2), Width - Dpi.S(16), Height - Dpi.S(4)), Dpi.F(6), T.CardAlt);
            if (Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(Dpi.S(8) + 0.5f, Dpi.S(2) + 0.5f, Width - Dpi.S(16) - 1f, Height - Dpi.S(4) - 1f), Dpi.F(6), T.Accent, 1.5f);
            rMore = Rectangle.Empty;
            bool fold = Folded && Foldable(Width);
            int x = Dpi.S(14), y = Dpi.S(8), w = W;
            int limit = fold ? Height - Dpi.S(8) - Fonts.Small.Height - Dpi.S(6) : Height - Dpi.S(6);
            g.SetClip(new Rectangle(0, 0, Width, fold ? limit : Height));
            foreach (ExplainPara p in paras)
            {
                if (y > limit) break;
                int h = ParaH(p, w);
                Font f = FontOf(p);
                Color c = p.Kind == "l" ? T.Text3 : p.Kind == "h" ? T.Text : T.Text2;
                if (p.Kind == "b")
                {
                    Draw.Text(g, "\u2022", f, new Rectangle(x, y, Dpi.S(12), h), c, Draw.Line);
                    Draw.Text(g, p.Text, f, new Rectangle(x + Dpi.S(14), y, w - Dpi.S(14), h), T.Text, Draw.Wrap);
                }
                else Draw.Text(g, p.Text, f, new Rectangle(x, y, w, h), c, Draw.Wrap);
                y += h + (p.Kind == "l" ? 0 : Dpi.S(2));
            }
            g.ResetClip();
            if (Foldable(Width))
            {
                string t = Folded ? "More" : "Less";
                int tw = Draw.Measure(t, Fonts.Small).Width + Dpi.S(12);
                rMore = new Rectangle(Width - Dpi.S(20) - tw, Height - Dpi.S(6) - Fonts.Small.Height - Dpi.S(2), tw, Fonts.Small.Height + Dpi.S(2));
                if (fold) Draw.Fill(g, new RectangleF(Dpi.S(9), rMore.Y - Dpi.S(3), Width - Dpi.S(18), rMore.Height + Dpi.S(6)), Dpi.F(4), T.CardAlt);
                Draw.Text(g, t, Fonts.Small, rMore, hotMore > 0 ? T.AccentHover : T.Accent, Draw.Line | TextFormatFlags.HorizontalCenter);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = rMore.Contains(e.Location) ? 1 : 0;
            if (h != hotMore) { hotMore = h; Cursor = h > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (rMore.Contains(e.Location)) Toggle();
            else Focus();
            base.OnMouseClick(e);
        }

        public void Toggle()
        {
            forceOpen = Folded;
            folded = !forceOpen;
            if (FoldChanged != null) FoldChanged(this, EventArgs.Empty);
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && Foldable(Width)) { Toggle(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.StaticText);
            a.ValueText = delegate { return ExplainText.Plain(paras); };
            return a;
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The meta line: the kind of row, then line, time, component, thread and log file, in one line.
    public sealed class MetaLine : FlatControl
    {
        readonly SeverityBadge badge = new SeverityBadge();
        string text = "";

        public MetaLine()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Height = Dpi.S(34);
            AccessibleRole = AccessibleRole.StaticText;
            badge.Visible = false;
            Controls.Add(badge);
        }

        public void Set(int severity, string line)
        {
            bool has = severity > 0;
            badge.Visible = has;
            if (has) badge.Set(severity);
            text = line ?? "";
            AccessibleName = (has ? badge.Text + ". " : "") + text;
            Place();
            Invalidate();
        }

        void Place()
        {
            badge.Location = new Point(Dpi.S(14), (Height - badge.Height) / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            badge.ApplyTheme(t);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            int x = badge.Visible ? badge.Right + Dpi.S(12) : Dpi.S(14);
            Draw.Text(g, text, Fonts.Small, new Rectangle(x, 0, Math.Max(0, Width - x - Dpi.S(12)), Height), T.Text2, Draw.Line);
        }
    }

    // What is under the list of lines: the note, the meta line, the line itself, the explanation and the actions.
    public sealed class LineDetail : Panel, IThemed
    {
        public readonly NoteCard Note = new NoteCard();
        public readonly MetaLine Meta = new MetaLine();
        public readonly Panel Body = new Panel();
        public readonly RichTextBox Msg = new RichTextBox();
        public readonly ExplainBlock Explain = new ExplainBlock();
        public readonly FlowLayoutPanel Actions = new FlowLayoutPanel();
        Theme theme = Theme.Light();

        public LineDetail()
        {
            DoubleBuffered = true;
            Tag = "card";
            Padding = new Padding(Dpi.S(4), Dpi.S(0), Dpi.S(4), Dpi.S(4));
            Body.Dock = DockStyle.Fill;
            Body.Tag = "card";
            Msg.ReadOnly = true;
            Msg.BorderStyle = BorderStyle.None;
            Msg.ScrollBars = RichTextBoxScrollBars.Vertical;
            Msg.WordWrap = true;
            Msg.DetectUrls = false;
            Msg.Dock = DockStyle.Fill;
            Msg.Font = Fonts.Detail;
            Msg.MaxLength = int.MaxValue;
            Msg.HideSelection = false;
            Msg.ShortcutsEnabled = true;
            Msg.AccessibleName = "The selected line";
            Body.Padding = new Padding(Dpi.S(10), Dpi.S(0), Dpi.S(6), Dpi.S(2));
            Body.Controls.Add(Msg);
            Explain.Dock = DockStyle.Bottom;
            Actions.Dock = DockStyle.Bottom;
            Actions.AutoSize = true;
            Actions.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Actions.WrapContents = true;
            Actions.Tag = "card";
            Actions.Padding = new Padding(Dpi.S(8), Dpi.S(2), Dpi.S(4), Dpi.S(2));
            Meta.Dock = DockStyle.Top;
            Note.Dock = DockStyle.Top;
            Controls.Add(Body);
            Controls.Add(Explain);
            Controls.Add(Actions);
            Controls.Add(Meta);
            Controls.Add(Note);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Card;
            Body.BackColor = t.Card;
            Actions.BackColor = t.Card;
            Msg.BackColor = t.Card;
            Meta.ApplyTheme(t);
            Explain.ApplyTheme(t);
            Note.ApplyTheme(t);
            Invalidate(true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            Rectangle r = new Rectangle(0, Dpi.S(2), Width - 1, Height - Dpi.S(3));
            Draw.Fill(g, r, Dpi.F(8), theme.Card);
            Draw.Stroke(g, new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f), Dpi.F(8), theme.Divider, 1f);
        }
    }

    // The window's side of the line detail.
    public sealed partial class MainForm
    {
        LineDetail detail;
        FluentButton aCopy, aTicket, aThread, aComp, aLook, aMore;
        int detailEntry = -1;
        bool detailLow;

        FluentButton ActionButton(string text, string tip, EventHandler click)
        {
            FluentButton b = Btn(ButtonKind.Standard, Glyph.None, text, tip, click);
            b.Height = Dpi.S(28);
            b.Width = b.GetPreferredSize(Size.Empty).Width;
            b.Margin = new Padding(Dpi.S(2), Dpi.S(2), Dpi.S(4), Dpi.S(2));
            return b;
        }

        void BuildDetail()
        {
            detail = new LineDetail();
            tMsg = detail.Msg;
            body = detail.Body;
            noteCard = detail.Note;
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
            noteCard.EditRequested += delegate { AddNote(); };
            noteCard.RemoveRequested += delegate { RemoveNote(); };
            detail.Body.Resize += delegate { if (noteCard.Visible) noteCard.Height = noteCard.Measure(detail.Width); };
            aCopy = ActionButton("Copy", "Copy the selected rows (Ctrl+C)", delegate { CopySelection(false); });
            aTicket = ActionButton("Copy for ticket", "Copy the selected rows, with the rows around a single one and the error codes in them, as plain text for a ticket (Ctrl+Shift+C)", delegate { CopyTicket(); });
            aComp = ActionButton("Only this component", "Show only rows from this component", delegate { OnlyComp(); });
            aThread = ActionButton("Only this thread", "Show only rows from this thread", delegate { OnlyThread(); });
            aLook = ActionButton("Look up", "Explain the error code in this line (Ctrl+L)", delegate { LookUpFromLine(); });
            aMore = ActionButton("\u2026", "More: hide earlier or later rows, bookmark, add a note, copy the message text, add a highlight rule", delegate { ShowLineMenu(); });
            aMore.Width = Dpi.S(40);
            foreach (FluentButton b in new FluentButton[] { aCopy, aTicket, aComp, aThread, aLook, aMore }) detail.Actions.Controls.Add(b);
            detail.Explain.FoldChanged += delegate { FitDetail(); };
        }

        // The first error code in the selected line, or null.
        string CodeOfLine()
        {
            int p = CurPos();
            if (p < 0) return null;
            List<uint> found = Codes.Find(cmp != null ? cmp.Detail(view[p]) : st.Msg[view[p]]);
            return found.Count > 0 ? Codes.Describe(found[0]).Title : null;
        }

        void LookUpFromLine()
        {
            string code = CodeOfLine();
            ShowLookup(code);
        }

        // The "..." of the actions row: what the old row of buttons had besides Copy, and the row menu's marks.
        void ShowLineMenu()
        {
            int p = CurPos();
            if (p < 0) return;
            int i = view[p];
            ContextMenuStrip m = Menus.New(theme);
            bool hasTime = st.Time[i] != Store.NoTime && cmp == null;
            Menus.Add(m, "Hide rows before this one", delegate { HideBefore(true); }).Enabled = hasTime;
            Menus.Add(m, "Hide rows after this one", delegate { HideBefore(false); }).Enabled = hasTime;
            bool markable = CanMarkRow(i);
            bool marked = markable && bm.Has(st.Src[i], st.Line[i]);
            Menus.Add(m, marked ? "Remove bookmark" : "Bookmark", "Ctrl+F2", delegate { ToggleBookmark(); }).Enabled = markable;
            Menus.Add(m, markable && bm.NoteOf(st.Src[i], st.Line[i]) != null ? "Edit note\u2026" : "Add note\u2026", "Ctrl+Shift+M", delegate { AddNote(); }).Enabled = markable;
            Menus.Add(m, "Copy message text", delegate { CopySelection(true); });
            Menus.Add(m, "Add highlight rule\u2026", delegate { AddHighlightFromRow(); });
            m.Show(aMore, new Point(0, aMore.Height + Dpi.S(2)));
        }

        // The meta line: "Line 1,204 . 09:46:11 . AppEnforce . thread 5096 . AppEnforce.log".
        string MetaText(int i, int p)
        {
            List<string> parts = new List<string>();
            int ln = st.Line[i];
            string fmt = st.Sources[st.Src[i]].Format;
            if (ln > 0) parts.Add((fmt == "etl" ? "Event " : fmt == "evt" ? "Record " : "Line ") + ln.ToString("N0", CultureInfo.CurrentCulture));
            long t = st.Time[i];
            if (t != Store.NoTime) parts.Add(Fmt.Time(t).Substring(11));
            int c = st.Comp[i];
            if (c >= 0) parts.Add(st.CompNames[c]);
            int th = st.Thread[i];
            if (th >= 0) parts.Add("thread " + th.ToString(CultureInfo.InvariantCulture));
            int cf = st.CFile[i];
            if (cf >= 0) parts.Add(st.CFNames[cf]);
            if (cmp != null) parts.Add(CompareResult.SideName(cmp.Side[i]) + (cmp.Side[i] == LogCompare.OnlyB ? " \u00B7 " + cmp.NameB : cmp.Side[i] == LogCompare.OnlyA ? " \u00B7 " + cmp.NameA : ""));
            else if (st.Sources.Count > 1) parts.Add(st.Sources[st.Src[i]].Name);
            return string.Join("  \u00B7  ", parts.ToArray());
        }

        // Delta, highlight and time zone are in the tooltip of the meta line.
        string MetaTip(int i, int p)
        {
            List<string> parts = new List<string>();
            long t = st.Time[i];
            short bias = st.Bias[i];
            if (t != Store.NoTime && bias != Store.NoBias) parts.Add("Time " + Fmt.Time(t) + " (" + Fmt.Utc(bias) + ")");
            int pv = p > 0 ? view[p - 1] : -1;
            if (cmp == null && pv >= 0 && t != Store.NoTime && st.Time[pv] != Store.NoTime) parts.Add(Fmt.Delta(t - st.Time[pv]) + " since the previous row");
            HighlightRule hr = grid.MarkAt(i);
            if (hr != null) parts.Add("Highlight: " + hr.Name);
            int th = st.Thread[i];
            if (th >= 0) parts.Add(string.Format(CultureInfo.InvariantCulture, "Thread {0} (0x{0:X4})", th));
            return string.Join("\r\n", parts.ToArray());
        }

        void ShowDetails()
        {
            if (detail == null) return;
            int p = CurPos();
            bool has = p >= 0;
            foreach (FluentButton b in new FluentButton[] { aCopy, aTicket, aComp, aThread, aLook, aMore }) b.Enabled = has;
            if (!has)
            {
                detailEntry = -1;
                detail.Meta.Set(0, "");
                detail.Actions.Visible = false;
                explainHas = false;
                detail.Explain.Visible = false;
                links = new List<Codes.Span>();
                tMsg.Text = loading ? "" : DetailHelp();
                tMsg.ForeColor = theme.Text3;
                ShowIdNames(null);
                ShowNoteCard(-1);
                FitDetail();
                return;
            }
            detail.Actions.Visible = true;
            int i = view[p];
            if (i != detailEntry) detail.Explain.ForceOpen = false;
            detailEntry = i;
            byte sv = st.Sev[i];
            detail.Meta.Set(sv, MetaText(i, p));
            tips.SetToolTip(detail.Meta, MetaTip(i, p));
            int th = st.Thread[i], c = st.Comp[i];
            aThread.Enabled = th >= 0;
            aComp.Enabled = c >= 0;
            aCopy.Text = grid.SelHi > grid.SelLo ? string.Format("Copy {0:N0} rows", grid.SelHi - grid.SelLo + 1) : "Copy";
            aCopy.Width = aCopy.GetPreferredSize(Size.Empty).Width;
            string msg = cmp != null ? cmp.Detail(i) : st.Msg[i];
            string code = CodeOfLine();
            aLook.Visible = code != null;
            if (code != null) { aLook.Text = "Look up " + code; aLook.Width = aLook.GetPreferredSize(Size.Empty).Width; }
            ShowNoteCard(i);
            tMsg.ForeColor = theme.Text;
            tMsg.Text = msg.IndexOf('\n') >= 0 ? msg.Replace("\r\n", "\n").Replace("\n", "\r\n") : msg;
            MarkLinks();
            ShowIdNames(msg);
            ShowExplain(i);
            FitDetail();
        }

        // What the lines pane says while no row is selected.
        static string DetailHelp()
        {
            return "Select a line to see it in full, with what LogVice knows about it.\r\n\r\n" +
                "Ctrl+K  search            F3 / Shift+F3  next / previous match\r\n" +
                "F8      next error        Shift+F8       previous error\r\n" +
                "Alt+1 / 2 / 3  tabs       F6             next part of the window\r\n" +
                "Ctrl+E  explain the line  Ctrl+Shift+C   copy for ticket\r\n" +
                "Ctrl+B  browse logs       Alt+Home       start page";
        }

        void ShowExplain(int entry)
        {
            if (cmp != null || !LogsOpen)
            {
                explainHas = false;
                detail.Explain.Visible = false;
                return;
            }
            Explanation x = ExplainEntry(entry);
            Problem tie = selProblem;
            List<ExplainPara> paras = ExplainText.Build(x, tie, entry);
            detail.Explain.SetParas(paras);
            explainHas = paras.Count > 0;
            detail.Explain.Visible = explainHas;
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

        // Ctrl+E and "Explain this line" in the row menu: the explanation opens in full, and has the keyboard.
        void ExplainThisLine()
        {
            if (viewKind != ViewKind.Logs || !LogsOpen || cmp != null) { Note("Select a row of an open log, then explain it."); return; }
            if (CurPos() < 0) { Note("Select a row first, then press Ctrl+E to explain it."); return; }
            Telemetry.Count("explain_open");
            if (!explainHas) ShowDetails();
            detail.Explain.ForceOpen = true;
            FitDetail();
            if (explainHas) detail.Explain.Focus();
        }

        bool explainHas, splitUser, fitting;

        // The detail pane fits the window. The lines keep their rows (eight, fewer in a low window). What does not fit goes in
        // this order: the explanation unfolds no more, it shows three lines, it is left out (Ctrl+E opens it in full anyway).
        void FitDetail()
        {
            if (split == null || detail == null || grid == null || !split.IsHandleCreated || split.Panel2Collapsed) return;
            if (split.Parent != null) split.Parent.PerformLayout();
            bool low = ClientSize.Height < Dpi.S(780);
            if (low != detailLow)
            {
                detailLow = low;
                foreach (Control c in detail.Actions.Controls) { c.Height = Dpi.S(low ? 26 : 28); }
            }
            int w = Math.Max(Dpi.S(200), detail.Width);
            int total = split.Height, gap = split.SplitterWidth;
            ExplainBlock ex = detail.Explain;
            int rowsMin = total < Dpi.S(360) ? 3 : total < Dpi.S(480) ? 5 : 8;
            if (ex.ForceOpen && explainHas) rowsMin = 3;
            int listMin = grid.HeightFor(rowsMin);
            int room = Math.Max(Dpi.S(110), total - listMin - gap);
            int meta = detail.Meta.Height + (noteCard != null && noteCard.Visible ? noteCard.Height : 0);
            detail.Actions.PerformLayout();
            int act = detail.Actions.Visible ? detail.Actions.PreferredSize.Height : 0;
            int bodyMin = Math.Max(tMsg.Font.Height * 2 + Dpi.S(14), Dpi.S(64));
            int fixedH = detail.Padding.Vertical + meta + act;
            int exH = 0;
            if (explainHas)
            {
                int full = ex.FullHeight(w) + (ex.Foldable(w) ? Fonts.Small.Height + Dpi.S(6) : 0);
                int folded = ex.Foldable(w) ? ex.FoldedHeight(w) : full;
                if (ex.ForceOpen) { exH = full; ex.Folded = false; }
                else if (fixedH + bodyMin + full <= room) { exH = full; ex.Folded = false; }
                else if (fixedH + bodyMin + folded <= room) { exH = folded; ex.Folded = true; }
            }
            bool showEx = explainHas && exH > 0;
            if (ex.Visible != showEx) ex.Visible = showEx;
            if (showEx && ex.Height != exH) ex.Height = exH;
            int body = bodyMin;
            if (fixedH + exH + body > room) body = Math.Max(tMsg.Font.Height + Dpi.S(10), room - fixedH - exH);
            int need = fixedH + exH + body;
            int p2 = Math.Min(need, room);
            int p1 = Math.Max(Dpi.S(60), Math.Min(listMin, total - p2 - gap));
            try
            {
                split.Panel2MinSize = Math.Max(Dpi.S(60), Math.Min(p2, total - p1 - gap));
                if (split.Panel1MinSize != p1) split.Panel1MinSize = p1;
                int want = total - p2 - gap;
                bool stale = split.Panel2.Top + split.Panel2.Height > split.Height;
                // Smaller than it needs: grow it. Much bigger than it needs, and nobody moved the bar: give the room to the lines.
                bool roomy = !splitUser && split.Panel2.Height > p2 + Dpi.S(24);
                if ((split.Panel2.Height < p2 || stale || roomy) && want >= p1)
                {
                    fitting = true;
                    try
                    {
                        // A bar that does not move does not lay the panels out again: move it a pixel and back.
                        if (stale && split.SplitterDistance == want)
                        {
                            split.Panel1MinSize = Dpi.S(40);
                            split.SplitterDistance = want - 2;
                            split.SplitterDistance = want;
                            split.Panel1MinSize = p1;
                        }
                        else split.SplitterDistance = want;
                    }
                    finally { fitting = false; }
                }
            }
            catch (Exception) { }
            detail.PerformLayout();
            if (grid.Cur >= 0) grid.EnsureVisible(grid.Cur, 0);
            grid.Invalidate();
        }
    }
}
