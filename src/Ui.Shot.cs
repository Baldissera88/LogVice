namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Drawing.Imaging;
    using System.IO;
    using System.Windows.Forms;

    // The names --page takes with --shot, and which of them the window of the diagnosis draws itself.
    public static class ShotPages
    {
        // Drawn by ShotDiagnosis: the window with logs open, in the state the name says.
        public static readonly string[] Diagnosis =
        {
            "main", "main-folded", "main-healthy", "main-narrow", "problem-download", "problem-detect", "problem-ts", "problem-wu",
            "problem-unknown", "line-explained", "lines-only", "timeline"
        };

        // The other pages: the start page, the search and the menus, and the windows that open from them.
        public static readonly string[] Others =
        {
            "start", "start-recent", "start-usage", "search", "search-filter", "menu", "files", "about", "shortcuts", "commandline",
            "browse", "compare", "compare-form", "collect", "collect-done", "bookmarks", "timeline-drag", "timeline-range", "views",
            "views-manage", "views-edit", "watch", "signin", "lookup", "follow", "ticket", "history", "whatsnew", "update", "updating",
            "updating-failed", "update-note", "feedback", "feature", "usage", "export-html", "export-csv", "settings"
        };

        // For --page in the command line table.
        public static string Text
        {
            get
            {
                List<string> all = new List<string>(Diagnosis);
                foreach (string o in Others) if (o != "settings" && !all.Contains(o)) all.Add(o);
                return string.Join(", ", all.ToArray()) + " or settings-<subject>, such as settings-reading";
            }
        }

        public static bool IsDiagnosis(string page)
        {
            return page != null && Array.IndexOf(Diagnosis, page) >= 0;
        }

        // Every page name, including the Settings subjects such as settings-reading.
        public static bool Known(string page)
        {
            if (page == null) return false;
            return IsDiagnosis(page) || Array.IndexOf(Others, page) >= 0 || page == "palette" || page == "welcome" || page == "welcome-usage" || page.StartsWith("settings-", StringComparison.Ordinal);
        }
    }

    // --demo and --shot: open the made-up logs, and draw the window into a PNG for the documents.
    public sealed partial class MainForm
    {
        bool demoNext, demoMode;
        Timer shotTimer;
        bool shotReady;
        Form shotPage;
        int shotWaited;
        // Steps a screenshot page takes one after the other, each once the one before has finished loading.
        readonly Queue<Action> shotQueue = new Queue<Action>();

        // Writes the demo logs and opens the ConfigMgr and Intune ones, merged by time.
        // The made-up logs of the page: a task sequence or a healthy PC for two pages, else the demo set.
        string[] ShotDemoPaths()
        {
            string page = Program.Options.Shot != null ? Program.Options.Page : null;
            if (page == "problem-ts")
            {
                string f = Path.Combine(Path.GetTempPath(), "LogVice-demo-ts");
                return new string[] { Demo.WriteTs(f) };
            }
            if (page == "main-healthy")
            {
                string f = Path.Combine(Path.GetTempPath(), "LogVice-demo-ok");
                return Demo.Healthy(f, DateTime.Today);
            }
            return Demo.LookAround(Demo.Write());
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
            bool busy = loading || filtering || loadTok != null || fdBusy > 0 || storyBusy || shotRelatedBusy;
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
            bool typedSelect = so.Page == "search" || so.Page == "palette" || so.Page == "search-filter";
            if ((sel == null || typedSelect) && so.Demo && !placed && !ShotPages.IsDiagnosis(so.Page)) sel = "Unmatched exit code (1603)";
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
            // The pictures with the demo logs open stand on the failed Timesheet install, the one with an installer log.
            if (so.Demo && (page == "search" || page == "search-filter" || page == "menu" || page == "files"))
                shotQueue.Enqueue(delegate
                {
                    Problem p = ShotProblem("Contoso Timesheet", null);
                    if (p != null) ChooseProblem(p, true, true);
                });
            if (ShotPages.IsDiagnosis(page)) ShotDiagnosis(page);
            else if (page == "search" || page == "palette") ShotSearch();
            else if (page == "search-filter") ShotSearchFilter();
            else if (page == "menu") ShotMenu();
            else if (page == "files") ShotFiles();
            else if (page == "start" || page == "welcome" || page == "start-recent" || page == "start-usage" || page == "welcome-usage")
            {
                ShotWelcomeData();
                ShowStartPage();
                if (page == "start-recent") ShotUpdate("update-note");
            }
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
            else if (page != null && page.StartsWith("views")) ShotViews(page);
            else if (page == "watch") ShotWatch();
            else if (page == "signin") ShowShotPage(new SignInForm(theme, null, true), true);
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

        // The search with a component and a text filter on, so the chips show.
        void ShotSearchFilter()
        {
            shotQueue.Enqueue(delegate
            {
                string comp = null;
                foreach (string n in st.CompNames) if (n.IndexOf("AppEnforce", StringComparison.OrdinalIgnoreCase) >= 0) { comp = n; break; }
                if (comp != null) ApplyComponentFilter(comp);
                ApplyTextFilter(Program.Options.Select ?? "1603", false, false);
            });
        }

        // The "..." menu with Tools open. It hangs under the right end of the top bar.
        void ShotMenu()
        {
            shotQueue.Enqueue(delegate
            {
                ContextMenuStrip m = MainMenu();
                m.Show(this, new Point(Math.Max(0, ClientSize.Width - Dpi.S(250)), Dpi.S(50)));
                foreach (ToolStripItem it in m.Items)
                {
                    ToolStripMenuItem mi = it as ToolStripMenuItem;
                    if (mi != null && mi.Text == "Tools") { mi.DropDownDirection = ToolStripDropDownDirection.Left; mi.ShowDropDown(); break; }
                }
                Application.DoEvents();
            });
        }

        // The menu of the files pill.
        void ShotFiles()
        {
            shotQueue.Enqueue(delegate
            {
                FilesMenu().Show(this, new Point(Dpi.S(190), Dpi.S(50)));
                Application.DoEvents();
            });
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
