namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Saved views: the built-in views, resolving their logs, storing, exporting and importing.
    static partial class Program
    {
        static string ViewTouch(string dir, string name, int minutesAgo)
        {
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, name);
            File.WriteAllText(p, "x");
            File.SetLastWriteTimeUtc(p, DateTime.UtcNow.AddMinutes(-minutesAgo));
            return p;
        }

        static ViewEnv ViewTree(string root)
        {
            ViewEnv e = ViewEnv.Local();
            e.Var = delegate (string n)
            {
                if (n == "WINDIR") return Path.Combine(root, "Windows");
                if (n == "ProgramData") return Path.Combine(root, "ProgramData");
                if (n == "SystemDrive") return root;
                return null;
            };
            e.Channel = delegate (string p) { return p.EndsWith("Diagnostics-Provider/Admin", StringComparison.Ordinal); };
            return e;
        }

        static SavedView BuiltIn(string name)
        {
            foreach (SavedView v in BuiltInViews.All()) if (v.Name == name) return v;
            return null;
        }

        static void ViewsBuiltIn()
        {
            List<SavedView> all = BuiltInViews.All();
            Check(all.Count == 5 && all[0].Name == "App install failures" && all[1].Name == "Task sequence errors" && all[2].Name == "Windows Update problems" && all[3].Name == "Intune policy and scripts" && all[4].Name == "Client health", "five built-in views in a fixed order");
            bool ro = true;
            foreach (SavedView v in all) if (!v.BuiltIn || v.Logs.Count == 0 || v.About.Length == 0) ro = false;
            Check(ro, "the built-in views are marked read-only and say what they are for");
            Check(all[0].Filter.Severities == 6 && all[1].Filter.Severities == 4 && all[2].Filter.Severities == 6 && all[3].Filter.Severities == 7 && all[4].Filter.Severities == 4, "errors and warnings, errors only, or everything, as the plan says");

            string root = Path.Combine(Tmp(), "views-tree");
            string ccm = Path.Combine(root, "Windows", "CCM", "Logs");
            string ime = Path.Combine(root, "ProgramData", "Microsoft", "IntuneManagementExtension", "Logs");
            string enf = ViewTouch(ccm, "AppEnforce.log", 5);
            string enfOld = ViewTouch(ccm, "AppEnforce-20261104-101500.log", 600);
            ViewTouch(ccm, "AppEnforce.txt", 1);
            string disc = ViewTouch(ccm, "AppDiscovery.log", 5);
            string cts = ViewTouch(ccm, "ContentTransferManager.log", 5);
            string imeLog = ViewTouch(ime, "IntuneManagementExtension.log", 5);
            string work = ViewTouch(ime, "AppWorkload.log", 5);
            ViewTouch(ime, "AgentExecutor.log", 5);
            ViewTouch(ime, "HealthScripts.log", 5);
            string ts1 = ViewTouch(ccm, "smsts.log", 5);
            string ts2 = ViewTouch(Path.Combine(root, "_SMSTaskSequence", "Logs"), "smsts-20261105-090000.log", 5);
            string cbs = ViewTouch(Path.Combine(root, "Windows", "Logs", "CBS"), "CBS.log", 5);
            ViewEnv env = ViewTree(root);

            ViewPlan app = ViewPaths.Resolve(BuiltIn("App install failures"), env);
            Check(app.Paths.Contains(enf) && app.Paths.Contains(enfOld) && app.Paths.Contains(disc) && app.Paths.Contains(cts) && app.Paths.Contains(imeLog) && app.Paths.Contains(work), "App install failures finds the client and IME logs, with the rolled copy");
            Check(app.Paths.Count == 6 && !app.Paths.Contains(Path.Combine(ccm, "AppEnforce.txt")), "a wildcard keeps to the extension (" + app.Paths.Count + " files)");
            Check(app.Paths.IndexOf(enf) < app.Paths.IndexOf(enfOld), "the newest file of a wildcard comes first");
            Check(app.Skipped.Count == 2 && app.Skipped.Contains("CAS*.log") && app.Skipped.Contains("AppIntentEval*.log"), "logs that are not there are named, not opened (" + string.Join(",", app.Skipped.ToArray()) + ")");
            string note = app.Note();
            Check(note != null && note.Contains("CAS*.log") && note.Contains("this PC") && note.StartsWith("Not found"), "the note names the logs that were left out");

            ViewPlan tsPlan = ViewPaths.Resolve(BuiltIn("Task sequence errors"), env);
            Check(tsPlan.Paths.Count == 2 && tsPlan.Paths.Contains(ts1) && tsPlan.Paths.Contains(ts2), "Task sequence errors finds smsts logs in more than one place");

            ViewPlan wu = ViewPaths.Resolve(BuiltIn("Windows Update problems"), env);
            Check(wu.Paths.Count == 1 && wu.Paths[0] == cbs && wu.Skipped.Count == 4, "Windows Update problems opens what is there and skips the rest");

            ViewPlan intune = ViewPaths.Resolve(BuiltIn("Intune policy and scripts"), env);
            Check(intune.Paths.Count == 5 && intune.Paths.Contains("evt:Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin"), "Intune policy and scripts adds the MDM event channel");

            ViewPlan health = ViewPaths.Resolve(BuiltIn("Client health"), env);
            Check(health.Paths.Count == 0 && health.Skipped.Count == 4, "a view whose logs are all missing opens nothing");

            SavedView twice = new SavedView();
            twice.Logs.Add(Path.Combine(ccm, "AppEnforce*.log"));
            twice.Logs.Add(enf);
            twice.Logs.Add("%NOPE%" + Path.DirectorySeparatorChar + "x.log");
            ViewPlan dup = ViewPaths.Resolve(twice, env);
            Check(dup.Paths.Count == 2 && dup.Skipped.Count == 1, "the same file twice is opened once, and an unknown variable skips the entry");

            SavedView many = new SavedView();
            string crowd = Path.Combine(root, "crowd");
            for (int i = 0; i < 30; i++) ViewTouch(crowd, "c" + i.ToString("00") + ".log", i);
            many.Logs.Add(Path.Combine(crowd, "c*.log"));
            Check(ViewPaths.Resolve(many, env).Paths.Count == ViewPaths.MaxPerEntry, "one wildcard opens at most " + ViewPaths.MaxPerEntry + " files");

            ViewEnv demo = ViewEnv.Demo(ccm);
            ViewPlan dp = ViewPaths.Resolve(BuiltIn("App install failures"), demo);
            Check(dp.Paths.Contains(enf) && dp.Paths.Contains(disc) && !dp.Paths.Contains(imeLog), "in the demo the files are found by their names in the demo folder");

            Check(ViewPaths.Expand("%WINDIR%\\a", delegate (string n) { return "C:\\Windows\\"; }) == "C:\\Windows\\a" && ViewPaths.Expand("%X%", delegate (string n) { return null; }) == null, "variables are replaced, a missing one gives null");
            Check(ViewPaths.Compact("C:\\Windows\\CCM\\Logs\\x.log", delegate (string n) { return n == "WINDIR" ? "C:\\Windows" : null; }) == "%WINDIR%\\CCM\\Logs\\x.log" && ViewPaths.Compact("D:\\x.log", delegate (string n) { return "C:\\Windows"; }) == "D:\\x.log", "a saved path starts with %WINDIR% when it can");
        }

        static void ViewsRemote()
        {
            ViewEnv e = ViewEnv.Remote("CONTOSO-LT0417");
            List<string> dirs = new List<string>();
            e.Files = delegate (string dir, string pattern)
            {
                dirs.Add(dir + "|" + pattern);
                return dir.EndsWith("CCM\\Logs", StringComparison.Ordinal) && pattern == "AppEnforce*.log" ? new string[] { dir + "\\AppEnforce.log" } : new string[0];
            };
            e.Channel = delegate (string p) { return true; };
            ViewPlan p1 = ViewPaths.Resolve(BuiltIn("App install failures"), e);
            Check(p1.Paths.Count == 1 && p1.Paths[0] == "\\\\CONTOSO-LT0417\\C$\\Windows\\CCM\\Logs\\AppEnforce.log", "on a remote computer %WINDIR% is the admin share of drive C (" + (p1.Paths.Count > 0 ? p1.Paths[0] : "none") + ")");
            Check(dirs.Contains("\\\\CONTOSO-LT0417\\C$\\ProgramData\\Microsoft\\IntuneManagementExtension\\Logs|AppWorkload*.log"), "ProgramData and the IME folder are read from the same share");
            Check(p1.Note() != null && p1.Note().Contains("CONTOSO-LT0417"), "the note names the remote computer");
            ViewPlan p4 = ViewPaths.Resolve(BuiltIn("Intune policy and scripts"), e);
            Check(p4.Paths.Contains("evt:\\\\CONTOSO-LT0417\\Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin"), "an event channel of a view is read from the remote computer");
            Check(ViewEnv.Remote("x").Var("SystemDrive") == "C:" && ViewEnv.Remote("x").Var("Nope") == null, "the remote variables are the usual places");
        }

        static void ViewsStoreAndFiles()
        {
            MemorySettingStore mem = new MemorySettingStore();
            ViewStore s = new ViewStore(mem);
            Check(s.User.Count == 0 && s.All().Count == 5 && mem.Get(ViewStore.Key) == null, "a new store has the five built-in views and keeps nothing");

            SavedView v = new SavedView();
            v.Name = "  Failed installs, last 4 hours  ";
            v.Logs.Add("%WINDIR%\\CCM\\Logs\\AppEnforce*.log");
            v.Logs.Add("evt:Application");
            v.Filter.Text = "exit code \"1603\" \u00E9";
            v.Filter.Regex = true;
            v.Filter.Exclude = true;
            v.Filter.Severities = 6;
            v.Filter.Component = "AppEnforce";
            v.Filter.Thread = "4128";
            v.Filter.Highlight = "Exit code";
            v.LastMinutes = 240;
            v.Live = false;
            SavedView saved = s.Save(v, null);
            Check(saved.Name == "Failed installs, last 4 hours" && s.User.Count == 1 && !saved.BuiltIn && mem.Get(ViewStore.Key) != null, "a saved view is trimmed and written to the Views setting");

            ViewStore again = new ViewStore(mem);
            SavedView r = again.User.Count == 1 ? again.User[0] : null;
            bool same = r != null && r.Name == saved.Name && r.Logs.Count == 2 && r.Logs[0] == v.Logs[0] && r.Logs[1] == "evt:Application" && r.Filter.Text == v.Filter.Text && r.Filter.Regex && r.Filter.Exclude
                && r.Filter.Severities == 6 && r.Filter.Component == "AppEnforce" && r.Filter.Thread == "4128" && r.Filter.Highlight == "Exit code" && r.LastMinutes == 240 && !r.Live;
            Check(same, "a view comes back from the setting with every part");
            Check(mem.Get(ViewStore.Key).Contains("\"logviceviews\": 1"), "the stored text says which version of the format it is");

            string file = ViewStore.Export(saved);
            ViewStore other = new ViewStore(new MemorySettingStore());
            int n = other.Import(file);
            Check(n == 1 && other.User[0].Name == saved.Name && other.User[0].Filter.Text == v.Filter.Text && other.User[0].LastMinutes == 240, "an exported view is imported in another store");
            Check(other.Import(file) == 1 && other.User.Count == 2 && other.User[1].Name == saved.Name + " (2)", "an imported view with a name that is taken gets (2)");

            SavedView copy = s.Copy(BuiltIn("Client health"));
            Check(copy.Name == "Client health (copy)" && !copy.BuiltIn && copy.Logs.Count == 4 && copy.Filter.Severities == 4 && s.User.Count == 2, "a built-in view can be copied, and the copy can be changed");
            SavedView renamed = copy.Clone();
            renamed.Name = "Client health, errors";
            s.Save(renamed, copy);
            Check(s.User.Count == 2 && s.User[1].Name == "Client health, errors" && s.Find("client health, errors") != null && s.Find("Client health (copy)") == null, "saving over a view renames it and keeps its place");
            Check(s.NameTaken("app install failures", null), "built-in names are taken");
            Check(s.UniqueName("App install failures", null) == "App install failures (2)", "a new view cannot take the name of a built-in view");

            Check(s.Move(s.User[1], -1) && s.User[0].Name == "Client health, errors" && !s.Move(s.User[0], -1), "a view moves up, and not past the top");
            Check(new ViewStore(mem).User[0].Name == "Client health, errors", "the new order is stored");
            s.Remove(s.User[0]);
            s.Remove(s.User[0]);
            Check(s.User.Count == 0 && mem.Get(ViewStore.Key) == null, "removing every view clears the setting");

            string why = "";
            try { ViewJson.Parse("not json"); } catch (FormatException ex) { why = ex.Message; }
            Check(why.Contains("not a LogVice view file"), "text that is not a view file is refused with a sentence");
            why = "";
            try { ViewJson.Parse("{\"logviceviews\": 9, \"views\": []}"); } catch (FormatException ex) { why = ex.Message; }
            Check(why.Contains("newer LogVice"), "a file of a newer version is refused with a sentence");
            List<SavedView> odd = ViewJson.Parse("{\"logviceviews\": 1, \"views\": [{\"name\": \"\"}, {\"name\": \"Only a name\"}, 5, {\"name\": \"x\", \"filter\": {\"severities\": [\"error\"]}, \"lastMinutes\": -4}]}");
            Check(odd.Count == 2 && odd[0].Name == "Only a name" && odd[0].Live && odd[0].Filter.Severities == 7 && odd[1].Filter.Severities == 4 && odd[1].LastMinutes == 0, "a view without a name is dropped and missing parts get their defaults");
            MemorySettingStore bad = new MemorySettingStore();
            bad.Set(ViewStore.Key, "{broken");
            Check(new ViewStore(bad).User.Count == 0, "a damaged setting gives no views and no crash");
            Check(ViewsForm.FileSafe("A/B: c?") == "A-B- c-" && ViewsForm.FileSafe("  ") == "view", "a view name makes a safe file name");
            Check(ViewJson.LimitText(90) == "90 minutes" && ViewJson.LimitText(240) == "4 hours" && ViewJson.LimitText(1440) == "1 day" && ViewJson.LimitText(2880) == "2 days", "a time limit is said in the unit that fits");
        }

        static void ViewsFilterAndTime()
        {
            SavedView v = BuiltIn("App install failures").Clone();
            v.Filter.Text = "abc";
            SessionFilter c = SavedView.CloneFilter(v.Filter);
            c.Text = "changed";
            Check(v.Filter.Text == "abc" && c.Severities == 6 && Ticket.Describe(v.Filter).Contains("errors and warnings"), "the filter of a view is a copy that reads like a session filter");

            Store st = FindingStore("AppEnforce.log", "AppEnforce", 600, delegate (int i) { return "row " + i; });
            long newest = ViewTime.Newest(st);
            Check(newest == new DateTime(2026, 12, 5, 10, 0, 0).Ticks + 599 * TimeSpan.TicksPerSecond, "the newest row sets the end of a time limit");
            long from = ViewTime.From(newest, 4);
            int inside = 0;
            for (int i = 0; i < st.Count; i++) if (st.Time[i] >= from) inside++;
            Check(inside == 241, "a limit of 4 minutes keeps the rows of the last 4 minutes (" + inside + ")");
            Check(ViewTime.From(newest, 0) == Store.NoTime && ViewTime.From(Store.NoTime, 5) == Store.NoTime, "no limit, or no times, gives no start");
            Check(ViewTime.Minutes(newest, from) == 4 && ViewTime.Minutes(newest, newest - 1) == 1 && ViewTime.Minutes(newest, long.MinValue) == 0, "a From limit becomes minutes again for Save the current view");
        }

        static void ViewsCommandLine()
        {
            StartOptions o = StartOptions.Parse(new string[] { "--view", "Client health", "a.log" });
            Check(o.View == "Client health" && o.Ignored.Count == 0, "--view takes the name of a view");
            Check(StartOptions.Parse(new string[] { "--view=App install failures" }).View == "App install failures", "--view=name works too");
            StartOptions none = StartOptions.Parse(new string[] { "--view" });
            Check(none.View == null && none.Ignored.Count == 1 && none.Ignored[0].Contains("--view"), "--view without a name is ignored and said");
            Check(StartOptions.Parse(new string[0]).View == null, "without --view no view is opened");
            ViewStore s = new ViewStore(new MemorySettingStore());
            Check(s.Find("client HEALTH") != null && s.Find("Client health").BuiltIn && s.Find("nope") == null && s.Find(null) == null, "a view is found by its name, not case sensitive");
            bool listed = false;
            foreach (string[] row in HelpTexts.CommandLine) if (row[0].StartsWith("--view")) listed = true;
            bool keys = false, f6 = false;
            foreach (string[] row in HelpTexts.Shortcuts) { if (row[0].StartsWith("Ctrl+1")) keys = true; if (row[0].StartsWith("F6")) f6 = true; }
            Check(listed && keys && f6, "--view, Ctrl+1 to Ctrl+9 and F6 are in the help tables");
            Check(HeaderFold.Order[4] == HeaderFold.Views && Array.IndexOf(HeaderFold.FoldOrder, HeaderFold.Views) > Array.IndexOf(HeaderFold.FoldOrder, HeaderFold.Live), "the Views button follows Open and folds after Live");
        }

        static void ViewsAll()
        {
            ViewsBuiltIn();
            ViewsRemote();
            ViewsStoreAndFiles();
            ViewsFilterAndTime();
            ViewsCommandLine();
        }
    }
}
