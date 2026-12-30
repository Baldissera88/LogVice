namespace LogVice
{
    using System;
    using System.Diagnostics;
    using System.Threading;
    using System.Windows.Forms;
    using Vice.Shared;

    // The version chip and the update bar on Home and on the classic start page: LogVice's side of src/VersionCard.cs and src/Ui.VersionCard.cs.
    public sealed partial class MainForm
    {
        VersionCardDriver versionDriver;

        // One model for the window; the classic start page and Home each have a chip and a bar that show it.
        VersionCardDriver VersionDriver
        {
            get
            {
                if (versionDriver != null) return versionDriver;
                versionDriver = new VersionCardDriver(new CardHost(this), this);
                if (Program.Options.Shot != null) VersionHost.Shot(versionDriver.Model, Program.Options.UpdateState, Program.Version, DateTime.Now);
                // The check starts after the first paint. The chip shows it from the start, so it does not change size then.
                else if (!eggMode && Updates.Enabled) versionDriver.Model.State = VersionCardState.Checking;
                FormClosed += delegate { versionDriver.Dispose(); };
                UpdatesUi.Checked = delegate (UpdateInfo r) { versionDriver.Model.Learned(VersionHost.ToCard(r)); };
                UpdatesUi.SettingChanged = delegate { versionDriver.Model.Refresh(); };
                return versionDriver;
            }
        }

        // One chip and one bar for each page; both show the one model of the window.
        VersionChip NewVersionChip()
        {
            VersionChip c = new VersionChip(VersionDriver.Model);
            c.Font = Fonts.Small;
            c.UiScale = Dpi.Scale;
            c.Animate = Program.Options.Shot == null;
            c.Activated += delegate { OpenSettings(SettingsCatalog.Updates); };
            return c;
        }

        VersionBar NewVersionBar()
        {
            VersionBar b = new VersionBar(VersionDriver.Model);
            b.Font = Fonts.Ui;
            b.UiScale = Dpi.Scale;
            return b;
        }

        // The check at once when the window is shown, then every 6 hours. Not in a picture: it shows its made-up state.
        void OpenVersionCard()
        {
            if (Program.Options.Shot != null) return;
            VersionDriver.Open();
        }

        const string DismissedKey = "UpdateBarDismissed";

        sealed class CardHost : IVersionHost
        {
            readonly MainForm f;
            bool? msi;

            public CardHost(MainForm f) { this.f = f; }

            public string Product { get { return "LogVice"; } }
            public string Version { get { return Program.Version; } }
            public string BuildDate { get { return Program.BuildDate; } }

            public bool IsMsi
            {
                get
                {
                    if (Program.Options.Shot != null) return true;
                    if (!msi.HasValue) msi = Updates.IsInstalled;
                    return msi.Value;
                }
            }

            public VersionCardColors Colors
            {
                get
                {
                    Theme t = f.theme ?? Theme.Light();
                    VersionCardColors c = new VersionCardColors();
                    c.Back = t.Bg.ToArgb();
                    c.Card = t.Card.ToArgb();
                    c.Line = t.Stroke.ToArgb();
                    c.Text = t.Text.ToArgb();
                    c.Text2 = t.Text2.ToArgb();
                    c.Accent = t.Accent.ToArgb();
                    c.OnAccent = t.OnAccent.ToArgb();
                    c.Hover = t.Hover.ToArgb();
                    c.Ok = t.OkFg.ToArgb();
                    c.Warn = t.WarnFg.ToArgb();
                    c.Err = t.ErrFg.ToArgb();
                    return c;
                }
            }

            // Every reason of the gate except the policy, which the card says by itself.
            public string Quiet { get { return UpdateGate.ForThisDevice(Program.Options.Shot != null, true); } }

            public bool PolicyOff { get { return Updates.BlockedByPolicy; } }

            // LogVice has one policy value for both: DisableUpdateCheck. A picture can show the bar without Update.
            public bool InstallOff { get { return Program.Options.Shot != null && Program.Options.UpdateState == "noinstall"; } }

            public bool CheckOn { get { return Updates.Enabled; } }

            // The newest version whose bar was closed. A picture never reads or writes it.
            string shotDismissed;
            public string DismissedVersion
            {
                get { return Program.Options.Shot != null ? shotDismissed : Settings.Get(DismissedKey); }
                set
                {
                    if (Program.Options.Shot != null) shotDismissed = value;
                    else Settings.Set(DismissedKey, value ?? "");
                }
            }

            public void CheckNow(Action<VersionCheck> done)
            {
                // While an install runs, the answer that started it stays.
                if (f.installingUpdate && UpdatesUi.Last != null) { done(VersionHost.ToCard(UpdatesUi.Last)); return; }
                Updates.CheckAsync(delegate (UpdateInfo r)
                {
                    f.SafeInvoke(delegate { f.UpdateFound(r); });
                    done(VersionHost.ToCard(r));
                }, f.versionDriver != null && f.versionDriver.Model.Manual);
            }

            // Looks at the release again, then installs what it found, as Install in the status bar does. InstallUpdate
            // opens the release page when the files cannot be installed, and says so when a collection of logs runs.
            public void Install(VersionCheck shown, Action<VersionCheck> resolved)
            {
                UpdateInfo old = f.pendingUpdate ?? UpdatesUi.Last;
                Thread th = new Thread(delegate ()
                {
                    UpdateInfo fresh = null;
                    try { fresh = Updates.Check(true); }
                    catch (Exception) { fresh = null; }
                    UpdateInfo go = VersionHost.PickForInstall(old, fresh);
                    resolved(fresh != null && fresh.Error == null ? VersionHost.ToCard(fresh) : null);
                    f.SafeInvoke(delegate
                    {
                        if (fresh != null && fresh.Error == null) f.UpdateFound(fresh);
                        if (go == null)
                        {
                            f.pendingUpdate = null;
                            if (f.updateNote != null) f.updateNote.Visible = false;
                            return;
                        }
                        f.InstallUpdate(go);
                    });
                });
                th.IsBackground = true;
                th.Start();
            }

            public void WhatsNew()
            {
                UpdateInfo r = f.pendingUpdate ?? UpdatesUi.Last;
                if (r != null && r.Newer && !string.IsNullOrEmpty(r.Notes))
                {
                    using (NotesForm d = new NotesForm(f.theme, "What's new", "What's new in LogVice " + r.Latest, "You have " + Program.Version + ".", r.Notes))
                    {
                        d.AddButton("Release page", DialogResult.Retry, false);
                        if (d.ShowDialog(f) == DialogResult.Retry) UpdatesUi.OpenUrl(r.Url);
                    }
                    return;
                }
                if (r != null && r.Newer) { UpdatesUi.OpenUrl(r.Url); return; }
                f.ShowAllNotes();
            }
        }
    }
}
