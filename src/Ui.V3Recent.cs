namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Windows.Forms;

    // The Recent place: every log and session opened lately. Pinned entries come first, then sessions, then logs.
    public sealed class RecentPage : ScrollPage
    {
        readonly PageHead head = new PageHead();
        readonly FluentTextBox search = new FluentTextBox(Glyph.Search, "Search recent files");
        readonly FlatButton bClear = new FlatButton("Clear recent files", Glyph.Close);
        readonly Func<List<RecentEntry>> source;
        readonly List<RecentRow> rows = new List<RecentRow>();
        // The rows with the label that goes over each group.
        readonly List<string> labels = new List<string>();
        readonly List<int> labelY = new List<int>();
        string emptyText = "";
        int emptyY;
        bool checkedPaths;

        public event Action<string[]> OpenRecent, MergeIn, CompareWith;
        public event Action<RecentEntry> PinToggled, Removed;
        public event EventHandler ClearRequested;

        public RecentPage(Func<List<RecentEntry>> source)
        {
            this.source = source;
            AccessibleName = "Recent";
            AccessibleRole = AccessibleRole.Pane;
            search.Width = Dpi.S(260);
            search.TextChanged += delegate { Refill(); RaiseStateChanged(); };
            bClear.Outline = true;
            bClear.Click += delegate
            {
                if (MessageBox.Show(FindForm(), "Remove every entry from the recent list? Pinned entries are removed too.", "Clear recent files", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                if (ClearRequested != null) ClearRequested(this, EventArgs.Empty);
            };
            head.AddRight(bClear);
            head.AddRight(search);
            head.Set("Recent", "The logs and sessions you opened lately.");
            RecentCheck.Changed += OnChecked;
        }

        void OnChecked()
        {
            if (!IsHandleCreated) return;
            BeginInvoke((MethodInvoker)delegate { foreach (RecentRow r in rows) r.UpdateFound(); });
        }

        public override string Id { get { return ShellPlaces.Recent; } }
        public override string Title { get { return "Recent"; } }
        public override Control Head { get { return head; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            string q = PlaceState.Get(state, "q");
            search.Text = q ?? "";
            ScrollY = 0;
            checkedPaths = false;
            RefreshPage();
        }

        public override string SaveState()
        {
            return PlaceState.Make("q", search.Text);
        }

        public override void Shot(ShotRequest r)
        {
            if (r != null && r.Select != null) search.Text = r.Select;
        }

        public override bool FocusSearch()
        {
            search.Focus();
            return true;
        }

        public override void FocusFirst()
        {
            if (rows.Count > 0) rows[0].Focus();
            else search.Focus();
        }

        public override void RefreshPage()
        {
            Refill();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) RecentCheck.Changed -= OnChecked;
            base.Dispose(disposing);
        }

        void Refill()
        {
            SuspendLayout();
            foreach (RecentRow r in rows) { Controls.Remove(r); r.Dispose(); }
            rows.Clear();
            labels.Clear();
            labelY.Clear();
            List<RecentEntry> all = RecentList.Ordered(source());
            if (!checkedPaths)
            {
                List<string> paths = new List<string>();
                foreach (RecentEntry e in all) paths.AddRange(e.Paths);
                RecentCheck.Check(paths);
                checkedPaths = true;
            }
            List<RecentEntry> shown = RecentList.Search(all, search.Text);
            bClear.Enabled = all.Count > 0;
            emptyText = all.Count == 0 ? "Nothing opened yet. The logs you open are listed here, and you can pin the ones you come back to." : shown.Count == 0 ? "No recent file matches this." : "";
            foreach (RecentEntry entry in shown)
            {
                RecentRow row = new RecentRow(entry);
                row.ApplyTheme(Theme);
                RecentEntry en = entry;
                row.Click += delegate { if (OpenRecent != null) OpenRecent(en.Paths); };
                row.PinClicked += delegate { if (PinToggled != null) PinToggled(en); };
                row.MenuRequested += delegate { ShowRowMenu(en); };
                rows.Add(row);
                Controls.Add(row);
                Track(row);
            }
            ResumeLayout(true);
            PerformLayout();
            Invalidate();
        }

        static bool IsSession(RecentEntry e)
        {
            return e.Paths.Length == 1 && Session.IsSessionFile(e.Paths[0]);
        }

        // 0 pinned, 1 sessions, 2 logs.
        static int GroupOf(RecentEntry e)
        {
            return e.Pinned ? 0 : IsSession(e) ? 1 : 2;
        }

        void ShowRowMenu(RecentEntry en)
        {
            ContextMenuStrip m = Menus.New(Theme);
            Menus.Add(m, "Open", delegate { if (OpenRecent != null) OpenRecent(en.Paths); });
            if (!IsSession(en)) Menus.Add(m, "Merge in", delegate { if (MergeIn != null) MergeIn(en.Paths); });
            Menus.Add(m, en.Pinned ? "Unpin" : "Pin to the top", delegate { if (PinToggled != null) PinToggled(en); });
            if (!IsSession(en)) Menus.Add(m, "Compare with…", delegate { if (CompareWith != null) CompareWith(en.Paths); });
            Menus.Add(m, "Copy the paths", delegate { Menus.Copy(string.Join("\r\n", en.Paths)); });
            Menus.Separator(m);
            Menus.Add(m, "Remove from the list", delegate { if (Removed != null) Removed(en); });
            m.Show(Cursor.Position);
        }

        int ColumnX(out int cw)
        {
            cw = Math.Min(Width - Dpi.S(48), Dpi.S(1080));
            if (cw < Dpi.S(280)) cw = Math.Max(Dpi.S(100), Width - Dpi.S(24));
            return (Width - cw) / 2;
        }

        protected override int LayoutContent()
        {
            int cw;
            int x0 = ColumnX(out cw);
            int y = Dpi.S(16) - ScrollY;
            labelY.Clear();
            labels.Clear();
            int group = -1;
            string[] names = { "PINNED", "SESSIONS", "LOGS" };
            foreach (RecentRow r in rows)
            {
                int g = GroupOf(r.Entry);
                if (g != group)
                {
                    if (group >= 0) y += Dpi.S(14);
                    group = g;
                    labels.Add(names[g]);
                    labelY.Add(y);
                    y += Fonts.SmallSemibold.Height + Dpi.S(8);
                }
                r.SetBounds(x0 - Dpi.S(10), y, cw + Dpi.S(20), Dpi.S(38));
                y += Dpi.S(38);
            }
            emptyY = y;
            if (rows.Count == 0) y += Fonts.Ui.Height + Dpi.S(8);
            return y + Dpi.S(28) + ScrollY;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            int cw;
            int x0 = ColumnX(out cw);
            for (int i = 0; i < labels.Count; i++)
                Draw.Text(g, labels[i], Fonts.SmallSemibold, new Rectangle(x0, labelY[i], Dpi.S(300), Fonts.SmallSemibold.Height + 2), Theme.Text3, Draw.Line);
            if (emptyText.Length > 0)
                Draw.Text(g, emptyText, Fonts.Ui, new Rectangle(x0, emptyY, cw, Fonts.Ui.Height + 2), Theme.Text2, Draw.Line);
            PaintScrollBar(g);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            head.ApplyTheme(t);
            foreach (RecentRow r in rows) r.ApplyTheme(t);
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeRecentPage()
        {
            RecentPage p = new RecentPage(RecentNow);
            p.OpenRecent += delegate (string[] paths) { OpenAny(paths, false); };
            p.MergeIn += delegate (string[] paths) { OpenAny(paths, true); };
            p.CompareWith += delegate (string[] paths) { ShowCompare(paths); };
            p.PinToggled += delegate (RecentEntry en) { Settings.PinRecent(en.Paths, !en.Pinned); RefreshRecent(); };
            p.Removed += delegate (RecentEntry en) { Settings.RemoveRecent(en.Paths); RefreshRecent(); };
            p.ClearRequested += delegate { Settings.ClearRecent(); RefreshRecent(); };
            return p;
        }
    }
}
