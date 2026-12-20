namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // Waiting for another installation: the wait loop with an injected busy check and clock, the retry on 1618, the texts.
    static partial class Program
    {
        sealed class FakeClock
        {
            public DateTime T = new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc);
            public int Sleeps;
            public DateTime Now() { return T; }
            public void Sleep(int ms) { Sleeps++; T = T.AddMilliseconds(ms); }
        }

        sealed class Held : IDisposable
        {
            public int Open, Closed;
            public IDisposable Take() { Open++; return this; }
            public void Dispose() { Closed++; }
        }

        static void UpdateWaitTests()
        {
            WaitLoop();
            RetryOn1618();
            WaitTexts();
        }

        static void WaitLoop()
        {
            TimeSpan ten = TimeSpan.FromMinutes(10);
            FakeClock c = new FakeClock();
            int told = 0;
            WaitResult r = InstallerWait.Wait(delegate { return false; }, c.Now, c.Sleep, delegate { return false; }, ten, delegate { told++; });
            Check(r == WaitResult.Free && c.Sleeps == 0 && told == 0, "a free Windows Installer is not waited for and nothing is said");

            c = new FakeClock();
            int polls = 0;
            told = 0;
            r = InstallerWait.Wait(delegate { return ++polls <= 3; }, c.Now, c.Sleep, delegate { return false; }, ten, delegate { told++; });
            Check(r == WaitResult.Free && c.Sleeps == 3 && told == 1 && c.T == new FakeClock().T.AddSeconds(6), "a busy one is polled every 2 seconds and the wait is announced once");

            c = new FakeClock();
            r = InstallerWait.Wait(delegate { return true; }, c.Now, c.Sleep, delegate { return false; }, ten, null);
            Check(r == WaitResult.TimedOut && c.T == new FakeClock().T.AddMinutes(10) && c.Sleeps == 300, "a busy one for longer than 10 minutes ends the wait");

            c = new FakeClock();
            r = InstallerWait.Wait(delegate { return true; }, c.Now, c.Sleep, delegate { return c.Sleeps >= 5; }, ten, null);
            Check(r == WaitResult.Stopped && c.Sleeps == 5, "Close during the wait stops it");

            c = new FakeClock();
            Check(!InstallerWait.Pause(TimeSpan.FromSeconds(30), c.Now, c.Sleep, delegate { return c.Sleeps >= 2; }) && InstallerWait.Pause(TimeSpan.FromSeconds(30), c.Now, c.Sleep, delegate { return false; }), "a pause between tries can be stopped");
        }

        static UpdateJob WaitJob(FakeClock c, Held h, Func<int> run)
        {
            UpdateJob j = Job(true, Path.Combine(Path.GetTempPath(), "LogVice-update-9.9.9", "LogVice.msi"));
            j.Close = delegate { return null; };
            j.StartAgain = delegate { return null; };
            j.Now = c.Now;
            j.Sleep = c.Sleep;
            j.Hold = h.Take;
            j.RunMsi = run;
            return j;
        }

        static void RetryOn1618()
        {
            // Busy for a while, then free: waits, shows the wait, installs once.
            FakeClock c = new FakeClock();
            Held h = new Held();
            int polls = 0, runs = 0;
            UpdateJob j = WaitJob(c, h, delegate { runs++; return 0; });
            j.Busy = delegate { return ++polls <= 4; };
            bool forgot = false;
            j.ForgetExpected = delegate { forgot = true; };
            RecordedUpdate ui = new RecordedUpdate();
            j.Run(ui);
            Check(runs == 1 && j.Result == 0 && !forgot && h.Open == 1 && h.Closed == 1, "after the wait the MSI is installed once, and the checked file was held for it");
            Check(ui.Texts.Contains(InstallerWait.WaitText) && ui.Texts[ui.Texts.Count - 2].StartsWith("Installing LogVice 9.9.9", StringComparison.Ordinal), "the window says it waits, then goes back to installing");

            // 1618 twice, then success: retried, 30 seconds apart at least.
            c = new FakeClock();
            h = new Held();
            List<DateTime> at = new List<DateTime>();
            FakeClock cc = c;
            j = WaitJob(c, h, delegate { at.Add(cc.T); return at.Count < 3 ? 1618 : 0; });
            j.Busy = delegate { return false; };
            ui = new RecordedUpdate();
            j.Run(ui);
            Check(at.Count == 3 && j.Result == 0 && (at[1] - at[0]).TotalSeconds >= 30 && (at[2] - at[1]).TotalSeconds >= 30 && h.Open == 1 && h.Closed == 1, "1618 is tried again 30 seconds later, with the same held file");

            // 1618 every time: 1 + 3 runs, then the failure, and the version is forgotten.
            c = new FakeClock();
            h = new Held();
            runs = 0;
            cc = c;
            j = WaitJob(c, h, delegate { runs++; return 1618; });
            j.Busy = delegate { return false; };
            forgot = false;
            j.ForgetExpected = delegate { forgot = true; };
            ui = new RecordedUpdate();
            j.Run(ui);
            Check(runs == 4 && j.Result == 1 && ui.LastMessage == InstallerWait.BusyFailure && forgot && h.Closed == 1, "after 3 retries the failure is shown and UpdateExpected is forgotten");
            Check(ui.Steps().Contains("Failed"), "the failure has its choices (Retry, Release page, Close)");

            // Busy past 10 minutes: no msiexec at all.
            c = new FakeClock();
            h = new Held();
            runs = 0;
            j = WaitJob(c, h, delegate { runs++; return 0; });
            j.Busy = delegate { return true; };
            ui = new RecordedUpdate();
            j.Run(ui);
            Check(runs == 0 && ui.LastMessage == InstallerWait.BusyFailure && c.T == new FakeClock().T.AddMinutes(10), "busy for 10 minutes: no install is started and the failure is shown");

            // Closed while waiting: no failure window, LogVice starts again.
            c = new FakeClock();
            h = new Held();
            runs = 0;
            j = WaitJob(c, h, delegate { runs++; return 0; });
            j.Busy = delegate { return true; };
            ui = new RecordedUpdate();
            FakeClock c2 = c;
            j.Sleep = delegate (int ms) { c2.Sleep(ms); if (c2.Sleeps == 3) ui.Stop = true; };
            forgot = false;
            j.ForgetExpected = delegate { forgot = true; };
            j.Run(ui);
            Check(runs == 0 && !ui.Steps().Contains("Failed") && j.Result == 1 && forgot && ui.Steps().EndsWith("Starting,Finish", StringComparison.Ordinal), "closing the window while waiting stops the update and starts LogVice again");

            // Other exit codes are not retried.
            c = new FakeClock();
            runs = 0;
            j = WaitJob(c, new Held(), delegate { runs++; return 1603; });
            j.Busy = delegate { return false; };
            ui = new RecordedUpdate();
            j.Run(ui);
            Check(runs == 1 && ui.LastMessage.Contains("1603"), "only 1618 is tried again");
        }

        static void WaitTexts()
        {
            Check(InstallerWait.WaitText == "Waiting for another installation to finish\u2026", "the wait text");
            Check(InstallerWait.BusyFailure == "Another installation kept Windows Installer busy for 10 minutes. LogVice will try again the next time it updates. Retry now, or try later.", "the failure text after the retries");
            Check(InstallerWait.PollMs == 2000 && InstallerWait.Retries == 3 && InstallerWait.RetryGap.TotalSeconds == 30 && InstallerWait.Limit.TotalMinutes == 10, "poll every 2 s, 3 retries 30 s apart, 10 minutes");
            InstallerWait.MutexBusy();
        }
    }
}
