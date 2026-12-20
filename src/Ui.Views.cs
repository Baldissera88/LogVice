namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Windows.Forms;

    // Save the current view, Edit view and New view: every part of a view in one small window.
    public sealed class ViewEditor : Form
    {
        readonly Theme theme;
        readonly FluentTextBox tName, tText, tComp, tThread, tHl, tLast;
        readonly NoteField logs = new NoteField();
        readonly FluentButton bRegex, bExcl, bErr, bWarn, bInfo, bLive, bSave, bCancel;
        readonly Segmented unit;
        readonly Label err = new Label();
        readonly Func<string, bool> nameTaken;
        public SavedView Result;

        public ViewEditor(SavedView v, Theme t, string title, string saveText, Func<string, bool> nameTaken)
        {
            theme = t;
            this.nameTaken = nameTaken;
            Text = title;
            Font = Fonts.Ui;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = false;
            MaximizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            DialogFit.Keep(this);
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;
            BackColor = t.Bg;
            ClientSize = new Size(Dpi.S(560), Dpi.S(560));
            int x = Dpi.S(24), w = ClientSize.Width - Dpi.S(48), y = Dpi.S(16);
            int gap = Dpi.S(12);
            int half = (w - gap) / 2;

            tName = new FluentTextBox(Glyph.None, "For example Failed installs today");
            tName.Text = v.Name;
            tName.Box.MaxLength = SavedView.MaxName;
            Place("Name", tName, x, ref y, w, Dpi.S(32));

            logs.Box.MaxLength = 20000;
            logs.Box.Font = Fonts.MonoSmall;
            logs.Box.WordWrap = false;
            logs.Box.ScrollBars = ScrollBars.Vertical;
            logs.Box.Text = string.Join("\r\n", v.Logs.ToArray());
            Place("Logs to open. One per line: a path, a name with *, or evt:Channel", logs, x, ref y, w, Dpi.S(92));

            SessionFilter f = v.Filter ?? new SessionFilter();
            tText = new FluentTextBox(Glyph.Filter, "Filter rows");
            tText.Text = f.Text ?? "";
            bRegex = new FluentButton(ButtonKind.Standard, Glyph.None, ".*");
            bRegex.Font = Fonts.Mono;
            bRegex.Toggle = true;
            bRegex.Checked = f.Regex;
            bRegex.Width = bRegex.GetPreferredSize(Size.Empty).Width;
            bExcl = new FluentButton(ButtonKind.Standard, Glyph.None, "Exclude");
            bExcl.Toggle = true;
            bExcl.Checked = f.Exclude;
            bExcl.Width = bExcl.GetPreferredSize(Size.Empty).Width;
            int tw = w - bRegex.Width - bExcl.Width - Dpi.S(12);
            AddCaption("Filter", x, y, w);
            y += CaptionH;
            tText.SetBounds(x, y, tw, Dpi.S(32));
            bExcl.SetBounds(x + tw + Dpi.S(6), y, bExcl.Width, Dpi.S(32));
            bRegex.SetBounds(x + tw + Dpi.S(12) + bExcl.Width, y, bRegex.Width, Dpi.S(32));
            Controls.Add(tText);
            Controls.Add(bExcl);
            Controls.Add(bRegex);
            y += Dpi.S(32) + Dpi.S(10);

            bErr = Toggle("Errors", (f.Severities & 4) != 0);
            bWarn = Toggle("Warnings", (f.Severities & 2) != 0);
            bInfo = Toggle("Info", (f.Severities & 1) != 0);
            bLive = Toggle("Live on", v.Live);
            AddCaption("Show", x, y, w);
            y += CaptionH;
            int bx = x;
            foreach (FluentButton b in new FluentButton[] { bErr, bWarn, bInfo })
            {
                b.SetBounds(bx, y, Math.Max(b.Width, Dpi.S(84)), Dpi.S(32));
                bx += b.Width + Dpi.S(6);
            }
            bLive.SetBounds(x + w - Math.Max(bLive.Width, Dpi.S(96)), y, Math.Max(bLive.Width, Dpi.S(96)), Dpi.S(32));
            y += Dpi.S(32) + Dpi.S(10);

            tComp = new FluentTextBox(Glyph.None, "Any component");
            tComp.Text = f.Component ?? "";
            tThread = new FluentTextBox(Glyph.None, "Any thread");
            tThread.Text = f.Thread ?? "";
            AddCaption("Component", x, y, half);
            AddCaption("Thread", x + half + gap, y, half);
            y += CaptionH;
            tComp.SetBounds(x, y, half, Dpi.S(32));
            tThread.SetBounds(x + half + gap, y, half, Dpi.S(32));
            Controls.Add(tComp);
            Controls.Add(tThread);
            y += Dpi.S(32) + Dpi.S(10);

            tHl = new FluentTextBox(Glyph.None, "Name of a highlight rule");
            tHl.Text = f.Highlight ?? "";
            int minutes = v.LastMinutes;
            int div = minutes > 0 && minutes % 1440 == 0 ? 1440 : 60;
            tLast = new FluentTextBox(Glyph.None, "No limit");
            tLast.Text = minutes > 0 ? (minutes % div == 0 ? (minutes / div).ToString(CultureInfo.InvariantCulture) : minutes.ToString(CultureInfo.InvariantCulture)) : "";
            unit = new Segmented("Minutes", "Hours", "Days");
            unit.SetSilently(minutes > 0 && minutes % div != 0 ? 0 : div == 1440 ? 2 : 1);
            AddCaption("Only rows of one highlight rule", x, y, half);
            AddCaption("Only the last", x + half + gap, y, half);
            y += CaptionH;
            tHl.SetBounds(x, y, half, Dpi.S(32));
            tLast.SetBounds(x + half + gap, y, Dpi.S(64), Dpi.S(32));
            unit.SetBounds(x + half + gap + Dpi.S(70), y, half - Dpi.S(70), Dpi.S(32));
            Controls.Add(tHl);
            Controls.Add(tLast);
            Controls.Add(unit);
            y += Dpi.S(32) + Dpi.S(6);

            err.AutoSize = false;
            err.Font = Fonts.Small;
            err.ForeColor = t.ErrFg;
            err.BackColor = t.Bg;
            err.SetBounds(x, y, w, Fonts.Small.Height + Dpi.S(2));
            Controls.Add(err);
            y += Fonts.Small.Height + Dpi.S(12);

            bCancel = new FluentButton(ButtonKind.Standard, Glyph.None, "Cancel");
            bCancel.Width = bCancel.GetPreferredSize(Size.Empty).Width;
            bSave = new FluentButton(ButtonKind.Accent, Glyph.None, saveText);
            bSave.Width = Math.Max(bSave.GetPreferredSize(Size.Empty).Width, Dpi.S(80));
            bSave.SetBounds(x + w - bSave.Width - bCancel.Width - Dpi.S(8), y, bSave.Width, Dpi.S(32));
            bCancel.SetBounds(x + w - bCancel.Width, y, bCancel.Width, Dpi.S(32));
            Controls.Add(bSave);
            Controls.Add(bCancel);
            ClientSize = new Size(ClientSize.Width, y + Dpi.S(32) + Dpi.S(20));

            foreach (Control c in Controls)
            {
                IThemed th = c as IThemed;
                if (th != null) th.ApplyTheme(t);
            }
            tName.TextChanged += delegate { Check(); };
            tText.TextChanged += delegate { Check(); };
            tLast.TextChanged += delegate { Check(); };
            bRegex.CheckedChanged += delegate { Check(); };
            bSave.Click += delegate { Commit(); };
            bCancel.Click += delegate { DialogResult = DialogResult.Cancel; Close(); };
            Check();
        }

        int CaptionH
        {
            get { return Fonts.SmallSemibold.Height + Dpi.S(4); }
        }

        FluentButton Toggle(string text, bool on)
        {
            FluentButton b = new FluentButton(ButtonKind.Standard, Glyph.None, text);
            b.Toggle = true;
            b.Checked = on;
            b.Width = b.GetPreferredSize(Size.Empty).Width;
            Controls.Add(b);
            return b;
        }

        void AddCaption(string text, int x, int y, int w)
        {
            Label l = new Label();
            l.AutoSize = false;
            l.Text = text;
            l.Font = Fonts.SmallSemibold;
            l.ForeColor = theme.Text2;
            l.BackColor = theme.Bg;
            l.SetBounds(x, y, w, Fonts.SmallSemibold.Height + Dpi.S(2));
            Controls.Add(l);
        }

        void Place(string caption, Control c, int x, ref int y, int w, int h)
        {
            AddCaption(caption, x, y, w);
            y += CaptionH;
            c.SetBounds(x, y, w, h);
            Controls.Add(c);
            y += h + Dpi.S(10);
        }

        int Minutes(out bool ok)
        {
            ok = true;
            string s = tLast.Text.Trim();
            if (s.Length == 0) return 0;
            int n;
            if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n <= 0 || n > 100000) { ok = false; return 0; }
            long m = (long)n * (unit.Selected == 2 ? 1440 : unit.Selected == 1 ? 60 : 1);
            if (m > 60 * 24 * 365) { ok = false; return 0; }
            return (int)m;
        }

        SavedView Current()
        {
            SavedView v = new SavedView();
            v.Name = tName.Text.Trim();
            foreach (string line in logs.Box.Text.Replace("\r", "").Split('\n'))
            {
                string p = line.Trim();
                if (p.Length > 0 && v.Logs.Count < SavedView.MaxLogs) v.Logs.Add(p);
            }
            SessionFilter f = v.Filter;
            f.Text = tText.Text;
            f.Regex = bRegex.Checked;
            f.Exclude = bExcl.Checked;
            int sev = (bErr.Checked ? 4 : 0) | (bWarn.Checked ? 2 : 0) | (bInfo.Checked ? 1 : 0);
            f.Severities = sev == 0 ? 7 : sev;
            f.Component = tComp.Text.Trim().Length == 0 ? null : tComp.Text.Trim();
            f.Thread = tThread.Text.Trim().Length == 0 ? null : tThread.Text.Trim();
            f.Highlight = tHl.Text.Trim().Length == 0 ? null : tHl.Text.Trim();
            bool ok;
            v.LastMinutes = Minutes(out ok);
            v.Live = bLive.Checked;
            return v;
        }

        // Shows what is wrong and turns Save off, or clears the message.
        void Check()
        {
            string problem = null;
            string name = tName.Text.Trim();
            bool okMin;
            Minutes(out okMin);
            bool badRx = false;
            if (bRegex.Checked && tText.Text.Length > 0)
            {
                try { new Regex(tText.Text); }
                catch (ArgumentException) { badRx = true; }
            }
            tText.Invalid = badRx;
            tLast.Invalid = !okMin;
            if (name.Length == 0) problem = "Give the view a name.";
            else if (nameTaken != null && nameTaken(name)) problem = "Another view has this name.";
            else if (badRx) problem = "The filter is not a valid regular expression.";
            else if (!okMin) problem = "Type a whole number for the time limit, or leave it empty.";
            err.Text = problem ?? "";
            bSave.Enabled = problem == null;
        }

        void Commit()
        {
            Check();
            if (!bSave.Enabled) return;
            Result = Current();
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
            tName.Box.Focus();
            tName.Box.SelectAll();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keyData == (Keys.Control | Keys.Enter) || (keyData == Keys.Enter && !logs.Box.Focused && bSave.Enabled)) { Commit(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    // Manage views: the built-in views to copy, and the user's views to edit, copy, order, export and remove.
    public sealed class ViewsForm : PageForm
    {
        readonly ViewStore store;
        string status;
        // The Views page of the new layout sets this: each view gets an Open button first.
        public event Action<SavedView> OpenRequested;

        public ViewsForm(Theme t, ViewStore store) : base("Manage views", t)
        {
            this.store = store;
            Footer("Import\u2026", false, delegate { Import(); });
            Footer("New view\u2026", true, delegate { Edit(null); });
            Build();
        }

        public void Build()
        {
            ClearItems();
            if (status != null) Add(new SettingRow(Glyph.Info, status, null, null));
            List<SavedView> all = store.All();
            Add(new SectionTitle("Built in"));
            for (int i = 0; i < all.Count; i++)
            {
                SavedView v = all[i];
                if (!v.BuiltIn) continue;
                Add(Row(v, i, Strip(v, Small("Copy", delegate { Copy(v); }))));
            }
            Add(new SectionTitle("Yours"));
            if (store.User.Count == 0)
                Add(new SettingRow(Glyph.Info, "No views of your own yet", "Use Save the current view in the Views menu, copy a built-in view, or choose New view.", null));
            for (int i = 0; i < store.User.Count; i++)
            {
                SavedView v = store.User[i];
                int pos = all.Count - store.User.Count + i;
                FlatButton up = new FlatButton("", Glyph.Up);
                up.Outline = true;
                up.Enabled = i > 0;
                up.Click += Safe.Wrap(delegate { if (store.Move(v, -1)) Build(); });
                FlatButton down = new FlatButton("", Glyph.Down);
                down.Outline = true;
                down.Enabled = i < store.User.Count - 1;
                down.Click += Safe.Wrap(delegate { if (store.Move(v, 1)) Build(); });
                up.ApplyTheme(theme);
                down.ApplyTheme(theme);
                ButtonStrip strip = Strip(v, up, down, Small("Edit", delegate { Edit(v); }), Small("Copy", delegate { Copy(v); }), Small("Export", delegate { Export(v); }), Small("Remove", delegate { store.Remove(v); Build(); }));
                Add(Row(v, pos, strip));
            }
            Relayout();
        }

        FlatButton Small(string text, EventHandler click)
        {
            return SmallButton(text, click);
        }

        // The buttons of a row, with Open first when a handler wants it.
        ButtonStrip Strip(SavedView v, params Control[] buttons)
        {
            if (OpenRequested == null) return new ButtonStrip(buttons);
            List<Control> l = new List<Control>();
            FlatButton open = Small("Open", delegate { if (OpenRequested != null) OpenRequested(v); });
            open.Outline = false;
            open.Primary = true;
            l.Add(open);
            l.AddRange(buttons);
            return new ButtonStrip(l.ToArray());
        }

        SettingRow Row(SavedView v, int index, Control strip)
        {
            string key = index < 9 ? "Ctrl+" + (index + 1).ToString(CultureInfo.InvariantCulture) + "  \u00B7  " : "";
            string text = v.BuiltIn ? v.About : v.Summary();
            SettingRow r = new SettingRow(Glyph.Rows, v.Name, key + text, strip);
            r.WrapAccessory = true;
            return r;
        }

        void Copy(SavedView v)
        {
            SavedView c = store.Copy(v);
            status = "Copied to " + c.Name + ".";
            Build();
        }

        void Edit(SavedView v)
        {
            SavedView seed = v != null ? v.Clone() : new SavedView();
            using (ViewEditor d = new ViewEditor(seed, theme, v != null ? "Edit view" : "New view", v != null ? "Save" : "Add", delegate (string n) { return store.NameTaken(n, v); }))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Result == null) return;
                Telemetry.Count("view_save");
                store.Save(d.Result, v);
            }
            status = null;
            Build();
        }

        void Export(SavedView v)
        {
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = "Export a view";
                d.Filter = "LogVice views (*" + ViewJson.Extension + ")|*" + ViewJson.Extension;
                d.DefaultExt = ViewJson.Extension.TrimStart('.');
                d.AddExtension = true;
                d.FileName = FileSafe(v.Name) + ViewJson.Extension;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, ViewStore.Export(v), new UTF8Encoding(false));
                    Telemetry.Count("view_export");
                    status = "Exported " + v.Name + " to " + d.FileName + ".";
                }
                catch (Exception ex) { status = "The view could not be exported. " + ex.Message; }
            }
            Build();
        }

        void Import()
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Import views";
                d.Filter = "LogVice views (*" + ViewJson.Extension + ")|*" + ViewJson.Extension + "|All files (*.*)|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                status = ImportFile(d.FileName);
            }
            Build();
        }

        string ImportFile(string path)
        {
            try
            {
                if (new FileInfo(path).Length > 4 * 1024 * 1024) return "The file is too large to be a view file.";
                int n = store.Import(File.ReadAllText(path, Encoding.UTF8));
                if (n > 0) Telemetry.Count("view_import");
                return n == 0 ? "The file has no views." : "Imported " + n + (n == 1 ? " view." : " views.");
            }
            catch (FormatException ex) { return ex.Message; }
            catch (Exception ex) { return "The file could not be read. " + ex.Message; }
        }

        public static string FileSafe(string name)
        {
            StringBuilder sb = new StringBuilder();
            foreach (char c in name ?? "")
                sb.Append(c < ' ' || "\\/:*?\"<>|".IndexOf(c) >= 0 ? '-' : c);
            string s = sb.ToString().Trim();
            return s.Length == 0 ? "view" : s;
        }
    }

    // The Views row of the start page: the built-in views as small buttons.
    public sealed class ViewsStrip : FluentControl
    {
        readonly List<FlatButton> buttons = new List<FlatButton>();
        public event Action<SavedView> Chosen;
        // Off on the Home page of the new layout, which draws its own label.
        public bool ShowLabel = true;

        public ViewsStrip()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public IEnumerable<FlatButton> Buttons
        {
            get { return buttons; }
        }

        public void SetViews(List<SavedView> list)
        {
            SetViews(list, false);
        }

        // keys: the text of a button ends with the Ctrl+number that opens the view.
        public void SetViews(List<SavedView> list, bool keys)
        {
            foreach (FlatButton b in buttons) { Controls.Remove(b); b.Dispose(); }
            buttons.Clear();
            int n = 0;
            foreach (SavedView v in list)
            {
                FlatButton b = new FlatButton(keys && n < 9 ? v.Name + "  Ctrl+" + (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : v.Name, Glyph.None);
                n++;
                b.Compact = true;
                b.Outline = true;
                b.AutoWidth();
                b.Width += Dpi.S(8);
                b.ApplyTheme(theme);
                SavedView view = v;
                b.Click += Safe.Wrap(delegate { if (Chosen != null) Chosen(view); });
                buttons.Add(b);
                Controls.Add(b);
            }
            PerformLayout();
        }

        int LabelH
        {
            get { return ShowLabel ? Fonts.SmallSemibold.Height + Dpi.S(8) : 0; }
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            foreach (FlatButton b in buttons) b.ApplyTheme(t);
        }

        public int Measure(int width)
        {
            if (buttons.Count == 0) return 0;
            int rows = Rows(width);
            return LabelH + rows * (Dpi.S(28) + Dpi.S(6)) - Dpi.S(6);
        }

        int Rows(int width)
        {
            int rows = 1, x = 0;
            foreach (FlatButton b in buttons)
            {
                if (x > 0 && x + b.Width > width) { rows++; x = 0; }
                x += b.Width + Dpi.S(6);
            }
            return rows;
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            int x = 0, y = LabelH;
            foreach (FlatButton b in buttons)
            {
                if (x > 0 && x + b.Width > Width) { x = 0; y += Dpi.S(28) + Dpi.S(6); }
                b.SetBounds(x, y, b.Width, Dpi.S(28));
                x += b.Width + Dpi.S(6);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Surface);
            if (ShowLabel) Draw.Text(e.Graphics, "Views", Fonts.SmallSemibold, new Rectangle(0, 0, Width, Fonts.SmallSemibold.Height + 2), theme.Text3, Draw.Line);
        }
    }

    public sealed partial class StartPage
    {
        readonly ViewsStrip views = new ViewsStrip();
        public event Action<SavedView> ViewChosen;

        void InitViews()
        {
            views.Chosen += delegate (SavedView v) { if (ViewChosen != null) ViewChosen(v); };
            views.SetViews(BuiltInViews.All());
            Controls.Add(views);
        }

        IEnumerable<Control> ViewButtons()
        {
            foreach (FlatButton b in views.Buttons) yield return b;
        }
    }

    // The main window's side of saved views: the Views button and menu, Ctrl+1 to Ctrl+9, saving, managing and --view.
    public sealed partial class MainForm
    {
        readonly ViewStore viewStore = new ViewStore(new PrefsSettingStore());
        FlatButton bViews;

        void BuildViewsButton()
        {
            bViews = Flat(HeaderFold.Views, Glyph.Rows, "Views", "Open a saved view: logs and a filter together. Ctrl+1 to Ctrl+9 open the first nine", delegate { ViewsMenu().Show(bViews, new Point(0, bViews.Height)); });
            bViews.Trailing = Glyph.Chevron;
        }

        ContextMenuStrip ViewsMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            FillViews(m);
            return m;
        }

        void FillViews(ToolStrip m)
        {
            List<SavedView> all = viewStore.All();
            for (int i = 0; i < all.Count; i++)
            {
                SavedView v = all[i];
                if (!v.BuiltIn && i > 0 && all[i - 1].BuiltIn) Menus.Separator(m);
                ToolStripMenuItem mi = Menus.Add(m, v.Name, i < 9 ? "Ctrl+" + (i + 1).ToString(CultureInfo.InvariantCulture) : null, delegate { OpenView(v); });
                string tip = v.BuiltIn ? v.About : v.Summary();
                if (!string.IsNullOrEmpty(tip)) mi.ToolTipText = tip;
            }
            Menus.Separator(m);
            bool has = st.Sources.Count > 0 && !loading && cmp == null;
            Menus.Add(m, "Save the current view\u2026", delegate { SaveCurrentView(); }).Enabled = has;
            Menus.Add(m, "Manage views\u2026", delegate { ManageViews(); });
        }

        // Ctrl+1 to Ctrl+9: the index of the view, or -1.
        static int ViewKey(Keys keyData)
        {
            if ((keyData & Keys.Modifiers) != Keys.Control) return -1;
            Keys k = keyData & Keys.KeyCode;
            return k >= Keys.D1 && k <= Keys.D9 ? (int)(k - Keys.D1) : -1;
        }

        bool OpenViewIndex(int i)
        {
            if (viewKind != ViewKind.Logs && viewKind != ViewKind.Browse) return false;
            List<SavedView> all = viewStore.All();
            if (i < 0 || i >= all.Count) { Note("There is no view " + (i + 1) + ". Views are numbered in the Views menu."); return true; }
            OpenView(all[i]);
            return true;
        }

        ViewEnv EnvForView()
        {
            if (demoMode || Program.Options.Demo && st.Sources.Count == 0) return ViewEnv.Demo(Demo.Folder);
            string pc = st.Sources.Count > 0 ? Ticket.ComputerFor(OpenPaths(), "") : "";
            if (!string.IsNullOrEmpty(pc) && !LogLocations.IsLocal(pc)) return ViewEnv.Remote(pc);
            return ViewEnv.Local();
        }

        void OpenView(SavedView v)
        {
            OpenView(v, null);
        }

        // Opens the logs of a view, with its filter, time limit and Live setting. paths replaces the logs of the view.
        void OpenView(SavedView v, string[] paths)
        {
            if (cmp != null) EndCompare();
            Telemetry.Count("view_open");
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            Session s = new Session();
            s.Filter = SavedView.CloneFilter(v.Filter);
            Landing l = new Landing();
            l.State = s;
            l.View = v;
            if (paths == null && v.Logs.Count == 0)
            {
                if (st.Sources.Count == 0 || loading) { Note("The view " + v.Name + " works on the logs that are open, and none are open. Open some logs first."); return; }
                SetLive(v.Live);
                ApplyFilterState(s.Filter, false, null);
                ViewLanded(v);
                RebuildView(false);
                Note("View: " + v.Name + ".");
                return;
            }
            if (paths != null)
            {
                ViewPlan given = new ViewPlan();
                given.Paths.AddRange(paths);
                OpenViewPlan(v, l, given);
                return;
            }
            if (demoMode || Program.Options.Demo && st.Sources.Count == 0)
            {
                try { Demo.Write(); }
                catch (Exception ex) { Note("The demo logs could not be written: " + ex.Message); return; }
            }
            if (viewResolving) { Note("Still looking for the logs of the last view."); return; }
            // The paths are looked up in the background: a computer that does not answer must not freeze the window.
            viewResolving = true;
            status.Progress = 0.5f;
            status.LeftText = "Looking for the logs of " + v.Name + "...";
            status.Invalidate();
            noteTimer.Stop();
            ViewResolver.Start(v, EnvForView(), delegate (ViewPlan found)
            {
                SafeInvoke(delegate
                {
                    viewResolving = false;
                    status.Progress = -1f;
                    UpdateStatus();
                    OpenViewPlan(v, l, found);
                });
            });
        }

        bool viewResolving;

        // Opens what a view found, on the UI thread.
        void OpenViewPlan(SavedView v, Landing l, ViewPlan plan)
        {
            if (plan.Paths.Count == 0)
            {
                string where = string.IsNullOrEmpty(plan.Computer) ? "this PC" : plan.Computer;
                Note("None of the logs of the view " + v.Name + " are on " + where + ". " + (plan.Note() ?? ""));
                return;
            }
            l.Note = plan.Note();
            if (l.Note != null) l.Note = "View " + v.Name + ". " + l.Note;
            if (demoMode || Program.Options.Demo && st.Sources.Count == 0) demoNext = true;
            SetLive(v.Live);
            landing = l;
            OpenFiles(plan.Paths.ToArray(), false, false);
        }

        // A time limit of a view is measured from the newest row, so it also works for logs that were written a while ago.
        void ViewLanded(SavedView v)
        {
            if (v == null || v.LastMinutes <= 0) return;
            long from = ViewTime.From(ViewTime.Newest(st), v.LastMinutes);
            if (from == Store.NoTime) return;
            SetTimeLimit(true, from);
            filterBar.PerformLayout();
            RebuildView(false);
        }

        // The current logs and filter, as a view for the editor.
        SavedView CurrentView()
        {
            Session s = Snapshot();
            SavedView v = new SavedView();
            v.Name = "";
            foreach (string p in s.Paths())
            {
                if (demoMode) { v.Logs.Add(Path.GetFileName(p)); continue; }
                string c = ViewPaths.Compact(p, delegate (string n) { return Environment.GetEnvironmentVariable(n); });
                if (!v.Logs.Contains(c)) v.Logs.Add(c);
            }
            v.Filter = SavedView.CloneFilter(s.Filter);
            if (toK == long.MaxValue) v.LastMinutes = ViewTime.Minutes(ViewTime.Newest(st), fromK);
            v.Live = bLive.Checked;
            return v;
        }

        void SaveCurrentView()
        {
            if (st.Sources.Count == 0 || loading || cmp != null) { Note("Open some logs first, then save them as a view."); return; }
            SavedView seed = CurrentView();
            using (ViewEditor d = new ViewEditor(seed, theme, "Save the current view", "Save", delegate (string n) { return viewStore.NameTaken(n, null); }))
            {
                if (d.ShowDialog(this) != DialogResult.OK || d.Result == null) return;
                Telemetry.Count("view_save");
                SavedView saved = viewStore.Save(d.Result, null);
                Note("Saved the view " + saved.Name + ". It is in the Views menu.");
            }
        }

        void ManageViews()
        {
            if (newLayout) { ShowPlace(ShellPlaces.Views, null, true); return; }
            Telemetry.Count("view_manage");
            using (ViewsForm f = new ViewsForm(theme, viewStore)) f.ShowDialog(this);
        }

        // --view "name": opens the view. paths, when given, replace its logs.
        void OpenStartView(string name, string[] paths)
        {
            SavedView v = viewStore.Find(name);
            if (v == null)
            {
                List<string> names = new List<string>();
                foreach (SavedView x in viewStore.All()) names.Add(x.Name);
                Problem("There is no view named " + name + ". The views are: " + string.Join(", ", names.ToArray()) + ".");
                return;
            }
            if (paths != null && paths.Length == 0) paths = null;
            OpenView(v, paths);
        }

        void ShotViews(string page)
        {
            if (page == "views") ViewsMenu().Show(bViews, new Point(0, bViews.Height));
            else if (page == "views-manage")
            {
                if (viewStore.User.Count == 0)
                {
                    SavedView mine = BuiltInViews.All()[0].Clone();
                    mine.Name = "Failed installs, last 4 hours";
                    mine.LastMinutes = 240;
                    mine.BuiltIn = false;
                    viewStore.User.Add(mine);
                    SavedView second = BuiltInViews.All()[4].Clone();
                    second.Name = "Client health on CONTOSO-LT0417";
                    second.BuiltIn = false;
                    viewStore.User.Add(second);
                }
                ShowShotPage(new ViewsForm(theme, viewStore), true);
            }
            else if (page == "views-edit")
            {
                SavedView seed = CurrentView();
                seed.Name = "Failed installs, last 4 hours";
                seed.LastMinutes = 240;
                ViewEditor d = new ViewEditor(seed, theme, "Save the current view", "Save", null);
                ShowShotPage(d, false);
            }
        }
    }
}
