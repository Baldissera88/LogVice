namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The diagnosis from Windows events: Windows Installer, the Service Control Manager, restarts, Windows Update, device management,
    // crashes and DNS. An event counts only when its provider and its ID both match (see EventFacts), and what is said is what the
    // event says: nothing here guesses a cause.
    public static partial class StoryEngine
    {
        sealed class EvRec
        {
            public int Entry, Id, Src, Rank;
            public long Time;
            public string Prov = "", Text = "";
        }

        sealed partial class KbState
        {
            // The times of "installation started" events, and the ranges of the same update in other logs.
            public readonly List<long> StartTimes = new List<long>();
            public readonly List<int[]> Others = new List<int[]>();
        }

        sealed partial class Run
        {
            // At most this many events of one provider and ID are kept: the newest, as the rows come oldest first.
            const int MaxEvsPerKind = 400;
            readonly List<EvRec> evs = new List<EvRec>();
            readonly Dictionary<string, Queue<EvRec>> evKinds = new Dictionary<string, Queue<EvRec>>(StringComparer.Ordinal);

            // Event rows are read in this PC's time zone. The other logs keep the clock of the device that wrote them, and CMTrace rows
            // carry its offset. When the logs were written in another time zone than this PC's, an event row is moved onto the clock of
            // the logs, so that it lines up with the install it belongs to. evLogBias is the offset of the logs (UTC = local + bias).
            bool evClock;
            short evLogBias = Store.NoBias;
            short[] biasOf = new short[0];

            void EvtClock()
            {
                evClock = false;
                biasOf = st.Bias;
                bool anyEvt = false;
                for (int s = 0; s < nsrc; s++) if ((kinds[s] & K.Evt) != 0) anyEvt = true;
                if (!anyEvt) return;
                int n = Math.Min(count, Math.Min(biasOf.Length, srcOf.Length));
                for (int i = 0; i < n; i++)
                {
                    int s = srcOf[i];
                    if (s < 0 || s >= nsrc || (kinds[s] & K.Evt) != 0 || biasOf[i] == Store.NoBias || time[i] == Store.NoTime) continue;
                    evLogBias = biasOf[i];
                    int here;
                    try { here = -(int)Math.Round(TimeZoneInfo.Local.GetUtcOffset(new DateTime(time[i])).TotalMinutes); }
                    catch (Exception) { return; }
                    // The logs were written in this PC's time zone: the event rows already read on the same clock.
                    evClock = here != evLogBias;
                    return;
                }
            }

            // The time of an event row on the clock of the other logs.
            long EvtTime(int i, long t)
            {
                if (!evClock || t == Store.NoTime || i < 0 || i >= biasOf.Length || biasOf[i] == Store.NoBias) return t;
                return t + (biasOf[i] - evLogBias) * TimeSpan.TicksPerMinute;
            }

            bool EvtKey(int i, string m, out string prov, out int id)
            {
                prov = "";
                id = 0;
                if (!EventFacts.IdOf(m, out id)) return false;
                int c = compOf[i];
                if (c < 0) return false;
                prov = EventFacts.Norm(st.CompNames[c]);
                return EventFacts.Known(prov, id);
            }

            // First pass: remember the events that the diagnosis reads, and let boots and Windows Update events act at once.
            void EvtRecord(string m, int i, int o, long t, int src)
            {
                string prov;
                int id;
                if (!EvtKey(i, m, out prov, out id)) return;
                EvRec e = new EvRec();
                e.Entry = i; e.Id = id; e.Src = src; e.Rank = o; e.Time = t; e.Prov = prov; e.Text = m;
                string kk = prov + "|" + id.ToString(CultureInfo.InvariantCulture);
                Queue<EvRec> q;
                if (!evKinds.TryGetValue(kk, out q)) { q = new Queue<EvRec>(); evKinds[kk] = q; }
                if (q.Count >= MaxEvsPerKind) q.Dequeue();
                q.Enqueue(e);
                bool boot = (prov == EventFacts.Power && id == 41) || (prov == EventFacts.EventLogSvc && (id == 6008 || id == 6005));
                if (boot && t != Store.NoTime && (lastBoot == Store.NoTime || t > lastBoot)) lastBoot = t;
                if (prov == EventFacts.UpdateClient) EvtUpdate(id, m, i, o, t, src);
            }

            // Windows Update Client: 43 started, 19 installed, 20 failed with a code. They feed the same update problems as CBS.log.
            void EvtUpdate(int id, string m, int i, int o, long t, int src)
            {
                string kb = StoryScan.Kb(m);
                if (kb == null) return;
                KbState k = Kb(src, kb);
                if (id == 43)
                {
                    if (t != Store.NoTime && k.StartTimes.Count < 200) k.StartTimes.Add(t);
                    return;
                }
                if (id == 20)
                {
                    uint code;
                    if (!StoryScan.Hresult(m, out code)) return;
                    k.Fails++;
                    if (k.FailEntry < 0) { k.FailEntry = i; k.FailCode = code; k.FailTime = t; k.Rank0 = o; }
                    k.LastFailTime = t; k.LastOk = false; k.Rank1 = o;
                    if (k.FailTimes.Count < 200) { k.FailTimes.Add(t); k.FailEntries.Add(i); }
                    usedCodes.Add(code);
                    return;
                }
                if (id == 19)
                {
                    k.LastOk = true; k.OkEntry = i; k.OkTime = t; k.Rank1 = o;
                    if (k.FailEntry < 0) k.Rank0 = o;
                }
            }

            // After the first pass: a DNS timeout counts as a download error of an install only when the name it names is the host
            // of a download that failed; the others stay a warning of their own.
            readonly List<EvRec> dnsLoose = new List<EvRec>();

            void EvtAfterPass()
            {
                evs.Clear();
                foreach (Queue<EvRec> q in evKinds.Values) evs.AddRange(q);
                evs.Sort(delegate (EvRec a, EvRec b) { return a.Rank.CompareTo(b.Rank); });
                foreach (EvRec e in evs)
                {
                    if (e.Prov != EventFacts.Dns || e.Id != 1014) continue;
                    string host = DnsHost(e.Text);
                    DlErr match = null;
                    if (host != null)
                        foreach (DlErr d in dls)
                        {
                            if (d.Dns.Length > 0 || d.Entry >= msg.Length) continue;
                            if (msg[d.Entry].IndexOf(host, StringComparison.OrdinalIgnoreCase) >= 0) { match = d; break; }
                        }
                    if (match == null || dls.Count >= 600) { dnsLoose.Add(e); continue; }
                    DlErr n = new DlErr();
                    n.Entry = e.Entry; n.Rank = e.Rank; n.Src = e.Src; n.Time = e.Time; n.Sev = sev[e.Entry];
                    n.AppId = match.AppId; n.ContentId = match.ContentId; n.Dns = host;
                    dls.Add(n);
                }
            }

            static string DnsHost(string m)
            {
                string h = EventFacts.Between(m, "Name resolution for the name ", " timed out");
                if (h == null || h.Length > 120 || h.IndexOf(' ') >= 0) return null;
                return h.TrimEnd('.');
            }

            // ---------- merging the updates of several logs ----------

            static long Later(long a, long b)
            {
                if (a == Store.NoTime) return b;
                if (b == Store.NoTime) return a;
                return Math.Max(a, b);
            }

            // CBS.log and the Windows Update Client events can both tell about one update: the states become one.
            void MergeKbs()
            {
                Dictionary<string, KbState> main = new Dictionary<string, KbState>(StringComparer.Ordinal);
                for (int s = 0; s < nsrc; s++)
                {
                    if (kbs[s] == null) continue;
                    foreach (string kb in new List<string>(kbs[s].Keys))
                    {
                        KbState b = kbs[s][kb];
                        KbState a;
                        if (!main.TryGetValue(kb, out a)) { main[kb] = b; continue; }
                        kbs[s].Remove(kb);
                        bool timesKnown = a.OkTime != Store.NoTime || b.OkTime != Store.NoTime;
                        a.Fails += b.Fails;
                        a.Notes += b.Notes;
                        a.NoteEntries.AddRange(b.NoteEntries);
                        if (b.NoteEntry >= 0 && a.NoteEntry < 0) { a.NoteEntry = b.NoteEntry; a.NoteCode = b.NoteCode; }
                        a.LastNoteTime = Later(a.LastNoteTime, b.LastNoteTime);
                        a.FailTimes.AddRange(b.FailTimes);
                        a.FailEntries.AddRange(b.FailEntries);
                        a.StartTimes.AddRange(b.StartTimes);
                        if (b.FailEntry >= 0 && (a.FailEntry < 0 || (b.FailTime != Store.NoTime && (a.FailTime == Store.NoTime || b.FailTime < a.FailTime))))
                        { a.FailEntry = b.FailEntry; a.FailCode = b.FailCode; a.FailTime = b.FailTime; }
                        a.LastFailTime = Later(a.LastFailTime, b.LastFailTime);
                        if (b.OkEntry >= 0 && (a.OkEntry < 0 || (b.OkTime != Store.NoTime && (a.OkTime == Store.NoTime || b.OkTime > a.OkTime))))
                        { a.OkEntry = b.OkEntry; a.OkTime = b.OkTime; }
                        if (a.OkTime != Store.NoTime && a.LastFailTime != Store.NoTime) a.LastOk = a.OkTime > a.LastFailTime;
                        else a.LastOk = a.LastOk && b.LastOk;
                        if (timesKnown && a.Fails == 0) a.LastOk = a.OkEntry >= 0;
                        if (b.StateEntry >= 0 && (a.StateEntry < 0 || b.StateTime > a.StateTime)) { a.StateEntry = b.StateEntry; a.StateTime = b.StateTime; }
                        a.Others.Add(new int[] { b.Src, b.Rank0, b.Rank1 });
                    }
                }
                // A package state Installed that is later than the last failure, also when another log says it.
                foreach (KbState k in main.Values)
                {
                    if (k.LastOk || k.StateEntry < 0 || k.StateTime == Store.NoTime || (k.Fails == 0 && k.Notes == 0)) continue;
                    long last = Later(k.LastFailTime, k.LastNoteTime);
                    if (last == Store.NoTime || k.StateTime < last) continue;
                    k.LastOk = true; k.OkEntry = k.StateEntry; k.OkTime = k.StateTime;
                }
            }

            // ---------- the problems ----------

            string EvTime(long t)
            {
                return t == Store.NoTime ? "" : Fmt(t);
            }

            static string At(string when)
            {
                return when.Length == 0 ? "" : " at " + when;
            }

            // Called from BuildProblems with the problems made so far. Adds the problems that come from events, and puts what
            // events say into the problems that are already there.
            void EventProblems(List<Problem> list, List<Problem> appProbs)
            {
                if (evs.Count == 0) return;
                MsiEvents(list, appProbs);
                ServiceEvents(list);
                RestartEvents(list);
                UpdateRestartCleared(list);
                PolicyEvents(list);
                CrashEvents(list);
                DnsEvents(list);
            }

            static bool GoodStatus(long s)
            {
                return s == 0 || s == 3010 || s == 1641 || s == 1707;
            }

            // ----- Windows Installer -----

            static bool SameProduct(string name, string version, string app)
            {
                string a = (app ?? "").Trim().ToLowerInvariant();
                string n = (name ?? "").Trim().ToLowerInvariant();
                if (a.Length == 0 || n.Length == 0) return false;
                if (a == n || a.StartsWith(n + " ", StringComparison.Ordinal) || n.StartsWith(a + " ", StringComparison.Ordinal)) return true;
                string v = (version ?? "").Trim().ToLowerInvariant();
                return v.Length > 0 && (a == n + " " + v || a.StartsWith(n + " " + v + " ", StringComparison.Ordinal));
            }

            string MsiSentence(EvRec e, string name)
            {
                string when = At(EvTime(e.Time));
                long s = EventFacts.MsiStatus(e.Text);
                bool removal = e.Id == 1034 || e.Id == 11724;
                if (e.Id == 1033 || e.Id == 1034)
                {
                    if (s < 0) return "Windows Installer recorded the end of the " + (removal ? "removal" : "installation") + " of " + name + when + ".";
                    if (s == 0) return "Windows Installer recorded a successful " + (removal ? "removal" : "installation") + " of " + name + when + " (status 0).";
                    if (s == 3010) return "Windows Installer recorded that the " + (removal ? "removal" : "installation") + " of " + name + " finished and needs a restart (status 3010)" + when + ".";
                    if (s == 1641) return "Windows Installer recorded that the " + (removal ? "removal" : "installation") + " of " + name + " finished and started a restart (status 1641)" + when + ".";
                    return "Windows Installer recorded status " + s.ToString(CultureInfo.InvariantCulture) + (removal ? " for the removal of " : " for ") + name + when + ".";
                }
                if (e.Id == 11708) return "Windows Installer recorded that the installation of " + name + " failed" + when + ".";
                if (e.Id == 11707) return "Windows Installer recorded that the installation of " + name + " completed successfully" + when + ".";
                return "Windows Installer recorded that the removal of " + name + " completed successfully" + when + ".";
            }

            bool MsiFailed(EvRec e)
            {
                if (e.Id == 11708) return true;
                if (e.Id == 1033) { long s = EventFacts.MsiStatus(e.Text); return s >= 0 && !GoodStatus(s); }
                return false;
            }

            void MsiEvents(List<Problem> list, List<Problem> appProbs)
            {
                List<EvRec> ms = new List<EvRec>();
                foreach (EvRec e in evs) if (e.Prov == EventFacts.Msi) ms.Add(e);
                if (ms.Count == 0) return;
                HashSet<EvRec> used = new HashSet<EvRec>();
                foreach (Problem p in appProbs)
                {
                    if (!list.Contains(p) || p.App.Length == 0) continue;
                    long lo = Store.NoTime, hi = Store.NoTime;
                    foreach (ProblemTry r in p.Tries)
                    {
                        if (r.Start != Store.NoTime && (lo == Store.NoTime || r.Start < lo)) lo = r.Start;
                        long f = r.Finish != Store.NoTime ? r.Finish : r.Start;
                        if (f != Store.NoTime && (hi == Store.NoTime || f > hi)) hi = f;
                    }
                    if (lo == Store.NoTime) lo = p.First;
                    if (hi == Store.NoTime) hi = p.Last;
                    if (lo == Store.NoTime || hi == Store.NoTime) continue;
                    EvRec best = null;
                    List<EvRec> mine = new List<EvRec>();
                    foreach (EvRec e in ms)
                    {
                        if (e.Time == Store.NoTime || e.Time < lo - 2 * TimeSpan.TicksPerMinute || e.Time > hi + 5 * TimeSpan.TicksPerMinute) continue;
                        string name = EventFacts.MsiProduct(e.Text);
                        if (name == null || !SameProduct(name, EventFacts.After(e.Text, "Product Version:"), p.App)) continue;
                        mine.Add(e);
                        // The event with a status says most, then the one that says failed, then the latest.
                        bool bs = best != null && (best.Id == 1033 || best.Id == 1034);
                        bool es = e.Id == 1033 || e.Id == 1034;
                        if (best == null || (es && !bs) || (es == bs && e.Time >= best.Time)) best = e;
                    }
                    if (best == null) continue;
                    foreach (EvRec e in mine) { used.Add(e); AddEv(p, e.Entry); }
                    // With an installer log the cause comes from it; without one the status is evidence, not a cause.
                    if (p.Cause == null)
                    {
                        string s = MsiSentence(best, p.App);
                        p.Also = p.Also.Length > 0 ? p.Also + " " + s : s;
                    }
                }
                // A failed install of an app that the logs do not tell about is a problem of its own.
                Dictionary<string, List<EvRec>> loose = new Dictionary<string, List<EvRec>>(StringComparer.OrdinalIgnoreCase);
                List<string> order = new List<string>();
                foreach (EvRec e in ms)
                {
                    if (used.Contains(e) || !MsiFailed(e)) continue;
                    string name = EventFacts.MsiProduct(e.Text);
                    if (name == null) continue;
                    List<EvRec> l;
                    if (!loose.TryGetValue(name, out l)) { l = new List<EvRec>(); loose[name] = l; order.Add(name); }
                    l.Add(e);
                }
                foreach (string name in order)
                {
                    bool told = false;
                    foreach (Problem q in list) if (q.Kind != "msievent" && q.Sentence.IndexOf(name, StringComparison.OrdinalIgnoreCase) >= 0 && (q.Kind == "msi" || q.Kind == "app")) told = true;
                    if (told || list.Count > MaxProblems) continue;
                    List<EvRec> l = loose[name];
                    EvRec last = l[l.Count - 1];
                    foreach (EvRec e in l) if (e.Id == 1033 && (last.Id != 1033 || e.Time >= last.Time)) last = e;
                    long s = EventFacts.MsiStatus(last.Text);
                    Problem p = new Problem();
                    p.Kind = "msievent";
                    p.Id = "msievent|" + name.ToLowerInvariant();
                    p.Severity = FactSeverity.Problem;
                    p.Status = ProblemStatus.Failed;
                    p.Title = name;
                    p.App = name;
                    p.Attempts = l.Count;
                    p.First = l[0].Time; p.Last = last.Time;
                    p.KeyEntry = last.Entry;
                    foreach (EvRec e in l) AddEv(p, e.Entry);
                    p.Sentence = MsiSentence(last, name);
                    if (s > 0) { p.HasCode = true; p.Code = s; p.CodeText = s.ToString(CultureInfo.InvariantCulture); }
                    p.Sub = Join(s > 0 ? s.ToString(CultureInfo.InvariantCulture) : "failed", EvTime(last.Time));
                    p.Meta = Join("Windows Installer event " + last.Id.ToString(CultureInfo.InvariantCulture), EvTime(last.Time));
                    p.Checks.Add("Turn on verbose logging for the install (msiexec /l*v) and look for \"return value 3\" in the MSI log.");
                    p.Fallback = FallbackInstaller;
                    list.Add(p);
                }
            }

            // ----- services -----

            static string TimeoutOf(string m)
            {
                string ms = EventFacts.Between(m, "(", " milliseconds)");
                long v;
                return ms != null && long.TryParse(ms, NumberStyles.None, CultureInfo.InvariantCulture, out v) ? (v >= 1000 ? (v / 1000).ToString(CultureInfo.InvariantCulture) + " s" : ms + " ms") : null;
            }

            // What the event says happened to the service, as the end of a sentence about it.
            static string ServicePhrase(EvRec e)
            {
                string m = e.Text;
                switch (e.Id)
                {
                    case 7000:
                        {
                            string r = EventFacts.LineAfter(m, "due to the following error:");
                            return "failed to start" + (r != null ? ": " + r : "");
                        }
                    case 7023:
                        {
                            string r = EventFacts.LineAfter(m, "terminated with the following error:");
                            return "stopped with an error" + (r != null ? ": " + r : "");
                        }
                    case 7009:
                        {
                            string to = TimeoutOf(m);
                            return "did not start in time" + (to != null ? " (Windows waited " + to + ")" : "");
                        }
                    case 7011:
                        {
                            string to = TimeoutOf(m);
                            return "did not answer a request in time" + (to != null ? " (Windows waited " + to + ")" : "");
                        }
                    case 7038:
                        {
                            string acct = EventFacts.Between(m, "unable to log on as ", " with the currently");
                            string r = EventFacts.LineAfter(m, "due to the following error:");
                            return "could not log on" + (acct != null ? " as " + acct : "") + (r != null ? ": " + r : "");
                        }
                    default:
                        {
                            string n = EventFacts.Between(m, "has done this ", " time");
                            return "stopped unexpectedly" + (n != null ? " (" + n + (n == "1" ? " time" : " times") + ")" : "");
                        }
                }
            }

            // The event that says most about why: a failed log on, then an error, then a timeout.
            static int ServiceWeight(int id)
            {
                return id == 7038 ? 5 : id == 7023 ? 4 : id == 7000 ? 3 : id == 7009 ? 2 : 1;
            }

            static bool SevereService(int id)
            {
                return id == 7000 || id == 7009 || id == 7011 || id == 7023 || id == 7038;
            }

            void ServiceEvents(List<Problem> list)
            {
                Dictionary<string, List<EvRec>> by = new Dictionary<string, List<EvRec>>(StringComparer.OrdinalIgnoreCase);
                List<string> order = new List<string>();
                foreach (EvRec e in evs)
                {
                    if (e.Prov != EventFacts.Scm) continue;
                    string n = EventFacts.ServiceName(e.Id, e.Text);
                    if (n == null) continue;
                    List<EvRec> l;
                    if (!by.TryGetValue(n, out l)) { l = new List<EvRec>(); by[n] = l; order.Add(n); }
                    l.Add(e);
                }
                foreach (string name in order)
                {
                    if (list.Count > MaxProblems) break;
                    List<EvRec> l = by[name];
                    EvRec key = null;
                    bool severe = false;
                    List<string> ids = new List<string>();
                    foreach (EvRec e in l)
                    {
                        string idText = e.Id.ToString(CultureInfo.InvariantCulture);
                        if (!ids.Contains(idText)) ids.Add(idText);
                        if (SevereService(e.Id)) { if (!severe || key == null || ServiceWeight(e.Id) > ServiceWeight(key.Id) || (ServiceWeight(e.Id) == ServiceWeight(key.Id) && e.Rank >= key.Rank)) key = e; severe = true; }
                        else if (!severe && (key == null || e.Rank >= key.Rank)) key = e;
                    }
                    Problem p = new Problem();
                    p.Kind = "service";
                    p.Id = "service|" + name.ToLowerInvariant();
                    p.Service = name;
                    p.Severity = severe ? FactSeverity.Problem : FactSeverity.Warning;
                    p.Status = severe ? ProblemStatus.Failed : ProblemStatus.Warning;
                    p.Title = "Service " + name;
                    p.Attempts = l.Count;
                    p.First = l[0].Time; p.Last = l[l.Count - 1].Time;
                    foreach (EvRec e in l) { if (e.Time != Store.NoTime && (p.First == Store.NoTime || e.Time < p.First)) p.First = e.Time; if (e.Time != Store.NoTime && (p.Last == Store.NoTime || e.Time > p.Last)) p.Last = e.Time; }
                    p.KeyEntry = key.Entry;
                    foreach (EvRec e in l) AddEv(p, e.Entry);
                    p.Reason = ServicePhrase(key);
                    p.EventId = key.Id.ToString(CultureInfo.InvariantCulture);
                    p.Sentence = "The service " + name + " " + p.Reason + (p.Reason.EndsWith(".", StringComparison.Ordinal) ? "" : ".");
                    string last = EvTime(p.Last);
                    p.Sub = Join(p.EventId, l.Count > 1 ? StoryText.Times(l.Count) : "", last);
                    p.Meta = Join(Attempts(l.Count, last), "Service Control Manager event" + (ids.Count > 1 ? "s " : " ") + string.Join(", ", ids.ToArray()));
                    if (key.Id == 7038) p.Checks.Add("Check the password and the log on rights of the account that the service runs as.");
                    else if (key.Id == 7000 || key.Id == 7023) p.Checks.Add("Look up the error in the event, and check the service's file and the services it depends on.");
                    else if (key.Id == 7009 || key.Id == 7011) p.Checks.Add("Check what the service waits for when it starts, such as the services it depends on.");
                    else p.Checks.Add("Look in the Application event log for a crash of the service's program at that time.");
                    list.Add(p);
                }
            }

            // ----- restarts -----

            void RestartEvents(List<Problem> list)
            {
                List<EvRec> bad = new List<EvRec>();
                foreach (EvRec e in evs)
                    if ((e.Prov == EventFacts.Power && e.Id == 41) || (e.Prov == EventFacts.EventLogSvc && e.Id == 6008)) bad.Add(e);
                bad.Sort(delegate (EvRec a, EvRec b) { return a.Rank.CompareTo(b.Rank); });
                int n = 0;
                int i = 0;
                while (i < bad.Count && n < 3)
                {
                    int j = i + 1;
                    while (j < bad.Count && bad[i].Time != Store.NoTime && bad[j].Time != Store.NoTime && bad[j].Time - bad[j - 1].Time <= 10 * TimeSpan.TicksPerMinute) j++;
                    EvRec first = bad[i], last = bad[j - 1];
                    Problem p = new Problem();
                    p.Kind = "restart";
                    p.Id = "restart|unexpected" + (n > 0 ? "|" + (n + 1).ToString(CultureInfo.InvariantCulture) : "");
                    p.Severity = FactSeverity.Warning;
                    p.Status = ProblemStatus.Warning;
                    p.Title = "Unexpected restart";
                    p.Attempts = 1;
                    p.First = first.Time; p.Last = last.Time;
                    p.KeyEntry = first.Entry;
                    for (int k = i; k < j; k++) AddEv(p, bad[k].Entry);
                    string when = EvTime(first.Time);
                    p.Sentence = "The device started again without a clean shutdown" + At(when) + ".";
                    p.Sub = when;
                    p.Meta = Join(when, "Windows event log: " + (first.Prov == EventFacts.Power ? "Kernel-Power 41" : "Event log 6008"));
                    p.Checks.Add("Look for a crash or a power loss just before this time. A crash writes a BugCheck event (1001) in the System log.");
                    list.Add(p);
                    n++;
                    i = j;
                }
                // Restarts that a person or a program asked for, and clean shutdowns: notes.
                List<EvRec> asked = new List<EvRec>();
                foreach (EvRec e in evs) if (e.Prov == EventFacts.User32 && e.Id == 1074) asked.Add(e);
                int notes = 0;
                for (int k = asked.Count - 1; k >= 0 && notes < 2; k--, notes++)
                {
                    EvRec e = asked[k];
                    string proc = EventFacts.Between(e.Text, "The process ", " (");
                    if (proc != null) { int s = proc.LastIndexOfAny(new char[] { '\\', '/' }); if (s >= 0) proc = proc.Substring(s + 1); }
                    string type = EventFacts.LineAfter(e.Text, "Shutdown Type:");
                    string reason = EventFacts.LineAfter(e.Text, "for the following reason:");
                    string what = type == null ? "A restart or shutdown" : type.ToLowerInvariant().StartsWith("restart", StringComparison.Ordinal) ? "A restart" : type.ToLowerInvariant().StartsWith("power", StringComparison.Ordinal) ? "A power off" : "A shutdown";
                    string when = EvTime(e.Time);
                    Problem p = new Problem();
                    p.Kind = "restart";
                    p.Id = "restart|asked|" + e.Entry.ToString(CultureInfo.InvariantCulture);
                    p.Severity = FactSeverity.Info;
                    p.Status = ProblemStatus.Note;
                    p.Title = what + " was started";
                    p.Attempts = 1;
                    p.First = e.Time; p.Last = e.Time;
                    p.KeyEntry = e.Entry;
                    AddEv(p, e.Entry);
                    p.Sentence = what + " was started" + (proc != null ? " by " + proc : "") + (reason != null ? " for this reason: " + reason : "") + At(when) + ".";
                    p.Sub = when;
                    p.Meta = Join(when, "Windows event log: User32 1074");
                    // A clean shutdown soon after belongs to it.
                    foreach (EvRec c in evs)
                        if (c.Prov == EventFacts.EventLogSvc && c.Id == 6006 && c.Time != Store.NoTime && e.Time != Store.NoTime && c.Time >= e.Time && c.Time - e.Time <= 10 * TimeSpan.TicksPerMinute) { AddEv(p, c.Entry); break; }
                    list.Add(p);
                }
            }

            // A restart that is needed after an install (exit code 3010 or 1641) is over when the device has started since.
            void UpdateRestartCleared(List<Problem> list)
            {
                if (lastBoot == Store.NoTime) return;
                foreach (Problem p in list)
                {
                    if (p.Kind != "app" || p.Status != ProblemStatus.RestartNeeded || p.Last == Store.NoTime || lastBoot <= p.Last) continue;
                    p.Status = ProblemStatus.Note;
                    p.Severity = FactSeverity.Info;
                    p.Sentence = p.App + " installed and needed a restart. The device has started since" + At(EvTime(lastBoot)) + ".";
                    p.Sub = Join("restarted since", EvTime(p.Last));
                    p.Checks.Clear();
                }
            }

            // ----- device management -----

            static string InParens(string m, string label)
            {
                string v = EventFacts.Between(m, label + ": (", ")");
                return v != null && v.Length <= 300 ? v : null;
            }

            void PolicyEvents(List<Problem> list)
            {
                Dictionary<string, Problem> by = new Dictionary<string, Problem>(StringComparer.OrdinalIgnoreCase);
                int made = 0;
                foreach (EvRec e in evs)
                {
                    if (e.Prov != EventFacts.Mdm || (e.Id != 404 && e.Id != 454) || sev[e.Entry] < 2) continue;
                    // 404 and 454 of MDM ConfigurationManager name the setting as "CSP URI: (...)"; PolicyManager events name
                    // "Policy: (...)" and "Area: (...)". Without either, the CSP's name is the best there is.
                    string what;
                    string result = InParens(e.Text, "Result");
                    if (result != null) { result = result.TrimEnd('.', ' '); if (result.Length == 0) result = null; }
                    string path = InParens(e.Text, "CSP URI") ?? InParens(e.Text, "Command Location Uri") ?? InParens(e.Text, "Target");
                    if (path != null) what = "The device management command for " + path + " failed";
                    else
                    {
                        string pol = InParens(e.Text, "Policy");
                        string area = InParens(e.Text, "Area");
                        if (pol != null)
                        {
                            path = (area != null ? area + "/" : "") + pol;
                            what = "The policy " + path + " could not be applied";
                        }
                        else
                        {
                            path = InParens(e.Text, "CSP Name") ?? InParens(e.Text, "Provider Name");
                            if (path == null) continue;
                            what = "A device management command for the " + path + " CSP failed";
                        }
                    }
                    Problem p;
                    if (!by.TryGetValue(path, out p))
                    {
                        if (made >= 6 || list.Count > MaxProblems) continue;
                        made++;
                        p = new Problem();
                        p.Kind = "policy";
                        p.Id = "policy|" + path.ToLowerInvariant();
                        p.Severity = FactSeverity.Warning;
                        p.Status = ProblemStatus.Warning;
                        p.Title = path;
                        p.First = e.Time;
                        p.KeyEntry = e.Entry;
                        p.Sentence = what + (result != null ? " with the result: " + result : "") + ".";
                        uint code;
                        if (result != null && StoryScan.Hresult(result, out code)) { p.HasCode = true; p.Code = code; p.CodeText = HexLabel(code); p.Meta = StoryText.HresultText(code); }
                        else p.Meta = result ?? "";
                        p.Checks.Add("Read the full event for the setting, then check the policy that sets it in Intune.");
                        by[path] = p;
                        list.Add(p);
                    }
                    p.Attempts++;
                    p.Last = e.Time;
                    AddEv(p, e.Entry);
                }
                foreach (Problem p in by.Values)
                {
                    string last = EvTime(p.Last);
                    p.Sub = Join(p.Attempts > 1 ? StoryText.Times(p.Attempts) : "", last);
                    p.Meta = Join(p.Meta, Attempts(p.Attempts, last), "Windows event log: Device management");
                }
            }

            // ----- crashes -----

            static bool WatchedProgram(string exe)
            {
                string e = (exe ?? "").Trim().ToLowerInvariant();
                return e == "intunemanagementextension.exe" || e == "agentexecutor.exe" || e == "ccmexec.exe" || e == "msiexec.exe";
            }

            void CrashEvents(List<Problem> list)
            {
                Dictionary<string, Problem> by = new Dictionary<string, Problem>(StringComparer.OrdinalIgnoreCase);
                foreach (EvRec e in evs)
                {
                    string exe, detail;
                    if (e.Prov == EventFacts.AppError && e.Id == 1000)
                    {
                        exe = EventFacts.Between(e.Text, "Faulting application name: ", ",");
                        if (!WatchedProgram(exe)) continue;
                        string mod = EventFacts.Between(e.Text, "Faulting module name: ", ",");
                        string code = EventFacts.LineAfter(e.Text, "Exception code:");
                        detail = (mod != null ? "Faulting module " + mod : "") + (mod != null && code != null ? ", " : "") + (code != null ? "exception code " + code : "");
                    }
                    else if (e.Prov == EventFacts.DotNet && e.Id == 1026)
                    {
                        exe = EventFacts.LineAfter(e.Text, "Application:");
                        if (!WatchedProgram(exe)) continue;
                        string ex = EventFacts.LineAfter(e.Text, "Exception Info:");
                        detail = ex != null ? "Unhandled exception " + ex : "";
                    }
                    else continue;
                    Problem p;
                    if (!by.TryGetValue(exe, out p))
                    {
                        if (list.Count > MaxProblems) continue;
                        p = new Problem();
                        p.Kind = "crash";
                        p.Id = "crash|" + exe.ToLowerInvariant();
                        p.Severity = FactSeverity.Warning;
                        p.Status = ProblemStatus.Warning;
                        p.Title = exe;
                        p.App = "";
                        p.First = e.Time;
                        p.KeyEntry = e.Entry;
                        p.Meta = detail;
                        p.Checks.Add("Open the event: it names the module and the exception where the program failed.");
                        by[exe] = p;
                        list.Add(p);
                    }
                    if (p.Meta.Length == 0 && detail.Length > 0) p.Meta = detail;
                    p.Attempts++;
                    p.Last = e.Time;
                    AddEv(p, e.Entry);
                }
                foreach (Problem p in by.Values)
                {
                    string last = EvTime(p.Last);
                    p.Sentence = p.Title + " stopped unexpectedly" + (p.Attempts > 1 ? " (" + StoryText.Times(p.Attempts) + ")" : "") + At(last) + ".";
                    p.Sub = Join(p.Attempts > 1 ? StoryText.Times(p.Attempts) : "", last);
                    p.Meta = Join(p.Meta, "Windows event log: crash");
                }
            }

            // ----- DNS -----

            void DnsEvents(List<Problem> list)
            {
                if (dnsLoose.Count == 0 || list.Count > MaxProblems) return;
                List<string> hosts = new List<string>();
                long first = Store.NoTime, last = Store.NoTime;
                Problem p = new Problem();
                foreach (EvRec e in dnsLoose)
                {
                    string h = DnsHost(e.Text);
                    if (h != null && !hosts.Contains(h.ToLowerInvariant()) && hosts.Count < 20) hosts.Add(h.ToLowerInvariant());
                    if (e.Time != Store.NoTime && (first == Store.NoTime || e.Time < first)) first = e.Time;
                    if (e.Time != Store.NoTime && (last == Store.NoTime || e.Time > last)) last = e.Time;
                    AddEv(p, e.Entry);
                }
                p.Kind = "dns";
                p.Id = "dns|timeouts";
                p.Severity = FactSeverity.Warning;
                p.Status = ProblemStatus.Warning;
                p.Title = "DNS timeouts";
                p.Attempts = dnsLoose.Count;
                p.First = first; p.Last = last;
                p.KeyEntry = dnsLoose[0].Entry;
                int shown = Math.Min(3, hosts.Count);
                string names = string.Join(", ", hosts.GetRange(0, shown).ToArray()) + (hosts.Count > shown ? " and " + (hosts.Count - shown).ToString(CultureInfo.InvariantCulture) + " more" : "");
                p.Sentence = "DNS name resolution timed out " + StoryText.Times(dnsLoose.Count) + (hosts.Count > 0 ? ", for " + names : "") + ".";
                p.Sub = Join(StoryText.Times(dnsLoose.Count), EvTime(last));
                p.Meta = Join(Attempts(dnsLoose.Count, EvTime(last)), "Windows event log: DNS Client 1014");
                p.Checks.Add("Check the DNS servers of the device and its network connection.");
                list.Add(p);
            }
        }

    }

    // The Service Control Manager's reason joins the cause "Error 1920" of an installer that could not start the same service.
    public static class EventLinks
    {
            public static int Link(Story s)
            {
                if (s == null) return 0;
                int n = 0;
                foreach (Problem a in s.Problems)
                {
                    if (a.Cause == null || a.Cause.Rule != "msi-1920") continue;
                    string svc = EventFacts.Between(a.Cause.Text, "the service '", "'");
                    if (svc == null) continue;
                    foreach (Problem v in s.Problems)
                    {
                        if (v.Kind != "service" || !string.Equals(v.Service, svc, StringComparison.OrdinalIgnoreCase)) continue;
                        if (v.Last != Store.NoTime && a.First != Store.NoTime && a.Last != Store.NoTime && (v.Last < a.First - 5 * TimeSpan.TicksPerMinute || v.First > a.Last + 10 * TimeSpan.TicksPerMinute)) continue;
                        if (a.Cause.Text.IndexOf("Service Control Manager", StringComparison.Ordinal) < 0 && v.Reason.Length > 0)
                        {
                            string when = v.Last == Store.NoTime ? "" : " at " + s.Time(v.Last);
                            string t = a.Cause.Text;
                            a.Cause.Text = t + " The Service Control Manager recorded" + when + " (event " + v.EventId + ") that the service " + v.Reason + (v.Reason.EndsWith(".", StringComparison.Ordinal) ? "" : ".");
                            n++;
                        }
                        if (!a.Related.Contains(v.Id)) a.Related.Add(v.Id);
                        if (!v.Related.Contains(a.Id)) v.Related.Add(a.Id);
                        foreach (int e in v.Evidence) if (e >= 0 && a.Evidence.Count < 400 && !a.Evidence.Contains(e)) a.Evidence.Add(e);
                        break;
                    }
                }
                return n;
            }
        }
}
