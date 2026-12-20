namespace LogVice.Tests
{
    using System;
    using System.IO;
    using Vice.Shared;

    // LogVice's side of the version card: the answers of Updates in the card's words, what Update installs, the quiet
    // places, the pictures, and that both start pages show the card.
    static partial class Program
    {
        static void VersionCardTests()
        {
            Vice.Shared.Tests.VersionCardTests.Run(Check);
            VersionHostAnswers();
            VersionHostPick();
            VersionHostQuiet();
            VersionHostShots();
            VersionHostWired();
        }

        static UpdateInfo VInfo(string latest, bool newer, string error)
        {
            UpdateInfo r = new UpdateInfo();
            r.Latest = latest;
            r.Newer = newer;
            r.Error = error;
            r.CheckedUtc = new DateTime(2026, 12, 16, 7, 41, 0, DateTimeKind.Utc);
            return r;
        }

        static void VersionHostAnswers()
        {
            Check(VersionHost.ToCard(null) == null, "card: no answer gives none");
            VersionCheck c = VersionHost.ToCard(VInfo("3.1.0", true, null));
            Check(c.Latest == "3.1.0" && c.Newer && c.Error == null && c.CheckedUtc.Hour == 7, "card: a newer release");
            c = VersionHost.ToCard(VInfo(null, true, "GitHub could not be reached."));
            Check(!c.Newer && c.Error == "GitHub could not be reached.", "card: an error is never news");
            UpdateInfo pub = VInfo("9.9.9", true, null);
            Check(Updates.StillPublishing(pub) && !VersionHost.ToCard(pub).Newer && VersionHost.ToCard(pub).Error != null, "card: a release still being published says so");
        }

        static void VersionHostPick()
        {
            UpdateInfo shown = VInfo("3.1.0", true, null);
            UpdateInfo later = VInfo("3.1.1", true, null);
            Check(VersionHost.PickForInstall(shown, later) == later, "Update: the release looked at again is installed");
            Check(VersionHost.PickForInstall(shown, null) == shown, "Update: a look that failed keeps the card's release");
            Check(VersionHost.PickForInstall(shown, VInfo(null, false, "GitHub could not be reached.")) == shown, "Update: a look with an error keeps it too");
            Check(VersionHost.PickForInstall(shown, VInfo(LogVice.Program.Version, false, null)) == null, "Update: nothing when GitHub now says this is the latest");
        }

        static void VersionHostQuiet()
        {
            UpdateContext c = new UpdateContext();
            c.Window = true;
            c.Policy = true;
            Check(VersionHost.Quiet(c) == null && c.Policy, "card: the policy is not a quiet place, the card says it by itself");
            c.WinPE = true;
            Check(VersionHost.Quiet(c) == "No update check in Windows PE.", "card: Windows PE is quiet");
            c = new UpdateContext();
            Check(VersionHost.Quiet(c) == UpdateGate.NoWindow, "card: no window, no check");
            Check(VersionHost.Quiet(null) == UpdateGate.NoWindow, "card: no context, no check");
            foreach (string what in new string[] { "System", "TaskSequence", "Oobe", "Screenshot" })
            {
                UpdateContext q = new UpdateContext();
                q.Window = true;
                typeof(UpdateContext).GetField(what).SetValue(q, true);
                Check(VersionHost.Quiet(q) != null, "card: quiet when " + what);
            }
        }

        sealed class VHost : IVersionHost
        {
            public string Product { get { return "LogVice"; } }
            public string Version { get { return "3.0.3"; } }
            public string BuildDate { get { return "16 December 2026"; } }
            public bool IsMsi { get { return true; } }
            public VersionCardColors Colors { get { return new VersionCardColors(); } }
            public string Quiet { get { return null; } }
            public bool PolicyOff { get { return false; } }
            public bool InstallOff { get { return false; } }
            public bool CheckOn { get { return true; } }
            public string DismissedVersion { get { return ""; } set { } }
            public void CheckNow(Action<VersionCheck> done) { }
            public void Install(VersionCheck shown, Action<VersionCheck> resolved) { }
            public void WhatsNew() { }
        }

        static void VersionHostShots()
        {
            DateTime day = new DateTime(2026, 12, 16, 12, 0, 0, DateTimeKind.Local);
            string[] want = { "Checking for updates\u2026", "Up to date, checked at 08:41", "3.1.0 is ready", "GitHub could not be reached", "Update check is off", "Updates are managed by your organization", "3.1.0 is ready", "GitHub asked LogVice to wait. It checks again after 10:42", "The connection to GitHub was not trusted. A proxy that inspects HTTPS may be in the way" };
            for (int k = 0; k < VersionHost.ShotStates.Length; k++)
            {
                VersionCardModel m = new VersionCardModel(new VHost());
                VersionHost.Shot(m, VersionHost.ShotStates[k], "3.0.3", day);
                Check(want[k] == m.View().Status, "picture of the chip: " + VersionHost.ShotStates[k]);
            }
            VersionCardModel rd = new VersionCardModel(new VHost());
            VersionHost.Shot(rd, "ready", "3.0.3", day);
            VersionCardModel of = new VersionCardModel(new VHost());
            VersionHost.Shot(of, "offline", "3.0.3", day);
            Check(rd.State == VersionCardState.Available && rd.View().BarVisible && rd.View().BarText.EndsWith("3.1.0 is ready"), "picture of the bar: ready");
            Check(of.State == VersionCardState.Failed && of.View().Dot == ChipDot.Grey, "picture of the chip: offline");
            VersionCardModel d = new VersionCardModel(new VHost());
            VersionHost.Shot(d, null, "3.0.3", day);
            Check(d.State == VersionCardState.UpToDate, "picture of the chip: up to date when no state is given");
            Check(VersionHost.NextMinor("3.0.3") == "3.1.0" && VersionHost.NextMinor("x") == "3.1.0" && VersionHost.NextMinor("4.9.1") == "4.10.0", "picture of the chip: the next version");
            StartOptions o = StartOptions.Parse(new string[] { "--update", "Available", "--shot", "x.png" });
            Check(o.UpdateState == "available" && o.Ignored.Count == 0, "--update takes the state of the chip for a picture");
            Check(StartOptions.Parse(new string[] { "--update" }).Ignored.Count == 1, "--update without a state is said to be ignored");
        }

        static string VSrc(string name)
        {
            return File.ReadAllText(Path.Combine("src", name));
        }

        static void VersionHostWired()
        {
            Check(VSrc("Ui.MainForm.cs").Contains("start.SetVersion(NewVersionChip(), NewVersionBar());"), "chip and bar on the classic start page");
            Check(VSrc("Ui.V3Home.cs").Contains("p.SetVersion(NewVersionChip(), NewVersionBar());"), "chip and bar on Home");
            Check(VSrc("Ui.VersionHost.cs").Contains("OpenSettings(SettingsCatalog.Updates)"), "the chip opens Settings > Updates");
            string up = VSrc("Ui.Update.cs");
            Check(up.Contains("OpenVersionCard();") && !up.Contains("FirstCheckAfter.TotalMilliseconds"), "the check at open is the driver's, with no delay");
            Check(Updates.FirstCheckAfter == TimeSpan.Zero, "no waiting before the first check");
            Check(VSrc("Ui.VersionHost.cs").Contains("if (Program.Options.Shot != null) return;"), "no check in a picture");
            Check(VSrc("Ui.VersionHost.cs").Contains("UpdateGate.ForThisDevice(Program.Options.Shot != null, true)"), "the policy is its own state, not a quiet place");
        }
    }
}
