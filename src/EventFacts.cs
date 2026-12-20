namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The Windows events that the diagnosis reads. An event counts only when its provider and its ID both match: an ID alone
    // means different things for different providers. Event rows of LogVice look like "[1033] text", with the provider as the component.
    public static class EventFacts
    {
        public const string Msi = "msiinstaller", Scm = "service control manager", Power = "kernel-power", EventLogSvc = "eventlog", User32 = "user32",
            UpdateClient = "windowsupdateclient", Mdm = "devicemanagement-enterprise-diagnostics-provider", AppError = "application error",
            DotNet = ".net runtime", Dns = "dns-client";

        sealed class Entry
        {
            public string Provider;
            public int Id;
            public string Means;
        }

        static readonly List<Entry> table = new List<Entry>();

        static EventFacts()
        {
            Add(Msi, 1033, "Windows Installer finished installing a product and wrote the status it ended with. 0 is success, 3010 means that a restart is needed to finish, 1641 means that the installer started a restart, and any other number is an error.");
            Add(Msi, 1034, "Windows Installer finished removing a product and wrote the status it ended with. 0 is success.");
            Add(Msi, 11707, "Windows Installer says that the installation of the product completed successfully.");
            Add(Msi, 11708, "Windows Installer says that the installation of the product failed. The verbose MSI log of that install has the reason.");
            Add(Msi, 11724, "Windows Installer says that the removal of the product completed successfully.");
            Add(Scm, 7000, "A service could not start. The event gives the error that Windows returned.");
            Add(Scm, 7009, "A service did not tell Windows that it had started within the time Windows waits (the timeout is in the event).");
            Add(Scm, 7011, "Windows sent a request to a service and the service did not answer within the timeout that is in the event.");
            Add(Scm, 7023, "A service stopped with an error. The event gives the error that Windows returned.");
            Add(Scm, 7031, "A service stopped without being asked to. The event says how many times that happened and what Windows does about it.");
            Add(Scm, 7034, "A service stopped without being asked to. The event says how many times that happened.");
            Add(Scm, 7038, "A service could not log on with the account it is set to run as. The event gives the reason that Windows returned.");
            Add(Power, 41, "The device started again without a clean shutdown first. It may have crashed, lost power or been switched off with the power button.");
            Add(EventLogSvc, 6008, "The Event log service found that the previous shutdown of the device was not a clean one.");
            Add(EventLogSvc, 6006, "The Event log service was stopped, which Windows does when it shuts down or restarts cleanly.");
            Add(EventLogSvc, 6005, "The Event log service was started, which Windows does when it starts.");
            Add(User32, 1074, "A process asked Windows to restart or shut down the device. The event names the process and the reason it gave.");
            Add(UpdateClient, 19, "Windows Update installed an update.");
            Add(UpdateClient, 20, "Windows Update failed to install an update. The event has the update and the error code.");
            Add(UpdateClient, 43, "Windows Update started installing an update.");
            Add(Mdm, 404, "A command from the management service (such as Intune) failed on the device. The event names the setting or CSP path and the result.");
            Add(Mdm, 454, "A command or policy from the management service (such as Intune) could not be applied on the device. The event names the setting or CSP path and the result.");
            Add(AppError, 1000, "A program crashed. The event names the program, the module where it failed and the exception code.");
            Add(DotNet, 1026, "A .NET program stopped because of an exception that nothing caught. The event names the program and the exception.");
            Add(Dns, 1014, "The device asked its DNS servers for the address of a name, and none of them answered in time.");
        }

        static void Add(string provider, int id, string means)
        {
            Entry e = new Entry();
            e.Provider = provider; e.Id = id; e.Means = means;
            table.Add(e);
        }

        // The provider name in lower case without the "Microsoft-Windows-" start, so that "Microsoft-Windows-Kernel-Power" and
        // "Kernel-Power" are the same.
        public static string Norm(string provider)
        {
            if (provider == null) return "";
            string p = provider.Trim();
            if (p.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase)) p = p.Substring(18);
            p = p.ToLowerInvariant();
            if (p == "dns client events") p = Dns;
            return p;
        }

        // The ID of an event row: the number in "[1033] ...". False when the text does not start so.
        public static bool IdOf(string msg, out int id)
        {
            id = 0;
            if (msg == null || msg.Length < 3 || msg[0] != '[') return false;
            int e = msg.IndexOf(']');
            if (e < 2 || e > 9) return false;
            return int.TryParse(msg.Substring(1, e - 1), NumberStyles.None, CultureInfo.InvariantCulture, out id);
        }

        public static bool Known(string provider, int id)
        {
            return Find(provider, id) != null;
        }

        static Entry Find(string provider, int id)
        {
            string p = Norm(provider);
            foreach (Entry e in table) if (e.Id == id && e.Provider == p) return e;
            return null;
        }

        // What the event means, or null when LogVice has no text for that provider and ID.
        public static string Meaning(string provider, int id)
        {
            Entry e = Find(provider, id);
            return e != null ? e.Means : null;
        }

        // ---------- reading the text of an event ----------

        // The text after a label up to the next full stop followed by a space, a line break or the end.
        public static string After(string m, string label)
        {
            if (m == null) return null;
            int p = m.IndexOf(label, StringComparison.Ordinal);
            if (p < 0) return null;
            int a = p + label.Length;
            while (a < m.Length && (m[a] == ' ' || m[a] == '\t')) a++;
            int e = a;
            while (e < m.Length)
            {
                char c = m[e];
                if (c == '\r' || c == '\n') break;
                if (c == '.' && (e + 1 >= m.Length || m[e + 1] == ' ' || m[e + 1] == '\r' || m[e + 1] == '\n')) break;
                e++;
            }
            string s = m.Substring(a, e - a).Trim();
            return s.Length == 0 ? null : s;
        }

        public static string Between(string m, string a, string b)
        {
            if (m == null) return null;
            int p = m.IndexOf(a, StringComparison.Ordinal);
            if (p < 0) return null;
            int q = m.IndexOf(b, p + a.Length, StringComparison.Ordinal);
            if (q < 0) return null;
            string s = m.Substring(p + a.Length, q - p - a.Length).Trim();
            return s.Length == 0 ? null : s;
        }

        // The text after a marker up to the end of its line (a reason such as "due to the following error:" and the line under it).
        public static string LineAfter(string m, string marker)
        {
            if (m == null) return null;
            int p = m.IndexOf(marker, StringComparison.Ordinal);
            if (p < 0) return null;
            int a = p + marker.Length;
            while (a < m.Length && (m[a] == ' ' || m[a] == '\r' || m[a] == '\n' || m[a] == '\t')) a++;
            int e = a;
            while (e < m.Length && m[e] != '\r' && m[e] != '\n') e++;
            string s = m.Substring(a, e - a).Trim();
            return s.Length == 0 ? null : s;
        }

        // "Product Name: X. Product Version: ..." or "Product: X -- ...". Null when neither is there.
        public static string MsiProduct(string m)
        {
            string n = null;
            int p = m.IndexOf("Product Name: ", StringComparison.Ordinal);
            if (p >= 0)
            {
                int a = p + 14;
                int e = m.IndexOf(". Product Version", a, StringComparison.Ordinal);
                if (e < 0) e = m.IndexOf(". ", a, StringComparison.Ordinal);
                if (e < 0) e = m.Length;
                n = m.Substring(a, e - a).Trim();
            }
            else
            {
                p = m.IndexOf("Product: ", StringComparison.Ordinal);
                if (p >= 0)
                {
                    int a = p + 9;
                    int e = m.IndexOf(" -- ", a, StringComparison.Ordinal);
                    if (e < 0) e = m.IndexOf("\r", a, StringComparison.Ordinal);
                    if (e < 0) e = m.Length;
                    n = m.Substring(a, e - a).Trim();
                }
            }
            return string.IsNullOrEmpty(n) || n.Length > 120 ? null : n;
        }

        // The status of 1033 and 1034 ("... success or error status: 1603."), or -1.
        public static long MsiStatus(string m)
        {
            string[] marks = { "error status: ", "error status ", "with status ", "status: " };
            foreach (string mk in marks)
            {
                int p = m.IndexOf(mk, StringComparison.Ordinal);
                if (p < 0) continue;
                int a = p + mk.Length;
                int e = a;
                while (e < m.Length && m[e] >= '0' && m[e] <= '9') e++;
                long v;
                if (e > a && e - a < 10 && long.TryParse(m.Substring(a, e - a), NumberStyles.None, CultureInfo.InvariantCulture, out v)) return v;
            }
            return -1;
        }

        // The name of the service in the messages of the Service Control Manager, or null.
        public static string ServiceName(int id, string m)
        {
            string n = null;
            if (id == 7009) n = Between(m, "while waiting for the ", " service to connect");
            else if (id == 7011) n = Between(m, "transaction response from the ", " service");
            else
            {
                if (m.IndexOf("The ", StringComparison.Ordinal) >= 0)
                {
                    int p = m.IndexOf("The ", StringComparison.Ordinal);
                    int e = m.IndexOf(" service ", p + 4, StringComparison.Ordinal);
                    if (e > p + 4) n = m.Substring(p + 4, e - p - 4).Trim();
                }
            }
            if (n == null || n.Length == 0 || n.Length > 100) return null;
            return n;
        }
    }
}
