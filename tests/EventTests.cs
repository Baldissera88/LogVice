namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The diagnosis from Windows events. Made-up names only.
    static partial class Program
    {
        static void EventTests()
        {
            EvMsiInstaller();
            EvProviderAndId();
            EvServices();
            EvRestarts();
            EvUpdates();
            EvPolicy();
            EvCrashes();
            EvDns();
            EvExplain();
            EvReview();
        }

        // A row of an event log: the channel is the file, the provider is the component, the text starts with the ID as LogVice writes it.
        static string Ev(string channel, string provider, string time, string lvl, int id, string text)
        {
            return channel + "|evt|" + provider + "|" + time + "|" + lvl + "|[" + id.ToString(CultureInfo.InvariantCulture) + "] " + text;
        }

        static List<string> EvTimesheet()
        {
            List<string> rows = new List<string>();
            rows.AddRange(DxTry("09:41:00", "09:41:30", "Contoso Timesheet 4.2", "aa11", 1603, "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            rows.AddRange(DxTry("09:46:00", "09:46:30", "Contoso Timesheet 4.2", "aa11", 1603, "msiexec /i \"ContosoTimesheet42.msi\" /qn /norestart"));
            return rows;
        }

        static Problem EvFind(Story s, string kind)
        {
            foreach (Problem p in s.Problems) if (p.Kind == kind) return p;
            return null;
        }

        static void EvMsiInstaller()
        {
            string status = "Windows Installer installed the product. Product Name: Contoso Timesheet 4.2. Product Version: 4.2.0. Product Language: 1033. Manufacturer: Contoso. Installation success or error status: 1603.";
            List<string> rows = EvTimesheet();
            rows.Add(Ev("Application", "MsiInstaller", "09:46:12", "e", 1033, status));
            rows.Add(Ev("Application", "MsiInstaller", "09:46:12", "e", 11708, "Product: Contoso Timesheet 4.2 -- Installation failed."));
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            Problem p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && p.Also.Contains("Windows Installer recorded status 1603 for Contoso Timesheet 4.2 at 09:46."), "events: 1033 gives the status as evidence (" + (p == null ? "none" : p.Also) + ")");
            Check(p != null && p.Cause == null && p.Fallback.Length > 0, "events: the status is not made a cause");
            bool inEv = false;
            if (p != null) foreach (int e in p.Evidence) if (st.Msg[e].StartsWith("[1033]", StringComparison.Ordinal)) inEv = true;
            Check(inEv, "events: the 1033 row is evidence of the app problem");
            int n = 0;
            foreach (Problem q in s.Problems) if (q.Kind == "msievent") n++;
            Check(n == 0, "events: an event that belongs to an app problem is not a problem of its own");

            // The text of event 1033 as the task describes it, and a product name without a version.
            rows = EvTimesheet();
            rows.Add(Ev("Application", "MsiInstaller", "09:46:12", "e", 1033, "Product: Contoso Timesheet -- Installation completed with status 1603."));
            p = DxApp1(DxStory(rows), "Contoso Timesheet 4.2");
            Check(p != null && p.Also.Contains("status 1603"), "events: a product name without the version is the same app (" + (p == null ? "none" : p.Also) + ")");

            // Another product or another time does not belong to it.
            rows = EvTimesheet();
            rows.Add(Ev("Application", "MsiInstaller", "09:46:12", "e", 1033, "Windows Installer installed the product. Product Name: Fabrikam Reports 3.0. Product Version: 3.0.0. Installation success or error status: 1603."));
            rows.Add(Ev("Application", "MsiInstaller", "13:00:00", "e", 1033, "Windows Installer installed the product. Product Name: Contoso Timesheet 4.2. Product Version: 4.2.0. Installation success or error status: 1603."));
            s = DxStory(rows);
            p = DxApp1(s, "Contoso Timesheet 4.2");
            Check(p != null && p.Also.IndexOf("status 1603", StringComparison.Ordinal) < 0, "events: another product, or an event hours later, is not evidence of it (" + (p == null ? "none" : p.Also) + ")");

            // A failed install that the other logs do not tell about is a problem of its own; a success is not.
            rows = new List<string>();
            rows.Add(Ev("Application", "MsiInstaller", "08:10:00", "e", 11708, "Product: Northwind Viewer 2.0 -- Installation failed."));
            rows.Add(Ev("Application", "MsiInstaller", "08:20:00", "i", 11707, "Product: Fabrikam Reports 3.0 -- Installation completed successfully."));
            rows.Add(Ev("Application", "MsiInstaller", "08:21:00", "i", 1033, "Windows Installer installed the product. Product Name: Fabrikam Reports 3.0. Product Version: 3.0.0. Installation success or error status: 0."));
            s = DxStory(rows);
            p = EvFind(s, "msievent");
            int told = 0;
            foreach (Problem q in s.Problems) if (q.Kind == "msievent") told++;
            Check(p != null && p.Severity == FactSeverity.Problem && p.Sentence.Contains("Northwind Viewer 2.0") && p.Sentence.Contains("failed") && told == 1, "events: 11708 alone is a problem, successes are not (" + told + ")");
        }

        static void EvProviderAndId()
        {
            // The same ID from another provider is not the event that the diagnosis reads.
            List<string> rows = new List<string>();
            rows.Add(Ev("System", "Fabrikam Service Host", "09:46:10", "e", 7038, "The Contoso Report Service service was unable to log on as CONTOSO\\svc-reports with the currently configured password due to the following error: \r\nLogon failure: unknown user name or bad password."));
            rows.Add(Ev("System", "Fabrikam Service Host", "09:46:11", "e", 41, "Something else."));
            Story s = DxStory(rows);
            Check(EvFind(s, "service") == null && EvFind(s, "restart") == null, "events: an ID of another provider is not read (" + StoryDump(s) + ")");
            // The full provider name works as the short one.
            rows = new List<string>();
            rows.Add(Ev("System", "Microsoft-Windows-Kernel-Power", "09:46:11", "e", 41, "The system has rebooted without cleanly shutting down first."));
            s = DxStory(rows);
            Check(EvFind(s, "restart") != null, "events: Microsoft-Windows-Kernel-Power is Kernel-Power");
            Check(EventFacts.Known("Service Control Manager", 7038) && !EventFacts.Known("Service Control Manager", 41) && !EventFacts.Known("MsiInstaller", 7038) && EventFacts.Meaning("DeviceManagement-Enterprise-Diagnostics-Provider", 813) == null, "events: only the listed providers and IDs are known");
        }

        static void EvServices()
        {
            string logon = "The Contoso Report Service service was unable to log on as CONTOSO\\svc-reports with the currently configured password due to the following error: \r\nLogon failure: the user has not been granted the requested logon type at this machine.\r\n\r\nService: ContosoReports\r\nDomain and account: CONTOSO\\svc-reports";
            List<string> rows = EvTimesheet();
            rows.Add(Ev("System", "Service Control Manager", "09:46:10", "e", 7038, logon));
            rows.Add(Ev("System", "Service Control Manager", "09:46:11", "e", 7000, "The Contoso Report Service service failed to start due to the following error: \r\nThe service did not start due to a logon failure."));
            rows.Add(Ev("System", "Service Control Manager", "09:50:00", "e", 7009, "A timeout was reached (30000 milliseconds) while waiting for the Fabrikam Sync service to connect."));
            rows.Add(Ev("System", "Service Control Manager", "09:51:00", "e", 7034, "The Northwind Cache service terminated unexpectedly.  It has done this 2 time(s)."));
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            Problem v = null;
            foreach (Problem q in s.Problems) if (q.Kind == "service" && q.Service == "Contoso Report Service") v = q;
            Check(v != null && v.Severity == FactSeverity.Problem && v.Sentence.Contains("could not log on as CONTOSO\\svc-reports") && v.Sentence.Contains("Logon failure: the user has not been granted"), "events: 7038 says the service account could not log on (" + (v == null ? StoryDump(s) : v.Sentence) + ")");
            Check(v != null && v.Attempts == 2 && v.Meta.Contains("7000") && v.Meta.Contains("7038"), "events: the events of one service are one problem (" + (v == null ? "" : v.Meta) + ")");
            Problem t = null, c = null;
            foreach (Problem q in s.Problems) { if (q.Service == "Fabrikam Sync") t = q; if (q.Service == "Northwind Cache") c = q; }
            Check(t != null && t.Sentence.Contains("did not start in time") && t.Sentence.Contains("30 s"), "events: 7009 says the timeout (" + (t == null ? "" : t.Sentence) + ")");
            Check(c != null && c.Severity == FactSeverity.Warning && c.Sentence.Contains("stopped unexpectedly (2 times)"), "events: 7034 is a warning with the count (" + (c == null ? "" : c.Sentence) + ")");

            // The cause Error 1920 of the same service gets the reason of the event.
            Problem a = DxApp1(s, "Contoso Timesheet 4.2");
            Check(a != null && a.Cause == null, "events: the app has no cause of its own before the installer log is read");
            if (a != null)
            {
                Cause k = new Cause();
                k.Rule = "msi-1920"; k.Certain = true;
                k.Text = "Windows Installer could not start the service 'Contoso Report Service' during InstallServices (Error 1920).";
                a.Cause = k;
                int linked = EventLinks.Link(s);
                Check(linked == 1 && a.Cause.Text.Contains("The Service Control Manager recorded at 09:46 (event 7038) that the service could not log on as CONTOSO\\svc-reports"), "events: the service event joins the cause 1920 (" + a.Cause.Text + ")");
                Check(a.Related.Contains(v.Id) && v.Related.Contains(a.Id), "events: the two problems point at each other");
                Check(EventLinks.Link(s) == 0 && a.Cause.Text.IndexOf("Service Control Manager", StringComparison.Ordinal) == a.Cause.Text.LastIndexOf("Service Control Manager", StringComparison.Ordinal), "events: linking twice does not repeat the sentence");
                Cause other = new Cause();
                other.Rule = "msi-1920"; other.Certain = true;
                other.Text = "Windows Installer could not start the service 'Some Other Service' (Error 1920).";
                a.Cause = other;
                a.Related.Clear();
                Check(EventLinks.Link(s) == 0 && !a.Cause.Text.Contains("Service Control Manager"), "events: a service of another name is not linked");
            }
        }

        static void EvRestarts()
        {
            List<string> rows = new List<string>();
            rows.Add(Ev("System", "Microsoft-Windows-Kernel-Power", "09:00:05", "e", 41, "The system has rebooted without cleanly shutting down first. This error could be caused if the system stopped responding, crashed, or lost power unexpectedly."));
            rows.Add(Ev("System", "EventLog", "09:00:20", "w", 6008, "The previous system shutdown at 8:58:10 AM on 12/18/2026 was unexpected."));
            rows.Add(Ev("System", "User32", "10:30:00", "i", 1074, "The process C:\\Windows\\system32\\winlogon.exe (CONTOSO-LT0417) has initiated the restart of computer CONTOSO-LT0417 on behalf of user NT AUTHORITY\\SYSTEM for the following reason: Operating System: Upgrade (Planned)\r\n Reason Code: 0x80020003\r\n Shutdown Type: restart\r\n Comment: "));
            rows.Add(Ev("System", "EventLog", "10:30:30", "i", 6006, "The Event log service was stopped."));
            Story s = DxStory(rows);
            int unexpected = 0;
            Problem asked = null;
            foreach (Problem p in s.Problems)
            {
                if (p.Id.StartsWith("restart|unexpected", StringComparison.Ordinal)) unexpected++;
                if (p.Id.StartsWith("restart|asked", StringComparison.Ordinal)) asked = p;
            }
            Problem u = null;
            foreach (Problem p in s.Problems) if (p.Id == "restart|unexpected") u = p;
            Check(unexpected == 1 && u != null && u.Severity == FactSeverity.Warning && u.Evidence.Count == 2, "events: Kernel-Power 41 and Event log 6008 of one boot are one warning (" + StoryDump(s) + ")");
            Check(asked != null && asked.Status == ProblemStatus.Note && asked.Sentence.Contains("A restart was started by winlogon.exe for this reason: Operating System: Upgrade (Planned) at 10:30.") && asked.Evidence.Count == 2, "events: 1074 is a note with the process and the reason (" + (asked == null ? "none" : asked.Sentence) + ")");

            // 3010 waits for a restart until the device starts again.
            rows = new List<string>();
            rows.AddRange(DxTry("09:00:00", "09:01:00", "Fabrikam Reports 3.0", "bb22", 3010, "msiexec /i \"FabrikamReports30.msi\" /qn"));
            Story waiting = DxStory(rows);
            Problem w = DxApp1(waiting, "Fabrikam Reports 3.0");
            Check(w != null && w.Status == ProblemStatus.RestartNeeded, "events: exit code 3010 waits for a restart (" + (w == null ? StoryDump(waiting) : w.Status.ToString()) + ")");
            rows.Add(Ev("System", "EventLog", "09:30:00", "i", 6005, "The Event log service was started."));
            Story done = DxStory(rows);
            w = DxApp1(done, "Fabrikam Reports 3.0");
            Check(w != null && w.Status == ProblemStatus.Note && w.Sentence.Contains("has started since at 09:30"), "events: a later boot ends the wait for a restart (" + (w == null ? StoryDump(done) : w.Status + " " + w.Sentence) + ")");
            rows.RemoveAt(rows.Count - 1);
            rows.Add(Ev("System", "EventLog", "08:30:00", "i", 6005, "The Event log service was started."));
            w = DxApp1(DxStory(rows), "Fabrikam Reports 3.0");
            Check(w != null && w.Status == ProblemStatus.RestartNeeded, "events: a boot before the install does not end the wait");

            // An update that waits for a restart: a boot after the request ends it (Kernel-Power 41 counts as a boot).
            string f = "CBS.log|cbs|CBS|";
            rows = new List<string>();
            rows.Add(f + "09:03:00|e|Failed to install package KB5099001 with 0x800F0922");
            rows.Add(f + "10:05:01|i|Session: 30881311_1 finalized. Reboot required: yes");
            Check(UpdateWaits(rows), "events: an update waits for a restart when no boot follows");
            rows.Add(Ev("System", "Kernel-Power", "10:30:00", "e", 41, "The system has rebooted without cleanly shutting down first."));
            Check(!UpdateWaits(rows), "events: a boot that Kernel-Power 41 records ends the wait of an update");
        }

        static bool UpdateWaits(List<string> rows)
        {
            Story s = DxStory(rows);
            foreach (Problem p in s.Problems) if (p.Kind == "update" && p.Status == ProblemStatus.RestartNeeded) return true;
            return false;
        }

        static void EvUpdates()
        {
            List<string> rows = new List<string>();
            string ch = "Microsoft-Windows-WindowsUpdateClient/Operational";
            rows.Add(Ev(ch, "Microsoft-Windows-WindowsUpdateClient", "08:00:00", "i", 43, "Installation Started: Windows has started installing the following update: 2026-12 Cumulative Update for Windows 11 (KB5099001)"));
            rows.Add(Ev(ch, "Microsoft-Windows-WindowsUpdateClient", "08:05:00", "e", 20, "Installation Failure: Windows failed to install the following update with error 0x800F0922: 2026-12 Cumulative Update for Windows 11 (KB5099001)."));
            rows.Add(Ev(ch, "Microsoft-Windows-WindowsUpdateClient", "09:00:00", "i", 43, "Installation Started: Windows has started installing the following update: 2026-12 Cumulative Update for Windows 11 (KB5099001)"));
            rows.Add(Ev(ch, "Microsoft-Windows-WindowsUpdateClient", "09:05:00", "e", 20, "Installation Failure: Windows failed to install the following update with error 0x800F0922: 2026-12 Cumulative Update for Windows 11 (KB5099001)."));
            Story s = DxStory(rows);
            Problem u = null;
            foreach (Problem p in s.Problems) if (p.Kind == "update") u = p;
            Check(u != null && u.Id == "update|KB5099001" && u.Status == ProblemStatus.Failed && u.HasCode && u.Code == 0x800F0922 && u.Attempts == 2, "events: 43 and 20 feed the update problem with attempts and the code (" + (u == null ? StoryDump(s) : u.Attempts + " " + u.CodeText) + ")");

            // 19 after the failures: it recovered.
            rows.Add(Ev(ch, "Microsoft-Windows-WindowsUpdateClient", "10:00:00", "i", 19, "Installation Successful: Windows successfully installed the following update: 2026-12 Cumulative Update for Windows 11 (KB5099001)"));
            s = DxStory(rows);
            u = null;
            foreach (Problem p in s.Problems) if (p.Kind == "update") u = p;
            Check(u != null && u.Status == ProblemStatus.Recovered, "events: 19 after the failures is a recovered update (" + (u == null ? StoryDump(s) : u.Status.ToString()) + ")");

            // CBS.log and the events about the same update are one problem.
            List<string> both = new List<string>(rows);
            both.RemoveAt(both.Count - 1);
            both.Add("CBS.log|cbs|CBS|09:03:00|e|Failed to install package KB5099001 with 0x800F0922");
            s = DxStory(both);
            int n = 0;
            foreach (Problem p in s.Problems) if (p.Kind == "update") n++;
            Check(n == 1, "events: one update told by CBS.log and by the events is one problem (" + n + ")");
        }

        static void EvPolicy()
        {
            string ch = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin";
            string prov = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider";
            List<string> rows = new List<string>();
            rows.Add(Ev(ch, prov, "09:00:00", "e", 404, "MDM ConfigurationManager: Command failure status. Configuration Source ID: (abc), Enrollment Type: (MDMDeviceWithAAD), CSP Name: (BitLocker), Command Type: (Replace), Command Location Uri: (./Device/Vendor/MSFT/BitLocker/RequireDeviceEncryption), Result: (Unknown Win32 Error code: 0x80070005)"));
            rows.Add(Ev(ch, prov, "09:10:00", "e", 404, "MDM ConfigurationManager: Command failure status. Configuration Source ID: (abc), Enrollment Type: (MDMDeviceWithAAD), CSP Name: (BitLocker), Command Type: (Replace), Command Location Uri: (./Device/Vendor/MSFT/BitLocker/RequireDeviceEncryption), Result: (Unknown Win32 Error code: 0x80070005)"));
            rows.Add(Ev(ch, prov, "09:20:00", "e", 454, "MDM PolicyManager: Set policy int, Policy: (AllowTelemetry), Area: (System), EnrollmentID requesting set: (x), Current User: (device), Int: (0x2), Enrollment Type: (0x6), Scope: (0x0), Result: (Unknown Win32 Error code: 0x86000011)."));
            rows.Add(Ev(ch, prov, "09:30:00", "i", 813, "MDM PolicyManager: something else, Result: (0x0)"));
            Story s = DxStory(rows);
            Problem a = null, b = null;
            foreach (Problem p in s.Problems) { if (p.Id == "policy|./device/vendor/msft/bitlocker/requiredeviceencryption") a = p; if (p.Id == "policy|system/allowtelemetry") b = p; }
            Check(a != null && a.Attempts == 2 && a.Sentence.Contains("./Device/Vendor/MSFT/BitLocker/RequireDeviceEncryption") && a.Sentence.Contains("0x80070005") && a.Severity == FactSeverity.Warning, "events: 404 gives a policy problem with the CSP path (" + (a == null ? StoryDump(s) : a.Sentence) + ")");
            Check(b != null && b.Sentence.StartsWith("The policy System/AllowTelemetry could not be applied", StringComparison.Ordinal), "events: 454 names the area and the policy (" + (b == null ? "none" : b.Sentence) + ")");
            int count = 0;
            foreach (Problem p in s.Problems) if (p.Kind == "policy") count++;
            Check(count == 2, "events: 813 is left out (" + count + " policy problems)");
        }

        static void EvCrashes()
        {
            List<string> rows = new List<string>();
            rows.Add(Ev("Application", "Application Error", "09:00:00", "e", 1000, "Faulting application name: IntuneManagementExtension.exe, version: 1.70.0.0, time stamp: 0x65aa1111\r\nFaulting module name: KERNELBASE.dll, version: 10.0.22631.1, time stamp: 0x7a2b3c4d\r\nException code: 0xe0434352\r\nFault offset: 0x000000000003b9bc"));
            rows.Add(Ev("Application", "Application Error", "09:05:00", "e", 1000, "Faulting application name: Fabrikam.Notes.exe, version: 1.0.0.0, time stamp: 0x65aa1111\r\nFaulting module name: ntdll.dll, version: 10.0.22631.1\r\nException code: 0xc0000005"));
            rows.Add(Ev("Application", ".NET Runtime", "09:10:00", "e", 1026, "Application: AgentExecutor.exe\r\nFramework Version: v4.0.30319\r\nDescription: The process was terminated due to an unhandled exception.\r\nException Info: System.NullReferenceException\r\n   at Contoso.Agent.Run()"));
            Story s = DxStory(rows);
            Problem ime = null, agent = null;
            int crashes = 0;
            foreach (Problem p in s.Problems) { if (p.Kind != "crash") continue; crashes++; if (p.Title == "IntuneManagementExtension.exe") ime = p; if (p.Title == "AgentExecutor.exe") agent = p; }
            Check(crashes == 2 && ime != null && agent != null, "events: only the four programs are told (" + crashes + ")");
            Check(ime != null && ime.Severity == FactSeverity.Warning && ime.Sentence.StartsWith("IntuneManagementExtension.exe stopped unexpectedly", StringComparison.Ordinal) && ime.Meta.Contains("Faulting module KERNELBASE.dll") && ime.Meta.Contains("exception code 0xe0434352"), "events: 1000 names the module and the exception code (" + (ime == null ? "" : ime.Sentence + " | " + ime.Meta) + ")");
            Check(agent != null && agent.Meta.Contains("Unhandled exception System.NullReferenceException"), "events: 1026 names the exception (" + (agent == null ? "" : agent.Meta) + ")");
        }

        static List<string> EvImeChain(string host)
        {
            string id = "0b3a7c21-5d4e-4f60-8a71-92c3d4e5f607";
            string f = "IntuneManagementExtension.log|cm|IntuneManagementExtension|";
            List<string> rows = new List<string>();
            rows.Add(f + "09:00:00|i|[Win32App] Processing app (id=" + id + ", name = Woodgrove VPN Client 5.2) with mode = DetectInstall");
            rows.Add(f + "09:00:01|i|[Win32App][DownloadActionHandler] Downloading app (id = " + id + ", name Woodgrove VPN Client 5.2) via DO");
            rows.Add(f + "09:00:06|e|[Win32App][DOFileDownloader] DO download failed for app " + id + " from https://" + host + "/content/vpn52.intunewin with error 0x80072EE7. Retrying (1 of 3)");
            rows.Add(f + "09:01:06|e|[Win32App][DOFileDownloader] DO download failed for app " + id + " from https://" + host + "/content/vpn52.intunewin with error 0x80072EE7.");
            rows.Add(f + "09:01:07|e|[Win32App][ReportingManager] Reporting app " + id + " as Failed, error 0x87D30065");
            return rows;
        }

        static void EvDns()
        {
            string ch = "Microsoft-Windows-DNS-Client/Operational";
            string prov = "Microsoft-Windows-DNS-Client";
            List<string> rows = EvImeChain("cdn.contoso.example");
            rows.Add(Ev(ch, prov, "09:00:08", "w", 1014, "Name resolution for the name cdn.contoso.example timed out after none of the configured DNS servers responded."));
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            Problem p = DxApp1(s, "Woodgrove VPN Client 5.2");
            Check(p != null && p.Cause != null && p.Cause.Rule == "download-chain" && p.Cause.Text.Contains("(0x80072EE7, 2 times)") && p.Cause.Text.Contains("resolving the name cdn.contoso.example timed out (DNS Client event 1014)"), "events: a DNS timeout for the content host goes with the download chain, and is not counted as an attempt (" + (p == null || p.Cause == null ? "none" : p.Cause.Text) + ")");
            bool inEv = false;
            if (p != null) foreach (int e in p.Evidence) if (st.Msg[e].StartsWith("[1014]", StringComparison.Ordinal)) inEv = true;
            Check(inEv && EvFind(s, "dns") == null, "events: the DNS row is evidence of the chain, and not a cluster of its own");

            // Another name: a warning of its own, and the chain is untouched.
            rows[rows.Count - 1] = Ev(ch, prov, "09:00:08", "w", 1014, "Name resolution for the name files.northwind.example timed out after none of the configured DNS servers responded.");
            s = DxStory(rows);
            p = DxApp1(s, "Woodgrove VPN Client 5.2");
            Problem d = EvFind(s, "dns");
            Check(p != null && p.Cause != null && p.Cause.Text.IndexOf("resolving the name", StringComparison.Ordinal) < 0 && d != null && d.Severity == FactSeverity.Warning && d.Sentence.Contains("files.northwind.example"), "events: a DNS timeout for another name is a warning of its own (" + (d == null ? "none" : d.Sentence) + ")");
        }

        static void EvExplain()
        {
            List<string> rows = new List<string>();
            rows.Add(Ev("System", "Service Control Manager", "09:46:10", "e", 7038, "The Contoso Report Service service was unable to log on as CONTOSO\\svc-reports with the currently configured password due to the following error: \r\nLogon failure: bad password."));
            rows.Add(Ev("System", "Service Control Manager", "09:47:10", "i", 7036, "The Contoso Report Service service entered the stopped state."));
            rows.Add(Ev("Application", "MsiInstaller", "09:48:10", "e", 11708, "Product: Contoso Timesheet 4.2 -- Installation failed."));
            Store st = StoryStore(rows.ToArray());
            Story s = StoryOf(st, null);
            Explanation x = Explainer.For(st, 0, s, null, null);
            Check(x.Means.Count > 0 && x.Means[0].Contains("could not log on with the account"), "explain: 7038 of the Service Control Manager has its text (" + string.Join(" | ", x.Means.ToArray()) + ")");
            x = Explainer.For(st, 1, s, null, null);
            Check(x.Means.Count > 0 && x.Means[x.Means.Count - 1] == "LogVice has no text for event 7036 from Service Control Manager.", "explain: an event ID that is not listed says so (" + string.Join(" | ", x.Means.ToArray()) + ")");
            x = Explainer.For(st, 2, s, null, null);
            Check(x.Means.Count > 0 && x.Means[0].Contains("installation of the product failed"), "explain: 11708 of MsiInstaller has its text");
            // The same ID from another provider has no text.
            List<string> other = new List<string>();
            other.Add(Ev("System", "Fabrikam Service Host", "09:46:10", "e", 7038, "Something else."));
            Store st2 = StoryStore(other.ToArray());
            x = Explainer.For(st2, 0, StoryOf(st2, null), null, null);
            Check(x.Means.Count > 0 && x.Means[x.Means.Count - 1] == "LogVice has no text for event 7038 from Fabrikam Service Host.", "explain: the ID needs its provider too (" + string.Join(" | ", x.Means.ToArray()) + ")");
        }

        // Review of 3.4.0: the real text of the device management events, 1641, the clock of the event rows and the event cap.
        static void EvReview()
        {
            string ch = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin";
            string prov = "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider";
            List<string> rows = new List<string>();
            rows.Add(Ev(ch, prov, "09:00:00", "e", 404, "MDM ConfigurationManager: Command failure status. Configuration Source ID: (1A2B3C4D-0000-4000-8000-000000000001), Enrollment Name: (MDMDeviceWithAAD), Provider Name: (Policy), Command Type: (Add: from Replace or Add), CSP URI: (./Device/Vendor/MSFT/Policy/Config/Contoso~Policy~Notes/NotesServer), Result: (The system cannot find the file specified.)."));
            rows.Add(Ev(ch, prov, "09:05:00", "e", 454, "MDM ConfigurationManager: Command failure status. Configuration Source ID: (1A2B3C4D-0000-4000-8000-000000000002), Enrollment Name: (MDMDeviceWithAAD), Provider Name: (Policy), Command Type: (Add: from Replace or Add), CSP URI: (./Vendor/MSFT/Policy/Config/Experience/AllowFabrikamTips), Result: (Unknown Win32 Error code: 0x86000011)."));
            rows.Add(Ev(ch, prov, "09:06:00", "e", 404, "MDM ConfigurationManager: Command failure status. Enrollment Name: (MDMDeviceWithAAD), Provider Name: (NorthwindCsp), Command Type: (Replace), Result: (Access is denied.)."));
            Story s = DxStory(rows);
            Problem a = null, b = null, c = null;
            foreach (Problem p in s.Problems)
            {
                if (p.Id == "policy|./device/vendor/msft/policy/config/contoso~policy~notes/notesserver") a = p;
                if (p.Id == "policy|./vendor/msft/policy/config/experience/allowfabrikamtips") b = p;
                if (p.Id == "policy|northwindcsp") c = p;
            }
            Check(a != null && a.Sentence == "The device management command for ./Device/Vendor/MSFT/Policy/Config/Contoso~Policy~Notes/NotesServer failed with the result: The system cannot find the file specified.", "review: 404 reads CSP URI and Result as Windows writes them (" + (a == null ? StoryDump(s) : a.Sentence) + ")");
            Check(b != null && b.HasCode && b.Code == 0x86000011, "review: 454 in the ConfigurationManager form reads its CSP URI and code (" + (b == null ? StoryDump(s) : b.Sentence) + ")");
            Check(c != null && c.Sentence.StartsWith("A device management command for the NorthwindCsp CSP failed", StringComparison.Ordinal), "review: without a path the CSP's name is used (" + (c == null ? "none" : c.Sentence) + ")");

            // 1641: the installer started the restart; it is not "needs a restart".
            rows = EvTimesheet();
            rows.Add(Ev("Application", "MsiInstaller", "09:46:12", "i", 1033, "Windows Installer installed the product. Product Name: Contoso Timesheet 4.2. Product Version: 4.2.0. Product Language: 1033. Manufacturer: Contoso. Installation success or error status: 1641."));
            Problem t = DxApp1(DxStory(rows), "Contoso Timesheet 4.2");
            Check(t != null && t.Also.Contains("finished and started a restart (status 1641)"), "review: 1641 says that a restart was started (" + (t == null ? "none" : t.Also) + ")");
            Check(EventFacts.Meaning("MsiInstaller", 1033).Contains("1641 means that the installer started a restart"), "review: the text of 1033 tells 3010 and 1641 apart");

            // The logs were written two hours away from this PC's time zone: the event row, read on this PC's clock, still lines up.
            int here = -(int)Math.Round(TimeZoneInfo.Local.GetUtcOffset(StoryDay).TotalMinutes);
            short logB = (short)(here - 120), evB = (short)here;
            rows = EvTimesheet();
            rows.Add(Ev("Application", "MsiInstaller", "07:46:12", "e", 1033, "Windows Installer installed the product. Product Name: Contoso Timesheet 4.2. Product Version: 4.2.0. Installation success or error status: 1603."));
            Store st = EvBiasStore(rows, logB, evB);
            t = DxApp1(StoryOf(st, null), "Contoso Timesheet 4.2");
            Check(t != null && t.Also.Contains("Windows Installer recorded status 1603 for Contoso Timesheet 4.2 at 09:46."), "review: an event row is moved onto the clock of logs from another time zone (" + (t == null ? "none" : t.Also) + ")");
            // The same rows when the logs are in this PC's time zone: nothing is moved, and 07:46 is not the install.
            st = EvBiasStore(rows, evB, evB);
            t = DxApp1(StoryOf(st, null), "Contoso Timesheet 4.2");
            Check(t != null && t.Also.IndexOf("status 1603", StringComparison.Ordinal) < 0, "review: logs in this PC's time zone are not moved (" + (t == null ? "none" : t.Also) + ")");

            // Thousands of DNS timeouts early on do not crowd out a later event.
            rows = new List<string>();
            for (int i = 0; i < 4200; i++)
                rows.Add(Ev("System", "Microsoft-Windows-DNS-Client", "08:" + (i / 100 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (i % 60).ToString("00", CultureInfo.InvariantCulture), "w", 1014, "Name resolution for the name noisy" + (i % 7).ToString(CultureInfo.InvariantCulture) + ".fabrikam.example timed out after none of the configured DNS servers responded."));
            rows.Add(Ev("System", "Service Control Manager", "09:46:10", "e", 7038, "The Contoso Report Service service was unable to log on as CONTOSO\\svc-reports with the currently configured password due to the following error: \r\nLogon failure: bad password."));
            s = DxStory(rows);
            Check(EvFind(s, "service") != null, "review: a later event is read after many earlier ones (" + s.Headline + ")");
            Problem d = EvFind(s, "dns");
            Check(d != null && d.Attempts == 400, "review: at most 400 events of one kind are kept, the newest (" + (d == null ? "none" : d.Attempts.ToString(CultureInfo.InvariantCulture)) + ")");
            Check(s.Verdict == StoryVerdict.Problems && s.Headline.StartsWith("The service Contoso Report Service could not log on", StringComparison.Ordinal), "review: a failed service from the events makes the verdict and the headline (" + s.Headline + ")");
            rows = new List<string>();
            rows.Add(Ev("Application", "MsiInstaller", "08:10:00", "e", 11708, "Product: Northwind Viewer 2.0 -- Installation failed."));
            s = DxStory(rows);
            Check(s.Verdict == StoryVerdict.Problems && s.Headline.StartsWith("Windows Installer recorded that the installation of Northwind Viewer 2.0 failed", StringComparison.Ordinal), "review: 11708 alone makes a problem headline (" + s.Headline + ")");
            rows = new List<string>();
            rows.Add(Ev("Application", "Application Error", "09:00:00", "i", 1000, "Faulting application name: IntuneManagementExtension.exe, version: 1.70.0.0, time stamp: 0x65aa1111\r\nFaulting module name: KERNELBASE.dll, version: 10.0.22631.1\r\nException code: 0xe0434352"));
            s = DxStory(rows);
            Check(s.Verdict == StoryVerdict.Warnings && s.Headline.StartsWith("No failures, but 1 warning: IntuneManagementExtension.exe stopped unexpectedly", StringComparison.Ordinal), "review: a crash from the events is a warning headline (" + s.Headline + ")");
        }

        // Like StoryStore, with the offset of the CMTrace logs and of the event rows.
        static Store EvBiasStore(List<string> rows, short logBias, short evBias)
        {
            Store st = new Store();
            Dictionary<string, LogSource> map = new Dictionary<string, LogSource>();
            foreach (string row in rows)
            {
                string[] f = row.Split(new char[] { '|' }, 6);
                LogSource src;
                if (!map.TryGetValue(f[0], out src))
                {
                    src = new LogSource(f[0], st.Sources.Count);
                    src.Format = f[1];
                    st.Sources.Add(src);
                    map[f[0]] = src;
                }
                src.CurLine++;
                long tt = StoryDay.Add(TimeSpan.Parse(f[3], CultureInfo.InvariantCulture)).Ticks;
                byte sev = f[4] == "e" ? (byte)3 : f[4] == "w" ? (byte)2 : (byte)1;
                st.Add(src, f[5], tt, f[1] == "evt" ? evBias : logBias, sev, st.CompId(f[2]), 101, -1);
            }
            st.BuildOrder();
            return st;
        }
    }
}
