namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // 3.5.0: what counts as a failed update or Setup, the advice by kind of log, years and age, task sequence runs,
    // the list of all rows and the column widths.
    static partial class Program
    {
        const string Hr490 = " [HRESULT = 0x80070490 - ERROR_NOT_FOUND]";
        const string Arch = "~31bf3856ad364e35~amd64~~10.0.22621.1";

        static void Story350Tests()
        {
            UpdateOwnerLines();
            UpdateMentionsAreNotFailures();
            UpdateFailureForms();
            UpdateInstalledForms();
            UpdateSessions();
            UpdateRestart();
            SetupLogs();
            AdviceByLog();
            NtCodes();
            MergedRows();
            YearsAndAge();
            TaskSequenceRuns();
            ExplainForced();
            AllRows();
            Columns350();
            TwoYearsDemo();
            Performance350();
        }

        static string Cbs(string time, string level, string msg)
        {
            return "CBS.log|cbs|CBS|" + time + "|" + level + "|" + msg;
        }

        static string In(string name, string time, string level, string msg)
        {
            return name + "|cbs|CBS|" + time + "|" + level + "|" + msg;
        }

        static Story Of(params string[] rows)
        {
            return StoryOf(StoryStore(rows), null);
        }

        static string Said(Story s)
        {
            StringBuilder sb = new StringBuilder(StoryDump(s));
            foreach (Problem p in s.Problems) sb.Append(" ## ").Append(p.Status).Append(' ').Append(ProblemText.RowText(p));
            return sb.ToString();
        }

        // No row and no headline says that an update failed.
        static bool NoFailedUpdate(Story s)
        {
            if (s.Verdict == StoryVerdict.Problems) return false;
            foreach (Problem p in s.Problems) if (p.Status == ProblemStatus.Failed) return false;
            string all = Said(s);
            return all.IndexOf("update KB5099002 failed", StringComparison.OrdinalIgnoreCase) < 0 && all.IndexOf("updates failed", StringComparison.OrdinalIgnoreCase) < 0;
        }

        static Problem Row(Story s, string contains)
        {
            foreach (Problem p in s.Problems) if (ProblemText.RowText(p).IndexOf(contains, StringComparison.Ordinal) >= 0) return p;
            return null;
        }

        static void UpdateOwnerLines()
        {
            // The lines of a real CbsPersist log, with the hashes shortened. A KB was named a few seconds before them.
            string[] rows = {
                Cbs("08:04:30", "i", "Exec: Processing package KB5099002."),
                Cbs("08:04:38", "i", "Plan: Package: Shared-4C2A~31bf3856ad364e35~amd64~~10.0.22621.7641, current: Installed, pending: Default, start: Installed, applicable: Installed"),
                Cbs("08:04:38", "i", "Missing Current State value for package: Microsoft-OneCore-DirectX-Database-FOD-Package" + Arch + ", force absent so at least it can be re-installed"),
                Cbs("08:04:38", "e", "Failed to get visibility for package: Microsoft-OneCore-DirectX-Database-FOD-Package" + Arch + Hr490),
                Cbs("08:04:38", "i", "Missing Current State value for package: Microsoft-Windows-Kernel-LA57-FoD-Package" + Arch + ", force absent so at least it can be re-installed"),
                Cbs("08:04:38", "e", "Failed to get visibility for package: Microsoft-Windows-Kernel-LA57-FoD-Package" + Arch + Hr490),
                Cbs("08:04:39", "i", "Package Format: PSFX"),
                Cbs("08:04:39", "i", "Delta Format: ForwardOnly") };
            Story s = Of(rows);
            Check(NoFailedUpdate(s), "350: a package without a Current State value is not a failed update (" + Said(s) + ")");
            Check(Said(s).IndexOf("KB5099002", StringComparison.Ordinal) < 0, "350: and it is not put on the KB of an earlier line");
            StoryFact f = StoryFind(s, "cbsnote", null);
            Check(f != null && f.Severity == FactSeverity.Info && f.Text == "CBS could not find the state of 2 optional feature packages and carried on (0x80070490 (element not found)).", "350: it is a note in plain words (" + (f == null ? "none" : f.Text) + ")");
            Check(s.Problems.Count == 1 && s.Problems[0].Status == ProblemStatus.Note, "350: the only row is a note");

            // The pair has to be the pair: another package, or no line before it, is an error like any other.
            s = Of(Cbs("08:04:30", "i", "Exec: Processing package KB5099002."),
                Cbs("08:04:31", "e", "Failed to get visibility for package: Contoso-Package" + Arch + Hr490));
            Check(NoFailedUpdate(s) && StoryFind(s, "cbsnote", null) == null, "350: near miss: the visibility line alone is neither a failed update nor the note");
            s = Of(Cbs("08:04:30", "i", "Missing Current State value for package: Fabrikam-Package" + Arch + ", force absent so at least it can be re-installed"),
                Cbs("08:04:31", "e", "Failed to get visibility for package: Contoso-Package" + Arch + Hr490));
            Check(StoryFind(s, "cbsnote", null) == null, "350: near miss: a different package is not the pair");
        }

        static void UpdateMentionsAreNotFailures()
        {
            string[] lines = {
                "Applicability of KB5099002 could not be evaluated, it failed with 0x800f0831",
                "Failed to resolve package KB5099002 [HRESULT = 0x800f0805 - CBS_E_INVALID_PACKAGE]",
                "Failed to find package KB5099002 [HRESULT = 0x80070490]",
                "Failed to get capability for KB5099002 [HRESULT = 0x80070490]",
                "Failed to open package KB5099002 [HRESULT = 0x80070490]",
                "Package KB5099002 is not applicable, failed with 0x800f081e",
                "Failed to install package Contoso-Package while KB5099002 was pending [HRESULT = 0x80070490]",
                "Package Contoso-Package failed to install; KB5099002 is waiting [HRESULT = 0x80070490]" };
            foreach (string l in lines)
            {
                Story s = Of(Cbs("08:00:00", "e", l));
                Check(NoFailedUpdate(s), "350: must not call this a failed update: " + l + " (" + Said(s) + ")");
            }
            Story w = Of(Cbs("08:00:00", "e", "Applicability of KB5099002 could not be evaluated, it failed with 0x800f0831"));
            Problem p = Row(w, "KB5099002");
            Check(p != null && p.Status == ProblemStatus.Warning && ProblemText.RowText(p) == "An error was logged for KB5099002: 0x800F0831 (component store corruption).", "350: a line that only names the KB is a warning that says an error was logged (" + Said(w) + ")");
            // No code, or the line has no outcome in it.
            Check(NoFailedUpdate(Of(Cbs("08:00:00", "e", "Failed to install package KB5099002"))), "350: near miss: a failure form without a code is not counted");
            Check(NoFailedUpdate(Of(Cbs("08:00:00", "e", "Failed to install package KB5099002 [HRESULT = 0x800f081e - CBS_E_NOT_APPLICABLE]"))), "350: near miss: not applicable is not a failure");
            Check(NoFailedUpdate(Of(Cbs("08:00:00", "e", "Failed to install package KB5099002 [HRESULT = 0x800f0805]"))), "350: near miss: invalid package is not a failure");
            // An error without a KB right after a KB line stays without one.
            Story near = Of(Cbs("08:00:00", "i", "Exec: Processing package KB5099002."), Cbs("08:00:01", "e", "Failed to commit the transaction [HRESULT = 0x80070490]"));
            Check(NoFailedUpdate(near) && Said(near).IndexOf("KB5099002", StringComparison.Ordinal) < 0, "350: an error one second after a KB line is not put on that KB");
        }

        static void UpdateFailureForms()
        {
            string[] lines = {
                "Failed to install package KB5099002" + Hr490,
                "Failed to commit the package KB5099002" + Hr490,
                "Failed to execute update Package_for_KB5099002~31bf3856ad364e35~amd64~~10.0.1.2" + Hr490,
                "Package Package_for_KB5099002~31bf3856ad364e35~amd64~~10.0.1.2 failed to be changed to the Installed state. Status: 0x80070490.",
                "Package KB5099002 failed to be changed to the Staged state. Status: 0x80070490.",
                "Package KB5099002 failed to install" + Hr490,
                "Update KB5099002 installation failed" + Hr490,
                "Installation Failure: Windows failed to install the following update with error 0x80070490: Security Update (KB5099002)." };
            foreach (string l in lines)
            {
                Story s = Of(Cbs("08:00:00", "e", l));
                Problem p = Row(s, "KB5099002");
                Check(p != null && p.Status == ProblemStatus.Failed && ProblemText.RowText(p) == "Windows update KB5099002 failed with 0x80070490 (element not found).", "350: a failed update: " + l + " (" + Said(s) + ")");
            }
        }

        static void UpdateInstalledForms()
        {
            string fail = Cbs("08:00:00", "e", "Failed to install package KB5099002" + Hr490);
            string[] ok = {
                "Package KB5099002 was successfully changed to the Installed state.",
                "Exec: The package KB5099002 is installed.",
                "Update KB5099002 installed successfully",
                "Installation Successful: Windows successfully installed the following update: Security Update (KB5099002)",
                "Plan: Package: Package_for_KB5099002~31bf3856ad364e35~amd64~~10.0.1.2, current: Installed, pending: Default",
                "Read package Package_for_KB5099002~31bf3856ad364e35~amd64~~10.0.1.2 CurrentState: 112" };
            foreach (string l in ok)
            {
                Story s = Of(fail, Cbs("08:10:00", "i", l));
                Check(NoFailedUpdate(s) && Row(s, "installed after it failed") != null, "350: installed later is recovered: " + l + " (" + Said(s) + ")");
                // The same line in another of the open logs.
                s = Of(fail, In("CbsPersist_20261206101010.log", "1.08:00:00", "i", l));
                Check(NoFailedUpdate(s), "350: installed later, told by another log: " + l + " (" + Said(s) + ")");
            }
            string[] not = {
                "Checking whether KB5099002 is installed",
                "KB5099002 is not installed",
                "Check if KB5099002 is installed",
                "Failed to verify that KB5099002 is installed",
                "Plan: Package: Package_for_KB5099002~31bf3856ad364e35~amd64~~10.0.1.2, current: Absent, pending: Default, target: Installed",
                "Exec: The package KB5099003 is installed." };
            foreach (string l in not)
            {
                Story s = Of(fail, Cbs("08:10:00", "i", l));
                Problem p = Row(s, "KB5099002");
                Check(p != null && p.Status == ProblemStatus.Failed, "350: not a sign that it installed: " + l + " (" + Said(s) + ")");
            }
            Story old = Of(In("CbsPersist_20261206101010.log", "07:00:00", "i", ok[4]), fail);
            Check(Row(old, "KB5099002") != null && Row(old, "KB5099002").Status == ProblemStatus.Failed, "350: an Installed state from before the failure, in another log, changes nothing");
            Story again = Of(Cbs("07:00:00", "i", "Exec: The package KB5099002 is installed."), fail);
            Check(Row(again, "KB5099002") != null && Row(again, "KB5099002").Status == ProblemStatus.Failed, "350: installed before it failed is still failed");
        }

        static void UpdateSessions()
        {
            string begin = Cbs("08:00:00", "i", "Session: 31000001_100 initialized by client UpdateAgentLCU.");
            string one = Cbs("08:00:05", "i", "Exec: Processing package KB5099002.");
            string two = Cbs("08:00:06", "i", "Exec: Processing package KB5099003.");
            string bad = Cbs("08:05:00", "i", "Session: 31000001_100 finalized. Reboot required: no" + Hr490);
            Story s = Of(begin, one, bad);
            Check(Row(s, "KB5099002") != null && Row(s, "KB5099002").Status == ProblemStatus.Failed, "350: a session with one KB that ends with an error is that update failing (" + Said(s) + ")");
            Check(NoFailedUpdate(Of(begin, one, two, bad)), "350: near miss: a session with two KBs names neither");
            Check(NoFailedUpdate(Of(begin, bad)), "350: near miss: a session without a KB names none");
            Check(NoFailedUpdate(Of(one, bad)), "350: near miss: the start of the session is not in the log");
            Check(NoFailedUpdate(Of(begin, one, Cbs("08:05:00", "i", "Session: 31000002_200 finalized. Reboot required: no" + Hr490))), "350: near miss: another session's end");
            Story good = Of(begin, one, Cbs("08:05:00", "i", "Session: 31000001_100 finalized. Reboot required: no [HRESULT = 0x00000000 - S_OK]"));
            Check(good.Problems.Count == 0 && NoFailedUpdate(good), "350: a session that ends well after nothing failed says nothing (" + Said(good) + ")");
        }

        static void UpdateRestart()
        {
            Story s = Of(Cbs("08:00:00", "i", "Exec: Processing package KB5099002."), Cbs("08:00:01", "i", "Reboot required: yes [HRESULT = 0x00000000 - S_OK]"));
            Problem p = Row(s, "restart is needed");
            Check(p != null && ProblemText.RowText(p) == "A restart is needed to finish a Windows update.", "350: a restart line without a KB is not given one (" + Said(s) + ")");
            s = Of(Cbs("08:00:01", "i", "Reboot required: yes, to finish KB5099002"));
            Check(Said(s).IndexOf("KB5099002", StringComparison.Ordinal) >= 0, "350: a restart line with a KB keeps it (" + Said(s) + ")");
        }

        static void SetupLogs()
        {
            string fail = "Failed to install package KB5099002" + Hr490;
            Story s = Of(In("setupact.log", "09:00:00", "e", fail), In("setuperr.log", "09:00:01", "e", "Failed to read a setting. Status = 0xC000000D"));
            Check(NoFailedUpdate(s) && Said(s).IndexOf("Windows update", StringComparison.Ordinal) < 0, "350: a line of Windows Setup is never a Windows update (" + Said(s) + ")");
            Problem p = Row(s, "Windows Setup");
            Check(p != null && p.Status == ProblemStatus.Warning && p.Sentence == "Windows Setup logged 1 error in setuperr.log. LogVice can't tell from these lines whether Setup succeeded.", "350: setuperr.log is a warning without an outcome (" + Said(s) + ")");
            s = Of(In("setupact.log", "09:00:00", "i", "Processing setup object 1 of 40"));
            Check(StoryFind(s, "setup", null) == null, "350: a setup log without errors has no row");
            // No line is taken as an outcome, however it sounds.
            s = Of(In("setupact.log", "09:00:00", "i", "Setup has completed successfully"), In("setupact.log", "09:00:01", "e", "Setup failed with 0x80070070"));
            p = Row(s, "Windows Setup");
            Check(p != null && p.Status == ProblemStatus.Warning && p.Sentence.EndsWith("LogVice can't tell from these lines whether Setup succeeded.", StringComparison.Ordinal) && s.Verdict != StoryVerdict.Problems, "350: the outcome of Setup is not guessed (" + Said(s) + ")");
            Check(StoryEngine.ContextOf(new LogSource("WinSetupMon.log", 0)) == AdviceContext.Setup && StoryEngine.ContextOf(new LogSource("CBS.log", 1)) == AdviceContext.Update
                && StoryEngine.ContextOf(new LogSource("smsts-20261201-145233.log", 2)) == AdviceContext.TaskSequence && StoryEngine.ContextOf(new LogSource("AppEnforce.log", 3)) == AdviceContext.Install
                && StoryEngine.ContextOf(new LogSource("Widget.log", 4)) == AdviceContext.General, "350: the kind of a log is told by its name");
        }

        static void AdviceByLog()
        {
            string update = ErrorAdvice.Next(0x80070490, AdviceContext.Update);
            Check(update == "Check the component store: run DISM /Online /Cleanup-Image /RestoreHealth, then sfc /scannow, then try the update again.", "350: 0x80070490 in servicing is about the component store");
            uint[] codes = { 0x80070002, 0x80070005, 0x80070020, 0x80070070, 0x80070490, 0x800700A1, 0x8007000E, 0x80091007, 0x800704C7, 0x80190193 };
            string[] words = { "task sequence", "smsts", "driver", "MSI", "boot image" };
            AdviceContext[] elsewhere = { AdviceContext.General, AdviceContext.Install, AdviceContext.Update, AdviceContext.Setup };
            List<string> wrong = new List<string>();
            foreach (uint c in codes)
                foreach (AdviceContext a in elsewhere)
                {
                    string t = ErrorAdvice.Next(c, a) ?? "";
                    foreach (string w in words)
                    {
                        // A code of MSI or a driver says so anywhere; the task sequence words belong to the task sequence.
                        if ((w == "task sequence" || w == "smsts" || w == "boot image") && t.IndexOf(w, StringComparison.OrdinalIgnoreCase) >= 0) wrong.Add("0x" + c.ToString("X8") + " " + a + ": " + t);
                    }
                }
            Check(wrong.Count == 0, "350: no advice about a task sequence is shown for another kind of log (" + string.Join("; ", wrong.ToArray()) + ")");
            Check(ErrorAdvice.Next(0x80070490, AdviceContext.TaskSequence).IndexOf("task sequence", StringComparison.OrdinalIgnoreCase) >= 0, "350: the task sequence keeps its own advice");
            Story s = Of(Cbs("08:00:00", "e", "Failed to install package KB5099002" + Hr490));
            Problem p = Row(s, "KB5099002");
            Check(p != null && p.Checks.Count > 0 && p.Checks[0] == update, "350: the failed update's check is about servicing");
        }

        static void NtCodes()
        {
            Check(NtStatus.Text(0xD000003A) != null && NtStatus.Text(0xD000003A) == NtStatus.Text(0xC000003A), "350: 0xD000003A is read as the NT status 0xC000003A (" + NtStatus.Text(0xD000003A) + ")");
            Check((NtStatus.Text(0xD000003A) ?? "").IndexOf("STATUS_OBJECT_PATH_NOT_FOUND", StringComparison.Ordinal) >= 0, "350: with its name");
            Check((NtStatus.Text(0xC000000D) ?? "").IndexOf("STATUS_INVALID_PARAMETER", StringComparison.Ordinal) >= 0, "350: 0xC000000D is STATUS_INVALID_PARAMETER");
            Check(NtStatus.Text(0x83750009) == null && NtStatus.Text(0x80070490) == null, "350: a code that is no NT status is not read as one");
            Check(NtStatus.Text(0xD0FFFFF1) == null, "350: an unknown NT status stays unknown");
        }

        static void MergedRows()
        {
            string[] rows = {
                Cbs("08:00:00", "e", "Failed to install package KB5099002" + Hr490),
                Cbs("08:01:00", "e", "Failed to install package KB5099003" + Hr490),
                Cbs("08:02:00", "e", "Failed to install package KB5099004 [HRESULT = 0x800f0922]") };
            Story s = Of(rows);
            Problem p = Row(s, "2 Windows updates failed");
            Check(p != null && ProblemText.RowText(p) == "2 Windows updates failed with 0x80070490 (element not found): KB5099003, KB5099002.", "350: the same code and check make one row (" + Said(s) + ")");
            Check(Row(s, "KB5099004") != null && s.Problems.Count == 2, "350: another code keeps its own row (" + s.Problems.Count + ")");
            s = Of(rows[0], Cbs("08:01:00", "e", "Applicability of KB5099003 failed with 0x80070490"));
            Check(Row(s, "2 Windows updates") == null && s.Problems.Count == 2, "350: a failure and a logged error are not merged (" + Said(s) + ")");
        }

        static List<Problem> Failures(Story s)
        {
            return s.Problems.FindAll(delegate (Problem p) { return p.Status == ProblemStatus.Failed; });
        }

        static void YearsAndAge()
        {
            long newest = new DateTime(2026, 12, 22, 9, 0, 0).Ticks;
            Check(StoryText.Age(new DateTime(2026, 11, 30).Ticks, newest) == "", "350: 30 days or less is not marked");
            Check(StoryText.Age(new DateTime(2026, 11, 20, 9, 0, 0).Ticks, newest) == "32 days before the newest line", "350: days (" + StoryText.Age(new DateTime(2026, 11, 20, 9, 0, 0).Ticks, newest) + ")");
            Check(StoryText.Age(new DateTime(2026, 2, 5).Ticks, newest) == "10 months before the newest line", "350: months (" + StoryText.Age(new DateTime(2026, 2, 5).Ticks, newest) + ")");
            long a = new DateTime(2025, 12, 1, 14, 17, 0).Ticks, b = new DateTime(2026, 12, 22, 9, 8, 0).Ticks;
            Check(StoryText.Range(a, b, true, true) == "1 Dec 2025 14:17 \u2013 22 Dec 2026 09:08", "350: the range names the years (" + StoryText.Range(a, b, true, true) + ")");
            Check(StoryText.Range(a, b, true, false).IndexOf("2025", StringComparison.Ordinal) < 0, "350: one year, no year");
            // Days from 5 December 2026: -360 is December 2025.
            Story s = Of(Cbs("-360.08:00:00", "e", "Failed to install package KB5099004 [HRESULT = 0x800f0922]"),
                Cbs("-60.08:00:00", "e", "Failed to install package KB5049981 [HRESULT = 0x800f0831]"),
                Cbs("08:00:00", "e", "Failed to install package KB5099002" + Hr490),
                Cbs("08:00:01", "i", "done"));
            Check(s.Years && Failures(s).Count == 3, "350: logs over two years (" + Said(s) + ")");
            List<Problem> f = Failures(s);
            Check(f.Count == 3 && f[0].Sentence.Contains("KB5099002") && f[1].Sentence.Contains("KB5049981") && f[2].Sentence.Contains("KB5099004"), "350: the newest failure is first");
            Check(f.Count == 3 && f[0].Age == "" && f[2].Age.EndsWith("months before the newest line", StringComparison.Ordinal), "350: the old ones say how old they are (" + Said(s) + ")");
            StoryPanel panel = PanelFor(s, 1400);
            Check(panel.RowTimeText(0) == "5 Dec 2026 08:00", "350: the row's time has the year (" + panel.RowTimeText(0) + ")");
            Check(s.Range.Contains("2025") && s.Range.Contains("2026"), "350: the header range has both years (" + s.Range + ")");
            Story near = Of(Cbs("-1.08:00:00", "e", "Failed to install package KB5099004 [HRESULT = 0x800f0922]"), Cbs("08:00:00", "i", "done"));
            Check(!near.Years && Failures(near).Count == 1 && Failures(near)[0].Age == "", "350: two days of one year show no year and no age");
        }

        static string Ts(string file, string time, string msg)
        {
            return file + "|cm|TSManager|" + time + "|i|" + msg;
        }

        static string Start(string file, string time, string step, int pointer)
        {
            return Ts(file, time, "Start executing an instruction. Instruction name: " + step + ". Instruction pointer: " + pointer);
        }

        static string StartAction(string file, string time, string step)
        {
            return Ts(file, time, "Start executing the action " + step);
        }

        static void TaskSequenceRuns()
        {
            const string Old = "smsts-20261204-231749.log", Now = "smsts.log";
            // One run that the rotation cut in two, and finished in the second file.
            Story s = Of(StartAction(Old, "08:00:00", "Partition Disk"), Ts(Old, "08:01:00", "Successfully completed the action (Partition Disk) with the exit win32 code 0"),
                StartAction(Now, "08:02:00", "Apply Operating System"), Ts(Now, "08:03:00", "Successfully completed the action (Apply Operating System) with the exit win32 code 0"),
                Ts(Now, "08:04:00", "Task sequence completed 0x00000000"));
            Check(s.Verdict == StoryVerdict.Healthy && StoryFind(s, "tsrun", "ends") == null, "350: a run over two files is one run that finished (" + Said(s) + ")");
            // Two runs: the first finished, the log of the second stops in a step.
            s = Of(StartAction(Old, "08:00:00", "Partition Disk"), Ts(Old, "08:01:00", "Successfully completed the action (Partition Disk) with the exit win32 code 0"),
                Ts(Old, "08:02:00", "Task sequence completed 0x00000000"),
                Start(Now, "10:00:00", "Partition Disk", 0), Start(Now, "10:01:00", "Apply Operating System", 1));
            Check(StoryFind(s, "tsrun", "finished") != null && Row(s, "LogVice can't see how it ended") != null, "350: each run says how it ended (" + Said(s) + ")");
            Check(Said(s).IndexOf("task sequence failed", StringComparison.OrdinalIgnoreCase) < 0, "350: near miss: a log that stops is not a failure");
            Check(s.Problems.Count > 0 && s.Problems[s.Problems.Count - 1].Status == ProblemStatus.Good, "350: good news is last");
            // A run that fails.
            s = Of(StartAction(Now, "08:00:00", "Install Contoso VPN"), Ts(Now, "08:01:00", "Failed to run the action: Install Contoso VPN. Error: 80070643"),
                Ts(Now, "08:01:01", "Task Sequence Engine failed! Code: enExecutionFail"));
            Check(Row(s, "failed at step 'Install Contoso VPN'") != null, "350: a failed run names the step (" + Said(s) + ")");
            // A code that repeats inside a run that finished.
            List<string> rows = new List<string>();
            rows.Add(StartAction(Now, "08:00:00", "Apply Operating System"));
            for (int k = 0; k < 25; k++) rows.Add("smsts.log|cm|OSDSetup|08:00:" + (10 + k).ToString("00") + "|e|Query returned 0x80041002");
            rows.Add(Ts(Now, "08:01:00", "Successfully completed the action (Apply Operating System) with the exit win32 code 0"));
            rows.Add(Ts(Now, "08:02:00", "Task sequence completed 0x00000000"));
            s = Of(rows.ToArray());
            Problem p = Row(s, "0x80041002");
            Check(s.Verdict != StoryVerdict.Problems && p != null && p.Status == ProblemStatus.Warning && ProblemText.RowText(p).Contains("the task sequence went on"), "350: a repeated code in a finished run stays a warning (" + Said(s) + ")");
            // "after the task sequence completed" says nothing about the run.
            s = Of(StartAction(Now, "08:00:00", "Partition Disk"), Ts(Now, "08:00:30", "Waiting for reboot after the task sequence completed"));
            Check(Row(s, "can't see how it ended") != null, "350: near miss: a later mention of completion is not the end (" + Said(s) + ")");
        }

        static void ExplainForced()
        {
            Store st = StoryStore(
                Cbs("08:04:38", "i", "Missing Current State value for package: Contoso-FoD-Package" + Arch + ", force absent so at least it can be re-installed"),
                Cbs("08:04:38", "e", "Failed to get visibility for package: Contoso-FoD-Package" + Arch + Hr490));
            Story s = StoryOf(st, null);
            Explanation a = Explainer.For(st, 0, s, null, null), b = Explainer.For(st, 1, s, null, null);
            string am = string.Join(" ", a.Means.ToArray()), bm = string.Join(" ", b.Means.ToArray());
            Check(am.StartsWith("CBS found no Current State value for the package Contoso-FoD-Package", StringComparison.Ordinal), "350: explain the forced-absent line (" + am + ")");
            Check(bm.Contains("could not get the visibility") && bm.Contains("forced to absent") && b.Check.Count == 0, "350: explain the line after it, with no advice (" + bm + ")");
        }

        static void AllRows()
        {
            List<string> rows = new List<string>();
            for (int k = 0; k < 14; k++) rows.Add(Cbs("08:" + k.ToString("00") + ":00", "e", "Failed to install package KB50000" + (10 + k) + " [HRESULT = 0x800f09" + (10 + k) + "]"));
            rows.Add("AppEnforce.log|cm|AppEnforce|09:00:00|i|done");
            Story s = Of(rows.ToArray());
            StoryPanel p = new StoryPanel();
            p.Width = 1000;
            p.MaxHeight = 320;
            p.SetStory(s, false);
            p.SetCollapsed(false);
            Check(p.HiddenCount > 1 && p.MoreText == "and " + (p.HiddenCount - 1) + " more problems and warnings, plus 1 note", "350: rows that do not fit are counted (" + p.MoreText + ")");
            p.SetShowAll(true);
            Check(p.ShowsAll && p.HiddenCount == 0 && p.Height <= 320 && p.ScrollMax > 0, "350: all rows, in the same height, scrolled (" + p.Height + ", " + p.ScrollMax + ")");
            p.ScrollTo(int.MaxValue);
            Check(p.ScrollOffset == p.ScrollMax, "350: the last row can be reached");
            p.SetShowAll(false);
            Check(!p.ShowsAll && p.HiddenCount > 0 && p.ScrollOffset == 0, "350: show fewer");
        }

        static void Columns350()
        {
            Check((LogGrid.Whole & System.Windows.Forms.TextFormatFlags.EndEllipsis) == 0, "350: a text that fits is drawn without an ellipsis");
            Store st = StoryStore(In("CbsPersist_20261214081500.log", "08:00:00", "i", "one"), Cbs("08:00:01", "i", "two"));
            LogGrid g = new LogGrid();
            g.Data = st;
            g.MultiFile = true;
            g.Width = 2546;
            g.Height = 600;
            int[] w = g.DrawnWidths();
            int name = System.Windows.Forms.TextRenderer.MeasureText("CbsPersist_20261214081500.log", Fonts.Ui).Width;
            int date = System.Windows.Forms.TextRenderer.MeasureText("2026-11-03 00:00:00.000", Fonts.Mono).Width;
            Check(w[3] >= name, "350: the Log file column shows the whole name (" + w[3] + " >= " + name + ")");
            Check(w[1] >= date, "350: the Date / time column shows the whole date (" + w[1] + " >= " + date + ")");
            g.SetWidth(3, 100);
            g.SetWidth(1, 120);
            w = g.DrawnWidths();
            Check(w[3] == 100 && w[1] == 120, "350: a dragged width is kept");
            g.ResetWidth(2);
            g.ResetWidth(4);
            w = g.DrawnWidths();
            Check(w[3] >= name && w[1] >= date, "350: double-click on the border goes back (" + w[1] + ", " + w[3] + ")");
        }

        static void TwoYearsDemo()
        {
            string dir = Path.Combine(Path.GetTempPath(), "lv350-" + Guid.NewGuid().ToString("N"));
            try
            {
                Story s = StoryOf(Load(Demo.TwoYears(dir)), null);
                string all = Said(s);
                Check(Row(s, "2 Windows updates failed with 0x80070490 (element not found): KB5099003, KB5099002.") != null, "350: demo: the merged row (" + all + ")");
                Check(Row(s, "failed at step 'Install Contoso VPN'") != null && Row(s, "KB5049981 installed after it failed") != null
                    && Row(s, "An error was logged for KB5050021") != null && Row(s, "Windows Setup logged") != null, "350: demo: task sequence, recovery, mention and Setup");
                Check(all.IndexOf("KB5050021 failed", StringComparison.Ordinal) < 0 && s.Years, "350: demo: the mention is not a failure");
            }
            finally
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
        }

        static void Performance350()
        {
            // 1,250,000 rows like CBS.log, a CbsPersist log, setupact.log and setuperr.log over a year.
            Store st = new Store();
            string[] names = { "CBS.log", "CbsPersist_20261214081500.log", "setupact.log", "setuperr.log" };
            LogSource[] src = new LogSource[4];
            for (int s = 0; s < 4; s++) { src[s] = new LogSource(names[s], s); src[s].Format = "cbs"; st.Sources.Add(src[s]); }
            int comp = st.CompId("CBS");
            long t0 = new DateTime(2025, 12, 1, 6, 0, 0).Ticks;
            const int n = 1250000;
            for (int i = 0; i < n; i++)
            {
                int s = i % 4, k = i / 4;
                src[s].CurLine++;
                string m;
                byte sev = 1;
                if (s == 3) { m = "Failed to read a setting. Status = 0xC000000D"; sev = 3; }
                else if (s == 2) m = k % 50 == 0 ? "Processing setup object " + (k % 997) + " returned 0x00000000" : "SP     Operation completed successfully: object " + (k % 997);
                else if (k % 5000 == 1) { m = "Failed to get visibility for package: Contoso-FoD-Package" + Arch + Hr490; sev = 3; }
                else if (k % 5000 == 0) m = "Missing Current State value for package: Contoso-FoD-Package" + Arch + ", force absent so at least it can be re-installed";
                else if (k % 4001 == 2) { m = "Failed to install package KB50" + (10000 + k % 40) + Hr490; sev = 3; }
                else if (k % 301 == 3) m = "Plan: Package: Package_for_KB50" + (10000 + k % 40) + "~31bf3856ad364e35~amd64~~10.0.1.2, current: Installed, pending: Default";
                else m = k % 2 == 0 ? "Appl: detect Parent, Package: Contoso-Package" + Arch + ", applicable: Installed" : "CbsCoreFinalize: PackageTrackerFinalize";
                st.Add(src[s], m, t0 + i * (TimeSpan.TicksPerSecond * 20), 0, sev, comp, 101, -1);
            }
            st.BuildOrder();
            FindingsResult hits = FindingScanner.Scan(st);
            Story story = null;
            long best = long.MaxValue;
            for (int run = 0; run < 2; run++)
            {
                Stopwatch sw = Stopwatch.StartNew();
                story = StoryEngine.Build(st, st.Count, hits, null, null);
                best = Math.Min(best, sw.ElapsedMilliseconds);
            }
            Console.WriteLine("  the story of " + n.ToString("N0", CultureInfo.InvariantCulture) + " CBS and setup rows: " + best + " ms");
            Check(story.Problems.Count > 0, "350: the large set has rows");
            Check(best < 4000, "350: the story of 1,250,000 rows takes " + best + " ms, under 4000 ms");
        }
    }
}
