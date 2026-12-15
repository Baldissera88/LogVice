namespace LogVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The Settings place: the Settings dialog of the classic layout, inside the window. A new dialog is made each time the
    // page is shown, so it reads what is saved now.
    public sealed class SettingsPage : ShellPage
    {
        readonly Func<string, string, SettingsDialog> make;
        readonly Action<SettingsDialog> closed;
        readonly Action leave;
        SettingsDialog dialog;

        public SettingsPage(Func<string, string, SettingsDialog> make, Action<SettingsDialog> closed, Action leave)
        {
            this.make = make;
            this.closed = closed;
            this.leave = leave;
            AccessibleName = "Settings";
            AccessibleRole = AccessibleRole.Pane;
        }

        public override string Id { get { return ShellPlaces.Settings; } }
        public override string Title { get { return "Settings"; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            End();
            string page = PlaceState.Get(state, "page");
            string setting = PlaceState.Get(state, "setting");
            dialog = make(page, setting);
            dialog.LeaveRequested += delegate { leave(); };
            dialog.PageShown += delegate { RaiseStateChanged(); };
            dialog.Retheme(Theme);
            dialog.EmbedIn(this);
            if (setting != null) dialog.ShowPage(SettingsCatalog.Find(setting) != null ? SettingsCatalog.Find(setting).Page : page, setting);
        }

        public override void Deactivate()
        {
            End();
        }

        void End()
        {
            if (dialog == null) return;
            SettingsDialog d = dialog;
            dialog = null;
            d.EndEmbedded();
            closed(d);
            d.Dispose();
        }

        public override void Shot(ShotRequest r)
        {
            // The dialog was made for the state: a subject or a setting.
        }

        public override string SaveState()
        {
            return dialog == null ? null : PlaceState.Make("page", dialog.CurrentPage);
        }

        public override bool FocusSearch()
        {
            if (dialog == null) return false;
            dialog.FocusSearch();
            return true;
        }

        public override bool HandleKey(Keys keyData)
        {
            if (dialog != null && keyData == Keys.Escape && dialog.SearchHasText) { dialog.ClearSearch(); return true; }
            return false;
        }

        public override void FocusFirst()
        {
            if (dialog != null) dialog.FocusSearch();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            if (dialog != null) dialog.Follow(t);
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeSettingsPage()
        {
            return new SettingsPage(
                delegate (string page, string setting)
                {
                    Telemetry.Count("settings");
                    SettingsDialog d = new SettingsDialog(theme, page ?? SettingsCatalog.Remembered(Settings.Get(SettingsCatalog.LastPagePref)), localLocations, LayoutChoice.New);
                    settingsOpen = d;
                    WireSettings(d);
                    return d;
                },
                delegate (SettingsDialog d)
                {
                    if (settingsOpen == d) settingsOpen = null;
                    AfterSettings(d);
                },
                LeaveEmbedded);
        }
    }
}
