namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // What a screen reader sees of a control TrackVice paints itself: its role, state and value, and for a row of
    // choices (tabs, segments, settings subjects, themes) each choice as an item that can be selected.
    public sealed class PaintedAccessible : Control.ControlAccessibleObject
    {
        readonly Control owner;
        readonly AccessibleRole role;
        public Func<AccessibleStates> States;
        public Func<string> ValueText;
        public MethodInvoker Act;
        public string ActName = "Press";
        public Func<int> Count;
        public Func<int, string> ItemName;
        public Func<int, Rectangle> ItemBounds;
        public Func<int, bool> ItemSelected;
        public Action<int> Pick;
        public AccessibleRole ItemRole = AccessibleRole.ListItem;
        // The item the arrow keys are on, when that is not the selected one (null: the selected item has the focus).
        public Func<int> FocusedItem;

        public PaintedAccessible(Control owner, AccessibleRole role) : base(owner)
        {
            this.owner = owner;
            this.role = role;
        }

        public override AccessibleRole Role
        {
            get { return owner.AccessibleRole != AccessibleRole.Default ? owner.AccessibleRole : role; }
        }

        public override AccessibleStates State
        {
            get
            {
                AccessibleStates s = base.State;
                try { if (States != null) s |= States(); }
                catch (Exception) { }
                return s;
            }
        }

        public override string Value
        {
            get
            {
                try { if (ValueText != null) return ValueText(); }
                catch (Exception) { }
                return base.Value;
            }
            set { base.Value = value; }
        }

        public override string DefaultAction
        {
            get { return Act != null ? ActName : base.DefaultAction; }
        }

        public override void DoDefaultAction()
        {
            if (Act != null) Safe.Run(delegate { Act(); });
            else base.DoDefaultAction();
        }

        int Items
        {
            get
            {
                try { return Count != null ? Count() : -1; }
                catch (Exception) { return 0; }
            }
        }

        bool HasFocus(int i, bool on)
        {
            if (FocusedItem == null) return on;
            try { return FocusedItem() == i; }
            catch (Exception) { return on; }
        }

        public override AccessibleObject GetFocused()
        {
            if (FocusedItem == null || !owner.Focused) return base.GetFocused();
            int i;
            try { i = FocusedItem(); }
            catch (Exception) { return base.GetFocused(); }
            return i >= 0 && i < Items ? new Item(this, i) : base.GetFocused();
        }

        public override int GetChildCount()
        {
            return Count != null ? Items : base.GetChildCount();
        }

        public override AccessibleObject GetChild(int index)
        {
            if (Count == null) return base.GetChild(index);
            return index >= 0 && index < Items ? new Item(this, index) : null;
        }

        sealed class Item : AccessibleObject
        {
            readonly PaintedAccessible list;
            readonly int i;

            public Item(PaintedAccessible list, int i)
            {
                this.list = list;
                this.i = i;
            }

            bool On
            {
                get
                {
                    try { return list.ItemSelected != null && list.ItemSelected(i); }
                    catch (Exception) { return false; }
                }
            }

            public override string Name
            {
                get
                {
                    try { return list.ItemName != null ? list.ItemName(i) : ""; }
                    catch (Exception) { return ""; }
                }
                set { }
            }

            public override AccessibleRole Role { get { return list.ItemRole; } }
            public override AccessibleObject Parent { get { return list; } }

            public override AccessibleStates State
            {
                get
                {
                    AccessibleStates s = AccessibleStates.Selectable | AccessibleStates.Focusable;
                    if (On) s |= list.ItemRole == AccessibleRole.RadioButton || list.ItemRole == AccessibleRole.CheckButton ? AccessibleStates.Checked : AccessibleStates.Selected;
                    if (list.owner.Focused && list.HasFocus(i, On)) s |= AccessibleStates.Focused;
                    return s;
                }
            }

            public override Rectangle Bounds
            {
                get
                {
                    try { return list.ItemBounds != null && list.owner.IsHandleCreated ? list.owner.RectangleToScreen(list.ItemBounds(i)) : Rectangle.Empty; }
                    catch (Exception) { return Rectangle.Empty; }
                }
            }

            public override string DefaultAction { get { return "Select"; } }

            public override void DoDefaultAction()
            {
                if (list.Pick != null) Safe.Run(delegate { list.Pick(i); });
            }

            public override void Select(AccessibleSelection flags)
            {
                if ((flags & (AccessibleSelection.TakeSelection | AccessibleSelection.AddSelection)) != 0) DoDefaultAction();
                if ((flags & AccessibleSelection.TakeFocus) != 0) list.owner.Focus();
            }
        }
    }

    // The sidebar of the new layout: the places, then the tools, and at the bottom Settings, Help and Fold.
    public sealed class ShellSidebar : FlatControl
    {
        sealed class Item
        {
            public string Id, Label, Key;
            public Glyph Glyph;
            // 0 the places, 1 the tools, 2 the bottom.
            public int Zone;
        }

        static Item I(string id, string label, Glyph glyph, int zone, string key)
        {
            Item i = new Item();
            i.Id = id;
            i.Label = label;
            i.Glyph = glyph;
            i.Zone = zone;
            i.Key = key;
            return i;
        }

        static readonly Item[] items =
        {
            I(ShellPlaces.Home, "Home", Glyph.Home, 0, "Alt+1"),
            I(ShellPlaces.Logs, "Logs", Glyph.Rows, 0, "Alt+2"),
            I(ShellPlaces.Findings, "Findings", Glyph.Warning, 0, "Alt+3"),
            I(ShellPlaces.Views, "Views", Glyph.Text, 0, "Alt+4"),
            I(ShellPlaces.Browse, "Browse", Glyph.Browse, 0, "Alt+5"),
            I(ShellPlaces.Recent, "Recent", Glyph.Recent, 0, "Alt+6"),
            I(ShellTools.Follow, "Follow", Glyph.Follow, 1, "Ctrl+I"),
            I(ShellTools.Compare, "Compare", Glyph.Merge, 1, null),
            I(ShellTools.Collect, "Collect", Glyph.Save, 1, null),
            I(ShellTools.Lookup, "Lookup", Glyph.Lookup, 1, "Ctrl+L"),
            I(ShellTools.Tools, "Tools", Glyph.More, 1, null),
            I(ShellPlaces.Settings, "Settings", Glyph.Gear, 2, "Ctrl+,"),
            I(ShellTools.Help, "Help", Glyph.Help, 2, "F1"),
            I(ShellTools.Fold, "Fold to icons", Glyph.Back, 2, "Ctrl+B")
        };

        public static int OpenWidth { get { return Dpi.S(200); } }
        public static int FoldedWidth { get { return Dpi.S(56); } }

        readonly ToolTip tip = new ToolTip();
        string selected = ShellPlaces.Home;
        int hotRow = -1, cursor, rowH;
        bool folded, toolsCollapsed;
        // What the rows say besides their names.
        string logsSub = "";
        int errors, findingCount, findingTone = 3;
        bool logsOn, findingsOn;
        public event Action<string> Picked;

        public ShellSidebar()
        {
            TabStop = true;
            Cursor = Cursors.Hand;
            AccessibleName = "Main";
            Dock = DockStyle.Left;
            Width = OpenWidth;
            rowH = Dpi.S(40);
        }

        public bool Folded
        {
            get { return folded; }
            set
            {
                if (folded == value && Width == (value ? FoldedWidth : OpenWidth)) return;
                folded = value;
                Width = folded ? FoldedWidth : OpenWidth;
                Invalidate();
            }
        }

        public string Selected
        {
            get { return selected; }
            set { if (selected == value) return; selected = value; Invalidate(); }
        }

        public bool ToolsCollapsed { get { return toolsCollapsed; } }
        public int RowHeight { get { return rowH; } }

        // What the Logs and Findings rows show: the files (or Reading...), the errors, the findings and their tone
        // (2 red, 1 amber, 3 grey). Both rows are greyed out while nothing is open.
        public void SetBadges(bool hasLogs, string sub, int errorCount, int findings, int tone, bool findingsAvailable)
        {
            sub = sub ?? "";
            if (logsOn == hasLogs && logsSub == sub && errors == errorCount && findingCount == findings && findingTone == tone && findingsOn == findingsAvailable) return;
            logsOn = hasLogs;
            logsSub = sub;
            errors = errorCount;
            findingCount = findings;
            findingTone = tone;
            findingsOn = findingsAvailable;
            Invalidate();
        }

        // Rows that are tall enough for 10 rows, or 34 px rows, or a Tools row for the four tools.
        public void FitHeight()
        {
            int h;
            bool collapse;
            SidebarFit.Fit(Height, Dpi.Scale, out h, out collapse);
            if (h == rowH && collapse == toolsCollapsed) return;
            rowH = h;
            toolsCollapsed = collapse;
            Invalidate();
        }

        List<Item> Shown()
        {
            List<Item> l = new List<Item>();
            foreach (Item i in items)
            {
                if (i.Id == ShellTools.Tools) { if (toolsCollapsed) l.Add(i); continue; }
                if (i.Zone == 1 && toolsCollapsed) continue;
                l.Add(i);
            }
            return l;
        }

        int FirstTop { get { return Dpi.S(14) + Dpi.S(28) + Dpi.S(14); } }

        int LabelGap { get { return Dpi.S(26); } }

        Rectangle RowRect(List<Item> list, int i)
        {
            int top;
            if (list[i].Zone == 2)
            {
                int n = 0, first = 0;
                for (int k = 0; k < list.Count; k++) if (list[k].Zone == 2) { if (n == 0) first = k; n++; }
                top = Height - Dpi.S(10) - (n - (i - first)) * rowH;
            }
            else
            {
                int rowsBefore = i, gap = 0;
                bool toolsStart = false;
                for (int k = 0; k <= i; k++) if (list[k].Zone == 1) toolsStart = true;
                if (toolsStart && !toolsCollapsed) gap = LabelGap;
                else if (toolsStart && toolsCollapsed) gap = Dpi.S(8);
                top = FirstTop + rowsBefore * rowH + gap;
            }
            return new Rectangle(Dpi.S(8), top, Math.Max(0, Width - Dpi.S(16)), rowH - Dpi.S(4));
        }

        public Rectangle BoundsOf(string id)
        {
            List<Item> list = Shown();
            for (int i = 0; i < list.Count; i++) if (list[i].Id == id) return RowRect(list, i);
            return Rectangle.Empty;
        }

        int IndexAt(List<Item> list, Point p)
        {
            for (int i = 0; i < list.Count; i++) if (RowRect(list, i).Contains(p)) return i;
            return -1;
        }

        int SelectedIndex(List<Item> list)
        {
            for (int i = 0; i < list.Count; i++) if (list[i].Id == selected) return i;
            return -1;
        }

        bool Disabled(Item it)
        {
            return (it.Id == ShellPlaces.Logs && !logsOn) || (it.Id == ShellPlaces.Findings && !findingsOn);
        }

        string LabelOf(Item it)
        {
            return it.Id == ShellTools.Fold && folded ? "Unfold" : it.Label;
        }

        string TipOf(Item it)
        {
            if (it.Id == ShellPlaces.Logs && !logsOn) return "Logs: open some logs first";
            if (it.Id == ShellPlaces.Findings && !findingsOn) return "Findings: open some logs first, and keep Look for known problems on";
            string t = LabelOf(it);
            if (it.Id == ShellPlaces.Logs && logsOn && logsSub.Length > 0) t += ": " + logsSub;
            return it.Key != null ? t + " (" + it.Key + ")" : t;
        }

        void Pick(int i)
        {
            List<Item> list = Shown();
            if (i < 0 || i >= list.Count) return;
            cursor = i;
            if (Picked != null) Picked(list[i].Id);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.List);
            a.Count = delegate { return Shown().Count; };
            a.ItemName = delegate (int i) { List<Item> l = Shown(); return i < l.Count ? LabelOf(l[i]) : ""; };
            a.ItemBounds = delegate (int i) { List<Item> l = Shown(); return i < l.Count ? RowRect(l, i) : Rectangle.Empty; };
            a.ItemSelected = delegate (int i) { List<Item> l = Shown(); return i < l.Count && l[i].Id == selected; };
            a.Pick = Pick;
            a.FocusedItem = delegate { return cursor; };
            a.ValueText = delegate { List<Item> l = Shown(); int i = SelectedIndex(l); return i >= 0 ? l[i].Label : ""; };
            return a;
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            FitHeight();
            Invalidate();
        }

        static string Count(int n)
        {
            return n > 99 ? "99+" : n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        // A small pill with a count at the right of a row. Gives its width.
        int Pill(Graphics g, Rectangle r, string text, Color fill, Color fg)
        {
            int tw = Draw.Measure(text, Fonts.SmallSemibold).Width;
            int w = Math.Max(Dpi.S(22), tw + Dpi.S(12)), h = Dpi.S(18);
            Rectangle pr = new Rectangle(r.Right - Dpi.S(10) - w, r.Y + (r.Height - h) / 2, w, h);
            Draw.Fill(g, pr, h / 2f, fill);
            Draw.Text(g, text, Fonts.SmallSemibold, pr, fg, Draw.Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            return w + Dpi.S(14);
        }

        Color ToneColor(int tone)
        {
            return tone == 2 ? T.ErrFg : tone == 1 ? T.WarnFg : T.Accent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(T.Bg);
            using (Pen p = new Pen(T.Divider)) g.DrawLine(p, Width - 1, 0, Width - 1, Height);
            RectangleF mark = new RectangleF(folded ? (FoldedWidth - Dpi.S(28)) / 2f : Dpi.S(20), Dpi.S(14), Dpi.S(28), Dpi.S(28));
            Draw.AppMark(g, mark, T);
            if (!folded) Draw.Text(g, "LogVice", Fonts.Title, new Rectangle((int)mark.Right + Dpi.S(10), (int)mark.Y - Dpi.S(2), Width - (int)mark.Right - Dpi.S(16), (int)mark.Height + Dpi.S(4)), T.Text, Draw.Line);
            List<Item> list = Shown();
            for (int i = 0; i < list.Count; i++)
            {
                Item it = list[i];
                Rectangle r = RowRect(list, i);
                if (i > 0 && list[i - 1].Zone == 0 && it.Zone == 1)
                {
                    int ly = r.Y - (toolsCollapsed ? Dpi.S(6) : LabelGap);
                    if (folded || toolsCollapsed)
                    {
                        using (Pen p = new Pen(T.Divider)) g.DrawLine(p, r.X + Dpi.S(10), r.Y - Dpi.S(toolsCollapsed ? 5 : 12), r.Right - Dpi.S(10), r.Y - Dpi.S(toolsCollapsed ? 5 : 12));
                    }
                    else Draw.Text(g, "TOOLS", Fonts.SmallSemibold, new Rectangle(r.X + Dpi.S(14), ly + Dpi.S(4), r.Width - Dpi.S(14), LabelGap - Dpi.S(6)), T.Text3, Draw.Line);
                }
                bool sel = it.Id == selected;
                bool off = Disabled(it);
                if (sel)
                {
                    Draw.Fill(g, r, Dpi.F(8), Theme.Mix(T.Bg, T.Accent, T.IsDark ? 0.22f : 0.13f));
                    Draw.Fill(g, new RectangleF(r.X, r.Y + Dpi.S(10), Dpi.S(3), r.Height - Dpi.S(20)), 1.5f, T.Accent);
                }
                else if (i == hotRow && !off) Draw.Fill(g, r, Dpi.F(8), Theme.Over(T.Bg, T.Hover));
                Color fg = off ? T.Text3 : sel ? T.Text : T.Text2;
                Font f = sel ? Fonts.UiSemibold : Fonts.Ui;
                string label = LabelOf(it);
                bool fold = it.Id == ShellTools.Fold;
                int gs = Dpi.S(18);
                if (folded)
                {
                    if (fold) Draw.Icon(g, Glyph.Forward, new RectangleF(r.X + (r.Width - gs) / 2f, r.Y + (r.Height - gs) / 2f, gs, gs), T.Text3);
                    else Draw.Icon(g, it.Glyph, new RectangleF(r.X + (r.Width - gs) / 2f, r.Y + (r.Height - gs) / 2f, gs, gs), sel ? T.Accent : fg);
                    int d = Dpi.S(7);
                    if (it.Id == ShellPlaces.Logs && logsOn && errors > 0) Draw.Fill(g, new RectangleF(r.Right - Dpi.S(12) - d, r.Y + Dpi.S(6), d, d), d / 2f, T.ErrFg);
                    else if (it.Id == ShellPlaces.Findings && findingsOn && findingCount > 0) Draw.Fill(g, new RectangleF(r.Right - Dpi.S(12) - d, r.Y + Dpi.S(6), d, d), d / 2f, ToneColor(findingTone));
                }
                else
                {
                    int x = r.X + Dpi.S(14);
                    Draw.Icon(g, fold ? Glyph.Back : it.Glyph, new RectangleF(x - Dpi.S(2), r.Y + (r.Height - gs) / 2f, gs, gs), fold ? T.Text3 : sel ? T.Accent : fg);
                    x += Dpi.S(28);
                    int right = r.Right - Dpi.S(8);
                    if (it.Id == ShellPlaces.Logs && logsOn && errors > 0) right -= Pill(g, r, Count(errors), T.ErrFg, T.OnSeverity);
                    else if (it.Id == ShellPlaces.Findings && findingsOn && findingCount > 0) right -= Pill(g, r, Count(findingCount), ToneColor(findingTone), findingTone == 2 || findingTone == 1 ? T.OnSeverity : T.OnAccent);
                    bool sub = it.Id == ShellPlaces.Logs && logsOn && logsSub.Length > 0 && r.Height >= Dpi.S(34);
                    if (sub)
                    {
                        int h = r.Height / 2 + Dpi.S(2);
                        Draw.Text(g, label, f, new Rectangle(x, r.Y + Dpi.S(1), right - x, h), fg, Draw.Line);
                        Draw.Text(g, logsSub, Fonts.Small, new Rectangle(x, r.Y + h - Dpi.S(2), right - x, r.Height - h), T.Text3, Draw.Line);
                    }
                    else Draw.Text(g, label, f, new Rectangle(x, r.Y, Math.Max(0, right - x), r.Height), fold ? T.Text3 : fg, Draw.Line);
                }
            }
            int si = cursor;
            if (Focused && ShowFocusCues && si >= 0 && si < list.Count) Draw.Stroke(g, RowRect(list, si), Dpi.F(8), T.Text, 2f);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            List<Item> list = Shown();
            int i = IndexAt(list, e.Location);
            if (i != hotRow)
            {
                hotRow = i;
                Invalidate();
                tip.SetToolTip(this, i >= 0 && (folded || Disabled(list[i]) || list[i].Key != null) ? TipOf(list[i]) : null);
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotRow = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            Pick(IndexAt(Shown(), e.Location));
            base.OnMouseClick(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            Keys k = keyData & Keys.KeyCode;
            return k == Keys.Up || k == Keys.Down || k == Keys.Enter || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { MoveCursor(-1); e.Handled = true; }
            else if (e.KeyCode == Keys.Down) { MoveCursor(1); e.Handled = true; }
            else if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { Pick(cursor); e.Handled = true; }
            base.OnKeyDown(e);
        }

        // The arrow keys move the cursor; a screen reader hears the item it is on.
        void MoveCursor(int d)
        {
            cursor = Math.Max(0, Math.Min(Shown().Count - 1, cursor + d));
            Invalidate();
            if (IsHandleCreated) AccessibilityNotifyClients(AccessibleEvents.Focus, cursor);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            int s = SelectedIndex(Shown());
            if (s >= 0) cursor = s;
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }

    // The open logs as a path in the top bar: computer, folder, files. A click goes there.
    public sealed class ShellCrumb : FlatControl
    {
        List<CrumbPart> parts = new List<CrumbPart>();
        readonly List<Rectangle> rects = new List<Rectangle>();
        int hotPart = -1;
        public event Action<CrumbPart, Rectangle> PartClicked;

        public ShellCrumb()
        {
            TabStop = true;
            Height = Dpi.S(32);
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "Open logs";
        }

        public List<CrumbPart> Parts
        {
            get { return parts; }
        }

        public void SetParts(List<CrumbPart> list)
        {
            parts = list ?? new List<CrumbPart>();
            AccessibleDefaultActionDescription = "Show the open logs";
            Invalidate();
        }

        public string AllText
        {
            get { return Breadcrumb.Text(parts); }
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            PaintedAccessible a = new PaintedAccessible(this, AccessibleRole.PushButton);
            a.ValueText = delegate { return AllText; };
            return a;
        }

        bool Clickable(CrumbPart p)
        {
            return p.Kind == "pc" || p.Kind == "folder" || p.Kind == "files";
        }

        int SepW { get { return Dpi.S(18); } }

        int Natural(CrumbPart p, bool last)
        {
            int w = TextRenderer.MeasureText(p.Text, last ? Fonts.UiSemibold : Fonts.Ui, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width + Dpi.S(8);
            if (p.Kind == "files") w += Dpi.S(16);
            return w;
        }

        void Measure()
        {
            rects.Clear();
            int n = parts.Count;
            if (n == 0) return;
            int[] w = new int[n];
            int total = (n - 1) * SepW;
            for (int i = 0; i < n; i++) { w[i] = Natural(parts[i], i == n - 1); total += w[i]; }
            int excess = total - Width;
            int minW = Dpi.S(36);
            // The left parts lose text first.
            for (int i = 0; i < n - 1 && excess > 0; i++)
            {
                int take = Math.Min(excess, Math.Max(0, w[i] - minW));
                w[i] -= take;
                excess -= take;
            }
            if (excess > 0) w[n - 1] = Math.Max(Dpi.S(48), w[n - 1] - excess);
            int x = 0;
            for (int i = 0; i < n; i++)
            {
                rects.Add(new Rectangle(x, 0, w[i], Height));
                x += w[i] + SepW;
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Invalidate();
        }

        int PartAt(Point p)
        {
            for (int i = 0; i < rects.Count && i < parts.Count; i++) if (Clickable(parts[i]) && rects[i].Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = PartAt(e.Location);
            if (i != hotPart) { hotPart = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotPart = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = PartAt(e.Location);
            if (i >= 0 && PartClicked != null) PartClicked(parts[i], rects[i]);
            base.OnMouseClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space || e.KeyCode == Keys.Down) && parts.Count > 0)
            {
                Measure();
                int last = parts.Count - 1;
                if (last < rects.Count && Clickable(parts[last]) && PartClicked != null) PartClicked(parts[last], rects[last]);
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            Measure();
            int n = parts.Count;
            TextFormatFlags one = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.Left;
            for (int i = 0; i < n && i < rects.Count; i++)
            {
                CrumbPart p = parts[i];
                bool last = i == n - 1;
                Rectangle r = rects[i];
                bool none = p.Kind == "none";
                Color fg = none ? T.Text3 : last ? T.Text : T.Text2;
                Font f = last && !none ? Fonts.UiSemibold : Fonts.Ui;
                bool hotp = i == hotPart;
                if (hotp) fg = T.Text;
                int textW = r.Width - Dpi.S(4) - (p.Kind == "files" ? Dpi.S(16) : 0);
                Rectangle tr = new Rectangle(r.X + Dpi.S(2), r.Y, Math.Max(0, textW), r.Height);
                TextRenderer.DrawText(g, p.Text, hotp ? Underlined(f) : f, tr, fg, one);
                if (p.Kind == "files") Draw.Icon(g, Glyph.Chevron, new RectangleF(r.Right - Dpi.S(14), (Height - Dpi.S(10)) / 2f, Dpi.S(10), Dpi.S(10)), T.Text3);
                if (!last)
                {
                    int sx = r.Right + (SepW - Dpi.S(8)) / 2;
                    Draw.Text(g, "\u203A", Fonts.Ui, new Rectangle(r.Right, 0, SepW, Height), T.Text3, Draw.Line | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
                    if (sx < 0) sx = 0;
                }
            }
            if (Focused && ShowFocusCues) Draw.Stroke(g, new RectangleF(0.5f, 1.5f, Width - 1.5f, Height - 3f), Dpi.F(5), T.Accent, 1.5f);
        }

        Font underline;

        Font Underlined(Font f)
        {
            if (underline != null && underline.Name == f.Name && underline.Size == f.Size) return underline;
            if (underline != null) underline.Dispose();
            underline = new Font(f, f.Style | FontStyle.Underline);
            return underline;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && underline != null) underline.Dispose();
            base.Dispose(disposing);
        }
    }

    // The one search of the new layout. A click, Enter, Space or a typed letter opens the command palette.
    public sealed class ShellSearchBox : FlatControl
    {
        public const string Label = "Search logs and commands";
        public const string KeyHint = "Ctrl K";
        // The text to start the palette with: empty, or the letter that was typed.
        public event Action<string> OpenRequested;

        public ShellSearchBox()
        {
            Height = Dpi.S(30);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            AccessibleName = "Search logs and commands (Ctrl+K)";
        }

        static int KeyWidth
        {
            get { return TextRenderer.MeasureText(KeyHint, Fonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width + Dpi.S(12); }
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Raise("");
        }

        void Raise(string text)
        {
            if (OpenRequested != null) OpenRequested(text);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Raise(""); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            if (!char.IsControl(e.KeyChar) && e.KeyChar != ' ')
            {
                Raise(e.KeyChar.ToString());
                e.Handled = true;
            }
            base.OnKeyPress(e);
        }

        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : T.Bg);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            bool focus = Focused && ShowFocusCues;
            Draw.Fill(g, r, Dpi.F(8), down ? T.Pressed : hover ? Theme.Over(T.Field, T.Hover) : T.Field);
            Draw.Stroke(g, r, Dpi.F(8), focus ? T.Accent : hover ? T.Text3 : T.FieldStroke, focus ? 1.5f : 1f);
            int gs = Dpi.S(14);
            Draw.Icon(g, Glyph.Search, new RectangleF(Dpi.S(10), (Height - gs) / 2f, gs, gs), hover ? T.Text2 : T.Text3);
            bool keys = Width >= Dpi.S(190);
            int kw = keys ? KeyWidth : 0;
            if (Width >= Dpi.S(96))
            {
                string label = Width >= Dpi.S(230) ? Label : "Search";
                TextRenderer.DrawText(g, label, Fonts.Small, new Rectangle(Dpi.S(30), 0, Math.Max(0, Width - Dpi.S(30) - kw - Dpi.S(16)), Height), T.Text3, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
            if (keys)
            {
                RectangleF k = new RectangleF(Width - kw - Dpi.S(7) + 0.5f, Height / 2f - Dpi.S(9) + 0.5f, kw - 1f, Dpi.S(18) - 1f);
                Draw.Stroke(g, k, Dpi.F(5), T.Divider, 1f);
                TextRenderer.DrawText(g, KeyHint, Fonts.Small, Rectangle.Round(k), T.Text3, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            }
        }
    }

    // The bar over every page of the new layout: Back and Forward, Open, the open logs, the search, Live, Watch, Save, Theme.
    public sealed class ShellTopBar : Panel, IThemed
    {
        public readonly FlatButton Back = new FlatButton("", Glyph.Back);
        public readonly FlatButton Forward = new FlatButton("", Glyph.Forward);
        public readonly FlatButton OpenButton = new FlatButton("Open", Glyph.Open);
        public readonly FlatButton Stop = new FlatButton("Stop", Glyph.Stop);
        public readonly FlatButton Live = new FlatButton("Live", Glyph.Live);
        public readonly FlatButton Watch = new FlatButton("Watch", Glyph.Watch);
        public readonly FlatButton Save = new FlatButton("Save", Glyph.Save);
        public readonly FlatButton ThemeButton = new FlatButton("", Glyph.Palette);
        public readonly ShellCrumb Crumb = new ShellCrumb();
        public readonly ShellSearchBox Search = new ShellSearchBox();
        readonly ToolTip tip = new ToolTip();
        Theme theme = Theme.Light();
        int mode;
        bool stopWanted, placing;

        public ShellTopBar()
        {
            Dock = DockStyle.Top;
            Height = Dpi.S(48);
            Visible = false;
            DoubleBuffered = true;
            AccessibleName = "Top bar";
            foreach (FlatButton b in new FlatButton[] { Back, Forward, OpenButton, Stop, Live, Watch, Save, ThemeButton }) { b.Compact = true; b.AutoWidth(); }
            OpenButton.Trailing = Glyph.Chevron;
            Save.Trailing = Glyph.Chevron;
            Live.LiveDot = true;
            Stop.Outline = true;
            Stop.Visible = false;
            Back.AccessibleName = "Back";
            Forward.AccessibleName = "Forward";
            ThemeButton.AccessibleName = "Theme";
            tip.SetToolTip(Back, "Back (Alt+Left, or the mouse back button)");
            tip.SetToolTip(Forward, "Forward (Alt+Right)");
            tip.SetToolTip(OpenButton, "Open log files (Ctrl+O), merge more in, open a recent file or look around with made-up logs");
            tip.SetToolTip(Stop, "Stop reading and show what has been read so far");
            tip.SetToolTip(Live, "Follow the files as new lines are written, or pause");
            tip.SetToolTip(Watch, "A small window that follows the open logs live, with alerts for new errors (Ctrl+Shift+W)");
            tip.SetToolTip(Save, "Save the open logs and filters as a session (Ctrl+S), copy rows for a ticket, or export the rows shown");
            Controls.Add(Back);
            Controls.Add(Forward);
            Controls.Add(OpenButton);
            Controls.Add(Crumb);
            Controls.Add(Search);
            Controls.Add(Stop);
            Controls.Add(Live);
            Controls.Add(Watch);
            Controls.Add(Save);
            Controls.Add(ThemeButton);
            Place();
        }

        public void SetTheme(string name)
        {
            tip.SetToolTip(ThemeButton, "Theme: " + name + ". Click for the next one.");
        }

        public void SetCrumb(List<CrumbPart> parts)
        {
            Crumb.SetParts(parts);
            Place();
        }

        // Stop is only there while LogVice reads.
        public void SetStop(bool on)
        {
            if (stopWanted == on) return;
            stopWanted = on;
            Place();
        }

        // Live and Watch follow the buttons of the classic header.
        public void SetLive(bool on, bool paused)
        {
            string text = mode == TopBarFit.Full ? (on ? "Live" : "Paused") : "";
            if (Live.Checked != on) Live.Checked = on;
            if (Live.Text != text) Live.Text = text;
            Live.Invalidate();
            Place();
        }

        public void SetWatch(bool on)
        {
            if (Watch.Checked != on) Watch.Checked = on;
            Watch.Invalidate();
        }

        public int Mode { get { return mode; } }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Place();
        }

        void SetText(FlatButton b, string text)
        {
            if (b.Text == text) return;
            b.Text = text;
            b.AutoWidth();
        }

        // Left: Back, Forward, Open. Right: Stop, Live, Watch, Save, Theme. Between: the logs and the search.
        public void Place()
        {
            if (placing || Search == null || Width <= 0) return;
            placing = true;
            try
            {
                mode = TopBarFit.Mode(Width, Dpi.Scale);
                bool full = mode == TopBarFit.Full;
                SetText(OpenButton, full ? "Open" : "");
                SetText(Watch, full ? "Watch" : "");
                SetText(Save, full ? "Save" : "");
                SetText(Live, full ? (Live.Checked ? "Live" : "Paused") : "");
                Stop.Visible = stopWanted;
                int pad = Dpi.S(16), gap = Dpi.S(8);
                int x = pad;
                Back.Location = new Point(x, (Height - Back.Height) / 2);
                x = Back.Right + Dpi.S(2);
                Forward.Location = new Point(x, (Height - Forward.Height) / 2);
                x = Forward.Right + gap;
                OpenButton.Location = new Point(x, (Height - OpenButton.Height) / 2);
                x = OpenButton.Right + gap + Dpi.S(4);
                int right = Width - pad;
                ThemeButton.Location = new Point(right - ThemeButton.Width, (Height - ThemeButton.Height) / 2);
                right = ThemeButton.Left - Dpi.S(2);
                FlatButton[] tail = { Save, Watch, Live, Stop };
                foreach (FlatButton b in tail)
                {
                    if (!b.Visible) continue;
                    b.Location = new Point(right - b.Width, (Height - b.Height) / 2);
                    right = b.Left - Dpi.S(2);
                }
                right -= gap;
                int room = right - x;
                int sw, cw;
                bool crumb = mode != TopBarFit.Tight;
                if (!crumb) { sw = Math.Max(Dpi.S(100), Math.Min(Dpi.S(140), room)); cw = 0; }
                else
                {
                    sw = Math.Max(Dpi.S(160), Math.Min(Dpi.S(420), (int)(room * 0.4)));
                    cw = Math.Max(0, room - sw - gap);
                    if (cw < Dpi.S(90)) { sw = Math.Max(Dpi.S(100), room); cw = 0; crumb = false; }
                }
                Crumb.Visible = crumb;
                if (crumb) Crumb.SetBounds(x, (Height - Crumb.Height) / 2, cw, Crumb.Height);
                Search.SetBounds(right - sw, (Height - Search.Height) / 2, sw, Search.Height);
                Invalidate();
            }
            finally { placing = false; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(theme.Bg);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Bg;
            ForeColor = t.Text;
            foreach (Control c in Controls) { IThemed th = c as IThemed; if (th != null) th.ApplyTheme(t); }
            Place();
            Invalidate(true);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
