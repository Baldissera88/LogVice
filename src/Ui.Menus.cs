namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Drawing;
    using System.IO;
    using System.Windows.Forms;

    // The "..." menu of the top bar, the menu of the files pill, Help and the pages Help opens.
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

        // A submenu that looks like its parent, and the menu it holds.
        static ToolStripMenuItem Branch(ContextMenuStrip m, string text)
        {
            ToolStripMenuItem sub = Menus.Sub(m, text);
            StyleSub(sub, m);
            return sub;
        }

        // The "..." button.
        partial void ShowMainMenu(Control anchor, Point at)
        {
            Telemetry.Count("menu_open");
            MainMenu().Show(anchor, at);
        }

        // The files pill.
        partial void ShowFilesMenu(Control anchor, Point at)
        {
            Telemetry.Count("menu_open");
            FilesMenu().Show(anchor, at);
        }

        // The tree of the "..." menu. Every command of the old header is in it or in the search.
        ContextMenuStrip MainMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            bool has = LogsOpen;
            bool compare = cmp != null;
            Menus.Add(m, "Open\u2026", "Ctrl+O", delegate { PickFiles(false, null); });
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = has;
            Menus.Add(m, "Open session\u2026", delegate { PickSession(); });
            ToolStripMenuItem recent = Branch(m, "Recent");
            FillRecent(recent, m);
            Menus.Add(m, "Look around", delegate { OpenDemo(); });
            Menus.Separator(m);
            ToolStripMenuItem views = Branch(m, "Views");
            FillViews(views.DropDown);
            Menus.Add(m, "Browse this PC\u2026", "Ctrl+B", delegate { OpenBrowse(null); });
            ToolStripMenuItem tools = Branch(m, "Tools");
            Menus.Add(tools.DropDown, "Follow an item\u2026", "Ctrl+I", delegate { FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); });
            Menus.Add(tools.DropDown, "Compare two logs\u2026", delegate { ShowCompare(null); });
            Menus.Add(tools.DropDown, "Collect logs for a case\u2026", delegate { ShowCollect(null); });
            Menus.Add(tools.DropDown, "Error lookup", "Ctrl+L", delegate { ShowLookup(null); });
            Menus.Add(m, "Watch window", "Ctrl+Shift+W", delegate { ToggleWatchWindow(); });
            Menus.Separator(m);
            ToolStripMenuItem save = Branch(m, "Save and export");
            FillSave(save.DropDown);
            ToolStripMenuItem go = Branch(m, "Go");
            FillGo(go.DropDown, has);
            Menus.Add(m, "Reload", "F5", delegate { Reload(); }).Enabled = has && !compare;
            Menus.Separator(m);
            ToolStripMenuItem th = Branch(m, "Theme");
            FillTheme(th.DropDown);
            Menus.Add(m, "Settings\u2026", "Ctrl+,", delegate { OpenSettings(null); });
            ToolStripMenuItem help = Branch(m, "Help");
            FillHelp(help.DropDown);
            Menus.Separator(m);
            Menus.Add(m, "Back", "Alt+Left", delegate { NavGo(false); }).Enabled = history.CanBack && !compare;
            Menus.Add(m, "Forward", "Alt+Right", delegate { NavGo(true); }).Enabled = history.CanForward && !compare;
            Menus.Add(m, "Start page", "Alt+Home", delegate { ShowStartPage(); });
            return m;
        }

        void FillGo(ToolStrip m, bool has)
        {
            Menus.Add(m, "Go to line\u2026", "Ctrl+G", delegate { GoToLine(); }).Enabled = has;
            Menus.Add(m, "Next error", "F8", delegate { ErrStep(1); }).Enabled = has && st.SevCount[3] > 0;
            Menus.Add(m, "Previous error", "Shift+F8", delegate { ErrStep(-1); }).Enabled = has && st.SevCount[3] > 0;
            Menus.Separator(m);
            Menus.Add(m, "Next highlight", "F7", delegate { HlStep(1); }).Enabled = has && markAny > 0;
            Menus.Add(m, "Previous highlight", "Shift+F7", delegate { HlStep(-1); }).Enabled = has && markAny > 0;
            Menus.Separator(m);
            Menus.Add(m, "Next bookmark", "F2", delegate { NextBookmark(1); }).Enabled = has;
            Menus.Add(m, "Previous bookmark", "Shift+F2", delegate { NextBookmark(-1); }).Enabled = has;
            Menus.Add(m, "Next match", "F3", delegate { FindStep(1); }).Enabled = has;
            Menus.Add(m, "Previous match", "Shift+F3", delegate { FindStep(-1); }).Enabled = has;
        }

        void FillTheme(ToolStrip m)
        {
            string now = Theme.SavedName();
            foreach (string n in Palettes.Choices)
            {
                string name = n;
                ToolStripMenuItem mi = Menus.Add(m, name, delegate { Theme.Override = null; Settings.Set("Theme", name); ApplySettings(); });
                mi.Checked = string.Equals(name, now, StringComparison.OrdinalIgnoreCase);
            }
            ToolStripDropDownMenu dd = m as ToolStripDropDownMenu;
            if (dd != null) dd.ShowCheckMargin = true;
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
            start.SetRecent(Settings.RecentEntries());
        }

        // The menu of the files pill: each log with what can be done to it, then what is done to all of them.
        ContextMenuStrip FilesMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            string[] paths = OpenPaths();
            bool has = LogsOpen;
            int shown = 0;
            foreach (string p in paths)
            {
                if (++shown > 12) break;
                string path = p;
                ToolStripMenuItem sub = Branch(m, LogName(path));
                sub.ToolTipText = path;
                bool file = !EventLogs.IsChannel(path) && path.IndexOf('*') < 0;
                Menus.Add(sub.DropDown, "Open folder", delegate { ShowInFolder(path); }).Enabled = file;
                Menus.Add(sub.DropDown, "Copy path", delegate { Menus.Copy(path); });
                Menus.Add(sub.DropDown, "Close this log", delegate { CloseOneLog(path); }).Enabled = has && paths.Length > 0;
            }
            if (paths.Length > shown)
                Menus.Add(m, "and " + (paths.Length - shown) + " more\u2026", null).Enabled = false;
            if (paths.Length > 0) Menus.Separator(m);
            Menus.Add(m, "Merge in\u2026", "Ctrl+Shift+O", delegate { PickFiles(true, null); }).Enabled = has;
            Menus.Add(m, "Reload", "F5", delegate { Reload(); }).Enabled = has && cmp == null;
            Menus.Add(m, "Save session\u2026", "Ctrl+S", delegate { SaveSession(); }).Enabled = has;
            Menus.Add(m, "Copy the paths", delegate { Menus.Copy(string.Join("\r\n", paths)); }).Enabled = paths.Length > 0;
            string pc = ComputerOfOpenLogs();
            if (!string.IsNullOrEmpty(pc))
            {
                Menus.Separator(m);
                Menus.Add(m, "Browse " + pc, delegate { BrowseComputer(pc); });
            }
            return m;
        }

        static string LogName(string path)
        {
            if (EventLogs.IsChannel(path)) return path;
            try { return Path.GetFileName(path); }
            catch (ArgumentException) { return path; }
        }

        void ShowInFolder(string path)
        {
            try { Process.Start("explorer.exe", "/select,\"" + path + "\""); }
            catch (Exception) { Note("Could not open the folder of " + path); }
        }

        // Opens the other logs again. The last one closed gives the start page.
        void CloseOneLog(string path)
        {
            List<string> rest = new List<string>();
            foreach (string p in OpenPaths()) if (!string.Equals(p, path, StringComparison.OrdinalIgnoreCase)) rest.Add(p);
            if (rest.Count == 0) { ShowStartPage(); return; }
            OpenAny(rest.ToArray(), false);
        }

        // The computer the open logs are from, or null: the made-up laptop, another PC, or this one.
        string ComputerOfOpenLogs()
        {
            if (demoMode) return Demo.Computer;
            if (st.Sources.Count == 0) return null;
            string pc = Ticket.ComputerFor(OpenPaths(), "");
            return string.IsNullOrEmpty(pc) ? null : pc;
        }

        void BrowseComputer(string pc)
        {
            if (demoMode || LogLocations.IsLocal(pc)) { OpenBrowse(null); return; }
            Telemetry.Count("browse");
            browse.CanMerge = st.Sources.Count > 0 && !loading;
            browse.IncludeHistory = AutoMerge;
            ShowView(ViewKind.Browse);
            browse.ShowFor(pc, localLocations, null);
        }

        public const string GitHubUrl = "https://github.com/" + Updates.Repo;

        ContextMenuStrip HelpMenu()
        {
            ContextMenuStrip m = Menus.New(theme);
            FillHelp(m);
            return m;
        }

        // Help: the start page, what's new, Search, the keys, the command line, feedback and About.
        void FillHelp(ToolStrip m)
        {
            Menus.Add(m, "Start page", delegate { ShowStartPage(); });
            Menus.Add(m, "What's new", delegate { ShowAllNotes(); });
            Menus.Separator(m);
            Menus.Add(m, "Search", "Ctrl+K", delegate { OpenSearch(true); });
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
        }

        void OpenLink(string url)
        {
            try { Process.Start(url); }
            catch (Exception) { Note("Could not open " + url); }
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
    }
}
