namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The window's side of the diagnosis, and the methods the search and the menus call to change what the list shows.
    public sealed partial class MainForm
    {
        public const int TabProblem = 0, TabErrors = 1, TabAll = 2;

        // Logs are open and read.
        bool LogsOpen
        {
            get { return st.Sources.Count > 0 && !loading; }
        }

        // Find: highlights the matches of the text in the rows shown and selects the first one at or after the selected row.
        void ApplyFind(string text)
        {
            suppress = true;
            try { tFind.Text = text ?? ""; }
            finally { suppress = false; }
            findTimer.Stop();
            ApplyFindText();
        }

        // Only rows that contain the text, or (exclude) do not contain it. An empty text ends the text filter.
        void ApplyTextFilter(string text, bool regex, bool exclude)
        {
            suppress = true;
            try
            {
                bRegex.Checked = regex;
                bExcl.Checked = exclude;
                tFilter.Text = text ?? "";
            }
            finally { suppress = false; }
            filterTimer.Stop();
            ApplyFilterText();
        }

        // Only the rows of one component. Null or empty ends it.
        void ApplyComponentFilter(string name)
        {
            compName = string.IsNullOrEmpty(name) ? null : name;
            UpdateCompButton();
            RebuildView(false);
        }

        // Only the rows of one thread. A negative number ends it.
        void ApplyThreadFilter(int thread)
        {
            threadF = thread < 0 ? -1 : thread;
            suppress = true;
            try { tThread.Text = thread < 0 ? "" : thread.ToString(CultureInfo.InvariantCulture); tThread.Invalid = false; }
            finally { suppress = false; }
            RebuildView(false);
        }

        // Which severities show: bit 1 information, bit 2 warnings, bit 4 errors. 7 is all.
        void ApplyLevelFilter(int levels)
        {
            types = (levels & 7) == 0 ? 7 : levels & 7;
            SyncChips();
            RebuildView(false);
        }

        void ApplyBookmarkFilter(bool on)
        {
            SetMarkedFilter(on);
        }

        // -1 ends it, 0 is any highlighted row, k is the k-th highlight rule that is on (1-based).
        void ApplyHighlightFilter(int rule)
        {
            SetHlFilter(rule < 0 ? -1 : rule);
        }

        // 0 This problem, 1 Errors, 2 All.
        void SelectTab(int tab)
        {
        }

        void SelectProblem(string id)
        {
        }

        void ShowStartPage()
        {
            ToggleHome();
        }
    }
}
