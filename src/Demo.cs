namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // Made-up logs for one made-up laptop, CONTOSO-LT0417: about two hours of ConfigMgr client, Intune and
    // Windows servicing activity that tell one story, so every view has something to show. Nothing here is read
    // from this PC. The same seed gives the same lines, so the logs only change with the date.
    public static class Demo
    {
        public const string Computer = "CONTOSO-LT0417";

        public static readonly string[] CmFiles =
        {
            "AppEnforce.log", "AppDiscovery.log", "AppIntentEval.log", "CAS.log",
            "IntuneManagementExtension.log", "AppWorkload.log", "AgentExecutor.log", "smsts.log"
        };

        public const string CbsFile = "CBS.log";
        public const string JsonFile = "contoso-agent.jsonl";

        public static string Folder
        {
            get { return Path.Combine(Path.GetTempPath(), "LogVice-demo"); }
        }

        public const string WindowsFolder = "C:\\Users\\Admin\\AppData\\Local\\Temp\\LogVice-demo";

        // A path as it is shown. In a screenshot run, the demo folder is shown as it would look on Windows.
        public static string Show(string path)
        {
            return Map(path, Program.Options != null && Program.Options.Shot != null, Folder);
        }

        public static string Map(string path, bool shot, string folder)
        {
            if (!shot || string.IsNullOrEmpty(path) || string.IsNullOrEmpty(folder)) return path;
            string f = folder.TrimEnd('/', '\\');
            if (!path.StartsWith(f, StringComparison.Ordinal)) return path;
            string rest = path.Substring(f.Length);
            if (rest.Length > 0 && rest[0] != '/' && rest[0] != '\\') return path;
            return WindowsFolder + rest.Replace('/', '\\');
        }

        // Writes the logs for today into %TEMP%\LogVice-demo and returns every path.
        public static string[] Write()
        {
            return Write(Folder, DateTime.Today);
        }

        // The CMTrace logs only, in the order of CmFiles.
        public static string[] CmPaths(string[] all)
        {
            List<string> list = new List<string>();
            foreach (string f in CmFiles)
                foreach (string p in all)
                    if (string.Equals(Path.GetFileName(p), f, StringComparison.OrdinalIgnoreCase)) list.Add(p);
            return list.ToArray();
        }

        // What Look around and --demo open: the CMTrace logs, the servicing log and the JSON Lines log of the agent, merged by time.
        public static string[] LookAround(string[] all)
        {
            List<string> list = new List<string>(CmPaths(all));
            foreach (string p in all)
                if (string.Equals(Path.GetFileName(p), CbsFile, StringComparison.OrdinalIgnoreCase)) list.Add(p);
            foreach (string p in all)
                if (string.Equals(Path.GetFileName(p), JsonFile, StringComparison.OrdinalIgnoreCase)) list.Add(p);
            return list.ToArray();
        }

        // The two AppEnforce logs of the Compare screenshot: the same install on a PC where it works and on one where it
        // fails with 1603. They are in folders named after the PCs, so the two names differ.
        public static void WriteCompare(string folder, DateTime day, out string works, out string fails)
        {
            works = CompareLog(Path.Combine(folder, "CONTOSO-LT0388"), day.AddDays(-1).AddHours(9).AddMinutes(14), true);
            fails = CompareLog(Path.Combine(folder, "CONTOSO-LT0417"), day.AddHours(10).AddMinutes(41), false);
        }

        static string CompareLog(string dir, DateTime start, bool ok)
        {
            Directory.CreateDirectory(dir);
            string app = "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/Application_5c1e9d0a";
            string pid = ok ? "4312" : "7788";
            string tmp = ok ? "ContosoTimesheet42_5F3A.log" : "ContosoTimesheet42_C91D.log";
            List<string[]> rows = new List<string[]>();
            Action<string, string> add = delegate (string type, string msg) { rows.Add(new string[] { type, msg }); };
            add("1", "Entering ExecutionManager for application Contoso Timesheet 4.2 (" + app + ") and deployment type MSI");
            add("1", "Application Contoso Timesheet 4.2 is required to be installed");
            add("1", "Prepared working directory: C:\\Windows\\CCM\\Cache\\" + "ab12cd34");
            add("1", "Content for Contoso Timesheet 4.2 was found in the cache");
            add("1", "Performing detection of app deployment type Contoso Timesheet 4.2 for system.");
            add("1", "    +++ Application not discovered. [AppDT Id: " + app + "]");
            add("1", "Executing Command line: \"msiexec.exe\" /i \"ContosoTimesheet42.msi\" /qn /norestart /l*v \"C:\\Windows\\Temp\\" + tmp + "\"");
            add("1", "Working directory is C:\\Windows\\CCM\\Cache\\" + "ab12cd34");
            add("1", "Post install behavior is BasedOnExitCode");
            add("1", "Waiting for process " + pid + " to finish");
            if (ok)
            {
                add("1", "Process " + pid + " terminated with exitcode: 0");
                add("1", "Looking for exit code 0 in exit codes table...");
                add("1", "Matched exit code 0 to a Success entry in exit codes table.");
            }
            else
            {
                add("1", "MSI: Installing Contoso Timesheet 4.2 (version 4.2.0)");
                add("3", "Custom action CheckRuntime failed: the .NET desktop runtime 8 is missing");
                add("3", "Process " + pid + " terminated with exitcode: 1603");
                add("1", "Looking for exit code 1603 in exit codes table...");
                add("3", "Unmatched exit code (1603) is considered an execution failure.");
            }
            add("1", "Performing detection of app deployment type Contoso Timesheet 4.2 for system.");
            if (ok) add("1", "    +++ Application discovered. [AppDT Id: " + app + "]");
            else add("1", "    +++ Application not discovered. [AppDT Id: " + app + "]");
            if (ok) add("1", "App enforcement completed (13 seconds) for App DT \"Contoso Timesheet 4.2\" ApplicationDeliveryType - " + app + ", Revision - 3, ContentPath - C:\\Windows\\CCM\\Cache\\ab12cd34, Execution Context - System");
            else add("3", "App enforcement completed (9 seconds) for App DT \"Contoso Timesheet 4.2\" ApplicationDeliveryType - " + app + ", Revision - 3, ContentPath - C:\\Windows\\CCM\\Cache\\ef56ab78, Execution Context - System");
            add("1", "Sending state message: the install of Contoso Timesheet 4.2 " + (ok ? "succeeded" : "failed"));
            StringBuilder sb = new StringBuilder();
            DateTime t = start;
            int n = 0;
            int offset = (int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes;
            string bias = (-offset < 0 ? "-" : "+") + Math.Abs(-offset).ToString("000", CultureInfo.InvariantCulture);
            foreach (string[] r in rows)
            {
                t = t.AddSeconds(r[1].StartsWith("Waiting", StringComparison.Ordinal) ? 1.1 : 0.2 + (n % 3) * 0.7).AddMilliseconds(n * 13);
                if (r[1].StartsWith("MSI: Installing", StringComparison.Ordinal)) t = t.AddSeconds(5);
                else if (r[1].StartsWith("Process", StringComparison.Ordinal) && ok) t = t.AddSeconds(9);
                n++;
                sb.Append("<![LOG[").Append(r[1]).Append("]LOG]!><time=\"")
                  .Append(t.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(bias)
                  .Append("\" date=\"").Append(t.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture))
                  .Append("\" component=\"AppEnforce\" context=\"\" type=\"").Append(r[0])
                  .Append("\" thread=\"").Append(ok ? "4128" : "5096").Append("\" file=\"\">\r\n");
            }
            string path = Path.Combine(dir, "AppEnforce.log");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        public static string[] Write(string folder, DateTime day)
        {
            Directory.CreateDirectory(folder);
            foreach (string old in Directory.GetFiles(folder))
            {
                string n = Path.GetFileName(old);
                if (n.EndsWith(".log", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(old); } catch (Exception) { }
                }
            }
            Maker m = new Maker(day.Date.AddHours(8).AddMinutes(12));
            m.Run();
            List<string> paths = new List<string>();
            foreach (string f in CmFiles) paths.Add(m.SaveCm(folder, f));
            paths.Add(m.SaveCbs(folder));
            paths.Add(m.SaveJson(folder));
            WriteMsi(folder, day);
            return paths.ToArray();
        }

        public const string MsiLogFile = "ContosoTimesheet42_C91D.log";

        // The verbose Windows Installer log of the failed Contoso Timesheet install, as Windows writes it: UTF-16 with a byte order mark.
        // It is not one of the paths that Write returns: Look around does not open it, the diagnosis finds it by its name next to the other logs.
        public static string WriteMsi(string folder, DateTime day)
        {
            Directory.CreateDirectory(folder);
            DateTime d = day.Date;
            string date = d.Month.ToString(CultureInfo.InvariantCulture) + "/" + d.Day.ToString(CultureInfo.InvariantCulture) + "/" + d.Year.ToString(CultureInfo.InvariantCulture);
            string pc = "{5C1E9D0A-2B3C-4D5E-8F90-A1B2C3D4E5F6}";
            List<string> lines = new List<string>();
            lines.Add("=== Verbose logging started: " + date + "  9:46:02  Build type: SHIP UNICODE 5.00.10011.00  Calling process: C:\\Windows\\system32\\msiexec.exe ===");
            lines.Add("******* Product: C:\\Windows\\ccmcache\\4f\\ContosoTimesheet42.msi");
            lines.Add("Property(S): ProductCode = " + pc);
            string[] actions = { "AppSearch", "LaunchConditions", "ValidateProductID", "CostInitialize", "FileCost", "CostFinalize", "InstallValidate", "InstallInitialize", "ProcessComponents", "UnpublishFeatures", "RemoveRegistryValues", "RemoveFiles", "RemoveFolders", "CreateFolders", "MoveFiles", "InstallFiles", "PatchFiles", "DuplicateFiles", "WriteRegistryValues" };
            int n = 0;
            while (lines.Count < 2112)
            {
                string a = actions[n % actions.Length];
                int sec = 3 + n * 4 / 2112;
                string tm = "09:46:0" + sec.ToString(CultureInfo.InvariantCulture) + ":" + ((n * 37) % 1000).ToString("000", CultureInfo.InvariantCulture);
                switch (n % 4)
                {
                    case 0: lines.Add("MSI (s) (A8:5C) [" + tm + "]: Doing action: " + a); break;
                    case 1: lines.Add("Property(S): " + a + "Done = 1"); break;
                    case 2: lines.Add("Action ended " + tm.Substring(1, 7) + ": " + a + ". Return value 1."); break;
                    default: lines.Add("MSI (s) (A8:5C) [" + tm + "]: Note: 1: 2205 2:  3: " + a); break;
                }
                n++;
            }
            lines.Add("Action start 9:46:07: CheckRuntime.");
            lines.Add("CustomAction CheckRuntime returned actual error code 1603 (note this may not be 100% accurate if translation happened inside sandbox)");
            lines.Add("MSI (s) (A8:5C) [09:46:08:120]: Product: Contoso Timesheet 4.2 -- Error 1722. There is a problem with this Windows Installer package. A program run as part of the setup did not finish as expected. Contact your support personnel or package vendor.  Action CheckRuntime, location: C:\\Windows\\Installer\\MSI8F2A.tmp, command: /check net8");
            lines.Add("Action ended 9:46:08: CheckRuntime. Return value 3.");
            lines.Add("Action ended 9:46:09: INSTALL. Return value 3.");
            lines.Add("MSI (s) (A8:5C) [09:46:10:003]: Product: Contoso Timesheet 4.2 -- Installation failed.");
            lines.Add("MSI (s) (A8:5C) [09:46:10:010]: MainEngineThread is returning 1603");
            lines.Add("=== Verbose logging stopped: " + date + "  9:46:10 ===");
            StringBuilder sb = new StringBuilder();
            foreach (string l in lines) sb.Append(l).Append("\r\n");
            string path = Path.Combine(folder, MsiLogFile);
            byte[] body = new UnicodeEncoding(false, false).GetBytes(sb.ToString());
            byte[] all = new byte[body.Length + 2];
            all[0] = 0xFF; all[1] = 0xFE;
            Array.Copy(body, 0, all, 2, body.Length);
            File.WriteAllBytes(path, all);
            try { File.SetLastWriteTime(path, d.AddHours(9).AddMinutes(46).AddSeconds(12)); } catch (Exception) { }
            return path;
        }

        // A task sequence log that fails at the step Install Contoso Timesheet with 1603: smsts.log in the folder. Returns the path.
        public static string WriteTs(string folder)
        {
            return WriteTs(folder, DateTime.Today);
        }

        public static string WriteTs(string folder, DateTime day)
        {
            Directory.CreateDirectory(folder);
            DateTime start = day.Date.AddHours(9).AddMinutes(53);
            StringBuilder sb = new StringBuilder();
            Action<DateTime, int, string> add = delegate (DateTime t, int type, string msg) { sb.Append(CmLine(t, "TSManager", 2916, type, msg)); };
            add(start, 1, "Executing task sequence \"Contoso Standard Laptop 2026\" (package PS100020, deployment PS120004)");
            add(start.AddSeconds(1), 1, "Computer name: " + Computer);
            string[] steps = { "Apply Operating System", "Apply Network Settings" };
            double[] at = { 60, 960 };
            for (int i = 0; i < steps.Length; i++)
            {
                DateTime t = start.AddSeconds(at[i]);
                add(t, 1, "Start executing the action \"" + steps[i] + "\" (" + (i + 1) + " of 3)");
                add(t.AddSeconds(1), 1, "Executing command line: \"C:\\_SMSTaskSequence\\Packages\\PS100020\\Run.exe\" \"" + steps[i] + "\"");
                for (int k = 0; k < 12; k++) add(t.AddSeconds(5 + k * (i == 0 ? 70 : 4)), 1, "Step progress: " + (k + 1) + " of 12 parts done");
                add(t.AddSeconds(i == 0 ? 900 : 55), 1, "Successfully completed the action \"" + steps[i] + "\" with the exit code 0");
            }
            DateTime s3 = start.AddMinutes(37).AddSeconds(48);
            add(s3, 1, "Start executing an instruction. Instruction name: Install Contoso Timesheet. Instruction pointer: 42");
            add(s3.AddSeconds(0.2), 1, "Set a global environment variable _SMSTSCurrentActionName=Install Contoso Timesheet");
            add(s3.AddSeconds(1), 1, "Executing command line: smsswd.exe /run:PS100113 msiexec /i ContosoTimesheet42.msi /qn /l*v C:\\Windows\\Temp\\CTS42.log with options (0, 4)");
            add(s3.AddSeconds(2), 1, "Waiting for the program to finish. Content: C:\\_SMSTaskSequence\\Packages\\PS100113");
            add(s3.AddSeconds(14), 2, "The installer reported progress, then went quiet for 12 seconds");
            add(s3.AddSeconds(31), 1, "Process completed with exit code 1603");
            add(s3.AddSeconds(31.2), 3, "Failed to run the action: Install Contoso Timesheet. Fatal error during installation. (Error: 00000643; Source: Windows)");
            string path = Path.Combine(folder, "smsts.log");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        // Servicing, task sequence and Setup logs of a PC over two years, for the pictures of What happened.
        public static string[] TwoYears(string folder)
        {
            Directory.CreateDirectory(folder);
            StringBuilder persist = new StringBuilder(), cbs = new StringBuilder(), act = new StringBuilder(), err = new StringBuilder();
            Action<StringBuilder, DateTime, string, string, string> line = delegate (StringBuilder sb, DateTime t, string level, string comp, string msg)
            {
                sb.Append(t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(", ").Append(level.PadRight(20)).Append(comp.PadRight(7)).Append(msg).Append("\r\n");
            };

            // Setup on 5 February 2026.
            DateTime s = new DateTime(2026, 2, 5, 8, 57, 0);
            for (int k = 0; k < 40; k++) line(act, s.AddSeconds(k * 27), "Info", "MOUPG", "Processing setup object " + (k + 1) + " of 40");
            for (int k = 0; k < 4; k++)
            {
                line(act, s.AddMinutes(2 + k * 6), "Error", "SP", "Failed to read a setting. Status = 0xC000000D");
                line(err, s.AddMinutes(2 + k * 6), "Error", "SP", "Failed to read a setting. Status = 0xC000000D");
            }
            line(err, s.AddMinutes(19), "Error", "CSI", "Failed to open the file of the Contoso VPN filter driver.");

            // Servicing of the same day, an update that failed and one that was tried again.
            DateTime u = new DateTime(2026, 2, 5, 9, 12, 0);
            line(persist, u, "Info", "CBS", "Exec: Processing package KB5099004 (Update for Windows 11).");
            line(persist, u.AddMinutes(2), "Error", "CBS", "Failed to install package KB5099004 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]");
            line(persist, u.AddMinutes(3), "Info", "CBS", "Exec: Processing package KB5049981.");
            line(persist, u.AddMinutes(4), "Error", "CBS", "Failed to install package KB5049981 [HRESULT = 0x800f0831 - CBS_E_STORE_CORRUPTION]");
            line(persist, u.AddMinutes(9), "Info", "CBS", "Exec: The package KB5049981 is installed.");

            // November: two updates fail the same way; forced absent packages; codes that repeat.
            DateTime n = new DateTime(2026, 11, 20, 8, 4, 30);
            line(persist, n, "Info", "CBS", "Exec: Processing package KB5099002.");
            line(persist, n.AddSeconds(8), "Info", "CBS", "Plan: Package: Shared-4C2A9C01~31bf3856ad364e35~amd64~~10.0.22621.7641, current: Installed, pending: Default, start: Installed, applicable: Installed");
            foreach (string p in new string[] { "Microsoft-OneCore-DirectX-Database-FOD-Package", "Microsoft-Windows-Kernel-LA57-FoD-Package" })
            {
                line(persist, n.AddSeconds(8), "Info", "CBS", "Missing Current State value for package: " + p + "~31bf3856ad364e35~amd64~~10.0.22621.1, force absent so at least it can be re-installed");
                line(persist, n.AddSeconds(8), "Error", "CBS", "Failed to get visibility for package: " + p + "~31bf3856ad364e35~amd64~~10.0.22621.1 [HRESULT = 0x80070490 - ERROR_NOT_FOUND]");
            }
            line(persist, n.AddSeconds(9), "Info", "CBS", "Package Format: PSFX");
            line(persist, n.AddMinutes(1), "Error", "CBS", "Failed to install package KB5099002 [HRESULT = 0x80070490 - ERROR_NOT_FOUND]");
            line(persist, n.AddMinutes(2), "Error", "CBS", "Failed to install package KB5099003 [HRESULT = 0x80070490 - ERROR_NOT_FOUND]");
            for (int k = 0; k < 6; k++) line(persist, n.AddMinutes(3 + k), "Warning", "CSI", "Provider returned 0x83750009 for a manifest.");
            line(persist, new DateTime(2026, 11, 20, 8, 15, 0), "Error", "CBS", "Applicability of KB5050021 could not be evaluated, it failed with 0x800f0831");
            for (int k = 0; k < 6; k++) line(persist, new DateTime(2026, 12, 3, 10, 3, 0).AddDays(k * 2.8), "Warning", "CBS", "Could not read a session file. [HRESULT = 0xd000003a]");
            DateTime c = new DateTime(2026, 12, 22, 9, 5, 0);
            for (int k = 0; k < 60; k++) line(cbs, c.AddSeconds(k * 3), "Info", "CBS", k % 2 == 0 ? "CBS Engine already deactivated" : "CbsCoreFinalize: PackageTrackerFinalize");

            List<string> paths = new List<string>();
            paths.Add(Text(folder, "CBS.log", cbs));
            paths.Add(Text(folder, "CbsPersist_20261214081500.log", persist));
            paths.Add(Text(folder, "setupact.log", act));
            paths.Add(Text(folder, "setuperr.log", err));
            // Three task sequences: one finished, one failed, and one in February that finished although codes repeated.
            paths.Add(Text(folder, "smsts-20251203-101500.log", TsRun(new DateTime(2025, 12, 1, 14, 17, 49), 0)));
            paths.Add(Text(folder, "smsts-20251203-221500.log", TsRun(new DateTime(2025, 12, 1, 22, 40, 0), 1)));
            paths.Add(Text(folder, "smsts.log", TsRun(new DateTime(2026, 2, 5, 9, 18, 0), 2)));
            return paths.ToArray();
        }

        static string Text(string folder, string name, StringBuilder sb)
        {
            string path = Path.Combine(folder, name);
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return path;
        }

        static StringBuilder TsRun(DateTime t, int how)
        {
            StringBuilder sb = new StringBuilder();
            string[] steps = { "Partition Disk", "Apply Operating System", "Install Contoso VPN", "Setup Windows and Configuration Manager" };
            for (int i = 0; i < steps.Length; i++)
            {
                DateTime at = t.AddMinutes(i * 2);
                sb.Append(CmLine(at, "TSManager", 2916, 1, "Start executing an instruction. Instruction name: " + steps[i] + ". Instruction pointer: " + i));
                if (how == 2 && i == 1)
                {
                    for (int k = 0; k < 9; k++) sb.Append(CmLine(at.AddSeconds(5 + k), "OSDSetup", 100, 2, "Query returned 0x80041002"));
                    for (int k = 0; k < 11; k++) sb.Append(CmLine(at.AddSeconds(20 + k), "TSManager", 100, 2, "Could not start the service (0x80070422)"));
                }
                if (how == 1 && i == 2)
                {
                    sb.Append(CmLine(at.AddSeconds(40), "TSManager", 2916, 3, "Failed to run the action: " + steps[i] + ". Fatal error during installation. (Error: 00000643; Source: Windows)"));
                    return sb;
                }
                sb.Append(CmLine(at.AddSeconds(90), "TSManager", 2916, 1, "Successfully completed the action (" + steps[i] + ") with the exit win32 code 0"));
            }
            sb.Append(CmLine(t.AddMinutes(8), "TSManager", 2916, 1, "Task sequence completed 0x00000000"));
            return sb;
        }

        static string CmLine(DateTime t, string comp, int thread, int type, string msg)
        {
            return "<![LOG[" + msg + "]LOG]!><time=\"" + t.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + BiasText(t) + "\" date=\"" + t.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture)
                + "\" component=\"" + comp + "\" context=\"\" type=\"" + type + "\" thread=\"" + thread + "\" file=\"\">\r\n";
        }

        static string BiasText(DateTime t)
        {
            int offset = (int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes;
            int b = -offset;
            return (b < 0 ? "-" : "+") + Math.Abs(b).ToString("000", CultureInfo.InvariantCulture);
        }

        // Four logs in which nothing went wrong, from 08:58 to 10:42: 12 apps installed and 2 Windows updates. Returns the paths.
        public static string[] Healthy(string folder, DateTime day)
        {
            Directory.CreateDirectory(folder);
            DateTime d = day.Date;
            string scope = "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B";
            string[] names =
            {
                "Contoso Base Tools 1.0", "Fabrikam PDF Viewer 3.1", "Northwind Reporter 12.0", "Woodgrove Printer Driver 2.5", "Contoso Expenses 2.0",
                "Fabrikam Font Pack 1.8", "Contoso Edge Settings 4.0", "Woodgrove Badge Reader 3.3", "Northwind Mail Plugin 1.4", "Contoso Teams Add-in 3.1"
            };
            StringBuilder enf = new StringBuilder();
            StringBuilder disc = new StringBuilder();
            for (int i = 0; i < names.Length; i++)
            {
                DateTime t = d.AddHours(8).AddMinutes(58 + i * 9);
                string id = scope + "/DeploymentType_" + (0x1000 + i).ToString("x", CultureInfo.InvariantCulture) + "a-4b5c-4d6e-8f70-91a2b3c4d5e6";
                string pid = (3100 + i * 17).ToString(CultureInfo.InvariantCulture);
                enf.Append(CmLine(t, "AppEnforce", 4128, 1, "+++ Starting Install enforcement for App DT \"" + names[i] + "\" ApplicationDeliveryType - " + id + ", Revision - 3, ContentPath - C:\\Windows\\ccmcache\\" + (20 + i) + ", Execution Context - System"));
                enf.Append(CmLine(t.AddSeconds(1), "AppEnforce", 4128, 1, "    Command line: msiexec /i \"" + names[i].Replace(" ", "").Replace(".", "") + ".msi\" /qn /norestart"));
                enf.Append(CmLine(t.AddSeconds(30), "AppEnforce", 4128, 1, "    Process " + pid + " terminated with exitcode: 0"));
                enf.Append(CmLine(t.AddSeconds(30.2), "AppEnforce", 4128, 1, "    Matched exit code 0 to a Success entry in exit codes table."));
                enf.Append(CmLine(t.AddSeconds(31), "AppEnforce", 4128, 1, "+++ Discovered application [AppDT Id: " + id + ", Revision: 3]"));
                enf.Append(CmLine(t.AddSeconds(31.5), "AppEnforce", 4128, 1, "++++++ App enforcement completed (31 seconds) for App DT \"" + names[i] + "\" [" + id + "], Revision: 3, User SID: ] ++++++"));
                disc.Append(CmLine(t.AddSeconds(31), "AppDiscovery", 4128, 1, "+++ Discovered application [AppDT Id: " + id + ", Revision: 3]"));
            }
            StringBuilder ime = new StringBuilder();
            string[] intune = { "Fabrikam Compliance Agent 2.2", "Woodgrove Camera Driver 7.0" };
            string[] ids = { "5a1b2c3d-4e5f-4a6b-8c7d-9e0f1a2b3c4d", "6b2c3d4e-5f60-4b7c-9d8e-0f1a2b3c4d5e" };
            for (int i = 0; i < intune.Length; i++)
            {
                DateTime t = d.AddHours(10).AddMinutes(26 + i * 8);
                ime.Append(CmLine(t, "IntuneManagementExtension", 7120, 1, "[Win32App][V3Processor] Processing app " + ids[i] + " (" + intune[i] + "), intent Required"));
                ime.Append(CmLine(t.AddSeconds(4), "IntuneManagementExtension", 7120, 1, "[Win32App][Installer] Running: \"C:\\Windows\\IMECache\\" + ids[i] + "_1\\setup.exe\" /quiet /norestart"));
                ime.Append(CmLine(t.AddSeconds(25), "IntuneManagementExtension", 7120, 1, "[Win32App][Installer] Process exited with code 0. This code means success."));
                ime.Append(CmLine(t.AddSeconds(26), "IntuneManagementExtension", 7120, 1, "[Win32App][Detection] Detection after install: the app is detected (file exists: C:\\Program Files\\" + intune[i].Split(' ')[0] + "\\setup.exe)"));
                ime.Append(CmLine(t.AddSeconds(26.5), "IntuneManagementExtension", 7120, 1, "[Win32App][ReportingManager] Reporting app " + ids[i] + " as Installed"));
            }
            ime.Append(CmLine(d.AddHours(10).AddMinutes(42), "IntuneManagementExtension", 7120, 1, "[StatusService] Check-in finished, next check-in in 30 minutes"));
            StringBuilder cbs = new StringBuilder();
            string[] kbs = { "KB5098001", "KB5098114" };
            for (int i = 0; i < kbs.Length; i++)
            {
                DateTime t = d.AddHours(9).AddMinutes(30 + i * 40);
                cbs.Append(t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(", Info                  CBS    Exec: Processing package ").Append(kbs[i]).Append(" (2026-11 Update for Windows 11 24H2).\r\n");
                cbs.Append(t.AddSeconds(95).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(", Info                  CBS    Exec: The package ").Append(kbs[i]).Append(" is installed. Reboot required: no\r\n");
            }
            List<string> paths = new List<string>();
            string[] files = { "AppEnforce.log", "AppDiscovery.log", "IntuneManagementExtension.log", "CBS.log" };
            string[] texts = { enf.ToString(), disc.ToString(), ime.ToString(), cbs.ToString() };
            for (int i = 0; i < files.Length; i++)
            {
                string path = Path.Combine(folder, files[i]);
                File.WriteAllText(path, texts[i], new UTF8Encoding(false));
                paths.Add(path);
            }
            return paths.ToArray();
        }

        sealed class Entry
        {
            public DateTime T;
            public int Seq;
            public string Comp;
            public int Thread, Type;
            public string Msg;
        }

        sealed class App
        {
            public string Name, Version, Dt, Content, Pkg;
            public string Scope = "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B";

            public string Id { get { return Scope + "/DeploymentType_" + Dt; } }
        }

        sealed class Maker
        {
            readonly DateTime start;
            readonly Random rnd = new Random(417);
            readonly Dictionary<string, List<Entry>> files = new Dictionary<string, List<Entry>>();
            readonly List<Entry> jsonEntries = new List<Entry>();
            int seq;

            readonly App fabrikam = new App { Name = "Fabrikam PDF Viewer 3.1", Version = "3.1.0", Dt = "5c1d2e3f-4a5b-4c6d-8e7f-9a0b1c2d3e4f", Content = "Content_0a7e9c11-52d4-4b8a-9f36-1d2c3b4a5e6f", Pkg = "PS100112" };
            readonly App timesheet = new App { Name = "Contoso Timesheet 4.2", Version = "4.2.1", Dt = "6d2e3f4a-5b6c-4d7e-8f90-a1b2c3d4e5f6", Content = "Content_1b8fad22-63e5-4c9b-8a47-2e3d4c5b6f70", Pkg = "PS100113" };
            readonly App reporter = new App { Name = "Northwind Reporter 12.0", Version = "12.0.4", Dt = "7e3f4a5b-6c7d-4e8f-9a01-b2c3d4e5f607", Content = "Content_2c90be33-74f6-4daf-9b58-3f4e5d6c7a81", Pkg = "PS100114" };
            readonly App printer = new App { Name = "Woodgrove Printer Driver 2.5", Version = "2.5.0", Dt = "8f4a5b6c-7d8e-4f90-8b12-c3d4e5f60718", Content = "Content_3da1cf44-8507-4eb0-8c69-4a5f6e7d8b92", Pkg = "PS100115" };
            readonly App expenses = new App { Name = "Contoso Expenses 2.0", Version = "2.0.3", Dt = "9a5b6c7d-8e9f-4a01-9c23-d4e5f6071829", Content = "Content_4eb2d055-9618-4fc1-9d7a-5b6a7f8e9ca3", Pkg = "PS100116" };
            readonly App fonts = new App { Name = "Fabrikam Font Pack", Version = "1.8.0", Dt = "ab6c7d8e-9fa0-4b12-8d34-e5f607182930", Content = "Content_5fc3e166-a729-40d2-8e8b-6c7b8a9fadb4", Pkg = "PS100117" };
            readonly App badge = new App { Name = "Woodgrove Badge Reader", Version = "3.3.2", Dt = "bc7d8e9f-a0b1-4c23-9e45-f60718293a41", Content = "Content_60d4f277-b83a-41e3-9f9c-7d8c9bab0ec5", Pkg = "PS100118" };
            readonly App notesCm = new App { Name = "Northwind Notes 2.1", Version = "2.1.0", Dt = "cd8e9fa0-b1c2-4d34-8f56-0718293a4b52", Content = "Content_71e50388-c94b-42f4-8aad-8e9dacbc1fd6", Pkg = "PS100119" };

            public Maker(DateTime start)
            {
                this.start = start;
            }

            DateTime At(double s)
            {
                return start.AddMilliseconds(Math.Round(s * 1000.0));
            }

            void Cm(string file, double s, string comp, int thread, int type, string msg)
            {
                Add(file, At(s), comp, thread, type, msg);
            }

            void Add(string file, DateTime t, string comp, int thread, int type, string msg)
            {
                List<Entry> l;
                if (!files.TryGetValue(file, out l))
                {
                    l = new List<Entry>();
                    files[file] = l;
                }
                Entry e = new Entry();
                e.T = t;
                e.Seq = seq++;
                e.Comp = comp;
                e.Thread = thread;
                e.Type = type;
                e.Msg = msg;
                l.Add(e);
            }

            double Jitter(double max)
            {
                return rnd.NextDouble() * max;
            }

            string Guid(int n)
            {
                byte[] b = new byte[16];
                rnd.NextBytes(b);
                b[0] = (byte)n;
                b[7] = (byte)((b[7] & 0x0F) | 0x40);
                b[8] = (byte)((b[8] & 0x3F) | 0x80);
                return new System.Guid(b).ToString();
            }

            // Nothing was logged for 36 minutes: the device was asleep. The stories sit before and after it.
            void DropGap()
            {
                DateTime from = At(2700.5), to = At(4859.5);
                Predicate<Entry> inside = delegate (Entry e) { return e.T >= from && e.T <= to; };
                foreach (List<Entry> l in files.Values) l.RemoveAll(inside);
                jsonEntries.RemoveAll(inside);
            }

            public void Run()
            {
                TaskSequence();
                Fabrikam();
                Timesheet();
                Reporter();
                Printer();
                EvalCycles();
                IntuneSync();
                IntuneApps();
                Scripts();
                Servicing();
                Agent();
                DropGap();
            }

            // ---------- ConfigMgr client ----------

            void Enforce(App a, double s, int exitCode, bool detectFails, string tag)
            {
                Enforce(a, s, exitCode, detectFails, tag, null);
            }

            void Enforce(App a, double s, int exitCode, bool detectFails, string tag, string msiLog)
            {
                const string f = "AppEnforce.log";
                const string c = "AppEnforce";
                int th = 4128;
                bool exe = a == reporter;
                string logArg = msiLog == null ? "" : " /l*v \"C:\\Windows\\Temp\\" + msiLog + "\"";
                string cmd = exe ? "\"" + "setup.exe" + "\" /S /norestart" : "msiexec /i \"" + a.Name.Replace(" ", "").Replace(".", "") + ".msi\" /qn /norestart" + logArg;
                string full = exe ? "\"C:\\Windows\\ccmcache\\" + a.Pkg.Substring(5) + "\\setup.exe\" /S /norestart" : "\"C:\\Windows\\system32\\msiexec.exe\" /i \"" + a.Name.Replace(" ", "").Replace(".", "") + ".msi\" /qn /norestart" + logArg;
                int secs = 18 + rnd.Next(30);
                string desc = "App DT \"" + a.Name + "\" ApplicationDeliveryType - " + a.Id + ", Revision - " + (2 + rnd.Next(3)) + ", ContentPath - C:\\Windows\\ccmcache\\" + a.Pkg.Substring(5) + ", Execution Context - System";
                double t = s;
                Cm(f, t, c, th, 1, "+++ Starting Install enforcement for " + desc);
                Cm(f, t += 0.1, c, th, 1, "    A user is not logged on to the system.");
                Cm(f, t += 0.2, c, th, 1, "    Performing detection of app deployment type " + a.Name + "(" + a.Id + ", revision 3) for system.");
                Cm(f, t += 0.6, c, th, 1, "+++ Application not discovered. [AppDT Id: " + a.Id + ", Revision: 3]");
                Cm(f, t += 0.1, c, th, 1, "    App enforcement environment:");
                Cm(f, t += 0.0, c, th, 1, "\tContext: Machine\r\n\tCommand line: " + cmd + "\r\n\tAllow user interaction: No\r\n\tUI mode: 1\r\n\tSession Id: 4294967295\r\n\tContent path: C:\\Windows\\ccmcache\\" + a.Pkg.Substring(5) + "\r\n\tWorking directory: ");
                Cm(f, t += 0.3, c, th, 1, "    Prepared working directory: C:\\Windows\\ccmcache\\" + a.Pkg.Substring(5));
                Cm(f, t += 0.1, c, th, 1, "    Prepared command line: " + full);
                Cm(f, t += 0.4, c, th, 1, "    Valid MSI exit codes: " + (exe ? "(not an MSI)" : "0, 1707, 3010, 1641"));
                int pid = 3000 + rnd.Next(5000);
                Cm(f, t += 0.5, c, th, 1, "    Process " + pid + " created for the command line.");
                t += secs;
                Cm(f, t, c, th, 1, "    Process " + pid + " terminated with exitcode: " + exitCode);
                double ended = t;
                Cm(f, t += 0.2, c, th, 1, "    Looking for exit code " + exitCode + " in exit codes table...");
                if (exitCode == 0)
                {
                    Cm(f, t += 0.1, c, th, 1, "    Matched exit code 0 to a Success entry in exit codes table.");
                }
                else
                {
                    Cm(f, t += 0.1, c, th, 3, "    Unmatched exit code (" + exitCode + ") is considered an execution failure.");
                }
                if (exitCode == 0)
                {
                    if (detectFails)
                    {
                        Cm(f, t += 0.5, c, th, 1, "    Performing detection of app deployment type " + a.Name + "(" + a.Id + ", revision 3) for system.");
                        Cm(f, t += 0.6, c, th, 3, "+++ Application not discovered after installation. Detection rule not satisfied. [AppDT Id: " + a.Id + ", Revision: 3]");
                        Cm(f, t += 0.1, c, th, 3, "    Post-install detection failed. Reporting error 0x87D00324 (Application not detected after installation).");
                    }
                    else
                    {
                        Cm(f, t += 0.5, c, th, 1, "    Performing detection of app deployment type " + a.Name + "(" + a.Id + ", revision 3) for system.");
                        Cm(f, t += 0.6, c, th, 1, "+++ Discovered application [AppDT Id: " + a.Id + ", Revision: 3]");
                    }
                }
                else
                {
                    Cm(f, t += 0.2, c, th, 2, "    Install of " + a.Name + " failed. The next attempt is " + (tag ?? "in 60 minutes") + ".");
                }
                Cm(f, t += 0.2, c, th, detectFails || exitCode != 0 ? 2 : 1, "++++++ App enforcement completed (" + secs + " seconds) for App DT \"" + a.Name + "\" [" + a.Id + "], Revision: 3, User SID: ] ++++++");

                // The same run as the evaluation and discovery logs see it.
                Cm("AppIntentEval.log", s - 0.4, "AppIntentEval", 4128, 1, a.Id + ".3 :- Current State = NotInstalled, Applicable = Applicable, ResolvedState = Available, Wanted = Installed");
                string after = exitCode != 0 ? "Failed" : detectFails ? "Failed" : "Installed";
                Cm("AppIntentEval.log", t + 0.3, "AppIntentEval", 4128, exitCode != 0 || detectFails ? 3 : 1, a.Id + ".3 :- Current State = " + after + ", Applicable = Applicable, ResolvedState = " + (exitCode != 0 || detectFails ? "Failed" : "Installed") + ", Wanted = Installed");
                Cm("AppDiscovery.log", s + 0.3, "AppDiscovery", 4128, 1, "Entering ExecQueryAsync for " + a.Id + ".3");
                Cm("AppDiscovery.log", s + 0.9, "AppDiscovery", 4128, 1, "+++ Application not discovered. [AppDT Id: " + a.Id + ", Revision: 3]");
                Cm("AppDiscovery.log", ended + 1.2, "AppDiscovery", 4128, detectFails ? 3 : 1, detectFails ? "+++ Application not discovered. [AppDT Id: " + a.Id + ", Revision: 3] (0x87D00324)" : exitCode != 0 ? "+++ Application not discovered. [AppDT Id: " + a.Id + ", Revision: 3]" : "+++ Discovered application [AppDT Id: " + a.Id + ", Revision: 3]");
            }

            void Content(App a, double s, bool retry)
            {
                const string f = "CAS.log";
                const string c = "ContentAccess";
                int th = 2216;
                string loc = "http://dp01.contoso.example/SMS_DP_SMSPKG$/" + a.Content.Substring(8) + ".1";
                Cm(f, s, c, th, 1, "Requesting locations synchronously for content " + a.Content + ".1 with priority Foreground");
                Cm(f, s + 0.4, c, th, 1, "Download started for content " + a.Content + ".1");
                Cm(f, s + 0.9, c, th, 1, "Location update from CTM for content " + a.Content + ".1");
                double t = s + 3;
                if (retry)
                {
                    Cm(f, t, c, th, 2, "Download of content " + a.Content + ".1 from " + loc + " failed with error 0x80072EE7 (the server name or address could not be resolved).");
                    Cm(f, t + 0.2, c, th, 2, "Content " + a.Content + ".1 will be retried in 2 minutes. Attempt 1 of 3.");
                    t += 122;
                    Cm(f, t, c, th, 1, "Retrying download of content " + a.Content + ".1");
                    Cm(f, t + 0.5, c, th, 3, "Download of content " + a.Content + ".1 failed again with error 0x80072EE7 on distribution point dp01.contoso.example.");
                    Cm(f, t + 0.8, c, th, 1, "Trying the next distribution point: dp02.contoso.example");
                    // The name server stays unreachable for a short while: the same error comes back a few times.
                    for (int k = 0; k < 5; k++)
                        Cm(f, t + 2.5 + k * 9, c, th, 2, "Request to dp0" + (1 + k % 2) + ".contoso.example for content " + a.Content + ".1 failed with error 0x80072EE7 (the server name or address could not be resolved). Attempt " + (k + 3) + ".");
                    t += 50;
                }
                int parts = 4 + rnd.Next(3);
                for (int i = 1; i <= parts; i++)
                {
                    Cm(f, t + i * 3.2, c, th, 1, "Content " + a.Content + ".1 download progress: " + (i * 100 / parts) + "% (" + (i * 100 / parts * 3) + " MB of 300 MB)");
                }
                Cm(f, t + parts * 3.2 + 1, c, th, 1, "Download completed for content " + a.Content + ".1");
                Cm(f, t + parts * 3.2 + 1.4, c, th, 1, "Content " + a.Content + ".1 is available in cache C:\\Windows\\ccmcache\\" + a.Pkg.Substring(5));
            }

            void Fabrikam()
            {
                Cm("AppIntentEval.log", 1398, "AppIntentEval", 4128, 1, "Policy for " + fabrikam.Id + " arrived, revision 3.");
                Content(fabrikam, 1400, true);
                Enforce(fabrikam, 1565, 0, false, null);
            }

            void Timesheet()
            {
                Content(timesheet, 5290, false);
                Enforce(timesheet, 5340, 1603, false, "in 5 minutes", "ContosoTimesheet42_A07E.log");
                Cm("AppIntentEval.log", 5420, "AppIntentEval", 4128, 2, timesheet.Id + ".3 :- Retry scheduled, attempt 2 of 3 in 5 minutes");
                Cm("AppEnforce.log", 5630, "AppEnforce", 4128, 1, "Retry timer elapsed for " + timesheet.Name);
                Enforce(timesheet, 5640, 1603, false, "in 4 hours", "ContosoTimesheet42_C91D.log");
            }

            void Reporter()
            {
                Content(reporter, 2300, false);
                Enforce(reporter, 2360, 0, false, null);
                Content(expenses, 4950, false);
                Enforce(expenses, 5000, 0, false, null);
                Content(fonts, 4900, false);
                Enforce(fonts, 4930, 0, false, null);
            }

            void Printer()
            {
                Content(printer, 2450, false);
                Enforce(printer, 2500, 0, false, null);
            }

            void EvalCycles()
            {
                App[] apps = { fabrikam, timesheet, reporter, printer, expenses, fonts, badge, notesCm };
                double[] cycles = { 1380, 2100, 2820, 3540, 4260, 4980, 5700, 6420 };
                foreach (double c0 in cycles)
                {
                    Cm("AppIntentEval.log", c0 - 4, "AppIntentEval", 5740, 1, "Starting evaluation of " + apps.Length + " application deployments for machine");
                    double t = c0;
                    foreach (App a in apps)
                    {
                        string state = StateAt(a, c0);
                        bool bad = state == "Failed";
                    string resolved = state == "Installed" ? "Installed" : state == "Failed" ? "Failed" : "Available";
                        Cm("AppIntentEval.log", t, "AppIntentEval", 5740, bad ? 2 : 1, a.Id + ".3 :- Current State = " + state + ", Applicable = Applicable, ResolvedState = " + resolved + ", Wanted = Installed");
                        Cm("AppDiscovery.log", t + 0.2, "AppDiscovery", 5740, 1, "Entering ExecQueryAsync for " + a.Id + ".3");
                        Cm("AppDiscovery.log", t + 0.7, "AppDiscovery", 5740, 1, state == "Installed" ? "+++ Discovered application [AppDT Id: " + a.Id + ", Revision: 3]" : "+++ Application not discovered. [AppDT Id: " + a.Id + ", Revision: 3]");
                        Cm("AppDiscovery.log", t + 1.0, "AppDiscovery", 5740, 1, "Requirement check for " + a.Name + ": " + (a == badge ? "a user must be logged on" : "operating system and disk space are fine"));
                        Cm("AppDiscovery.log", t + 0.9, "AppDiscovery", 5740, 1, "Detection method for " + a.Name + ": " + (a == reporter || a == fonts ? "file version" : "MSI product code") + " check completed in " + (40 + rnd.Next(300)) + " ms");
                        t += 1.2 + Jitter(1.0);
                    }
                    Cm("AppIntentEval.log", t + 0.3, "AppIntentEval", 5740, 1, "Evaluation finished. " + apps.Length + " application deployments evaluated.");
                    Cm("CAS.log", c0 - 2, "ContentAccess", 2216, 1, "Cache check: " + (4 + rnd.Next(4)) + " content items in cache, 12.4 GB free of 16 GB");
                    for (int q = 0; q < 6; q++)
                    {
                        string[] cas =
                        {
                            "Content location refresh for " + apps[(q + 1) % apps.Length].Content + ".1 returned " + (2 + q % 2) + " distribution points",
                            "Checking the cache hash of " + apps[q % apps.Length].Content + ".1: matches",
                            "Distribution point dp0" + (1 + q % 2) + ".contoso.example answered in " + (14 + rnd.Next(60)) + " ms",
                            "Boundary group lookup for " + Computer + " returned BG-HQ-Wired (priority 1)",
                            "Peer source check: " + (q % 3) + " peers in the subnet have " + apps[q % apps.Length].Content + ".1",
                            "Cache cleanup skipped: no content is older than 7 days"
                        };
                        Cm("CAS.log", c0 + 20 + q * 6 + Jitter(3), "ContentAccess", 2216, 1, cas[q % cas.Length]);
                    }
                }
                Cm("AppDiscovery.log", 4010, "AppDiscovery", 5740, 2, "Detection for " + badge.Name + " took longer than expected (" + (2400 + rnd.Next(900)) + " ms)");
                Cm("AppIntentEval.log", 2850, "AppIntentEval", 5740, 2, badge.Id + ".3 :- The deployment is not applicable until the user logs on");
            }

            string StateAt(App a, double c)
            {
                if (a == fabrikam) return c > 1620 ? "Installed" : "NotInstalled";
                if (a == timesheet) return c > 5400 ? "Failed" : "NotInstalled";
                if (a == reporter) return c > 2420 ? "Installed" : "NotInstalled";
                if (a == printer) return c > 2560 ? "Installed" : "NotInstalled";
                if (a == expenses) return c > 5060 ? "Installed" : "NotInstalled";
                if (a == fonts) return c > 5000 ? "Installed" : "NotInstalled";
                if (a == badge) return "NotInstalled";
                return "Installed";
            }

            void TaskSequence()
            {
                const string f = "smsts.log";
                double t = 0;
                string[] steps =
                {
                    "Set Windows Computer Name", "Apply Windows Settings", "Apply Network Settings", "Setup Windows and Configuration Manager",
                    "Install Updates Offline", "Install Applications", "Run Compliance Check", "Restart Computer", "Enable BitLocker"
                };
                Cm(f, t, "TSManager", 3724, 1, "Executing task sequence \"Contoso Standard Laptop 2026\" (package PS100020, deployment PS120004)");
                Cm(f, t += 0.4, "TSManager", 3724, 1, "Policy for the task sequence loaded: " + steps.Length + " steps in 3 groups");
                Cm(f, t += 0.3, "TSManager", 3724, 1, "Computer name: " + Computer);
                for (int i = 0; i < steps.Length; i++)
                {
                    double s0 = 20 + i * 150;
                    int th = 3724;
                    Cm(f, s0, "TSManager", th, 1, "Start executing the action \"" + steps[i] + "\" (" + (i + 1) + " of " + steps.Length + ")");
                    Cm(f, s0 + 0.2, "TSManager", th, 1, "Executing command line: " + CommandFor(steps[i]));
                    int lines = 40 + rnd.Next(20);
                    for (int k = 0; k < lines; k++)
                    {
                        int type = 1;
                        string msg = TsDetail(steps[i], k, ref type);
                        Cm(f, s0 + 1 + k * (110.0 / lines) + Jitter(2), i == 5 ? "InstallApplication" : "TSManager", th, type, msg);
                    }
                    if (steps[i] == "Install Updates Offline")
                    {
                        Cm(f, s0 + 60, "TSManager", th, 2, "Update KB5099001 is already superseded by a newer cumulative update. Skipping it. (0x80240017)");
                    }
                    if (steps[i] == "Run Compliance Check")
                    {
                        Cm(f, s0 + 70, "TSManager", th, 2, "Compliance check found 1 item to fix: Windows Firmware Update service is stopped. Continuing.");
                    }
                    if (steps[i] == "Enable BitLocker")
                    {
                        Cm(f, s0 + 50, "TSManager", th, 3, "Failed to enable the TPM protector on drive C: (0x80284008). The step is set to continue on error.");
                        Cm(f, s0 + 50.5, "TSManager", th, 3, "Failed to run the action: Enable BitLocker. The TPM protector could not be enabled (Error: 80284008; Source: Windows). Continuing because the step is set to continue on error.");
                        Cm(f, s0 + 51, "TSManager", th, 1, "Continue on error is set. The task sequence goes on with the next step.");
                    }
                    Cm(f, s0 + 130, "TSManager", th, 1, "Successfully completed the action \"" + steps[i] + "\" with the exit code 0" + (steps[i] == "Enable BitLocker" ? " (continued after an error)" : ""));
                }
                Cm(f, 20 + steps.Length * 150, "TSManager", 3724, 1, "Task sequence completed 0x00000000");
                Cm(f, 21 + steps.Length * 150, "TSManager", 3724, 1, "Cleaning up the task sequence environment. Removing the temporary files in C:\\Windows\\CCM\\Logs\\SMSTSLog");
            }

            static string CommandFor(string step)
            {
                switch (step)
                {
                    case "Set Windows Computer Name": return "\"C:\\_SMSTaskSequence\\Packages\\PS100020\\SetName.exe\" /name " + Computer;
                    case "Install Applications": return "\"C:\\Windows\\CCM\\CcmExec.exe\" /install-apps Contoso-Base";
                    case "Restart Computer": return "shutdown.exe /r /t 5";
                    case "Enable BitLocker": return "\"C:\\Windows\\System32\\manage-bde.exe\" -on C: -used";
                    default: return "\"C:\\_SMSTaskSequence\\Packages\\PS100020\\Run.exe\" \"" + step + "\"";
                }
            }

            string TsDetail(string step, int k, ref int type)
            {
                string[] gen =
                {
                    "Setting the variable _SMSTSCurrentActionName to \"{0}\"",
                    "Checking the conditions of the step \"{0}\"",
                    "The condition evaluated to true",
                    "Resolved the working directory to C:\\_SMSTaskSequence\\WDPackage",
                    "Loading the step settings from the task sequence policy",
                    "Process completed with the exit code 0",
                    "Saving the task sequence variables to the local data store",
                    "Updating the progress to the management point: step {0}",
                    "Sent the status message to the management point",
                    "Checked in with the state store, nothing to do",
                    "Verified the signature of the step package",
                    "Cleaned up the temporary files of the step",
                    "Cached the content of the step package in C:\\_SMSTaskSequence\\Packages",
                    "Wrote the step result to the local state"
                };
                if (step == "Install Applications")
                {
                    string[] apps =
                    {
                        "Installing application \"Contoso Base Tools 1.0\" (model name ScopeId_8B1F6A2C/Application_0e1f2a3b)",
                        "Installing application \"Fabrikam Font Pack 1.8\" (model name ScopeId_8B1F6A2C/Application_ab6c7d8e)",
                        "Application \"Contoso Base Tools 1.0\" installed with the exit code 0",
                        "Waiting for the install of \"Fabrikam Font Pack 1.8\" to finish",
                        "Application \"Fabrikam Font Pack 1.8\" installed with the exit code 0",
                        "Requirement check for \"Contoso Timesheet 4.2\" failed: needs Contoso Runtime 8.1. Skipped by the step."
                    };
                    if (k < apps.Length)
                    {
                        if (k == 5) type = 2;
                        return apps[k];
                    }
                }
                return string.Format(CultureInfo.InvariantCulture, gen[(k + step.Length) % gen.Length], step) + (k % 3 == 0 ? " [" + (k + 1) + "]" : "");
            }

            // ---------- Intune ----------

            // The detection rule of Northwind Notes as the extension logs it: a JSON text inside a JSON text.
            static string NotesRule()
            {
                string inner = "{\"Path\":" + JsonWriter.Quote("C:\\Program Files\\Northwind\\Notes") + ",\"FileOrFolderName\":\"notes.exe\",\"Check32BitOn64System\":false}";
                string rules = "[{\"DetectionType\":2,\"DetectionText\":" + JsonWriter.Quote(inner) + "}]";
                return JsonWriter.Quote(rules);
            }

            void IntuneSync()
            {
                const string f = "IntuneManagementExtension.log";
                const string c = "IntuneManagementExtension";
                double[] syncs = { 45, 1845, 3645, 5445 };
                int th = 7120;
                string userId = "11111111-2222-4333-8444-555555555555";
                for (int n = 0; n < syncs.Length; n++)
                {
                    double t = syncs[n];
                    Cm(f, t, c, th, 1, "[StatusService] Check-in started for device " + Computer + " (session " + (n + 1) + ")");
                    Cm(f, t += 0.6, c, th, 1, "[Win32App] ---- Start of policy check ----");
                    Cm(f, t += 0.8, c, th, 1, "[Win32App] Get policies = [{\"Id\":\"" + VpnId + "\",\"Name\":\"Woodgrove VPN Client 5.2\",\"Version\":2,\"Intent\":3},{\"Id\":\"" + NotesId + "\",\"Name\":\"Northwind Notes 2.1\",\"Version\":1,\"Intent\":3,\"DetectionRule\":" + NotesRule() + "},{\"Id\":\"" + Guid(3) + "\",\"Name\":\"Contoso Edge Settings\",\"Version\":4,\"Intent\":3}]");
                    for (int k = 0; k < 50; k++)
                    {
                        string[] pool =
                        {
                            "[Win32App] Processing policy " + Guid(4) + " for user " + userId,
                            "[Win32App] Policy " + Guid(5) + " has not changed since the last check, revision " + (2 + k % 3),
                            "[StatusService] Reporting state for app " + Guid(6) + ": Installed",
                            "[Win32App][ReportingManager] Reporting state saved for " + (3 + k % 3) + " apps.",
                            "[Win32App] Detection result for app " + Guid(7) + " is Installed",
                            "[Win32App] Checking requirement rules for app " + Guid(8) + ": all rules are met",
                            "[HealthScripts] Next run of script " + Guid(9) + " is due in " + (20 + k * 3) + " minutes",
                            "[Win32App] Dependency graph for app " + Guid(10) + " has no dependencies",
                            "[PowerShell] Processing policy with id = " + Guid(11) + " for user " + userId,
                            "[PowerShell] Policy " + Guid(12) + " result Success is already reported"
                        };
                        Cm(f, t += 0.3 + Jitter(0.8), c, th, 1, pool[(k * 7 + n) % pool.Length]);
                    }
                    Cm(f, t += 1, c, th, 1, "[Win32App] ---- End of policy check, " + (3 + n % 2) + " apps and 3 scripts evaluated ----");
                    Cm(f, t += 0.4, c, th, 1, "[StatusService] Check-in finished, next check-in in 30 minutes");
                }
                for (int i = 0; i < 220; i++)
                {
                    double t = 120 + i * 32 + Jitter(12);
                    if (t > 7150) break;
                    string[] idle =
                    {
                        "[StatusService] Heartbeat to the Intune service succeeded (" + (90 + rnd.Next(80)) + " ms)",
                        "[Win32App] No pending app work. Sleeping for 60 seconds",
                        "[HealthScripts] No scripts are due. Next check in " + (5 + rnd.Next(25)) + " minutes",
                        "[Win32App] The user session of " + Computer + " is idle, user apps are not evaluated"
                    };
                    Cm(f, t, c, th, 1, idle[i % idle.Length]);
                }
                Cm(f, 1900, c, th, 2, "[Win32App] Policy " + DemoNames.Fixed(13, Guid(13)) + " could not be downloaded in 30 seconds. The next check-in will try again.");
                Cm(f, 5470, c, th, 2, "[StatusService] The local reporting store is " + (62 + rnd.Next(9)) + "% full. Old entries will be removed.");
            }

            const string VpnId = "0b3a7c21-5d4e-4f60-8a71-92b3c4d5e6f7";
            const string NotesId = "3c4d5e6f-7081-4a92-b3c4-d5e6f7081a2b";

            // One Intune app that downloads, installs, is detected and is reported as installed.
            void ImeApp(string name, string id, double t, string exe)
            {
                const string f = "AppWorkload.log";
                const string c = "AppWorkload";
                int th = 7120;
                int mb = 20 + rnd.Next(80);
                Cm(f, t, c, th, 1, "[Win32App][V3Processor] Processing app " + id + " (" + name + "), intent Required");
                Cm(f, t += 0.4, c, th, 1, "[Win32App] Requirement rules for app " + id + " are met");
                Cm(f, t += 0.3, c, th, 1, "[Win32App][DownloadManager] Download of app " + id + " started, " + mb + " MB, through Delivery Optimization");
                for (int i = 1; i <= 4; i++)
                    Cm(f, t += 3 + Jitter(1.5), c, th, 1, "[Win32App][DownloadManager] Downloaded " + (i * mb / 4) + " MB of " + mb + " MB (" + (i * 25) + "%)");
                Cm(f, t += 1.5, c, th, 1, "[Win32App][DownloadManager] Download complete. Hash check of the content passed.");
                Cm(f, t += 0.6, c, th, 1, "[Win32App][Decryptor] Decrypting and unpacking the app content to C:\\Windows\\IMECache\\" + id + "_1");
                Cm(f, t += 3, c, th, 1, "[Win32App][Installer] Running: \"C:\\Windows\\IMECache\\" + id + "_1\\" + exe + "\" /quiet /norestart");
                Cm(f, t += 12 + Jitter(10), c, th, 1, "[Win32App][Installer] Process exited with code 0. This code means success.");
                Cm(f, t += 0.6, c, th, 1, "[Win32App][Detection] Detection after install: the app is detected (file exists: C:\\Program Files\\" + name.Split(' ')[0] + "\\" + exe + ")");
                Cm(f, t += 0.4, c, th, 1, "[Win32App][ReportingManager] Reporting app " + id + " as Installed");
            }

            void IntuneApps()
            {
                const string f = "AppWorkload.log";
                const string c = "AppWorkload";
                const string ime = "IntuneManagementExtension.log";
                const string imeC = "IntuneManagementExtension";
                int th = 7120;
                string[] names =
                {
                    "Contoso Base Tools 1.0", "Fabrikam Compliance Agent 2.2", "Northwind Mail Plugin 1.4", "Woodgrove Camera Driver 7.0",
                    "Contoso Teams Add-in 3.1", "Fabrikam Screen Share 6.3", "Woodgrove Badge Service 1.9"
                };
                double[] times = { 205, 640, 1210, 1740, 5150, 5900, 6500 };
                string[] exes = { "setup.exe", "install.exe", "setup.exe", "driver.exe", "addin.exe", "setup.exe", "service.exe" };
                for (int i = 0; i < names.Length; i++) ImeApp(names[i], Guid(30 + i), times[i], exes[i]);

                // Woodgrove VPN Client: the download fails three times, so the install never starts.
                double t = 6950;
                Cm(ime, t, imeC, th, 1, "[Win32App] Processing app (id=" + VpnId + ", name = Woodgrove VPN Client 5.2) with mode = DetectInstall");
                Cm(ime, t += 0.6, imeC, th, 1, "[Win32App][DownloadActionHandler] Downloading app (id = " + VpnId + ", name Woodgrove VPN Client 5.2) via DO");
                Cm(ime, t += 5, imeC, th, 3, "[Win32App][DOFileDownloader] DO download failed for app " + VpnId + " with error 0x80072EE7. Retrying (1 of 3)");
                Cm(ime, t += 30, imeC, th, 3, "[Win32App][DOFileDownloader] DO download failed for app " + VpnId + " with error 0x80072EE7. Retrying (2 of 3)");
                Cm(ime, t += 60, imeC, th, 3, "[Win32App][DOFileDownloader] DO download failed for app " + VpnId + " with error 0x80072EE7.");
                Cm(ime, t += 0.4, imeC, th, 3, "[Win32App][ReportingManager] Reporting app " + VpnId + " as Failed, error 0x87D30065");

                // Northwind Notes: the installer says success, but the detection rule does not find the app.
                double n0 = 4950;
                Cm(ime, n0, imeC, th, 1, "[Win32App] Processing app (id=" + NotesId + ", name = Northwind Notes 2.1) with mode = DetectInstall");
                Cm(ime, n0 += 1.2, imeC, th, 1, "[Win32App][Installer] Running: msiexec /i \"NorthwindNotes21.msi\" /qn /norestart");
                Cm(ime, n0 += 17, imeC, th, 1, "[Win32App] lpExitCode 0");
                Cm(ime, n0 += 0.7, imeC, th, 3, "[Win32App][DetectionActionHandler] Detection for policy with id: " + NotesId + ", applicationDetectedByCurrentRule: False");
                Cm("AppDiscovery.log", n0 + 0.1, "AppDiscovery", th, 1, "+++ MSI application not discovered [MSI Product Code: {7E3F4A5B-6C7D-4E8F-9A01-B2C3D4E5F607}, MSI Product version: ]");
                Cm(ime, n0 += 0.3, imeC, th, 3, "[Win32App][ReportingManager] Reporting app " + NotesId + " as Failed, error 0x87D1041C");
                Cm("AgentExecutor.log", n0 + 1.2, "AgentExecutor", 6012, 2, "Detection script for app " + NotesId + " returned no output and exit code 0. Treating the app as not detected.");

                // Idle noise in AppWorkload.
                string[] idle =
                {
                    "[Win32App][V3Processor] Processing of the app list finished, nothing to do",
                    "[Win32App] Delivery Optimization is idle. Peer cache is " + (120 + rnd.Next(80)) + " MB",
                    "[Win32App][ReportingManager] Reporting state saved for " + (3 + rnd.Next(3)) + " apps.",
                    "[Win32App] Checking the IMECache folder, " + (2 + rnd.Next(4)) + " old content folders can be removed",
                    "[Win32App][GRSManager] Evaluated the retry state of " + (1 + rnd.Next(3)) + " apps, none are due",
                    "[Win32App][V3Processor] Skipped app " + Guid(14) + ": the assignment has not changed since the last check",
                    "[Win32App][DownloadManager] No downloads are waiting. Bandwidth limit: none",
                    "[Win32App][Detection] Detection result for app " + Guid(18) + " is Installed (cached for " + (5 + rnd.Next(25)) + " minutes)",
                    "[Win32App] Requirement rules for app " + Guid(19) + " are met (cached)",
                    "[Win32App][ReportingManager] No state changes to report"
                };
                for (int i = 0; i < 900; i++)
                {
                    double ti = 10 + i * 8 + Jitter(5);
                    if (ti > 7150) break;
                    Cm(f, ti, c, th, 1, idle[(i * 5 + 1 + rnd.Next(2)) % idle.Length]);
                }
            }

            void Scripts()
            {
                const string f = "AgentExecutor.log";
                const string c = "AgentExecutor";
                int th = 6012;
                string s1 = DemoNames.Fixed(15, Guid(15)), s2 = DemoNames.Fixed(16, Guid(16));
                double t = 410;
                Cm(f, t, c, th, 1, "Adding argument powershell with value C:\\Program Files (x86)\\Microsoft Intune Management Extension\\Policies\\Scripts\\" + s1 + ".ps1 to the named argument list.");
                Cm(f, t += 0.4, c, th, 1, "Running script Map-NetworkDrives.ps1 as the system account, execution policy Bypass");
                Cm(f, t += 3.2, c, th, 1, "Script output: Mapped drive H: to \\\\fs01.contoso.example\\home");
                Cm(f, t += 0.2, c, th, 1, "Script Map-NetworkDrives.ps1 finished with exit code 0 in 3.4 seconds");
                // A health script with remediation.
                t = 1915;
                Cm(f, t, c, th, 1, "[HS] ProcessScript PolicyId: " + s2 + " PolicyType: 6 (Remediation)");
                Cm(f, t += 0.5, c, th, 1, "[HS] Running the detection script Detect-DiskSpace.ps1");
                Cm(f, t += 2.1, c, th, 1, "[HS] std output = Free space on C: is 11 GB, the limit is 15 GB");
                Cm(f, t += 0.2, c, th, 2, "[HS] The detection script reported the device as not compliant (exit code 1). Starting the remediation script.");
                Cm(f, t += 0.8, c, th, 1, "[HS] Running the remediation script Clear-DiskSpace.ps1");
                Cm(f, t += 14, c, th, 1, "[HS] std output = Removed 6.2 GB of temporary files");
                Cm(f, t += 0.3, c, th, 1, "[HS] Remediation script finished with exit code 0");
                Cm(f, t += 2, c, th, 1, "[HS] Detection script ran again: compliant. Free space on C: is 17 GB");
                Cm("IntuneManagementExtension.log", t + 0.6, "IntuneManagementExtension", 7120, 1, "[HealthScripts] Result for policy " + s2 + " reported: remediated");
                // A script that fails.
                t = 5100;
                string s3 = DemoNames.Fixed(17, Guid(17));
                Cm(f, t, c, th, 1, "Adding argument powershell with value C:\\Program Files (x86)\\Microsoft Intune Management Extension\\Policies\\Scripts\\" + s3 + ".ps1 to the named argument list.");
                Cm(f, t += 0.4, c, th, 1, "Running script Set-BitLockerPolicy.ps1 as the system account, execution policy Bypass");
                Cm(f, t += 2.5, c, th, 3, "Script error: Access is denied. (Exception from HRESULT: 0x80070005 (E_ACCESSDENIED))\r\nAt Set-BitLockerPolicy.ps1:14 char:5\r\n+     Set-ItemProperty -Path $key -Name RecoveryKey -Value 1\r\n+     ~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~~");
                Cm(f, t += 0.3, c, th, 3, "Script Set-BitLockerPolicy.ps1 finished with exit code 1 in 2.8 seconds");
                Cm("IntuneManagementExtension.log", t + 0.7, "IntuneManagementExtension", 7120, 3, "[PowerShell] User Id = 00000000-0000-0000-0000-000000000000, Policy id = " + s3 + ", policy result = Failed (exit code 1)");
                Cm(f, t + 1.5, c, th, 2, "Will retry script Set-BitLockerPolicy.ps1 at the next check-in");
                for (int i = 0; i < 230; i++)
                {
                    double ti = 30 + i * 31 + Jitter(12);
                    if (ti > 7150) break;
                    string[] idle =
                    {
                        "Checked the script queue: no scripts are waiting",
                        "[HS] No remediation scripts are due in the next 10 minutes",
                        "The agent executor is idle and will exit in 60 seconds",
                        "Cleaned up the output of " + (1 + rnd.Next(3)) + " finished scripts"
                    };
                    Cm(f, ti, c, th, 1, idle[i % idle.Length]);
                }
            }

            // ---------- Windows servicing and the agent ----------

            void Servicing()
            {
                double t = 40;
                Cb(ref t, "Info", "CBS", "Starting TrustedInstaller initialization.");
                Cb(ref t, "Info", "CBS", "Loaded Servicing Stack v10.0.26100.1 with Core: C:\\Windows\\WinSxS\\amd64_microsoft-windows-servicingstack_31bf3856ad364e35_10.0.26100.1_none_a1b2c3d4e5f60718\\cbscore.dll");
                Cb(ref t, "Info", "CSI", "00000001@" + At(t).ToString("yyyy/MM/dd:HH:mm:ss.fff", CultureInfo.InvariantCulture) + " CSI Servicing Stack v10.0.26100.1 initialized");
                Cb(ref t, "Info", "CBS", "Ending TrustedInstaller initialization.");
                string session = "30881245_" + rnd.Next(100000000, 999999999);
                t = 2100;
                Cb(ref t, "Info", "CBS", "Starting the TrustedInstaller main loop.");
                Cb(ref t, "Info", "CBS", "Session: " + session + " initialized by client WindowsUpdateAgent.");
                Cb(ref t, "Info", "CBS", "Appl: detect Parent, Package: Package_for_KB5099001~31bf3856ad364e35~amd64~~26100.2400.1.3, Parent: Microsoft-Windows-Foundation-Package~31bf3856ad364e35~amd64~~10.0.26100.1, Disposition = Detect, VersionComp: Newer, ApplicableState: Staged, CurrentState: Staged");
                Cb(ref t, "Info", "CBS", "Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2).");
                for (int i = 0; i < 220; i++)
                {
                    string[] pool =
                    {
                        "Mark store corruption flag because of package: Package_" + i + "_for_KB5099001. [HRESULT = 0x00000000 - S_OK]",
                        "Appl: Applying component amd64_microsoft-windows-shell32_31bf3856ad364e35_10.0.26100." + (2400 + i) + "_none",
                        "Exec: Staging component " + (i + 1) + " of 220 for KB5099001",
                        "Verifying the signature of the manifest for component " + (i + 1),
                        "Plan: Resolved the dependencies of component " + (i + 1) + " with no conflicts",
                        "Exec: Committing the transaction step " + (i + 1) + " of 220"
                    };
                    t += 1.4 + Jitter(1.2);
                    Cb(ref t, i % 40 == 17 ? "Warning" : "Info", "CBS", i % 40 == 17 ? "Component " + (i + 1) + " is in use by another process. Pending until the next restart." : pool[i % pool.Length]);
                }
                t += 5;
                Cb(ref t, "Error", "CBS", "Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]");
                Cb(ref t, "Error", "CBS", "Failed to process single phase execution. [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]");
                Cb(ref t, "Info", "CBS", "Rolling back to the state before the package. Session: " + session);
                Cb(ref t, "Info", "CBS", "Rollback completed. The package KB5099001 stays staged.");
                Cb(ref t, "Info", "CBS", "Session: " + session + " finalized. Reboot required: no");
                t = 6090;
                string session2 = "30881311_" + rnd.Next(100000000, 999999999);
                Cb(ref t, "Info", "CBS", "Session: " + session2 + " initialized by client WindowsUpdateAgent.");
                Cb(ref t, "Info", "CBS", "Exec: Processing package KB5099001 (2026-11 Cumulative Update for Windows 11 24H2), second attempt.");
                for (int i = 0; i < 140; i++)
                {
                    t += 1.2 + Jitter(1.0);
                    Cb(ref t, "Info", "CBS", i % 3 == 0 ? "Exec: Staging component " + (i + 1) + " of 140 for KB5099001" : i % 3 == 1 ? "Appl: Applying component amd64_microsoft-windows-kernel_31bf3856ad364e35_10.0.26100." + (2400 + i) + "_none" : "Verifying the signature of the manifest for component " + (i + 1));
                }
                t += 4;
                Cb(ref t, "Error", "CBS", "Failed to commit the package KB5099001 [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]");
                Cb(ref t, "Error", "CBS", "Failed to process single phase execution. [HRESULT = 0x800f0922 - CBS_E_INSTALLERS_FAILED]");
                Cb(ref t, "Info", "CBS", "Rolling back to the state before the package. Session: " + session2);
                Cb(ref t, "Info", "CBS", "Session: " + session2 + " finalized. Reboot required: yes");
            }

            void Cb(ref double t, string level, string comp, string msg)
            {
                Add("CBS.log", At(t), comp, 0, level == "Error" ? 3 : level == "Warning" ? 2 : 1, level + "\u0001" + msg);
            }

            void Agent()
            {
                double t = 12;
                int n = 0;
                while (t < 7180)
                {
                    int th = 14 + (n % 3);
                    Json(t, "Information", "Contoso.Agent.Heartbeat", th, "Heartbeat sent to the agent service (" + (28 + rnd.Next(60)) + " ms)");
                    if (n % 15 == 2) Json(t + 4, "Information", "Contoso.Agent.Policy", th, "Policy " + (100 + n / 15) + " is current. Next check at " + At(t + 600).ToString("HH:mm", CultureInfo.InvariantCulture));
                    if (n % 30 == 5)
                    {
                        Json(t + 8, "Information", "Contoso.Agent.Inventory", 21, "Inventory scan started");
                        Json(t + 21, "Information", "Contoso.Agent.Inventory", 21, "Inventory scan finished: " + (310 + rnd.Next(25)) + " items, " + (1 + rnd.Next(4)) + " changed");
                        Json(t + 22, "Information", "Contoso.Agent.Upload", 22, "Uploading inventory to https://agent.contoso.example/v2/inventory");
                        if (n == 35 || n == 125)
                        {
                            Json(t + 32, "Warning", "Contoso.Agent.Upload", 22, "Upload timed out after 10 s. Retrying in 30 s (attempt 1 of 3)");
                            Json(t + 64, "Error", "Contoso.Agent.Upload", 22, "Upload failed: 503 Service Unavailable from agent.contoso.example. Attempt 2 of 3");
                            Json(t + 96, "Information", "Contoso.Agent.Upload", 22, "Upload succeeded on attempt 3");
                        }
                        else Json(t + 24, "Information", "Contoso.Agent.Upload", 22, "Upload finished: 200 OK, " + (38 + rnd.Next(12)) + " KB");
                    }
                    if (n == 150) Json(t + 2, "Warning", "Contoso.Agent.Disk", th, "Free space on C: is 11 GB, below the 15 GB the agent asks for");
                    if (n == 151) Json(t + 2, "Information", "Contoso.Agent.Disk", th, "Free space on C: is 17 GB");
                    if (n == 330) Json(t + 3, "Error", "Contoso.Agent.Certificate", th, "The device certificate for agent.contoso.example expires in 6 days. Renewal failed: 0x80090016");
                    t += 14 + Jitter(3);
                    n++;
                }
            }

            void Json(double s, string level, string logger, int thread, string message)
            {
                DateTime t = At(s);
                Entry e = new Entry();
                e.T = t;
                e.Seq = seq++;
                e.Comp = logger;
                e.Thread = thread;
                e.Msg = level + "\u0001" + message;
                jsonEntries.Add(e);
            }

            // ---------- writing ----------

            static string Bias(DateTime t)
            {
                int offset = (int)TimeZoneInfo.Local.GetUtcOffset(t).TotalMinutes;
                int b = -offset;
                return (b < 0 ? "-" : "+") + Math.Abs(b).ToString("000", CultureInfo.InvariantCulture);
            }

            static List<Entry> Sorted(List<Entry> l)
            {
                List<Entry> c = new List<Entry>(l);
                c.Sort(delegate (Entry a, Entry b)
                {
                    int r = a.T.CompareTo(b.T);
                    return r != 0 ? r : a.Seq.CompareTo(b.Seq);
                });
                return c;
            }

            public string SaveCm(string folder, string name)
            {
                string path = Path.Combine(folder, name);
                StringBuilder sb = new StringBuilder();
                List<Entry> l;
                if (!files.TryGetValue(name, out l)) l = new List<Entry>();
                foreach (Entry e in Sorted(l))
                {
                    sb.Append("<![LOG[").Append(e.Msg).Append("]LOG]!><time=\"")
                      .Append(e.T.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(Bias(e.T))
                      .Append("\" date=\"").Append(e.T.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture))
                      .Append("\" component=\"").Append(e.Comp).Append("\" context=\"\" type=\"").Append(e.Type)
                      .Append("\" thread=\"").Append(e.Thread).Append("\" file=\"\">\r\n");
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                return path;
            }

            public string SaveCbs(string folder)
            {
                string path = Path.Combine(folder, CbsFile);
                StringBuilder sb = new StringBuilder();
                List<Entry> l;
                if (!files.TryGetValue(CbsFile, out l)) l = new List<Entry>();
                foreach (Entry e in Sorted(l))
                {
                    int cut = e.Msg.IndexOf('\u0001');
                    string level = e.Msg.Substring(0, cut);
                    sb.Append(e.T.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(", ")
                      .Append(level.PadRight(20)).Append(e.Comp.PadRight(7)).Append(e.Msg.Substring(cut + 1)).Append("\r\n");
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                return path;
            }

            public string SaveJson(string folder)
            {
                string path = Path.Combine(folder, JsonFile);
                StringBuilder sb = new StringBuilder();
                foreach (Entry e in Sorted(jsonEntries))
                {
                    int cut = e.Msg.IndexOf('\u0001');
                    TimeSpan o = TimeZoneInfo.Local.GetUtcOffset(e.T);
                    string zone = (o < TimeSpan.Zero ? "-" : "+") + Math.Abs(o.Hours).ToString("00", CultureInfo.InvariantCulture) + ":" + Math.Abs(o.Minutes).ToString("00", CultureInfo.InvariantCulture);
                    sb.Append("{\"timestamp\":\"").Append(e.T.ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(zone)
                      .Append("\",\"level\":\"").Append(e.Msg.Substring(0, cut))
                      .Append("\",\"logger\":\"").Append(e.Comp)
                      .Append("\",\"thread\":").Append(e.Thread)
                      .Append(",\"host\":\"").Append(Computer)
                      .Append("\",\"message\":\"").Append(Esc(e.Msg.Substring(cut + 1))).Append("\"}\n");
                }
                File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
                return path;
            }

            static string Esc(string s)
            {
                StringBuilder sb = new StringBuilder();
                foreach (char c in s)
                {
                    if (c == '"') sb.Append("\\\"");
                    else if (c == '\\') sb.Append("\\\\");
                    else if (c == '\n') sb.Append("\\n");
                    else if (c == '\r') sb.Append("\\r");
                    else if (c == '\t') sb.Append("\\t");
                    else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                    else sb.Append(c);
                }
                return sb.ToString();
            }
        }
    }
}
