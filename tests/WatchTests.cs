namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // The Watch window and its alerts.
    static partial class Program
    {
        static void WatchFindingAlerts()
        {
            FindingRule prob = null, warn = null;
            foreach (FindingRule r in FindingRules.All)
            {
                if (prob == null && r.Severity == FindingSeverity.Problem) prob = r;
                if (warn == null && r.Severity != FindingSeverity.Problem) warn = r;
            }
            Finding fp = new Finding(); fp.Rule = prob; fp.Count = 1;
            Finding fw = new Finding(); fw.Rule = warn; fw.Count = 1;
            List<Finding> items = new List<Finding>();
            items.Add(fp);
            FindingAlerts a = new FindingAlerts();
            Check(a.Next(new FindingsResult(items, 1, 10)).Count == 0, "what the first scan holds is not new");
            items.Add(fw);
            Check(a.Next(new FindingsResult(items, 2, 20)).Count == 0, "a warning or a hint raises no alert");
            FindingRule other = null;
            foreach (FindingRule r in FindingRules.All) if (r.Severity == FindingSeverity.Problem && r != prob) { other = r; break; }
            Finding fo = new Finding(); fo.Rule = other; fo.Count = 1;
            items.Add(fo);
            List<string> n = a.Next(new FindingsResult(items, 3, 30));
            Check(n.Count == 1 && n[0] == other.Title, "a new problem raises one alert with its title");
            Check(a.Next(new FindingsResult(items, 4, 40)).Count == 0, "the same problem raises no second alert");
            a.Reset();
            Check(a.Next(new FindingsResult(items, 5, 50)).Count == 0, "after new logs are read the first scan is a starting point again");

            string got = null;
            Action<string, string> old = WatchAlerts.Sink;
            WatchAlerts.Sink = delegate (string k, string t) { got = k + ":" + t; };
            WatchAlerts.Raise(WatchKinds.Finding, other.Title);
            WatchAlerts.Sink = old;
            Check(got == "finding:" + other.Title, "a finding reaches the alert sink as a finding alert");
            MemorySettingStore s = new MemorySettingStore();
            Check(WatchOptions.Load(s).Findings, "alerting on findings is on by default");
            s.Set("WatchFindings", "0");
            Check(!WatchOptions.Load(s).Findings, "alerting on findings can be turned off");
            Check(SettingsCatalog.Find("watchfindings") != null && SettingsCatalog.Find("watchfindings").Page == SettingsCatalog.Watch, "the setting is in the Watch page");
        }

        static void MergedSettingsSearch()
        {
            Check(SettingsCatalog.Pages.Length == 9, "Settings has nine pages with Intune names and Watch");
            Check(SettingsCatalog.Find("findings") != null && SettingsCatalog.Search("known problems").Count >= 2, "a search finds the Findings and Watch settings");
            Check(SettingsCatalog.Search("sign in").Count >= 1 && SettingsCatalog.Search("notification").Count >= 3, "a search finds the Intune names and Watch settings");
            int f6 = 0, w = 0, ctrl = 0, view = 0, watch = 0;
            foreach (string[] r in HelpTexts.Shortcuts) { if (r[0].StartsWith("F6", StringComparison.Ordinal)) f6++; if (r[0] == "Ctrl+Shift+W") w++; if (r[0].StartsWith("Ctrl+1", StringComparison.Ordinal)) ctrl++; }
            foreach (string[] r in HelpTexts.CommandLine) { if (r[0].StartsWith("--view", StringComparison.Ordinal)) view++; if (r[0] == "--watch") watch++; }
            Check(f6 == 1 && w == 1 && ctrl == 1 && view == 1 && watch == 1, "Help lists F6, Ctrl+1 to 9, Ctrl+Shift+W, --view and --watch once each");
        }

        static void WatchAlertClasses()
        {
            WatchOptions o = new WatchOptions();
            Check(WatchAlerts.Classify(3, false, o) == WatchKinds.Error && WatchAlerts.Classify(2, false, o) == null && WatchAlerts.Classify(1, true, o) == null, "by default only errors raise an alert");
            o.Warnings = true;
            Check(WatchAlerts.Classify(2, false, o) == WatchKinds.Warning, "warnings raise an alert when the setting is on");
            o.Highlights = true;
            Check(WatchAlerts.Classify(1, true, o) == WatchKinds.Highlight && WatchAlerts.Classify(1, false, o) == null, "a highlight match raises an alert when the setting is on");
            Check(WatchAlerts.Classify(3, true, o) == WatchKinds.Error, "an error that also matches a rule is an error alert");
            o.Errors = false;
            Check(WatchAlerts.Classify(3, false, o) == null && WatchAlerts.Classify(3, true, o) == WatchKinds.Highlight, "errors raise nothing when that setting is off");

            MemorySettingStore s = new MemorySettingStore();
            WatchOptions d = WatchOptions.Load(s);
            Check(d.Errors && !d.Warnings && !d.Highlights && !d.Sound && !d.Tray && d.Rows == 8, "the settings start as errors only, 8 rows, no sound and no tray start");
            s.Set("WatchRows", "99");
            Check(WatchOptions.Load(s).Rows == 20, "rows are at most 20");
            s.Set("WatchRows", "1");
            Check(WatchOptions.Load(s).Rows == 3, "rows are at least 3");
            s.Set("WatchRows", "junk");
            s.Set("WatchErrors", "0");
            s.Set("WatchTray", "1");
            s.Set("WatchSound", "true");
            WatchOptions j = WatchOptions.Load(s);
            Check(j.Rows == 8 && !j.Errors && j.Tray && j.Sound, "a value that is not a number is the default, and yes and no are read");

            string msg = WatchAlerts.Summary("Line one\r\n\tline   two " + new string('x', 200));
            Check(msg.Length == 120 && msg.StartsWith("Line one line two ", StringComparison.Ordinal) && msg.EndsWith("\u2026", StringComparison.Ordinal), "the alert text is the first 120 characters on one line");
            Check(WatchAlerts.Summary("short") == "short" && WatchAlerts.Summary(null) == "", "a short message is kept");
            Check(WatchAlerts.Title(WatchKinds.Error, "AppEnforce.log") == "Error in AppEnforce.log" && WatchAlerts.Title(WatchKinds.Finding, null) == "Known problem", "the title says the kind and the log");

            List<string> got = new List<string>();
            Action<string, string> old = WatchAlerts.Sink;
            try
            {
                WatchAlerts.Raise("finding", "ignored while nobody listens");
                WatchAlerts.Sink = delegate (string k, string t) { got.Add(k + ":" + t); };
                WatchAlerts.Raise(WatchKinds.Finding, "MSI exit 1603");
                Check(got.Count == 1 && got[0] == "finding:MSI exit 1603", "Raise passes an alert from another part of LogVice to the watch");
            }
            finally { WatchAlerts.Sink = old; }
        }

        static void WatchThrottle()
        {
            AlertThrottle t = new AlertThrottle();
            DateTime t0 = new DateTime(2026, 12, 15, 10, 0, 0);
            AlertDecision a = t.Offer(t0, "error", "Error in A.log", "first");
            Check(a.Show && a.Text == "first", "the first alert is shown at once");
            Check(!t.Offer(t0.AddSeconds(2), "error", "Error in B.log", "second").Show && !t.Offer(t0.AddSeconds(4), "error", "Error in C.log", "third").Show && !t.Offer(t0.AddSeconds(6), "error", "Error in D.log", "fourth").Show && t.Held == 3, "alerts in the next ten seconds are held");
            Check(!t.Tick(t0.AddSeconds(9)).Show, "nothing is shown before ten seconds are over");
            AlertDecision b = t.Tick(t0.AddSeconds(10));
            Check(b.Show && b.Text == "second and 2 more" && b.Title == "Error in B.log" && t.Held == 0, "when the time is up the first held alert is shown, with and N more");
            Check(!t.Tick(t0.AddSeconds(30)).Show, "nothing is left to show");
            Check(!t.Offer(t0.AddSeconds(15), "error", "x", "soon after").Show, "an alert right after a shown one is held");
            AlertDecision c = t.Tick(t0.AddSeconds(25));
            Check(c.Show && c.Text == "soon after", "a single held alert is shown as it is");
            Check(t.Offer(t0.AddSeconds(60), "warning", "w", "later").Show && t.Held == 0, "an alert after a quiet time is shown at once");
            t.Offer(t0.AddSeconds(61), "error", "e", "held again");
            t.Reset();
            Check(t.Held == 0 && t.Offer(t0.AddSeconds(62), "error", "e", "after reset").Show, "Reset starts over");
            int shown = 0;
            AlertThrottle burst = new AlertThrottle();
            for (int i = 0; i < 500; i++)
            {
                DateTime now = t0.AddMilliseconds(i * 20);
                if (burst.Offer(now, "error", "t", "m" + i).Show) shown++;
                if (burst.Tick(now).Show) shown++;
            }
            Check(shown == 1, "a burst of 500 errors in ten seconds is one balloon");
        }

        static string WatchFile(string dir, params string[] specs)
        {
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, "AppEnforce.log");
            StringBuilder sb = new StringBuilder();
            foreach (string spec in specs)
            {
                string[] f = spec.Split(new char[] { '|' }, 3);
                sb.Append("<![LOG[" + f[2] + "]LOG]!><time=\"" + f[0] + ".000+000\" date=\"12-5-2026\" component=\"AppEnforce\" context=\"\" type=\"" + f[1] + "\" thread=\"101\" file=\"\">\r\n");
            }
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return p;
        }

        static void WatchRowsAndHour()
        {
            string dir = Tmp();
            try
            {
                Store st = Load(WatchFile(dir, "08:00:00|3|old error", "09:10:00|3|error ten past", "09:20:00|2|a warning", "09:59:30|3|error late", "10:00:00|1|newest info"));
                int[] last = WatchData.LastRows(st, 3);
                Check(last.Length == 3 && st.Msg[last[2]] == "newest info" && st.Msg[last[0]] == "a warning", "the last rows are the newest, oldest first");
                Check(WatchData.LastRows(st, 50).Length == 5 && WatchData.LastRows(new Store(), 5).Length == 0 && WatchData.LastRows(null, 5).Length == 0, "fewer rows than asked, and none, are fine");
                TimelineData h = WatchData.LastHour(st);
                int errs = 0, warns = 0;
                foreach (int n in h.Errors) errs += n;
                foreach (int n in h.Warnings) warns += n;
                Check(h.HasTimes && h.Buckets == 60 && errs == 2 && warns == 1, "the last hour has the two errors and the warning, not the old error (" + errs + "/" + warns + ")");
                Check(h.Errors[10] == 1 && h.Warnings[20] == 1 && h.Errors[59] == 1, "each one is in the bar of its minute");
                Check(WatchData.LogNames(st) == "AppEnforce.log" && WatchData.LogNames(new Store()) == "No logs open", "the title names the logs");
                Store none = new Store();
                Check(!WatchData.LastHour(none).HasTimes, "an empty store has no hour");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }

            int x, y, w, hh;
            Check(WatchData.ParseBounds(WatchData.BoundsText(10, -20, 500, 420), out x, out y, out w, out hh) && x == 10 && y == -20 && w == 500 && hh == 420, "the place of the window is saved and read");
            Check(!WatchData.ParseBounds("1,2,3", out x, out y, out w, out hh) && !WatchData.ParseBounds("1,2,30,30", out x, out y, out w, out hh) && !WatchData.ParseBounds(null, out x, out y, out w, out hh) && !WatchData.ParseBounds("a,b,c,d", out x, out y, out w, out hh), "a place that makes no sense is not used");
        }

        static void WatchCommandLine()
        {
            StartOptions o = StartOptions.Parse(new string[] { "--watch", "C:\\Logs\\AppEnforce.log" });
            Check(o.Watch && o.Paths.Length == 1 && o.Ignored.Count == 0, "--watch is an option, not a file");
            Check(!StartOptions.Parse(new string[] { "x.log" }).Watch, "watching is off by default");
            bool listed = false;
            foreach (string[] row in HelpTexts.CommandLine) if (row[0] == "--watch") listed = true;
            bool key = false;
            foreach (string[] row in HelpTexts.Shortcuts) if (row[0] == "Ctrl+Shift+W") key = true;
            Check(listed && key, "Help lists --watch and Ctrl+Shift+W");
            foreach (string c in new string[] { "names_signin", "names_lookup", "watch_open", "watch_alert", "watch_goto" })
                Check(UsageNames.IsCounter(c), "the usage counter " + c + " is in the fixed list");
        }
    }
}
