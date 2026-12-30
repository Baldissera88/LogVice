namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The look of a story: the colour of its verdict and of its facts.
    static class StoryLook
    {
        public static Color Tint(Theme t, StoryVerdict v)
        {
            return v == StoryVerdict.Problems ? t.ErrFg : v == StoryVerdict.Warnings ? t.WarnFg : v == StoryVerdict.Healthy ? t.OkFg : t.Text3;
        }

        public static Color Tint(Theme t, FactSeverity s)
        {
            return s == FactSeverity.Problem ? t.ErrFg : s == FactSeverity.Warning ? t.WarnFg : s == FactSeverity.Good ? t.OkFg : t.Text3;
        }
    }

    // One row of the panel: a problem (or a fact when there are no problems) and what is drawn under it.
    sealed class PanelRow
    {
        public FactSeverity Severity;
        public long Time = Store.NoTime;
        public string Text = "";
        public StoryFact Fact;
        public Problem Problem;
        // Muted: how old the row is, or "".
        public string Age = "";
        // Only the first problems get the cause, the rule and what to check.
        public bool Detail;
        // 0 for the first problem with details, 1 for the second.
        public int Ordinal;
        // The lines under the text: kind 0 plain, 1 cause, 2 fallback, 3 what to check.
        public readonly List<string[]> Sub = new List<string[]>();
        public bool LinkLine, LinkLog, LinkLookup, LinkGroup;
        // The time as it is drawn: the time alone when every row is from one day, else with the date.
        public string TimeText = "";
    }

    // A piece of text or a link at a place in the panel. Hit: 0 none, 1 the line of the cause, 2 open the MSI log.
    sealed class PanelItem
    {
        public Rectangle R;
        public string Text = "";
        public int Kind, Hit;
    }

    // "What happened": the panel above the log list. One line with the verdict and the headline, and the problems under it:
    // for each its sentence, and for the first ones the most likely cause, what to check and a link to the line that says so.
    public sealed class StoryPanel : FluentControl
    {
        Story story = Story.None;
        bool busy = true, collapsed = true, kbHeader = true;
        int maxHeight = int.MaxValue / 2;
        int hotRow = -1, kb = -1;
        PanelItem hotLink;
        int visibleFacts;
        int hiddenFacts;
        readonly FlatButton bCopy;
        readonly List<PanelRow> rows = new List<PanelRow>();
        readonly List<int> rowTop = new List<int>();
        readonly List<int> rowH = new List<int>();
        readonly List<List<PanelItem>> rowItems = new List<List<PanelItem>>();
        int moreTop, moreH;
        // The width of the time column, from the widest time that a row shows.
        int timeW;
        // Where the rows come from: the problems (then Story.More facts are not extra rows) or the facts.
        bool fromProblems;
        // 0 nothing hidden, 1 the hidden rows are all known problems of Findings, 2 all are repeated codes, 3 other.
        int moreKind;
        // Every row, in a list that scrolls, because the person asked for the ones that did not fit.
        bool showAll, barDrag;
        int scroll, contentBottom, barGrab;
        public event EventHandler MoreToggled;
        int tipRow = -2;
        PanelItem tipLink;
        public ToolTip Tips;
        public event Action<StoryFact> FactClicked;
        public event Action<Problem> ProblemClicked, CauseClicked, LogClicked, LookupClicked, CodesClicked;
        public event Action<List<Problem>> HiddenClicked;
        public event EventHandler CopyClicked, FindingsClicked, ToggleClicked;

        public StoryPanel()
        {
            TabStop = true;
            Height = Collapsed;
            AccessibleName = "What happened";
            bCopy = new FlatButton("Copy summary", Glyph.None);
            bCopy.Compact = true;
            bCopy.Outline = true;
            bCopy.Height = Dpi.S(26);
            bCopy.AutoWidth();
            bCopy.Cursor = Cursors.Hand;
            bCopy.TabStop = true;
            Controls.Add(bCopy);
            bCopy.Click += delegate { if (CopyClicked != null) CopyClicked(this, EventArgs.Empty); };
            Visible = false;
        }

        public static int HeaderHeight
        {
            get { return Dpi.S(34); }
        }

        static int Gap
        {
            get { return Dpi.S(6); }
        }

        // The height of the panel when it is folded: the room that is kept while the logs are read.
        public static int Collapsed
        {
            get { return HeaderHeight + Gap; }
        }

        public Story Story
        {
            get { return story; }
        }

        // For the tests and the pictures: the time that a row shows, the widest of them in pixels, where the text starts,
        // and how many rows are shown and hidden.
        public string RowTimeText(int i)
        {
            return i >= 0 && i < rows.Count ? rows[i].TimeText : "";
        }

        public int TimeWidth
        {
            get { return timeW; }
        }

        public int TextStart
        {
            get { return TextLeft; }
        }

        public int TimeStart
        {
            get { return Dpi.S(54); }
        }

        public int VisibleCount
        {
            get { return visibleFacts; }
        }

        public int HiddenCount
        {
            get { return hiddenFacts; }
        }

        public string MoreText
        {
            get { return hiddenFacts > 0 ? HiddenText() : ""; }
        }

        // Problems and warnings are counted as the headline counts them (a group by its members); the rest are notes.
        string HiddenText()
        {
            if (!fromProblems) return "and " + hiddenFacts + " more";
            int bad = 0, notes = 0;
            for (int k = visibleFacts; k < rows.Count; k++)
            {
                Problem p = rows[k].Problem;
                if (p != null && p.Severity == FactSeverity.Problem) bad += p.Kind == "update" ? Math.Max(1, p.Members) : 1;
                else if (p != null && p.Severity == FactSeverity.Warning) bad += Math.Max(1, p.Members);
                else notes++;
            }
            string n = notes == 1 ? "note" : "notes";
            if (bad == 0) return "and " + notes + " more " + n;
            string text = "and " + bad + " more " + (bad == 1 ? "problem or warning" : "problems and warnings");
            return notes > 0 ? text + ", plus " + notes + " " + n : text;
        }

        public bool ShowsAll
        {
            get { return showAll; }
        }

        public int ScrollOffset
        {
            get { return scroll; }
        }

        public int ScrollMax
        {
            get { return showAll ? Math.Max(0, contentBottom - moreTop) : 0; }
        }

        public void ScrollTo(int y)
        {
            scroll = Math.Max(0, Math.Min(y, ScrollMax));
            Invalidate();
        }

        // "and N more" for rows that no other place lists, and "Show fewer" again.
        public void SetShowAll(bool all)
        {
            showAll = all;
            scroll = 0;
            kb = -1;
            kbHeader = true;
            Relayout();
            if (MoreToggled != null) MoreToggled(this, EventArgs.Empty);
        }

        public bool IsCollapsed
        {
            get { return collapsed; }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            bCopy.ApplyTheme(t);
        }

        public void SetStory(Story s, bool reading)
        {
            story = s ?? Story.None;
            busy = reading;
            tipRow = -2;
            hotLink = null;
            if (reading || story == Story.None) { showAll = false; scroll = 0; }
            MakeRows();
            AccessibleDescription = reading ? "Reading" : story.Headline;
            Relayout();
        }

        // The rows follow the problems; a story without problems shows its facts as before.
        void MakeRows()
        {
            rows.Clear();
            fromProblems = story.Problems.Count > 0 || story.Good != null;
            if (fromProblems)
            {
                int detail = 0;
                foreach (Problem p in story.Problems)
                {
                    PanelRow r = new PanelRow();
                    r.Severity = p.Severity;
                    r.Time = p.Last;
                    r.Text = ProblemText.RowText(p);
                    r.Age = p.Age;
                    r.Problem = p;
                    r.Fact = p.Fact;
                    bool group = p.Id.StartsWith("group|", StringComparison.Ordinal);
                    if (p.Status != ProblemStatus.Note && p.Status != ProblemStatus.Good && (detail < 2 || group || p.Kind == "setup")) { r.Ordinal = Math.Min(detail, 1); detail++; r.Detail = true; FillSub(r, p); }
                    rows.Add(r);
                }
                if (story.Good != null)
                {
                    PanelRow r = new PanelRow();
                    r.Severity = FactSeverity.Good;
                    r.Time = story.Good.Last;
                    r.Text = story.Good.Sentence.Length > 0 ? story.Good.Sentence : story.Good.Title;
                    r.Problem = story.Good;
                    r.Fact = story.Good.Fact;
                    rows.Add(r);
                }
                SetTimeTexts();
                return;
            }
            foreach (StoryFact f in story.Facts)
            {
                PanelRow r = new PanelRow();
                r.Severity = f.Severity;
                r.Time = f.Time;
                r.Text = f.Text;
                r.Fact = f;
                rows.Add(r);
            }
            SetTimeTexts();
        }

        // Every row from one day: the time alone. Else the date and the time.
        void SetTimeTexts()
        {
            bool many = false;
            DateTime day = DateTime.MinValue;
            foreach (PanelRow r in rows)
            {
                if (r.Time == Store.NoTime) continue;
                DateTime d = new DateTime(r.Time).Date;
                if (day == DateTime.MinValue) day = d;
                else if (d != day) many = true;
            }
            // Logs that span two years write the year: "20 Nov" alone would not say which.
            foreach (PanelRow r in rows) r.TimeText = r.Time == Store.NoTime ? "" : StoryText.Clock(r.Time, many || story.Years, false, story.Years);
        }

        // Cut from the widest time label, with the font and the scale that are in use.
        void MeasureTimes()
        {
            int w = Dpi.S(44);
            foreach (PanelRow r in rows)
                if (r.TimeText.Length > 0) w = Math.Max(w, Draw.Measure(r.TimeText, Fonts.Small).Width + Dpi.S(6));
            timeW = w;
        }

        static void FillSub(PanelRow r, Problem p)
        {
            if (p.Cause != null && p.Cause.Text.Length > 0)
            {
                r.Sub.Add(new string[] { "1", (p.Cause.Certain ? "Most likely cause: " : "Where it failed: ") + p.Cause.Text });
                bool inOpenLog = p.Cause.Entry >= 0 || (p.Log != null && p.Log.Open && !string.IsNullOrEmpty(p.Cause.LogPath));
                r.LinkLine = inOpenLog;
            }
            else if (p.Fallback.Length > 0 && p.Id.StartsWith("code|", StringComparison.Ordinal))
            {
                // An unknown code is not a cause: one short line, and a way to look it up.
                r.Sub.Add(new string[] { "2", "Not in LogVice's tables \u2014" });
                r.LinkLookup = true;
            }
            else if (p.Fallback.Length > 0) r.Sub.Add(new string[] { "2", p.Fallback });
            if (p.Id.StartsWith("group|", StringComparison.Ordinal) && p.Codes.Count > 0)
            {
                List<string> shown = new List<string>();
                for (int i = 0; i < p.Codes.Count && i < 6; i++) shown.Add(p.Codes[i] + " (" + CountOf(p, i) + ")");
                r.Sub.Add(new string[] { "0", string.Join(", ", shown.ToArray()) + (p.Codes.Count > 6 ? " and " + (p.Codes.Count - 6) + " more" : "") });
                r.LinkGroup = true;
            }
            if (p.Also.Length > 0) r.Sub.Add(new string[] { "0", p.Also });
            if (p.Rule.Length > 0) r.Sub.Add(new string[] { "0", p.Rule });
            if (p.Checks.Count > 0)
            {
                List<string> c = new List<string>();
                for (int i = 0; i < p.Checks.Count && i < 3; i++) c.Add(p.Checks[i]);
                r.Sub.Add(new string[] { "3", "What to check: " + string.Join("  \u2022  ", c.ToArray()) });
            }
            r.LinkLog = p.Log != null && p.Log.Path.Length > 0 && !p.Log.Open;
        }

        // How many lines the code of the problem has: the number in its part's sentence ("20 times").
        static string CountOf(Problem p, int i)
        {
            string part = i < p.Parts.Count ? p.Parts[i] : "";
            int k = part.IndexOf(" \u2014 ", StringComparison.Ordinal);
            if (k < 0) return "";
            string tail = part.Substring(k + 3);
            int e = tail.IndexOf(" times", StringComparison.Ordinal);
            return e > 0 ? tail.Substring(0, e) + "\u00D7" : "";
        }

        public void SetCollapsed(bool c)
        {
            collapsed = c;
            Relayout();
        }

        // The most the panel may take, so that the list keeps its rows.
        public int MaxHeight
        {
            get { return maxHeight; }
            set
            {
                if (value == maxHeight) return;
                maxHeight = value;
                Relayout();
            }
        }

        int TextLeft
        {
            get { return Dpi.S(54) + Math.Max(Dpi.S(44), timeW) + Dpi.S(8); }
        }

        int TextWidth
        {
            get { return Math.Max(Dpi.S(80), Width - TextLeft - Dpi.S(16)); }
        }

        bool Expanded
        {
            get { return !collapsed && !busy && rows.Count > 0; }
        }

        // The whole text of a row is drawn, up to 4 lines, so that no tooltip is needed to read it.
        int TextLines(string text)
        {
            int one = Fonts.Ui.Height;
            int h = Draw.WrapHeight(text, Fonts.Ui, TextWidth);
            return Math.Max(1, Math.Min(4, (h + one / 2) / Math.Max(1, one)));
        }

        // Works out the height of a row at a level of detail (0 nothing under the text, 1 the cause and the links, 2 also what
        // to check) and the pieces under the text. The pieces are placed from the top of the row.
        int RowHeight(PanelRow r, int level, int top, List<PanelItem> items)
        {
            int one = Fonts.Ui.Height;
            int lines = TextLines(r.Text);
            int y = top + Dpi.S(5) + lines * one;
            if (r.Age.Length > 0)
            {
                // After the text on its line when there is room, else on a line of its own.
                int aw = Draw.Measure(r.Age, Fonts.Small).Width + Dpi.S(6);
                int tw = lines == 1 ? Draw.Measure(r.Text, Fonts.Ui).Width : TextWidth;
                PanelItem a = new PanelItem();
                a.Kind = 6;
                a.Text = r.Age;
                if (lines == 1 && tw + Dpi.S(14) + aw <= TextWidth) a.R = new Rectangle(TextLeft + tw + Dpi.S(14), top + Dpi.S(5), aw, one);
                else { a.R = new Rectangle(TextLeft, y + Dpi.S(1), TextWidth, Fonts.Small.Height); y += Fonts.Small.Height + Dpi.S(1); }
                items.Add(a);
            }
            if (level > 0 && r.Detail)
            {
                int sm = Fonts.Small.Height;
                int w = TextWidth;
                foreach (string[] l in r.Sub)
                {
                    int kind = int.Parse(l[0], CultureInfo.InvariantCulture);
                    if (level < 2 && kind == 3) continue;
                    Font f = Fonts.Small;
                    int hh = Draw.WrapHeight(l[1], f, w);
                    int n = Math.Max(1, Math.Min(2, (hh + sm / 2) / Math.Max(1, sm)));
                    PanelItem it = new PanelItem();
                    it.Kind = kind;
                    it.Text = l[1];
                    it.Hit = kind == 1 ? 1 : 0;
                    it.R = new Rectangle(TextLeft, y + Dpi.S(2), w, n * sm);
                    items.Add(it);
                    y += n * sm + Dpi.S(1);
                }
                if (r.LinkLine || r.LinkLog || r.LinkLookup || r.LinkGroup)
                {
                    // The links sit at the end of the cause line when they fit there, else on a line of their own.
                    int x = TextLeft;
                    int ly = y + Dpi.S(3);
                    bool own = true;
                    PanelItem cause = null;
                    foreach (PanelItem q in items) if (q.Kind == 1 || q.Kind == 2) { cause = q; break; }
                    if (cause != null && cause.R.Height <= sm + 1)
                    {
                        x = cause.R.X + Draw.Measure(cause.Text, Fonts.Small).Width + Dpi.S(14);
                        ly = cause.R.Y;
                        int need = (r.LinkLine ? Draw.Measure("Go to the line", Fonts.Small).Width + Dpi.S(18) : 0) + (r.LinkLog ? Draw.Measure("Open the MSI log", Fonts.Small).Width + Dpi.S(4) : 0) + (r.LinkLookup ? Draw.Measure("Look up", Fonts.Small).Width + Dpi.S(4) : 0);
                        if (x + need <= TextLeft + w) own = false;
                    }
                    if (own) { x = TextLeft; ly = y + Dpi.S(3); }
                    if (r.LinkLine) x = AddLink(items, "Go to the line", 1, x, ly, sm);
                    if (r.LinkLog) x = AddLink(items, "Open the MSI log", 2, x, ly, sm);
                    if (r.LinkLookup) x = AddLink(items, "Look up", 3, x, ly, sm);
                    if (r.LinkGroup) x = AddLink(items, "Show them", 4, x, ly, sm);
                    if (own) y += sm + Dpi.S(4);
                }
            }
            return y + Dpi.S(5) - top;
        }

        static int AddLink(List<PanelItem> items, string text, int hit, int x, int y, int sm)
        {
            PanelItem it = new PanelItem();
            it.Kind = 5;
            it.Hit = hit;
            it.Text = text;
            int w = Draw.Measure(text, Fonts.Small).Width + Dpi.S(4);
            it.R = new Rectangle(x, y, w, sm);
            items.Add(it);
            return x + w + Dpi.S(14);
        }

        // Works out which rows fit and sets the height. Safe to call as often as needed.
        public void Relayout()
        {
            rowTop.Clear();
            rowH.Clear();
            rowItems.Clear();
            visibleFacts = 0;
            hiddenFacts = 0;
            moreTop = moreH = 0;
            moreKind = 0;
            hotLink = null;
            MeasureTimes();
            int extra = fromProblems ? 0 : story.More;
            int minFloor = 0;
            int want = Collapsed;
            if (showAll && Expanded && Width > 40)
            {
                int y = HeaderHeight + Dpi.S(2);
                int moreRow = Fonts.Ui.Height + Dpi.S(10);
                foreach (PanelRow r in rows)
                {
                    List<PanelItem> items = new List<PanelItem>();
                    int h = RowHeight(r, r.Detail ? 2 : 0, y, items);
                    rowTop.Add(y);
                    rowH.Add(h);
                    rowItems.Add(items);
                    y += h;
                }
                visibleFacts = rows.Count;
                contentBottom = y;
                want = Math.Max(Collapsed, Math.Min(y + moreRow + Dpi.S(8) + Gap, maxHeight));
                // "Show fewer" stays at the foot; the rows scroll above it.
                moreH = moreRow;
                moreTop = Math.Max(HeaderHeight, want - Gap - Dpi.S(8) - moreRow);
                scroll = Math.Max(0, Math.Min(scroll, ScrollMax));
                if (Height != want) Height = want;
                PlaceButtons();
                Invalidate();
                return;
            }
            scroll = 0;
            if (Expanded && Width > 40)
            {
                int y = HeaderHeight + Dpi.S(2);
                int room = Math.Max(Collapsed, maxHeight) - Gap - Dpi.S(8);
                int moreRow = Fonts.Ui.Height + Dpi.S(10);
                // The first row is always shown whole, even in a small window at a large scale: the panel takes what it needs for it.
                if (rows.Count > 0)
                {
                    int first = RowHeight(rows[0], rows[0].Detail ? 2 : 0, y, new List<PanelItem>());
                    int floor = y + first + (rows.Count > 1 || story.More > 0 ? moreRow : 0) + Dpi.S(8) + Gap;
                    if (floor > maxHeight) minFloor = floor;
                    room = Math.Max(room, floor - Gap - Dpi.S(8));
                }
                // The first problem always keeps its cause and what to check; the second one gives them up when there is
                // no room for it.
                int[][] passes = { new int[] { 2, 2 }, new int[] { 2, 1 }, new int[] { 2, 0 } };
                int two = Math.Min(rows.Count, 2);
                for (int pass = 0; pass < passes.Length; pass++)
                {
                    rowTop.Clear();
                    rowH.Clear();
                    rowItems.Clear();
                    visibleFacts = 0;
                    int yy = y;
                    for (int k = 0; k < rows.Count; k++)
                    {
                        PanelRow r = rows[k];
                        int left = rows.Count - k - 1 + extra;
                        int level = r.Detail ? passes[pass][r.Ordinal] : 0;
                        List<PanelItem> items = new List<PanelItem>();
                        int h = RowHeight(r, level, yy, items);
                        int need = yy + h + (left > 0 ? moreRow : 0);
                        if (need > room && k > 0) break;
                        rowTop.Add(yy);
                        rowH.Add(h);
                        rowItems.Add(items);
                        yy += h;
                        visibleFacts++;
                    }
                    if (visibleFacts >= two || pass == passes.Length - 1) { y = yy; break; }
                }
                hiddenFacts = rows.Count - visibleFacts + extra;
                if (hiddenFacts > 0) { moreTop = y; moreH = moreRow; y += moreRow; moreKind = HiddenKind(); }
                want = y + Dpi.S(8) + Gap;
            }
            want = Math.Max(Collapsed, Math.Min(want, Math.Max(Math.Max(Collapsed, maxHeight), minFloor)));
            if (Height != want) Height = want;
            PlaceButtons();
            Invalidate();
        }

        // What the rows that did not fit are: the known problems that Findings lists, repeated codes, or other things.
        int HiddenKind()
        {
            if (extra0()) return 1;
            int findings = 0, codes = 0, n = 0;
            for (int k = visibleFacts; k < rows.Count; k++)
            {
                Problem p = rows[k].Problem;
                n++;
                if (p == null) continue;
                if (p.Id.StartsWith("finding|", StringComparison.Ordinal)) findings++;
                else if (p.Id.StartsWith("code|", StringComparison.Ordinal) || p.Id.StartsWith("group|", StringComparison.Ordinal)) codes++;
            }
            if (n > 0 && findings == n) return 1;
            if (n > 0 && codes == n) return 2;
            return 3;
        }

        bool extra0()
        {
            return !fromProblems && story.More > 0;
        }

        public List<Problem> HiddenProblems()
        {
            List<Problem> l = new List<Problem>();
            for (int k = visibleFacts; k < rows.Count; k++) if (rows[k].Problem != null) l.Add(rows[k].Problem);
            return l;
        }

        void PlaceButtons()
        {
            bool room = Width >= Dpi.S(430);
            bCopy.Visible = room && !busy && (story.Facts.Count > 0 || story.Problems.Count > 0);
            bCopy.Location = new Point(Width - Dpi.S(12) - bCopy.Width, (HeaderHeight - bCopy.Height) / 2);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Width > 40) Relayout();
        }

        // ---------- painting ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            StoryVerdict v = busy ? StoryVerdict.Unknown : story.Verdict;
            Color tint = StoryLook.Tint(theme, v);
            RectangleF card = new RectangleF(0, 0, Width - 1, Height - Gap);
            Draw.Fill(g, card, Dpi.F(8), Theme.Mix(theme.Card, tint, v == StoryVerdict.Unknown ? 0.03f : 0.07f));
            Draw.Stroke(g, card, Dpi.F(8), Theme.Mix(theme.Card, tint, v == StoryVerdict.Unknown ? 0.3f : 0.5f), 1f);

            // Chevron, dot and headline.
            int mid = HeaderHeight / 2 - Dpi.S(2);
            DrawChevron(g, Dpi.S(14), mid, !Expanded, theme.Text2);
            float d = Dpi.F(10);
            Draw.Fill(g, new RectangleF(Dpi.S(36), mid - d / 2f, d, d), d / 2f, tint);
            string head = busy ? "Reading\u2026" : story.Headline;
            int right = Width - Dpi.S(14);
            if (bCopy.Visible) right = bCopy.Left - Dpi.S(10);
            string meta = "";
            if (!busy && story != Story.None && Width >= Dpi.S(860) && story.Logs > 0)
                meta = story.Range.Length > 0 ? StoryText.Plural(story.Logs, "log", "logs") + " \u00B7 " + story.Range : StoryText.Plural(story.Logs, "log", "logs");
            int mw = meta.Length > 0 ? Draw.Measure(meta, Fonts.Small).Width + Dpi.S(14) : 0;
            // The headline is worth more than the count of logs and the time range beside it.
            if (mw > 0 && Draw.Measure(head, Fonts.UiSemibold).Width > right - Dpi.S(54) - mw) mw = 0;
            Rectangle headR = new Rectangle(Dpi.S(54), 0, Math.Max(0, right - Dpi.S(54) - mw), HeaderHeight - Dpi.S(4));
            Draw.Text(g, head, Fonts.UiSemibold, headR, busy ? theme.Text2 : theme.Text, Draw.Line);
            if (mw > 0) Draw.Text(g, meta, Fonts.Small, new Rectangle(right - mw + Dpi.S(14), 0, mw - Dpi.S(14), HeaderHeight - Dpi.S(4)), theme.Text3, Draw.Line | TextFormatFlags.Right);
            if (Focused && ShowFocusCues && kbHeader) Draw.Stroke(g, new RectangleF(1, 1, Width - 3, HeaderHeight - Dpi.S(3)), Dpi.F(7), theme.Accent, Dpi.F(1.5f));

            if (!Expanded) return;
            using (Pen p = new Pen(Theme.Mix(theme.Card, tint, 0.25f))) g.DrawLine(p, Dpi.S(12), HeaderHeight - Dpi.S(2), Width - Dpi.S(13), HeaderHeight - Dpi.S(2));
            if (showAll) g.SetClip(new Rectangle(0, HeaderHeight, Width, Math.Max(0, moreTop - HeaderHeight)));
            for (int k = 0; k < visibleFacts; k++)
            {
                PanelRow f = rows[k];
                Rectangle r = new Rectangle(Dpi.S(6), rowTop[k] - scroll, Width - Dpi.S(13), rowH[k]);
                if (r.Bottom < HeaderHeight || r.Top > Height) continue;
                bool isHot = hotRow == k;
                bool isKb = kb == k && Focused;
                if (isHot) Draw.Fill(g, r, Dpi.F(6), theme.Hover);
                if (isKb && ShowFocusCues) Draw.Stroke(g, new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.F(6), theme.Accent, Dpi.F(1.5f));
                float dd = Dpi.F(8);
                Draw.Fill(g, new RectangleF(Dpi.S(37), r.Y + Dpi.S(5) + (Fonts.Ui.Height - dd) / 2f, dd, dd), dd / 2f, StoryLook.Tint(theme, f.Problem != null && f.Problem.Status == ProblemStatus.Good ? FactSeverity.Good : f.Severity));
                string tm = f.TimeText;
                Draw.Text(g, tm, Fonts.Small, new Rectangle(Dpi.S(54), r.Y + Dpi.S(5), TextLeft - Dpi.S(54) - Dpi.S(4), Fonts.Ui.Height), theme.Text3, Draw.Line);
                int one = Fonts.Ui.Height;
                int lines = TextLines(f.Text);
                Rectangle tr = new Rectangle(TextLeft, r.Y + Dpi.S(5), TextWidth, lines * one + Dpi.S(2));
                Draw.Text(g, f.Text, Fonts.Ui, tr, theme.Text, Draw.Wrap | TextFormatFlags.EndEllipsis);
                foreach (PanelItem placed in rowItems[k])
                {
                    PanelItem it = placed;
                    Rectangle ir = new Rectangle(it.R.X, it.R.Y - scroll, it.R.Width, it.R.Height);
                    if (it.Kind == 6)
                    {
                        Draw.Text(g, it.Text, Fonts.Small, ir, theme.Text3, Draw.Line);
                        continue;
                    }
                    if (it.Kind == 5)
                    {
                        Draw.Text(g, it.Text, Fonts.Small, ir, theme.Accent, Draw.Line);
                        if (ReferenceEquals(it, hotLink)) using (Pen p = new Pen(theme.Accent)) g.DrawLine(p, ir.X, ir.Bottom - 1, ir.X + ir.Width - Dpi.S(4), ir.Bottom - 1);
                        continue;
                    }
                    Font font = Fonts.Small;
                    Color c = it.Kind == 1 ? theme.Text : it.Kind == 2 ? theme.Text3 : theme.Text2;
                    Draw.Text(g, it.Text, font, ir, c, Draw.Wrap | TextFormatFlags.EndEllipsis);
                    if (it.Kind == 1 && ReferenceEquals(it, hotLink)) using (Pen p = new Pen(theme.Accent)) g.DrawLine(p, ir.X, ir.Bottom - 1, ir.Right - 1, ir.Bottom - 1);
                }
            }
            if (showAll)
            {
                g.ResetClip();
                if (ScrollMax > 0) Draw.Fill(g, Thumb(), Dpi.F(2), theme.Thumb);
            }
            if (hiddenFacts > 0 || showAll)
            {
                Rectangle r = new Rectangle(Dpi.S(6), moreTop, Width - Dpi.S(13), moreH);
                bool isHot = hotRow == -3;
                if (isHot) Draw.Fill(g, r, Dpi.F(6), theme.Hover);
                if (kb == -3 && Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), Dpi.F(6), theme.Accent, Dpi.F(1.5f));
                string moreText = showAll ? "Show fewer" : HiddenText() + (moreKind == 1 ? ". Show them in Findings" : moreKind == 2 ? ". Show their lines" : ". Show them all");
                Draw.Text(g, moreText, Fonts.Small, new Rectangle(TextLeft, r.Y, TextWidth, r.Height), theme.Accent, Draw.Line);
            }
        }

        RectangleF Thumb()
        {
            float room = moreTop - HeaderHeight, total = contentBottom - HeaderHeight;
            float len = Math.Max(Dpi.F(24), room * room / Math.Max(1f, total));
            float top = HeaderHeight + (room - len) * scroll / Math.Max(1, ScrollMax);
            return new RectangleF(Width - Dpi.F(8), top, Dpi.F(4), len);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (showAll && ScrollMax > 0)
            {
                ScrollTo(scroll - e.Delta * Fonts.Ui.Height * 3 / 120);
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
            }
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || !showAll || ScrollMax == 0 || e.X < Width - Dpi.S(14) || e.Y < HeaderHeight || e.Y >= moreTop) return;
            RectangleF t = Thumb();
            barDrag = true;
            barGrab = e.Y >= t.Top && e.Y < t.Bottom ? (int)(e.Y - t.Top) : (int)(t.Height / 2);
            DragBar(e.Y);
        }

        void DragBar(int y)
        {
            float room = moreTop - HeaderHeight - Thumb().Height;
            ScrollTo((int)((y - barGrab - HeaderHeight) / Math.Max(1f, room) * ScrollMax));
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            barDrag = false;
        }

        // Scrolls so that the row is in view.
        void Reveal(int k)
        {
            if (!showAll || k < 0 || k >= rowTop.Count) return;
            if (rowTop[k] - scroll < HeaderHeight) ScrollTo(rowTop[k] - HeaderHeight);
            else if (rowTop[k] + rowH[k] - scroll > moreTop) ScrollTo(rowTop[k] + rowH[k] - moreTop);
        }

        void DrawChevron(Graphics g, int x, int cy, bool right, Color c)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int s = Dpi.S(4);
            Point[] pts = right
                ? new Point[] { new Point(x + s, cy - s - 1), new Point(x + s + s, cy), new Point(x + s, cy + s + 1) }
                : new Point[] { new Point(x, cy - s / 2), new Point(x + s * 2 + s / 2, cy - s / 2), new Point(x + s + s / 4, cy + s) };
            using (SolidBrush b = new SolidBrush(c)) g.FillPolygon(b, pts);
            g.SmoothingMode = old;
        }

        // ---------- mouse and keys ----------

        // -1 nothing, -2 the header, -3 the "more" line, or the number of a row.
        int HitTest(Point p)
        {
            if (p.Y < HeaderHeight) return -2;
            if (!Expanded) return -1;
            if ((hiddenFacts > 0 || showAll) && p.Y >= moreTop && p.Y < moreTop + moreH) return -3;
            if (showAll && p.Y >= moreTop) return -1;
            for (int k = 0; k < visibleFacts; k++) if (p.Y + scroll >= rowTop[k] && p.Y + scroll < rowTop[k] + rowH[k]) return k;
            return -1;
        }

        // The cause or a link under the point, or null.
        PanelItem LinkAt(Point p, int row)
        {
            if (row < 0 || row >= visibleFacts) return null;
            foreach (PanelItem it in rowItems[row]) if (it.Hit > 0 && it.R.Contains(p.X, p.Y + scroll)) return it;
            return null;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (barDrag) { DragBar(e.Y); return; }
            int h = HitTest(e.Location);
            int newHot = h >= 0 || h == -3 ? h : -1;
            PanelItem link = LinkAt(e.Location, h);
            if (newHot != hotRow || !ReferenceEquals(link, hotLink)) { hotRow = newHot; hotLink = link; Invalidate(); }
            Cursor = h == -1 ? Cursors.Default : Cursors.Hand;
            if (Tips != null && (h != tipRow || !ReferenceEquals(link, tipLink)))
            {
                tipRow = h;
                tipLink = link;
                string tip = "";
                if (link != null) tip = link.Hit == 2 ? "Open the installer's own log, merged in and read-only" : link.Hit == 3 ? "Search this code in Lookup" : link.Hit == 4 ? "Show only the lines with these codes" : "Go to the line that says it";
                else if (h == -2) tip = Expanded ? "Fold this panel" : "Show the problems";
                // A row shows all of its text, so it has no tooltip that could cover the rows under it.
                else if (h == -3) tip = moreKind == 1 ? "Open Findings to see the rest" : moreKind == 2 ? "Show only the lines with these codes" : "";
                Tips.SetToolTip(this, tip);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hotRow != -1 || hotLink != null) { hotRow = -1; hotLink = null; Invalidate(); }
            tipRow = -2;
            tipLink = null;
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            int h = HitTest(e.Location);
            PanelItem link = LinkAt(e.Location, h);
            if (link != null) { ActivateLink(rows[h], link.Hit); return; }
            Activate(h);
        }

        void ActivateLink(PanelRow r, int hit)
        {
            if (r.Problem == null) return;
            if (hit == 2) { if (LogClicked != null) LogClicked(r.Problem); }
            else if (hit == 3) { if (LookupClicked != null) LookupClicked(r.Problem); }
            else if (hit == 4) { if (CodesClicked != null) CodesClicked(r.Problem); }
            else if (CauseClicked != null) CauseClicked(r.Problem);
        }

        void Activate(int h)
        {
            if (h == -2) { if (ToggleClicked != null) ToggleClicked(this, EventArgs.Empty); }
            else if (h == -3)
            {
                if (showAll) SetShowAll(false);
                else if (moreKind == 3) SetShowAll(true);
                else if (moreKind == 2) { if (HiddenClicked != null) HiddenClicked(HiddenProblems()); }
                else if (FindingsClicked != null) FindingsClicked(this, EventArgs.Empty);
            }
            else if (h >= 0 && h < visibleFacts)
            {
                PanelRow r = rows[h];
                if (r.Problem != null && ProblemClicked != null) ProblemClicked(r.Problem);
                else if (r.Fact != null && FactClicked != null) FactClicked(r.Fact);
            }
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Down || keyData == Keys.Up || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down && Expanded)
            {
                e.Handled = true;
                if (kbHeader) { kbHeader = false; kb = visibleFacts > 0 ? 0 : -1; }
                else if (kb >= 0 && kb < visibleFacts - 1) kb++;
                else if (kb >= 0 && (hiddenFacts > 0 || showAll)) kb = -3;
                Reveal(kb);
                Invalidate();
            }
            else if (e.KeyCode == Keys.Up && Expanded)
            {
                e.Handled = true;
                if (kb == -3) kb = visibleFacts - 1;
                else if (kb > 0) kb--;
                else { kb = -1; kbHeader = true; }
                Reveal(kb);
                Invalidate();
            }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space)
            {
                e.Handled = true;
                Activate(kbHeader ? -2 : kb);
            }
            else if (e.KeyCode == Keys.O && Expanded && !kbHeader && kb >= 0 && kb < visibleFacts && rows[kb].LinkLog)
            {
                e.Handled = true;
                ActivateLink(rows[kb], 2);
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    // The card of the Explain window: the line, then what it means, its codes and what to check.
    public sealed class ExplainCard : FluentControl, IMeasured
    {
        readonly List<string[]> blocks = new List<string[]>();
        readonly string line;

        public ExplainCard(Explanation x, string line)
        {
            this.line = line;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            blocks.Add(new string[] { "Where it comes from", x.Origin });
            if (x.ProblemLine.Length > 0) blocks.Add(new string[] { "The problem", x.ProblemLine });
            if (x.Means.Count > 0) blocks.Add(new string[] { x.Specific ? "What it means" : "What LogVice knows", string.Join("\r\n", x.Means.ToArray()) });
            if (x.Codes.Count > 0) blocks.Add(new string[] { x.Codes.Count == 1 ? "Code" : "Codes", Bullets(x.Codes) });
            if (x.Names.Count > 0) blocks.Add(new string[] { "Names", Bullets(x.Names) });
            if (x.Belongs.Length > 0) blocks.Add(new string[] { "Where it belongs", x.Belongs + (x.Next.Length > 0 ? "\r\n" + x.Next : "") });
            else if (x.Next.Length > 0) blocks.Add(new string[] { "What happened next", x.Next });
            if (x.Check.Count > 0) blocks.Add(new string[] { "What to check", Bullets(x.Check) });
        }

        static string Bullets(List<string> l)
        {
            StringBuilder sb = new StringBuilder();
            foreach (string s in l)
            {
                if (sb.Length > 0) sb.Append("\r\n");
                sb.Append("\u2022 ").Append(s);
            }
            return sb.ToString();
        }

        int W
        {
            get { return Math.Max(Dpi.S(120), Width - Dpi.S(40)); }
        }

        string Shown
        {
            get
            {
                string s = (line ?? "").Replace("\r\n", "\n").Replace("\t", "    ").Trim();
                string[] parts = s.Split('\n');
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < parts.Length && i < 4; i++) { if (i > 0) sb.Append('\n'); sb.Append(parts[i].TrimEnd()); }
                if (parts.Length > 4) sb.Append("\n\u2026");
                string r = sb.ToString();
                return r.Length > 600 ? r.Substring(0, 599) + "\u2026" : r;
            }
        }

        int LineH(int width)
        {
            return Math.Min(Draw.WrapHeight(Shown, Fonts.MonoSmall, width - Dpi.S(24)) + Dpi.S(18), Dpi.S(120));
        }

        public int Measure(int width)
        {
            int w = Math.Max(Dpi.S(120), width - Dpi.S(40));
            int h = Dpi.S(16);
            h += LineH(width) + Dpi.S(14);
            foreach (string[] b in blocks) h += Fonts.Small.Height + Dpi.S(2) + Draw.WrapHeight(b[1], Fonts.Ui, w) + Dpi.S(14);
            return h + Dpi.S(6);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Draw.Card(g, ClientRectangle, theme);
            int x = Dpi.S(20), y = Dpi.S(16);
            int lh = LineH(Width);
            RectangleF lr = new RectangleF(x, y, W, lh);
            Draw.Fill(g, lr, Dpi.F(6), theme.CardAlt);
            Draw.Text(g, Shown, Fonts.MonoSmall, new Rectangle(x + Dpi.S(12), y + Dpi.S(8), W - Dpi.S(24), lh - Dpi.S(12)), theme.Text, Draw.Wrap | TextFormatFlags.EndEllipsis);
            y += lh + Dpi.S(14);
            foreach (string[] b in blocks)
            {
                Draw.Text(g, b[0], Fonts.SmallSemibold, new Rectangle(x, y, W, Fonts.Small.Height + 2), theme.Text3, Draw.Line);
                y += Fonts.Small.Height + Dpi.S(2);
                int h = Draw.WrapHeight(b[1], Fonts.Ui, W);
                Draw.Text(g, b[1], Fonts.Ui, new Rectangle(x, y, W, h + 2), theme.Text, Draw.Wrap);
                y += h + Dpi.S(14);
            }
        }
    }

    // Explain this line, in a window of its own.
    public sealed class ExplainForm : PageForm
    {
        readonly Explanation x;
        FlatButton bCopy;
        // What the person chose: go to that entry, or look up that code. -1 and null when nothing.
        public int GoTo = -1;
        public string LookupCode;

        public ExplainForm(Theme t, Explanation x, string line) : base("Explain this line", t)
        {
            this.x = x;
            Size = new Size(Dpi.S(780), Dpi.S(660));
            Add(new SectionTitle("Explain this line"));
            Add(new SettingRow(Glyph.Info, x.Title, x.Specific ? "This is what LogVice's own rules and tables say about the line. They run on this PC and nothing is sent anywhere." : "LogVice has no rule for this line. It says so instead of guessing.", null));
            Add(new ExplainCard(x, line));
            bCopy = Footer("Copy", false, delegate { bCopy.Text = Menus.Copy(this.x.ToText()) ? "Copied" : "Clipboard busy"; });
            if (x.CodeValues.Count > 0)
            {
                uint u = x.CodeValues[0];
                string code = Codes.Describe(u).Title;
                Footer("Look up " + code, false, delegate { LookupCode = code; Close(); });
            }
            if (x.NextEntry >= 0) Footer("Go to that line", true, delegate { GoTo = this.x.NextEntry; Close(); });
        }
    }

    // The main window's side of the story: the panel, the work in the background, the clicks and Explain this line.
    public sealed partial class MainForm
    {
        StoryPanel stPanel;
        Story story = Story.None;
        int storyGen, relatedGen;
        bool shotRelatedBusy;
        bool storyBusy, storyWaitFindings, storyShownCounted;
        readonly Timer storyTimer = new Timer();

        // A check of this PC always says what happened.
        bool StoryOn
        {
            get { return StorySetting || check != null; }
        }

        // Folded or not while the logs of a check are open: open until the person folds it.
        bool checkFolded;

        static bool StorySetting
        {
            get { return Settings.GetBool("StoryOn", true); }
        }

        // Folded by the person, or by the story: expanded when something is wrong.
        bool StoryFolded()
        {
            if (check != null) return checkFolded;
            string v = Settings.Get("StoryFolded");
            if (v == "1") return true;
            if (v == "0") return false;
            return story.Verdict != StoryVerdict.Problems && story.Verdict != StoryVerdict.Warnings;
        }

        void BuildStoryPanel()
        {
            stPanel = new StoryPanel();
            stPanel.Dock = DockStyle.Top;
            stPanel.Tips = tips;
            split.Panel1.Controls.Add(stPanel);
            storyTimer.Interval = 2000;
            storyTimer.Tick += delegate { storyTimer.Stop(); StoryRun(); };
            stPanel.FactClicked += delegate (StoryFact f) { StoryGo(f); };
            stPanel.ProblemClicked += delegate (Problem p) { StoryGoProblem(p); };
            stPanel.CauseClicked += delegate (Problem p) { GoToCause(p); };
            stPanel.LogClicked += delegate (Problem p) { OpenRelatedLog(p); };
            stPanel.LookupClicked += delegate (Problem p) { ShowLookup(p.CodeText.Length > 0 ? p.CodeText : null); };
            stPanel.CodesClicked += delegate (Problem p) { ShowLinesOfCodes(p.Codes); };
            stPanel.HiddenClicked += delegate (List<Problem> l)
            {
                List<string> codes = new List<string>();
                foreach (Problem p in l)
                {
                    if (p.Codes.Count > 0) codes.AddRange(p.Codes);
                    else if (p.CodeText.Length > 0) codes.Add(p.CodeText);
                }
                ShowLinesOfCodes(codes);
            };
            stPanel.CopyClicked += delegate { CopyStory(); };
            stPanel.FindingsClicked += delegate { ShowFindingsBeside(); };
            stPanel.ToggleClicked += delegate
            {
                bool fold = !stPanel.IsCollapsed;
                if (check != null) checkFolded = fold;
                else Settings.Set("StoryFolded", fold ? "1" : "0");
                stPanel.SetCollapsed(fold);
                FitStory();
            };
            stPanel.MoreToggled += delegate { FitDetail(); };
            split.Panel1.Resize += delegate { FitStory(); };
        }

        // The panel never takes more than a share of the list's space.
        void FitStory()
        {
            if (stPanel == null) return;
            int room = split.Panel1.Height;
            int most = Math.Max(StoryPanel.Collapsed, Math.Min(room - (grid != null ? grid.HeightFor(5) : Dpi.S(160)), (int)(room * 0.5)));
            stPanel.MaxHeight = most;
            stPanel.Relayout();
            FitDetail();
        }

        int StoryHeight
        {
            get { return stPanel != null && stPanel.Visible ? stPanel.Height : 0; }
        }

        // What shows follows the setting, the logs and the view.
        void SyncStory()
        {
            if (stPanel == null) return;
            bool show = StoryOn && cmp == null && st.Sources.Count > 0 && viewKind == ViewKind.Logs && !start.Visible && !LogsHidden;
            if (stPanel.Visible != show)
            {
                stPanel.Visible = show;
                if (show) { stPanel.Relayout(); FitStory(); }
                else FitDetail();
            }
            if (show && !storyShownCounted && !storyBusy && story.Verdict != StoryVerdict.Unknown)
            {
                storyShownCounted = true;
                Telemetry.Count("story_shown");
            }
        }

        // The rows of the old logs are gone, or new logs were read: start again.
        void StoryBegin()
        {
            storyGen++;
            relatedGen++;
            storyTimer.Stop();
            story = Story.None;
            storyShownCounted = false;
            storyBusy = st.Sources.Count > 0 && cmp == null && StoryOn;
            storyWaitFindings = storyBusy && FindingsOn && st.Count > 0;
            if (stPanel != null)
            {
                stPanel.SetStory(Story.None, storyBusy);
                stPanel.SetCollapsed(true);
            }
            SyncStory();
            if (storyBusy && !storyWaitFindings) StoryRun();
        }

        void StoryClear()
        {
            storyGen++;
            relatedGen++;
            storyTimer.Stop();
            story = Story.None;
            storyBusy = false;
            storyWaitFindings = false;
            if (stPanel != null) stPanel.SetStory(Story.None, loading);
            SyncStory();
        }

        // New rows came in while Live is on. With the scan for known problems on, its answer starts the story again;
        // without it, the story follows every 2 seconds at most.
        void StoryAppended()
        {
            if (FindingsOn && fdScan != null && fdScan.Store == st) return;
            if (!StoryOn || cmp != null || st.Sources.Count == 0 || loading) return;
            if (!storyTimer.Enabled) storyTimer.Start();
        }

        void StoryStop()
        {
            storyGen++;
            relatedGen++;
            storyTimer.Stop();
            storyTimer.Dispose();
        }

        // The scan for known problems has an answer: the first one starts the story, later ones follow every 2 seconds at most.
        void StoryAfterFindings()
        {
            if (!StoryOn || cmp != null || st.Sources.Count == 0 || loading || fdBusy > 0) return;
            if (storyWaitFindings) { storyWaitFindings = false; StoryRun(); return; }
            if (!storyTimer.Enabled) storyTimer.Start();
        }

        static string StoryNameOf(string id)
        {
            if (!IdNames.Enabled) return null;
            NameEntry e = IdNames.Book.Find(id);
            return e != null ? e.Name : null;
        }

        void StoryRun()
        {
            if (!StoryOn || cmp != null || st.Sources.Count == 0 || loading) return;
            int gen = ++storyGen;
            Store s = st;
            int n = st.Count;
            FindingsResult fr = FindingsOn && fdScan != null && fdScan.Store == st ? fdResult : FindingsResult.None;
            bool first = story == Story.None;
            storyBusy = first;
            if (storyBusy && stPanel != null) stPanel.SetStory(Story.None, true);
            Task.Factory.StartNew(delegate
            {
                Story r = null;
                bool failed = false;
                try { r = StoryEngine.Build(s, n, fr, StoryNameOf, delegate { return gen != storyGen; }); }
                catch (Exception) { failed = true; }
                SafeInvoke(delegate
                {
                    if (gen != storyGen) return;
                    storyBusy = false;
                    if (r != null)
                    {
                        // Live: what the search for related logs found stays with the problems that did not change.
                        if (!first) RelatedLogs.Carry(story, r);
                        ApplyPins(r);
                        story = r;
                    }
                    else if (failed && story == Story.None) story = StoryEngine.Unreadable();
                    ApplyStory();
                    StoryRelated(story, gen);
                });
            });
        }

        // The related logs: the setting, and the policy DisableRelatedLogs.
        static bool RelatedAllowed
        {
            get
            {
                try { return ReadingPolicy.RelatedLogsAllowed(new LiveRegistry(), new PrefsSettingStore()); }
                catch (Exception) { return false; }
            }
        }

        // The stage after the engine, on a background thread: it looks for the installer logs the problems point at and returns
        // a story with the causes filled in. A newer engine run, other logs or a newer search make its answer stale.
        void StoryRelated(Story s, int gen)
        {
            if (s == Story.None || s.Problems.Count == 0 || st.Sources.Count == 0 || cmp != null) return;
            bool allowed = RelatedAllowed;
            // Turned off: a search that still runs is dropped.
            if (!allowed) { relatedGen++; shotRelatedBusy = false; return; }
            int rg = ++relatedGen;
            shotRelatedBusy = true;
            Store store = st;
            Task.Factory.StartNew(delegate
            {
                Story r = null;
                try
                {
                    RelatedOptions o = new RelatedOptions();
                    o.Enabled = true;
                    o.PolicyOff = false;
                    r = RelatedLogs.Find(s, store, new FileProbe(), o, delegate { return rg != relatedGen || gen != storyGen; });
                }
                catch (Exception) { }
                SafeInvoke(delegate
                {
                    if (rg == relatedGen) shotRelatedBusy = false;
                    if (rg != relatedGen || gen != storyGen || r == null || ReferenceEquals(r, s)) return;
                    foreach (Problem p in r.Problems)
                    {
                        if (p.Log == null || p.Log.Open) continue;
                        Problem was = s.Find(p.Id);
                        if (was == null || was.Log == null) Telemetry.Count("related_found");
                    }
                    story = r;
                    ApplyStory();
                });
            });
        }

        // Installer logs opened from the panel: path (normalised) to { path, problem id, why it was found }.
        readonly Dictionary<string, string[]> pins = new Dictionary<string, string[]>(StringComparer.Ordinal);

        // An installer log opened from the panel stays with its problem while it is open.
        void ApplyPins(Story s)
        {
            if (pins.Count == 0) return;
            foreach (string key in new List<string>(pins.Keys))
            {
                string[] pin = pins[key];
                if (SourceIndex(pin[0]) < 0) { pins.Remove(key); continue; }
                RelatedLogs.Pin(s, pin[0], pin[1], pin[2]);
            }
        }

        void ApplyStory()
        {
            if (stPanel == null) return;
            CheckStory(story);
            stPanel.SetStory(story, false);
            stPanel.SetCollapsed(StoryFolded());
            SyncStory();
            FitStory();
            if (stPanel.Visible) stPanel.Invalidate();
        }

        void StorySettingChanged()
        {
            if (stPanel == null) return;
            if (!StoryOn) { StoryClear(); return; }
            if (story == Story.None && st.Sources.Count > 0 && !loading && cmp == null) StoryBegin();
            else
            {
                SyncStory();
                if (story != Story.None && !storyBusy && story.Problems.Count > 0 && !relatedAsked && RelatedAllowed) StoryRelated(story, storyGen);
            }
            relatedAsked = RelatedAllowed;
        }

        bool relatedAsked = true;

        // A click on a fact selects its line.
        void StoryGo(StoryFact f)
        {
            if (viewKind != ViewKind.Logs || loading) return;
            if (f.Entry < 0 || f.Entry >= st.Count) { Note("This fact does not point at one line."); return; }
            Telemetry.Count("story_click");
            int entry = f.Entry;
            if (SelectEntry(entry)) { grid.Focus(); return; }
            afterView = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
            ClearFilters();
        }

        // Only the lines that have one of the codes, in the list; clearing the filter brings the rest back.
        void ShowLinesOfCodes(List<string> codes)
        {
            if (codes == null || codes.Count == 0 || viewKind != ViewKind.Logs || loading) return;
            Telemetry.Count("story_click");
            ClearFilters();
            suppress = true;
            try
            {
                bRegex.Checked = true;
                tFilter.Text = string.Join("|", codes.ToArray());
            }
            finally { suppress = false; }
            ApplyFilterText();
            tFilter.Badge = "Codes";
            Note("Showing the lines with " + StoryText.Plural(codes.Count, "code", "codes") + ". Clear the filter to see everything around them.");
        }

        // The line that the problem is about.
        void StoryGoProblem(Problem p)
        {
            int entry = p.KeyEntry >= 0 ? p.KeyEntry : p.Fact != null ? p.Fact.Entry : -1;
            if (viewKind != ViewKind.Logs || loading) return;
            if (entry < 0 || entry >= st.Count) { Note("This problem does not point at one line."); return; }
            Telemetry.Count("story_click");
            if (SelectEntry(entry)) { grid.Focus(); return; }
            afterView = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
            ClearFilters();
        }

        // The line that says why: one of the open logs, or the installer's log that was found.
        void GoToCause(Problem p)
        {
            if (p == null || p.Cause == null || viewKind != ViewKind.Logs || loading) return;
            Telemetry.Count("story_click");
            if (p.Cause.Entry >= 0 && p.Cause.Entry < st.Count)
            {
                int entry = p.Cause.Entry;
                if (SelectEntry(entry)) { grid.Focus(); return; }
                afterView = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
                ClearFilters();
                return;
            }
            if (!string.IsNullOrEmpty(p.Cause.LogPath) && SourceIndex(p.Cause.LogPath) >= 0)
            {
                int src = SourceIndex(p.Cause.LogPath);
                if (p.Cause.LogLine > 0) SelectLine(src, p.Cause.LogLine);
                if (grid.Visible) grid.Focus();
                return;
            }
            OpenRelatedLog(p);
        }

        // Opens the installer log that was found: merged in, read-only, with the line that says why selected.
        void OpenRelatedLog(Problem p)
        {
            if (p == null || p.Log == null || p.Log.Path.Length == 0 || loading) return;
            string path = p.Log.Path;
            if (!File.Exists(path)) { Note("The log " + Path.GetFileName(path) + " is not there any more."); return; }
            Telemetry.Count("story_click");
            keepDemo = demoMode;
            pins[MsiMatch.Norm(path)] = new string[] { path, p.Id, p.Log.Why };
            int line = p.Cause != null ? p.Cause.LogLine : 0;
            OpenFiles(new string[] { path }, st.Sources.Count > 0, false);
            afterView = delegate
            {
                int src = SourceIndex(path);
                if (src >= 0 && line > 0) { SelectLine(src, line); if (grid.Visible) grid.Focus(); }
            };
        }

        void CopyStory()
        {
            if (story == Story.None || story.Verdict == StoryVerdict.Unknown && story.Facts.Count == 0) { Note("There is nothing to copy yet."); return; }
            try
            {
                Clipboard.SetText(story.ToText());
                Telemetry.Count("story_copy");
                Note("Copied what happened as text.");
            }
            catch (Exception) { Note("The clipboard is busy. Try again."); }
        }

        void ToggleStoryShown()
        {
            Settings.SetBool("StoryOn", !StorySetting);
            StorySettingChanged();
            Note(StorySetting ? "What happened is shown above the log list." : "What happened is hidden. Turn it on in Settings > Log list, or from the command palette.");
        }

        // The problem that the rows are the evidence of, or else the first one that went wrong; null when nothing did.
        Problem ProblemForRows(int[] rows)
        {
            Story s = StoryForText();
            if (s == null || s.Problems.Count == 0) return null;
            HashSet<int> set = new HashSet<int>(rows);
            foreach (Problem p in s.Problems)
            {
                if (p.Status == ProblemStatus.Note || p.Status == ProblemStatus.Good) continue;
                bool hit = set.Contains(p.KeyEntry) || (p.Cause != null && set.Contains(p.Cause.Entry));
                if (!hit) foreach (int e in p.Evidence) if (set.Contains(e)) { hit = true; break; }
                if (hit) return p;
            }
            Problem top = s.Top;
            return top != null && top.Severity == FactSeverity.Problem ? top : null;
        }

        // The story for the ticket and the report, or null.
        Story StoryForText()
        {
            if (!StoryOn || cmp != null || storyBusy || story == Story.None || story.Entries == 0) return null;
            return story;
        }

        // ---------- Explain this line ----------

        Explanation ExplainEntry(int entry)
        {
            Func<string, string> names = StoryNameOf;
            FindingsResult fr = FindingsOn && fdScan != null && fdScan.Store == st ? fdResult : null;
            return Explainer.For(st, entry, story == Story.None ? null : story, fr, names);
        }

        void ExplainThisLine()
        {
            if (viewKind != ViewKind.Logs || st.Sources.Count == 0 || loading || cmp != null) { Note("Select a row of an open log, then explain it."); return; }
            int p = CurPos();
            if (p < 0) { Note("Select a row first, then press Ctrl+E to explain it."); return; }
            int entry = view[p];
            Telemetry.Count("explain_open");
            Explanation x = ExplainEntry(entry);
            using (ExplainForm f = new ExplainForm(theme, x, st.Msg[entry]))
            {
                f.ShowDialog(this);
                if (f.LookupCode != null) ShowLookup(f.LookupCode);
                else if (f.GoTo >= 0)
                {
                    int target = f.GoTo;
                    if (!SelectEntry(target))
                    {
                        afterView = delegate { SelectEntry(target); if (grid.Visible) grid.Focus(); };
                        ClearFilters();
                    }
                    else grid.Focus();
                }
            }
        }

        // For screenshots: the Explain window for the failed install of the demo.
        Form ShotExplain()
        {
            int entry = -1;
            for (int i = 0; i < st.Count; i++)
                if (st.Msg[i].IndexOf("Process", StringComparison.Ordinal) >= 0 && st.Msg[i].IndexOf("terminated with exitcode: 1603", StringComparison.Ordinal) >= 0) { entry = i; break; }
            if (entry < 0) return null;
            SelectEntry(entry);
            Explanation x = ExplainEntry(entry);
            ExplainForm f = new ExplainForm(theme, x, st.Msg[entry]);
            f.Size = new Size(Math.Min(Dpi.S(780), Width - Dpi.S(60)), Math.Min(Dpi.S(660), Height - Dpi.S(40)));
            return f;
        }
    }
}
