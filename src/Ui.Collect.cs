namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.IO;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // A bar and two lines of text: what is being collected or unpacked now.
    public sealed class WorkCard : FluentControl, IMeasured
    {
        public string Title = "", Detail = "";
        public float Progress;

        public WorkCard()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
        }

        public int Measure(int width)
        {
            return Dpi.S(18) + Fonts.UiSemibold.Height + Dpi.S(12) + Dpi.S(4) + Dpi.S(10) + Fonts.Small.Height + Dpi.S(18);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            RectangleF r = new RectangleF(0, 0, Width - 1, Height - 1);
            Draw.Fill(g, r, Dpi.F(6), theme.Card);
            Draw.Stroke(g, r, Dpi.F(6), theme.Divider, 1f);
            int pad = Dpi.S(20);
            int y = Dpi.S(18);
            Draw.Text(g, Title, Fonts.UiSemibold, new Rectangle(pad, y, Width - pad * 2, Fonts.UiSemibold.Height + 2), theme.Text, Draw.Line);
            y += Fonts.UiSemibold.Height + Dpi.S(12);
            Draw.Fill(g, new RectangleF(pad, y, Width - pad * 2, Dpi.S(4)), Dpi.F(2), theme.Divider);
            Draw.Fill(g, new RectangleF(pad, y, Math.Max(Dpi.S(4), (Width - pad * 2) * Math.Min(1f, Progress)), Dpi.S(4)), Dpi.F(2), theme.Accent);
            y += Dpi.S(14);
            Draw.Text(g, Detail, Fonts.Small, new Rectangle(pad, y, Width - pad * 2, Fonts.Small.Height + 2), theme.Text2, Draw.Line | TextFormatFlags.PathEllipsis);
        }
    }

    // Collect logs: choose what to take from this PC or another computer, and save it as one zip.
    public sealed class CollectForm : PageForm
    {
        // Screenshots show made-up sizes and do not look at the PC.
        public static bool DemoMode;
        public static string DemoState = "";

        readonly FluentTextBox tComputer;
        readonly Segmented segRange;
        readonly Dictionary<string, FluentToggle> toggles = new Dictionary<string, FluentToggle>();
        readonly Dictionary<string, SettingRow> rows = new Dictionary<string, SettingRow>();
        readonly Dictionary<string, string> sizes = new Dictionary<string, string>();
        readonly WorkCard work = new WorkCard();
        SettingRow resultRow, adminRow;
        FlatButton bCollect, bOpenZip, bFolder;
        CollectCancel cancel;
        bool running;
        static int active;
        int sizeGen;

        // True while a collection of logs is being written: an update waits for it.
        public static bool Active
        {
            get { return active > 0; }
        }
        string zipPath;
        bool done;
        // What the window that opened this form does next.
        public bool Elevate;
        public string[] OpenAfter;

        static readonly int[] Ranges = { 0, 1, 7, 30 };

        public CollectForm(Theme t, string computer) : base("Collect logs", t)
        {
            Size = new Size(Dpi.S(900), Dpi.S(780));
            Add(new SectionTitle("Collect logs"));
            Add(new SettingRow(Glyph.Save, "One zip with the logs for a case", "Copies the logs you choose into one zip, to attach to a ticket or send on. Nothing is changed on the computer. Files that are in use are copied as they are now.", null));
            tComputer = new FluentTextBox(Glyph.Computer, "This computer");
            tComputer.Width = Dpi.S(260);
            tComputer.Text = computer ?? "";
            tComputer.Box.Leave += delegate { SizesAgain(); };
            tComputer.Box.KeyDown += delegate (object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SizesAgain(); } };
            Add(new SettingRow(Glyph.Computer, "Computer", "Leave it empty for this PC. For another computer LogVice uses its admin shares, like Browse. To use another account, connect to it in Browse first.", tComputer));
            segRange = new Segmented("Everything", "Last day", "7 days", "30 days");
            segRange.SetSilently(0);
            segRange.Changed += delegate { SizesAgain(); };
            SettingRow range = new SettingRow(Glyph.Recent, "Time range", "Files are chosen by the time they were last written. Event logs are always exported whole.", segRange);
            range.WrapAccessory = true;
            Add(range);
            Add(new SectionTitle("What to collect"));
            foreach (CollectKind k in Collector.Kinds)
            {
                FluentToggle tg = new FluentToggle();
                tg.SetSilently(k.Id != "mdm");
                toggles[k.Id] = tg;
                SettingRow row = new SettingRow(k.Id == "events" ? Glyph.Events : k.Id == "mdm" ? Glyph.Shield : Glyph.Folder, k.Title, k.What, tg);
                rows[k.Id] = row;
                Add(row);
            }
            CloseAs("Close", false);
            bCollect = Footer("Collect", true, delegate { Start(); });
            bOpenZip = Footer("Open the zip in LogVice", false, delegate { OpenZip(); });
            bFolder = Footer("Open folder", false, delegate { OpenFolder(); });
            bOpenZip.Visible = bFolder.Visible = false;
            Shown += delegate { SizesAgain(); if (DemoMode && DemoState == "done") ShowDemoDone(); };
        }

        CollectRoots Roots()
        {
            string pc = tComputer.Text.Trim();
            if (pc.Length == 0 || LogLocations.IsLocal(pc)) return CollectRoots.ForThisPc();
            return CollectRoots.ForComputer(pc);
        }

        int Days
        {
            get { return Ranges[Math.Max(0, Math.Min(Ranges.Length - 1, segRange.Selected))]; }
        }

        // The size of each group, found in the background.
        void SizesAgain()
        {
            if (running) return;
            int gen = ++sizeGen;
            if (DemoMode)
            {
                string[][] demo = { new string[] { "ccm", "42 files, 12.4 MB" }, new string[] { "intune", "9 files, 3.1 MB" }, new string[] { "wu", "17 files, 48.2 MB" }, new string[] { "cbs", "6 files, 22.9 MB" },
                    new string[] { "setup", "31 files, 8.7 MB" }, new string[] { "ts", "4 files, 1.6 MB" }, new string[] { "events", "10 files, 36.5 MB" }, new string[] { "mdm", "Size not known until it is made" } };
                foreach (string[] d in demo) SetSize(d[0], d[1]);
                return;
            }
            CollectRoots roots = Roots();
            foreach (CollectKind k in Collector.Kinds)
            {
                if (k.ThisPcOnly) { SetSize(k.Id, roots.Remote ? "Only on this PC" : Collector.MdmTool() != null ? "Size not known until it is made" : "MdmDiagnosticsTool.exe was not found"); toggles[k.Id].Enabled = !roots.Remote && Collector.MdmTool() != null; if (!toggles[k.Id].Enabled) toggles[k.Id].SetSilently(false); continue; }
                SetSize(k.Id, "Looking\u2026");
            }
            foreach (CollectKind k in Collector.Kinds)
            {
                if (k.ThisPcOnly) continue;
                string id = k.Id;
                Task.Factory.StartNew(delegate
                {
                    int files;
                    long bytes;
                    try { Collector.SizeOf(id, roots, out files, out bytes); }
                    catch (Exception) { files = 0; bytes = -1; }
                    string text = bytes < 0 ? "Not found" : files == 0 ? "Nothing found" : files.ToString("N0", CultureInfo.CurrentCulture) + (files == 1 ? " file, " : " files, ") + Fmt.Size(bytes);
                    SafeUi(delegate { if (gen == sizeGen) SetSize(id, text); });
                });
            }
        }

        bool workShown;

        void ShowWork()
        {
            if (!workShown) { Add(work); workShown = true; }
            work.Visible = true;
            Relayout();
            ScrollToEnd();
        }

        void HideWork()
        {
            if (workShown) { RemoveItem(work); workShown = false; }
            Relayout();
        }

        void SafeUi(Action a)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(a); } catch (InvalidOperationException) { }
        }

        void SetSize(string id, string text)
        {
            sizes[id] = text;
            SettingRow row = rows[id];
            CollectKind k = Collector.Find(id);
            row.Desc = k.What + "  " + text + ".";
            row.Invalidate();
            Relayout();
        }

        List<string> Chosen()
        {
            List<string> l = new List<string>();
            foreach (CollectKind k in Collector.Kinds) if (toggles[k.Id].On && toggles[k.Id].Enabled) l.Add(k.Id);
            return l;
        }

        void Start()
        {
            if (running) return;
            if (done) { ResetResult(); }
            List<string> kinds = Chosen();
            if (kinds.Count == 0) { Message("Choose at least one kind of logs to collect.", true); return; }
            CollectRoots roots = Roots();
            string name = Collector.DefaultName(roots.Computer, DateTime.Now);
            string path;
            if (DemoMode) path = Path.Combine(Path.GetTempPath(), name);
            else
            {
                using (SaveFileDialog d = new SaveFileDialog())
                {
                    d.Title = "Save the collected logs";
                    d.Filter = "Zip files (*.zip)|*.zip";
                    d.DefaultExt = "zip";
                    d.AddExtension = true;
                    d.FileName = name;
                    try
                    {
                        string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                        if (!string.IsNullOrEmpty(docs) && Directory.Exists(docs)) d.InitialDirectory = docs;
                    }
                    catch (Exception) { }
                    if (d.ShowDialog(this) != DialogResult.OK) return;
                    path = d.FileName;
                }
            }
            Telemetry.Count("collect_logs");
            running = true;
            active++;
            cancel = new CollectCancel();
            CollectRequest req = new CollectRequest();
            req.Roots = roots;
            req.Kinds = kinds;
            req.Days = Days;
            req.Now = DateTime.Now;
            req.Version = Program.Version;
            if (!roots.Remote)
            {
                req.ExportEvents = Collector.ExportWithWevtutil;
                if (Collector.MdmTool() != null) req.MdmReport = Collector.RunMdmReport;
            }
            zipPath = path;
            work.Title = roots.Remote ? "Collecting from " + roots.Computer : "Collecting from this PC";
            work.Detail = "Looking for files\u2026";
            work.Progress = 0;
            bCollect.Enabled = false;
            CloseAs("Cancel", false);
            ShowWork();
            Task.Factory.StartNew(delegate
            {
                CollectResult r;
                string err = null;
                if (roots.Remote && !LogLocations.Reachable(RemoteLogin.PathHost(roots.Computer), 8000, out err))
                {
                    r = new CollectResult();
                    r.Error = err + " To use another account, connect to the computer in Browse first.";
                }
                else
                {
                    long last = -1000;
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    r = Collector.Run(req, path, cancel, delegate (long d, long total, string file)
                    {
                        long now = sw.ElapsedMilliseconds;
                        if (now - last < 100) return;
                        last = now;
                        SafeUi(delegate
                        {
                            work.Progress = total > 0 ? (float)d / total : 0f;
                            work.Detail = Fmt.Size(d) + " of " + Fmt.Size(total) + "  \u00B7  " + file;
                            work.Invalidate();
                        });
                    });
                }
                SafeUi(delegate { Finished(r, req); });
            });
        }

        void ResetResult()
        {
            done = false;
            if (resultRow != null) { RemoveItem(resultRow); resultRow = null; }
            if (adminRow != null) { RemoveItem(adminRow); adminRow = null; }
            bOpenZip.Visible = bFolder.Visible = false;
            bOpenZip.Primary = false;
            bCollect.Text = "Collect";
            bCollect.Primary = true;
            bCollect.AutoWidth();
            bCollect.Width = Math.Max(bCollect.Width + Dpi.S(8), Dpi.S(96));
        }

        void Message(string text, bool problem)
        {
            work.Title = problem ? "Nothing was collected" : "Collect logs";
            work.Detail = text;
            work.Progress = 0;
            ShowWork();
        }

        void Finished(CollectResult r, CollectRequest req)
        {
            if (running && active > 0) active--;
            running = false;
            bCollect.Enabled = true;
            CloseAs("Close", false);
            HideWork();
            if (r.Cancelled) { Message("Cancelled. No zip was saved.", false); return; }
            if (r.Error != null) { Message(r.Error, true); return; }
            done = true;
            string what = r.Files == 1 ? "1 file" : r.Files.ToString("N0", CultureInfo.CurrentCulture) + " files";
            string skipped = r.Skipped.Count == 0 ? "" : " " + r.Skipped.Count.ToString("N0", CultureInfo.CurrentCulture) + (r.Skipped.Count == 1 ? " item was" : " items were") + " left out. " + Collector.SummaryName + " in the zip says which and why.";
            string zipSize = File.Exists(r.ZipPath) ? " (" + Fmt.Size(new FileInfo(r.ZipPath).Length) + ")" : "";
            resultRow = new SettingRow(Glyph.Check, "Collected " + what + " from " + req.Roots.Computer, Fmt.Size(r.Bytes) + " before zipping. Saved as " + r.ZipPath + zipSize + "." + skipped, null);
            Add(resultRow);
            if (r.Denied && (DemoMode || !Program.IsAdmin) && !req.Roots.Remote)
            {
                FlatButton restart = SmallButton("Restart as administrator", delegate { Elevate = true; Close(); });
                adminRow = new SettingRow(Glyph.Shield, "Some folders need administrator rights", "LogVice could not read them, so they are not in the zip. Restart LogVice as administrator, then collect again.", restart);
                Add(adminRow);
            }
            bOpenZip.Visible = bFolder.Visible = true;
            bCollect.Text = "Collect again";
            bCollect.Primary = false;
            bCollect.AutoWidth();
            bCollect.Width = Math.Max(bCollect.Width + Dpi.S(8), Dpi.S(96));
            bOpenZip.Primary = true;
            bCollect.Invalidate();
            bOpenZip.Invalidate();
            Relayout();
            ScrollToEnd();
        }

        void ShowDemoDone()
        {
            CollectResult r = new CollectResult();
            r.Files = 109;
            r.Bytes = 133 * 1024 * 1024;
            r.ZipPath = @"C:\Users\mwhite\Documents\CONTOSO-LT0417-logs-20261205-1032.zip";
            r.Denied = true;
            r.Skipped.Add(new CollectSkip("Setup and upgrade logs", @"C:\Windows\Panther\UnattendGC", "Needs administrator rights."));
            r.Skipped.Add(new CollectSkip("Windows event logs", "AAD/Operational", "The event log is not on the computer."));
            CollectRequest req = new CollectRequest();
            req.Roots = CollectRoots.ForThisPc();
            req.Roots.Computer = Demo.Computer;
            Finished(r, req);
        }

        void OpenFolder()
        {
            if (zipPath == null) return;
            try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + zipPath + "\""); } catch (Exception) { }
        }

        // Unpacks the zip into Temp and has the main window open its logs, merged.
        void OpenZip()
        {
            if (zipPath == null || !File.Exists(zipPath)) return;
            string folder = Path.Combine(Path.GetTempPath(), "LogVice-" + Path.GetFileNameWithoutExtension(zipPath));
            string zp = zipPath;
            bOpenZip.Enabled = false;
            work.Title = "Unpacking the logs";
            work.Detail = zp;
            work.Progress = 0.5f;
            ShowWork();
            Task.Factory.StartNew(delegate
            {
                List<string> paths = null;
                int left = 0;
                string err = null;
                try { paths = Collector.Unpack(zp, folder, 300, out left); }
                catch (Exception ex) { err = ex.Message; }
                SafeUi(delegate
                {
                    bOpenZip.Enabled = true;
                    HideWork();
                    if (err != null || paths == null || paths.Count == 0)
                    {
                        Message(err != null ? "The zip could not be unpacked. " + err : "The zip has no logs LogVice can read.", true);
                        return;
                    }
                    OpenAfter = paths.ToArray();
                    DialogResult = DialogResult.OK;
                    Close();
                });
            });
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (running && cancel != null) cancel.Cancelled = true;
            base.OnFormClosing(e);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && running) { cancel.Cancelled = true; return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }

    public sealed partial class MainForm
    {
        // Collect logs of this PC or another computer into one zip.
        void ShowCollect(string computer)
        {
            using (CollectForm f = new CollectForm(theme, computer))
            {
                f.ShowDialog(this);
                if (f.Elevate) { Elevate(OpenPaths()); return; }
                if (f.OpenAfter != null && f.OpenAfter.Length > 0)
                {
                    if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
                    OpenFiles(f.OpenAfter, false, false);
                }
            }
        }
    }
}
