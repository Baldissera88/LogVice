namespace LogVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The Views place: the manage-views page of the classic layout, inside the window.
    public sealed class ViewsPage : ShellPage
    {
        readonly PageHead head = new PageHead();
        readonly FlatButton bSave = new FlatButton("Save the current view…", Glyph.Save);
        readonly Func<ViewsForm> make;
        readonly Func<bool> canSave;
        readonly Action<SavedView> open;
        readonly Action save, leave;
        ViewsForm form;

        public ViewsPage(Func<ViewsForm> make, Func<bool> canSave, Action<SavedView> open, Action save, Action leave)
        {
            this.make = make;
            this.canSave = canSave;
            this.open = open;
            this.save = save;
            this.leave = leave;
            AccessibleName = "Views";
            AccessibleRole = AccessibleRole.Pane;
            bSave.Outline = true;
            bSave.Click += delegate { this.save(); if (form != null) form.Build(); };
            head.AddRight(bSave);
            head.Set("Views", "A view is logs and a filter together. Ctrl+1 to Ctrl+9 open the first nine.");
        }

        public override string Id { get { return ShellPlaces.Views; } }
        public override string Title { get { return "Views"; } }
        public override Control Head { get { return head; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            End();
            form = make();
            form.OpenRequested += delegate (SavedView v) { open(v); };
            form.LeaveRequested += delegate { leave(); };
            form.Build();
            form.Retheme(Theme);
            form.EmbedIn(this);
            RefreshPage();
        }

        public override void Deactivate()
        {
            End();
        }

        void End()
        {
            if (form == null) return;
            ViewsForm f = form;
            form = null;
            f.EndEmbedded();
            f.Dispose();
        }

        public override void RefreshPage()
        {
            bSave.Enabled = canSave();
            if (form != null) form.Build();
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            head.ApplyTheme(t);
            bSave.ApplyTheme(t);
            if (form != null) form.Retheme(t);
        }

        public override void Shot(ShotRequest r)
        {
            RefreshPage();
        }

        public override void FocusFirst()
        {
            if (form != null) form.Focus();
        }
    }

    public sealed partial class MainForm
    {
        IShellPage MakeViewsPage()
        {
            return new ViewsPage(
                delegate { return new ViewsForm(theme, viewStore); },
                delegate { return st.Sources.Count > 0 && !loading && cmp == null; },
                delegate (SavedView v) { OpenView(v); },
                delegate { SaveCurrentView(); },
                LeaveEmbedded);
        }

        // Esc on a page that holds a dialog: back to where the user came from, else Home.
        void LeaveEmbedded()
        {
            if (places != null && places.CanBack) ShellNavGo(false);
            else ShowPlace(ShellPlaces.Home, null, true);
        }
    }
}
