namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.RegularExpressions;

    // The search drop-down, the "..." menu, the start page rules, the settings and policies of 4.0, and the keys and counters.
    static partial class Program
    {
        static CommandEntry SCmd(string group, string title, string keywords)
        {
            CommandEntry e = new CommandEntry();
            e.Group = group;
            e.Title = title;
            e.Keywords = keywords;
            return e;
        }

        static SearchContext SCtx(bool logs)
        {
            SearchContext c = new SearchContext();
            c.LogsOpen = logs;
            c.Commands.Add(SCmd(CommandGroups.Actions, "Reload", "refresh read again"));
            c.Commands.Add(SCmd(CommandGroups.Actions, "Copy for ticket", "copy clipboard summary support"));
            c.Commands.Add(SCmd(CommandGroups.Actions, "Next error", "error jump"));
            c.Commands.Add(SCmd(CommandGroups.Open, "Open files", "open log file"));
            c.Commands.Add(SCmd(CommandGroups.Open, "Error lookup", "error code lookup hresult"));
            c.Commands.Add(SCmd(CommandGroups.Views, "Open view: Failed installs", "view saved"));
            c.Commands.Add(SCmd(CommandGroups.Recent, "AppEnforce.log + 8 more", "recent open"));
            c.Commands.Add(SCmd(CommandGroups.LogVice, "Theme: Dark", "colour dark"));
            c.Components.AddRange(new string[] { "AppEnforce", "AppDiscovery", "CAS", "ContentTransferManager" });
            c.RuleNames.AddRange(new string[] { "Downloads", "Retries" });
            return c;
        }

        static bool Has(List<CommandEntry> l, SearchKind kind, string arg)
        {
            foreach (CommandEntry e in l) if (e.Kind == kind && (arg == null || e.Arg == arg)) return true;
            return false;
        }

        static void SearchRanking()
        {
            List<CommandEntry> r = SearchModel.Rank("timesheet", false, SCtx(true), 12);
            Check(r.Count > 0 && r[0].Kind == SearchKind.FindText && r[0].Arg == "timesheet" && r[0].Group == CommandGroups.Find, "search: Find is the first line when logs are open");
            Check(Has(r, SearchKind.FilterText, "timesheet") && Has(r, SearchKind.ExcludeText, "timesheet"), "search: a text can also filter the rows or hide them");
            r = SearchModel.Rank("timesheet", false, SCtx(false), 12);
            Check(!Has(r, SearchKind.FindText, null) && !Has(r, SearchKind.FilterText, null), "search: without logs there is no find or filter line");
            r = SearchModel.Rank("reload", false, SCtx(true), 12);
            Check(r[0].Kind == SearchKind.FindText && r.Exists(delegate (CommandEntry e) { return e.Title == "Reload"; }), "search: the command is there, after the find");
            r = SearchModel.Rank("reload", true, SCtx(true), 12);
            Check(r[0].Title == "Reload" && r.Exists(delegate (CommandEntry e) { return e.Kind == SearchKind.FindText; }), "search: Ctrl+K puts the best command first and keeps the find");
            r = SearchModel.Rank("zzzz", true, SCtx(true), 12);
            Check(r.Count > 0 && r[0].Kind == SearchKind.FindText, "search: Ctrl+K with no command that fits still offers the find");
            r = SearchModel.Rank("", true, SCtx(true), 12);
            Check(r.Count > 0 && !Has(r, SearchKind.FindText, null) && r.Exists(delegate (CommandEntry e) { return e.Title == "Reload"; }), "search: nothing typed shows the first commands of each group");
            r = SearchModel.Rank("cft", true, SCtx(true), 12);
            Check(r[0].Title == "Copy for ticket", "search: the first letters of the words find Copy for ticket");
            string longText = new string('x', 90);
            r = SearchModel.Rank(longText, false, SCtx(true), 12);
            Check(r[0].Title.Length < 70 && r[0].Arg == longText, "search: a long text is shortened in the line and kept whole in the action");
            SearchContext rx = SCtx(true);
            rx.Regex = true;
            r = SearchModel.Rank("fail.*1603", false, rx, 12);
            CommandEntry filter = r.Find(delegate (CommandEntry e) { return e.Kind == SearchKind.FilterText; });
            Check(filter != null && filter.Detail == "Regular expression", "search: with the toggle on the filter line says regular expression");
            SearchContext many = SCtx(true);
            for (int i = 0; i < 40; i++) many.Commands.Add(SCmd(CommandGroups.Actions, "Reload thing " + i, ""));
            Check(SearchModel.Rank("reload", false, many, 12).Count <= 12, "search: at most twelve lines");
            CommandEntry off = SCmd(CommandGroups.Actions, "Reload everything", "");
            off.Enabled = false;
            SearchContext dis = SCtx(true);
            dis.Commands.Add(off);
            Check(!SearchModel.Rank("everything", false, dis, 12).Contains(off), "search: a command that is not enabled is not shown");
        }

        static void SearchCodesAndPrefixes()
        {
            List<CommandEntry> r = SearchModel.Rank("1603", false, SCtx(true), 12);
            Check(Has(r, SearchKind.Code, "1603") && r.Exists(delegate (CommandEntry e) { return e.Title == "Look up 1603"; }), "search: a code typed offers Look up 1603");
            Check(r[0].Kind == SearchKind.FindText, "search: the find still comes first for a code");
            Check(Has(SearchModel.Rank("0x80072EE7", false, SCtx(false), 12), SearchKind.Code, "0x80072EE7"), "search: a hex code can be looked up with no logs open");
            Check(Has(SearchModel.Rank("80072EE7", false, SCtx(true), 12), SearchKind.Code, "80072EE7"), "search: eight hex digits from 8 are a code");
            uint code;
            Check(!SearchModel.LooksLikeCode("bad", out code) && !SearchModel.LooksLikeCode("face", out code) && !SearchModel.LooksLikeCode("AppEnforce", out code) && !SearchModel.LooksLikeCode("12345678901", out code), "search: words that are made of hex letters are not codes");
            Check(SearchModel.LooksLikeCode("1603", out code) && code == 1603 && SearchModel.LooksLikeCode(" 0x643 ", out code) && code == 0x643, "search: decimal and 0x codes are read");

            r = SearchModel.Rank("comp:appe", false, SCtx(true), 12);
            Check(r.Count >= 1 && r[0].Kind == SearchKind.Component && r[0].Arg == "AppEnforce" && !Has(r, SearchKind.FindText, null), "search: comp: gives Only rows from AppEnforce and no find");
            Check(Has(SearchModel.Rank("COMP:cas", false, SCtx(true), 12), SearchKind.Component, "CAS") && Has(SearchModel.Rank("component:cas", false, SCtx(true), 12), SearchKind.Component, "CAS"), "search: comp: and component: work in any case");
            r = SearchModel.Rank("comp:", false, SCtx(true), 12);
            int comps = 0;
            foreach (CommandEntry e in r) if (e.Kind == SearchKind.Component) comps++;
            Check(comps == 4, "search: comp: alone lists the components");
            Check(SearchModel.Rank("comp:nothing", false, SCtx(true), 12).Count == 0, "search: a component the logs do not have gives no line to run");
            r = SearchModel.Rank("thread:5096", false, SCtx(true), 12);
            Check(r.Count >= 1 && r[0].Kind == SearchKind.Thread && r[0].Number == 5096 && r[0].Title == "Only thread 5096", "search: thread: gives Only thread 5096");
            Check(SearchModel.Rank("thread:abc", false, SCtx(true), 12).Count == 0, "search: thread: wants a number");
            r = SearchModel.Rank("level:error", false, SCtx(true), 12);
            Check(r[0].Kind == SearchKind.Level && r[0].Number == 4, "search: level:error is the error bit");
            Check(SearchModel.Rank("level:warn", false, SCtx(true), 12)[0].Number == 2 && SearchModel.Rank("level:info", false, SCtx(true), 12)[0].Number == 1 && SearchModel.Rank("Level:Warnings", false, SCtx(true), 12)[0].Number == 2, "search: level: takes warn, info and plural names");
            Check(SearchModel.Rank("level:error", false, SCtx(false), 12).Count == 0, "search: a prefix does nothing without logs");

            r = SearchModel.Rank("appenf", false, SCtx(true), 12);
            Check(Has(r, SearchKind.Component, "AppEnforce"), "search: a component typed without a prefix is offered");
            r = SearchModel.Rank("downl", false, SCtx(true), 12);
            CommandEntry hl = r.Find(delegate (CommandEntry e) { return e.Kind == SearchKind.Highlight; });
            Check(hl != null && hl.Number == 1 && hl.Title.Contains("Downloads"), "search: a highlight rule is offered by its name");
            Check(SearchModel.MatchComponents(SCtx(true).Components, "a", 5).Count == 0, "search: one letter is not a component");
        }

        static void SearchSettings()
        {
            SearchContext c = SCtx(true);
            List<CommandEntry> r = SearchModel.Rank("related logs", false, c, 12);
            CommandEntry rel = r.Find(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings && e.Title == "Look for related logs"; });
            Check(rel != null, "search: Look for related logs is found by its words");
            r = SearchModel.Rank("diagnosis", false, c, 12);
            Check(r.Exists(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings && e.Title == "Show problems and the diagnosis"; }), "search: Show problems and the diagnosis is found");
            r = SearchModel.Rank("timeline", false, c, 12);
            Check(r.Exists(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings && e.Title == "Show the error timeline"; }), "search: the timeline setting is found");
            r = SearchModel.Rank("sidebar", false, c, 12);
            Check(!r.Exists(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings; }), "search: there is no sidebar setting any more");
            SettingDef opened = null;
            c.OpenSetting = delegate (SettingDef d) { opened = d; };
            r = SearchModel.Rank("related logs", false, c, 12);
            CommandEntry run = r.Find(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings; });
            Action act = run != null ? run.Tag as Action : null;
            if (act != null) act();
            Check(opened != null && opened.Id == "relatedlogs", "search: a setting line opens that setting");
            Check(SearchModel.Rank("comp:x related", false, c, 12).Count == 0 || !SearchModel.Rank("comp:x related", false, c, 12).Exists(delegate (CommandEntry e) { return e.Group == CommandGroups.Settings; }), "search: a prefixed text is not also a settings search");
        }

        static void SearchCommandsAndMenus()
        {
            string commands = Src("Ui.Commands.cs");
            string[] titles =
            {
                "Reload", "Pause Live", "Turn Live on", "Watch window", "Save session", "Copy for ticket", "Copy bookmarked rows for ticket", "Preview the text for a ticket",
                "Export rows as CSV", "Export rows as HTML report", "Copy the diagnosis", "problems and the diagnosis", "Explain this line", "Show the lines of this problem",
                "Show the errors", "Show all lines", "Go to line", "Next match", "Previous match", "Next error", "Previous error", "Next highlight", "Previous highlight",
                "Bookmark the selected rows", "Next bookmark", "Previous bookmark", "Add a note", "Save the current view", "Manage views", "Stop reading", "Leave compare", "Back", "Forward", "Start page",
                "Clear filters", "Show all times again", "Show only errors", "Show only warnings", "Hide information rows", "Show only bookmarked rows", "Only highlighted rows",
                "Open files", "Merge in", "Open session", "Browse this PC", "Follow an item", "Compare two logs", "Collect logs for a case", "Error lookup", "Look around with demo logs",
                "Open view: ", "Theme: ", "Settings", "What's new", "Keyboard shortcuts", "Command line", "About LogVice", "LogVice on GitHub", "Report a problem", "Suggest a feature"
            };
            List<string> missing = new List<string>();
            foreach (string t in titles) if (!commands.Contains("\"" + t) && !commands.Contains(t + "\"")) missing.Add(t);
            Check(missing.Count == 0, "commands: every command of the design is in the list" + (missing.Count > 0 ? " (missing " + string.Join(", ", missing.ToArray()) + ")" : ""));
            string[] gone = { "Use the classic layout", "Use the new layout", "Fold the sidebar", "ShowPlace", "newLayout", "ShellPlaces", "Show findings beside the list" };
            bool noOld = true;
            foreach (string g in gone) if (commands.Contains(g)) noOld = false;
            Check(noOld, "commands: no layout switch, no sidebar fold, no places");
            Check(commands.Contains("\"Ctrl+Shift+W\"") && commands.Contains("\"Ctrl+B\"") && commands.Contains("\"Ctrl+I\"") && commands.Contains("\"Ctrl+L\"") && commands.Contains("\"Ctrl+,\"") && commands.Contains("\"F5\""), "commands: the keys are shown beside them");

            string menus = Src("Ui.Menus.cs");
            string[] items =
            {
                "Open\\u2026", "Merge in\\u2026", "Open session\\u2026", "\"Recent\"", "Look around", "\"Views\"", "Browse this PC\\u2026", "\"Tools\"", "Follow an item\\u2026", "Compare two logs\\u2026",
                "Collect logs for a case\\u2026", "Error lookup", "Watch window", "Save and export", "\"Go\"", "\"Reload\"", "\"Theme\"", "Settings\\u2026", "\"Help\"", "\"Back\"", "\"Forward\"", "\"Start page\"",
                "Open folder", "Copy path", "Close this log", "Save session\\u2026", "Copy the paths", "\"Browse \" + pc"
            };
            List<string> lost = new List<string>();
            foreach (string i in items) if (!menus.Contains(i)) lost.Add(i);
            Check(lost.Count == 0, "menu: the tree has every item of the design" + (lost.Count > 0 ? " (missing " + string.Join(", ", lost.ToArray()) + ")" : ""));
            Check(menus.Contains("partial void ShowMainMenu(") && menus.Contains("partial void ShowFilesMenu(") && menus.Contains("FillSave(save.DropDown)") && menus.Contains("FillViews(views.DropDown)"), "menu: the seams are filled, with the Save and Views items of before");
            Check(!menus.Contains("Try the new layout") && !menus.Contains("Use the classic layout") && !menus.Contains("Command palette"), "menu: Help has no layout switch and no command palette");
            string save = Src("Ui.Session.cs");
            int six = Count(save.Substring(save.IndexOf("void FillSave(", StringComparison.Ordinal), Math.Min(1200, save.Length - save.IndexOf("void FillSave(", StringComparison.Ordinal))), "Menus.Add(m,");
            Check(six == 6, "menu: Save and export has six items");
        }

        static void SearchStartPage()
        {
            Check(StartLayout.CardColumns(1400, 100) == 3 && StartLayout.CardColumns(1000, 100) == 3 && StartLayout.CardColumns(760, 100) == 3 && StartLayout.CardColumns(759, 100) == 1, "start: three cards in a row from 760 pixels, one per row below");
            Check(StartLayout.CardColumns(1100, 150) == 1 && StartLayout.CardColumns(1140, 150) == 3, "start: the limits follow the scale");
            Check(StartLayout.ShowWhere(820, 100) && !StartLayout.ShowWhere(819, 100) && !StartLayout.ShowWhere(1000, 150), "start: below 820 pixels the recent rows show the name only");
            Check(StartLayout.ColumnWidth(1400, 100) == 900 && StartLayout.ColumnWidth(1000, 100) == 900 && StartLayout.ColumnWidth(700, 100) == 636, "start: the column is at most 900 pixels and leaves a margin");
            string start = Src("Ui.Start.cs");
            string[] kept = { "OpenRequested", "BrowseRequested", "DemoRequested", "OpenRecent", "PinToggled", "RecentRemoved", "ResumeRequested", "SetVersion", "SetRecent", "UsagePrompt" };
            bool all = true;
            foreach (string k in kept) if (!start.Contains(k)) all = false;
            Check(all, "start: the events and calls the window uses are kept");
            string[] dropped = { "FollowRequested", "CollectRequested", "CompareRequested", "ViewChosen", "OpenLocation", "TryNewLayout", "SetLocations", "InitViews" };
            bool none = true;
            foreach (string d in dropped) if (start.Contains(d)) none = false;
            Check(none, "start: Follow, Collect, Compare, views, folders and the try button are gone from it");
            Check(start.Contains("Open logs") && start.Contains("Browse this PC") && start.Contains("Look around") && start.Contains("Ctrl+O") && start.Contains("Ctrl+B"), "start: three big actions with their keys");
            Check(start.Contains("Merge in") && start.Contains("Compare with") && start.Contains("Copy the paths") && start.Contains("Remove from the list") && start.Contains("Pin to the top"), "start: the recent row menu");
            Check(Count(Src("Ui.Welcome.cs"), "class StartPage") == 0, "start: the old page is gone from Ui.Welcome.cs");
        }

        static void SearchSettingsCatalog()
        {
            bool app = false;
            foreach (SettingPage p in SettingsCatalog.Pages) if (p.Id == "appearance" || p.Title == "Appearance") app = true;
            Check(!app && SettingsCatalog.Find("layout") == null && SettingsCatalog.Find("sidebar") == null, "settings: no Appearance page, no layout or sidebar setting");
            Check(SettingsCatalog.Remembered("appearance") == SettingsCatalog.List && SettingsCatalog.Page("appearance") == SettingsCatalog.Page("list"), "settings: an old Appearance page opens the log list");
            SettingDef story = SettingsCatalog.Find("story");
            Check(story != null && story.Title == "Show problems and the diagnosis" && story.Keys[0] == "StoryOn" && story.Defaults[0] == "1", "settings: Show problems and the diagnosis is StoryOn, on by default");
            SettingDef tl = SettingsCatalog.Find("timeline");
            Check(tl != null && tl.Keys[0] == "ShowTimeline" && tl.Defaults[0] == "0", "settings: the timeline is off by default");
            SettingDef rel = SettingsCatalog.Find("relatedlogs");
            Check(rel != null && rel.Page == SettingsCatalog.Reading && rel.Keys[0] == "RelatedLogs" && rel.Defaults[0] == "1" && rel.More.Contains("DisableRelatedLogs"), "settings: Look for related logs is RelatedLogs, on by default, and names its policy");
            MemorySettingStore store = new MemorySettingStore();
            Check(!rel.Changed(store) && !tl.Changed(store), "settings: nothing saved is the default");
            store.Set("ShowTimeline", "1");
            Check(tl.Changed(store), "settings: timeline on is a change from the default");
            string src = Src("Ui.Settings.cs");
            Check(!src.Contains("BuildAppearance") && !src.Contains("SidebarFolded") && !src.Contains("SidebarChanged") && !src.Contains("LayoutChanged"), "settings: the dialog has no layout or sidebar code");
            Check(src.Contains("DisableRelatedValue") && src.Contains("ReadingPolicy.Layout("), "settings: the dialog shows the two policies as fixed");
            bool unique = true;
            List<string> ids = new List<string>();
            foreach (SettingDef d in SettingsCatalog.All) { if (ids.Contains(d.Id)) unique = false; ids.Add(d.Id); if (SettingsCatalog.Page(d.Page) == null) unique = false; }
            Check(unique, "settings: every setting has its own id and a page");
        }

        static void SearchPolicies()
        {
            FakeReg reg = new FakeReg();
            string key = UpdateGate.PolicyKey + "|";
            Check(ReadingPolicy.Layout(reg) == null && ReadingPolicy.Layout(null) == null, "policy: no Layout value leaves it to the user");
            string[] values = { "Classic", "classic", "Lines", " LINES ", "New", "new", "Answer", "answer", "", "x" };
            string[] want = { "lines", "lines", "lines", "lines", "diagnosis", "diagnosis", "diagnosis", "diagnosis", null, null };
            bool ok = true;
            for (int i = 0; i < values.Length; i++)
            {
                reg.Values[key + "Layout"] = values[i];
                if (ReadingPolicy.Layout(reg) != want[i]) ok = false;
            }
            Check(ok, "policy: Classic and Lines show the lines only, New and Answer the diagnosis");
            Check(!ReadingPolicy.RelatedLogsDisabled(reg), "policy: related logs are allowed without the value");
            reg.Values[key + "DisableRelatedLogs"] = "1";
            Check(ReadingPolicy.RelatedLogsDisabled(reg), "policy: DisableRelatedLogs = 1 turns the search off");
            MemorySettingStore on = new MemorySettingStore();
            Check(!ReadingPolicy.RelatedLogsAllowed(reg, on), "policy: it wins over the setting");
            reg.Values[key + "DisableRelatedLogs"] = "0";
            Check(ReadingPolicy.RelatedLogsAllowed(reg, on) && ReadingPolicy.RelatedLogsAllowed(reg, null), "policy: zero changes nothing, and the setting is on by default");
            on.Set("RelatedLogs", "0");
            Check(!ReadingPolicy.RelatedLogsAllowed(reg, on), "policy: the user can turn the search off");
            Check(ReadingPolicy.LayoutValue == "Layout" && ReadingPolicy.DisableRelatedValue == "DisableRelatedLogs", "policy: the value names");

            string admx = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "LogVice.admx"));
            string adml = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "en-US", "LogVice.adml"));
            Check(admx.Contains("revision=\"1.2\"") && adml.Contains("revision=\"1.2\""), "policy files: the revision is 1.2 in both");
            bool ids = true;
            string missing = "";
            foreach (Match m in Regex.Matches(admx, @"\$\(string\.(\w+)\)"))
                if (!adml.Contains("<string id=\"" + m.Groups[1].Value + "\">")) { ids = false; missing += m.Groups[1].Value + " "; }
            foreach (Match m in Regex.Matches(admx, @"\$\(presentation\.(\w+)\)"))
                if (!adml.Contains("<presentation id=\"" + m.Groups[1].Value + "\">")) { ids = false; missing += m.Groups[1].Value + " "; }
            Check(ids, "policy files: every id of the ADMX file is in the ADML file " + missing);
            Check(admx.Contains("<policy name=\"DisableRelatedLogs\"") && admx.Contains("valueName=\"DisableRelatedLogs\"") && admx.Contains("SUPPORTED_LogVice_4_0") && adml.Contains("id=\"SUPPORTED_LogVice_4_0\"") && adml.Contains("id=\"DisableRelatedLogs_Help\""), "policy files: DisableRelatedLogs is there");
            Check(admx.Contains("<policy name=\"Layout\"") && admx.Contains("valueName=\"Layout\"") && admx.Contains("<string>Classic</string>") && admx.Contains("<string>New</string>"), "policy files: the Layout values are still Classic and New");
            Check(adml.Contains("Lines only (as the classic layout)") && adml.Contains("Problems and diagnosis (as the new layout)") && adml.Contains("existing policies keep their effect"), "policy files: Layout says what the two values show in 4.0");
            Check(admx.Contains("name=\"DisableUpdateCheck\"") && admx.Contains("name=\"DisableUsageData\"") && admx.Contains("name=\"DisableGraphSignIn\"") && admx.Contains("name=\"GraphClientId\""), "policy files: the earlier policies are still there");
        }

        static void SearchCountersAndKeys()
        {
            // The files of the 3.x shell count the old names. They go when the new window is merged.
            string[] legacy = { "Ui.Shell.cs", "Ui.ShellHost.cs", "Ui.ShellContract.cs", "Ui.Header.cs", "Ui.V3Home.cs", "Ui.V3Findings.cs", "Ui.V3Recent.cs", "Ui.V3Settings.cs", "Ui.V3Views.cs" };
            List<string> unknown = new List<string>();
            foreach (string f in Directory.GetFiles(Path.Combine(RepoRoot(), "src"), "*.cs"))
            {
                if (Array.IndexOf(legacy, Path.GetFileName(f)) >= 0) continue;
                foreach (Match m in Regex.Matches(File.ReadAllText(f), @"Telemetry\.Count\(""(\w+)""\)"))
                    if (Array.IndexOf(UsageNames.Counters, m.Groups[1].Value) < 0) unknown.Add(m.Groups[1].Value);
            }
            Check(unknown.Count == 0, "counters: every counted name is in the fixed list " + string.Join(" ", unknown.ToArray()));
            string[] added = { "related_found", "problem_select", "search_open", "search_run", "menu_open" };
            string[] removed = { "layout_new", "layout_classic", "palette_open", "palette_run", "sidebar_fold", "page_home", "page_findings", "page_views", "page_recent" };
            bool a = true, r = true;
            foreach (string n in added) if (Array.IndexOf(UsageNames.Counters, n) < 0) a = false;
            foreach (string n in removed) if (Array.IndexOf(UsageNames.Counters, n) >= 0) r = false;
            Check(a && r, "counters: the new names are listed and the layout, palette, sidebar and page names are gone");
            string search = Src("Ui.Search.cs"), menus = Src("Ui.Menus.cs");
            Check(search.Contains("Telemetry.Count(\"search_open\")") && search.Contains("Telemetry.Count(\"search_run\")") && menus.Contains("Telemetry.Count(\"menu_open\")"), "counters: search and menu are counted");
            bool dup = false;
            List<string> seen = new List<string>();
            foreach (string c in UsageNames.Counters) { if (seen.Contains(c)) dup = true; seen.Add(c); }
            Check(!dup, "counters: no name is listed twice");

            string[] keys =
            {
                "Alt+Home", "Ctrl+O", "Ctrl+Shift+O", "Alt+Left / Alt+Right", "Ctrl+S", "Ctrl+Shift+C", "Ctrl+B", "Ctrl+I", "Ctrl+1 to Ctrl+9", "F5", "Ctrl+L", "Ctrl+F", "F3 / Shift+F3", "F8 / Shift+F8",
                "F7 / Shift+F7", "F6 / Shift+F6", "Alt+1 / Alt+2 / Alt+3", "Ctrl+E", "Ctrl+G", "Ctrl+F2", "F2 / Shift+F2", "Ctrl+Shift+M", "Ctrl+Shift+W", "Ctrl+C", "Ctrl+A", "Ctrl+,", "Ctrl+K or Ctrl+P", "F1", "Esc"
            };
            List<string> rows = new List<string>();
            foreach (string[] row in HelpTexts.Shortcuts) rows.Add(row[0]);
            List<string> absent = new List<string>();
            foreach (string k in keys) if (!rows.Contains(k)) absent.Add(k);
            Check(absent.Count == 0, "keys: the shortcuts table has every key of the design " + string.Join(", ", absent.ToArray()));
            bool old = false;
            foreach (string[] row in HelpTexts.Shortcuts) if (row[0].StartsWith("Alt+1 to", StringComparison.Ordinal) || row[1].Contains("sidebar") || row[1].Contains("Findings panel") || row[1].Contains("command palette")) old = true;
            Check(!old, "keys: the table has no sidebar, places, findings panel or command palette");
            bool layout = false, fold = false, page = false;
            foreach (string[] row in HelpTexts.CommandLine)
            {
                if (row[0] == "--layout classic|new" && row[1].Contains("lines only")) layout = true;
                if (row[0] == "--fold" && row[1].Contains("ignored")) fold = true;
                if (row[0].StartsWith("--page", StringComparison.Ordinal) && row[1].Contains(ShotPages.Text)) page = true;
            }
            Check(layout && fold && page, "keys: the command line table has --layout, --fold and the --page list");
            bool pagesOk = true;
            foreach (string p in ShotPages.Diagnosis) if (!ShotPages.Known(p)) pagesOk = false;
            foreach (string p in ShotPages.Others) if (!ShotPages.Known(p)) pagesOk = false;
            string[] needed = { "start", "start-recent", "main", "main-folded", "main-healthy", "main-narrow", "problem-download", "problem-detect", "problem-ts", "problem-wu", "problem-unknown", "line-explained", "search", "search-filter", "menu", "files", "lines-only", "timeline", "compare", "browse" };
            foreach (string p in needed) if (!ShotPages.Known(p)) pagesOk = false;
            Check(pagesOk && ShotPages.Known("settings-reading") && !ShotPages.Known("findings") && !ShotPages.Known("story"), "keys: --page knows every page of the shot list and none of the removed ones");
            string shot = Src("Ui.Shot.cs");
            Check(shot.Contains("ShotDiagnosis(page)") && shot.Contains("ShotSearch()") && shot.Contains("ShotMenu()") && shot.Contains("ShotFiles()"), "keys: the main and problem pages go to ShotDiagnosis, the others are drawn here");
        }

        static void SearchSourceRules()
        {
            string[] files = { "SearchModel.cs", "Ui.Search.cs", "Ui.Start.cs", "Ui.Commands.cs", "Ui.Menus.cs", "Ui.Welcome.cs", "Ui.Settings.cs", "SettingsCatalog.cs", "CommandSearch.cs", "Ui.Shot.cs", "Ui.About.cs" };
            bool csharp5 = true, words = true;
            string bad = "";
            foreach (string f in files)
            {
                string t = Src(f);
                if (Regex.IsMatch(t, "[\\s(=,+]\\$\"") || t.Contains("nameof(") || Regex.IsMatch(t, @"[\w\)\]]\?\.[A-Za-z_]")) { csharp5 = false; bad += f + " "; }
                if (Regex.IsMatch(t, @"\b(A" + "I|M" + "IT|Cla" + "ude|Anthro" + "pic|L" + "LM)\b")) { words = false; bad += f + "(words) "; }
            }
            Check(csharp5, "source: C# 5 only in the files of the search, menu, start page and settings " + bad);
            Check(words, "source: nothing about the banned words in them " + bad);
            string[] docs = { "README.md", "CHANGELOG.md", "ROADMAP.md", Path.Combine("docs", "GUIDE.md"), Path.Combine("policy", "LogVice.admx"), Path.Combine("policy", "en-US", "LogVice.adml") };
            bool clean = true;
            string dirty = "";
            foreach (string d in docs)
            {
                string t = File.ReadAllText(Path.Combine(RepoRoot(), d));
                if (Regex.IsMatch(t, @"\b(A" + "I|M" + "IT|Cla" + "ude|Anthro" + "pic|L" + "LM)\b")) { clean = false; dirty += d + " "; }
            }
            Check(clean, "source: the documents say nothing about the banned words " + dirty);
            Check(!File.Exists(Path.Combine(RepoRoot(), "src", "Ui.CommandPalette.cs")), "source: the command palette file is gone");
        }

        static void SearchTestsAll()
        {
            SearchRanking();
            SearchCodesAndPrefixes();
            SearchSettings();
            SearchCommandsAndMenus();
            SearchStartPage();
            SearchSettingsCatalog();
            SearchPolicies();
            SearchCountersAndKeys();
            SearchSourceRules();
        }
    }
}
