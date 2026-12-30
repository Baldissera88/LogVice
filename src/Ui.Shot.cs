namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Windows.Forms;

    // --demo and --shot: open the made-up logs, and draw the window into a PNG for the documents.
    public sealed partial class MainForm
    {
        bool demoNext, demoMode, keepDemo;
        Timer shotTimer;
        bool shotReady;
        Form shotPage;
        int shotWaited;
        // Steps a screenshot page takes one after the other, each once the one before has finished loading.
        readonly Queue<Action> shotQueue = new Queue<Action>();

        // Writes the demo logs and opens the ConfigMgr and Intune ones, merged by time.
        // The made-up logs of the page. The page story-detect keeps only the Intune logs, so that the app whose detection rule
        // did not find it is among the first problems.
        string[] ShotDemoPaths()
        {
            string[] all = Demo.Write();
            string page = Program.Options.Shot != null ? Program.Options.Page : null;
            if (page == "story-years" || page == "story-all") return Demo.TwoYears(Path.Combine(Path.GetDirectoryName(all[0]), "servicing"));
            if (page != "story-detect" && page != "story-events" && page != "story-aad" && page != "explain-aad") return Demo.LookAround(all);
            List<string> keep = new List<string>();
            foreach (string p in Demo.CmPaths(all))
            {
                string n = Path.GetFileName(p);
                if (n == "IntuneManagementExtension.log" || n == "AppDiscovery.log") keep.Add(p);
            }
            if (page == "story-events") return ShotEventFiles(Path.GetDirectoryName(all[0]));
            if (page == "story-aad" || page == "explain-aad") return ShotAadFiles(Path.GetDirectoryName(all[0]));
            return keep.ToArray();
        }

        // The made-up events of the page story-events, written as two small CMTrace logs named after the event logs. After they are
        // loaded the window reads them as event rows (see ShotAsEvents), because the event log itself is not there on every system.
        static string[] ShotEventFiles(string folder)
        {
            DateTime d = DateTime.Today;
            string date = d.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture);
            string[][] app =
            {
                new string[] { "09:58:40", "Application Error", "3", "[1000] Faulting application name: IntuneManagementExtension.exe, version: 1.70.0.0, time stamp: 0x65aa1111 Faulting module name: KERNELBASE.dll, version: 10.0.22631.1, time stamp: 0x7a2b3c4d Exception code: 0xe0434352 Fault offset: 0x000000000003b9bc" },
                new string[] { "09:34:50", "MsiInstaller", "3", "[11708] Product: Northwind Viewer 2.0 -- Installation failed." }
            };
            string[][] sys =
            {
                new string[] { "09:20:10", "Service Control Manager", "3", "[7038] The Contoso Report Service service was unable to log on as CONTOSO\\svc-reports with the currently configured password due to the following error: Logon failure: the user has not been granted the requested logon type at this machine." },
                new string[] { "09:05:00", "Microsoft-Windows-WindowsUpdateClient", "3", "[20] Installation Failure: Windows failed to install the following update with error 0x800F0922: 2026-12 Cumulative Update for Windows 11 (KB5099001)." },
                new string[] { "08:40:05", "Microsoft-Windows-Kernel-Power", "3", "[41] The system has rebooted without cleanly shutting down first. This error could be caused if the system stopped responding, crashed, or lost power unexpectedly." }
            };
            string[] names = { "Application.log", "System.log" };
            string[][][] all = { app, sys };
            List<string> paths = new List<string>();
            for (int i = 0; i < names.Length; i++)
            {
                StringBuilder sb = new StringBuilder();
                foreach (string[] r in all[i])
                    sb.Append("<![LOG[").Append(r[3]).Append("]LOG]!><time=\"").Append(r[0]).Append(".000+000\" date=\"").Append(date)
                      .Append("\" component=\"").Append(r[1]).Append("\" context=\"\" type=\"").Append(r[2]).Append("\" thread=\"1\" file=\"\">\r\n");
                string path = Path.Combine(folder, names[i]);
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                paths.Add(path);
            }
            return paths.ToArray();
        }

        // The made-up events of the pages story-aad and explain-aad: a device management event log that repeats a few codes
        // for three days. Written as small CMTrace logs, like ShotEventFiles.
        static string[] ShotAadFiles(string folder)
        {
            DateTime today = DateTime.Today;
            string[][] codes =
            {
                new string[] { "0xCAA5001C", "99", "1098", "Token broker operation failed." },
                new string[] { "0xCAA100D8", "20", "1098", "" },
                new string[] { "0xCAA70004", "202", "1097", "The server or proxy was not found." },
                new string[] { "0xC000023C", "50", "1097", "" },
                new string[] { "0xCAA20003", "20", "1098", "Authorization grant failed for this assertion." },
                new string[] { "0x8AA5015A", "24", "1097", "A user parameter probably because the resource tenant changed, we are resetting the authentication context parameters." },
                new string[] { "0x80072EE7", "40", "1098", "" }
            };
            DateTime from = today.AddDays(-3).AddHours(6).AddMinutes(52), to = today.AddHours(9).AddMinutes(39);
            List<string[]> rows = new List<string[]>();
            for (int c = 0; c < codes.Length; c++)
            {
                int n = int.Parse(codes[c][1], CultureInfo.InvariantCulture);
                for (int k = 0; k < n; k++)
                {
                    double f = n == 1 ? 0 : (double)k / (n - 1);
                    // The name lookup stopped two days before the others.
                    DateTime end = codes[c][0] == "0x80072EE7" ? to.AddDays(-2).AddMinutes(5) : to;
                    DateTime t = from.AddTicks((long)((end - from).Ticks * (0.02 * c + f * (1.0 - 0.02 * c))));
                    string text = "[" + codes[c][2] + "] Error: " + codes[c][0] + (codes[c][3].Length > 0 ? " " + codes[c][3] : "");
                    rows.Add(new string[] { t.ToString("HH:mm:ss", CultureInfo.InvariantCulture), t.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture), "Microsoft-Windows-AAD", "3", text });
                }
            }
            rows.Sort(delegate (string[] a, string[] b) { return string.CompareOrdinal(b[1].Substring(6) + b[1] + b[0], a[1].Substring(6) + a[1] + a[0]); });
            StringBuilder sb = new StringBuilder();
            foreach (string[] r in rows)
                sb.Append("<![LOG[").Append(r[4]).Append("]LOG]!><time=\"").Append(r[0]).Append(".000+000\" date=\"").Append(r[1])
                  .Append("\" component=\"").Append(r[2]).Append("\" context=\"\" type=\"").Append(r[3]).Append("\" thread=\"1\" file=\"\">\r\n");
            string path = Path.Combine(folder, "AAD-Operational.log");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return new string[] { path };
        }

        // Makes the logs of ShotAadFiles event logs, with the name of the channel, and reads the story again.
        void ShotAsAad()
        {
            foreach (LogSource s in st.Sources)
            {
                if (s.Name == "AAD-Operational.log") { s.Name = "AAD/Operational"; s.Format = "evt"; }
            }
            FindingsStart();
        }

        // Explain this line for a row of the AAD log, for pictures.
        Form ShotExplainAad()
        {
            int entry = -1;
            for (int i = 0; i < st.Count; i++)
                if (st.Msg[i].IndexOf("0xCAA20003", StringComparison.Ordinal) >= 0) { entry = i; break; }
            if (entry < 0) return null;
            SelectEntry(entry);
            Explanation x = ExplainEntry(entry);
            ExplainForm f = new ExplainForm(theme, x, st.Msg[entry]);
            f.Size = new Size(Math.Min(Dpi.S(780), Width - Dpi.S(60)), Math.Min(Dpi.S(560), Height - Dpi.S(40)));
            return f;
        }

        // Makes the two logs of ShotEventFiles event logs for the diagnosis, and reads the story again.
        void ShotAsEvents()
        {
            foreach (LogSource s in st.Sources)
                if (s.Name == "Application.log" || s.Name == "System.log") s.Format = "evt";
            FindingsStart();
        }

        void OpenDemo()
        {
            string[] paths;
            try { paths = ShotDemoPaths(); }
            catch (Exception ex)
            {
                landing = null;
                Note("The demo logs could not be written: " + ex.Message);
                return;
            }
            demoNext = true;
            Telemetry.Count("demo");
            OpenFiles(paths, false, false);
            if (Program.Options.Shot != null) StartShot();
        }

        // Called when the window is shown. A start page with nothing open is ready at once.
        void ShotAtStart()
        {
            if (Program.Options.Shot == null || Program.Options.Demo) return;
            StartShot();
        }

        void StartShot()
        {
            if (shotTimer != null) return;
            shotTimer = new Timer();
            shotTimer.Interval = 250;
            shotTimer.Tick += delegate { ShotTick(); };
            shotTimer.Start();
        }

        void ShotTick()
        {
            shotWaited += shotTimer.Interval;
            bool busy = loading || filtering || loadTok != null || checkPlanning || fdBusy > 0 || storyBusy || shotRelatedBusy;
            if (!shotReady)
            {
                if (busy && shotWaited < 90000) return;
                shotReady = true;
                ShotSetup();
                // A short wait after loading, so the list, the marks and the counts are drawn.
                shotTimer.Interval = 1500;
                return;
            }
            if (busy && shotWaited < 90000) return;
            if (shotQueue.Count > 0)
            {
                shotQueue.Dequeue()();
                return;
            }
            shotTimer.Stop();
            try { ShotSave(); }
            catch (Exception ex) { Console.Error.WriteLine("Screenshot failed: " + ex.Message); }
            Close();
        }

        void ShotSetup()
        {
            // Mono draws a text cursor in the read-only message box while it keeps its selection visible; a picture shows none.
            tMsg.HideSelection = true;
            // The pointer starts in the middle of the screen, which would show a row of a page as hovered.
            try { Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Right - 2, Screen.PrimaryScreen.Bounds.Bottom - 2); } catch (Exception) { }
            grid.Focus();
            string sel = Program.Options.Select;
            // A demo screenshot opens on the failed install, so the detail pane shows something worth reading.
            StartOptions so = Program.Options;
            bool placed = so.Line > 0 || so.Time != Store.NoTime || so.Find != null || so.SessionPath != null;
            if ((sel == null || so.Page == "palette") && so.Demo && !placed) sel = "Unmatched exit code (1603)";
            if (!string.IsNullOrEmpty(sel) && viewKind == ViewKind.Logs)
            {
                for (int p = 0; p < viewCount; p++)
                {
                    if (st.Msg[view[p]].IndexOf(sel, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        SelectPos(p, 1);
                        break;
                    }
                }
            }
            string page = Program.Options.Page;
            if (newLayout && ShellPlaces.Is(page)) { ShotShell(); return; }
            if (page == "palette") ShotPalette();
            else if (page == "welcome") { ShotWelcomeData(); ShowWelcome(); }
            else if (page == AboutForm.AboutPart || page == AboutForm.ShortcutsPart || page == AboutForm.CommandLinePart)
                ShowShotPage(MakeAbout(page), true);
            else if (SettingsDialog.IsShotPage(page))
            {
                // The made-up answer is set before the page is made, which reads it.
                if (page == "settings-" + SettingsCatalog.Updates) UpdatesUi.Demo = Program.Options.UpdateState == "waiting" || Program.Options.UpdateState == "untrusted" ? UpdatesUi.DemoFailed(Program.Options.UpdateState) : UpdatesUi.DemoInfo();
                Form f = SettingsDialog.ForShot(theme, page, Program.Options.Select, DemoLocations());
                ShowShotPage(f, Program.Options.Select != "narrow");
            }
            else if (page == "browse") OpenBrowse(ShotBrowseData());
            else if (page == "welcome-usage") { ShotWelcomeData(); ShowWelcome(); }
            else if (page == "usage") ShowShotPage(ShotUsage(), true);
            else if (page == "compare") ShotCompare();
            else if (page == "compare-form")
            {
                CompareForm.DemoMode = true;
                ShowShotPage(new CompareForm(theme, null, null, null), true);
            }
            else if (page == "collect" || page == "collect-done")
            {
                CollectForm.DemoMode = true;
                CollectForm.DemoState = page == "collect-done" ? "done" : "";
                ShowShotPage(new CollectForm(theme, null), true);
            }
            else if (page == "timeline-drag") timeline.ShowDragForShot(0.30, 0.46);
            else if (page == "timeline-range")
            {
                long from, to;
                if (timeline.RangeForShot(0.30, 0.46, out from, out to)) LimitTime(from, to);
            }
            else if (page == "bookmarks") ShotBookmarks();
            else if (page == "findings" || page == "findings-rows") ShotFindings(page == "findings-rows");
            else if (page == "story-collapsed") { stPanel.SetCollapsed(true); FitStory(); }
            else if (page == "story" || page == "story-detect") { stPanel.SetCollapsed(false); FitStory(); }
            else if (page == "story-years") { stPanel.SetCollapsed(false); FitStory(); }
            else if (page == "story-all") { stPanel.SetCollapsed(false); FitStory(); shotQueue.Enqueue(delegate { stPanel.SetShowAll(true); }); }
            else if (page == "story-events") shotQueue.Enqueue(delegate { ShotAsEvents(); });
            else if (page == "story-aad") { shotQueue.Enqueue(delegate { ShotAsAad(); }); shotQueue.Enqueue(delegate { stPanel.SetCollapsed(false); FitStory(); }); }
            else if (page == "explain-aad") { shotQueue.Enqueue(delegate { ShotAsAad(); }); shotQueue.Enqueue(delegate { ShowShotPage(ShotExplainAad(), true); }); }
            else if (page == "explain") ShowShotPage(ShotExplain(), true);
            else if (page != null && page.StartsWith("views")) ShotViews(page);
            else if (page == "watch") ShotWatch();
            else if (page == "signin") ShowShotPage(new SignInForm(theme, null, true), true);
            else if (page == "save-menu") SaveMenu().Show(bSave, new Point(0, bSave.Height));
            else if (page == "export-html" || page == "export-csv")
            {
                bool html = page == "export-html";
                ExportRowsTo(Path.Combine(Path.GetTempPath(), "logvice-shot-export" + (html ? ".html" : ".csv")), html);
            }
            else if (page == "follow") ShowShotPage(ShotFollow(), true);
            else if (page == "lookup") ShowShotPage(ShotLookup(), true);
            else if (page == "ticket") ShowShotPage(TicketPage(), true);
            else if (page == "history") ShotHistory();
            else if (page == "whatsnew")
                ShowShotPage(new NotesForm(theme, "What's new", "What's new in LogVice", "You have " + Program.Version + ". The newest versions are listed first.", ReleaseNotes.Sections(ReleaseNotes.Changelog, null, Program.Version)), true);
            else if (page == "update") ShowShotPage(ShotUpdate(page), true);
            else if (page == "updating" || page == "updating-failed") ShowShotPage(ShotUpdate(page), false);
            else if (page == "update-note") ShotUpdate(page);
            else if (page == "feedback" || page == "feature") ShowShotPage(ShotFeedback(page), true);
            // Keep the pointer out of the picture, so nothing shows as hovered.
            try { Cursor.Position = new Point(Screen.PrimaryScreen.Bounds.Right - 2, Screen.PrimaryScreen.Bounds.Bottom - 2); } catch (Exception) { }
        }

        static FollowItem Item(string kind, string name, string id, string state, string note)
        {
            FollowItem it = new FollowItem();
            it.Kind = kind; it.Name = name; it.Id = id; it.State = state; it.Note = note;
            it.Terms.Add(id);
            return it;
        }

        Form ShotFollow()
        {
            List<FollowItem> items = new List<FollowItem>();
            items.Add(Item("Application", "Contoso Timesheet 4.2", "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/Application_5c1e9d0a", "Failed", "ConfigMgr client"));
            items.Add(Item("Intune Win32 app", "Fabrikam PDF Reader 11", "e1bdab12-2e72-4351-bf06-908c6a2b7d11", "Installed", "Intune Management Extension"));
            items.Add(Item("Intune Win32 app", "Woodgrove VPN Client 5.3", "3f6b2a47-9c1d-4e58-b0a2-61d7c4e90f33", "Required", "Intune Management Extension"));
            items.Add(Item("Microsoft 365 Apps", "Microsoft 365 Apps for enterprise", "6d3b8e52-0c7a-4f19-b4a8-2e5f91c7d013", "Failed, status 2250", "Office CSP, channel Current, 64-bit, da-dk"));
            items.Add(Item("Software update", "2026-10 Cumulative Update for Windows 11 (KB5044285)", "KB5044285", "Failed", "0x87D00324"));
            items.Add(Item("Package", "Northwind Inventory Agent 3.1", "CON00142", "Installed", "ConfigMgr client"));
            items.Add(Item("Remediation", "Contoso disk cleanup", "7a9d2c11-5e04-4b8f-8d2a-0c3e6f1b94aa", "Detected, fixed", "Intune Management Extension"));
            items.Add(Item("Platform script", "Platform script 4d1f0c2e", "4d1f0c2e-8a6b-4c3d-9e7f-1b2a3c4d5e6f", "Success", "Intune Management Extension"));
            items.Add(Item("Installed app", "Microsoft 365 Apps for enterprise - da-dk", "", "16.0.17928.20156", "Microsoft Corporation"));
            items.Add(Item("Installed app", "Microsoft Visual C++ 2022 Redistributable (x64)", "{8A3E5C9F-1B2D-4F60-A7C8-3D9E0B1F2A45}", "14.38.33135", "Apps & features"));
            FollowForm.DemoItems = items;
            FollowForm f = new FollowForm(null);
            f.ApplyTheme(theme);
            return f;
        }

        // Usage data with made-up counts and a made-up install ID, so the page shows what a used one looks like.
        Form ShotUsage()
        {
            MemorySettingStore store = new MemorySettingStore();
            store.Set(UsageData.StateKey, "on");
            store.Set(UsageData.IdKey, "7b0c1e52-3f8a-4d19-9a64-5e2d8c01b7f3");
            store.Set(UsageData.PendingKey, "2026-12-04:starts=3;open_cmtrace=14;open_smstrace=2;open_cbs=3;open_plain=1;open_merged=5;browse=2;follow=1;nav=6;find=22;filter=9;ticket_copy=2;error_lookup=3;settings=1;export_csv=1;export_html=1");
            UsageData u = new UsageData(store, new LiveRegistry(), Telemetry.Info, delegate { return new DateTime(2026, 12, 5, 9, 30, 0); });
            string themeName = theme.Name;
            u.Env = delegate
            {
                UsageEnvironment e = new UsageEnvironment();
                e.Version = Program.Version; e.WindowsBuild = "26100"; e.WindowsVersion = "24H2"; e.DotNetRelease = "533320";
                e.Theme = themeName; e.Language = "en-US"; e.InstallType = "msi";
                return e;
            };
            return new UsageForm(theme, u, null);
        }

        Form ShotLookup()
        {
            LookupForm f = new LookupForm();
            f.ApplyTheme(theme);
            f.SetCode("0x87D00324");
            return f;
        }

        // Bookmarks on a few errors and the selected row, and a note on the selected row.
        void ShotBookmarks()
        {
            int p = CurPos();
            foreach (int off in new int[] { -6, -3, 3, 5 })
            {
                int k = p + off;
                if (p < 0 || k < 0 || k >= viewCount || !CanMarkRow(view[k])) continue;
                bm.Add(st.Src[view[k]], st.Line[view[k]]);
            }
            int errors = 0;
            for (int k = 0; k < viewCount && errors < 2; k++)
            {
                int i = view[k];
                if (st.Sev[i] < 3 || !CanMarkRow(i)) continue;
                bm.Add(st.Src[i], st.Line[i]);
                errors++;
            }
            if (p >= 0 && CanMarkRow(view[p]))
            {
                int i = view[p];
                bm.SetNote(st.Src[i], st.Line[i], "Install fails here with 1603. Check the MSI log for return value 3, then compare with CONTOSO-LT0388, where it works.");
            }
            RefreshMarks();
        }

        // Opens two other logs and goes back once, so Back and Forward are both ready.
        void ShotHistory()
        {
            string cas = null, enforce = null;
            foreach (string p in OpenPaths())
            {
                if (Path.GetFileName(p) == "CAS.log") cas = p;
                if (Path.GetFileName(p) == "AppEnforce.log") enforce = p;
            }
            if (cas == null || enforce == null) return;
            shotQueue.Enqueue(delegate { OpenFiles(new string[] { cas }, false, false); });
            shotQueue.Enqueue(delegate { OpenFiles(new string[] { enforce }, false, false); });
            shotQueue.Enqueue(delegate { NavGo(false); });
        }

        List<LogLocation> DemoLocations()
        {
            List<LogLocation> locs = new List<LogLocation>();
            string[][] rows =
            {
                new string[] { "Client logs", LogLocations.ConfigMgr, @"C:\Windows\CCM\Logs", "42" },
                new string[] { "Intune Management Extension", LogLocations.Intune, @"C:\ProgramData\Microsoft\IntuneManagementExtension\Logs", "9" },
                new string[] { "Windows Update", LogLocations.Windows, @"C:\Windows\Logs\WindowsUpdate", "17" },
                new string[] { "Windows", LogLocations.Windows, @"C:\Windows\Logs\CBS", "6" }
            };
            foreach (string[] r in rows)
            {
                LogLocation l = new LogLocation();
                l.Name = r[0];
                l.Group = r[1];
                l.Path = r[2];
                l.FileCount = int.Parse(r[3]);
                l.Newest = DateTime.Now.AddMinutes(-12);
                l.Glyph = Glyph.Folder;
                locs.Add(l);
            }
            LogLocation mine = new LogLocation();
            mine.Name = "Collected logs";
            mine.Group = LogLocations.Yours;
            mine.Path = @"\\fileserver\logs\CONTOSO-LT0417";
            mine.FileCount = 24;
            mine.Newest = DateTime.Now.AddHours(-3);
            mine.Glyph = Glyph.Folder;
            mine.Custom = true;
            locs.Add(mine);
            return locs;
        }

        void ShowShotPage(Form f, bool fit)
        {
            if (f == null) return;
            shotPage = f;
            f.StartPosition = FormStartPosition.Manual;
            f.Location = new Point(Left + Dpi.S(40), Top + Dpi.S(30));
            if (fit && !Program.Options.Size.IsEmpty) f.Size = new Size(Math.Min(f.Width, Width - Dpi.S(80)), Math.Min(f.Height, Height - Dpi.S(60)));
            f.Show(this);
            Application.DoEvents();
        }

        // The start page of a screenshot lists made-up recent entries and folders, so it shows what a used page looks like.
        void ShotWelcomeData()
        {
            try
            {
                string[] all = Demo.Write();
                string[] cm = Demo.CmPaths(all);
                List<RecentEntry> list = new List<RecentEntry>();
                RecentEntry merged = new RecentEntry();
                merged.Paths = cm;
                merged.Pinned = true;
                RecentEntry cbs = new RecentEntry();
                cbs.Paths = new string[] { Array.Find(all, delegate (string p) { return Path.GetFileName(p) == "CBS.log"; }) };
                RecentEntry app = new RecentEntry();
                app.Paths = new string[] { "evt:Application" };
                RecentEntry one = new RecentEntry();
                one.Paths = new string[] { cm[0] };
                list.Add(one);
                list.Add(merged);
                list.Add(cbs);
                list.Add(app);
                start.SetRecent(list);
            }
            catch (Exception) { }
            List<LogLocation> locs = DemoLocations();
            start.SetLocations(locs);
        }

        // The first folder is the folder of the made-up logs, so its list has files.
        LogLocation ShotBrowseData()
        {
            localLocations = DemoLocations();
            try
            {
                string[] all = Demo.Write();
                localLocations[0].Path = Path.GetDirectoryName(all[0]);
                localLocations[0].FileCount = Directory.GetFiles(localLocations[0].Path, "*.log").Length;
            }
            catch (Exception) { }
            return localLocations[0];
        }

        // Made-up recent entries, for the Home and Recent pages of the new layout.
        void ShotRecentData()
        {
            try
            {
                string[] all = Demo.Write();
                string[] cm = Demo.CmPaths(all);
                List<RecentEntry> list = new List<RecentEntry>();
                RecentEntry merged = new RecentEntry();
                merged.Paths = cm;
                merged.Pinned = true;
                RecentEntry cbs = new RecentEntry();
                cbs.Paths = new string[] { Array.Find(all, delegate (string p) { return Path.GetFileName(p) == "CBS.log"; }) };
                RecentEntry app = new RecentEntry();
                app.Paths = new string[] { "evt:Application" };
                RecentEntry one = new RecentEntry();
                one.Paths = new string[] { cm[0] };
                list.Add(one);
                list.Add(merged);
                list.Add(cbs);
                list.Add(app);
                shotRecent = list;
            }
            catch (Exception) { shotRecent = new List<RecentEntry>(); }
            localLocations = DemoLocations();
        }

        void ShotSave()
        {
            string path = Program.Options.Shot;
            string dir = Path.GetDirectoryName(Path.GetFullPath(path));
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            Refresh();
            Rectangle area = shotPage != null ? shotPage.RectangleToScreen(shotPage.ClientRectangle) : RectangleToScreen(ClientRectangle);
            using (Bitmap bmp = new Bitmap(Math.Max(1, area.Width), Math.Max(1, area.Height)))
            {
                // The picture is taken from the screen: DrawToBitmap does not draw the controls of a form on Mono.
                try
                {
                    using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
                }
                catch (Exception)
                {
                    DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }
    }
}
