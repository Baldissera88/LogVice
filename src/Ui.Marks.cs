namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Windows.Forms;

    // The box that holds the text of a note: a field with the border of the theme.
    sealed class NoteField : Panel, IThemed
    {
        public readonly TextBox Box = new TextBox();
        Theme theme = Theme.Light();

        public NoteField()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Box.Multiline = true;
            Box.AcceptsReturn = true;
            Box.WordWrap = true;
            Box.ScrollBars = ScrollBars.Vertical;
            Box.BorderStyle = BorderStyle.None;
            Box.Font = Fonts.Ui;
            Box.MaxLength = Bookmarks.MaxNote;
            Controls.Add(Box);
        }

        public void ApplyTheme(Theme t)
        {
            theme = t;
            BackColor = t.Field;
            Box.BackColor = t.Field;
            Box.ForeColor = t.Text;
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            Box.SetBounds(Dpi.S(10), Dpi.S(8), Math.Max(10, Width - Dpi.S(20)), Math.Max(10, Height - Dpi.S(16)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent != null ? Parent.BackColor : theme.Bg);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            Draw.Fill(e.Graphics, r, Dpi.F(5), Box.Focused ? theme.FieldFocus : theme.Field);
            Draw.Stroke(e.Graphics, r, Dpi.F(5), Box.Focused ? theme.Accent : theme.FieldStroke, 1f);
        }
    }

    // Add note, Edit note: a small box for a few lines of text.
    public sealed class NoteForm : Form
    {
        readonly Theme theme;
        readonly NoteField field = new NoteField();
        public string Value = "";
        // The note is to be removed.
        public bool Removed;

        public NoteForm(Theme t, string where, string current)
        {
            theme = t;
            bool has = !string.IsNullOrEmpty(current);
            Text = has ? "Edit note" : "Add note";
            Font = Fonts.Ui;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            DialogFit.Keep(this);
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            BackColor = t.Bg;
            int x = Dpi.S(20), w = Dpi.S(440);
            Label title = new Label();
            title.AutoSize = false;
            title.Text = where;
            title.Font = Fonts.UiSemibold;
            title.ForeColor = t.Text;
            title.BackColor = t.Bg;
            title.AutoEllipsis = true;
            title.SetBounds(x, Dpi.S(16), w, Fonts.UiSemibold.Height + Dpi.S(4));
            int y = title.Bottom + Dpi.S(8);
            field.SetBounds(x, y, w, Dpi.S(104));
            field.Box.Text = current ?? "";
            y = field.Bottom + Dpi.S(8);
            Label hint = new Label();
            hint.AutoSize = false;
            hint.Text = "Saved with the session. Lost when you close the logs without saving one.";
            hint.Font = Fonts.Small;
            hint.ForeColor = t.Text3;
            hint.BackColor = t.Bg;
            hint.SetBounds(x, y, w, Fonts.Small.Height + Dpi.S(4));
            y = hint.Bottom + Dpi.S(12);
            FluentButton save = new FluentButton(ButtonKind.Accent, Glyph.None, "Save");
            FluentButton cancel = new FluentButton(ButtonKind.Standard, Glyph.None, "Cancel");
            FluentButton remove = new FluentButton(ButtonKind.Standard, Glyph.None, "Remove note");
            save.Width = Math.Max(save.Width, Dpi.S(88));
            cancel.Width = Math.Max(cancel.Width, Dpi.S(88));
            save.SetBounds(x + w - save.Width, y, save.Width, Dpi.S(32));
            cancel.SetBounds(save.Left - Dpi.S(8) - cancel.Width, y, cancel.Width, Dpi.S(32));
            remove.SetBounds(x, y, remove.Width, Dpi.S(32));
            remove.Visible = has;
            Controls.Add(title);
            Controls.Add(field);
            Controls.Add(hint);
            Controls.Add(remove);
            Controls.Add(cancel);
            Controls.Add(save);
            ClientSize = new Size(w + x * 2, y + Dpi.S(32) + Dpi.S(18));
            field.ApplyTheme(t);
            foreach (FluentButton b in new FluentButton[] { save, cancel, remove }) b.ApplyTheme(t);
            save.Click += delegate { Finish(); };
            cancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            remove.Click += delegate { Removed = true; Value = ""; DialogResult = DialogResult.OK; Close(); };
        }

        void Finish()
        {
            Value = Bookmarks.Clean(field.Box.Text);
            Removed = Value.Length == 0;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.StyleWindow(Handle, theme);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            field.Box.Focus();
            field.Box.Select(field.Box.TextLength, 0);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == (Keys.Control | Keys.Enter)) { Finish(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // The note of the selected row, above its message in the detail pane.
    public sealed class NoteCard : FluentControl
    {
        string note = "";
        readonly FlatButton bEdit, bRemove;
        public event EventHandler EditRequested, RemoveRequested;

        public NoteCard()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            bEdit = new FlatButton("Edit", Glyph.None);
            bRemove = new FlatButton("Remove", Glyph.None);
            foreach (FlatButton b in new FlatButton[] { bEdit, bRemove })
            {
                b.Compact = true;
                b.Height = Dpi.S(24);
                b.AutoWidth();
                Controls.Add(b);
            }
            bEdit.Click += delegate { if (EditRequested != null) EditRequested(this, EventArgs.Empty); };
            bRemove.Click += delegate { if (RemoveRequested != null) RemoveRequested(this, EventArgs.Empty); };
            Visible = false;
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            bEdit.ApplyTheme(t);
            bRemove.ApplyTheme(t);
        }

        // The height for this width. The text is cut after five lines.
        public int Measure(int width)
        {
            int tw = Math.Max(Dpi.S(80), width - Dpi.S(28));
            int lines = Math.Min(5, Math.Max(1, Draw.WrapHeight(note, Fonts.Ui, tw) / Math.Max(1, Fonts.Ui.Height)));
            return Dpi.S(8) + Math.Max(bEdit.Height, Fonts.SmallSemibold.Height) + Dpi.S(2) + lines * Fonts.Ui.Height + Dpi.S(14);
        }

        public void SetNote(string text, int width)
        {
            note = text ?? "";
            Height = Measure(width);
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Width - Dpi.S(10);
            foreach (FlatButton b in new FlatButton[] { bRemove, bEdit })
            {
                x -= b.Width;
                b.Location = new Point(x, Dpi.S(6));
                x -= Dpi.S(2);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - Dpi.S(5));
            Draw.Fill(g, r, Dpi.F(6), Theme.Mix(theme.Card, theme.Marker, 0.14f));
            Draw.Stroke(g, r, Dpi.F(6), Theme.Mix(theme.Card, theme.Marker, 0.55f), 1f);
            Draw.Text(g, "Note", Fonts.SmallSemibold, new Rectangle(Dpi.S(14), Dpi.S(6), Dpi.S(120), bEdit.Height), theme.Marker, Draw.Line);
            int ty = Dpi.S(8) + Math.Max(bEdit.Height, Fonts.SmallSemibold.Height) + Dpi.S(2);
            Draw.Text(g, note, Fonts.Ui, new Rectangle(Dpi.S(14), ty, Width - Dpi.S(28), Math.Max(Fonts.Ui.Height + 2, Height - ty - Dpi.S(8))), theme.Text, Draw.Wrap);
        }
    }

    // Bookmarks, notes, the filter chip and the error timeline of the main window.
    public sealed partial class MainForm
    {
        Bookmarks bm = new Bookmarks();
        bool bmOnly;
        StatChip cMarked;
        NoteCard noteCard;
        ErrorTimeline timeline;
        bool timelineOn = true;

        void BuildTimeline()
        {
            timeline = new ErrorTimeline();
            timeline.Dock = DockStyle.Top;
            timeline.Visible = false;
            timeline.SetTip = delegate (string text) { tips.SetToolTip(timeline, text); };
            timeline.Jump += delegate (int pos)
            {
                Telemetry.Count("timeline_click");
                SelectPos(pos, 1);
                grid.Focus();
            };
            timeline.RangeChosen += delegate (long from, long to)
            {
                Telemetry.Count("timeline_drag");
                LimitTime(from, to);
            };
            timelineOn = Settings.GetBool("ShowTimeline", true);
        }

        // The time limits of the filter, set from the timeline.
        void LimitTime(long from, long to)
        {
            SetTimeLimit(true, from);
            SetTimeLimit(false, to);
            filterBar.PerformLayout();
            RebuildView(false);
            Note("Showing " + Fmt.Time(from).Substring(11) + " to " + Fmt.Time(to).Substring(11) + ". Press Esc to show all times again.");
        }

        bool TimeLimited
        {
            get { return fromK != long.MinValue || toK != long.MaxValue; }
        }

        void ClearTimeLimits()
        {
            SetTimeLimit(true, long.MinValue);
            SetTimeLimit(false, long.MaxValue);
            filterBar.PerformLayout();
            RebuildView(false);
        }

        // Shows or hides the strip, and gives it the rows shown now.
        void SyncTimeline()
        {
            if (timeline == null) return;
            bool want = timelineOn && cmp == null && viewKind == ViewKind.Logs && !LogsHidden && !start.Visible && st.Sources.Count > 0 && !loading && viewCount > 0;
            if (want)
            {
                long sel = Store.NoTime;
                int p = CurPos();
                if (p >= 0) sel = st.Time[view[p]];
                timeline.Bind(st, view, viewCount, sel);
                want = timeline.HasTimes;
            }
            if (timeline.Visible != want) timeline.Visible = want;
        }

        // ---------- bookmarks ----------

        void BuildMarkedChip()
        {
            cMarked = Chip("Bookmarks", 0, "Show only the bookmarked rows. Click again to show every row", delegate { SetMarkedFilter(!bmOnly); });
            cMarked.Selected = false;
        }

        void SetMarkedFilter(bool on)
        {
            if (bmOnly == on) return;
            bmOnly = on;
            RefreshMarks();
            RebuildView(false);
        }

        // The counts, the chip and the note card follow the bookmarks.
        void RefreshMarks()
        {
            if (cMarked == null) return;
            cMarked.SetCount(bm.Count, false);
            cMarked.Selected = bmOnly;
            cMarked.Invalidate();
            chipRow.ShowMarked = bm.Count > 0 || bmOnly;
            grid.Bm = bm;
            grid.Invalidate();
            ShowDetails();
            UpdateStatus();
        }

        // A row that can be bookmarked: it has a line number.
        bool CanMarkRow(int entry)
        {
            return Bookmarks.CanMark(st.Line[entry]);
        }

        void ToggleBookmark()
        {
            if (viewKind != ViewKind.Logs || loading || grid.Cur < 0 || viewCount == 0) { Note("Select a row first, then press Ctrl+F2 to bookmark it."); return; }
            int lo = grid.SelLo, hi = Math.Min(grid.SelHi, viewCount - 1);
            int n = Math.Min(hi - lo + 1, Bookmarks.MaxAtOnce);
            bool all = true, any = false;
            for (int k = 0; k < n; k++)
            {
                int i = view[lo + k];
                if (!CanMarkRow(i)) continue;
                any = true;
                if (!bm.Has(st.Src[i], st.Line[i])) { all = false; break; }
            }
            if (!any) { Note("These rows have no line number, so they cannot be bookmarked."); return; }
            int changed = 0, notes = 0;
            for (int k = 0; k < n; k++)
            {
                int i = view[lo + k];
                if (!CanMarkRow(i)) continue;
                int s = st.Src[i], l = st.Line[i];
                if (all)
                {
                    if (bm.NoteOf(s, l) != null) notes++;
                    if (bm.Remove(s, l)) changed++;
                }
                else if (!bm.Has(s, l)) { bm.Add(s, l); changed++; }
            }
            if (!all) Telemetry.Count("bookmark");
            string what = changed == 1 ? "1 row" : changed.ToString("N0", CultureInfo.CurrentCulture) + " rows";
            string cut = hi - lo + 1 > n ? " The first " + n.ToString("N0", CultureInfo.CurrentCulture) + " selected rows were used." : "";
            if (all) Note("Removed the bookmark of " + what + (notes > 0 ? " and " + (notes == 1 ? "its note" : "their notes") : "") + "." + cut);
            else Note("Bookmarked " + what + ". F2 goes to the next bookmark." + cut);
            RefreshMarks();
            if (bmOnly) RebuildView(false);
        }

        void NextBookmark(int dir)
        {
            if (viewKind != ViewKind.Logs || loading) return;
            if (bm.Count == 0) { Note("No bookmarks yet. Press Ctrl+F2 to bookmark the selected rows."); return; }
            int n = viewCount;
            if (n == 0) return;
            int cur = CurPos();
            int start0 = cur < 0 ? (dir > 0 ? -1 : n) : cur;
            for (int s = 1; s <= n; s++)
            {
                int p = (int)((((long)start0 + (long)dir * s) % n + n) % n);
                int i = view[p];
                if (st.Line[i] > 0 && bm.Has(st.Src[i], st.Line[i])) { SelectPos(p, 1); return; }
            }
            Note("No bookmarks in the current view.");
        }

        // ---------- notes ----------

        void AddNote()
        {
            if (viewKind != ViewKind.Logs || loading) return;
            int p = CurPos();
            if (p < 0) { Note("Select a row first, then add a note to it."); return; }
            int i = view[p];
            if (!CanMarkRow(i)) { Note("This row has no line number, so it cannot have a note."); return; }
            int s = st.Src[i], l = st.Line[i];
            string where = "Line " + l.ToString("N0", CultureInfo.CurrentCulture) + (st.Sources.Count > 1 ? " of " + st.Sources[s].Name : "");
            using (NoteForm f = new NoteForm(theme, where, bm.NoteOf(s, l)))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;
                if (f.Removed)
                {
                    if (bm.Has(s, l)) bm.SetNote(s, l, "");
                    Note("Removed the note. The row stays bookmarked.");
                }
                else
                {
                    bool had = bm.Has(s, l);
                    bm.SetNote(s, l, f.Value);
                    Telemetry.Count("note");
                    if (!had) Telemetry.Count("bookmark");
                    Note("Saved the note. It is kept with the session.");
                }
            }
            RefreshMarks();
        }

        void RemoveNote()
        {
            int p = CurPos();
            if (p < 0) return;
            int i = view[p];
            if (!CanMarkRow(i)) return;
            bm.SetNote(st.Src[i], st.Line[i], "");
            Note("Removed the note. The row stays bookmarked.");
            RefreshMarks();
        }

        // The note card above the message of the selected row.
        void ShowNoteCard(int entry)
        {
            string note = entry >= 0 && CanMarkRow(entry) ? bm.NoteOf(st.Src[entry], st.Line[entry]) : null;
            if (note == null)
            {
                if (noteCard.Visible) noteCard.Visible = false;
                return;
            }
            noteCard.SetNote(note, body.Width);
            noteCard.Visible = true;
        }

        // Bookmarks and notes go into the session, and come back from it. The log of a bookmark is found by its path.
        void SnapshotMarks(Session s)
        {
            s.Bookmarks = bm.ToList();
        }

        void RestoreMarks(Session state)
        {
            if (state == null || state.Bookmarks.Count == 0) return;
            foreach (SessionBookmark b in state.Bookmarks)
            {
                if (b.Source < 0 || b.Source >= state.Sources.Count) continue;
                int src = SourceIndex(state.Sources[b.Source].ToPath());
                if (src < 0) continue;
                if (string.IsNullOrEmpty(b.Note)) bm.Add(src, b.Line);
                else bm.SetNote(src, b.Line, b.Note);
            }
        }

        void ResetMarks()
        {
            bm = new Bookmarks();
            bmOnly = false;
            if (cMarked != null) RefreshMarks();
        }
    }
}
