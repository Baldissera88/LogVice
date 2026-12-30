namespace LogVice
{
    using System;
    using System.Drawing;
    using System.Windows.Forms;

    // The Findings place: the known problems of the open logs on a page of their own. The panel is the one of the log list,
    // moved here while the page is shown.
    public sealed class FindingsPage : ShellPage
    {
        readonly PageHead head = new PageHead();
        readonly FlatButton bBeside = new FlatButton("Show beside the list  F6", Glyph.Rows);
        readonly Func<string> files, summary;
        readonly Action<Control> take, give;
        readonly Action<string> reveal;
        readonly Action beside;
        string rule;

        public FindingsPage(Func<string> files, Func<string> summary, Action<Control> take, Action<Control> give, Action<string> reveal, Action beside)
        {
            this.files = files;
            this.summary = summary;
            this.take = take;
            this.give = give;
            this.reveal = reveal;
            this.beside = beside;
            AccessibleName = "Findings";
            AccessibleRole = AccessibleRole.Pane;
            bBeside.Outline = true;
            bBeside.Click += delegate { this.beside(); };
            head.AddRight(bBeside);
        }

        public override string Id { get { return ShellPlaces.Findings; } }
        public override string Title { get { return "Findings"; } }
        public override Control Head { get { return head; } }

        public override void Activate(ShellContext ctx, string state)
        {
            base.Activate(ctx, state);
            rule = PlaceState.Get(state, "rule");
            take(this);
            RefreshPage();
            if (rule != null) reveal(rule);
        }

        public override void Deactivate()
        {
            give(this);
        }

        public override string SaveState()
        {
            return rule == null ? null : "rule=" + rule;
        }

        public void SetRule(string id)
        {
            if (rule == id) return;
            rule = id;
            RaiseStateChanged();
        }

        public override void RefreshPage()
        {
            string f = files();
            head.Set(string.IsNullOrEmpty(f) ? "Findings" : "Findings in " + f, summary());
        }

        public override void Shot(ShotRequest r)
        {
            if (r != null && r.Select != null) reveal(r.Select);
        }

        public override void ApplyTheme(Theme t)
        {
            base.ApplyTheme(t);
            head.ApplyTheme(t);
            bBeside.ApplyTheme(t);
        }

        public override void FocusFirst()
        {
            foreach (Control c in Controls) { FindingsPanel p = c as FindingsPanel; if (p != null) p.FocusFirst(); }
        }
    }

    public sealed partial class MainForm
    {
        // The panel is on the Findings page now. It goes back to the log list when the page goes away.
        bool fdInPage;
        // The place of the panel among the children of content, so it goes back where it was.
        int fdIndex;

        IShellPage MakeFindingsPage()
        {
            return new FindingsPage(FindingsFiles, FindingsSummaryText, FindingsToPage, FindingsFromPage,
                delegate (string id) { if (fdPanel != null) fdPanel.Reveal(id); },
                delegate { ShowFindingsBeside(); });
        }

        string FindingsFiles()
        {
            if (st.Sources.Count == 0) return "";
            string first = st.Sources[0].Name;
            return st.Sources.Count > 1 ? first + " and " + (st.Sources.Count - 1) + " more" : first;
        }

        string FindingsSummaryText()
        {
            if (!FindingsOn) return "Known problems are turned off.";
            if (st.Sources.Count == 0 || cmp != null) return "Open some logs to see the known problems in them.";
            if (loading || fdBusy > 0) return fdResult.Any ? fdResult.KindsSummary() + ". Still looking\u2026" : "Looking for known problems\u2026";
            return fdResult.Any ? fdResult.KindsSummary() : "No known problems found";
        }

        void FindingsToPage(Control host)
        {
            if (fdPanel == null || fdInPage) return;
            fdInPage = true;
            // Its place among the children of content now, which is where it goes back to.
            fdIndex = content.Controls.GetChildIndex(fdPanel);
            fdPanel.PageMode = true;
            content.Controls.Remove(fdPanel);
            fdPanel.Dock = DockStyle.Fill;
            host.Controls.Add(fdPanel);
            fdPanel.Visible = true;
            SyncFindings();
        }

        // Back to the log list, at the place it had among the children of content.
        void FindingsFromPage(Control host)
        {
            if (fdPanel == null || !fdInPage) return;
            fdInPage = false;
            host.Controls.Remove(fdPanel);
            fdPanel.PageMode = false;
            fdPanel.Dock = DockStyle.Right;
            content.Controls.Add(fdPanel);
            content.Controls.SetChildIndex(fdPanel, Math.Min(fdIndex, content.Controls.Count - 1));
            SyncFindings();
        }

        // Rows of a finding or its first row were asked for on the page: the log list shows first.
        void LeaveFindingsPage()
        {
            if (fdInPage) ShowPlace(ShellPlaces.Logs, null, true);
        }
    }
}
