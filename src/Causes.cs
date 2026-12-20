namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // One pattern of a Windows Installer log that names a cause, with the checks to try. Nothing here is a guess: a rule
    // matches only when its needle is in a line of the log.
    public sealed class CauseRule
    {
        public string Id = "", Needle = "";
        public string[] Checks = new string[0];

        public CauseRule(string id, string needle, params string[] checks)
        {
            Id = id;
            Needle = needle;
            Checks = checks;
        }
    }

    // The line that matched, the rule and the sentence.
    public sealed class CauseHit
    {
        public CauseRule Rule;
        // Index of the line in the lines that were searched (0 is the oldest).
        public int Index;
        public string Line = "";
        public string Text = "";
        public string[] Checks = new string[0];
    }

    public static class CauseRules
    {
        // In the order they are tried on each line.
        public static readonly CauseRule[] All =
        {
            new CauseRule("msi-1920", "Error 1920.",
                "Check the account that the service runs as, and its rights.",
                "Start the service by hand and read the System event log (events 7000, 7009 and 7038).",
                "Check the services that it depends on."),
            new CauseRule("msi-ca", "returned actual error code",
                "Run the program of the custom action by hand and read what it says.",
                "Read the lines above the line shown in the MSI log.",
                "Check that what the action needs (a runtime, a file or a setting) is on the device."),
            new CauseRule("msi-1722", "Error 1722.",
                "Run the program of the custom action by hand and read what it says.",
                "Read the lines above the line shown in the MSI log.",
                "Check that what the action needs (a runtime, a file or a setting) is on the device."),
            new CauseRule("msi-1925", "Error 1925.",
                "Check the install context: the install must run as the system account, not as a user without rights."),
            new CauseRule("msi-1311", "Error 1311.",
                "Check that the content on the device is complete (the ConfigMgr cache or the Intune cache).",
                "Check the working folder of the install command.",
                "Distribute or upload the content again."),
            new CauseRule("msi-1335", "Error 1335.",
                "Distribute or upload the content again.",
                "Check the free disk space."),
            new CauseRule("msi-2203", "Error 2203",
                "Check the access to %windir%\\Installer and %windir%\\Temp for the account that runs the install.",
                "Check security software, which may block the folder."),
            new CauseRule("msi-2755", "Error 2755.")
        };

        public static CauseRule Find(string id)
        {
            foreach (CauseRule r in All) if (r.Id == id) return r;
            return null;
        }

        // The first line, oldest first, that a rule matches. Null when no rule matches. The sentence is made by Describe.
        public static CauseHit Match(IList<string> lines)
        {
            if (lines == null) return null;
            for (int i = 0; i < lines.Count; i++)
            {
                string m = lines[i];
                if (string.IsNullOrEmpty(m) || m.Length < 12) continue;
                foreach (CauseRule r in All)
                {
                    if (!Hit(r, m)) continue;
                    CauseHit h = new CauseHit();
                    h.Rule = r;
                    h.Index = i;
                    h.Line = m;
                    h.Checks = r.Checks;
                    return h;
                }
            }
            return null;
        }

        static bool Hit(CauseRule r, string m)
        {
            if (r.Id == "msi-ca")
            {
                int k = m.IndexOf(r.Needle, StringComparison.Ordinal);
                if (k < 0) return false;
                // Only a failure: the custom action must be named and the code must not be 0.
                if (CustomAction(m) == null) return false;
                long code;
                if (!StoryScan.Number(m, k + r.Needle.Length, out code)) return false;
                return code != 0;
            }
            int at = m.IndexOf(r.Needle, StringComparison.Ordinal);
            if (at < 0) return false;
            // "Error 22030" and "XError 1920." are not these errors.
            if (at > 0 && (char.IsLetterOrDigit(m[at - 1]) || m[at - 1] == '_')) return false;
            int end = at + r.Needle.Length;
            if (!r.Needle.EndsWith(".", StringComparison.Ordinal) && end < m.Length && m[end] >= '0' && m[end] <= '9') return false;
            return true;
        }

        // "CheckRuntime" in "CustomAction CheckRuntime returned actual error code 1603", or null.
        public static string CustomAction(string m)
        {
            int a = m.IndexOf("CustomAction ", StringComparison.Ordinal);
            if (a < 0) return null;
            int b = m.IndexOf(" returned actual error code", a, StringComparison.Ordinal);
            if (b < a + 13) return null;
            string name = m.Substring(a + 13, b - a - 13).Trim();
            if (name.Length == 0 || name.Length > 80 || name.IndexOf(' ') >= 0) return null;
            return name;
        }

        // Fills Text. lines are the same lines that Match searched; action is the failing action or null.
        public static void Describe(CauseHit h, IList<string> lines, string action)
        {
            string m = h.Line;
            string act = string.IsNullOrEmpty(action) ? null : action;
            switch (h.Rule.Id)
            {
                case "msi-1920":
                    {
                        string svc = Between(m, "Service '", "'");
                        h.Text = "Windows Installer could not start " + (svc != null ? "the service '" + svc + "'" : "a service") + (act != null ? " during " + act : "") + " (Error 1920).";
                        break;
                    }
                case "msi-ca":
                    {
                        string ca = CustomAction(m);
                        long code = 0;
                        int k = m.IndexOf(h.Rule.Needle, StringComparison.Ordinal);
                        StoryScan.Number(m, k + h.Rule.Needle.Length, out code);
                        string meaning = StoryText.ExitMeaning(code);
                        string said = meaning != null ? meaning : "not in LogVice's tables, search it with Lookup";
                        bool e1722 = false;
                        for (int i = h.Index + 1; i < lines.Count && i < h.Index + 60; i++)
                            if (lines[i] != null && lines[i].IndexOf("Error 1722.", StringComparison.Ordinal) >= 0) { e1722 = true; break; }
                        h.Text = "The custom action " + ca + " failed with " + StoryText.CodeLabel(code) + " (" + said + ")." + (e1722 ? " Error 1722: a program run as part of the setup did not finish as expected." : "");
                        break;
                    }
                case "msi-1722":
                    {
                        string name = Between(m, "Action ", ",");
                        if (name == null) name = act;
                        h.Text = "A program run by the package" + (name != null ? ", " + name + "," : "") + " did not finish as expected (Error 1722).";
                        break;
                    }
                case "msi-1925":
                    h.Text = "The install needs administrator rights for all users, but it ran without them (Error 1925).";
                    break;
                case "msi-1311":
                    {
                        string file = After(m, "Source file not found:");
                        h.Text = "A source file of the package was not found" + (file != null ? ": " + file : "") + " (Error 1311).";
                        break;
                    }
                case "msi-1335":
                    {
                        string cab = Between(m, "cabinet file '", "'");
                        if (cab == null) cab = Between(m, "The cabinet file ", " required");
                        h.Text = "The cabinet file" + (cab != null ? " " + cab : "") + " is damaged (Error 1335).";
                        break;
                    }
                case "msi-2203":
                    {
                        string db = After(m, "Database:");
                        h.Text = "Windows Installer could not open " + (db != null ? db : "a database file") + " (Error 2203).";
                        break;
                    }
                case "msi-2755":
                    {
                        int k = m.IndexOf("unexpected error ", StringComparison.Ordinal);
                        long n = 0;
                        bool has = k >= 0 && StoryScan.Number(m, k + 17, out n);
                        string inner = "";
                        string meaning = has ? StoryText.ExitMeaning(n) : null;
                        if (has) inner = ", inner code " + StoryText.CodeLabel(n) + (meaning != null ? ": " + meaning : "");
                        h.Text = "Windows Installer could not run the package (Error 2755" + inner + ").";
                        List<string> checks = new List<string>();
                        if (has)
                        {
                            string next = ErrorAdvice.Next(StoryText.Convert(n));
                            if (!string.IsNullOrEmpty(next)) checks.Add(next);
                            else checks.Add("Search the inner code " + StoryText.CodeLabel(n) + " with Lookup and in the vendor's documentation.");
                        }
                        else checks.Add("Read the line in the MSI log: it names the package and the code that Windows Installer got back.");
                        h.Checks = checks.ToArray();
                        break;
                    }
            }
        }

        static string Between(string m, string a, string b)
        {
            int p = m.IndexOf(a, StringComparison.Ordinal);
            if (p < 0) return null;
            int q = m.IndexOf(b, p + a.Length, StringComparison.Ordinal);
            if (q < 0) return null;
            string s = m.Substring(p + a.Length, q - p - a.Length).Trim();
            return s.Length == 0 || s.Length > 120 ? null : s;
        }

        // The text after a marker up to the end of the sentence (". " or the end of the line).
        static string After(string m, string marker)
        {
            int p = m.IndexOf(marker, StringComparison.Ordinal);
            if (p < 0) return null;
            string s = m.Substring(p + marker.Length).Trim();
            int e = s.IndexOf(". ", StringComparison.Ordinal);
            if (e > 0) s = s.Substring(0, e);
            s = s.TrimEnd('.', ' ');
            return s.Length == 0 || s.Length > 200 ? null : s;
        }
    }
}
