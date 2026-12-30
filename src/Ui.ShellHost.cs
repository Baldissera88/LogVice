namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Windows.Forms;

    // The new layout: one window, one set of state, two chromes. The classic header is hidden and the sidebar and top
    // bar show. The log list, the filters, the findings and everything that holds state stay the same objects in the same
    // places. The other places of the sidebar are pages that fill the window while they show.
    public sealed partial class MainForm
    {
        static class RedrawNative
        {
            [DllImport("user32.dll")]
            public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        }

        const string OpenState = "open";

        ShellSidebar sidebar;
        ShellTopBar topBar;
        ShellContext shellCtx;
        // The layout a policy fixes ("classic" or "new"), or null.
        string layoutPolicy;
        bool newLayout;
        readonly Dictionary<string, IShellPage> shellPages = new Dictionary<string, IShellPage>();
        // The views of the pages of the new layout, as they are put over the window.
        readonly List<Control> pageViews = new List<Control>();
        // The page of the new layout that is shown, or null: the log list or Browse, or the classic layout.
        IShellPage activePage;
        readonly PlaceHistory places = new PlaceHistory();
        bool shellNavigating, openedNarrow, foldSaved, foldNoted, browseReady;
        LogLocation pendingBrowse;

        // Background work must not show the log list over a page.
        bool LogsHidden
        {
            get { return newLayout && activePage != null; }
        }

        // The sidebar and the top bar are made hidden, and shown only when the layout choice says new.
        void BuildShell()
        {
            foldSaved = Program.Options.Fold || Settings.GetBool("SidebarFolded", false);
            try { layoutPolicy = LayoutChoice.FromPolicy(new LiveRegistry()); }
            catch (Exception) { layoutPolicy = null; }
            sidebar = new ShellSidebar();
            sidebar.Visible = false;
            topBar = new ShellTopBar();
            topBar.Back.Click += Safe.Wrap(delegate { NavGo(false); });
            topBar.Forward.Click += Safe.Wrap(delegate { NavGo(true); });
            topBar.OpenButton.Click += Safe.Wrap(delegate { OpenMenu().Show(topBar.OpenButton, new Point(0, topBar.OpenButton.Height)); });
            topBar.Stop.Click += Safe.Wrap(delegate { if (loadTok != null) loadTok.State = 1; });
            topBar.Live.Click += Safe.Wrap(delegate { if (!bLive.Checked) Telemetry.Count("live_on"); SetLive(!bLive.Checked); });
            topBar.Watch.Click += Safe.Wrap(delegate { ToggleWatchWindow(); });
            topBar.Save.Click += Safe.Wrap(delegate { SaveMenu().Show(topBar.Save, new Point(0, topBar.Save.Height)); });
            topBar.ThemeButton.Click += Safe.Wrap(delegate { CycleTheme(); });
            topBar.Search.OpenRequested += delegate (string text) { Safe.Run(delegate { OpenPalette(text); }); };
            topBar.Crumb.PartClicked += delegate (CrumbPart part, Rectangle at) { Safe.Run(delegate { CrumbClicked(part, at); }); };
            // Added last, so they are docked first: the sidebar on the full height, the top bar right of it.
            Controls.Add(topBar);
            Controls.Add(sidebar);
            sidebar.Picked += delegate (string id) { Safe.Run(delegate { SidebarPicked(id); }); };
            Resize += delegate { FitSidebar(); };
            shellCtx = new ShellContext();
            shellCtx.Theme = delegate { return theme; };
            shellCtx.Go = delegate (string id, string state) { ShowPlace(id, state, true); };
            shellCtx.Note = delegate (string text) { Note(text); };
            shellCtx.IsShot = delegate { return Program.Options.Shot != null; };
            string choice = LayoutChoice.Resolve(layoutPolicy, Settings.Get(LayoutChoice.PrefKey), Program.Options.Layout, Program.Options.Shot != null);
            if (choice == LayoutChoice.New) ShowNewChrome(true);
            start.TryShown = !newLayout && LayoutChoice.CanSwitch(layoutPolicy);
        }

        // Only the chrome: the header goes, the sidebar and the top bar come. What fills the window is not touched.
        void ShowNewChrome(bool toNew)
        {
            newLayout = toNew;
            AboutForm.LayoutKeys = toNew;
            header.Visible = !toNew;
            sidebar.Visible = toNew;
            topBar.Visible = toNew;
            if (toNew) FitSidebar();
        }

        // Narrower than 1200 px, the sidebar folds by itself. Wider, it follows the saved choice.
        void FitSidebar()
        {
            if (sidebar == null || !newLayout) return;
            sidebar.Folded = ShellFold.ShouldFold(ClientSize.Width, foldSaved, Dpi.Scale, openedNarrow);
            sidebar.FitHeight();
            topBar.Place();
        }

        // Ctrl+B and Fold to icons work at every width: in a narrow window they open or close the folded sidebar for this
        // session, in a wide one they change the saved choice.
        void ToggleSidebar()
        {
            Telemetry.Count("sidebar_fold");
            if (ShellFold.IsNarrow(ClientSize.Width, Dpi.Scale)) openedNarrow = !openedNarrow;
            else
            {
                foldSaved = !sidebar.Folded;
                Settings.SetBool("SidebarFolded", foldSaved);
            }
            FitSidebar();
        }

        void SidebarPicked(string id)
        {
            if (id == ShellPlaces.Settings) { OpenSettings(null); return; }
            if (ShellPlaces.Is(id)) { ShowPlace(id, null, true); return; }
            Rectangle r = sidebar.BoundsOf(id);
            Point at = new Point(r.Right + Dpi.S(4), r.Top);
            switch (id)
            {
                case ShellTools.Follow: FollowItemDialog(viewKind == ViewKind.Browse && activePage == null ? browse.Computer : null); break;
                case ShellTools.Compare: if (cmp != null) ShowPlace(ShellPlaces.Logs, null, true); else ShowCompare(null); break;
                case ShellTools.Collect: ShowCollect(null); break;
                case ShellTools.Lookup: ShowLookup(null); break;
                case ShellTools.Tools: ToolsMenu().Show(sidebar, at); break;
                case ShellTools.Help: HelpMenu().Show(sidebar, at); break;
                case ShellTools.Fold: ToggleSidebar(); break;
            }
        }

        // The four tools in one menu, when the window is too low for their rows.
        ContextMenuStrip ToolsMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Follow an item\u2026", "Ctrl+I", delegate { FollowItemDialog(null); });
            Menus.Add(m, "Compare two logs\u2026", delegate { ShowCompare(null); });
            Menus.Add(m, "Collect logs\u2026", delegate { ShowCollect(null); });
            Menus.Add(m, "Error lookup", "Ctrl+L", delegate { ShowLookup(null); });
            return m;
        }

        void ShowHelpMenu()
        {
            if (newLayout)
            {
                Rectangle r = sidebar.BoundsOf(ShellTools.Help);
                HelpMenu().Show(sidebar, new Point(r.Right + Dpi.S(4), r.Top));
            }
            else HelpMenu().Show(bHelp, new Point(bHelp.Width, bHelp.Height), ToolStripDropDownDirection.BelowLeft);
        }

        // ---------- switching ----------

        // Always through BeginInvoke from a page, a menu or a settings handler, never on the stack of one.
        void SetLayoutLater(bool toNew, bool save)
        {
            try { BeginInvoke((MethodInvoker)delegate { Safe.Run(delegate { SetLayout(toNew, save); }); }); }
            catch (Exception) { }
        }

        static bool OnMono
        {
            get { return Type.GetType("Mono.Runtime") != null; }
        }

        void BeginRedraw()
        {
            if (OnMono || !IsHandleCreated) return;
            try { RedrawNative.SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); } catch (Exception) { }
        }

        void EndRedraw()
        {
            if (OnMono || !IsHandleCreated) return;
            try { RedrawNative.SendMessage(Handle, 0x000B, new IntPtr(1), IntPtr.Zero); } catch (Exception) { }
        }

        // Switches the layout without a restart. The log list, the filters, the findings, Live and Watch are the same in
        // both, so nothing is read again.
        void SetLayout(bool toNew, bool save)
        {
            if (!LayoutChoice.CanSwitch(layoutPolicy)) return;
            if (save)
            {
                Settings.Set(LayoutChoice.PrefKey, toNew ? LayoutChoice.New : LayoutChoice.Classic);
                if (toNew) Telemetry.Count("layout_new"); else Telemetry.Count("layout_classic");
            }
            if (toNew == newLayout) return;
            if (palette != null && palette.IsOpen) palette.Dismiss();
            string from = CurrentPlace();
            SaveActiveState();
            KeepSplit();
            BeginRedraw();
            SuspendLayout();
            try
            {
                DeactivateActive();
                foreach (Control v in pageViews) v.Visible = false;
                if (toNew && homeMode) { homeMode = false; ShowStart(); }
                ShowNewChrome(toNew);
                content.Visible = true;
            }
            finally
            {
                ResumeLayout(true);
                EndRedraw();
            }
            places.Clear();
            if (toNew)
            {
                string land = from == ShellPlaces.Browse ? ShellPlaces.Browse : from == ShellPlaces.Home ? ShellPlaces.Home : ShellPlaces.Logs;
                ShowPlace(land, null, true);
            }
            else
            {
                if (from == ShellPlaces.Browse) ShowView(ViewKind.Browse);
                else
                {
                    ShowView(ViewKind.Logs);
                    if (from == ShellPlaces.Findings && st.Sources.Count > 0) { fdOpen = true; SyncFindings(); }
                    else if (from == ShellPlaces.Home && st.Sources.Count > 0) { homeMode = true; ShowStart(); }
                }
                UpdateNav();
            }
            RestoreSplit();
            start.TryShown = !newLayout && LayoutChoice.CanSwitch(layoutPolicy);
            ApplyShellTheme();
            SyncShell();
            FocusPlace();
            Invalidate(true);
        }

        void ApplyShellTheme()
        {
            if (topBar != null) topBar.SetTheme(theme.Name);
        }

        // ---------- places ----------

        // The place the window shows now. Classic: Browse, Home (the start page) or Logs.
        string CurrentPlace()
        {
            if (activePage != null) return activePage.Id;
            if (viewKind == ViewKind.Browse) return ShellPlaces.Browse;
            if (!newLayout && (homeMode || (st.Sources.Count == 0 && !loading))) return ShellPlaces.Home;
            return ShellPlaces.Logs;
        }

        IShellPage PageFor(string id)
        {
            IShellPage p;
            if (shellPages.TryGetValue(id, out p)) return p;
            switch (id)
            {
                case ShellPlaces.Home: p = MakeHomePage(); break;
                case ShellPlaces.Findings: p = MakeFindingsPage(); break;
                case ShellPlaces.Views: p = MakeViewsPage(); break;
                case ShellPlaces.Recent: p = MakeRecentPage(); break;
                case ShellPlaces.Settings: p = MakeSettingsPage(); break;
                default: return null;
            }
            if (p == null) return null;
            shellPages[id] = p;
            Control v = p.View;
            if (v != null)
            {
                v.Visible = false;
                HookDrop(v);
                Controls.Add(v);
                Controls.SetChildIndex(v, 0);
                pageViews.Add(v);
            }
            Control h = p.Head;
            if (h != null)
            {
                h.Dock = DockStyle.Top;
                h.Visible = false;
                Controls.Add(h);
                // Docked after the top bar and before the classic header.
                Controls.SetChildIndex(h, Controls.GetChildIndex(header) + 1);
            }
            IShellPage page = p;
            p.StateChanged += delegate { if (page == activePage) SaveActiveState(); };
            p.ApplyTheme(theme);
            return p;
        }

        void SaveActiveState()
        {
            PlaceEntry e = places.Current;
            if (activePage == null || e == null || e.Kind != PlaceEntry.Page || e.PageId != activePage.Id) return;
            try { e.State = activePage.SaveState(); }
            catch (Exception) { }
        }

        // Leaving the log list: the entry of the history keeps how the logs are now.
        void SaveLogsEntry()
        {
            PlaceEntry e = places.Current;
            if (e == null || e.Kind != PlaceEntry.Logs || activePage != null || viewKind != ViewKind.Logs) return;
            if (st.Sources.Count == 0 || loading || cmp != null) return;
            try { e.Session = Snapshot(); }
            catch (Exception) { }
        }

        void DeactivateActive()
        {
            IShellPage p = activePage;
            if (p == null) return;
            activePage = null;
            try { p.Deactivate(); }
            catch (Exception ex) { Safe.Report(ex); }
            if (p.Head != null) p.Head.Visible = false;
            if (p.View != null) p.View.Visible = false;
        }

        // The height of the detail pane of the log list, kept while a page hides the list so it comes back as it was.
        int keepDetail;

        void KeepSplit()
        {
            if (split.Visible && !split.Panel2Collapsed && split.Panel2.Height > Dpi.S(40)) keepDetail = split.Panel2.Height;
        }

        void RestoreSplit()
        {
            if (keepDetail <= 0 || !split.Visible || split.Panel2Collapsed) return;
            try
            {
                int want = split.Height - keepDetail - split.SplitterWidth;
                if (want >= split.Panel1MinSize && split.Height - want - split.SplitterWidth >= split.Panel2MinSize && want != split.SplitterDistance) split.SplitterDistance = want;
            }
            catch (Exception) { }
        }

        void HideLogStack()
        {
            KeepSplit();
            content.Visible = false;
            chipRow.Visible = false;
            filterBar.Visible = false;
            timeline.Visible = false;
            cmpBar.Visible = false;
        }

        // Shows a place of the new layout (or the nearest thing in the classic layout). record: Back goes here. A state of
        // "open" says that logs are about to be read, so Logs shows even while nothing is open.
        void ShowPlace(string id, string state, bool record)
        {
            if (!ShellPlaces.Is(id)) return;
            if (!newLayout) { ClassicPlace(id, state); return; }
            bool opening = state == OpenState;
            if (opening) state = null;
            bool any = st.Sources.Count > 0 || loading || cmp != null;
            if (id == ShellPlaces.Logs && !any && !opening)
            {
                Note("No logs open. Open a log or pick a recent one.");
                id = ShellPlaces.Home;
                state = null;
            }
            else if (id == ShellPlaces.Findings && (!FindingsOn || st.Sources.Count == 0 || loading || cmp != null))
            {
                if (!FindingsOn) Note("Known problems are turned off. Turn on Look for known problems in Settings > Reading.");
                else Note(any ? "The findings are ready when the logs have been read." : "Open some logs first, then see the known problems in them.");
                id = any ? ShellPlaces.Logs : ShellPlaces.Home;
                state = null;
            }
            SaveActiveState();
            SaveLogsEntry();
            IShellPage page = ShellPlaces.HasPage(id) ? PageFor(id) : null;
            if (palette != null && palette.IsOpen) palette.Dismiss();
            SuspendLayout();
            try
            {
                DeactivateActive();
                if (page != null)
                {
                    HideLogStack();
                    activePage = page;
                    if (page.Head != null) page.Head.Visible = true;
                    page.View.Visible = true;
                    page.View.BringToFront();
                }
                else
                {
                    foreach (Control v in pageViews) v.Visible = false;
                    content.Visible = true;
                    if (id == ShellPlaces.Browse)
                    {
                        LogLocation select = pendingBrowse;
                        pendingBrowse = null;
                        if (select != null || !browseReady) { browseReady = true; OpenBrowseNow(select); }
                        else ShowView(ViewKind.Browse);
                    }
                    else ShowView(ViewKind.Logs);
                }
            }
            finally { ResumeLayout(true); }
            if (page == null && id != ShellPlaces.Browse) RestoreSplit();
            if (page != null)
            {
                IShellPage p = page;
                Safe.Run(delegate { p.Activate(shellCtx, state); });
                CountPage(id);
            }
            if (record && !shellNavigating) RecordPlace(id);
            SyncShell();
            FocusPlace();
        }

        static void CountPage(string id)
        {
            switch (id)
            {
                case ShellPlaces.Home: Telemetry.Count("page_home"); break;
                case ShellPlaces.Findings: Telemetry.Count("page_findings"); break;
                case ShellPlaces.Views: Telemetry.Count("page_views"); break;
                case ShellPlaces.Recent: Telemetry.Count("page_recent"); break;
            }
        }

        // The classic layout has no pages: each place is the nearest thing it has.
        void ClassicPlace(string id, string state)
        {
            switch (id)
            {
                case ShellPlaces.Home: ShowWelcome(); break;
                case ShellPlaces.Logs: ShowView(ViewKind.Logs); LeaveHome(); break;
                case ShellPlaces.Findings: ShowFindingsBeside(); break;
                case ShellPlaces.Views: ManageViews(); break;
                case ShellPlaces.Browse: OpenBrowse(null); break;
                case ShellPlaces.Recent: ShowWelcome(); break;
                case ShellPlaces.Settings: OpenSettings(null); break;
            }
        }

        // The Findings panel next to the list, in either layout.
        void ShowFindingsBeside()
        {
            if (!FindingsOn) { Note("Known problems are turned off. Turn on Look for known problems in Settings > Reading."); return; }
            if (st.Sources.Count == 0 || loading || cmp != null) { Note("Open some logs first, then press F6 to see the known problems in them."); return; }
            if (newLayout)
            {
                if (!fdOpen) Telemetry.Count("findings_open");
                fdOpen = true;
                if (CurrentPlace() != ShellPlaces.Logs) ShowPlace(ShellPlaces.Logs, null, true);
                SyncFindings();
                fdPanel.FocusFirst();
                return;
            }
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            if (!fdOpen) ToggleFindings();
            else fdPanel.FocusFirst();
        }

        void RecordPlace(string id)
        {
            if (id == ShellPlaces.Logs)
            {
                if (st.Sources.Count > 0 && !loading) places.Visit(PlaceEntry.ForLogs(OpenPaths(), cmp == null ? Snapshot() : null));
                return;
            }
            places.Visit(PlaceEntry.ForPage(id, activePage != null ? activePage.SaveState() : null));
        }

        // The logs were read: Back can come here again.
        void VisitLogs()
        {
            if (!newLayout || st.Sources.Count == 0 || cmp != null || CurrentPlace() != ShellPlaces.Logs) return;
            places.Visit(PlaceEntry.ForLogs(OpenPaths(), Snapshot()));
            SyncShell();
        }

        // Back and Forward in the new layout: pages, and the logs that were open.
        void ShellNavGo(bool forward)
        {
            SaveActiveState();
            SaveLogsEntry();
            PlaceEntry e = forward ? places.Forward() : places.Back();
            if (e == null) { SyncShell(); return; }
            shellNavigating = true;
            try
            {
                Telemetry.Count("nav");
                if (e.Kind == PlaceEntry.Page) ShowPlace(e.PageId, e.State, false);
                else
                {
                    PlaceEntry now = PlaceEntry.ForLogs(OpenPaths(), null);
                    bool same = st.Sources.Count > 0 && now.Key == e.Key;
                    ShowPlace(ShellPlaces.Logs, same ? null : OpenState, false);
                    if (!same && e.Session != null)
                    {
                        navigating = true;
                        try { ApplySession(e.Session, null, null); }
                        finally { navigating = false; }
                    }
                }
            }
            finally
            {
                shellNavigating = false;
                SyncShell();
            }
        }

        // After a switch or a change of place the keyboard focus goes to what is shown, never to a hidden control.
        void FocusPlace()
        {
            if (!newLayout)
            {
                if (viewKind == ViewKind.Logs && grid.Visible && st.Sources.Count > 0 && !homeMode && Program.Options.Shot == null) grid.Focus();
                return;
            }
            if (Program.Options.Shot != null) { ActiveControl = null; return; }
            if (activePage != null) { activePage.FocusFirst(); return; }
            if (viewKind == ViewKind.Browse) browse.FocusList();
            else if (grid.Visible && st.Sources.Count > 0) grid.Focus();
            else sidebar.Focus();
        }

        // After the sidebar, the top bar and Back and Forward follow what is shown.
        void SyncShell()
        {
            if (sidebar == null || topBar == null || !newLayout) return;
            sidebar.Selected = CurrentPlace();
            bool any = st.Sources.Count > 0 || loading || cmp != null;
            bool findings = FindingsOn && st.Sources.Count > 0 && !loading && cmp == null;
            string sub = loading ? "Reading\u2026" : cmp != null ? "Comparing" : FilesLabel();
            int tone = fdResult.Any ? FindingLook.Tone(fdResult.Worst) : 3;
            sidebar.SetBadges(any, sub, st.SevCount[3], findings ? fdResult.Items.Count : 0, tone, findings);
            topBar.Back.Enabled = places.CanBack;
            topBar.Forward.Enabled = places.CanForward;
            topBar.SetLive(bLive.Checked, false);
            topBar.SetWatch(bWatch != null && bWatch.Checked);
            topBar.SetStop(bStop.Wanted);
            topBar.Back.Invalidate();
            topBar.Forward.Invalidate();
            SyncToolbar();
            SyncCheckBar();
            if (activePage != null && activePage.Id == ShellPlaces.Home) activePage.RefreshPage();
        }

        // ---------- the top bar ----------

        // A click on the open logs in the top bar: the computer and the folder open Browse, the files a menu.
        void CrumbClicked(CrumbPart part, Rectangle at)
        {
            if (part.Kind == "pc" || part.Kind == "folder")
            {
                string pc = part.Kind == "pc" ? part.Target : Ticket.ComputerFor(OpenPaths(), "");
                bool remote = !demoMode && !string.IsNullOrEmpty(pc) && !LogLocations.IsLocal(pc);
                ShowPlace(ShellPlaces.Browse, null, true);
                if (remote) browse.ShowFor(pc, localLocations, null);
                return;
            }
            if (part.Kind != "files") return;
            ContextMenuStrip m = Menus.New(theme);
            int n = 0;
            foreach (LogSource s in st.Sources)
            {
                if (n++ >= 12) { Menus.Add(m, "and " + (st.Sources.Count - 12) + " more", null).Enabled = false; break; }
                Menus.Add(m, s.Name, null).Enabled = false;
            }
            Menus.Separator(m);
            Menus.Add(m, "Reload", "F5", delegate { Reload(); }).Enabled = LogsOpen && cmp == null;
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = LogsOpen;
            Menus.Add(m, "Save session\u2026", "Ctrl+S", delegate { SaveSession(); }).Enabled = LogsOpen;
            Menus.Add(m, "Copy the paths", delegate { Menus.Copy(string.Join("\r\n", OpenPaths())); }).Enabled = st.Sources.Count > 0;
            m.Show(topBar.Crumb, new Point(at.X, topBar.Crumb.Height));
        }

        // ---------- keys ----------

        // The keys of the new layout, before the classic ones. True when handled.
        bool NewLayoutKey(Keys keyData)
        {
            if (activePage != null && activePage.HandleKey(keyData)) return true;
            string place = ShellKeys.PlaceOf((int)keyData);
            if (place != null) { ShowPlace(place, null, true); return true; }
            switch (keyData)
            {
                case Keys.Control | Keys.B:
                    ToggleSidebar();
                    if (!foldNoted)
                    {
                        foldNoted = true;
                        Note("Ctrl+B folds the sidebar in the new layout. Browse logs is Alt+5.");
                    }
                    return true;
                case Keys.Alt | Keys.Left: ShellNavGo(false); return true;
                case Keys.Alt | Keys.Right: ShellNavGo(true); return true;
                case Keys.F1: ShowHelpMenu(); return true;
                case Keys.F6:
                    if (CurrentPlace() != ShellPlaces.Logs) { ShowFindingsBeside(); return true; }
                    return false;
                case Keys.Escape:
                    return activePage != null;
                case Keys.Control | Keys.F:
                    if (activePage != null && activePage.FocusSearch()) return true;
                    break;
            }
            if ((keyData == (Keys.Control | Keys.F) || ShellKeys.IsListKey((int)keyData)) && CurrentPlace() != ShellPlaces.Logs && (st.Sources.Count > 0 || loading))
                ShowPlace(ShellPlaces.Logs, null, true);
            return false;
        }

        // ---------- screenshots ----------

        // --layout new --page home|logs|findings|views|browse|recent|settings: the window itself, with made-up data.
        void ShotShell()
        {
            ShotRecentData();
            if (!newLayout) SetLayout(true, false);
            string state = null;
            if (Program.Options.Page == ShellPlaces.Browse) pendingBrowse = ShotBrowseData();
            else if (Program.Options.Page == ShellPlaces.Settings)
            {
                SettingsDialog.RememberPage = false;
                string pick = Program.Options.Select;
                if (SettingsCatalog.Page(pick) != null) state = PlaceState.Make("page", pick);
                else if (pick != null && SettingsCatalog.Find(pick) != null) state = PlaceState.Make("setting", pick);
            }
            else if (Program.Options.Page == ShellPlaces.Findings && Program.Options.Select != null) state = PlaceState.Make("rule", Program.Options.Select);
            ShowPlace(Program.Options.Page, state, true);
            IShellPage p = activePage;
            if (p != null)
            {
                ShotRequest r = new ShotRequest();
                r.Select = Program.Options.Select;
                p.Shot(r);
            }
            ActiveControl = null;
        }
    }
}
