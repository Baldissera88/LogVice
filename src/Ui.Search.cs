namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Drawing2D;
    using System.Windows.Forms;

    // The drop-down under the search box of the top bar: what is typed, as a find, a filter, a code to look up, a command,
    // a view, a recent log or a setting. The text box is the top bar's. This control only shows the lines, so the focus
    // never leaves the box: Up and Down, Enter and Esc come from the box through the Search* methods of the window.
    public sealed class SearchDropDown : FlatControl
    {
        sealed class Line
        {
            public bool Header;
            public string Text;
            public CommandEntry E;
            public Rectangle R;
        }

        public event Action<CommandEntry> Chosen;
        public event EventHandler RegexToggled;
        readonly List<Line> lines = new List<Line>();
        string query = "";
        int selected = -1;
        bool regex;
        Rectangle regexRect = Rectangle.Empty;
        Point lastMouse = new Point(-1, -1);
        int bodyH;

        int RowH { get { return Dpi.S(34); } }
        int HeadH { get { return Dpi.S(28); } }
        int FootH { get { return Dpi.S(36); } }
        int Pad { get { return Dpi.S(8); } }

        public SearchDropDown()
        {
            Visible = false;
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            AccessibleName = "Search results";
            AccessibleRole = AccessibleRole.List;
        }

        public bool IsOpen
        {
            get { return Visible; }
        }

        public bool Regex
        {
            get { return regex; }
            set { if (regex == value) return; regex = value; Invalidate(); }
        }

        public CommandEntry Current
        {
            get { return selected >= 0 && selected < lines.Count ? lines[selected].E : null; }
        }

        public int Count
        {
            get
            {
                int n = 0;
                foreach (Line l in lines) if (l.E != null) n++;
                return n;
            }
        }

        // The lines for what is typed. The first line of the best group is selected.
        public void SetEntries(List<CommandEntry> rows, string text, int width)
        {
            query = text ?? "";
            CommandEntry keep = Current;
            lines.Clear();
            string group = null;
            int y = Dpi.S(6);
            foreach (CommandEntry e in rows)
            {
                if (e.Group != group)
                {
                    group = e.Group;
                    Line h = new Line();
                    h.Header = true;
                    h.Text = (e.GroupLabel ?? group).ToUpperInvariant();
                    h.R = new Rectangle(0, y, width, HeadH);
                    lines.Add(h);
                    y += HeadH;
                }
                Line l = new Line();
                l.E = e;
                l.R = new Rectangle(Pad, y, width - Pad * 2, RowH);
                lines.Add(l);
                y += RowH;
            }
            if (rows.Count == 0) y += Dpi.S(64);
            selected = -1;
            if (query.Trim().Length == 0)
                for (int i = 0; i < lines.Count; i++) if (lines[i].E != null && lines[i].E == keep) selected = i;
            if (selected < 0) Step(1, -1);
            bodyH = y + Dpi.S(6);
            Width = width;
            Height = bodyH + FootH;
            Invalidate();
        }

        void Step(int dir, int from)
        {
            int n = lines.Count;
            if (n == 0) { selected = -1; return; }
            int i = from;
            for (int k = 0; k < n; k++)
            {
                i = ((i + dir) % n + n) % n;
                if (lines[i].E != null) { selected = i; Invalidate(); return; }
            }
            selected = -1;
        }

        public void MoveBy(int dir)
        {
            Step(dir, selected < 0 && dir < 0 ? 0 : selected);
        }

        public void ToggleRegex()
        {
            regex = !regex;
            Invalidate();
            if (RegexToggled != null) RegexToggled(this, EventArgs.Empty);
        }

        int LineAt(Point p)
        {
            for (int i = 0; i < lines.Count; i++) if (lines[i].E != null && lines[i].R.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool first = lastMouse.X < 0;
            bool moved = !first && e.Location != lastMouse;
            lastMouse = e.Location;
            int i = LineAt(e.Location);
            if (moved && i >= 0 && i != selected) { selected = i; Invalidate(); }
            Cursor = i >= 0 || regexRect.Contains(e.Location) ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !Visible) return;
            if (regexRect.Contains(e.Location)) { ToggleRegex(); return; }
            int i = LineAt(e.Location);
            if (i >= 0 && Chosen != null) Chosen(lines[i].E);
        }

        public static string Verb(CommandEntry e)
        {
            switch (e.Kind)
            {
                case SearchKind.FindText: return "find";
                case SearchKind.FilterText: case SearchKind.ExcludeText: case SearchKind.Component: case SearchKind.Thread: case SearchKind.Level: case SearchKind.Highlight: return "filter";
                case SearchKind.Code: return "look up";
            }
            return e.Group == CommandGroups.Actions || e.Group == CommandGroups.LogVice ? "run" : e.Group == CommandGroups.Settings ? "show" : "open";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF c = new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f);
            Draw.Stroke(g, c, Dpi.S(10), T.Stroke, 1f);
            TextFormatFlags one = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            for (int i = 0; i < lines.Count; i++)
            {
                Line l = lines[i];
                if (l.Header)
                {
                    TextRenderer.DrawText(g, l.Text, Fonts.SmallSemibold, new Rectangle(l.R.X + Pad + Dpi.S(12), l.R.Y + Dpi.S(6), l.R.Width - Pad * 2 - Dpi.S(24), l.R.Height - Dpi.S(6)), T.Text3, TextFormatFlags.Left | one);
                    continue;
                }
                PaintEntry(g, l.E, l.R, i == selected, one);
            }
            if (lines.Count == 0)
            {
                Rectangle none = new Rectangle(Dpi.S(20), Dpi.S(14), Width - Dpi.S(40), Dpi.S(22));
                TextRenderer.DrawText(g, "Nothing matches \u201C" + query.Trim() + "\u201D", Fonts.UiSemibold, none, T.Text2, TextFormatFlags.HorizontalCenter | one);
                none.Offset(0, Dpi.S(22));
                TextRenderer.DrawText(g, "Try a file name, a command, a view or the name of a setting.", Fonts.Small, none, T.Text3, TextFormatFlags.HorizontalCenter | one);
            }
            int fy = Height - FootH;
            using (Pen p = new Pen(T.Divider, 1f)) g.DrawLine(p, 1, fy, Width - 2, fy);
            Rectangle foot = new Rectangle(Dpi.S(14), fy, Width - Dpi.S(28), FootH);
            // The toggle at the right, the keys at the left.
            string label = "Regular expression";
            int lw = TextRenderer.MeasureText(label, Fonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            int box = Dpi.S(14);
            int tw = box + Dpi.S(8) + lw;
            regexRect = new Rectangle(foot.Right - tw - Dpi.S(6), fy + Dpi.S(4), tw + Dpi.S(12), FootH - Dpi.S(8));
            RectangleF cb = new RectangleF(foot.Right - tw + 0.5f, fy + (FootH - box) / 2f + 0.5f, box - 1f, box - 1f);
            if (regex) { Draw.Fill(g, cb, Dpi.S(3), T.Accent); }
            else Draw.Stroke(g, cb, Dpi.S(3), T.Text3, 1f);
            if (regex)
                using (Pen p = new Pen(T.Card, Dpi.F(1.6f)))
                {
                    p.StartCap = p.EndCap = LineCap.Round;
                    g.DrawLines(p, new PointF[] { new PointF(cb.X + cb.Width * 0.24f, cb.Y + cb.Height * 0.52f), new PointF(cb.X + cb.Width * 0.44f, cb.Y + cb.Height * 0.72f), new PointF(cb.X + cb.Width * 0.78f, cb.Y + cb.Height * 0.3f) });
                }
            TextRenderer.DrawText(g, label, Fonts.Small, new Rectangle(foot.Right - lw, fy, lw + 2, FootH), regex ? T.Text : T.Text2, TextFormatFlags.Left | one);
            int fx = foot.X;
            fx = FootKey(g, "\u2191\u2193", "move", fx, foot, one);
            CommandEntry cur = Current;
            fx = FootKey(g, "Enter", cur != null ? Verb(cur) : "open", fx, foot, one);
            if (Width >= Dpi.S(520)) FootKey(g, "Esc", "close", fx, foot, one);
        }

        int FootKey(Graphics g, string key, string what, int x, Rectangle foot, TextFormatFlags one)
        {
            x += KeyCap(g, key, x, foot.Y + foot.Height / 2, false) + Dpi.S(6);
            int w = TextRenderer.MeasureText(what, Fonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            TextRenderer.DrawText(g, what, Fonts.Small, new Rectangle(x, foot.Y, w + Dpi.S(2), foot.Height), T.Text3, TextFormatFlags.Left | one);
            return x + w + Dpi.S(14);
        }

        // A key in a small outlined box, from x to the right, or ending at x. Gives its width.
        int KeyCap(Graphics g, string key, int x, int cy, bool rightAligned)
        {
            int w = TextRenderer.MeasureText(key, Fonts.Small, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Dpi.S(12);
            int h = Dpi.S(18);
            if (rightAligned) x -= w;
            RectangleF k = new RectangleF(x + 0.5f, cy - h / 2 + 0.5f, w - 1f, h - 1f);
            Draw.Fill(g, k, Dpi.S(5), T.Bg);
            Draw.Stroke(g, k, Dpi.S(5), T.Divider, 1f);
            TextRenderer.DrawText(g, key, Fonts.Small, new Rectangle(x, cy - h / 2, w, h), T.Text2, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            return w;
        }

        void PaintEntry(Graphics g, CommandEntry e, Rectangle r, bool on, TextFormatFlags one)
        {
            if (on)
            {
                Draw.Fill(g, r, Dpi.S(8), T.AccentSoft);
                Draw.Fill(g, new RectangleF(r.X, r.Y + Dpi.S(9), Dpi.S(3), r.Height - Dpi.S(18)), Dpi.S(1.5f), T.Accent);
            }
            int cy = r.Y + r.Height / 2;
            int slot = Dpi.S(18), sx = r.X + Dpi.S(12);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Glyph != Glyph.None)
                Draw.Icon(g, e.Glyph, new RectangleF(sx + (slot - Dpi.S(16)) / 2f, cy - Dpi.S(8), Dpi.S(16), Dpi.S(16)), on ? T.Accent : T.Text3);
            else
            {
                int d = Dpi.S(4);
                using (SolidBrush b = new SolidBrush(on ? T.Accent : T.Text3)) g.FillEllipse(b, sx + (slot - d) / 2, cy - d / 2, d, d);
            }
            int x = sx + slot + Dpi.S(10);
            int right = r.Right - Dpi.S(12);
            if (!string.IsNullOrEmpty(e.Hint)) right -= KeyCap(g, e.Hint, right, cy, true) + Dpi.S(12);
            int room = Math.Max(0, right - x);
            int tw = Math.Min(TextRenderer.MeasureText(e.Title, Fonts.Ui, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width, room);
            TextRenderer.DrawText(g, e.Title, Fonts.Ui, new Rectangle(x, r.Y, room, r.Height), T.Text, TextFormatFlags.Left | one);
            if (!string.IsNullOrEmpty(e.Detail) && room - tw > Dpi.S(70))
                TextRenderer.DrawText(g, e.Detail, Fonts.Small, new Rectangle(x + tw + Dpi.S(10), r.Y + Dpi.S(1), room - tw - Dpi.S(10), r.Height), on ? T.Text2 : T.Text3, TextFormatFlags.Left | one);
        }
    }

    // The window's side of the search: it builds the lines from the state of the window, keeps the drop-down under the
    // box that has the focus, and does what a line says.
    public sealed partial class MainForm
    {
        SearchDropDown searchDrop;
        List<CommandEntry> searchCommands = new List<CommandEntry>();
        List<CommandEntry> searchShown = new List<CommandEntry>();
        string searchText = "";
        bool searchCommandsFirst, searchRegex;

        // The drop-down hangs under the search box of the top bar, in the coordinates of the window.
        partial void SearchAnchor(ref Rectangle bounds);

        // The search box of the top bar gets the focus.
        partial void FocusSearchBox();

        partial void SearchAnchor(ref Rectangle bounds)
        {
            if (topBar == null || !topBar.Search.Visible) return;
            try { bounds = RectangleToClient(topBar.Search.RectangleToScreen(topBar.Search.ClientRectangle)); }
            catch (Exception) { }
        }

        partial void FocusSearchBox()
        {
            if (topBar == null) return;
            if (viewKind != ViewKind.Logs && viewKind != ViewKind.Browse) ShowView(ViewKind.Logs);
            topBar.Search.FocusAndSelect();
        }

        // Opens the search as Ctrl+K does: the box gets the focus and the drop-down shows the commands first.
        void OpenSearch(bool commandsFirst)
        {
            bool had = topBar != null && topBar.Search.HasFocus;
            focusCommands = commandsFirst;
            FocusSearchBox();
            if (had) { SearchOpened(topBar.Search.Text, commandsFirst); focusCommands = false; }
        }

        void EnsureSearchDrop()
        {
            if (searchDrop != null) return;
            searchDrop = new SearchDropDown();
            searchDrop.Chosen += delegate (CommandEntry e) { ChooseSearch(e); };
            searchDrop.RegexToggled += delegate
            {
                searchRegex = searchDrop.Regex;
                SetRegexMode(searchRegex);
                RefillSearch();
            };
            searchDrop.ApplyTheme(theme);
            Controls.Add(searchDrop);
            Resize += delegate { if (searchDrop.IsOpen) PlaceSearchDrop(); };
        }

        bool SearchIsOpen
        {
            get { return searchDrop != null && searchDrop.IsOpen; }
        }

        SearchContext SearchNow()
        {
            SearchContext c = new SearchContext();
            c.LogsOpen = LogsOpen && cmp == null;
            c.Commands = searchCommands;
            c.Regex = searchRegex;
            for (int i = 0; i < st.CompNames.Count; i++)
                if (i < st.CompCount.Count && st.CompCount[i] > 0 && st.CompNames[i].Length > 0) c.Components.Add(st.CompNames[i]);
            c.Components.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (HighlightRule r in rules) if (r.On && r.Name.Length > 0) c.RuleNames.Add(r.Name);
            c.OpenSetting = delegate (SettingDef d) { OpenSettings(d.Page, d.Id); };
            return c;
        }

        partial void SearchOpened(string text, bool commandsFirst)
        {
            EnsureSearchDrop();
            Telemetry.Count("search_open");
            searchRegex = regexMode;
            searchDrop.Regex = searchRegex;
            searchCommandsFirst = commandsFirst;
            searchText = text ?? "";
            searchCommands = CommandList();
            RefillSearch();
            searchDrop.ApplyTheme(theme);
            PlaceSearchDrop();
            searchDrop.Visible = true;
            searchDrop.BringToFront();
        }

        partial void SearchTextChanged(string text)
        {
            if (!SearchIsOpen) return;
            searchText = text ?? "";
            RefillSearch();
            PlaceSearchDrop();
        }

        partial void SearchKey(Keys key, ref bool handled)
        {
            if (!SearchIsOpen) return;
            switch (key)
            {
                case Keys.Down: searchDrop.MoveBy(1); handled = true; break;
                case Keys.Up: searchDrop.MoveBy(-1); handled = true; break;
                case Keys.Enter: ChooseSearch(searchDrop.Current); handled = true; break;
                case Keys.Enter | Keys.Control:
                    {
                        CommandEntry f = searchShown.Find(delegate (CommandEntry e) { return e.Kind == SearchKind.FilterText && e.Enabled; });
                        if (f == null && searchText.Trim().Length > 0 && LogsOpen)
                        {
                            f = new CommandEntry();
                            f.Kind = SearchKind.FilterText;
                            f.Arg = searchText.Trim();
                        }
                        ChooseSearch(f);
                        handled = true;
                        break;
                    }
                case Keys.Tab: searchDrop.MoveBy(1); handled = true; break;
                case Keys.Tab | Keys.Shift: searchDrop.MoveBy(-1); handled = true; break;
                case Keys.Escape: CloseSearch(); handled = true; break;
            }
        }

        partial void SearchClosed()
        {
            if (searchDrop != null) searchDrop.Visible = false;
        }

        void CloseSearch()
        {
            if (searchDrop != null) searchDrop.Visible = false;
        }

        void RefillSearch()
        {
            int max = CommandSearch.MaxResults;
            searchShown = SearchModel.Rank(searchText, searchCommandsFirst, SearchNow(), max);
            int w = Math.Min(Dpi.S(620), Math.Max(Dpi.S(300), ClientSize.Width - Dpi.S(24)));
            searchDrop.SetEntries(searchShown, searchText, w);
        }

        void PlaceSearchDrop()
        {
            Rectangle a = Rectangle.Empty;
            Control c = ActiveControl;
            if (c != null && !c.IsDisposed && c != searchDrop)
            {
                try { a = RectangleToClient(c.RectangleToScreen(c.ClientRectangle)); } catch (Exception) { a = Rectangle.Empty; }
            }
            SearchAnchor(ref a);
            if (a.IsEmpty) a = new Rectangle(ClientSize.Width / 2 - Dpi.S(150), Dpi.S(8), Dpi.S(300), Dpi.S(32));
            int w = searchDrop.Width;
            int x = Math.Max(Dpi.S(8), Math.Min(a.Left, ClientSize.Width - w - Dpi.S(8)));
            int y = a.Bottom + Dpi.S(4);
            int room = Math.Max(Dpi.S(160), ClientSize.Height - y - Dpi.S(8));
            if (searchDrop.Height > room) searchDrop.Height = room;
            searchDrop.Location = new Point(x, y);
        }

        void ChooseSearch(CommandEntry e)
        {
            if (e == null) return;
            CloseSearch();
            Telemetry.Count("search_run");
            string typed = searchText;
            try { if (grid != null && grid.CanFocus) grid.Focus(); } catch (Exception) { }
            // After the drop-down is gone, so a window that opens does not open over it.
            BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { RunSearchEntry(e, typed); }); });
        }

        void RunSearchEntry(CommandEntry e, string typed)
        {
            switch (e.Kind)
            {
                case SearchKind.FindText: ApplyFind(e.Arg); break;
                case SearchKind.FilterText: ApplyTextFilter(e.Arg, searchRegex, false); break;
                case SearchKind.ExcludeText: ApplyTextFilter(e.Arg, searchRegex, true); break;
                case SearchKind.Component: ApplyComponentFilter(e.Arg); break;
                case SearchKind.Thread: ApplyThreadFilter(e.Number); break;
                case SearchKind.Level: ApplyLevelFilter(e.Number); break;
                case SearchKind.Highlight: ApplyHighlightFilter(e.Number); break;
                case SearchKind.Code: ShowLookup(e.Arg); break;
                default:
                    Action run = e.Tag as Action;
                    if (run != null) run();
                    break;
            }
        }

        // The top bar puts the text in its search box and gives it the focus, for --page search.
        partial void ShotSearchText(string text);

        partial void ShotSearchText(string text)
        {
            if (topBar == null) return;
            topBar.Search.SetText(text);
            topBar.Search.Focus();
        }

        // --page search: the drop-down under the search box, with --select typed in.
        void ShotSearch()
        {
            string typed = Program.Options.Select ?? "";
            shotQueue.Enqueue(delegate { ShotSearchText(typed); SearchOpened(typed, false); });
        }
    }
}
