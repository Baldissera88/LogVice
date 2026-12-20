namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Windows.Forms;

    // Every command the search offers, built each time it opens: the current state decides what is enabled. Everything the
    // old header, the Open, Save, Views and Help menus and the 3.x palette did is here, so nothing is only a button.
    public sealed partial class MainForm
    {
        // The tabs above the lines: This problem, Errors, All. Alt+1, Alt+2 and Alt+3 select them.
        const int TabProblem = 0, TabErrors = 1, TabAll = 2;

        // A policy fixes whether the problems and the diagnosis show, so the command is not offered.
        static bool DiagnosisFixed
        {
            get
            {
                try { return ReadingPolicy.Layout(new LiveRegistry()) != null; }
                catch (Exception) { return false; }
            }
        }

        static CommandEntry Cmd(string group, string title, string detail, string keywords, string hint, Glyph glyph, Action run)
        {
            CommandEntry e = Entry(group, title, detail, keywords, run);
            e.Hint = hint ?? "";
            e.Glyph = glyph;
            return e;
        }

        static CommandEntry Entry(string group, string title, string detail, string keywords, Action run)
        {
            CommandEntry e = new CommandEntry();
            e.Group = group;
            e.Title = title;
            e.Detail = detail;
            e.Keywords = keywords;
            e.Tag = run;
            return e;
        }

        // The commands, by the title they are listed under. Used by the tests: the titles of section 5 of the design.
        List<CommandEntry> CommandList()
        {
            List<CommandEntry> l = new List<CommandEntry>();
            bool has = LogsOpen;
            bool compare = cmp != null;
            CommandEntry c;
            string key = "";

            // Actions: on the open logs
            string files = FilesLabel();
            List<CommandEntry> actions = new List<CommandEntry>();
            c = Cmd(CommandGroups.Actions, "Reload", "Read the open files again", "refresh read again", "F5", Glyph.Reload, delegate { Reload(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, bLive.Checked ? "Pause Live" : "Turn Live on", "Follow the files as new lines are written", "live tail follow pause", "", Glyph.Live, delegate { if (!bLive.Checked) Telemetry.Count("live_on"); SetLive(!bLive.Checked); });
            c.Enabled = has;
            actions.Add(c);
            actions.Add(Cmd(CommandGroups.Actions, "Watch window", "A small window that follows the open logs, with alerts", "watch alerts tray notify", "Ctrl+Shift+W", Glyph.Watch, delegate { ToggleWatchWindow(); }));
            c = Cmd(CommandGroups.Actions, "Save session", "The open logs, filters and search as a .logvice file", "save file", "Ctrl+S", Glyph.Save, delegate { SaveSession(); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Copy for ticket", "A short summary of the selected rows or the problem, for a support ticket", "copy clipboard summary support", "Ctrl+Shift+C", Glyph.Copy, delegate { CopyTicket(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Copy bookmarked rows for ticket", "The bookmarked rows, as text for a support ticket", "copy clipboard bookmarks support", "", Glyph.Copy, delegate { CopyBookmarkTicket(); });
            c.Enabled = has && bm.Count > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Preview the text for a ticket", "Read the ticket text before you copy it", "copy clipboard summary support", "", Glyph.Copy, delegate { PreviewTicket(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Export rows as CSV", "The rows shown, as a CSV file", "csv export save", "", Glyph.Save, delegate { ExportRows(false); });
            c.Enabled = CanExport;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Export rows as HTML report", "The rows shown, as a report", "html export save", "", Glyph.Save, delegate { ExportRows(true); });
            c.Enabled = CanExport;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Copy the diagnosis", "The problems and what to check, as plain text", "story summary copy clipboard what happened problems", "", Glyph.Copy, delegate { CopyDiagnosis(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, StoryOn ? "Hide problems and the diagnosis" : "Show problems and the diagnosis", "The card and the list of problems above the lines", "story summary headline panel what happened lines only classic", "", Glyph.Info, delegate { ToggleDiagnosis(); });
            c.Enabled = has && !compare && !DiagnosisFixed;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Explain this line", "Say in plain words what the selected row means and what to check", "meaning explain codes help", "Ctrl+E", Glyph.Info, delegate { ExplainThisLine(); });
            c.Enabled = has && grid.Cur >= 0 && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Show the lines of this problem", "The tab with only the rows of the selected problem", "this problem tab show the lines", "Alt+1", Glyph.Rows, delegate { SelectTab(TabProblem); });
            c.Enabled = has && !compare && StoryOn;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Show the errors", "The tab with the error rows", "errors tab", "Alt+2", Glyph.ErrDown, delegate { SelectTab(TabErrors); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Show all lines", "The tab with every row", "all tab entries", "Alt+3", Glyph.Rows, delegate { SelectTab(TabAll); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Go to line", "Select a line of the log file", "line number goto", "Ctrl+G", Glyph.Down, delegate { GoToLine(); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next match", "Find the text again, downwards", "find next search", "F3", Glyph.Search, delegate { FindStep(1); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Previous match", "Find the text again, upwards", "find previous search", "Shift+F3", Glyph.Search, delegate { FindStep(-1); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next error", "Select the next error row", "error jump", "F8", Glyph.ErrDown, delegate { ErrStep(1); });
            c.Enabled = has && st.SevCount[3] > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Previous error", "Select the error row before", "error jump", "Shift+F8", Glyph.ErrUp, delegate { ErrStep(-1); });
            c.Enabled = has && st.SevCount[3] > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next highlight", "Select the next row that a highlight rule coloured", "highlight rule colour", "F7", Glyph.Highlight, delegate { HlStep(1); });
            c.Enabled = has && markAny > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Previous highlight", "Select the row that a highlight rule coloured before", "highlight rule colour", "Shift+F7", Glyph.Highlight, delegate { HlStep(-1); });
            c.Enabled = has && markAny > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Bookmark the selected rows", "Add or remove a bookmark", "bookmark mark", "Ctrl+F2", Glyph.Pin, delegate { ToggleBookmark(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next bookmark", "Select the next bookmarked row", "bookmark mark", "F2", Glyph.Pin, delegate { NextBookmark(1); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Previous bookmark", "Select the bookmarked row before", "bookmark mark", "Shift+F2", Glyph.Pin, delegate { NextBookmark(-1); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Add a note", "A note on the selected row, saved with the session", "note comment", "Ctrl+Shift+M", Glyph.Text, delegate { AddNote(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Save the current view", "The open logs and filter as a saved view", "view save", "", Glyph.Text, delegate { SaveCurrentView(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            actions.Add(Cmd(CommandGroups.Actions, "Manage views", "Rename, delete, import and export saved views", "view saved manage", "", Glyph.Text, delegate { ManageViews(); }));
            c = Cmd(CommandGroups.Actions, "Stop reading", "Show what has been read so far", "cancel stop", "", Glyph.Stop, delegate { if (loadTok != null) loadTok.State = 1; });
            c.Enabled = loading;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Leave compare", "Back to the logs", "compare back", "Alt+Left", Glyph.Back, delegate { LeaveCompare(); });
            c.Enabled = compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Back", "The logs you had open before", "previous history", "Alt+Left", Glyph.Back, delegate { NavGo(false); });
            c.Enabled = history.CanBack && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Forward", "The logs you went back from", "next history", "Alt+Right", Glyph.Back, delegate { NavGo(true); });
            c.Enabled = history.CanForward && !compare;
            actions.Add(c);
            actions.Add(Cmd(CommandGroups.Actions, "Start page", "Open, Browse, Look around and the recent logs", "home welcome", "Alt+Home", Glyph.Home, delegate { ShowStartPage(); }));
            string label = files != null ? "Actions on " + files : "Actions";
            foreach (CommandEntry a in actions) a.GroupLabel = label;
            l.AddRange(actions);

            // Filters: what the search can also type
            c = Cmd(CommandGroups.Filter, "Clear filters", "Show every row again", "reset filter remove clear all", "", Glyph.Close, delegate { ClearFilters(); });
            c.Enabled = has;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Show all times again", "End the time limit chosen in the timeline", "time range limit", "Esc", Glyph.Close, delegate { ClearTimeLimits(); });
            c.Enabled = has && TimeLimited;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Show only errors", "Hide the warnings and information rows", "level severity filter", "", Glyph.Filter, delegate { ApplyLevelFilter(SearchModel.LevelError); });
            c.Enabled = has && !compare;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Show only warnings", "Hide the errors and information rows", "level severity filter", "", Glyph.Filter, delegate { ApplyLevelFilter(SearchModel.LevelWarning); });
            c.Enabled = has && !compare;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Hide information rows", "Only show errors and warnings", "level severity filter info", "", Glyph.Filter, delegate { ApplyLevelFilter(SearchModel.LevelError | SearchModel.LevelWarning); });
            c.Enabled = has && !compare;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Show only bookmarked rows", "Only the rows you bookmarked", "marked bookmark filter", "", Glyph.Pin, delegate { ApplyBookmarkFilter(true); });
            c.Enabled = has && !compare && bm.Count > 0;
            l.Add(c);
            c = Cmd(CommandGroups.Filter, "Only highlighted rows", "Only the rows a highlight rule coloured", "highlight rule colour filter", "", Glyph.Highlight, delegate { ApplyHighlightFilter(-1); });
            c.Enabled = has && !compare && markAny > 0;
            l.Add(c);

            // Open
            l.Add(Cmd(CommandGroups.Open, "Open files", "Read log files, or several merged by time", "open log file", "Ctrl+O", Glyph.Open, delegate { PickFiles(false, null); }));
            c = Cmd(CommandGroups.Open, "Merge in", "Add more log files to the open ones, interleaved by time", "merge add", "Ctrl+Shift+O", Glyph.Merge, delegate { PickFiles(true, null); });
            c.Enabled = has;
            l.Add(c);
            l.Add(Cmd(CommandGroups.Open, "Open session", "A saved .logvice file", "session saved load", "", Glyph.Session, delegate { PickSession(); }));
            l.Add(Cmd(CommandGroups.Open, "Browse this PC", "ConfigMgr, Intune and Windows logs here or on another computer", "browse folders computer remote locations found", "Ctrl+B", Glyph.Browse, delegate { OpenBrowse(null); }));
            l.Add(Cmd(CommandGroups.Open, "Follow an item", "Every client log line about an app, update or package", "follow app package update", "Ctrl+I", Glyph.Follow, delegate { FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); }));
            l.Add(Cmd(CommandGroups.Open, "Compare two logs", "Line up two logs and see what differs", "compare diff", "", Glyph.Merge, delegate { ShowCompare(null); }));
            l.Add(Cmd(CommandGroups.Open, "Collect logs for a case", "Gather the logs of a computer into one zip file", "collect zip case support", "", Glyph.Save, delegate { ShowCollect(null); }));
            l.Add(Cmd(CommandGroups.Open, "Error lookup", "Explain an error code", "error code lookup hresult", "Ctrl+L", Glyph.Lookup, delegate { ShowLookup(null); }));
            l.Add(Cmd(CommandGroups.Open, "Look around with demo logs", "Open made-up ConfigMgr and Intune logs", "demo sample", "", Glyph.Rows, delegate { OpenDemo(); }));

            // Views
            List<SavedView> views = viewStore.All();
            for (int i = 0; i < views.Count; i++)
            {
                SavedView v = views[i];
                key = i < 9 ? "Ctrl+" + (i + 1).ToString(CultureInfo.InvariantCulture) : "";
                l.Add(Cmd(CommandGroups.Views, "Open view: " + v.Name, v.BuiltIn ? v.About : v.Summary(), "view saved", key, Glyph.Text, delegate { OpenView(v); }));
            }

            // Recent
            int shown = 0;
            foreach (RecentEntry r in RecentList.Ordered(Settings.RecentEntries()))
            {
                if (++shown > 40) break;
                RecentEntry entry = r;
                l.Add(Cmd(CommandGroups.Recent, r.Label, r.Detail, "recent open " + (r.Pinned ? "pinned" : ""), "", Session.IsSessionFile(r.Paths[0]) ? Glyph.Session : Glyph.Recent, delegate { OpenAny(entry.Paths, false); }));
            }

            // LogVice
            foreach (string n in Palettes.Choices)
            {
                string name = n;
                if (string.Equals(name, Theme.SavedName(), StringComparison.OrdinalIgnoreCase)) continue;
                l.Add(Cmd(CommandGroups.LogVice, "Theme: " + name, name == "System" ? "Follow the Windows app mode" : "Change the colours of LogVice", "colour color dark light appearance", "", Glyph.Palette, delegate { Theme.Override = null; Settings.Set("Theme", name); ApplySettings(); }));
            }
            l.Add(Cmd(CommandGroups.LogVice, "Settings", "Theme, the log list, reading, highlights and more", "options preferences", "Ctrl+,", Glyph.Gear, delegate { OpenSettings(null); }));
            l.Add(Cmd(CommandGroups.LogVice, "What's new", "Every version, newest first", "changelog release notes", "", Glyph.Info, delegate { ShowAllNotes(); }));
            l.Add(Cmd(CommandGroups.LogVice, "Welcome", "The start page", "start overview", "", Glyph.Home, delegate { ShowStartPage(); }));
            l.Add(Cmd(CommandGroups.LogVice, "Keyboard shortcuts", "Every key LogVice knows", "keys hotkeys", "", Glyph.Keyboard, delegate { ShowAbout(AboutForm.ShortcutsPart); }));
            l.Add(Cmd(CommandGroups.LogVice, "Command line", "Every way to start LogVice", "arguments options", "", Glyph.Code, delegate { ShowAbout(AboutForm.CommandLinePart); }));
            l.Add(Cmd(CommandGroups.LogVice, "About LogVice", "The version, the licence and where to find the source", "version", "", Glyph.Info, delegate { ShowAbout(AboutForm.AboutPart); }));
            l.Add(Cmd(CommandGroups.LogVice, "LogVice on GitHub", "The source, the releases and the issues", "github source release issues", "", Glyph.Browse, delegate { OpenLink(GitHubUrl); }));
            string why = FeedbackBlocked();
            c = Cmd(CommandGroups.LogVice, "Report a problem", "Open a prepared mail or GitHub issue", "bug issue feedback", "", Glyph.Help, delegate { OpenProblem(); });
            c.Enabled = why == null;
            l.Add(c);
            c = Cmd(CommandGroups.LogVice, "Suggest a feature", "Open a prepared mail or GitHub issue", "idea request feedback", "", Glyph.Help, delegate { OpenFeature(); });
            c.Enabled = why == null;
            l.Add(c);
            return l;
        }
    }
}
