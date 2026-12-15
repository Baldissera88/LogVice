namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Windows.Forms;

    // The IDs of an entry with their names, in the detail pane. A card is one ID: its name, the ID, and where the name came from.
    public sealed class IdPanel : FluentControl
    {
        public const string Heading = "IDs in this entry";
        List<IdLine> lines = new List<IdLine>();
        public readonly FlatButton Ask;
        public event Action<string> IdClicked;
        public event EventHandler AskClicked;
        readonly List<KeyValuePair<Rectangle, string>> cardRects = new List<KeyValuePair<Rectangle, string>>();
        int scroll, contentH, hotCard = -1;
        string note = "";

        public IdPanel()
        {
            TabStop = false;
            SetStyle(ControlStyles.Selectable, false);
            Ask = new FlatButton("Name the IDs", Glyph.None);
            Ask.Compact = true;
            Ask.Outline = true;
            Ask.AutoWidth();
            Ask.Width += Dpi.S(8);
            Ask.Click += Safe.Wrap(delegate { if (AskClicked != null) AskClicked(this, EventArgs.Empty); });
            Controls.Add(Ask);
        }

        public int Count
        {
            get { return lines.Count; }
        }

        // ids: the IDs of the entry. offer: show the button, and say what it does. note: a line under the cards.
        public void SetIds(List<IdLine> ids, bool offer, bool signedIn, string text)
        {
            lines = ids ?? new List<IdLine>();
            scroll = 0;
            note = text ?? "";
            Ask.Text = signedIn ? "Ask Intune again" : "Name the IDs";
            Ask.AutoWidth();
            Ask.Width += Dpi.S(8);
            Ask.Visible = offer;
            PlaceButton();
            Invalidate();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            Ask.ApplyTheme(t);
        }

        // The button sits at the right of the heading, so the cards keep all the height.
        int HeadH()
        {
            return Ask.Visible ? Ask.Height + Dpi.S(6) : Fonts.Small.Height + Dpi.S(8);
        }

        void PlaceButton()
        {
            Ask.Location = new Point(Math.Max(Dpi.S(16), Width - Ask.Width - Dpi.S(6)), 0);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PlaceButton();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            int max = Math.Max(0, contentH - Height);
            scroll = Math.Max(0, Math.Min(max, scroll - e.Delta / 120 * Dpi.S(40)));
            Invalidate();
            base.OnMouseWheel(e);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            if (contentH > Height) Focus();
        }

        int CardAt(Point p)
        {
            for (int i = 0; i < cardRects.Count; i++) if (cardRects[i].Key.Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = CardAt(e.Location);
            if (i != hotCard)
            {
                hotCard = i;
                Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            hotCard = -1;
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = CardAt(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left && IdClicked != null) IdClicked(cardRects[i].Value);
        }

        public static string KindText(string kind)
        {
            switch (kind)
            {
                case "app": return "App";
                case "script": return "Platform script";
                case "remediation": return "Remediation";
                case "profile": return "Configuration profile";
                case "policy": return "Settings policy";
                case "compliance": return "Compliance policy";
                case "group": return "Group";
                default: return "";
            }
        }

        static string From(IdLine l)
        {
            string kind = KindText(l.Kind);
            string src = l.Source == NameSource.Log ? "from the log" : "from Intune";
            return kind.Length > 0 ? kind + " \u00B7 " + src : src;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Surface);
            using (Pen p = new Pen(theme.Divider)) g.DrawLine(p, 0, Dpi.S(2), 0, Height - Dpi.S(2));
            int x = Dpi.S(16);
            int width = Width - x - Dpi.S(2);
            int y = -scroll;
            cardRects.Clear();
            int hh = HeadH();
            Draw.Text(g, Heading, Fonts.SmallSemibold, new Rectangle(x, y, Math.Max(10, width - (Ask.Visible ? Ask.Width + Dpi.S(8) : 0)), hh - Dpi.S(6)), theme.Text3, Draw.Line);
            y += hh + Dpi.S(2);
            for (int i = 0; i < lines.Count; i++)
            {
                IdLine l = lines[i];
                int pad = Dpi.S(6);
                int h = pad * 2 + Fonts.UiSemibold.Height + Fonts.MonoSmall.Height + Fonts.Small.Height + Dpi.S(2);
                Rectangle r = new Rectangle(x, y, width, h);
                cardRects.Add(new KeyValuePair<Rectangle, string>(r, l.Id));
                Color fill = i == hotCard ? Theme.Over(theme.Bg, theme.Hover) : theme.Bg;
                Draw.Fill(g, r, Dpi.F(6), fill);
                Color stripe = l.Name == null ? theme.Text3 : l.Source == NameSource.Log ? theme.OkFg : theme.Accent;
                Draw.Fill(g, new RectangleF(r.X, r.Y + Dpi.F(5), Dpi.F(3), r.Height - Dpi.F(10)), Dpi.F(1.5f), stripe);
                int tx = r.X + Dpi.S(12), tw = r.Width - Dpi.S(20);
                int ty = r.Y + pad;
                if (l.Name != null) Draw.Text(g, l.Name, Fonts.UiSemibold, new Rectangle(tx, ty, tw, Fonts.UiSemibold.Height), theme.Text, Draw.Line);
                else Draw.Text(g, "No name yet", Fonts.Ui, new Rectangle(tx, ty, tw, Fonts.UiSemibold.Height), theme.Text3, Draw.Line);
                ty += Fonts.UiSemibold.Height;
                Draw.Text(g, l.Id, Fonts.MonoSmall, new Rectangle(tx, ty, tw, Fonts.MonoSmall.Height), theme.Text2, Draw.Line);
                ty += Fonts.MonoSmall.Height + Dpi.S(2);
                Draw.Text(g, l.Name == null ? "Not in the log or the saved names" : From(l), Fonts.Small, new Rectangle(tx, ty, tw, Fonts.Small.Height), theme.Text3, Draw.Line);
                y += h + Dpi.S(6);
            }
            if (note.Length > 0)
            {
                int nh = Draw.WrapHeight(note, Fonts.Small, width);
                Draw.Text(g, note, Fonts.Small, new Rectangle(x, y, width, nh + 2), theme.Text2, Draw.Wrap);
                y += nh + Dpi.S(6);
            }
            contentH = y + scroll;
            // The heading and the button stay in place when the cards scroll under them.
            if (scroll > 0)
            {
                using (SolidBrush b = new SolidBrush(Surface)) g.FillRectangle(b, 1, 0, Width, hh + Dpi.S(2));
                Draw.Text(g, Heading, Fonts.SmallSemibold, new Rectangle(x, 0, Math.Max(10, width - (Ask.Visible ? Ask.Width + Dpi.S(8) : 0)), hh - Dpi.S(6)), theme.Text3, Draw.Line);
            }
        }
    }

    // Signs in to Microsoft Entra ID for the names of Intune IDs. By default through the browser, with a code as the other way.
    // The sign-in is read only and is kept in memory until LogVice closes.
    public sealed class SignInForm : PageForm
    {
        const int BrowserTimeoutSeconds = 180;

        // The account that signed in, or null when the dialog was closed before.
        public Account Account;

        readonly string loginHint;
        readonly SettingRow codeRow;
        readonly SettingRow statusRow;
        readonly FlatButton bOpen;
        readonly FlatButton bAnother;
        readonly FlatButton bSwitch;
        readonly ButtonStrip strip;
        ManualResetEvent run;
        int gen;
        bool browserMode;
        string browserUrl;
        DeviceCode code;
        string note;

        public SignInForm(Theme t, string loginHint) : this(t, loginHint, false) { }

        // preview shows the dialog as it looks while it waits for the browser, and starts nothing. For screenshots.
        public SignInForm(Theme t, string loginHint, bool preview) : base("Sign in to Intune", t)
        {
            this.loginHint = loginHint;
            Size = new Size(Dpi.S(720), Dpi.S(600));
            bOpen = SmallButton("Open the browser again", delegate { OpenAgain(); });
            bAnother = SmallButton("Use another account", delegate { StartRun(true, true, null); });
            bSwitch = SmallButton("Sign in with a code instead", delegate { StartRun(!browserMode, false, null); });
            bOpen.Enabled = false;
            strip = new ButtonStrip(bOpen, bAnother, bSwitch);
            codeRow = new SettingRow(Glyph.Shield, "Starting the sign-in\u2026", "", strip);
            codeRow.WrapAccessory = true;
            statusRow = new SettingRow(Glyph.Info, "Status", "Waiting for the sign-in service.", null);
            Add(new SectionTitle("Sign in"));
            Add(codeRow);
            Add(statusRow);
            Add(new SectionTitle("About"));
            Add(new SettingRow(Glyph.Info, "What this does",
                "LogVice signs in with the Microsoft Graph Command Line Tools app (or the client ID set in Settings) and asks for read-only permissions: " +
                string.Join(", ", SignInConfig.Permissions) + ". " +
                "It reads the names of apps, scripts, profiles, policies and groups, so the IDs in your logs can show a name. It changes nothing in Intune. " +
                "Only IDs are sent, never log text. The names are saved on this PC for the tenant for 7 days. The sign-in itself is not saved.", null));
            Add(new SettingRow(Glyph.Info, "Browser or code",
                "With the browser, LogVice opens the Microsoft sign-in page and your browser comes back to this PC on http://localhost. On a PC joined to Entra ID it often signs you in by itself. " +
                "With a code, you type a code on a web page instead. Your own app registration needs the redirect address http://localhost under Mobile and desktop applications for the browser.", null));
            FormClosed += delegate { if (run != null) run.Set(); };
            Shown += delegate
            {
                if (preview)
                {
                    browserMode = true;
                    codeRow.Title = "Sign in with your browser";
                    codeRow.Desc = "LogVice opens your browser. Sign in there. On a PC joined to Entra ID it often signs you in by itself.";
                    bOpen.Enabled = true;
                    ShowButtons(true, true, "Sign in with a code instead");
                    ShowStatus("Waiting for you to sign in in the browser\u2026 It stops after " + (BrowserTimeoutSeconds / 60) + " minutes. Cancel closes this window.");
                    return;
                }
                StartRun(true, false, null);
            };
            CloseAs("Cancel", false);
        }

        void ShowButtons(bool open, bool another, string swapText)
        {
            bOpen.Visible = open;
            bAnother.Visible = another;
            bSwitch.Visible = true;
            bSwitch.Text = swapText;
            bSwitch.AutoWidth();
            bSwitch.Width += Dpi.S(8);
            strip.Size = new Size(0, strip.Height);
            int x = 0;
            foreach (Control c in new Control[] { bOpen, bAnother, bSwitch })
            {
                if (!c.Visible) continue;
                c.Left = x;
                x += c.Width + Dpi.S(6);
            }
            strip.Width = Math.Max(0, x - Dpi.S(6));
            Relayout();
        }

        // Starts the sign-in again, in the browser or with a code. An earlier one that is still waiting is stopped.
        void StartRun(bool browser, bool another, string text)
        {
            if (run != null) run.Set();
            ManualResetEvent mine = new ManualResetEvent(false);
            run = mine;
            int g = ++gen;
            browserMode = browser;
            code = null;
            browserUrl = null;
            note = text;
            bOpen.Enabled = false;
            if (browser)
            {
                codeRow.Title = "Sign in with your browser";
                codeRow.Desc = "LogVice opens your browser. Sign in there. On a PC joined to Entra ID it often signs you in by itself.";
                bOpen.Text = "Open the browser again";
                ShowButtons(true, true, "Sign in with a code instead");
                ShowStatus("Starting\u2026");
                StartBrowser(g, mine, another);
            }
            else
            {
                codeRow.Title = "Getting a sign-in code\u2026";
                codeRow.Desc = text ?? "";
                bOpen.Text = "Copy code and open the sign-in page";
                ShowButtons(true, false, "Sign in with the browser instead");
                ShowStatus("Waiting for the sign-in service.");
                StartCode(g, mine);
            }
        }

        void StartBrowser(int g, ManualResetEvent mine, bool another)
        {
            Thread th = new Thread(delegate ()
            {
                Account acc = Account.New();
                BrowserSession s = null;
                try
                {
                    s = acc.StartBrowser(loginHint, another);
                    try { OpenUrl(s.Url); }
                    catch (Exception ex)
                    {
                        s.Dispose();
                        throw new SignInFallbackException("LogVice could not start the browser (" + ex.Message + ").");
                    }
                    string url = s.Url;
                    Ui(g, delegate
                    {
                        browserUrl = url;
                        bOpen.Enabled = true;
                        ShowStatus("Waiting for you to sign in in the browser\u2026 It stops after " + (BrowserTimeoutSeconds / 60) + " minutes. Cancel closes this window.");
                    });
                    acc.WaitBrowser(s, mine, BrowserTimeoutSeconds);
                    Finished(g, acc);
                }
                catch (OperationCanceledException) { }
                catch (SignInFallbackException ex)
                {
                    if (s != null) s.Dispose();
                    string m = ex.Message;
                    Ui(g, delegate { StartRun(false, false, m + " Signing in with a code instead."); });
                }
                catch (Exception ex)
                {
                    if (s != null) s.Dispose();
                    string m = ex.Message;
                    Ui(g, delegate { ShowStatus(m); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void StartCode(int g, ManualResetEvent mine)
        {
            Thread th = new Thread(delegate ()
            {
                Account acc = Account.New();
                try
                {
                    DeviceCode d = acc.Start();
                    Ui(g, delegate
                    {
                        code = d;
                        codeRow.Title = "Code: " + d.UserCode;
                        codeRow.Desc = (note != null ? note + " " : "") + "Open " + d.VerificationUri + ", enter the code and sign in with an account that can read Intune. The code works for " + (d.ExpiresIn / 60) + " minutes.";
                        bOpen.Enabled = true;
                        ShowStatus("Waiting for you to sign in\u2026");
                    });
                    acc.Wait(d, mine, null);
                    Finished(g, acc);
                }
                catch (OperationCanceledException) { }
                catch (Exception ex)
                {
                    string m = ex.Message;
                    Ui(g, delegate { ShowStatus(m); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void Finished(int g, Account acc)
        {
            Ui(g, delegate
            {
                Account = acc;
                Front.Bring(this);
                DialogResult = DialogResult.OK;
                Close();
            });
        }

        void ShowStatus(string text)
        {
            statusRow.Desc = text;
            Relayout();
        }

        void Ui(int g, MethodInvoker a)
        {
            try
            {
                if (IsDisposed || g != gen || (run != null && run.WaitOne(0))) return;
                BeginInvoke((MethodInvoker)delegate
                {
                    try { if (g == gen) a(); }
                    catch (Exception ex) { Safe.Report(ex); }
                });
            }
            catch (Exception) { }
        }

        void OpenAgain()
        {
            if (browserMode)
            {
                if (browserUrl == null) return;
                try { OpenUrl(browserUrl); }
                catch (Exception ex) { ShowStatus("The browser could not be opened: " + ex.Message + ". Use Sign in with a code instead."); }
                return;
            }
            if (code == null) return;
            try { Clipboard.SetText(code.UserCode); } catch (Exception) { }
            string url = code.VerificationUri.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? code.VerificationUri : "https://microsoft.com/devicelogin";
            try { OpenUrl(url); }
            catch (Exception ex) { ShowStatus("The browser could not be opened: " + ex.Message + ". Open " + url + " yourself."); }
        }

        // Opens an https address in the default browser.
        static void OpenUrl(string url)
        {
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("not a sign-in address");
            // Through the signed-in user's shell, so the browser does not run as administrator.
            if (Program.IsAdmin) Process.Start(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "\"" + url + "\"");
            else Process.Start(url);
        }
    }

    // Brings a window of LogVice in front of the browser.
    public static class Front
    {
        [DllImport("user32.dll")]
        static extern bool SetForegroundWindow(IntPtr hWnd);

        public static void Bring(Form f)
        {
            try
            {
                if (f == null || f.IsDisposed) return;
                if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                f.Activate();
                SetForegroundWindow(f.Handle);
            }
            catch (Exception) { }
        }
    }

    // One lookup of names in Intune, on a background thread. It never touches the window: the caller shows the result.
    public static class NameJob
    {
        public sealed class Result
        {
            public int Named, Total;
            public List<string> Problems = new List<string>();
            public string Sentence;
        }

        // Where the IDs are taken from: the rows of the open logs. Set by the window.
        public static Func<Store> StoreSource;
        static int running;

        public static bool Running
        {
            get { return Thread.VolatileRead(ref running) != 0; }
        }

        // The IDs of the rows, at most max. The rows are not changed.
        public static HashSet<string> IdsOf(Store s, int max)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
            if (s == null) return ids;
            int n = s.Count;
            for (int i = 0; i < n && ids.Count < max; i++)
            {
                string m = s.Msg[i];
                if (m != null) IntuneIds.Collect(m, ids, max);
            }
            return ids;
        }

        // Starts a lookup with the signed-in account. done runs on the lookup's thread. False when one runs already.
        public static bool Start(Account acc, Store store, string extraMessage, WaitHandle cancel, Action<Result> done)
        {
            if (acc == null || Interlocked.CompareExchange(ref running, 1, 0) != 0) return false;
            Thread th = new Thread(delegate ()
            {
                Result res = new Result();
                try
                {
                    HashSet<string> seen = IdsOf(store, 20000);
                    if (extraMessage != null) IntuneIds.Collect(extraMessage, seen, 21000);
                    List<string> wanted = new List<string>();
                    foreach (string id in seen) if (!IdNames.Book.IsAbsent(id)) wanted.Add(id);
                    res.Total = seen.Count;
                    NameReadResult r = NameReader.Read(new GraphApi(acc, cancel), wanted, DateTime.UtcNow, cancel);
                    string tenant = acc.TenantId;
                    if (!SignInConfig.IsGuid(tenant)) tenant = "00000000-0000-0000-0000-000000000001";
                    IdNames.Book.Store(tenant, r.Names);
                    int named = 0;
                    foreach (NameEntry e in r.Names.Values) if (!e.Absent) named++;
                    res.Named = named;
                    res.Problems.AddRange(r.Problems);
                    res.Sentence = r.Problems.Count > 0 ? r.Problems[0] : named + " names from Intune are saved on this PC for 7 days.";
                }
                catch (OperationCanceledException) { res.Sentence = "Stopped."; }
                catch (Exception ex)
                {
                    res.Sentence = GraphErrors.Sentence(ex);
                    res.Problems.Add(res.Sentence);
                }
                finally { Interlocked.Exchange(ref running, 0); }
                LastSentence = res.Sentence;
                try { if (done != null) done(res); } catch (Exception) { }
            });
            th.IsBackground = true;
            th.Start();
            return true;
        }

        public static string LastSentence = "";
    }

    public sealed partial class MainForm
    {
        IdPanel idPanel;
        int namesDrawn = -1;
        ManualResetEvent namesCancel;
        string idEntryMsg;

        static readonly string[] IntuneLogs = { "intunemanagementextension", "appworkload", "agentexecutor", "healthscripts", "clienthealth", "win32appinventory", "devicehealthmonitoring", "intunewindowsagent" };

        void InitNames()
        {
            namesCancel = new ManualResetEvent(false);
            idPanel = new IdPanel();
            idPanel.Dock = DockStyle.Right;
            idPanel.Width = Dpi.S(340);
            idPanel.Visible = false;
            body.Controls.Add(idPanel);
            body.Controls.SetChildIndex(idPanel, 2);
            idPanel.IdClicked += delegate (string id) { Menus.Copy(id); };
            idPanel.AskClicked += delegate { NameTheIds(); };
            body.Resize += delegate { LayoutSide(); };
            NameJob.StoreSource = delegate { return st; };
            // The saved names are read in the background, so a large file does not slow the start.
            ThreadPool.QueueUserWorkItem(delegate
            {
                IdNames.Book.Load();
                SafeInvoke(NamesChanged);
            });
            FormClosed += delegate { namesCancel.Set(); };
        }

        void ThemeNames(Theme t)
        {
            if (idPanel != null) idPanel.ApplyTheme(t);
            if (watchForm != null && !watchForm.IsDisposed) watchForm.ApplyTheme(t);
            if (watchTray != null) watchTray.ApplyTheme(t);
        }

        // The names in the new rows of the logs: after a load, and after Live adds rows.
        void NamesLearn(int from)
        {
            if (from == 0) { IdNames.UseDemo(demoMode); NamesChanged(); }
            Store s = st;
            int to = s.Count;
            if (to <= from) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                int added = 0;
                try
                {
                    for (int i = from; i < to; i++)
                    {
                        string m = s.Msg[i];
                        if (m != null && m.Length >= 40) added += IdNames.Book.Learn(m);
                    }
                }
                catch (Exception) { }
                if (added > 0) SafeInvoke(NamesChanged);
            });
        }

        // New names are known: the list and the open entry are drawn again, and a filter that matches names is made again.
        void NamesChanged()
        {
            if (IsDisposed || grid == null) return;
            int v = IdNames.Book.Version;
            if (v == namesDrawn) return;
            namesDrawn = v;
            grid.Invalidate();
            ShowIdNames(idEntryMsg);
            if (tFilter.Text.Length > 0)
            {
                bool bad;
                Regex rx = MakeRx(tFilter.Text, out bad);
                if (!bad && rx != null && (filterRx == null || filterRx.ToString() != rx.ToString())) ApplyFilterText();
            }
        }

        // The IDs of the entry in the detail pane. A null message hides the list.
        void ShowIdNames(string msg)
        {
            idEntryMsg = msg;
            if (idPanel == null) return;
            List<IdLine> lines = msg == null || !IdNames.Enabled ? new List<IdLine>() : IdNames.InEntry(msg);
            bool named = false, unnamed = false;
            foreach (IdLine l in lines) { if (l.Name != null) named = true; else unnamed = true; }
            bool intune = false;
            int p = CurPos();
            if (p >= 0)
            {
                string log = st.Sources[st.Src[view[p]]].Name.ToLowerInvariant();
                foreach (string n in IntuneLogs) if (log.IndexOf(n, StringComparison.Ordinal) >= 0) intune = true;
            }
            bool show = lines.Count > 0 && (named || intune);
            bool offer = show && unnamed && !IdNames.GraphOff;
            Account acc = Account.Current;
            idPanel.SetIds(lines, offer, acc != null && acc.SignedIn, "");
            idPanel.Visible = show;
            LayoutSide();
        }

        // The list of IDs and the list of codes share the right side of the message.
        void LayoutSide()
        {
            if (idPanel == null || body == null) return;
            int avail = body.Width;
            bool both = idPanel.Visible && codes.Visible;
            int idW = Math.Max(Dpi.S(220), Math.Min(Dpi.S(340), avail * (both ? 36 : 40) / 100));
            int codeW = both ? Math.Max(Dpi.S(200), Math.Min(Dpi.S(340), avail * 28 / 100)) : Dpi.S(340);
            if (idPanel.Width != idW) idPanel.Width = idW;
            if (codes.Width != codeW) codes.Width = codeW;
        }

        // The button in the detail pane: sign in if needed, then look the IDs up.
        void NameTheIds()
        {
            if (IdNames.GraphOff) return;
            Account acc = Account.Current;
            if (acc == null || !acc.SignedIn)
            {
                using (SignInForm f = new SignInForm(theme, null))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || f.Account == null) return;
                    Account.Current = f.Account;
                    Telemetry.Count("names_signin");
                }
                acc = Account.Current;
            }
            RunNameLookup(acc);
        }

        void RunNameLookup(Account acc)
        {
            Telemetry.Count("names_lookup");
            Note("Asking Intune for names\u2026");
            string msg = idEntryMsg;
            if (!NameJob.Start(acc, st, msg, namesCancel, delegate (NameJob.Result r)
            {
                SafeInvoke(delegate
                {
                    Note(r.Sentence ?? "");
                    NamesChanged();
                    ShowIdNames(idEntryMsg);
                });
            })) Note("A lookup is already running.");
        }
    }

    // The Intune names page of Settings.
    public sealed partial class SettingsDialog
    {
        void BuildNames(List<Control> l)
        {
            FluentToggle show = Toggle(IdNames.ShowPref, true, delegate (bool on) { IdNames.Reload(); });
            l.Add(Bind("namesshow", new SettingRow(Glyph.Text, "Show names next to IDs", null, show)));
            if (IdNames.GraphOff)
            {
                l.Add(new SettingRow(Glyph.Shield, "Names from Intune", "Your organization has turned this off with the policy value " + GraphPolicy.DisableValue + ". Names from the logs and the saved names still show.", null));
                return;
            }
            Account acc = Account.Current;
            bool signed = acc != null && acc.SignedIn;
            FlatButton bIn = SmallButton(signed ? "Sign out" : "Sign in", delegate
            {
                if (Account.Current != null && Account.Current.SignedIn)
                {
                    Account.Current.SignOut();
                    Account.Current = null;
                    Remake(SettingsCatalog.Names);
                    return;
                }
                using (SignInForm f = new SignInForm(theme, null))
                {
                    if (f.ShowDialog(this) != DialogResult.OK || f.Account == null) return;
                    Account.Current = f.Account;
                    Telemetry.Count("names_signin");
                }
                Remake(SettingsCatalog.Names);
            });
            bIn.Primary = !signed;
            bIn.Outline = signed;
            bIn.ApplyTheme(theme);
            l.Add(Bind("namesaccount", new SettingRow(Glyph.User, "Intune account", signed ? (acc.Upn ?? acc.DisplayName ?? "Signed in") : "Not signed in. Sign in to ask Intune for names.", bIn)));
            SettingRow tenant = Bind("namestenant", new SettingRow(Glyph.Server, "Tenant", null, null));
            string tid = signed ? acc.TenantId : IdNames.Book.ActiveTenant;
            tenant.Value = string.IsNullOrEmpty(tid) ? "None yet" : tid;
            tenant.MonoValue = !string.IsNullOrEmpty(tid);
            l.Add(tenant);
            SettingRow refresh = null;
            FlatButton bRefresh = SmallButton("Refresh names", delegate
            {
                Account a = Account.Current;
                if (a == null || !a.SignedIn) { refresh.Desc = "Sign in first."; refresh.Invalidate(); return; }
                Telemetry.Count("names_lookup");
                refresh.Desc = "Asking Intune\u2026";
                Relayout();
                Store s = NameJob.StoreSource != null ? NameJob.StoreSource() : null;
                if (!NameJob.Start(a, s, null, null, delegate (NameJob.Result r)
                {
                    try
                    {
                        BeginInvoke((MethodInvoker)delegate
                        {
                            refresh.Desc = r.Sentence;
                            Relayout();
                            if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
                        });
                    }
                    catch (Exception) { }
                })) { refresh.Desc = "A lookup is already running."; Relayout(); }
            });
            bRefresh.Enabled = signed;
            refresh = Bind("namesrefresh", new SettingRow(Glyph.Reload, "Refresh names", NameJob.LastSentence.Length > 0 ? NameJob.LastSentence : null, bRefresh));
            l.Add(refresh);
            int cached = IdNames.Book.CachedCount(IdNames.Book.ActiveTenant);
            SettingRow clear = null;
            FlatButton bClear = SmallButton("Clear the cache", delegate
            {
                IdNames.Book.ClearCache(null);
                clear.Desc = "The saved names are removed.";
                Relayout();
                if (SettingsChanged != null) SettingsChanged(this, EventArgs.Empty);
            });
            clear = Bind("namescache", new SettingRow(Glyph.Folder, "Clear the cache", cached + " names are saved on this PC for this tenant, in " + NameBook.DefaultPath() + ".", bClear));
            l.Add(clear);
            string policy = GraphPolicy.ClientId;
            FluentTextBox client = new FluentTextBox(Glyph.None, SignInConfig.DefaultClientId);
            client.Width = Dpi.S(300);
            string saved = Settings.Get(SignInConfig.ClientIdPref);
            client.Text = policy ?? saved ?? "";
            if (policy != null) client.Box.ReadOnly = true;
            client.Box.Leave += Safe.Wrap(delegate
            {
                string t = client.Text.Trim();
                if (t.Length == 0) { Settings.Remove(SignInConfig.ClientIdPref); client.Invalid = false; client.Badge = ""; return; }
                if (!SignInConfig.IsGuid(t)) { client.Invalid = true; client.Badge = "Not an ID"; return; }
                client.Invalid = false;
                client.Badge = "";
                Settings.Set(SignInConfig.ClientIdPref, SignInConfig.CleanGuid(t));
            });
            SettingRow cid = Bind("namesclient", new SettingRow(Glyph.Code, "Client ID", policy != null ? "Set by your organization with the policy value " + GraphPolicy.ClientIdValue + "." : null, client));
            l.Add(cid);
        }
    }
}
