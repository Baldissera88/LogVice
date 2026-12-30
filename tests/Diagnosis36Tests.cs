namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.6: Intune report lines, installer notes, what failed and then worked, installer runs without a failed action,
    // installer causes, script exit codes and update scans. The logs are made up.
    static partial class Program
    {
        const string D36App = "1a2b3c4d-1111-4222-8333-abcdefabcdef";

        static string D36(string log, string format, string time, string level, string message)
        {
            string comp = log.Substring(0, log.IndexOf('.'));
            return log + "|" + format + "|" + (format == "plain" ? "" : comp) + "|" + time + "|" + level + "|" + message;
        }

        static string D36Ime(string time, string message)
        {
            return D36("AppWorkload.log", "cm", time, "i", message);
        }

        static string D36Delta(string time, string id, string delta)
        {
            return D36Ime(time, "[Win32App][ReportingManager] Execution state for app with id: " + id + " has been updated. Report delta: " + delta);
        }

        static string D36Start(string time)
        {
            return D36Ime(time, "[Win32App] ExecManager: processing targeted app (name='Contoso Timesheet 4.2', id='" + D36App + "') with intent=3");
        }

        static string D36State(string was, string now)
        {
            return "{\"EnforcementState\":{\"OldValue\":\"" + was + "\",\"NewValue\":\"" + now + "\"}}";
        }

        static Story D36Story(params string[] rows)
        {
            return StoryOf(StoryStore(rows), null);
        }

        static string D36Msi(string time, string message)
        {
            return D36("ContosoVpn.log", "plain", time, Loader36Level(message), message);
        }

        static string Loader36Level(string m)
        {
            byte s = Parser.Sev(m);
            return s == 3 ? "e" : s == 2 ? "w" : "i";
        }

        static void Diagnosis36Tests()
        {
            D36Reports();
            D36MsiNotes();
            D36Later();
            D36MsiRuns();
            D36Causes();
            D36ScriptCodes();
            D36Scans();
            D36Ticket();
        }

        static void D36Reports()
        {
            string bad = "{\"EnforcementState\":{\"OldValue\":\"InProgress\",\"NewValue\":\"Error\"},\"EnforcementErrorCode\":{\"OldValue\":null,\"NewValue\":-2016345060}}";
            Story s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, bad));
            Check(s.Verdict == StoryVerdict.Problems && s.Headline == "Contoso Timesheet 4.2 installed, but was not detected afterwards.", "3.6: a report of Error with 0x87D1041C is an app that was not detected (" + StoryDump(s) + ")");

            s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, D36State("InProgress", "Failed")));
            Check(s.Verdict == StoryVerdict.Problems && s.Headline == "Contoso Timesheet 4.2 failed to install." && !StoryDump(s).Contains("0x"), "3.6: a report of Failed without a code names no code (" + StoryDump(s) + ")");

            s = D36Story(D36Delta("09:05:00", D36App, D36State("InProgress", "Error")));
            Check(s.Verdict == StoryVerdict.Problems && s.Headline.Contains("app 1a2b3c4d"), "3.6: a report alone tells the failure with the start of the id (" + StoryDump(s) + ")");

            s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, D36State("InProgress", "Error")), D36Delta("09:40:00", D36App, D36State("Error", "Success")));
            Check(s.Verdict != StoryVerdict.Problems && s.Headline.Contains("needed 2 attempts"), "3.6: a later Success for the same id wins (" + StoryDump(s) + ")");

            s = D36Story(D36Delta("09:05:00", D36App, D36State("InProgress", "Error")), D36Delta("09:40:00", "9f8e7d6c-1111-4222-8333-abcdefabcdef", D36State("InProgress", "Success")));
            Check(s.Verdict == StoryVerdict.Problems, "3.6: a Success of another app settles nothing (" + StoryDump(s) + ")");

            s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, D36State("InProgress", "Success")),
                D36Delta("09:05:01", D36App, "{\"ApplicabilityState\":{\"OldValue\":null,\"NewValue\":\"Applicable\"},\"EnforcementErrorCode\":{\"OldValue\":0,\"NewValue\":null}}"));
            Check(s.Verdict == StoryVerdict.Healthy && s.Problems.Count == 0, "3.6: healthy reports say nothing (" + StoryDump(s) + ")");

            s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, "{\"DownloadState\":{\"OldValue\":\"InProgress\",\"NewValue\":\"Error\"}}"));
            Check(s.Verdict == StoryVerdict.Warnings && !s.Headline.Contains("failed to install"), "3.6: another state in Error is not a failed app, and not a fine log (" + StoryDump(s) + ")");

            s = D36Story(D36Start("09:00:00"), D36Delta("09:05:00", D36App, "{\"EnforcementState\":{\"OldValue\":null,\"NewValue\":2009}}"));
            Check(s.Verdict == StoryVerdict.Healthy, "3.6: a state LogVice does not know says nothing (" + StoryDump(s) + ")");
        }

        static void D36MsiNotes()
        {
            Check(Parser.Sev("MSI (s) (B4:20) [09:46:04:000]: Note: 1: 2205 2:  3: Error") == 1, "3.6: an installer note is not an error");
            Check(Parser.Sev("MSI (s) (B4:20) [09:46:04:000]: Error in the note: 1: 2") == 3, "3.6: other installer lines are as before");
            Story s = D36Story(
                D36Msi("09:46:02", "=== Verbose logging started: 12/5/2026  9:46:02  Build type: SHIP UNICODE ==="),
                D36Msi("09:46:04", "MSI (s) (B4:20) [09:46:04:000]: Note: 1: 2228 2:  3: Error 4: SELECT `Message` FROM `Error` WHERE `Error` = 1707"),
                D36Msi("09:46:05", "MSI (s) (B4:20) [09:46:05:000]: DEBUG: Error 2826:  Control BottomLine extends beyond the dialog"),
                D36Msi("09:46:19", "MSI (s) (B4:20) [09:46:19:000]: Product: Contoso VPN -- Installation completed successfully."),
                D36Msi("09:46:20", "MSI (c) (A0:14) [09:46:20:100]: MainEngineThread is returning 0"));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "first", null) == null, "3.6: a log that ended well has no first error (" + StoryDump(s) + ")");
        }

        static void D36Later()
        {
            string policy = "9c8b7a6d-2222-4333-8444-abcdefabcdef", other = "7dbf6411-2222-4333-8444-abcdefabcdef";
            string ime = "IntuneManagementExtension.log|cm|IntuneManagementExtension|";
            string user = "[PowerShell] User Id = 00000000-0000-0000-0000-000000000000, Policy id = ";
            Story s = D36Story(ime + "09:00:20|e|" + user + policy + ", policy result = Failed", ime + "10:00:20|i|" + user + policy + ", policy result = Success");
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "later", "failed at 09:00 and worked at 10:00") != null && StoryFind(s, "policy", null) == null, "3.6: a policy that worked later is one note (" + StoryDump(s) + ")");
            s = D36Story(ime + "09:00:20|e|" + user + policy + ", policy result = Failed", ime + "10:00:20|i|" + user + other + ", policy result = Success");
            Check(s.Verdict == StoryVerdict.Problems, "3.6: another policy that worked settles nothing (" + StoryDump(s) + ")");
            s = D36Story(ime + "09:00:20|i|" + user + policy + ", policy result = Success", ime + "10:00:20|e|" + user + policy + ", policy result = Failed");
            Check(s.Verdict == StoryVerdict.Problems, "3.6: a failure after a success stays a problem (" + StoryDump(s) + ")");

            s = D36Story(D36("AgentExecutor.log", "cm", "09:00:00", "e", "Script Map-Drives.ps1 finished with exit code 1 in 3 seconds."),
                D36("AgentExecutor.log", "cm", "10:00:00", "i", "Script Map-Drives.ps1 finished with exit code 0 in 3 seconds."));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "later", "Script Map-Drives.ps1") != null, "3.6: a script that worked later is one note (" + StoryDump(s) + ")");

            string up = "Update (Site_ABC/SUM_9b3f2a10-1111-4c2d-9f10-aabbccddeeff) Progress: Status = ";
            s = D36Story(D36("UpdatesDeployment.log", "cm", "22:00:00", "e", up + "ciStateError, PercentComplete = 0, Result = 0x800f0922"),
                D36("UpdatesDeployment.log", "cm", "23:00:00", "i", up + "ciStateInstallComplete, PercentComplete = 100, Result = 0x0"));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "later", "A software update") != null, "3.6: an update that installed later is one note (" + StoryDump(s) + ")");
            s = D36Story(D36("UpdatesDeployment.log", "cm", "22:00:00", "e", up + "ciStateError, Result = 0x800f0922"),
                D36("UpdatesDeployment.log", "cm", "23:00:00", "i", up.Replace("9b3f", "1111") + "ciStateInstallComplete, Result = 0x0"));
            Check(s.Verdict == StoryVerdict.Problems, "3.6: another update that installed settles nothing (" + StoryDump(s) + ")");

            string job = "CTM job {6A1B2C3D-0000-4000-8000-123456789ABC} ";
            s = D36Story(D36("CAS.log", "cm", "09:00:00", "e", "Download failed for content CONTOSO100123.3 under context System"),
                D36("ContentTransferManager.log", "cm", "09:00:00", "e", job + "failed to download, error 0x80072ee7"),
                D36("ContentTransferManager.log", "cm", "09:05:00", "i", job + "successfully processed download completion."),
                D36("CAS.log", "cm", "09:05:01", "i", "Download completed for content CONTOSO100123.3 under context System"));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "later", "CONTOSO100123.3") != null && StoryFind(s, "finding", null) == null, "3.6: a download that worked later is one note (" + StoryDump(s) + ")");

            s = D36Story(Enf("10:00:00", "+++ Starting Install enforcement for App DT \"Contoso VPN 5.1\" x", "i"), Enf("10:00:40", "    Process 1 terminated with exitcode: 1603", "i"), Enf("10:00:41", "    Unmatched exit code (1603) is considered an execution failure.", "e"),
                Enf("10:30:00", "+++ Starting Install enforcement for App DT \"Contoso VPN 5.1\" x", "i"), Enf("10:30:40", "    Process 2 terminated with exitcode: 0", "i"), Enf("10:30:41", "    Matched exit code 0 to a Success entry in exit codes table.", "i"));
            Check(!s.ToText().Contains("/l*v"), "3.6: no advice to write a log once the app installed (" + s.ToText() + ")");
        }

        static void D36MsiRuns()
        {
            string started = "=== Verbose logging started: 12/5/2026  9:46:02  Build type: SHIP UNICODE ===";
            foreach (int code in new int[] { 1619, 1625 })
            {
                Story s = D36Story(D36Msi("09:46:02", started), D36Msi("09:46:03", "MSI (c) (A0:14) [09:46:03:000]: MainEngineThread is returning " + code));
                Check(s.Verdict == StoryVerdict.Problems && s.Headline.StartsWith("The install did not start: exit code " + code, StringComparison.Ordinal) && s.Top.Checks.Count == 1, "3.6: " + code + " without a failed action is told (" + StoryDump(s) + ")");
            }
            Story w = D36Story(D36Msi("09:46:02", started), D36Msi("09:46:03", "MSI (c) (A0:14) [09:46:03:000]: Failed to grab execution mutex. System error 258."), D36Msi("09:46:03", "MSI (c) (A0:14) [09:46:03:000]: MainEngineThread is returning 1618"));
            Check(w.Verdict == StoryVerdict.Warnings && StoryFind(w, "msirun", "1618") != null && StoryFind(w, "first", null) == null, "3.6: 1618 is a wait, told once (" + StoryDump(w) + ")");
            foreach (int code in new int[] { 0, 1602, 1641, 3010 })
            {
                Story s = D36Story(D36Msi("09:46:02", started), D36Msi("09:46:03", "MSI (c) (A0:14) [09:46:03:000]: MainEngineThread is returning " + code));
                Check(StoryFind(s, "msirun", null) == null, "3.6: " + code + " is not told as a failed install (" + StoryDump(s) + ")");
            }
        }

        static void D36Causes()
        {
            string[][] cases =
            {
                new string[] { "InstallValidate", "Product: Contoso VPN -- Disk full: Out of disk space -- Volume: 'C:'; required space: 512,000 KB; available space: 100,000 KB.", "Out of disk space -- Volume: 'C:'; required space: 512,000 KB" },
                new string[] { "InstallFiles", "Product: Contoso VPN -- Error 1303. The installer has insufficient privileges to access this directory: C:\\Program Files\\Contoso.", "access this directory: C:\\Program Files\\Contoso." },
                new string[] { "LaunchConditions", "Product: Contoso VPN -- This product requires .NET Framework 4.8.", "The package says: \"This product requires .NET Framework 4.8.\"" }
            };
            foreach (string[] c in cases)
            {
                Story s = D36Story(D36Msi("09:46:05", "Action start 9:46:05: " + c[0] + "."), D36Msi("09:46:06", "MSI (s) (B4:20) [09:46:06:000]: " + c[1]),
                    D36Msi("09:46:08", "Action ended 9:46:08: " + c[0] + ". Return value 3."), D36Msi("09:46:20", "MSI (s) (B4:20) [09:46:20:000]: Product: Contoso VPN -- Installation failed."),
                    D36Msi("09:46:20", "MSI (c) (A0:14) [09:46:20:100]: MainEngineThread is returning 1603"));
                Check(s.Top != null && s.Top.Cause != null && s.Top.Cause.Text.Contains(c[2]), "3.6: the cause under " + c[0] + " quotes the package (" + s.ToText() + ")");
            }
            Story n = D36Story(D36Msi("09:46:05", "Action start 9:46:05: LaunchConditions."), D36Msi("09:46:08", "Action ended 9:46:08: LaunchConditions. Return value 3."),
                D36Msi("09:46:20", "MSI (s) (B4:20) [09:46:20:000]: Product: Contoso VPN -- Installation failed."), D36Msi("09:46:20", "MSI (c) (A0:14) [09:46:20:100]: MainEngineThread is returning 1603"));
            Check(n.Top != null && (n.Top.Cause == null || !n.Top.Cause.Certain), "3.6: without a message of the package no cause is made up (" + n.ToText() + ")");
        }

        static void D36ScriptCodes()
        {
            Store st = StoryStore(D36("AgentExecutor.log", "cm", "09:00:19", "i", "Powershell exit code is 1"));
            Explanation x = Explainer.For(st, 0, StoryOf(st, null), FindingScanner.Scan(st), null);
            Check(x.Codes.Count == 1 && x.Codes[0].StartsWith("exit code 1 (the script's own code", StringComparison.Ordinal) && !x.ToText().Contains("ncorrect function"), "3.6: a script's exit code is its own (" + x.ToText() + ")");
            st = StoryStore(Enf("10:00:00", "    Process 1 terminated with exitcode: 1", "i"));
            x = Explainer.For(st, 0, StoryOf(st, null), FindingScanner.Scan(st), null);
            Check(x.ToText().Contains("ncorrect function"), "3.6: an installer's exit code 1 reads as before (" + x.ToText() + ")");
        }

        static void D36Scans()
        {
            string fail = D36("WUAHandler.log", "cm", "08:00:00", "e", "Scan failed with error = 0x8024402c.");
            Story s = D36Story(fail);
            Check(s.Verdict == StoryVerdict.Warnings && s.ToText().Contains("The update scan failed: 0x8024402C (proxy or server name could not be resolved)") && s.ToText().Contains("WSUS or Windows Update"), "3.6: a failed scan is named (" + s.ToText() + ")");
            s = D36Story(fail, D36("WUAHandler.log", "cm", "09:01:00", "i", "Successfully completed scan."));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "later", "The update scan failed at 08:00 and worked at 09:01.") != null, "3.6: a scan that worked later is one note (" + StoryDump(s) + ")");
            s = D36Story(D36("WUAHandler.log", "cm", "07:00:00", "i", "Successfully completed scan."), fail);
            Check(s.Verdict == StoryVerdict.Warnings, "3.6: a scan that failed last is a warning (" + StoryDump(s) + ")");
        }

        static void D36Ticket()
        {
            Store st = StoryStore(D36("CBS.log", "cbs", "22:05:00", "e", "Failed to process transaction. [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]"));
            FindingsResult f = FindingScanner.Scan(st);
            TicketInput input = new TicketInput();
            input.Store = st;
            input.Rows = new int[] { 0 };
            input.Now = StoryDay;
            input.Version = "0.0";
            input.Story = StoryEngine.Build(st, st.Count, f, null, null);
            input.Findings = f.Items;
            input.Problem = null;
            string t = LogVice.Ticket.Build(input);
            int first = t.IndexOf("Check the free space on the EFI", StringComparison.Ordinal);
            Check(first >= 0 && first == t.LastIndexOf("Check the free space on the EFI", StringComparison.Ordinal) && t.IndexOf("Servicing could not finish", StringComparison.Ordinal) == t.LastIndexOf("Servicing could not finish", StringComparison.Ordinal) && !t.Contains("\r\nFindings\r\n"), "3.6: the ticket says each text once (" + t + ")");
            int a = t.IndexOf("Servicing could not finish", StringComparison.Ordinal);
            Check(a >= 0, "3.6: the ticket keeps what the finding means");

            Story s = D36Story(D36("CBS.log", "cbs", "21:00:00", "i", "Starting."), D36("CBS.log", "cbs", "22:05:00", "e", "Failed to process transaction. [HRESULT = 0x800f0922]"));
            Check(StoryFind(s, "gap", null) != null && !s.ToText().Contains("Nothing was logged"), "3.6: a quiet stretch is left out of a ticket that has a problem (" + s.ToText() + ")");
            s = D36Story(D36("CBS.log", "cbs", "21:00:00", "i", "Starting."), D36("CBS.log", "cbs", "22:05:00", "i", "Done."));
            Check(StoryFind(s, "gap", null) == null || s.ToText().Contains("Nothing was logged"), "3.6: a quiet stretch stays when it is all there is (" + s.ToText() + ")");
        }
    }
}
