namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.Windows.Forms;

    // The header menus (Open, Help and More) and the pages Help opens.
    public sealed partial class MainForm
    {
        static void Check(FlatButton b, bool on)
        {
            if (b.Checked == on) return;
            b.Checked = on;
            b.Invalidate();
        }

        // Gives a submenu the look of the menu it opens from.
        static void StyleSub(ToolStripMenuItem item, ContextMenuStrip parent)
        {
            ToolStripDropDownMenu d = item.DropDown as ToolStripDropDownMenu;
            if (d == null) return;
            d.Renderer = parent.Renderer;
            d.ShowImageMargin = false;
            d.ShowCheckMargin = false;
            d.BackColor = parent.BackColor;
            d.ForeColor = parent.ForeColor;
            d.Font = parent.Font;
        }

        ContextMenuStrip OpenMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Open files\u2026", "Ctrl+O", delegate { PickFiles(false, null); });
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = st.Sources.Count > 0 && !loading;
            Menus.Add(m, "Open session\u2026", delegate { PickSession(); });
            Menus.Add(m, "Collect logs\u2026", delegate { ShowCollect(null); });
            Menus.Add(m, "Compare two logs\u2026", delegate { ShowCompare(null); });
            ToolStripMenuItem recent = Menus.Sub(m, "Recent files");
            StyleSub(recent, m);
            FillRecent(recent, m);
            Menus.Separator(m);
            Menus.Add(m, "Try with demo logs", delegate { OpenDemo(); });
            return m;
        }

        void FillRecent(ToolStripMenuItem parent, ContextMenuStrip menu)
        {
            List<RecentEntry> list = RecentList.Ordered(Settings.RecentEntries());
            if (list.Count == 0)
            {
                Menus.Add(parent.DropDown, "No recent files", null).Enabled = false;
                return;
            }
            foreach (RecentEntry e in list)
            {
                bool exists = true;
                foreach (string p in e.Paths) if (RecentCheck.Missing(p)) exists = false;
                string[] paths = e.Paths;
                string detail = e.Detail;
                if (detail.Length > 48) detail = "\u2026" + detail.Substring(detail.Length - 47);
                ToolStripMenuItem mi = Menus.Add(parent.DropDown, (e.Pinned ? "\u2022 " : "") + e.Label, detail, delegate { OpenAny(paths, false); });
                mi.Enabled = exists;
                mi.ToolTipText = string.Join("\r\n", paths);
            }
            Menus.Separator(parent.DropDown);
            Menus.Add(parent.DropDown, "Clear recent files", delegate { Settings.ClearRecent(); RecentCheck.Reset(); RefreshRecent(); });
        }

        void RefreshRecent()
        {
            start.SetRecent(RecentNow());
            if (newLayout && activePage != null) activePage.RefreshPage();
        }

        // The buttons that do not fit in the header.
        ContextMenuStrip MoreMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            foreach (FlatButton b in header.Folded)
            {
                FlatButton button = b;
                string text = string.IsNullOrEmpty(b.Text) ? "Theme" : b.Text;
                string tip = tips.GetToolTip(b);
                if (b.Name == HeaderFold.Save)
                {
                    ToolStripMenuItem save = Menus.Sub(m, "Save");
                    StyleSub(save, m);
                    FillSave(save.DropDown);
                    continue;
                }
                if (b.Name == HeaderFold.Views)
                {
                    ToolStripMenuItem vm = Menus.Sub(m, "Views");
                    StyleSub(vm, m);
                    FillViews(vm.DropDown);
                    continue;
                }
                ToolStripMenuItem mi = Menus.Add(m, text, delegate { button.PerformClick(); });
                mi.Checked = b.Checked && (b.Name == HeaderFold.Live || b.Name == HeaderFold.Watch);
                mi.Enabled = b.Enabled;
                if (b.Name == HeaderFold.Live || b.Name == HeaderFold.Watch) m.ShowCheckMargin = true;
                if (!string.IsNullOrEmpty(tip)) mi.ToolTipText = tip;
            }
            return m;
        }

        public const string GitHubUrl = "https://github.com/" + Updates.Repo;

        ContextMenuStrip HelpMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            Menus.Add(m, "Welcome", delegate { ShowWelcome(); });
            Menus.Add(m, "What's new", delegate { ShowAllNotes(); });
            if (LayoutChoice.CanSwitch(layoutPolicy))
            {
                if (newLayout) Menus.Add(m, "Use the classic layout", delegate { SetLayoutLater(false, true); });
                else Menus.Add(m, "Try the new layout", delegate { SetLayoutLater(true, true); });
            }
            Menus.Separator(m);
            Menus.Add(m, "Command palette", "Ctrl+K", delegate { TogglePalette(); });
            Menus.Add(m, "Keyboard shortcuts", delegate { ShowAbout(AboutForm.ShortcutsPart); });
            Menus.Add(m, "Command line", delegate { ShowAbout(AboutForm.CommandLinePart); });
            Menus.Separator(m);
            string why = FeedbackBlocked();
            ToolStripMenuItem report = Menus.Add(m, "Report a problem", delegate { OpenProblem(); });
            ToolStripMenuItem feature = Menus.Add(m, "Suggest a feature", delegate { OpenFeature(); });
            if (why != null)
            {
                report.Enabled = feature.Enabled = false;
                report.ToolTipText = feature.ToolTipText = why;
            }
            Menus.Separator(m);
            Menus.Add(m, "LogVice on GitHub", delegate { OpenLink(GitHubUrl); });
            Menus.Add(m, "About LogVice", delegate { ShowAbout(AboutForm.AboutPart); });
            return m;
        }

        void OpenLink(string url)
        {
            try { Process.Start(url); }
            catch (Exception) { Note("Could not open " + url); }
        }

        // Help > Welcome: the start page, also while logs are open.
        void ShowWelcome()
        {
            if (newLayout) { ShowPlace(ShellPlaces.Home, null, true); return; }
            if (viewKind != ViewKind.Logs) ShowView(ViewKind.Logs);
            if (st.Sources.Count > 0 && !loading) { homeMode = true; ShowStart(); }
        }

        AboutForm MakeAbout(string part)
        {
            AboutForm f = new AboutForm(theme, part, pendingUpdate);
            f.InstallRequested += delegate (UpdateInfo u) { f.Close(); InstallUpdate(u); };
            f.WhatsNewRequested += delegate { ShowAllNotes(); };
            f.EasterEgg += delegate { f.Close(); ShowEgg(); };
            return f;
        }

        void ShowAbout(string part)
        {
            using (AboutForm f = MakeAbout(part)) f.ShowDialog(this);
        }

        // The text under the title: what is open.
        void UpdateSubtitle()
        {
            if (newLayout && topBar != null) topBar.SetCrumb(Breadcrumb.For(demoMode, Demo.Computer, OpenPaths(), cmp != null ? cmp.NameA : null, cmp != null ? cmp.NameB : null));
            if (cmp != null) { header.Subtitle = "Comparing " + cmp.NameA + " with " + cmp.NameB; return; }
            if (check != null && st.Sources.Count > 0 && check.Holds(st.Sources)) { header.Subtitle = "This PC \u00b7 " + CheckPc.Period + " \u00b7 " + (st.Sources.Count == 1 ? "1 log" : st.Sources.Count + " logs merged by time"); return; }
            header.Subtitle = HeaderText.Subtitle(demoMode, Demo.Computer, OpenPaths());
        }

        void SetEntriesChip()
        {
            cEntries.Value = viewCount.ToString("N0");
            cEntries.Label = viewCount == st.Count ? "Entries" : "of " + st.Count.ToString("N0") + " entries";
            cEntries.Fit();
            cEntries.Invalidate();
        }
    }
}
