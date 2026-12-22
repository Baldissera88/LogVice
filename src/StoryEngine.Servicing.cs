namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    // The words of Windows servicing lines. A line is an outcome of an update only in one of the forms below; a line that only
    // mentions a KB with a failing code is not. Nothing is tied to a KB because it is near it in time.
    public static class ServicingLines
    {
        static readonly string[] Verbs = { "Failed to commit ", "Failed to install ", "Failed to execute " };

        static bool At(string m, int at, string word)
        {
            return at >= 0 && at + word.Length <= m.Length && string.CompareOrdinal(m, at, word, 0, word.Length) == 0;
        }

        static int Start(string m)
        {
            int i = 0;
            while (i < m.Length && m[i] == ' ') i++;
            return i;
        }

        // Where the word that begins at position at ends.
        static int WordEnd(string m, int at)
        {
            while (at < m.Length && m[at] != ' ') at++;
            return at;
        }

        static bool WordHas(string m, int at, string kb)
        {
            if (at < 0 || at >= m.Length) return false;
            int e = WordEnd(m, at);
            int k = m.IndexOf(kb, at, e - at, StringComparison.Ordinal);
            return k >= 0 && (k + kb.Length >= m.Length || !char.IsDigit(m[k + kb.Length]));
        }

        // The line says that installing this KB failed.
        public static bool Failed(string m, string kb)
        {
            int s = Start(m);
            // Failed to commit|install|execute [the] package|update <name with the KB>
            foreach (string v in Verbs)
            {
                if (!At(m, s, v)) continue;
                int p = s + v.Length;
                if (At(m, p, "the ")) p += 4;
                if (At(m, p, "package ")) p += 8;
                else if (At(m, p, "update ")) p += 7;
                else return false;
                return WordHas(m, p, kb);
            }
            // Package <name> failed to be changed to the Installed state. / Package|Update <name> failed to install
            int q = -1;
            if (At(m, s, "Package ")) q = s + 8;
            else if (At(m, s, "Update ")) q = s + 7;
            if (q >= 0 && WordHas(m, q, kb))
            {
                int e = WordEnd(m, q);
                return At(m, e, " failed to be changed to the Installed state") || At(m, e, " failed to be changed to the Staged state")
                    || At(m, e, " failed to install") || At(m, e, " installation failed");
            }
            // The text of Windows Update Client event 20.
            return At(m, s, "Installation Failure: Windows failed to install the following update");
        }

        // The line says that this KB is installed.
        public static bool Installed(string m, string kb)
        {
            int s = Start(m);
            if (At(m, s, "Installation Successful: Windows successfully installed the following update")) return true;
            if (m.IndexOf("whether", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf(" not ", StringComparison.OrdinalIgnoreCase) >= 0
                || m.IndexOf(" if ", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("fail", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (m.IndexOf("was successfully changed to the Installed state", StringComparison.Ordinal) >= 0) return true;
            int k = m.IndexOf(" is installed", StringComparison.Ordinal);
            if (k > 0)
            {
                int a = m.LastIndexOf(' ', k - 1) + 1;
                if (WordHas(m, a, kb)) return true;
            }
            return m.IndexOf("installed successfully", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("nstallation succeeded", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // The line gives the state of the package of this KB as Installed. It only ends an earlier failure.
        public static bool StateInstalled(string m, string kb)
        {
            if (m.IndexOf("Package_for_" + kb + "~", StringComparison.Ordinal) < 0) return false;
            if (m.IndexOf("current: Installed,", StringComparison.Ordinal) >= 0) return true;
            int k = m.IndexOf("CurrentState:", StringComparison.Ordinal);
            if (k < 0) return false;
            string rest = m.Substring(k + 13).TrimStart();
            return rest.StartsWith("Installed", StringComparison.Ordinal) || rest.StartsWith("112", StringComparison.Ordinal);
        }

        // "Session: 30996893_123 initialized by client ..." and "Session: 30996893_123 finalized. Reboot required: no [HRESULT = ...]".
        public static string Session(string m, out bool begins, out bool ends)
        {
            begins = ends = false;
            int s = Start(m);
            if (!At(m, s, "Session: ")) return null;
            int a = s + 9, e = WordEnd(m, a);
            if (e <= a) return null;
            begins = At(m, e, " initialized by client");
            ends = At(m, e, " finalized.");
            return begins || ends ? m.Substring(a, e - a) : null;
        }

        public const string MissingState = "Missing Current State value for package: ";
        public const string NoVisibility = "Failed to get visibility for package: ";

        // The package name of "Missing Current State value for package: X, force absent so ..." or of
        // "Failed to get visibility for package: X [HRESULT = ...]". Null for any other line.
        public static string PackageAfter(string m, string marker)
        {
            int s = Start(m);
            if (!At(m, s, marker)) return null;
            int a = s + marker.Length, e = a;
            while (e < m.Length && m[e] != ' ' && m[e] != ',') e++;
            return e > a ? m.Substring(a, e - a) : null;
        }

        public static bool ForcedAbsent(string m)
        {
            return PackageAfter(m, MissingState) != null && m.IndexOf("force absent", StringComparison.Ordinal) >= 0;
        }

        // A Feature on Demand, by the name of the package.
        public static bool IsFeatureOnDemand(string package)
        {
            return package.IndexOf("-FoD-", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public static partial class StoryEngine
    {
        sealed class SetupState
        {
            public int Errors, FirstEntry = -1, LastEntry = -1, Rank0, Rank1;
            public long First = Store.NoTime, Last = Store.NoTime;
        }

        sealed partial class KbState
        {
            // Lines that name the KB with a failing code but do not say that the install failed.
            public int Notes, NoteEntry = -1;
            public uint NoteCode;
            public long LastNoteTime = Store.NoTime;
            public readonly List<int> NoteEntries = new List<int>();
            // The last line that gives the package of the KB as Installed, in a log that has no failure of its own for it.
            public int StateEntry = -1;
            public long StateTime = Store.NoTime;
        }

        // What kind of log this is, for the advice about a code.
        public static AdviceContext ContextOf(LogSource s)
        {
            string n = s.Name ?? "";
            if (IsSetupLog(s)) return AdviceContext.Setup;
            if (Has(n, "smsts")) return AdviceContext.TaskSequence;
            if (s.Format == "cbs" || Has(n, "CBS", "CbsPersist", "WindowsUpdate", "WUAHandler", "UpdatesDeployment", "UpdatesHandler", "DISM", "UpdateStore")) return AdviceContext.Update;
            if (Has(n, "AppEnforce", "AppDiscovery", "IntuneManagementExtension", "AppWorkload", "AppActionProcessor", "AgentExecutor", "HealthScripts", "CAS.log", "ContentTransferManager")) return AdviceContext.Install;
            return AdviceContext.General;
        }

        static bool Has(string name, params string[] parts)
        {
            foreach (string p in parts) if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        // The logs of Windows Setup: by their names, or by the Panther folder they are in.
        static bool IsSetupLog(LogSource s)
        {
            string n = s.Name ?? "";
            if (Has(n, "setupact", "setuperr", "WinSetupMon")) return true;
            string p = (s.Path ?? "").Replace('/', '\\');
            return p.IndexOf("\\Panther\\", StringComparison.OrdinalIgnoreCase) >= 0 && !Has(n, "CBS");
        }

        sealed partial class Run
        {
            readonly Dictionary<int, SetupState> setups = new Dictionary<int, SetupState>();
            // The servicing session that each log is in, and the KBs that its Exec lines name.
            string[] session;
            List<string>[] sessionKbs;
            // The package that the last line of each log said has no current state.
            string[] missing;
            readonly List<int> forced = new List<int>();
            readonly List<string> forcedPackages = new List<string>();
            long forcedFirst = Store.NoTime, forcedLast = Store.NoTime;
            uint forcedCode;

            void Setup(int i, int o, long t, int src, byte sv)
            {
                if (sv != 3) return;
                SetupState s;
                if (!setups.TryGetValue(src, out s)) { s = new SetupState(); s.FirstEntry = i; s.First = t; s.Rank0 = o; setups[src] = s; }
                s.Errors++;
                s.LastEntry = i; s.Rank1 = o;
                if (t != Store.NoTime) s.Last = t;
            }

            // "Missing Current State value ..., force absent" and the "Failed to get visibility" that follows it for the same
            // package: servicing notes it and goes on. True when the line is such a failure, so it is not counted as an error.
            bool ForcedAbsent(string m, int i, long t, int src)
            {
                if (m.Length < 40) return false;
                if (m[0] == 'M')
                {
                    if (ServicingLines.ForcedAbsent(m)) missing[src] = ServicingLines.PackageAfter(m, ServicingLines.MissingState);
                    return false;
                }
                if (m[0] != 'F' || missing[src] == null) return false;
                string p = ServicingLines.PackageAfter(m, ServicingLines.NoVisibility);
                if (p == null || p != missing[src]) return false;
                missing[src] = null;
                if (!forcedPackages.Contains(p) && forcedPackages.Count < 200) forcedPackages.Add(p);
                if (forced.Count < MaxEvidence) forced.Add(i);
                uint code;
                if (StoryScan.Hresult(m, out code)) forcedCode = code;
                if (t != Store.NoTime && (forcedFirst == Store.NoTime || t < forcedFirst)) forcedFirst = t;
                if (t != Store.NoTime && (forcedLast == Store.NoTime || t > forcedLast)) forcedLast = t;
                return true;
            }

            void Update(string m, int i, int o, long t, int src)
            {
                if (m.Length < 24) return;
                string kb = m.IndexOf("KB", StringComparison.Ordinal) >= 0 ? StoryScan.Kb(m) : null;
                bool begins = false, ends = false;
                string id = m.IndexOf("Session: ", StringComparison.Ordinal) >= 0 ? ServicingLines.Session(m, out begins, out ends) : null;
                // The KB that the line is about: named in it, or the one KB of the session that the line ends.
                string sessionKb = null;
                if (id != null && begins) { session[src] = id; sessionKbs[src] = new List<string>(); }
                else if (id != null && ends && session[src] == id)
                {
                    if (sessionKbs[src].Count == 1) sessionKb = sessionKbs[src][0];
                    session[src] = null;
                }
                if (kb != null && session[src] != null && sessionKbs[src].Count < 2 && m.StartsWith("Exec:", StringComparison.Ordinal) && !sessionKbs[src].Contains(kb)) sessionKbs[src].Add(kb);
                if (m.IndexOf("Reboot required: yes", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    rebootAsked = i; rebootAskedTime = t; rebootKb = kb ?? sessionKb;
                }
                uint code = 0;
                bool hasCode = m.IndexOf("0x", StringComparison.Ordinal) >= 0 && StoryScan.Hresult(m, out code) && !BenignServicing(code);
                if (!hasCode) code = 0;
                if (sessionKb != null)
                {
                    if (hasCode) KbFailed(Kb(src, sessionKb), i, o, t, code);
                    else if (m.IndexOf("Reboot required: no", StringComparison.Ordinal) >= 0 && m.IndexOf("0x00000000", StringComparison.Ordinal) >= 0)
                    {
                        // A session that ended well only ends an earlier failure of its KB.
                        KbState s;
                        if (kbs[src] != null && kbs[src].TryGetValue(sessionKb, out s) && s.Fails > 0) KbInstalled(s, i, o, t);
                    }
                    return;
                }
                if (kb == null) return;
                if (hasCode && ServicingLines.Failed(m, kb)) { KbFailed(Kb(src, kb), i, o, t, code); return; }
                if (hasCode && (sev[i] == 3 || m.IndexOf("ailed", StringComparison.Ordinal) >= 0))
                {
                    KbState n = Kb(src, kb);
                    n.Notes++;
                    if (n.NoteEntry < 0) { n.NoteEntry = i; n.NoteCode = code; if (n.FailEntry < 0) n.Rank0 = o; }
                    n.LastNoteTime = t; n.Rank1 = o;
                    if (n.NoteEntries.Count < 100) n.NoteEntries.Add(i);
                    return;
                }
                if (hasCode) return;
                if (ServicingLines.Installed(m, kb)) KbInstalled(Kb(src, kb), i, o, t);
                else if (ServicingLines.StateInstalled(m, kb))
                {
                    KbState s = Kb(src, kb);
                    if (s.Fails > 0 || s.Notes > 0) KbInstalled(s, i, o, t);
                    else
                    {
                        // Another open log may have the failure: MergeKbs compares the times.
                        if (s.StateEntry < 0 && s.OkEntry < 0) s.Rank0 = o;
                        s.StateEntry = i; s.StateTime = t; s.Rank1 = o;
                    }
                }
            }

            void KbFailed(KbState k, int i, int o, long t, uint code)
            {
                k.Fails++;
                if (k.FailEntry < 0) { k.FailEntry = i; k.FailCode = code; k.FailTime = t; k.Rank0 = o; }
                k.LastFailTime = t; k.LastOk = false; k.Rank1 = o;
                if (k.FailTimes.Count < 200) { k.FailTimes.Add(t); k.FailEntries.Add(i); }
                usedCodes.Add(code);
            }

            static void KbInstalled(KbState k, int i, int o, long t)
            {
                k.LastOk = true; k.OkEntry = i; k.OkTime = t; k.Rank1 = o;
                if (k.FailEntry < 0 && k.NoteEntry < 0) k.Rank0 = o;
            }

            // Codes that CBS and Windows Update write in their normal work: a package that does not apply or is not there, and
            // "done, a restart is needed".
            static bool BenignServicing(uint code)
            {
                return code == 0x800F0805 || code == 0x800F081E || code == 0x80240017 || code == 0x800F080C || code == 0x80070BC2;
            }

            // The rows that Windows Setup and forced-absent packages give.
            void ServicingFacts(List<StoryFact> facts)
            {
                SetupFacts(facts);
                if (forced.Count == 0) return;
                bool fod = true;
                foreach (string p in forcedPackages) if (!ServicingLines.IsFeatureOnDemand(p)) fod = false;
                int n = forcedPackages.Count;
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Info; f.Kind = "cbsnote"; f.Weight = 1; f.Time = forcedLast; f.Entry = forced[0];
                string what = fod ? StoryText.Plural(n, "optional feature package", "optional feature packages") : StoryText.Plural(n, "package", "packages");
                f.Text = "CBS could not find the state of " + what + " and carried on" + (forcedCode != 0 ? " (" + StoryText.HresultText(forcedCode) + ")" : "") + ".";
                f.Short = "CBS could not find the state of " + what;
                f.Covers = forced.ToArray();
                facts.Add(f);
            }

            // Setup's own logs: what they logged as errors, from setuperr.log when it is open. No outcome is claimed.
            void SetupFacts(List<StoryFact> facts)
            {
                if (setups.Count == 0) return;
                List<int> srcs = new List<int>(setups.Keys);
                srcs.Sort();
                bool haveErr = srcs.Exists(delegate (int s) { return Has(st.Sources[s].Name ?? "", "setuperr"); });
                SetupState total = new SetupState();
                List<string> names = new List<string>();
                foreach (int s in srcs)
                {
                    if (haveErr && !Has(st.Sources[s].Name ?? "", "setuperr")) continue;
                    SetupState x = setups[s];
                    total.Errors += x.Errors;
                    if (x.First != Store.NoTime && (total.First == Store.NoTime || x.First < total.First)) total.First = x.First;
                    if (total.FirstEntry < 0) total.FirstEntry = x.FirstEntry;
                    if (total.LastEntry < 0 || x.Last >= total.Last) { total.Last = x.Last; total.LastEntry = x.LastEntry; }
                    if (!names.Contains(st.Sources[s].Name)) names.Add(st.Sources[s].Name);
                }
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Warning; f.Kind = "setup"; f.Weight = 5; f.Time = total.Last; f.Entry = total.LastEntry;
                f.Text = "Windows Setup logged " + StoryText.Plural(total.Errors, "error", "errors") + " in " + string.Join(" and ", names.ToArray()) + ". LogVice can't tell from these lines whether Setup succeeded.";
                f.Short = "Windows Setup logged errors";
                f.Why = "Last error: " + StoryText.Trim(msg[total.LastEntry], 150);
                f.Covers = new int[] { total.LastEntry, total.FirstEntry, firstErr >= 0 && setups.ContainsKey(srcOf[firstErr]) ? firstErr : -1 };
                facts.Add(f);
            }

            void Updates(List<StoryFact> facts)
            {
                MergeKbs();
                List<string> okNames = new List<string>();
                int okEntry = -1;
                for (int s = 0; s < nsrc; s++)
                {
                    if (kbs[s] == null) continue;
                    foreach (KeyValuePair<string, KbState> kv in kbs[s])
                    {
                        KbState k = kv.Value;
                        if (k.Fails > 0 && !k.LastOk)
                        {
                            StoryFact f = new StoryFact();
                            f.Severity = FactSeverity.Problem; f.Kind = "update"; f.Weight = 9; f.Time = k.LastFailTime; f.Entry = k.FailEntry;
                            f.Text = "Windows update " + k.Kb + " failed" + (k.LastFailTime != Store.NoTime ? " at " + Fmt(k.LastFailTime) : "") + " with " + StoryText.HresultText(k.FailCode) + (k.Fails > 1 ? ". It failed in " + k.Fails + " lines." : ".");
                            f.Short = "Windows update " + k.Kb + " failed (0x" + k.FailCode.ToString("X8", CultureInfo.InvariantCulture) + ")";
                            f.Why = UpdateWhy(k.FailCode);
                            f.Covers = new int[] { k.FailEntry };
                            AddUpdateItem(k, f, "failed with " + StoryText.HresultText(k.FailCode));
                            facts.Add(f);
                            TagLast(facts, new KbTag(k, false));
                        }
                        else if (k.Fails > 0)
                        {
                            StoryFact f = new StoryFact();
                            f.Severity = FactSeverity.Warning; f.Kind = "update"; f.Weight = 6; f.Time = k.OkTime; f.Entry = k.FailEntry;
                            f.Text = "Windows update " + k.Kb + " installed at " + Fmt(k.OkTime) + " after it failed at " + Fmt(k.FailTime) + " with " + StoryText.HresultText(k.FailCode) + ".";
                            f.Short = "Windows update " + k.Kb + " needed another try";
                            f.Why = UpdateWhy(k.FailCode);
                            f.Covers = new int[] { k.FailEntry, k.OkEntry };
                            AddUpdateItem(k, f, "installed after it failed with " + StoryText.HresultText(k.FailCode));
                            facts.Add(f);
                            TagLast(facts, new KbTag(k, true));
                        }
                        else if (k.Notes > 0 && !(k.OkEntry >= 0 && (k.OkTime == Store.NoTime || k.LastNoteTime == Store.NoTime || k.OkTime >= k.LastNoteTime)))
                        {
                            StoryFact f = new StoryFact();
                            f.Severity = FactSeverity.Warning; f.Kind = "update"; f.Weight = 6; f.Time = k.LastNoteTime; f.Entry = k.NoteEntry;
                            f.Text = "An error was logged for " + k.Kb + ": " + StoryText.HresultText(k.NoteCode) + ".";
                            f.Short = "An error was logged for " + k.Kb;
                            f.Why = UpdateWhy(k.NoteCode);
                            f.Covers = k.NoteEntries.ToArray();
                            Cluster c;
                            // The code is told here, unless other lines have it too.
                            if (clusters.TryGetValue(k.NoteCode, out c) && c.Count <= k.Notes) usedCodes.Add(k.NoteCode);
                            facts.Add(f);
                            TagLast(facts, new KbTag(k, false));
                        }
                        else if (k.LastOk)
                        {
                            okNames.Add(k.Kb);
                            if (okEntry < 0) okEntry = k.OkEntry;
                        }
                    }
                }
                if (okNames.Count > 0)
                {
                    okNames.Sort(StringComparer.Ordinal);
                    StoryFact g = new StoryFact();
                    g.Severity = FactSeverity.Good; g.Kind = "good"; g.Weight = 2; g.Time = Store.NoTime; g.Entry = okEntry;
                    g.Text = okNames.Count == 1 ? "Windows update " + okNames[0] + " installed." : StoryText.Plural(okNames.Count, "Windows update", "Windows updates") + " installed: " + NameList(okNames, 4) + ".";
                    facts.Add(g);
                    TagLast(facts, new GoodTag(StoryText.Plural(okNames.Count, "Windows update", "Windows updates") + " installed"));
                }
                if (rebootAsked >= 0 && (lastBoot == Store.NoTime || rebootAskedTime == Store.NoTime || lastBoot < rebootAskedTime))
                {
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Info; f.Kind = "update"; f.Weight = 5; f.Time = rebootAskedTime; f.Entry = rebootAsked;
                    f.Text = "A restart is needed to finish " + (rebootKb != null ? "the update " + rebootKb : "a Windows update") + ".";
                    f.Why = "Restart the device. Servicing finishes the update during the restart.";
                    facts.Add(f);
                    TagLast(facts, new RestartTag(rebootKb));
                }
            }

            void AddUpdateItem(KbState k, StoryFact f, string outcome)
            {
                StoryItem it = new StoryItem();
                it.Kind = "update"; it.Name = "Windows update " + k.Kb; it.FromRank = Math.Max(0, k.Rank0); it.ToRank = Math.Max(k.Rank0, k.Rank1);
                it.OutcomeEntry = f.Entry; it.Severity = f.Severity; it.Src = k.Src;
                it.Outcome = outcome;
                items.Add(it);
            }

            string UpdateWhy(uint code)
            {
                string next = ErrorAdvice.Next(code, AdviceContext.Update);
                if (!string.IsNullOrEmpty(next)) return next;
                foreach (FindingRule r in FindingRules.All)
                {
                    if (r.Id.StartsWith("wu-0x", StringComparison.Ordinal) && string.Equals(r.Id.Substring(3), "0x" + code.ToString("x", CultureInfo.InvariantCulture), StringComparison.Ordinal)) return r.Next[0];
                }
                return "Search CBS.log and WindowsUpdate.log for the lines just before the error.";
            }
        }
    }
}
