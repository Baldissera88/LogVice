namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;

    // Cases found in the review of 3.0: the quoting of the helper arguments, what the helper forgets after a failed install,
    // the wheel on a themed scroll bar and long words in the release notes.
    static partial class Program
    {
        static void Review30Tests()
        {
            HelperQuoting();
            HelperForgetsAfterFailure();
            WheelSteps();
            LongWordsInNotes();
        }

        // How Windows splits a command line into arguments (the rules of CommandLineToArgvW for what LogVice writes).
        static List<string> SplitArgs(string line)
        {
            List<string> l = new List<string>();
            int i = 0;
            while (i < line.Length)
            {
                while (i < line.Length && line[i] == ' ') i++;
                if (i >= line.Length) break;
                StringBuilder a = new StringBuilder();
                bool quoted = false;
                while (i < line.Length && (quoted || line[i] != ' '))
                {
                    int bs = 0;
                    while (i < line.Length && line[i] == '\\') { bs++; i++; }
                    if (i < line.Length && line[i] == '"')
                    {
                        a.Append('\\', bs / 2);
                        if (bs % 2 == 1) { a.Append('"'); i++; continue; }
                        quoted = !quoted;
                        i++;
                        continue;
                    }
                    a.Append('\\', bs);
                    if (i < line.Length && (quoted || line[i] != ' ')) { a.Append(line[i]); i++; }
                }
                l.Add(a.ToString());
            }
            return l;
        }

        static void HelperQuoting()
        {
            string args = Updates.HelperArgs(@"C:\Users\Alex\AppData\Local\LogVice\Updates\LogVice-update-2.3.0\LogVice.msi", new string('c', 64), @"C:\Program Files\LogVice\LogVice.exe", 77, new string[] { @"D:\", @"C:\Logs\", "evt:Application" });
            List<string> got = SplitArgs(args);
            Check(got.Count == 8 && got[5] == @"D:\" && got[6] == @"C:\Logs" && got[7] == "evt:Application", "a drive root among the logs to open again reads as one argument, and the ones after it stay apart");
            Check(Updates.Quote(@"C:\a b\") == "\"C:\\a b\\\\\"" && Updates.Quote("x\"y") == "\"xy\"" && Updates.Quote(null) == "\"\"", "a quoted argument doubles its last backslashes and has no quotes inside");
            List<string> start = SplitArgs(Updates.Quote(@"E:\") + " " + Updates.Quote(@"C:\Logs\a.log"));
            Check(start.Count == 2 && start[0] == @"E:\" && start[1] == @"C:\Logs\a.log", "LogVice started again by the helper gets each log as its own argument");
        }

        static void HelperForgetsAfterFailure()
        {
            string file = Path.Combine(Path.Combine(Path.GetTempPath(), "LogVice-update-9.9.8"), "LogVice.msi");
            UpdateJob j = Job(true, file);
            RecordedUpdate ui = new RecordedUpdate();
            bool forgot = false;
            j.Close = delegate { return null; };
            j.Install = delegate { return "Windows Installer stopped with code 1603."; };
            j.StartAgain = delegate { return null; };
            j.ForgetExpected = delegate { forgot = true; };
            j.Run(ui);
            Check(forgot && j.Result == 1, "after a failed install the helper forgets the version, so the old LogVice does not say it was installed");

            j = Job(true, file);
            ui = new RecordedUpdate();
            forgot = false;
            j.Close = delegate { return null; };
            j.Install = delegate { return null; };
            j.StartAgain = delegate { return null; };
            j.ForgetExpected = delegate { forgot = true; };
            j.Run(ui);
            Check(!forgot && j.Result == 0, "after a good install the version is kept, so the next start can check it");

            j = Job(true, file);
            ui = new RecordedUpdate();
            ui.Choices.Enqueue(UpdateChoice.Retry);
            int tries = 0;
            forgot = false;
            j.Close = delegate { return null; };
            j.Install = delegate { return ++tries == 1 ? "Another installation is running." : null; };
            j.StartAgain = delegate { return null; };
            j.ForgetExpected = delegate { forgot = true; };
            j.Run(ui);
            Check(!forgot && j.Result == 0, "a Retry that worked keeps the version too");
        }

        static void WheelSteps()
        {
            Check(ScrollMath.Wheel(120, 80) == 80 && ScrollMath.Wheel(-240, 80) == -160, "one notch of the wheel moves one step");
            Check(ScrollMath.Wheel(30, 80) == 20 && ScrollMath.Wheel(-60, 80) == -40, "a touchpad that sends less than a notch still scrolls");
        }

        static void LongWordsInNotes()
        {
            Func<string, int> measure = delegate (string s) { return s.Length * 7; };
            string word = @"C:\Users\Admin\AppData\Local\LogVice\Updates\LogVice-update-3.0.0\install.log";
            List<string> parts = NotesView.BreakWord(word, 100, measure);
            bool fit = true;
            foreach (string p in parts) if (measure(p) > 100 || p.Length == 0) fit = false;
            Check(parts.Count > 1 && fit && string.Concat(parts.ToArray()) == word, "a word wider than the line is broken into parts that fit, and nothing is lost");
            List<string> narrow = NotesView.BreakWord("abc", 3, measure);
            Check(narrow.Count == 3 && narrow[0] == "a", "a line narrower than one character still takes one character at a time");
        }
    }
}
