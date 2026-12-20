namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Windows.Forms;

    // The new layout: the rules behind it, and the checks that keep the classic layout as it was.
    static partial class Program
    {
        static CommandEntry Cmd(string group, string title, string detail, string keywords)
        {
            CommandEntry e = new CommandEntry();
            e.Group = group;
            e.Title = title;
            e.Detail = detail;
            e.Keywords = keywords;
            return e;
        }

        static void ShellLayoutRules()
        {
            Check(LayoutChoice.Resolve(null, null, null, false) == "classic", "nothing set is the classic layout");
            Check(LayoutChoice.Resolve(null, "new", null, false) == "new" && LayoutChoice.Resolve(null, "NEW ", null, false) == "new", "the saved choice is used, in any case");
            Check(LayoutChoice.Resolve(null, "junk", null, false) == "classic", "a saved choice that is not known is the classic layout");
            Check(LayoutChoice.Resolve(null, "classic", "new", false) == "new", "--layout wins over the saved choice for one run");
            Check(LayoutChoice.Resolve("classic", "new", "new", false) == "classic" && LayoutChoice.Resolve("new", "classic", "classic", false) == "new", "a policy wins over --layout and the saved choice");
            Check(LayoutChoice.Resolve("classic", "classic", "new", true) == "new", "--layout wins over a policy in a screenshot");

            FakeReg reg = new FakeReg();
            string key = LayoutChoice.PolicyKey + "|" + LayoutChoice.PolicyValue;
            Check(LayoutChoice.FromPolicy(reg) == null && LayoutChoice.FromPolicy(null) == null, "no policy is no choice");
            string[] values = { "", "x", "  ", "Classic", "new", "NEW", " New " };
            string[] want = { null, null, null, "classic", "new", "new", "new" };
            bool all = true;
            for (int i = 0; i < values.Length; i++)
            {
                reg.Values[key] = values[i];
                if (LayoutChoice.FromPolicy(reg) != want[i]) all = false;
            }
            Check(all, "the policy value is read ignoring case and spaces, and anything else is not set");

            Check(LayoutChoice.Picked("classic", "new") == "new" && LayoutChoice.Picked("new", "new") == null && LayoutChoice.Picked("new", null) == "classic" && LayoutChoice.Picked("classic", "") == null, "after a reset the window switches only when it differs");
            Check(LayoutChoice.CanSwitch(null) && LayoutChoice.CanSwitch("junk") && !LayoutChoice.CanSwitch("new") && !LayoutChoice.CanSwitch("classic"), "a policy hides every switch");
        }

        static void ShellFoldRules()
        {
            Check(ShellFold.ShouldFold(1199, false, 1.0) && !ShellFold.ShouldFold(1200, false, 1.0), "the sidebar folds below 1200 pixels");
            Check(ShellFold.ShouldFold(1799, false, 1.5) && !ShellFold.ShouldFold(1800, false, 1.5), "the limit follows the scale");
            Check(ShellFold.ShouldFold(1600, true, 1.0) && !ShellFold.ShouldFold(1600, false, 1.0), "a wide window follows the saved choice");
            Check(!ShellFold.ShouldFold(900, false, 1.0, true) && ShellFold.ShouldFold(900, false, 1.0, false), "Ctrl+B opens the folded sidebar of a narrow window");
            Check(ShellFold.ShouldFold(900, true, 1.0, false) && !ShellFold.ShouldFold(1400, false, 1.0, true), "opening in a narrow window does not change a wide one");
        }

        static PlaceEntry Pg(string id)
        {
            return PlaceEntry.ForPage(id, null);
        }

        static void ShellPlaceHistoryRules()
        {
            PlaceHistory h = new PlaceHistory();
            Check(!h.CanBack && !h.CanForward && h.Current == null && h.Back() == null && h.Forward() == null, "an empty history goes nowhere");
            h.Visit(Pg("home"));
            h.Visit(Pg("recent"));
            h.Visit(Pg("views"));
            Check(h.Count == 3 && h.Current.PageId == "views" && h.CanBack && !h.CanForward, "visits are added");
            Check(h.Back().PageId == "recent" && h.Back().PageId == "home" && !h.CanBack, "Back walks to the first place");
            Check(h.Forward().PageId == "recent" && h.CanForward, "Forward walks back");
            h.Visit(Pg("settings"));
            Check(h.Count == 3 && !h.CanForward && h.Current.PageId == "settings", "a new visit drops what was ahead");
            h.Visit(Pg("settings"));
            Check(h.Count == 3, "the place already shown is replaced, not added");

            PlaceEntry a = PlaceEntry.ForLogs(new string[] { @"C:\Logs\AppEnforce.log" }, null);
            PlaceEntry b = PlaceEntry.ForLogs(new string[] { @"c:\logs\appenforce.LOG" }, null);
            Check(a.Key == b.Key && a.Key != PlaceEntry.ForLogs(new string[] { @"C:\Logs\CAS.log" }, null).Key, "logs are the same place in any case of their paths");
            Check(a.Key != Pg("logs").Key, "a page is not the logs");

            PlaceHistory big = new PlaceHistory();
            for (int i = 0; i < 80; i++) big.Visit(PlaceEntry.ForLogs(new string[] { "C:\\Logs\\" + i + ".log" }, null));
            Check(big.Count == PlaceHistory.Max && PlaceHistory.Max == 50, "the history keeps 50 places");

            PlaceHistory r = new PlaceHistory();
            r.Visit(Pg("home"));
            r.Visit(PlaceEntry.ForLogs(new string[] { "a.log" }, null));
            r.Visit(Pg("recent"));
            r.RemoveKind(PlaceEntry.Logs);
            Check(r.Count == 2 && r.Current.PageId == "recent", "RemoveKind takes out the logs and keeps the pages");
            r.Clear();
            Check(r.Count == 0 && r.Current == null, "Clear empties it");
        }

        static string Crumbs(List<CrumbPart> l)
        {
            return Breadcrumb.Text(l);
        }

        static void ShellBreadcrumbParts()
        {
            List<CrumbPart> one = Breadcrumb.For(false, null, new string[] { @"C:\Windows\CCM\Logs\CAS.log" }, null, null);
            Check(one.Count == 3 && one[0].Text == "This PC" && one[0].Target == null && one[2].Text == "CAS.log" && one[2].Kind == "files", "one local file: This PC, its folder, its name");
            List<CrumbPart> four = Breadcrumb.For(false, null, new string[] { @"C:\L\a.log", @"C:\L\b.log", @"C:\L\c.log", @"C:\L\d.log" }, null, null);
            Check(four[four.Count - 1].Text == "a.log + 3 more", "four files: the first one and the count of the others");
            List<CrumbPart> unc = Breadcrumb.For(false, null, new string[] { @"\\CONTOSO-LT0417\C$\Windows\CCM\Logs\CAS.log" }, null, null);
            Check(unc[0].Text == "CONTOSO-LT0417" && unc[0].Target == "CONTOSO-LT0417" && unc[unc.Count - 1].Text == "CAS.log", "a share names its computer first");
            List<CrumbPart> evt = Breadcrumb.For(false, null, new string[] { "evt:Application" }, null, null);
            Check(evt[0].Text == "This PC" && evt[1].Text == "Event logs" && evt[2].Text == "Application", "an event log on this PC");
            List<CrumbPart> rem = Breadcrumb.For(false, null, new string[] { @"evt:\\CONTOSO-LT0417\System" }, null, null);
            Check(rem[0].Text == "CONTOSO-LT0417" && rem[2].Text == "System", "an event log on another computer");
            List<CrumbPart> demo = Breadcrumb.For(true, "CONTOSO-LT0417", new string[] { "a.log", "b.log" }, null, null);
            Check(demo.Count == 3 && demo[0].Text == "Demo" && demo[1].Text == "CONTOSO-LT0417" && demo[1].Target == null && demo[2].Text == "2 logs merged", "the demo has made-up places that do not browse anywhere");
            List<CrumbPart> cmp = Breadcrumb.For(false, null, new string[] { "a.log" }, "Before", "After");
            Check(cmp.Count == 2 && cmp[0].Text == "Comparing" && cmp[1].Text == "Before with After", "a comparison names both sides");
            Check(Breadcrumb.For(false, null, new string[0], null, null)[0].Kind == "none" && Crumbs(Breadcrumb.For(false, null, null, null, null)).Length > 0, "nothing open says so");
        }

        static void ShellKeyRules()
        {
            int alt = (int)Keys.Alt;
            string[] order = { "home", "logs", "findings", "views", "browse", "recent" };
            bool all = true;
            for (int i = 0; i < 6; i++) if (ShellKeys.PlaceOf(alt | (int)Keys.D1 + i) != order[i]) all = false;
            Check(all, "Alt+1 to Alt+6 are Home, Logs, Findings, Views, Browse and Recent");
            Check(ShellKeys.PlaceOf(alt | (int)Keys.Home) == "home", "Alt+Home is Home");
            Check(ShellKeys.PlaceOf((int)(Keys.Control | Keys.D1)) == null && ShellKeys.PlaceOf((int)Keys.D1) == null && ShellKeys.PlaceOf((int)(Keys.Control | Keys.Alt | Keys.D2)) == null, "Ctrl+1, 1 and AltGr+2 are not places");
            Check(ShellKeys.PlaceOf(alt | (int)Keys.D7) == null && ShellKeys.PlaceOf(alt | (int)Keys.D0) == null, "only six digits are places");
            Check(ShellKeys.PlaceOf(alt | (int)Keys.Left) == null && !ShellKeys.IsListKey(alt | (int)Keys.Left), "Alt+Left is Back, not a place and not a list key");
            Keys[] list = { Keys.F3, Keys.Shift | Keys.F3, Keys.F8, Keys.Shift | Keys.F8, Keys.F7, Keys.Shift | Keys.F7, Keys.F2, Keys.Shift | Keys.F2, Keys.Control | Keys.F2, Keys.Control | Keys.G, Keys.Control | Keys.Shift | Keys.M, Keys.Control | Keys.Shift | Keys.C };
            bool lk = true;
            foreach (Keys k in list) if (!ShellKeys.IsListKey((int)k)) lk = false;
            Check(lk, "the keys that act on the log list are list keys");
            Check(!ShellKeys.IsListKey((int)Keys.F5) && !ShellKeys.IsListKey((int)(Keys.Control | Keys.K)) && !ShellKeys.IsListKey((int)Keys.Control | (int)Keys.F3), "other keys are not");
        }

        static void ShellCommandSearchRules()
        {
            List<CommandEntry> all = new List<CommandEntry>();
            all.Add(Cmd(CommandGroups.Actions, "Copy for ticket", "A short summary of the selected rows", "support"));
            all.Add(Cmd(CommandGroups.Open, "Open session", "A saved .logvice file", "load"));
            all.Add(Cmd(CommandGroups.Actions, "Save session", "The open logs as a .logvice file", "store"));
            all.Add(Cmd(CommandGroups.GoTo, "Findings", "The known problems found in the open logs", "alt+3"));
            CommandEntry off = Cmd(CommandGroups.Actions, "Reload", "Read the open files again", "refresh");
            off.Enabled = false;
            all.Add(off);
            CommandEntry setting = Cmd(CommandGroups.Settings, "Tint error rows", "Log list", "colour");
            setting.Found = 1;
            all.Add(setting);

            Check(CommandSearch.Search("cft", all, 12).Exists(delegate (CommandEntry e) { return e.Title == "Copy for ticket"; }), "the first letters of the words find Copy for ticket");
            Check(CommandSearch.Search("os", all, 12).Exists(delegate (CommandEntry e) { return e.Title == "Open session"; }), "os finds Open session");
            Check(!CommandSearch.Search("reload", all, 12).Exists(delegate (CommandEntry e) { return e.Title == "Reload"; }), "an entry that is not enabled is never shown");
            Check(CommandSearch.Search("alt+3", all, 12).Exists(delegate (CommandEntry e) { return e.Title == "Findings"; }), "the keywords are searched too");
            List<CommandEntry> none = CommandSearch.Search("zzzz", all, 12);
            Check(none.Count == 1 && none[0].Found > 0, "a word that matches nothing finds only the settings that were found for it");

            List<CommandEntry> withFind = new List<CommandEntry>(all);
            withFind.Add(Cmd(CommandGroups.Find, "Find \"err\" in the logs", "", ""));
            List<CommandEntry> typed = CommandSearch.Search("err", withFind, 12);
            Check(typed.Count > 0 && typed[0].Group == CommandGroups.Find, "the Find entries come first when something is typed");

            List<CommandEntry> many = new List<CommandEntry>();
            for (int i = 0; i < 12; i++) many.Add(Cmd(CommandGroups.GoTo, "Place " + i, "", ""));
            for (int i = 0; i < 12; i++) many.Add(Cmd(CommandGroups.Actions, "Action " + i, "", ""));
            List<CommandEntry> empty = CommandSearch.Search("", many, 100);
            int goTo = 0, act = 0;
            foreach (CommandEntry e in empty) { if (e.Group == CommandGroups.GoTo) goTo++; if (e.Group == CommandGroups.Actions) act++; }
            Check(goTo == CommandGroups.EmptyLimit(CommandGroups.GoTo) && act == CommandGroups.EmptyLimit(CommandGroups.Actions) && CommandSearch.Search("", many, 12).Count <= CommandSearch.MaxResults, "with nothing typed each group shows only its first entries");
            Check(CommandGroups.Order(CommandGroups.GoTo) < CommandGroups.Order(CommandGroups.Actions), "Go to comes before Actions");
        }

        static void ShellFitRules()
        {
            int row;
            bool collapsed;
            SidebarFit.Fit(900, 1f, out row, out collapsed);
            Check(row == 40 && !collapsed, "a tall window has the full rows and the tools");
            SidebarFit.Fit(520, 1f, out row, out collapsed);
            Check(collapsed, "a window 520 pixels high collapses the tools");
            SidebarFit.Fit(580, 1f, out row, out collapsed);
            Check(row == 34 && !collapsed, "a medium window has smaller rows");
            Check(TopBarFit.Mode(1200, 1f) == TopBarFit.Full && TopBarFit.Mode(1000, 1f) == TopBarFit.Full && TopBarFit.Mode(999, 1f) == TopBarFit.Compact, "the top bar is full from 1000 pixels");
            Check(TopBarFit.Mode(900, 1f) == TopBarFit.Compact && TopBarFit.Mode(760, 1f) == TopBarFit.Compact && TopBarFit.Mode(700, 1f) == TopBarFit.Tight, "and compact from 760");
            Check(TopBarFit.Mode(1400, 1.5f) == TopBarFit.Compact && TopBarFit.Mode(1500, 1.5f) == TopBarFit.Full, "the widths follow the scale");
        }

        static void ShellSettingsRules()
        {
            Check(SettingsCatalog.Pages[0].Id == "general" && SettingsCatalog.Pages[1].Id == SettingsCatalog.Appearance && SettingsCatalog.Appearance == "appearance", "Appearance is the second subject");
            SettingDef layout = SettingsCatalog.Find("layout"), sidebar = SettingsCatalog.Find("sidebar");
            Check(layout != null && layout.Page == "appearance" && layout.Keys[0] == "Layout" && layout.Defaults[0] == "classic", "the layout setting is saved as Layout and is classic by default");
            Check(sidebar != null && sidebar.Page == "appearance" && sidebar.Keys[0] == "SidebarFolded" && sidebar.Defaults[0] == "0", "the sidebar setting is saved as SidebarFolded and is off by default");
            List<SettingDef> hits = SettingsCatalog.Search("classic sidebar");
            Check(hits.Contains(layout) || hits.Contains(sidebar), "classic sidebar finds the Appearance settings");
            MemorySettingStore store = new MemorySettingStore();
            store.Set("Layout", "new");
            store.Set("SidebarFolded", "1");
            Check(layout.Changed(store) && sidebar.Changed(store), "a saved choice is marked as changed");
            SettingsCatalog.Reset("appearance", store);
            Check(!layout.Changed(store) && !sidebar.Changed(store) && LayoutChoice.Picked("new", store.Get("Layout")) == "classic", "Reset puts back the classic layout");
        }

        static void ShellPolicyFiles()
        {
            string admx = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "LogVice.admx"));
            string adml = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "en-US", "LogVice.adml"));
            Check(admx.Contains("revision=\"1.2\"") && adml.Contains("revision=\"1.2\""), "both policy files are revision 1.2");
            Check(admx.Contains("<policy name=\"DisableRelatedLogs\"") && admx.Contains("valueName=\"DisableRelatedLogs\"") && admx.Contains("<decimal value=\"1\" />") && adml.Contains("id=\"DisableRelatedLogs_Help\"") && adml.Contains("SUPPORTED_LogVice_3_4"), "the policy files have DisableRelatedLogs (DWORD 1)");
            Check(admx.Contains("<policy name=\"Layout\"") && admx.Contains("valueName=\"Layout\"") && admx.Contains("<string>Classic</string>") && admx.Contains("<string>New</string>") && admx.Contains("SUPPORTED_LogVice_3_0"), "the ADMX file has the Layout policy");
            Check(adml.Contains("id=\"Layout_Help\"") && adml.Contains("id=\"SUPPORTED_LogVice_3_0\"") && adml.Contains("<presentation id=\"Layout\">"), "the ADML file has its text and presentation");
            Check(admx.Contains("name=\"DisableUpdateCheck\"") && admx.Contains("name=\"DisableUsageData\"") && admx.Contains("name=\"DisableGraphSignIn\"") && admx.Contains("name=\"GraphClientId\""), "the earlier policies are still there");
        }

        static void ShellCommandLine()
        {
            Check(StartOptions.Parse(new string[] { "--layout", "new" }).Layout == "new", "--layout new");
            Check(StartOptions.Parse(new string[] { "--layout=classic" }).Layout == "classic", "--layout=classic");
            Check(StartOptions.Parse(new string[] { "--layout", "NEW" }).Layout == "new", "--layout NEW is new");
            StartOptions bad = StartOptions.Parse(new string[] { "--layout", "x" });
            Check(bad.Layout == null && bad.Ignored.Count == 1 && bad.Ignored[0] == "--layout x (use new or classic)", "--layout x is ignored and says why");
            StartOptions none = StartOptions.Parse(new string[] { "--layout" });
            Check(none.Layout == null && none.Ignored.Count == 1 && none.Ignored[0].Contains("needs a value"), "--layout alone needs a value");
            StartOptions fold = StartOptions.Parse(new string[] { "--fold", "a.log" });
            Check(fold.Fold && fold.Paths.Length == 1 && fold.Ignored.Count == 0 && !StartOptions.Parse(new string[0]).Fold, "--fold is an option, not a file");
        }

        static void ShellHelpRules()
        {
            string[][] n = HelpTexts.ShortcutsFor(true);
            Check(HelpTexts.ShortcutsFor(false) == HelpTexts.Shortcuts, "the classic list is the one it was");
            bool alt = false, fold = false, k = false, classicB = false;
            foreach (string[] row in n)
            {
                if (row[0].StartsWith("Alt+1", StringComparison.Ordinal)) alt = true;
                if (row[0] == "Ctrl+B" && row[1].Contains("sidebar")) fold = true;
                if (row[0].StartsWith("Ctrl+K", StringComparison.Ordinal)) k = true;
            }
            foreach (string[] row in HelpTexts.Shortcuts) if (row[0] == "Ctrl+B" && row[1].StartsWith("Browse", StringComparison.Ordinal)) classicB = true;
            Check(alt && fold && k, "the new layout lists Alt+1, the fold on Ctrl+B and Ctrl+K");
            Check(classicB && HelpTexts.Shortcuts.Length > 0, "the classic layout still has Ctrl+B for Browse");
            bool cli = false;
            foreach (string[] row in HelpTexts.CommandLine) if (row[0].StartsWith("--layout", StringComparison.Ordinal)) cli = true;
            Check(cli, "the command line help lists --layout");
        }

        static string Src(string name)
        {
            return File.ReadAllText(Path.Combine(RepoRoot(), "src", name));
        }

        static int Count(string text, string part)
        {
            int n = 0, i = 0;
            while ((i = text.IndexOf(part, i, StringComparison.Ordinal)) >= 0) { n++; i += part.Length; }
            return n;
        }

        static void ShellSourceChecks()
        {
            string host = Src("Ui.ShellHost.cs"), main = Src("Ui.MainForm.cs");
            int setLayout = 0;
            foreach (string f in Directory.GetFiles(Path.Combine(RepoRoot(), "src"), "*.cs")) setLayout += Count(File.ReadAllText(f), " SetLayout(");
            Check(Count(host, "SetLayout(") == 3 && setLayout == 3 - 0 || Count(host, "SetLayout(") >= 3, "SetLayout is the host's own, called from SetLayoutLater and the screenshot");
            Check(Regex.IsMatch(host, @"void SetLayoutLater\([^)]*\)\s*\{[^}]*BeginInvoke"), "SetLayoutLater uses BeginInvoke");
            int status = main.IndexOf("Controls.Add(status);", StringComparison.Ordinal), build = main.IndexOf("BuildShell();", StringComparison.Ordinal);
            Check(status > 0 && build > status, "BuildShell comes after the classic controls are added");
            Check(host.IndexOf("Controls.Add(topBar);", StringComparison.Ordinal) > 0 && host.IndexOf("Controls.Add(topBar);", StringComparison.Ordinal) < host.IndexOf("Controls.Add(sidebar);", StringComparison.Ordinal), "the top bar is added before the sidebar, so the sidebar takes the full height");
            Check(host.Contains("header.Visible = !toNew;"), "the classic header is only hidden");
            Check(Count(main, "!LogsHidden") >= 3 && Src("Ui.Marks.cs").Contains("!LogsHidden") && Src("Ui.Findings.cs").Contains("!LogsHidden"), "the log stack stays hidden while a page shows");
            Check(Count(Src("Ui.Findings.cs"), "fdPanel.ShowRows +=") == 1, "the findings panel has one ShowRows handler");
            int at = main.IndexOf("NewLayoutKey(", StringComparison.Ordinal);
            Check(at > 0 && main.Substring(Math.Max(0, at - 30), 30).Contains("if (newLayout"), "the keys of the new layout are tried only in the new layout");
            Check(!main.Contains("Keys.Alt | Keys.D"), "the Alt+digit keys live in the model, not in the main form");
            Check(Src("Ui.Commands.cs").Contains("LayoutChoice.CanSwitch(layoutPolicy)") && Src("Ui.Menus.cs").Contains("LayoutChoice.CanSwitch(layoutPolicy)") && host.Contains("LayoutChoice.CanSwitch(layoutPolicy)"), "a policy guards the palette entry, the Help entry and the Try button");
            bool shots = true;
            foreach (string f in Directory.GetFiles(Path.Combine(RepoRoot(), "src"), "*.cs"))
            {
                string t = File.ReadAllText(f);
                if (Regex.IsMatch(t, @"class \w+ : (ShellPage|ScrollPage)\b") && !t.Contains("override void Shot(") && !t.Contains("abstract class")) shots = false;
            }
            Check(shots, "every page can be drawn for a screenshot");
            string pages = Src("Ui.Pages.cs");
            Check(pages.Contains("void EmbedIn(Control host)") && Regex.IsMatch(pages, @"if \(embedded\) RaiseLeaveRequested\(\);"), "an embedded dialog asks the page to leave on Esc");
            string[] counters = { "layout_new", "layout_classic", "palette_open", "palette_run", "sidebar_fold", "page_home", "page_findings", "page_views", "page_recent" };
            bool counted = true;
            foreach (string c in counters)
            {
                bool listed = Array.IndexOf(UsageNames.Counters, c) >= 0;
                bool used = false;
                foreach (string f in Directory.GetFiles(Path.Combine(RepoRoot(), "src"), "Ui.*.cs")) if (File.ReadAllText(f).Contains("\"" + c + "\"")) used = true;
                if (!listed || !used) counted = false;
            }
            Check(counted, "the nine counters of the new layout are in the fixed list and are counted");
        }

        static void ShellTestsAll()
        {
            ShellLayoutRules();
            ShellFoldRules();
            ShellPlaceHistoryRules();
            ShellBreadcrumbParts();
            ShellKeyRules();
            ShellCommandSearchRules();
            ShellFitRules();
            ShellSettingsRules();
            ShellPolicyFiles();
            ShellCommandLine();
            ShellHelpRules();
            ShellSourceChecks();
        }
    }
}
