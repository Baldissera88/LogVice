namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // Every command the palette offers, built each time it opens: the current state decides what is enabled.
    public sealed partial class MainForm
    {
        bool LogsOpen
        {
            get { return st.Sources.Count > 0 && !loading; }
        }

        static CommandEntry Cmd(string group, string title, string detail, string keywords, string hint, Glyph glyph, Action run)
        {
            CommandEntry e = Entry(group, title, detail, keywords, run);
            e.Hint = hint ?? "";
            e.Glyph = glyph;
            return e;
        }

        List<CommandEntry> CommandList()
        {
            List<CommandEntry> l = new List<CommandEntry>();
            bool has = LogsOpen;
            bool compare = cmp != null;
            bool anew = newLayout;
            CommandEntry c;

            // Go to
            l.Add(Cmd(CommandGroups.GoTo, "Home", anew ? "What is open, findings at a glance, recent logs and views" : "The start page", "start overview welcome", anew ? "Alt+1" : "Alt+Home", Glyph.Home, delegate { ShowPlace(ShellPlaces.Home, null, true); }));
            c = Cmd(CommandGroups.GoTo, "Logs", "The log list with its counts, timeline and filters", "list rows entries", anew ? "Alt+2" : "", Glyph.Rows, delegate { ShowPlace(ShellPlaces.Logs, null, true); });
            c.Enabled = has || compare;
            l.Add(c);
            c = Cmd(CommandGroups.GoTo, "Findings", "The known problems found in the open logs", "problems errors scan", anew ? "Alt+3" : "F6", Glyph.Warning, delegate { ShowPlace(ShellPlaces.Findings, null, true); });
            c.Enabled = has && FindingsOn && !compare;
            l.Add(c);
            l.Add(Cmd(CommandGroups.GoTo, "Views", "Saved views: logs and a filter together", "saved manage", anew ? "Alt+4" : "", Glyph.Text, delegate { ShowPlace(ShellPlaces.Views, null, true); }));
            l.Add(Cmd(CommandGroups.GoTo, "Browse logs", "ConfigMgr, Intune and Windows logs on this or another computer", "browse folders computer remote", anew ? "Alt+5" : "Ctrl+B", Glyph.Browse, delegate { ShowPlace(ShellPlaces.Browse, null, true); }));
            l.Add(Cmd(CommandGroups.GoTo, "Recent", "Recent logs, sessions and pins", "history pinned sessions", anew ? "Alt+6" : "", Glyph.Recent, delegate { ShowPlace(ShellPlaces.Recent, null, true); }));
            l.Add(Cmd(CommandGroups.GoTo, "Settings", "Theme, layout, the log list, reading, highlights and more", "options preferences", "Ctrl+,", Glyph.Gear, delegate { OpenSettings(null); }));

            // Actions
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
            c = Cmd(CommandGroups.Actions, "Copy for ticket", "A short summary of the selected rows for a support ticket", "copy clipboard summary support", "Ctrl+Shift+C", Glyph.Copy, delegate { CopyTicket(); });
            c.Enabled = has && grid.Cur >= 0;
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
            c = Cmd(CommandGroups.Actions, "Go to line", "Select a line of the log file", "line number goto", "Ctrl+G", Glyph.Down, delegate { ShowPlace(ShellPlaces.Logs, null, true); GoToLine(); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next error", "Select the next error row", "error jump", "F8", Glyph.ErrDown, delegate { ShowPlace(ShellPlaces.Logs, null, true); ErrStep(1); });
            c.Enabled = has && st.SevCount[3] > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Previous error", "Select the error row before", "error jump", "Shift+F8", Glyph.ErrUp, delegate { ShowPlace(ShellPlaces.Logs, null, true); ErrStep(-1); });
            c.Enabled = has && st.SevCount[3] > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next highlight", "Select the next row that a highlight rule coloured", "highlight rule colour", "F7", Glyph.Highlight, delegate { ShowPlace(ShellPlaces.Logs, null, true); HlStep(1); });
            c.Enabled = has && markAny > 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Bookmark the selected rows", "Add or remove a bookmark", "bookmark mark", "Ctrl+F2", Glyph.Pin, delegate { ShowPlace(ShellPlaces.Logs, null, true); ToggleBookmark(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Next bookmark", "Select the next bookmarked row", "bookmark mark", "F2", Glyph.Pin, delegate { ShowPlace(ShellPlaces.Logs, null, true); NextBookmark(1); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Add a note", "A note on the selected row, saved with the session", "note comment", "Ctrl+Shift+M", Glyph.Text, delegate { ShowPlace(ShellPlaces.Logs, null, true); AddNote(); });
            c.Enabled = has && grid.Cur >= 0;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, StorySetting ? "Hide What happened" : "Show What happened", "The summary above the log list: what the open logs say", "story summary headline panel", "", Glyph.Info, delegate { ShowPlace(ShellPlaces.Logs, null, true); ToggleStoryShown(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Copy what happened", "The summary of the open logs, as plain text", "story summary copy clipboard", "", Glyph.Copy, delegate { CopyStory(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Explain this line", "Say in plain words what the selected row means and what to check", "meaning explain codes help", "Ctrl+E", Glyph.Info, delegate { ShowPlace(ShellPlaces.Logs, null, true); ExplainThisLine(); });
            c.Enabled = has && grid.Cur >= 0 && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Show findings beside the list", "The known problems next to the log list", "problems panel", "F6", Glyph.Warning, delegate { ShowFindingsBeside(); });
            c.Enabled = has && FindingsOn && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Clear filters", "Show every row again", "reset filter", "", Glyph.Close, delegate { ShowPlace(ShellPlaces.Logs, null, true); ClearFilters(); });
            c.Enabled = has;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Show all times again", "End the time limit chosen in the timeline", "time range limit", "Esc", Glyph.Close, delegate { ClearTimeLimits(); });
            c.Enabled = has && TimeLimited;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Save the current view", "The open logs and filter as a saved view", "view save", "", Glyph.Text, delegate { SaveCurrentView(); });
            c.Enabled = has && !compare;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Stop reading", "Show what has been read so far", "cancel stop", "", Glyph.Stop, delegate { if (loadTok != null) loadTok.State = 1; });
            c.Enabled = loading;
            actions.Add(c);
            c = Cmd(CommandGroups.Actions, "Leave compare", "Back to the logs", "compare back", "Alt+Left", Glyph.Back, delegate { LeaveCompare(); });
            c.Enabled = compare;
            actions.Add(c);
            string label = files != null ? "Actions on " + files : "Actions";
            foreach (CommandEntry a in actions) a.GroupLabel = label;
            l.AddRange(actions);

            // Open
            l.Add(Cmd(CommandGroups.Open, "Check this PC", "This PC's logs from the last 7 days, and what went wrong", "diagnose health problems broken scan", "", Glyph.Shield, delegate { CheckThisPc(); }));
            l.Add(Cmd(CommandGroups.Open, "Open files", "Read log files, or several merged by time", "open log file", "Ctrl+O", Glyph.Open, delegate { PickFiles(false, null); }));
            c = Cmd(CommandGroups.Open, "Merge in", "Add more log files to the open ones, interleaved by time", "merge add", "Ctrl+Shift+O", Glyph.Merge, delegate { PickFiles(true, null); });
            c.Enabled = has;
            l.Add(c);
            l.Add(Cmd(CommandGroups.Open, "Open session", "A saved .logvice file", "session saved load", "", Glyph.Session, delegate { PickSession(); }));
            l.Add(Cmd(CommandGroups.Open, "Follow an item", "Every client log line about an app, update or package", "follow app package update", "Ctrl+I", Glyph.Follow, delegate { FollowItemDialog(viewKind == ViewKind.Browse ? browse.Computer : null); }));
            l.Add(Cmd(CommandGroups.Open, "Compare two logs", "Line up two logs and see what differs", "compare diff", "", Glyph.Merge, delegate { ShowCompare(null); }));
            l.Add(Cmd(CommandGroups.Open, "Collect logs for a case", "Gather the logs of a computer into one zip file", "collect zip case support", "", Glyph.Save, delegate { ShowCollect(null); }));
            l.Add(Cmd(CommandGroups.Open, "Error lookup", "Explain an error code", "error code lookup hresult", "Ctrl+L", Glyph.Lookup, delegate { ShowLookup(null); }));
            l.Add(Cmd(CommandGroups.Open, "Try with demo logs", "Open made-up ConfigMgr and Intune logs", "demo sample", "", Glyph.Rows, delegate { OpenDemo(); }));

            // Views
            List<SavedView> views = viewStore.All();
            for (int i = 0; i < views.Count; i++)
            {
                SavedView v = views[i];
                l.Add(Cmd(CommandGroups.Views, "Open view: " + v.Name, v.BuiltIn ? v.About : v.Summary(), "view saved", i < 9 ? "Ctrl+" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) : "", Glyph.Text, delegate { OpenView(v); }));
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
            if (LayoutChoice.CanSwitch(layoutPolicy))
                l.Add(Cmd(CommandGroups.LogVice, anew ? "Use the classic layout" : "Use the new layout", anew ? "Back to the header LogVice had before 3.0" : "A sidebar, a command palette and a top bar with the open logs", "layout sidebar redesign classic new", "", Glyph.Home, delegate { SetLayoutLater(!newLayout, true); }));
            if (anew) l.Add(Cmd(CommandGroups.LogVice, sidebar != null && sidebar.Folded ? "Unfold the sidebar" : "Fold the sidebar", "Show only the icons of the sidebar", "sidebar collapse icons", "Ctrl+B", Glyph.Back, delegate { ToggleSidebar(); }));
            l.Add(Cmd(CommandGroups.LogVice, "What's new", "Every version, newest first", "changelog release notes", "", Glyph.Info, delegate { ShowAllNotes(); }));
            l.Add(Cmd(CommandGroups.LogVice, "Keyboard shortcuts", "Every key LogVice knows", "keys hotkeys", "", Glyph.Keyboard, delegate { ShowAbout(AboutForm.ShortcutsPart); }));
            l.Add(Cmd(CommandGroups.LogVice, "Command line", "Every way to start LogVice", "arguments options", "", Glyph.Code, delegate { ShowAbout(AboutForm.CommandLinePart); }));
            l.Add(Cmd(CommandGroups.LogVice, "About LogVice", "The version, the licence and where to find the source", "version", "", Glyph.Info, delegate { ShowAbout(AboutForm.AboutPart); }));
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
