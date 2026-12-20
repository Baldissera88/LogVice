namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Drawing;
    using System.Globalization;
    using System.Text;
    using System.Threading.Tasks;
    using System.Windows.Forms;

    // The scan for known problems: it runs when logs are read and feeds the explanations and the problem list.
    public sealed partial class MainForm
    {
        FindingScanner fdScan;
        readonly FindingAlerts fdAlerts = new FindingAlerts();
        FindingsResult fdResult = FindingsResult.None;
        int fdBusy;

        static bool FindingsOn
        {
            get { return Settings.GetBool("Findings", true); }
        }

        void FindingsStart()
        {
            StoryBegin();
            FindingsClear();
            fdAlerts.Reset();
            if (!FindingsOn || cmp != null || st.Count == 0 || st.Sources.Count == 0) return;
            fdScan = new FindingScanner(st);
            RunFindings();
        }

        // The rows of the old logs are gone or about to be: forget what was found.
        void FindingsClear()
        {
            if (fdScan != null) fdScan.Cancel();
            fdScan = null;
            fdResult = FindingsResult.None;
        }

        // A new problem while watching is an alert in the Watch window.
        void FindingsAlert(FindingsResult r)
        {
            foreach (string title in fdAlerts.Next(r))
                if (Opts().Findings) WatchAlerts.Raise(WatchKinds.Finding, title);
        }

        void FindingsAppended()
        {
            if (fdScan == null || fdScan.Store != st || cmp != null) return;
            RunFindings();
        }

        void RunFindings()
        {
            FindingScanner sc = fdScan;
            if (sc == null) return;
            int n = st.Count;
            fdBusy++;
            Task.Factory.StartNew(delegate
            {
                try { sc.ScanTo(n); }
                catch (Exception) { }
                SafeInvoke(delegate
                {
                    fdBusy = Math.Max(0, fdBusy - 1);
                    if (sc != fdScan) return;
                    ApplyFindings(sc.Result);
                });
            });
        }

        void ApplyFindings(FindingsResult r)
        {
            try { ApplyFindingsNow(r); }
            finally { StoryAfterFindings(); }
        }

        void ApplyFindingsNow(FindingsResult r)
        {
            bool changed = r.Version != fdResult.Version || !ReferenceEquals(r.Items, fdResult.Items);
            fdResult = r;
            FindingsAlert(r);
            if (changed) ShowDetails();
        }

        // The setting was changed in Settings.
        void FindingsSettingChanged()
        {
            bool on = FindingsOn;
            if (!on) FindingsClear();
            else if (fdScan == null && st.Sources.Count > 0 && !loading) FindingsStart();
        }

        // Selects a row by its entry. False when a filter hides it.
        bool SelectEntry(int entry)
        {
            if (entry < 0 || entry >= st.Count || viewCount == 0) return false;
            int p = NearestPos(entry);
            if (p < 0 || view[p] != entry) return false;
            SelectPos(p, 1);
            return true;
        }

        // Selects the first row of a finding. When a filter hides the row and clear is set, the filters end first.
        void FindingGoFirst(Finding f, bool clear)
        {
            if (viewKind != ViewKind.Logs || loading) return;
            int entry = f.FirstEntry;
            if (entry < 0) return;
            if (SelectEntry(entry)) { grid.Focus(); return; }
            if (!clear) { Note("The first row of this finding is hidden by a filter. Choose Clear all, or go to All."); return; }
            afterRows = delegate { SelectEntry(entry); if (grid.Visible) grid.Focus(); };
            ClearFilters();
        }

        // ---------- ticket and report ----------

        // The findings that touch these rows, for Copy for ticket and the HTML report. Null when there are none.
        List<Finding> FindingsForRows(int[] rows)
        {
            if (!FindingsOn || cmp != null || fdScan == null || fdScan.Store != st || !fdResult.Any) return null;
            List<Finding> l = fdResult.ForRows(rows);
            return l.Count == 0 ? null : l;
        }
    }
}
