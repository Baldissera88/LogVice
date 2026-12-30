namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // What one line means, in plain words. Only what LogVice's own tables and rules know: a line it knows nothing specific
    // about is said to be unknown.
    public sealed class Explanation
    {
        public string Title = "";
        // The first sentence: who wrote the line, where and how.
        public string Origin = "";
        // What the line says, in plain words. Empty when LogVice knows nothing specific.
        public readonly List<string> Means = new List<string>();
        // The codes in the line, each explained or said to be unknown.
        public readonly List<string> Codes = new List<string>();
        public readonly List<uint> CodeValues = new List<uint>();
        // The IDs of Intune items that have a name.
        public readonly List<string> Names = new List<string>();
        // Which install, step or update the line belongs to, or "".
        public string Belongs = "";
        // How the line relates to a problem: "This line is the cause of ...", or "". ProblemId is the id of that problem.
        public string ProblemLine = "";
        public string ProblemId = "";
        // What happened next for the same item, and the entry that says it, or -1.
        public string Next = "";
        public int NextEntry = -1;
        // What to check, one step each.
        public readonly List<string> Check = new List<string>();
        // True when LogVice knows something about the line beyond who wrote it.
        public bool Specific;

        public string ToText()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Title).Append("\r\n").Append(Origin).Append("\r\n");
            if (ProblemLine.Length > 0) sb.Append(ProblemLine).Append("\r\n");
            foreach (string m in Means) sb.Append(m).Append("\r\n");
            if (Codes.Count > 0) { sb.Append("\r\nCodes\r\n"); foreach (string c in Codes) sb.Append("- ").Append(c).Append("\r\n"); }
            if (Names.Count > 0) { sb.Append("\r\nNames\r\n"); foreach (string c in Names) sb.Append("- ").Append(c).Append("\r\n"); }
            if (Belongs.Length > 0) sb.Append("\r\n").Append(Belongs).Append("\r\n");
            if (Next.Length > 0) sb.Append(Next).Append("\r\n");
            if (Check.Count > 0) { sb.Append("\r\nWhat to check\r\n"); foreach (string c in Check) sb.Append("- ").Append(c).Append("\r\n"); }
            return sb.ToString();
        }

        // The most important sentences, at most max, for the explanation under the selected line: the problem first, then where the
        // line belongs, what it says, what happened next and the first thing to check.
        public List<string> Compact(int max)
        {
            List<string> r = new List<string>();
            if (ProblemLine.Length > 0) r.Add(ProblemLine);
            if (Belongs.Length > 0) r.Add(Belongs);
            if (Means.Count > 0) r.Add(Means[0]);
            if (Next.Length > 0) r.Add(Next);
            if (Check.Count > 0) r.Add("Check: " + Check[0]);
            if (Codes.Count > 0 && r.Count < max) r.Add(Codes[0]);
            if (r.Count > max) r.RemoveRange(max, r.Count - max);
            if (r.Count == 0) r.Add(Origin);
            return r;
        }
    }

    public static class Explainer
    {
        sealed class Known
        {
            public string Token, Text;
            public Known(string token, string text) { Token = token; Text = text; }
        }

        // Sentences for lines of known logs. Each is a statement about what the client does when it writes such a line.
        static readonly Known[] Lines =
        {
            new Known("Starting Install enforcement for App DT", "ConfigMgr starts to install this app on the device."),
            new Known("Starting Uninstall enforcement for App DT", "ConfigMgr starts to remove this app from the device."),
            new Known("Prepared command line", "This is the command that ConfigMgr runs to install the app."),
            new Known("Executing Command line", "This is the command that ConfigMgr runs to install the app."),
            new Known("terminated with exitcode", "The install process has ended. Its exit code tells ConfigMgr whether it worked."),
            new Known("Looking for exit code", "ConfigMgr looks the exit code up in the return codes of the deployment type, to decide between success, restart, retry and failure."),
            new Known("to a Success entry", "The deployment type lists this exit code as a success."),
            new Known("to a SoftReboot entry", "The deployment type lists this exit code as success, with a restart needed to finish (a soft restart: the client does not force it)."),
            new Known("to a HardReboot entry", "The deployment type lists this exit code as success, and the installer has started a restart (a hard restart)."),
            new Known("to a FastRetry entry", "The deployment type lists this exit code as a reason to try again soon."),
            new Known("to a Failure entry", "The deployment type lists this exit code as a failure."),
            new Known("Unmatched exit code", "The deployment type has no return code entry for this exit code, so ConfigMgr counts the install as failed."),
            new Known("not discovered after install", "The detection method did not find the app right after the install. ConfigMgr then counts the install as failed."),
            new Known("Application not discovered", "The detection method did not find the app. Before an install that is expected. After an install it means the install did not leave what the detection method looks for."),
            new Known("Discovered application", "The detection method found the app."),
            new Known("App enforcement completed", "ConfigMgr is done with this app for now. The line does not say whether it worked: the exit code and the detection lines before it do."),
            new Known("Failed to run the action", "A step of the task sequence failed. Unless the step is set to continue on error, the task sequence stops here."),
            new Known("Successfully completed the action", "A step of the task sequence ended without an error."),
            new Known("ontinue on error is set", "The failed step is set to continue on error, so the task sequence goes on with the next step."),
            new Known("Reboot required: yes", "Servicing says a restart is needed to finish the update."),
            new Known("Reboot required: no", "Servicing says no restart is needed."),
            new Known("policy result = Failed", "Intune reports that a script policy failed on this device."),
            new Known("policy result = Success", "Intune reports that a script policy worked on this device."),
            new Known("Processing app", "The Intune Management Extension starts to work on this app."),
            new Known("Detection after install", "After the install, the Intune Management Extension checks with the detection rule whether the app is there."),
            new Known(" as Installed", "The Intune Management Extension tells Intune that the app is installed."),
            new Known(" as Failed", "The Intune Management Extension tells Intune that the app failed."),
            new Known("Installation failed.", "The Windows Installer says the install failed."),
            new Known("Installation operation completed successfully", "The Windows Installer says the install worked."),
            new Known("MainEngineThread is returning", "The number is the result code of the Windows Installer for the whole run."),
            new Known("Return value 3", "Return value 3 means the action ended with an error."),
            new Known("Check-in started", "The Intune Management Extension checks in with the Intune service."),
            new Known("Command failure status", "Windows could not apply a setting that Intune sent (an MDM command)."),
            new Known("Download of content", "The client downloads the files of a deployment from a distribution point."),
            new Known("will be retried", "The client does not give up: it tries again later.")
        };

        static readonly string[][] Components =
        {
            new string[] { "AppEnforce", "installs and removes apps for ConfigMgr" },
            new string[] { "AppDiscovery", "checks with the detection method whether an app is installed" },
            new string[] { "AppIntentEval", "works out what each app deployment should do" },
            new string[] { "ContentAccess", "keeps the content cache and finds distribution points" },
            new string[] { "CAS", "keeps the content cache and finds distribution points" },
            new string[] { "DataTransferService", "downloads content" },
            new string[] { "ContentTransferManager", "downloads content" },
            new string[] { "LocationServices", "finds management points and distribution points" },
            new string[] { "ClientIDManagerStartup", "registers the client with its site" },
            new string[] { "CcmMessaging", "sends messages between the client and its management point" },
            new string[] { "CcmExec", "is the ConfigMgr client service" },
            new string[] { "TSManager", "runs the task sequence" },
            new string[] { "IntuneManagementExtension", "is the Intune Management Extension, which installs Win32 apps and runs scripts" },
            new string[] { "AppWorkload", "installs Win32 apps for Intune" },
            new string[] { "AgentExecutor", "runs PowerShell scripts for Intune" },
            new string[] { "CBS", "is Windows servicing, which installs updates" },
            new string[] { "WUAHandler", "scans for Windows updates for ConfigMgr" },
            new string[] { "UpdatesDeployment", "installs software updates for ConfigMgr" }
        };

        public static string ComponentRole(string comp)
        {
            if (comp == null) return null;
            foreach (string[] c in Components) if (string.Equals(c[0], comp, StringComparison.OrdinalIgnoreCase)) return c[1];
            return null;
        }

        static bool ForcedPackage(Store st, int entry, string msg, Explanation x)
        {
            string p = ServicingLines.PackageAfter(msg, ServicingLines.MissingState);
            if (p != null && ServicingLines.ForcedAbsent(msg))
                x.Means.Add("CBS found no Current State value for the package " + p + ". It forces the package to absent, so that at least it can be installed again.");
            else
            {
                p = ServicingLines.PackageAfter(msg, ServicingLines.NoVisibility);
                if (p == null) return false;
                // The line before it, of the same log, when it is about the same package.
                bool said = false;
                for (int i = entry - 1; i >= 0 && i >= entry - 50; i--)
                {
                    if (st.Src[i] != st.Src[entry]) continue;
                    said = ServicingLines.ForcedAbsent(st.Msg[i] ?? "") && ServicingLines.PackageAfter(st.Msg[i], ServicingLines.MissingState) == p;
                    break;
                }
                uint code;
                bool has = StoryScan.Hresult(msg, out code);
                x.Means.Add("CBS could not get the visibility of the package " + p + (has ? ": " + StoryText.HresultText(code) : "") + ".");
                if (said) x.Means.Add("The line before says that the package has no Current State value and is forced to absent.");
                if (has) { x.Codes.Add(StoryText.HresultText(code)); x.CodeValues.Add(code); }
            }
            x.Specific = true;
            return true;
        }

        public static Explanation For(Store st, int entry, Story story, FindingsResult findings, Func<string, string> nameOf)
        {
            Explanation x = new Explanation();
            if (st == null || entry < 0 || entry >= st.Count) return x;
            string msg = st.Msg[entry] ?? "";
            int ci = st.Comp[entry];
            string comp = ci >= 0 ? st.CompNames[ci] : null;
            LogSource src = st.Sources[st.Src[entry]];
            byte sev = st.Sev[entry];
            long t = st.Time[entry] != Store.NoTime ? st.Time[entry] : st.Key[entry];
            string level = sev >= 3 ? "an error" : sev == 2 ? "a warning" : "information";
            string when = t != Store.NoTime ? new DateTime(t).ToString("HH:mm:ss", CultureInfo.InvariantCulture) : "";
            x.Title = "Line " + (st.Line[entry] > 0 ? st.Line[entry].ToString("N0", CultureInfo.InvariantCulture) : "") + (when.Length > 0 ? (st.Line[entry] > 0 ? ", " : "") + when : "");
            x.Title = x.Title.Trim().Length == 0 ? "This line" : x.Title;
            string role = ComponentRole(comp);
            StringBuilder o = new StringBuilder();
            if (comp != null) o.Append(comp).Append(role != null ? " (it " + role + ")" : "").Append(" wrote this line");
            else o.Append("This line is from ").Append(src.Name);
            o.Append(" as ").Append(level);
            if (comp != null) o.Append(" in ").Append(src.Name);
            o.Append(".");
            x.Origin = o.ToString();

            // A package that CBS forced absent: only what the two lines say, and no advice.
            if (ForcedPackage(st, entry, msg, x)) return x;

            // What the line says.
            foreach (Known k in Lines)
            {
                if (msg.IndexOf(k.Token, StringComparison.Ordinal) < 0) continue;
                if (!x.Means.Contains(k.Text)) x.Means.Add(k.Text);
                if (x.Means.Count >= 3) break;
            }

            // A Windows event: what its provider and ID mean, for the IDs that LogVice reads.
            string noEventText = null;
            int evId;
            if ((src.EventChannel || src.Format == "evt") && EventFacts.IdOf(msg, out evId))
            {
                string mean = EventFacts.Meaning(comp, evId);
                if (mean != null) x.Means.Insert(0, mean);
                else noEventText = "LogVice has no text for event " + evId.ToString(CultureInfo.InvariantCulture) + " from " + (comp ?? "this provider") + ".";
            }

            // The codes.
            List<uint> seen = new List<uint>();
            long exit;
            long own;
            bool hasExit = StoryScan.Exit(msg, out exit);
            if (StoryScan.ScriptExit(msg, src.Name, comp, out own))
            {
                seen.Add(StoryText.Convert(own));
                x.Codes.Add("exit code " + own.ToString(CultureInfo.InvariantCulture) + " (the script's own code; the script decides what it means)");
            }
            else if (hasExit)
            {
                uint u = StoryText.Convert(exit);
                seen.Add(u);
                x.Codes.Add(StoryText.ExitText(exit));
                x.CodeValues.Add(u);
            }
            foreach (uint u in LogVice.Codes.Find(msg))
            {
                if (seen.Contains(u)) continue;
                seen.Add(u);
                x.Codes.Add(StoryText.Known(u) ? StoryText.HresultText(u) : StoryText.Label(u) + " (not in LogVice's tables)");
                x.CodeValues.Add(u);
            }
            // A code that LogVice does not know: what the line itself says after it, in the log's own words. Nothing is added to them.
            uint first;
            int firstEnd;
            if (StoryScan.HresultAt(msg, out first, out firstEnd) && !StoryText.Known(first))
            {
                string words = StoryScan.Following(msg, firstEnd, 160);
                if (words != null) x.Means.Add("The log says: " + words + ".");
            }

            // Names of Intune items.
            foreach (string id in IntuneIds.Extract(msg))
            {
                string n = nameOf != null ? nameOf(id) : null;
                if (!string.IsNullOrEmpty(n)) x.Names.Add(id.Substring(0, 8) + "\u2026 is " + n);
                if (x.Names.Count >= 6) break;
            }

            // The install, step or update it belongs to.
            if (story != null && st.Rank.Length > entry)
            {
                int rank = st.Rank[entry];
                StoryItem it = story.ItemAt(rank, st.Src[entry]);
                if (it != null)
                {
                    string what = it.Kind == "app" ? (it.Verb == "remove" ? "the removal of " : "the install of ") + it.Name
                        : it.Kind == "step" ? "the task sequence step '" + it.Name + "'"
                        : it.Kind == "ts" ? "the task sequence"
                        : it.Kind == "script" ? "the script " + it.Name
                        : it.Name;
                    string span = StoryText.Span(it.Start, it.End, story.MultiDay);
                    if (span.Length > 0) span = ", " + span;
                    x.Belongs = "This line belongs to " + what + span + ".";
                    if (it.OutcomeEntry == entry) x.Next = "This is the line that says how it ended.";
                    else if (it.OutcomeEntry >= 0 && it.OutcomeEntry < st.Count && st.Rank[it.OutcomeEntry] > rank && it.Outcome.Length > 0)
                    {
                        x.Next = "What happened next: it " + it.Outcome + ".";
                        x.NextEntry = it.OutcomeEntry;
                    }
                    else if (it.Outcome.Length > 0) x.Next = "It " + it.Outcome + ".";
                }
            }

            // The problem that the line is the cause, the outcome or part of the evidence of.
            if (story != null)
            {
                Problem hit = null;
                string how = "";
                foreach (Problem p in story.Problems)
                {
                    if (p.Cause != null && p.Cause.Entry == entry && entry >= 0) { hit = p; how = p.Cause.Certain ? "This line is the cause of: " : "This line shows where it failed: "; break; }
                }
                if (hit == null)
                    foreach (Problem p in story.Problems)
                        if (p.KeyEntry == entry) { hit = p; how = "This line is the outcome of: "; break; }
                if (hit == null)
                    foreach (Problem p in story.Problems)
                        if (p.Evidence.Contains(entry)) { hit = p; how = "This line is part of: "; break; }
                // Rows beyond the samples of a repeated code, or of a group of them: found by the code in the line.
                if (hit == null)
                {
                    foreach (Problem p in story.Problems)
                    {
                        if (p.Id.StartsWith("code|", StringComparison.Ordinal) && p.CodeText.Length > 0 && msg.IndexOf(p.CodeText, StringComparison.OrdinalIgnoreCase) >= 0) { hit = p; how = "This line is part of: "; break; }
                        if (p.Id.StartsWith("group|", StringComparison.Ordinal))
                        {
                            foreach (string part in p.Parts)
                            {
                                int bar = part.IndexOf('|');
                                if (bar > 0 && msg.IndexOf(part.Substring(0, bar), StringComparison.OrdinalIgnoreCase) >= 0)
                                {
                                    x.ProblemLine = "This line is part of: " + part.Substring(bar + 1);
                                    x.ProblemId = p.Id;
                                    break;
                                }
                            }
                            if (x.ProblemId.Length > 0) break;
                        }
                    }
                }
                if (hit != null)
                {
                    x.ProblemLine = how + (hit.Sentence.Length > 0 ? hit.Sentence : hit.Title);
                    // A line of a group of repeated codes is told by its own code.
                    if (hit.Id.StartsWith("group|", StringComparison.Ordinal))
                        foreach (string part in hit.Parts)
                        {
                            int bar = part.IndexOf('|');
                            if (bar > 0 && msg.IndexOf(part.Substring(0, bar), StringComparison.OrdinalIgnoreCase) >= 0) { x.ProblemLine = how + part.Substring(bar + 1); break; }
                        }
                    x.ProblemId = hit.Id;
                    if (hit.Cause != null && hit.Cause.Entry == entry && hit.Cause.Text.Length > 0 && !x.Means.Contains(hit.Cause.Text)) x.Means.Insert(0, hit.Cause.Text);
                    foreach (string c in hit.Checks) if (x.Check.Count < 3 && !x.Check.Contains(c)) x.Check.Add(c);
                }
            }

            // What to check.
            if (findings != null)
            {
                foreach (Finding f in findings.For(entry))
                {
                    if (!x.Means.Contains(f.Rule.Meaning)) x.Means.Add(f.Rule.Meaning);
                    foreach (string step in f.Rule.Next) if (!x.Check.Contains(step)) x.Check.Add(step);
                    if (x.Check.Count >= 5) break;
                }
            }
            if (x.Check.Count == 0 && sev >= 2)
            {
                foreach (uint u in seen)
                {
                    string next = ErrorAdvice.Next(u, StoryEngine.ContextOf(st.Sources[st.Src[entry]]));
                    if (!string.IsNullOrEmpty(next) && !x.Check.Contains(next)) x.Check.Add(next);
                }
            }
            x.Specific = x.Means.Count > 0 || x.Codes.Count > 0 || x.Names.Count > 0 || x.Belongs.Length > 0 || x.Check.Count > 0 || x.ProblemLine.Length > 0;
            if (noEventText != null) x.Means.Add(noEventText);
            else if (!x.Specific) x.Means.Add("LogVice has nothing specific to say about this line. It is " + (sev >= 3 ? "an error" : sev == 2 ? "a warning" : "an information line") + " and its text is the best guide.");
            return x;
        }
    }
}
