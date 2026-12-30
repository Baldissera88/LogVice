namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.Text;

    // Reads the rows of the open logs once and says what happened: installs, task sequence steps, updates, scripts, repeated
    // errors, the first error and gaps. Every extractor only reads. The meaning of a code comes from LogVice's own tables.
    public static partial class StoryEngine
    {
        public const int MaxFacts = 8;

        // Builds the story of the first count rows of the merged list. Null when cancelled returns true.
        public static Story Build(Store st, int count, FindingsResult findings, Func<string, string> nameOf, Func<bool> cancelled)
        {
            Run r = new Run(st, count, findings ?? FindingsResult.None, nameOf, cancelled);
            return r.Go();
        }

        // The story when the rows could not be read: says so, and claims nothing about the logs.
        public static Story Unreadable()
        {
            Story s = new Story();
            s.Verdict = StoryVerdict.Unknown;
            s.Headline = "LogVice could not work out what happened in these logs. The rows are all in the list.";
            return s;
        }

        [Flags]
        enum K
        {
            None = 0, Enforce = 1, Ime = 2, Agent = 4, Smsts = 8, Cbs = 16, Health = 32, Evt = 64, C2r = 128, Msi = 256, Known = 512, Disc = 1024, Cas = 2048, Setup = 4096, Upd = 8192, Wua = 16384
        }

        const int Outcome_Unknown = 0, Outcome_Installed = 1, Outcome_Restart = 2, Outcome_Failed = 3, Outcome_NotDetected = 4, Outcome_Removed = 5,
            // 1618 or a FastRetry entry: the installer could not start because another install ran; the client tries again.
            Outcome_Retry = 6,
            // A removal that ended, but the app was still detected afterwards.
            Outcome_StillThere = 7,
            // Intune found the app with its detection rule without running the installer (it is there now).
            Outcome_Present = 8;

        sealed partial class AppRun
        {
            public string Key = "", Name = "", Verb = "install", Cmd = "";
            public string Where = "";
            public long Start = Store.NoTime, End = Store.NoTime;
            public int StartEntry = -1, EndEntry = -1, ExitEntry = -1, DetectEntry = -1, StartRank, EndRank;
            public bool HasExit, Unmatched;
            public long Exit;
            public string Word;
            public int Detect, Reported;
            public uint ReportCode;
            public int Secs = -1;
            public int Outcome;
            public long Finish = Store.NoTime;
            public bool Ime, PreDetected;
            public int Src = -1;
        }

        sealed class Cluster
        {
            public int Count, Errors, LastSrc = -1, FirstEntry = -1, LastEntry = -1;
            // The advice contexts of the lines, one bit each; the lines from smsts logs, and the last of them in each run.
            public int Contexts, TsCount;
            public Dictionary<TsState, int> TsRuns;
            public long First = Store.NoTime, Last = Store.NoTime;
            public readonly List<int> Samples = new List<int>();
            // The words that the lines wrote after the code, and how many lines wrote each; lines with no words after the code.
            public readonly Dictionary<string, int> Words = new Dictionary<string, int>(StringComparer.Ordinal);
            public int NoWords;

            // What the log says the code is: the words that every line has after it, or the most common ones with a note
            // that there are others. Null when no line has words after the code.
            public string Description()
            {
                string best = null;
                int n = 0;
                foreach (KeyValuePair<string, int> kv in Words)
                    if (kv.Value > n || (kv.Value == n && string.CompareOrdinal(kv.Key, best) < 0)) { best = kv.Key; n = kv.Value; }
                if (best == null) return null;
                return Words.Count == 1 && NoWords == 0 ? best : best + " (and other messages)";
            }
        }

        sealed partial class TsFail
        {
            public string Step = "";
            public int Src;
            // A later step of the same run started or ended: the task sequence did not stop here.
            public bool WentOn;
            public uint Code;
            public bool HasCode, Continued;
            public int Entry;
            public long Time;
        }

        sealed partial class TsState
        {
            public string Step;
            public int StepRank, StepEntry = -1;
            public long StepStart = Store.NoTime;
            public readonly List<TsFail> Fails = new List<TsFail>();
            public string LastOk;
            public long LastOkTime = Store.NoTime;
            public int LastOkEntry = -1, Steps, Rank0 = -1, Rank1;
            public long First = Store.NoTime, Last = Store.NoTime;
            public int Ended;
            public long EndCode;
            public int EndEntry = -1, EndRank;
            public long EndTime = Store.NoTime, Activity = Store.NoTime;
            public int Series, Src;
            public bool Seen;
        }

        sealed partial class KbState
        {
            public string Kb = "";
            public int Fails, FailEntry = -1, OkEntry = -1;
            public uint FailCode;
            public long FailTime = Store.NoTime, OkTime = Store.NoTime, LastFailTime = Store.NoTime;
            public bool LastOk;
            public int Rank0, Rank1, Src = -1;
        }

        sealed partial class ScriptRun
        {
            public string Name = "";
            public long Code;
            public long Time;
            public int Entry, Rank;
            public bool Ok;
            public string Where = "";
            public int Src = -1;
            // The policy id, or "".
            public string Id = "";
        }

        sealed partial class MsiState
        {
            public string Product;
            public int Outcome; // 1 ok, 2 failed
            public long Code = -1;
            public int OutcomeEntry = -1, ActionEntry = -1, ExitEntry = -1, Rank0 = -1, Rank1;
            public string Action;
            public long Time = Store.NoTime;
            public bool Seen, Removal;
            // A line of the log says that something failed.
            public bool HadFail;
        }

        sealed class Gap
        {
            public long From, To;
            public int FromEntry, ToEntry;
        }

        sealed partial class Run
        {
            readonly Store st;
            readonly int count;
            readonly FindingsResult findings;
            readonly Func<string, string> nameOf;
            readonly Func<bool> cancelled;
            readonly int[] order;
            readonly string[] msg;
            readonly long[] time, key;
            readonly byte[] sev;
            readonly ushort[] srcOf;
            readonly int[] compOf;
            readonly int nsrc;
            readonly K[] kinds;

            long first = Store.NoTime, last = Store.NoTime, prevT = Store.NoTime;
            int prevEntry = -1;
            readonly List<Gap> gaps = new List<Gap>();
            int firstErr = -1, firstErrRank = -1;
            long firstErrTime = Store.NoTime;
            int errLines;

            readonly Dictionary<uint, Cluster> clusters = new Dictionary<uint, Cluster>();
            readonly List<AppRun> runs = new List<AppRun>();
            readonly AppRun[] curRun;
            readonly Dictionary<string, string> learned = new Dictionary<string, string>(StringComparer.Ordinal);
            readonly TsState[] ts;
            readonly Dictionary<string, KbState>[] kbs;
            // smsts.log and its rotated files of one folder are one series; all the runs of all series, in order.
            readonly int[] seriesOf;
            readonly List<TsState> tsRuns = new List<TsState>();
            readonly AdviceContext[] contextOf;
            int rebootAsked = -1;
            long rebootAskedTime = Store.NoTime;
            string rebootKb;
            long lastBoot = Store.NoTime;
            readonly List<ScriptRun> scripts = new List<ScriptRun>();
            readonly List<ScriptRun> policies = new List<ScriptRun>();
            readonly List<StoryFact> extra = new List<StoryFact>();
            readonly MsiState[] msi;
            readonly List<StoryItem> items = new List<StoryItem>();
            int mpFails, mpFirstEntry = -1;
            long mpFirst = Store.NoTime, mpLast = Store.NoTime;
            uint mpCode;
            int mdmFails, mdmFirstEntry = -1;
            long mdmFirst = Store.NoTime;
            string mdmCsp, mdmResult;
            readonly HashSet<uint> usedCodes = new HashSet<uint>();
            bool multi, years;
            bool anyKnown;

            public Run(Store st, int count, FindingsResult findings, Func<string, string> nameOf, Func<bool> cancelled)
            {
                this.st = st;
                this.count = Math.Min(count, st.Count);
                this.findings = findings;
                this.nameOf = nameOf;
                this.cancelled = cancelled ?? delegate { return false; };
                order = st.Order;
                msg = st.Msg;
                time = st.Time;
                key = st.Key;
                sev = st.Sev;
                srcOf = st.Src;
                compOf = st.Comp;
                nsrc = st.Sources.Count;
                kinds = new K[Math.Max(1, nsrc)];
                curRun = new AppRun[Math.Max(1, nsrc)];
                ts = new TsState[Math.Max(1, nsrc)];
                kbs = new Dictionary<string, KbState>[Math.Max(1, nsrc)];
                seriesOf = Series(st);
                contextOf = new AdviceContext[Math.Max(1, nsrc)];
                session = new string[Math.Max(1, nsrc)];
                sessionKbs = new List<string>[Math.Max(1, nsrc)];
                missing = new string[Math.Max(1, nsrc)];
                msi = new MsiState[Math.Max(1, nsrc)];
                for (int s = 0; s < nsrc; s++) { kinds[s] = KindOf(st.Sources[s]); contextOf[s] = ContextOf(st.Sources[s]); }
            }

            static bool Name(string name, params string[] parts)
            {
                if (name == null) return false;
                foreach (string p in parts) if (name.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0) return true;
                return false;
            }

            static K KindOf(LogSource s)
            {
                K k = K.None;
                string n = s.Name ?? "";
                string f = s.Format ?? "";
                if (Name(n, "AppEnforce")) k |= K.Enforce;
                if (Name(n, "IntuneManagementExtension", "AppWorkload", "AppActionProcessor")) k |= K.Ime;
                if (Name(n, "AgentExecutor", "HealthScripts", "IntuneManagementExtension")) k |= K.Agent;
                if (Name(n, "smsts")) k |= K.Smsts;
                if (f == "cbs" || Name(n, "CBS", "CbsPersist", "WindowsUpdate", "WUAHandler", "UpdatesDeployment", "UpdatesHandler", "DISM", "UpdateStore")) k |= K.Cbs;
                if (Name(n, "CcmExec", "CcmMessaging", "LocationServices", "ClientLocation", "ClientIDManagerStartup", "CertificateMaintenance", "PolicyAgent", "StateMessage")) k |= K.Health;
                if (s.EventChannel || f == "evt") k |= K.Evt;
                if (f == "c2r") k |= K.C2r;
                if (f == "plain" || f == "" ) k |= K.Msi;
                if (k != K.None && k != K.Msi) k |= K.Known;
                if (f == "cm" || f == "cbs" || f == "evt" || f == "c2r" || f == "json" || f == "etl" || f == "sms") k |= K.Known;
                if (Name(n, "AppDiscovery")) k |= K.Disc;
                if (Name(n, "CAS.log", "ContentTransferManager", "DataTransferService", "ContentAccess")) k |= K.Cas;
                if (Name(n, "UpdatesDeployment", "UpdatesHandler")) k |= K.Upd;
                if (Name(n, "WUAHandler")) k |= K.Wua;
                // Windows Setup writes in the form of CBS.log, but it is not Windows Update.
                if (IsSetupLog(s)) k = (k & ~(K.Cbs | K.Msi)) | K.Setup | K.Known;
                return k;
            }

            bool Multi
            {
                get { return multi; }
            }

            string Label(int entry)
            {
                int c = compOf[entry];
                if (c >= 0) return st.CompNames[c];
                string n = st.Sources[srcOf[entry]].Name ?? "";
                int d = n.LastIndexOf('.');
                return d > 0 ? n.Substring(0, d) : n;
            }

            long TimeOf(int entry)
            {
                return time[entry] != Store.NoTime ? time[entry] : key[entry];
            }

            string AppName(string id, string parsed)
            {
                string n = nameOf != null ? nameOf(id) : null;
                if (string.IsNullOrEmpty(n) && learned.TryGetValue(id, out n)) { }
                if (string.IsNullOrEmpty(n)) n = parsed;
                if (string.IsNullOrEmpty(n)) n = "app " + id.Substring(0, 8) + "\u2026";
                return n;
            }

            // ---------- the pass over the rows ----------

            public Story Go()
            {
                Stopwatch sw = Stopwatch.StartNew();
                int scanned = 0;
                EvtClock();
                for (int o = 0; o < count; o++)
                {
                    if ((o & 4095) == 0 && cancelled()) return null;
                    int i = order != null && o < order.Length ? order[o] : o;
                    if (i < 0 || i >= st.Count) continue;
                    string m = msg[i];
                    scanned++;
                    if (m == null) continue;
                    int src = srcOf[i];
                    if (src >= nsrc) continue;
                    K k = kinds[src];
                    long t = time[i] != Store.NoTime ? time[i] : key[i];
                    if (t != Store.NoTime)
                    {
                        if (first == Store.NoTime || t < first) first = t;
                        if (last == Store.NoTime || t > last) last = t;
                        if (prevT != Store.NoTime && t - prevT > 10 * TimeSpan.TicksPerMinute) AddGap(prevT, t, prevEntry, i);
                        prevT = t;
                        prevEntry = i;
                    }
                    byte sv = sev[i];
                    // A package that servicing forced absent is told as a note, not counted as an error.
                    if ((k & K.Cbs) != 0 && ForcedAbsent(m, i, t, src)) sv = 1;
                    // A report that says an app went wrong is an error line, so the log is never called fine.
                    if ((k & K.Ime) != 0 && DeltaSaysError(m)) sv = 3;
                    if (sv >= 2) Repeated(m, i, o, t, sv, src);
                    if (sv == 3)
                    {
                        errLines++;
                        if (firstErr < 0) { firstErr = i; firstErrRank = o; firstErrTime = t; }
                    }
                    if ((k & K.Known) != 0) anyKnown = true;
                    if ((k & K.Enforce) != 0) Enforce(m, i, o, t, src);
                    if ((k & K.Ime) != 0) Ime(m, i, o, t, src);
                    if ((k & K.Agent) != 0) Script(m, i, o, t, src);
                    if ((k & K.Smsts) != 0) Smsts(m, i, o, t, src);
                    if ((k & K.Cbs) != 0 || (k & K.Evt) != 0 && m.StartsWith("Package ", StringComparison.Ordinal)) Update(m, i, o, t, src);
                    if ((k & K.Setup) != 0) Setup(i, o, t, src, sv);
                    if ((k & K.Health) != 0) Health(m, i, o, t, src, sv);
                    if ((k & K.Evt) != 0) { long te = EvtTime(i, t); EvtRecord(m, i, o, te, src); Event(m, i, o, te, sv); }
                    if ((k & K.C2r) != 0) C2r(m, i, o, t, src);
                    if ((k & K.Msi) != 0 && m.Length > 20 && (m.IndexOf("Product: ", StringComparison.Ordinal) >= 0 || m.IndexOf("Return value", StringComparison.Ordinal) >= 0 || m.IndexOf("MainEngineThread", StringComparison.Ordinal) >= 0 || m.IndexOf("Verbose logging started", StringComparison.Ordinal) >= 0)) Msi(m, i, o, t, src);
                    if ((k & K.Disc) != 0) Disc(m, i, o, t, src);
                    if ((k & K.Cas) != 0) CasLine(m, i, o, t, src);
                    if ((k & (K.Upd | K.Cas | K.Wua)) != 0) Outcomes(m, i, t, src, k);
                }
                for (int s = 0; s < nsrc; s++)
                {
                    if (curRun[s] != null) Finish(curRun[s], s);
                    curRun[s] = null;
                }
                EvtAfterPass();
                multi = first != Store.NoTime && last != Store.NoTime && new DateTime(first).Date != new DateTime(last).Date;
                years = first != Store.NoTime && last != Store.NoTime && new DateTime(first).Year != new DateTime(last).Year;
                Story story = Assemble(scanned);
                story.Milliseconds = sw.ElapsedMilliseconds;
                return story;
            }

            void AddGap(long from, long to, int fe, int te)
            {
                Gap g = new Gap();
                g.From = from; g.To = to; g.FromEntry = fe; g.ToEntry = te;
                gaps.Add(g);
                if (gaps.Count > 6)
                {
                    int small = 0;
                    for (int k = 1; k < gaps.Count; k++) if (gaps[k].To - gaps[k].From < gaps[small].To - gaps[small].From) small = k;
                    gaps.RemoveAt(small);
                }
            }

            // ---------- repeated errors ----------

            void Repeated(string m, int i, int o, long t, byte sv, int src)
            {
                uint code;
                int codeEnd;
                if (m.IndexOf("0x", StringComparison.Ordinal) < 0 && m.IndexOf("0X", StringComparison.Ordinal) < 0) return;
                if (!StoryScan.HresultAt(m, out code, out codeEnd)) return;
                Cluster c;
                if (!clusters.TryGetValue(code, out c))
                {
                    if (clusters.Count > 400) return;
                    c = new Cluster();
                    clusters[code] = c;
                    c.FirstEntry = i;
                    c.First = t;
                    c.Last = t;
                    c.LastSrc = src;
                    c.LastEntry = i;
                }
                c.Count++;
                if (sv == 3) c.Errors++;
                c.Contexts |= 1 << (int)contextOf[src];
                if ((kinds[src] & K.Smsts) != 0)
                {
                    TsState run = ts[seriesOf[src]];
                    if (run != null)
                    {
                        c.TsCount++;
                        if (c.TsRuns == null) c.TsRuns = new Dictionary<TsState, int>();
                        c.TsRuns[run] = o;
                    }
                }
                // Event logs list the newest row first: the first and the last are by time, not by position.
                if (t != Store.NoTime && (c.First == Store.NoTime || t < c.First)) { c.First = t; c.FirstEntry = i; }
                if (t == Store.NoTime) { if (c.Last == Store.NoTime) { c.LastSrc = src; c.LastEntry = i; } }
                else if (c.Last == Store.NoTime || t >= c.Last) { c.Last = t; c.LastSrc = src; c.LastEntry = i; }
                if (c.Samples.Count < 8) c.Samples.Add(i);
                string words = StoryScan.Following(m, codeEnd, 90);
                if (words == null) c.NoWords++;
                else
                {
                    int w;
                    if (c.Words.TryGetValue(words, out w)) c.Words[words] = w + 1;
                    else if (c.Words.Count < 8) c.Words[words] = 1;
                    else c.NoWords++;
                }
            }

            // ---------- ConfigMgr apps: AppEnforce ----------

            void Enforce(string m, int i, int o, long t, int src)
            {
                AppRun r = curRun[src];
                int a = m.IndexOf("enforcement for App DT \"", StringComparison.Ordinal);
                if (a > 0 && m.IndexOf("Starting", StringComparison.Ordinal) >= 0)
                {
                    if (r != null) Finish(r, src);
                    r = new AppRun();
                    r.Name = StoryScan.Quoted(m, "enforcement for App DT \"") ?? "an app";
                    r.Key = r.Name.ToLowerInvariant();
                    r.Verb = m.IndexOf("Uninstall", StringComparison.Ordinal) >= 0 ? "remove" : "install";
                    r.Start = t; r.StartEntry = i; r.StartRank = o; r.EndRank = o; r.EndEntry = i;
                    r.Where = Label(i);
                    curRun[src] = r;
                    Ev(r, i);
                    return;
                }
                if (r == null) return;
                r.EndRank = o;
                if (m.IndexOf("Content_", StringComparison.Ordinal) >= 0) ContentSeen(r, m);
                if (m.IndexOf("App enforcement completed", StringComparison.Ordinal) >= 0 || m.IndexOf("enforcement completed", StringComparison.Ordinal) >= 0)
                {
                    Ev(r, i);
                    int p = m.IndexOf("completed (", StringComparison.Ordinal);
                    long secs;
                    if (p >= 0 && StoryScan.Number(m, p + 10, out secs) && secs >= 0 && secs < 1000000) r.Secs = (int)secs;
                    r.Finish = t;
                    r.EndEntry = i;
                    Finish(r, src);
                    curRun[src] = null;
                    return;
                }
                if (r.Cmd.Length == 0)
                {
                    int c = m.IndexOf("ommand line:", StringComparison.Ordinal);
                    if (c >= 0)
                    {
                        string cmd = m.Substring(c + 12);
                        int nl = cmd.IndexOfAny(new char[] { '\r', '\n' });
                        if (nl >= 0) cmd = cmd.Substring(0, nl);
                        cmd = cmd.Trim();
                        if (cmd.Length > 0) { r.Cmd = cmd; r.CmdEntry = i; Ev(r, i); }
                    }
                }
                if (m.IndexOf("terminated with", StringComparison.Ordinal) >= 0)
                {
                    long code;
                    if (StoryScan.Exit(m, out code)) { r.HasExit = true; r.Exit = code; r.ExitEntry = i; r.Finish = t; r.EndEntry = i; Ev(r, i); }
                    return;
                }
                if (!r.HasExit) return;
                if (m.IndexOf("Matched exit code", StringComparison.Ordinal) >= 0)
                {
                    int p = m.IndexOf(" to a ", StringComparison.Ordinal);
                    if (p >= 0)
                    {
                        string rest = m.Substring(p + 6);
                        foreach (string w in new string[] { "SoftReboot", "HardReboot", "FastRetry", "Success", "Failure" })
                            if (rest.StartsWith(w, StringComparison.OrdinalIgnoreCase)) { r.Word = w; break; }
                    }
                    return;
                }
                if (m.IndexOf("Unmatched exit code", StringComparison.Ordinal) >= 0) { r.Unmatched = true; Ev(r, i); return; }
                if (m.IndexOf("not discovered", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("not detected", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    r.Detect = 2; r.DetectEntry = i; Ev(r, i);
                    if (r.Finish == Store.NoTime || t > r.Finish) r.Finish = t;
                }
                else if (m.IndexOf("Discovered application", StringComparison.Ordinal) >= 0 || m.IndexOf("Application discovered", StringComparison.Ordinal) >= 0)
                {
                    r.Detect = 1; r.DetectEntry = i; Ev(r, i);
                }
            }

            // ---------- Intune apps: IntuneManagementExtension and AppWorkload ----------

            void Ime(string m, int i, int o, long t, int src)
            {
                if (m.Length < 20) return;
                if (m.IndexOf("\"Name\":\"", StringComparison.Ordinal) > 0 && m.Length > 60) LogNames.Find(m, learned);
                if (m.Length > 80 && m.IndexOf("DetectionRule", StringComparison.Ordinal) > 0) Detection.FromPolicyLine(m, rules);
                if (m.IndexOf("Win32App", StringComparison.Ordinal) < 0 && m.IndexOf("StatusService", StringComparison.Ordinal) < 0) return;
                if (m.IndexOf("Report delta:", StringComparison.Ordinal) >= 0) { Delta(m, i, o, t, src); return; }
                AppRun r = curRun[src];
                if (m.IndexOf("ownload", StringComparison.Ordinal) >= 0 || m.IndexOf("CTM job", StringComparison.Ordinal) >= 0) DlLine(m, i, o, t, src, r);
                int at;
                string id = null;
                int p = m.IndexOf("Processing app ", StringComparison.Ordinal);
                if (p < 0) p = m.IndexOf(" retry is due", StringComparison.Ordinal);
                // The extension's own words: "ExecManager: processing targeted app (name='Contoso', id='...') with intent=3".
                bool targeted = p < 0 && m.IndexOf("processing targeted app", StringComparison.OrdinalIgnoreCase) >= 0;
                if (targeted) p = m.IndexOf("targeted app", StringComparison.OrdinalIgnoreCase);
                if (p >= 0)
                {
                    id = StoryScan.Guid(m, out at);
                    if (id != null)
                    {
                        if (r != null) Finish(r, src);
                        r = new AppRun();
                        r.Ime = true;
                        r.Key = id;
                        r.Src = src;
                        r.Verb = m.IndexOf("intent=4", StringComparison.Ordinal) >= 0 || m.IndexOf("intent Uninstall", StringComparison.OrdinalIgnoreCase) >= 0 ? "remove" : "install";
                        string parsed = targeted ? Between(m, "name='", "'") : StoryScan.Paren(m, at + 36);
                        if (parsed == null && !targeted) parsed = NameAfter(m);
                        if (parsed != null && !learned.ContainsKey(id)) learned[id] = parsed;
                        r.Name = AppName(id, parsed);
                        r.Start = t; r.StartEntry = i; r.StartRank = o; r.EndRank = o; r.EndEntry = i;
                        r.Where = Label(i);
                        curRun[src] = r;
                        Ev(r, i);
                        return;
                    }
                }
                if (r == null) return;
                r.EndRank = o;
                p = m.IndexOf("Running:", StringComparison.Ordinal);
                if (p >= 0 && r.Cmd.Length == 0) { r.Cmd = m.Substring(p + 8).Trim(); r.CmdEntry = i; Ev(r, i); return; }
                long code;
                if ((m.IndexOf("exit", StringComparison.Ordinal) >= 0 || m.IndexOf("Exit", StringComparison.Ordinal) >= 0) && !r.HasExit && StoryScan.Exit(m, out code))
                {
                    r.HasExit = true; r.Exit = code; r.ExitEntry = i; r.Finish = t; r.EndEntry = i; Ev(r, i);
                    return;
                }
                if (m.IndexOf("Detection", StringComparison.Ordinal) >= 0 || m.IndexOf("detected", StringComparison.Ordinal) >= 0 || m.IndexOf("Detected", StringComparison.Ordinal) >= 0)
                {
                    // "detection state: NotDetected" and "applicationDetectedByCurrentRule: False" are the extension's own words.
                    bool not = m.IndexOf("not detected", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("was not found", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("Detection after install failed", StringComparison.Ordinal) >= 0
                        || m.IndexOf("state: NotDetected", StringComparison.Ordinal) >= 0 || m.IndexOf("DetectedByCurrentRule: False", StringComparison.OrdinalIgnoreCase) >= 0;
                    bool yes = !not && (m.IndexOf("is detected", StringComparison.Ordinal) >= 0 || m.IndexOf("state: Detected", StringComparison.Ordinal) >= 0 || m.IndexOf("DetectedByCurrentRule: True", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (not || yes)
                    {
                        // A detection before the installer ran only says whether there is something to do.
                        if (r.HasExit) { r.Detect = not ? 2 : 1; r.DetectEntry = i; Ev(r, i); }
                        else if (yes) { r.PreDetected = true; r.DetectEntry = i; r.Finish = t; r.EndEntry = i; }
                        if (not)
                        {
                            uint hr;
                            if (StoryScan.Hresult(m, out hr)) r.ReportCode = hr;
                        }
                    }
                    return;
                }
                bool rep = m.IndexOf("Reporting app ", StringComparison.Ordinal) >= 0 || m.IndexOf(" reported as ", StringComparison.Ordinal) >= 0;
                if (rep)
                {
                    id = StoryScan.Guid(m, out at);
                    if (id != null && id != r.Key) return;
                    int w = m.IndexOf(" as Installed", StringComparison.Ordinal);
                    int f = m.IndexOf(" as Failed", StringComparison.Ordinal);
                    if (w < 0 && f < 0) return;
                    r.Reported = f >= 0 && (w < 0 || f < w) ? 2 : 1;
                    uint hr;
                    if (r.Reported == 2 && StoryScan.Hresult(m, out hr)) r.ReportCode = hr;
                    r.EndEntry = i; r.Finish = t; Ev(r, i);
                    if (m.IndexOf("StatusService", StringComparison.Ordinal) < 0)
                    {
                        // The report by the app's own line ends the run.
                        Finish(r, src);
                        curRun[src] = null;
                    }
                }
            }

            // ---------- decide and keep one run ----------

            void Finish(AppRun r, int src)
            {
                r.Outcome = Decide(r);
                if (r.Outcome == Outcome_Unknown) return;
                if (r.Src < 0) r.Src = src;
                if (runs.Count < 3000) runs.Add(r);
                if (r.Outcome == Outcome_Present) return;
                StoryItem it = new StoryItem();
                it.Src = r.Src;
                it.Kind = "app";
                it.Name = r.Name;
                it.Verb = r.Verb;
                it.FromRank = r.StartRank;
                it.ToRank = Math.Max(r.EndRank, r.StartRank);
                it.Start = r.Start;
                it.End = r.Finish;
                it.OutcomeEntry = OutcomeEntry(r);
                it.Command = StoryText.Command(r.Cmd);
                it.Severity = Bad(r.Outcome) ? FactSeverity.Problem : r.Outcome == Outcome_Retry ? FactSeverity.Warning : FactSeverity.Good;
                it.Outcome = OutcomeWords(r);
                items.Add(it);
            }

            static bool Bad(int outcome)
            {
                return outcome == Outcome_Failed || outcome == Outcome_NotDetected || outcome == Outcome_StillThere;
            }

            static int Decide(AppRun r)
            {
                bool remove = r.Verb == "remove";
                bool ok, restart, fail, retry;
                bool exitOk = r.HasExit && (r.Exit == 0 || r.Exit == 1707);
                bool exitRestart = r.HasExit && (r.Exit == 3010 || r.Exit == 1641);
                if (r.Word != null)
                {
                    ok = r.Word == "Success";
                    restart = r.Word == "SoftReboot" || r.Word == "HardReboot";
                    retry = r.Word == "FastRetry";
                    fail = r.Word == "Failure";
                }
                else
                {
                    ok = exitOk && !r.Unmatched;
                    restart = exitRestart && !r.Unmatched;
                    retry = r.HasExit && r.Exit == 1618 && !r.Unmatched;
                    fail = r.HasExit && !ok && !restart && !retry || r.Unmatched;
                }
                if (r.Ime)
                {
                    if (r.Reported == 2)
                    {
                        bool nd = r.Detect == 2 || r.ReportCode == 0x87D1041C || r.ReportCode == 0x87D00324;
                        if (nd && (!r.HasExit || ok || restart)) return remove ? Outcome_Failed : Outcome_NotDetected;
                        return Outcome_Failed;
                    }
                    if (r.Reported == 1) return restart ? Outcome_Restart : remove ? Outcome_Removed : Outcome_Installed;
                    if (!r.HasExit) return r.PreDetected && !remove ? Outcome_Present : Outcome_Unknown;
                    if (retry) return Outcome_Retry;
                    if (fail) return Outcome_Failed;
                    // After 3010 or 1641 the app is often only found after the restart: that is not a failure yet.
                    if (restart) return Outcome_Restart;
                    if (remove) return r.Detect == 1 ? Outcome_StillThere : r.Detect == 2 ? Outcome_Removed : Outcome_Unknown;
                    if (r.Detect == 2) return Outcome_NotDetected;
                    if (r.Detect == 1) return Outcome_Installed;
                    return Outcome_Unknown;
                }
                if (!r.HasExit) return Outcome_Unknown;
                if (retry) return Outcome_Retry;
                if (fail) return Outcome_Failed;
                if (ok || restart)
                {
                    if (restart) return Outcome_Restart;
                    if (remove) return r.Detect == 1 ? Outcome_StillThere : Outcome_Removed;
                    if (r.Detect == 2) return Outcome_NotDetected;
                    return Outcome_Installed;
                }
                return Outcome_Unknown;
            }

            static int OutcomeEntry(AppRun r)
            {
                if ((r.Outcome == Outcome_NotDetected || r.Outcome == Outcome_StillThere) && r.DetectEntry >= 0) return r.DetectEntry;
                if ((r.Outcome == Outcome_Failed || r.Outcome == Outcome_Retry) && r.ExitEntry >= 0) return r.ExitEntry;
                if (r.EndEntry >= 0) return r.EndEntry;
                return r.ExitEntry >= 0 ? r.ExitEntry : r.StartEntry;
            }

            // What happened, as words that follow "it": "failed with exit code 1603 (...)".
            string OutcomeWords(AppRun r)
            {
                switch (r.Outcome)
                {
                    case Outcome_Installed: return "installed";
                    case Outcome_Removed: return "was removed";
                    case Outcome_Restart: return "finished" + (r.HasExit ? " with " + StoryText.ExitText(r.Exit) : "") + ", and a restart is needed";
                    case Outcome_Retry: return "could not start" + (r.HasExit ? ": " + StoryText.ExitText(r.Exit) : " because another installation was in progress");
                    case Outcome_NotDetected: return "ended" + (r.HasExit ? " with " + StoryText.ExitText(r.Exit) : "") + ", but the app was not detected afterwards";
                    case Outcome_StillThere: return "ended" + (r.HasExit ? " with " + StoryText.ExitText(r.Exit) : "") + ", but the app was still detected afterwards";
                    case Outcome_Failed: return "failed" + FailDetail(r);
                }
                return "";
            }

            // " with exit code 1603 (...)", or the code Intune reported when the installer itself said success.
            static string FailDetail(AppRun r)
            {
                bool exitGood = r.HasExit && (r.Exit == 0 || r.Exit == 1707 || r.Exit == 3010 || r.Exit == 1641);
                if (r.HasExit && !exitGood) return " with " + StoryText.ExitText(r.Exit);
                string rep = r.ReportCode != 0 ? " with " + StoryText.HresultText(r.ReportCode) : "";
                if (exitGood) return rep + ", although the installer ended with " + StoryText.ExitText(r.Exit);
                return rep;
            }

            // ---------- scripts, remediations and policies ----------

            void Script(string m, int i, int o, long t, int src)
            {
                if (m.Length < 24) return;
                int p = m.IndexOf("Script ", StringComparison.Ordinal);
                if (p >= 0 && m.IndexOf(" finished with exit code ", StringComparison.Ordinal) > p)
                {
                    int q = m.IndexOf(" finished with exit code ", StringComparison.Ordinal);
                    string name = m.Substring(p + 7, q - p - 7).Trim();
                    long code;
                    if (name.Length > 0 && name.Length < 90 && StoryScan.Number(m, q + 25, out code))
                    {
                        ScriptRun s = new ScriptRun();
                        s.Name = name; s.Code = code; s.Time = t; s.Entry = i; s.Rank = o; s.Ok = code == 0; s.Where = Label(i); s.Src = src;
                        // A detection script of a remediation ends with 1 when it found what it looks for: that is its answer, not a failure.
                        if (code == 1 && Name(st.Sources[src].Name, "HealthScripts")) return;
                        if (scripts.Count < 2000) scripts.Add(s);
                        AddScriptItem(s, o);
                    }
                    return;
                }
                p = m.IndexOf("policy result = ", StringComparison.Ordinal);
                if (p >= 0)
                {
                    bool failed = m.IndexOf("policy result = Failed", StringComparison.Ordinal) >= 0;
                    bool ok = m.IndexOf("policy result = Success", StringComparison.Ordinal) >= 0;
                    if (!failed && !ok) return;
                    int at;
                    string id = StoryScan.Guid(m.Substring(Math.Max(0, m.IndexOf("olicy id = ", StringComparison.Ordinal))), out at);
                    ScriptRun s = new ScriptRun();
                    string pn = id != null ? AppName(id, null) : null;
                    s.Name = pn == null ? "a script policy" : pn.StartsWith("app ", StringComparison.Ordinal) ? "policy " + pn.Substring(4) : pn;
                    s.Time = t; s.Entry = i; s.Rank = o; s.Ok = ok; s.Where = Label(i); s.Id = id ?? "";
                    long code;
                    int e = m.IndexOf("(exit code ", StringComparison.Ordinal);
                    if (e >= 0 && StoryScan.Number(m, e + 11, out code)) s.Code = code; else s.Code = ok ? 0 : -999;
                    if (policies.Count < 2000) policies.Add(s);
                    return;
                }
                if (m.IndexOf("emediation script finished with exit code ", StringComparison.Ordinal) >= 0)
                {
                    long code;
                    int q = m.IndexOf("exit code ", StringComparison.Ordinal);
                    if (StoryScan.Number(m, q + 10, out code) && code != 0)
                    {
                        ScriptRun s = new ScriptRun();
                        s.Name = "A remediation script"; s.Code = code; s.Time = t; s.Entry = i; s.Rank = o; s.Ok = false; s.Where = Label(i);
                        if (scripts.Count < 2000) scripts.Add(s);
                    }
                    return;
                }
                if (m.IndexOf("Detection script ran again: compliant", StringComparison.Ordinal) >= 0 || m.IndexOf("reported: remediated", StringComparison.Ordinal) >= 0)
                {
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Good; f.Time = t; f.Entry = i; f.Kind = "good"; f.Weight = 1;
                    f.Text = "A remediation fixed what its detection script found";
                    f.Short = "";
                    extra.Add(f);
                }
            }

            void AddScriptItem(ScriptRun s, int rank)
            {
                StoryItem it = new StoryItem();
                it.Kind = "script"; it.Name = s.Name; it.FromRank = Math.Max(0, rank - 3); it.ToRank = rank; it.Src = s.Src;
                it.Start = s.Time; it.End = s.Time; it.OutcomeEntry = s.Entry;
                it.Severity = s.Ok ? FactSeverity.Good : FactSeverity.Problem;
                it.Outcome = s.Ok ? "finished with exit code 0" : "finished with exit code " + StoryText.CodeLabel(s.Code);
                items.Add(it);
            }

            // ---------- task sequence ----------

            void Smsts(string m, int i, int o, long t, int src)
            {
                int series = seriesOf[src];
                TsState s = ts[series];
                int pointer;
                bool starts = StepStarts(m, out pointer);
                if (s == null || starts && NewRun(s, pointer, t)) { s = new TsState(); s.Series = series; ts[series] = s; tsRuns.Add(s); }
                s.Src = src;
                if (starts)
                {
                    s.Activity = t;
                    foreach (TsFail x in s.Fails) x.WentOn = true;
                }
                if (!s.Seen) { s.Seen = true; s.Rank0 = o; s.First = t; }
                s.Rank1 = o;
                if (t != Store.NoTime) s.Last = t;
                s.RingE[s.RingN % 10] = i; s.RingR[s.RingN % 10] = o; s.RingN++;
                if (m.Length < 24) return;
                if (TsInstruction(s, m, i, o, t)) return;
                int a = m.IndexOf("the action", StringComparison.Ordinal);
                if (a >= 0)
                {
                    if (m.IndexOf("Failed to run the action", StringComparison.Ordinal) >= 0)
                    {
                        TsFail f = new TsFail();
                        f.Step = ActionName(m, a + 10);
                        f.Entry = i; f.Time = t; f.Src = src;
                        s.Activity = t;
                        int e = m.IndexOf("Error: ", StringComparison.Ordinal);
                        if (e >= 0)
                        {
                            uint v = 0; int n = 0;
                            while (n < 8 && e + 7 + n < m.Length && StoryScan.Hex(m[e + 7 + n]) >= 0) { v = v * 16 + (uint)StoryScan.Hex(m[e + 7 + n]); n++; }
                            if (n > 0) { f.Code = v; f.HasCode = true; }
                        }
                        f.Continued = m.IndexOf("ontinu", StringComparison.Ordinal) >= 0 && m.IndexOf("on error", StringComparison.Ordinal) >= 0;
                        TsFailExtra(s, f, o);
                        if (s.Fails.Count < 50) s.Fails.Add(f);
                        AddStepItem(s, src, f.Step, o, false, i, t, f.HasCode ? "failed with " + StoryText.HresultText(f.Code) : "failed");
                        s.Step = null;
                        return;
                    }
                    if (m.IndexOf("Successfully completed the action", StringComparison.Ordinal) >= 0)
                    {
                        string name = ActionName(m, a + 10);
                        s.LastOk = name; s.LastOkTime = t; s.LastOkEntry = i; s.Steps++; s.Activity = t;
                        foreach (TsFail x in s.Fails) if (x.Step != name) x.WentOn = true;
                        AddStepItem(s, src, name, o, true, i, t, "finished successfully");
                        s.Step = null;
                        return;
                    }
                    if (m.IndexOf("tart executing the action", StringComparison.Ordinal) >= 0 || m.IndexOf("Executing the action", StringComparison.Ordinal) >= 0)
                    {
                        s.Step = ActionName(m, a + 10);
                        s.StepRank = o; s.StepEntry = i; s.StepStart = t; s.StepCmd = "";
                        return;
                    }
                }
                if (m.IndexOf("ontinue on error is set", StringComparison.Ordinal) >= 0)
                {
                    if (s.Fails.Count > 0) s.Fails[s.Fails.Count - 1].Continued = true;
                    return;
                }
                int c = m.IndexOf("ask sequence completed", StringComparison.Ordinal);
                // Only a line that starts with it: "... after the task sequence completed" says nothing about now.
                if (c >= 0 && c <= 5)
                {
                    long code;
                    s.Ended = 1;
                    if (StoryScan.Number(m, c + 22, out code) && code != 0) { s.Ended = 2; s.EndCode = code; }
                    s.EndEntry = i; s.EndTime = t; s.EndRank = o;
                    return;
                }
                if (m.IndexOf("execution has been aborted", StringComparison.Ordinal) >= 0 || m.IndexOf("Task Sequence Engine failed", StringComparison.Ordinal) >= 0 || m.IndexOf("Execution of task sequence failed", StringComparison.Ordinal) >= 0)
                {
                    s.Ended = 2; s.EndEntry = i; s.EndTime = t; s.EndRank = o;
                    int last = m.IndexOf("Failed to run the last action", StringComparison.Ordinal);
                    if (last >= 0)
                    {
                        TsFail f = new TsFail();
                        f.Step = ActionName(m, last + 29); f.Entry = i; f.Time = t; f.Src = src;
                        uint hr;
                        if (StoryScan.Hresult(m, out hr)) { f.Code = hr; f.HasCode = true; }
                        if (!s.Fails.Exists(delegate (TsFail x) { return x.Step == f.Step; })) { TsFailExtra(s, f, o); s.Fails.Add(f); }
                    }
                    return;
                }
                c = m.IndexOf("ask sequence execution failed", StringComparison.Ordinal);
                if (c >= 0)
                {
                    uint hr;
                    s.Ended = 2;
                    s.EndCode = StoryScan.Hresult(m, out hr) ? hr : BareCode(m, c);
                    s.EndEntry = i; s.EndTime = t; s.EndRank = o;
                }
            }

            // "Start executing the action ..." or "Start executing an instruction. ... Instruction pointer: 0"; -1 without a pointer.
            static bool StepStarts(string m, out int pointer)
            {
                pointer = -1;
                if (m.Length < 24 || m.IndexOf("xecuting ", StringComparison.Ordinal) < 0) return false;
                if (m.IndexOf("tart executing an instruction", StringComparison.Ordinal) >= 0)
                {
                    int p = m.IndexOf("Instruction pointer: ", StringComparison.Ordinal);
                    long v;
                    if (p >= 0 && StoryScan.Number(m, p + 21, out v)) pointer = (int)v;
                    return true;
                }
                return m.IndexOf("tart executing the action", StringComparison.Ordinal) >= 0 || m.IndexOf("Executing the action", StringComparison.Ordinal) >= 0;
            }

            // A step that starts after a run has ended, at instruction 0 again, or two days after the last step is a new run.
            static bool NewRun(TsState s, int pointer, long t)
            {
                if (s.Steps == 0 && s.Fails.Count == 0 && s.Ended == 0 && s.Step == null) return false;
                if (s.Ended != 0 || pointer == 0) return true;
                return t != Store.NoTime && s.Activity != Store.NoTime && t - s.Activity > 2 * TimeSpan.TicksPerDay;
            }

            // smsts.log and the files it was rotated to (smsts-20261201-145233.log) in one folder are one series.
            static int[] Series(Store st)
            {
                int[] of = new int[Math.Max(1, st.Sources.Count)];
                Dictionary<string, int> first = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int s = 0; s < st.Sources.Count; s++)
                {
                    of[s] = s;
                    string name = st.Sources[s].Name ?? "", path = st.Sources[s].Path ?? "";
                    if (!IsSmstsName(name)) continue;
                    int cut = path.LastIndexOfAny(new char[] { '\\', '/' });
                    string dir = cut > 0 ? path.Substring(0, cut) : "";
                    int f;
                    if (first.TryGetValue(dir, out f)) of[s] = f;
                    else first[dir] = s;
                }
                return of;
            }

            static bool IsSmstsName(string n)
            {
                if (string.Equals(n, "smsts.log", StringComparison.OrdinalIgnoreCase)) return true;
                if (n.Length != 25 || !n.StartsWith("smsts-", StringComparison.OrdinalIgnoreCase) || !n.EndsWith(".log", StringComparison.OrdinalIgnoreCase)) return false;
                for (int i = 6; i < 21; i++) if (i == 14 ? n[i] != '-' : !char.IsDigit(n[i])) return false;
                return true;
            }

            // "error code 80070002": eight hex digits without 0x, after the words "error code". Zero when there are none.
            static uint BareCode(string m, int from)
            {
                int k = m.IndexOf("rror code", from, StringComparison.Ordinal);
                if (k < 0) return 0;
                int i = k + 9;
                while (i < m.Length && (m[i] == ' ' || m[i] == ':')) i++;
                uint v = 0;
                int n = 0;
                while (i + n < m.Length && n < 8 && StoryScan.Hex(m[i + n]) >= 0) { v = v * 16 + (uint)StoryScan.Hex(m[i + n]); n++; }
                bool end = i + n >= m.Length || StoryScan.Hex(m[i + n]) < 0;
                return n == 8 && end ? v : 0;
            }

            void AddStepItem(TsState s, int src, string name, int rank, bool ok, int entry, long t, string outcome)
            {
                if (items.Count > 4000) return;
                StoryItem it = new StoryItem();
                it.Kind = "step"; it.Src = src; it.Name = name; it.FromRank = s.Step != null ? s.StepRank : rank;
                it.ToRank = rank; it.Start = s.StepStart; it.End = t; it.OutcomeEntry = entry;
                it.Severity = ok ? FactSeverity.Good : FactSeverity.Problem;
                it.Outcome = outcome;
                items.Add(it);
            }

            // The name of an action after "the action": in quotes, in parentheses, or after a colon up to the first full stop.
            static string ActionName(string m, int from)
            {
                int i = from;
                while (i < m.Length && (m[i] == ' ' || m[i] == ':')) i++;
                if (i >= m.Length) return "a step";
                char open = m[i];
                if (open == '"' || open == '(')
                {
                    int e = m.IndexOf(open == '"' ? '"' : ')', i + 1);
                    if (e > i + 1) return m.Substring(i + 1, e - i - 1);
                }
                int end = m.Length;
                int dot = m.IndexOf(". ", i, StringComparison.Ordinal);
                int par = m.IndexOf(" (", i, StringComparison.Ordinal);
                if (dot >= 0) end = dot;
                if (par >= 0 && par < end) end = par;
                string s = m.Substring(i, end - i).Trim().TrimEnd('.');
                return s.Length == 0 ? "a step" : s;
            }

            // ---------- Windows updates (the lines are read in StoryEngine.Servicing.cs) ----------

            KbState Kb(int src, string kb)
            {
                if (kbs[src] == null) kbs[src] = new Dictionary<string, KbState>(StringComparer.Ordinal);
                KbState k;
                if (!kbs[src].TryGetValue(kb, out k)) { k = new KbState(); k.Kb = kb; k.Src = src; kbs[src][kb] = k; }
                return k;
            }

            // ---------- client health ----------

            void Health(string m, int i, int o, long t, int src, byte sv)
            {
                if (m.Length < 24) return;
                if (sv >= 2 && (m.IndexOf("anagement point", StringComparison.Ordinal) >= 0 || m.IndexOf(" MP ", StringComparison.Ordinal) >= 0 || m.IndexOf("ccm_system", StringComparison.Ordinal) >= 0 || m.IndexOf("ccm_incoming", StringComparison.Ordinal) >= 0))
                {
                    mpFails++;
                    if (mpFirstEntry < 0) { mpFirstEntry = i; mpFirst = t; }
                    mpLast = t;
                    uint hr;
                    if (mpCode == 0 && StoryScan.Hresult(m, out hr)) mpCode = hr;
                    return;
                }
                int c = compOf[i];
                if (c >= 0 && string.Equals(st.CompNames[c], "CcmExec", StringComparison.OrdinalIgnoreCase) && m.IndexOf("ervice", StringComparison.Ordinal) >= 0 &&
                    (m.IndexOf("started", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("is starting", StringComparison.OrdinalIgnoreCase) >= 0))
                {
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Info; f.Time = t; f.Entry = i; f.Kind = "restart"; f.Weight = 2;
                    f.Text = "The ConfigMgr client service (CcmExec) logged that it started";
                    if (extra.Count < 40) extra.Add(f);
                }
            }

            // ---------- Windows events ----------

            void Event(string m, int i, int o, long t, byte sv)
            {
                if (m.Length < 30) return;
                // An event that the diagnosis reads by provider and ID is told from EventProblems, not from its words.
                string pv;
                int ev;
                if (EvtKey(i, m, out pv, out ev) && ((pv == EventFacts.Power && ev == 41) || (pv == EventFacts.Mdm && (ev == 404 || ev == 454)))) return;
                string text = null;
                FactSeverity s = FactSeverity.Info;
                if (m.IndexOf("The operating system started at system time", StringComparison.Ordinal) >= 0 || m.IndexOf("The Event log service was started", StringComparison.Ordinal) >= 0)
                {
                    text = "The device started (Windows event log)";
                    lastBoot = t;
                }
                else if (m.IndexOf("The system has rebooted without cleanly shutting down", StringComparison.Ordinal) >= 0)
                {
                    text = "The device restarted without a clean shutdown (Windows event log)";
                    s = FactSeverity.Warning;
                    lastBoot = t;
                }
                else if (m.IndexOf("MDM ConfigurationManager: Command failure status", StringComparison.Ordinal) >= 0)
                {
                    mdmFails++;
                    if (mdmFirstEntry < 0)
                    {
                        mdmFirstEntry = i; mdmFirst = t;
                        mdmCsp = Between(m, "CSP URI: (", ")") ?? Between(m, "CSP Name: (", ")") ?? Between(m, "Provider Name: (", ")");
                        mdmResult = Between(m, "Result: (", ")");
                    }
                    return;
                }
                if (text == null) return;
                StoryFact f = new StoryFact();
                f.Severity = s; f.Time = t; f.Entry = i; f.Kind = "restart"; f.Weight = s == FactSeverity.Warning ? 3 : 2;
                f.Text = text;
                if (extra.Count < 40) extra.Add(f);
            }

            static string Between(string m, string a, string b)
            {
                int p = m.IndexOf(a, StringComparison.Ordinal);
                if (p < 0) return null;
                int q = m.IndexOf(b, p + a.Length, StringComparison.Ordinal);
                if (q < 0) return null;
                string s = m.Substring(p + a.Length, q - p - a.Length).Trim();
                return s.Length == 0 || s.Length > 100 ? null : s;
            }

            // ---------- Office setup ----------

            void C2r(string m, int i, int o, long t, int src)
            {
                int p = m.IndexOf("Error Code", StringComparison.OrdinalIgnoreCase);
                if (p < 0) return;
                int j = p + 10;
                while (j < m.Length && (m[j] == ' ' || m[j] == ':' || m[j] == '=')) j++;
                int d = j;
                while (d < m.Length && m[d] >= '0' && m[d] <= '9') d++;
                if (d - j != 5 || d >= m.Length || m[d] != '-') return;
                int e = d + 1;
                while (e < m.Length && m[e] >= '0' && m[e] <= '9') e++;
                if (e == d + 1) return;
                string office = m.Substring(j, e - j);
                uint hr;
                string detail = StoryScan.Hresult(m, out hr) ? StoryText.HresultText(hr) : "not in LogVice's tables, search it with Lookup";
                if (hr != 0) usedCodes.Add(hr);
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Problem; f.Time = t; f.Entry = i; f.Kind = "c2r"; f.Weight = 9;
                f.Text = "Microsoft 365 Apps setup failed with error code " + office + (detail.StartsWith("0x", StringComparison.Ordinal) ? ", " + detail : " (" + detail + ")");
                f.Short = "Microsoft 365 Apps setup (" + office + ")";
                FindingRule rule = FindingRules.Find("office-install-failed");
                f.Why = rule != null ? rule.Next[1] : "";
                if (extra.Count < 40) extra.Add(f);
                StoryItem it = new StoryItem();
                it.Kind = "msi"; it.Src = src; it.Name = "Microsoft 365 Apps setup"; it.FromRank = Math.Max(0, o - 20); it.ToRank = o; it.OutcomeEntry = i;
                it.Severity = FactSeverity.Problem; it.Outcome = "failed with error code " + office;
                items.Add(it);
            }

            // ---------- Windows Installer logs ----------

            void Msi(string m, int i, int o, long t, int src)
            {
                MsiState s = msi[src];
                if (s == null) { s = new MsiState(); msi[src] = s; }
                if (m.IndexOf("Verbose logging started", StringComparison.Ordinal) >= 0 || m.IndexOf("******* Product:", StringComparison.Ordinal) >= 0) msiLog.Add(src);
                int p = m.IndexOf("Product: ", StringComparison.Ordinal);
                if (p >= 0)
                {
                    int q = m.IndexOf(" -- ", p, StringComparison.Ordinal);
                    if (q > p)
                    {
                        string name = m.Substring(p + 9, q - p - 9).Trim();
                        string rest = m.Substring(q + 4);
                        bool ok = rest.IndexOf("completed successfully", StringComparison.OrdinalIgnoreCase) >= 0;
                        bool bad = rest.IndexOf("failed", StringComparison.OrdinalIgnoreCase) >= 0;
                        if (name.Length > 0 && name.Length < 100 && (ok || bad))
                        {
                            if (!s.Seen) { s.Rank0 = Math.Max(0, o - 400); s.Seen = true; }
                            s.Product = name; s.Outcome = ok ? 1 : 2; s.OutcomeEntry = i; s.Time = t; s.Rank1 = o;
                            s.Removal = rest.StartsWith("Removal", StringComparison.OrdinalIgnoreCase);
                            if (bad) s.HadFail = true;
                        }
                    }
                    return;
                }
                int r = m.IndexOf("MainEngineThread is returning ", StringComparison.Ordinal);
                if (r >= 0)
                {
                    long code;
                    if (StoryScan.Number(m, r + 30, out code)) { s.Code = code; s.ExitEntry = i; if (s.Time == Store.NoTime) s.Time = t; s.Rank1 = Math.Max(s.Rank1, o); if (!MsiGood(code)) s.HadFail = true; }
                    return;
                }
                int v = m.IndexOf("Return value 3", StringComparison.Ordinal);
                if (v >= 0) s.HadFail = true;
                if (v > 0 && m.IndexOf("Action ended", StringComparison.Ordinal) >= 0 && s.Action == null)
                {
                    int a = m.IndexOf(": ", m.IndexOf("Action ended", StringComparison.Ordinal), StringComparison.Ordinal);
                    if (a > 0 && v > a + 2)
                    {
                        string act = m.Substring(a + 2, v - a - 2).Trim().TrimEnd('.');
                        if (act.Length > 0 && act.Length < 60) { s.Action = act; s.ActionEntry = i; }
                    }
                }
            }

            // ---------- put it together ----------

            Story Assemble(int scanned)
            {
                Story story = new Story();
                story.Scanned = scanned;
                story.Logs = nsrc;
                story.Entries = count;
                story.From = first;
                story.To = last;
                story.MultiDay = multi;
                story.Years = years;
                List<StoryFact> facts = new List<StoryFact>();
                int appsTotal, appsBad;
                string appsHeadline;
                Apps(facts, out appsTotal, out appsBad, out appsHeadline);
                string tsHeadline = Tasks(facts);
                Updates(facts);
                ServicingFacts(facts);
                Scripts(facts);
                Msis(facts);
                Policies(facts);
                ScanFacts(facts);
                RecoveredFacts(facts);
                HealthFacts(facts);
                foreach (StoryFact f in extra) facts.Add(f);
                Clusters(facts);
                Findings(facts);
                bool problem = false;
                foreach (StoryFact f in facts) if (f.Severity == FactSeverity.Problem) problem = true;
                FirstError(facts, problem);
                GapFacts(facts);

                facts.Sort(delegate (StoryFact a, StoryFact b)
                {
                    int c = b.Severity.CompareTo(a.Severity);
                    if (c != 0) return c;
                    c = b.Weight.CompareTo(a.Weight);
                    if (c != 0) return c;
                    long ta = a.Time == Store.NoTime ? long.MinValue : a.Time, tb = b.Time == Store.NoTime ? long.MinValue : b.Time;
                    c = tb.CompareTo(ta);
                    return c != 0 ? c : string.CompareOrdinal(a.Text, b.Text);
                });
                foreach (StoryFact f in facts) { if (story.Facts.Count < MaxFacts) story.Facts.Add(f); else story.More++; }
                story.Items.AddRange(items);

                bool anyProblem = false, anyWarning = false;
                foreach (StoryFact f in facts)
                {
                    if (f.Severity == FactSeverity.Problem) anyProblem = true;
                    else if (f.Severity == FactSeverity.Warning) anyWarning = true;
                }
                string range = StoryText.Range(first, last, multi, years);
                string logs = StoryText.Plural(nsrc, "log", "logs");
                if (count == 0 || nsrc == 0)
                {
                    story.Verdict = StoryVerdict.Unknown;
                    story.Headline = "There is nothing to read yet.";
                }
                else if (anyProblem) story.Verdict = StoryVerdict.Problems;
                else if (anyWarning) story.Verdict = StoryVerdict.Warnings;
                else if (!anyKnown && facts.Count == 0)
                {
                    story.Verdict = StoryVerdict.Unknown;
                    story.Headline = "LogVice has no rules for " + (nsrc == 1 ? "this kind of log" : "these kinds of logs") + ", so it cannot say what happened.";
                }
                else story.Verdict = StoryVerdict.Healthy;

                if (story.Verdict == StoryVerdict.Healthy)
                    story.Headline = "No problems found in " + logs + (range.Length > 0 ? " (" + range + ")" : "") + ".";
                else if (story.Verdict != StoryVerdict.Unknown)
                    story.Headline = Headline(facts, tsHeadline, appsTotal, appsBad, appsHeadline, story.Verdict, logs, range);
                BuildProblems(story, facts);
                // The problems that come from Windows events are not facts: they count for the verdict too.
                if (count > 0 && nsrc > 0 && story.Verdict != StoryVerdict.Unknown)
                {
                    int pw = 0;
                    bool pp = false;
                    Problem firstWarn = null;
                    foreach (Problem q in story.Problems)
                    {
                        if (q.Severity == FactSeverity.Problem) pp = true;
                        else if (q.Severity == FactSeverity.Warning) { pw += Math.Max(1, q.Members); if (firstWarn == null) firstWarn = q; }
                    }
                    if (pp) story.Verdict = StoryVerdict.Problems;
                    else if (story.Verdict == StoryVerdict.Healthy && firstWarn != null)
                    {
                        story.Verdict = StoryVerdict.Warnings;
                        string w = (firstWarn.Sentence.Length > 0 ? firstWarn.Sentence : firstWarn.Title).TrimEnd('.');
                        story.Headline = firstWarn.Members > 1 && pw == firstWarn.Members && firstWarn.Fact != null
                            && firstWarn.Fact.Log.Length > 0
                            ? "No failures, but " + StoryText.Plural(pw, "warning", "warnings") + " in " + firstWarn.Fact.Log + "."
                            : "No failures, but " + StoryText.Plural(pw, "warning", "warnings") + ": " + w + (pw > Math.Max(1, firstWarn.Members) ? " and more" : "") + ".";
                    }
                }
                if (story.Verdict == StoryVerdict.Problems && story.Top != null)
                {
                    int others = 0;
                    for (int k = 1; k < story.Problems.Count; k++) if (story.Problems[k].Severity == FactSeverity.Problem) others += story.Problems[k].Kind == "update" ? Math.Max(1, story.Problems[k].Members) : 1;
                    story.Headline = (story.Top.Kind == "cluster" ? ClusterHeadline(story.Top) : story.Top.Sentence) + (others > 0 ? " " + StoryText.Plural(others, "other problem", "other problems") + "." : "");
                    // Repeated codes are warnings, and they are counted as such: by their number, and the log they are in.
                    int rw = 0;
                    Problem group = null;
                    bool repeated = false;
                    foreach (Problem q in story.Problems)
                    {
                        if (q.Severity != FactSeverity.Warning) continue;
                        rw += Math.Max(1, q.Members);
                        if (q.Kind == "cluster") repeated = true;
                        if (q.Members > 1 && q.Fact != null && q.Fact.Log.Length > 0) group = q;
                    }
                    if (repeated && rw > 0)
                        story.Headline += " Also " + StoryText.Plural(rw, "warning", "warnings") + (group != null && group.Fact != null && rw == group.Members ? " in " + group.Fact.Log : "") + ".";
                }
                return story;
            }

            // A repeated code in a headline: the code, how often and what the tables say, without the days.
            static string ClusterHeadline(Problem p)
            {
                string meaning = p.HasCode ? StoryText.CodeMeaning(StoryText.Convert(p.Code)) : null;
                return p.Title + (meaning != null ? " (" + meaning + ")" : "") + ".";
            }

            string Headline(List<StoryFact> facts, string tsHeadline, int appsTotal, int appsBad, string appsHeadline, StoryVerdict v, string logs, string range)
            {
                int problems = 0, warnings = 0;
                foreach (StoryFact f in facts)
                {
                    if (f.Severity == FactSeverity.Problem) problems++;
                    else if (f.Severity == FactSeverity.Warning) warnings += Math.Max(1, f.Members);
                }
                string head = null;
                int used = 0;
                if (tsHeadline != null) { head = tsHeadline; used = 1; }
                else if (appsBad > 0) { head = appsHeadline; used = appsBad; }
                if (head != null)
                {
                    if (tsHeadline != null && appsBad > 0) head += " " + StoryText.Plural(appsBad, "app also failed", "apps also failed") + ".";
                    else
                    {
                        int rest = problems - used;
                        if (rest > 0) head += " " + StoryText.Plural(rest, "other problem", "other problems") + ".";
                    }
                    return head;
                }
                foreach (StoryFact f in facts)
                {
                    if (f.Severity != (v == StoryVerdict.Problems ? FactSeverity.Problem : FactSeverity.Warning)) continue;
                    string s = f.Short.Length > 0 ? f.Short : StoryText.Trim(f.Text, 90);
                    int rest = (v == StoryVerdict.Problems ? problems : warnings) - 1;
                    if (v == StoryVerdict.Problems) return s.TrimEnd('.') + (rest > 0 ? ", and " + StoryText.Plural(rest, "other problem", "other problems") : "") + ".";
                    // One log with several repeated codes: say how many, and where.
                    if (f.Members > 1 && warnings == f.Members) return "No failures, but " + StoryText.Plural(warnings, "warning", "warnings") + " in " + f.Log + ".";
                    return "No failures, but " + StoryText.Plural(warnings, "warning", "warnings") + ": " + s.TrimEnd('.') + (warnings > Math.Max(1, f.Members) ? " and more" : "") + ".";
                }
                return "Something needs a look.";
            }

            // ---------- the facts of each extractor ----------

            void Apps(List<StoryFact> facts, out int total, out int bad, out string headline)
            {
                total = 0; bad = 0; headline = null;
                // One entry per app and verb, in the order of first appearance.
                List<string> keys = new List<string>();
                Dictionary<string, List<AppRun>> groups = new Dictionary<string, List<AppRun>>(StringComparer.Ordinal);
                Dictionary<string, AppRun> present = new Dictionary<string, AppRun>(StringComparer.Ordinal);
                foreach (AppRun r in runs)
                {
                    string k = r.Verb + "|" + r.Key;
                    if (r.Outcome == Outcome_Present)
                    {
                        // Only the last time it was found counts, and only when it comes after a run of the installer.
                        present[k] = r;
                        continue;
                    }
                    List<AppRun> l;
                    if (!groups.TryGetValue(k, out l)) { l = new List<AppRun>(); groups[k] = l; keys.Add(k); }
                    l.Add(r);
                }
                MergeSameName(keys, groups);
                List<string> installed = new List<string>();
                int installedFirst = -1;
                List<string> badNames = new List<string>();
                foreach (string k in keys)
                {
                    List<AppRun> l = groups[k];
                    AppRun fin = l[l.Count - 1];
                    total++;
                    AppRun found;
                    if (Bad(fin.Outcome) && present.TryGetValue(k, out found) && found.StartRank > fin.EndRank)
                    {
                        // A later check found the app without installing it again: the failure is not where it stands now.
                        AppFoundLaterFact(facts, l, fin, found);
                        TagLast(facts, new AppTag(l, fin, "found"));
                        continue;
                    }
                    bool isBad = Bad(fin.Outcome);
                    AppRun firstBad = null;
                    foreach (AppRun r in l) if (Bad(r.Outcome) || r.Outcome == Outcome_Retry) { firstBad = r; break; }
                    if (isBad)
                    {
                        bad++;
                        AppFailedFact(facts, l, fin);
                        TagLast(facts, new AppTag(l, fin, "failed"));
                        string code = fin.Outcome == Outcome_NotDetected ? "not detected" : fin.Outcome == Outcome_StillThere ? "still detected" : fin.HasExit && !GoodExit(fin.Exit) ? StoryText.CodeLabel(fin.Exit) : fin.ReportCode != 0 ? "0x" + fin.ReportCode.ToString("X8", CultureInfo.InvariantCulture) : "failed";
                        badNames.Add(fin.Name + " (" + code + ")");
                    }
                    else if (fin.Outcome == Outcome_Retry) { AppRetryFact(facts, l, fin); TagLast(facts, new AppTag(l, fin, "retry")); }
                    else if (firstBad != null) { AppRecoveredFact(facts, l, firstBad, fin); TagLast(facts, new AppTag(l, fin, "recovered")); }
                    else if (fin.Outcome == Outcome_Restart) { AppRestartFact(facts, fin); TagLast(facts, new AppTag(l, fin, "restart")); }
                    else
                    {
                        installed.Add(fin.Name + (fin.Outcome == Outcome_Removed ? " (removed)" : ""));
                        if (installedFirst < 0) installedFirst = fin.EndEntry >= 0 ? fin.EndEntry : fin.StartEntry;
                    }
                }
                if (installed.Count > 0)
                {
                    StoryFact g = new StoryFact();
                    g.Severity = FactSeverity.Good; g.Kind = "good"; g.Weight = 3; g.Entry = installedFirst;
                    g.Text = installed.Count == 1 ? (installed[0].EndsWith(" (removed)", StringComparison.Ordinal) ? installed[0].Substring(0, installed[0].Length - 10) + " was removed." : installed[0] + " installed.") : StoryText.Plural(installed.Count, "app", "apps") + " installed or removed as asked: " + NameList(installed, 4) + ".";
                    if (installed.Count > 1 && !installed.Exists(delegate (string x) { return x.EndsWith(" (removed)", StringComparison.Ordinal); }))
                        g.Text = StoryText.Plural(installed.Count, "app", "apps") + " installed: " + NameList(installed, 4) + ".";
                    g.Time = Store.NoTime;
                    facts.Add(g);
                    bool anyRemoved = installed.Exists(delegate (string x) { return x.EndsWith(" (removed)", StringComparison.Ordinal); });
                    TagLast(facts, new GoodTag(StoryText.Plural(installed.Count, "app", "apps") + (anyRemoved ? " installed or removed" : " installed")));
                }
                if (bad > 0)
                {
                    headline = bad + " of " + total + (total == 1 ? " app" : " apps") + " failed: " + NameList(badNames, 2) + ".";
                }
            }

            static bool GoodExit(long code)
            {
                return code == 0 || code == 1707 || code == 3010 || code == 1641;
            }

            void AppFoundLaterFact(List<StoryFact> facts, List<AppRun> l, AppRun bad, AppRun found)
            {
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Warning; f.Kind = "app"; f.Weight = 7;
                f.Time = found.Finish != Store.NoTime ? found.Finish : found.Start;
                f.Entry = OutcomeEntry(bad);
                f.Text = bad.Name + ": the " + (l.Count > 1 ? "last install attempt" : "install") + " " + OutcomeWords(bad) + AfterWhen(bad) + ". A later check" + (f.Time != Store.NoTime ? " at " + Fmt(f.Time) : "") + " found the app installed, so nothing was installed again.";
                f.Short = bad.Name + " (found installed after a failure)";
                f.Why = AppWhy(bad);
                f.Covers = new int[] { bad.ExitEntry, bad.DetectEntry, bad.EndEntry };
                if (bad.ReportCode != 0) usedCodes.Add(bad.ReportCode);
                facts.Add(f);
            }

            void AppRetryFact(List<StoryFact> facts, List<AppRun> l, AppRun fin)
            {
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Warning; f.Kind = "app"; f.Weight = 7;
                f.Time = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                f.Entry = OutcomeEntry(fin);
                f.Text = fin.Name + " could not start" + AfterWhen(fin) + (fin.HasExit ? ": " + StoryText.ExitText(fin.Exit) : " because another installation was in progress") + ". The client tries again later by itself." + (l.Count > 1 ? " It was tried " + l.Count + " times." : "");
                f.Short = fin.Name + " (waiting for another install)";
                f.Why = "Another install held the Windows Installer. Look for the install that ran at the same time; the client tries this one again by itself.";
                f.Covers = new int[] { fin.ExitEntry, fin.EndEntry };
                facts.Add(f);
            }

            static string NameList(List<string> names, int show)
            {
                if (names.Count <= show) return string.Join(", ", names.ToArray());
                List<string> head = names.GetRange(0, show);
                int rest = names.Count - show;
                return string.Join(", ", head.ToArray()) + " and " + rest + " more";
            }

            string Where(AppRun r, bool exit)
            {
                int e = exit && r.ExitEntry >= 0 ? r.ExitEntry : r.StartEntry;
                return e >= 0 ? Label(e) : r.Where;
            }

            string RunText(AppRun r)
            {
                string verb = r.Verb == "remove" ? "removal" : "install";
                if (r.Outcome == Outcome_NotDetected || r.Outcome == Outcome_StillThere) return "the " + verb + " " + OutcomeWords(r);
                return "failed" + FailDetail(r);
            }

            string AfterWhen(AppRun r)
            {
                long t = (r.Outcome == Outcome_NotDetected || r.Outcome == Outcome_StillThere) && r.DetectEntry >= 0 ? TimeOf(r.DetectEntry) : r.Finish != Store.NoTime ? r.Finish : r.Start;
                return t == Store.NoTime ? "" : " at " + Fmt(t);
            }

            string Fmt(long t)
            {
                return StoryText.Clock(t, multi, false, years);
            }

            string RanText(AppRun r)
            {
                string cmd = StoryText.Command(r.Cmd);
                if (cmd.Length == 0) return "";
                return " " + Where(r, false) + " ran " + cmd + (r.Start != Store.NoTime ? " at " + Fmt(r.Start) : "") + ".";
            }

            void AppFailedFact(List<StoryFact> facts, List<AppRun> l, AppRun fin)
            {
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Problem; f.Kind = "app"; f.Weight = 10;
                bool detect = fin.Outcome == Outcome_NotDetected || fin.Outcome == Outcome_StillThere;
                f.Time = detect && fin.DetectEntry >= 0 ? TimeOf(fin.DetectEntry) : fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                f.Entry = OutcomeEntry(fin);
                string dur = fin.Secs >= 0 ? " (after " + fin.Secs + " s)" : fin.Start != Store.NoTime && fin.Finish != Store.NoTime && fin.Finish > fin.Start ? " (after " + StoryText.Duration(fin.Finish - fin.Start) + ")" : "";
                if (detect) f.Text = fin.Name + ": " + RunText(fin) + AfterWhen(fin) + "." + RanText(fin);
                else f.Text = fin.Name + " failed" + AfterWhen(fin) + dur + FailDetail(fin) + "." + RanText(fin);
                if (l.Count > 1)
                {
                    // Say when it was first tried, so the times of the earlier attempt in the list make sense.
                    long t0 = l[0].Start != Store.NoTime ? l[0].Start : l[0].Finish;
                    f.Text += " This was the last of " + l.Count + " attempts" + (t0 != Store.NoTime ? "; the first was at " + Fmt(t0) : "") + ".";
                }
                f.Short = fin.Name + " (" + (fin.Outcome == Outcome_NotDetected ? "not detected" : fin.Outcome == Outcome_StillThere ? "still detected" : fin.HasExit && !GoodExit(fin.Exit) ? StoryText.CodeLabel(fin.Exit) : "failed") + ")";
                f.Why = AppWhy(fin);
                f.Covers = new int[] { fin.ExitEntry, fin.DetectEntry, fin.EndEntry };
                if (fin.ReportCode != 0) usedCodes.Add(fin.ReportCode);
                if (fin.HasExit && fin.Exit >= 0x10000) usedCodes.Add(StoryText.Convert(fin.Exit));
                facts.Add(f);
            }

            string AppWhy(AppRun r)
            {
                if (r.Outcome == Outcome_NotDetected)
                {
                    FindingRule rule = FindingRules.Find(r.Ime ? "ime-detect" : "detect-after-install");
                    return rule != null ? rule.Next[0] : "";
                }
                if (r.Outcome == Outcome_StillThere) return "Check that the uninstall command really removes what the detection method looks for.";
                if (r.Outcome == Outcome_Retry) return "Another install held the Windows Installer. Look for the install that ran at the same time.";
                if (!r.HasExit || GoodExit(r.Exit)) return "";
                uint u = StoryText.Convert(r.Exit);
                string next = ErrorAdvice.Next(u, AdviceContext.Install);
                if (!string.IsNullOrEmpty(next)) return next;
                if (StoryText.ExitMeaning(r.Exit) == null) return "Code " + StoryText.CodeLabel(r.Exit) + " is not in LogVice's tables. Search it with Lookup and in the vendor's documentation.";
                return "Read the lines just before the exit code, and the installer's own log.";
            }

            void AppRecoveredFact(List<StoryFact> facts, List<AppRun> l, AppRun bad, AppRun fin)
            {
                StoryFact f = new StoryFact();
                // Waiting for another install (1618) and then working is how it should go: information, not a warning.
                bool onlyWaited = true;
                foreach (AppRun r in l) if (r != fin && Bad(r.Outcome)) onlyWaited = false;
                f.Severity = onlyWaited ? FactSeverity.Info : FactSeverity.Warning; f.Kind = "app"; f.Weight = 7;
                f.Time = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                f.Entry = OutcomeEntry(bad);
                int attempt = l.IndexOf(fin) + 1;
                string what = OutcomeWords(bad);
                f.Text = fin.Name + (fin.Outcome == Outcome_Removed ? " was removed" : fin.Outcome == Outcome_Restart ? " installed, with a restart needed," : " installed") + " at " + Fmt(f.Time) + " on attempt " + attempt + ". " + (l.IndexOf(bad) == 0 ? "The first attempt" : "Attempt " + (l.IndexOf(bad) + 1)) + AfterWhen(bad) + " " + what + ".";
                f.Short = fin.Name + " (needed " + attempt + " attempts)";
                f.Why = AppWhy(bad);
                if (f.Why.IndexOf("Add /l*v", StringComparison.OrdinalIgnoreCase) >= 0) f.Why = "";
                if (bad.ReportCode != 0) usedCodes.Add(bad.ReportCode);
                f.Covers = new int[] { bad.ExitEntry, bad.DetectEntry, bad.EndEntry };
                facts.Add(f);
            }

            void AppRestartFact(List<StoryFact> facts, AppRun fin)
            {
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Info; f.Kind = "app"; f.Weight = 5;
                f.Time = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                f.Entry = OutcomeEntry(fin);
                f.Text = fin.Name + " installed" + (fin.Start != Store.NoTime && fin.Finish != Store.NoTime && fin.Finish > fin.Start ? " in " + StoryText.Duration(fin.Finish - fin.Start) : "") + (fin.HasExit ? " with " + StoryText.ExitText(fin.Exit) : "") + ", and a restart is needed to finish.";
                f.Short = fin.Name + " (restart needed)";
                f.Why = "Restart the device, then check the deployment again.";
                f.Covers = new int[] { fin.ExitEntry, fin.EndEntry };
                facts.Add(f);
            }

            static bool Reportable(TsState x)
            {
                return x.Seen && (x.Steps > 0 || x.Fails.Count > 0 || x.Ended != 0 || x.Step != null);
            }

            string Tasks(List<StoryFact> facts)
            {
                string headline = null;
                int runCount = 0;
                foreach (TsState x in tsRuns) if (Reportable(x)) runCount++;
                foreach (TsState x in tsRuns)
                {
                    if (!Reportable(x)) continue;
                    int s = x.Src;
                    string total = x.First != Store.NoTime && x.Last != Store.NoTime && x.Last > x.First ? " in " + StoryText.Duration(x.Last - x.First) : "";
                    TsFail stop = null;
                    foreach (TsFail f in x.Fails) if (!f.Continued && (x.Ended == 2 || !f.WentOn)) stop = f;
                    bool failedEnd = x.Ended == 2 || stop != null && x.Ended != 1;
                    foreach (TsFail f in x.Fails)
                    {
                        if (failedEnd && !f.Continued && (f == stop || !f.WentOn)) continue;
                        StoryFact w = new StoryFact();
                        w.Severity = FactSeverity.Warning; w.Kind = "ts"; w.Weight = 8; w.Time = f.Time; w.Entry = f.Entry;
                        w.Text = "Task sequence step '" + f.Step + "' failed" + (f.HasCode ? " with " + StoryText.HresultText(f.Code) : "") + ", but the task sequence went on with the next step.";
                        w.Short = "step '" + f.Step + "' failed, and the task sequence went on";
                        w.Why = (f.Continued ? "The step is set to continue on error. " : "") + "Check that it does not need to succeed. The lines before it in smsts.log say why it failed.";
                        w.Covers = new int[] { f.Entry };
                        if (f.HasCode) usedCodes.Add(f.Code);
                        facts.Add(w);
                        TagLast(facts, new TsTag(x, f, f.Src, true));
                    }
                    if (failedEnd)
                    {
                        StoryFact p = new StoryFact();
                        p.Severity = FactSeverity.Problem; p.Kind = "ts"; p.Weight = 12;
                        string step = stop != null ? stop.Step : x.Step;
                        bool hasCode = stop != null && stop.HasCode;
                        uint code = hasCode ? stop.Code : StoryText.Convert(x.EndCode);
                        bool known = hasCode || x.EndCode != 0;
                        p.Time = stop != null ? stop.Time : x.EndTime;
                        p.Entry = stop != null ? stop.Entry : x.EndEntry;
                        string codeText = known ? " with " + StoryText.HresultText(code) : "";
                        p.Text = "The task sequence failed" + (step != null ? " at step '" + step + "'" : "") + codeText + "." + (x.LastOk != null ? " The last step that worked was '" + x.LastOk + "' at " + Fmt(x.LastOkTime) + "." : "") + (total.Length > 0 ? " It ran for" + total.Substring(3) + "." : "");
                        p.Short = "Task sequence failed" + (step != null ? " at step '" + step + "'" : "") + (known ? " (0x" + code.ToString("X8", CultureInfo.InvariantCulture) + ")" : "");
                        FindingRule rule = FindingRules.Find("ts-failed");
                        p.Why = rule != null ? rule.Next[0] : "";
                        p.Covers = new int[] { p.Entry, x.EndEntry };
                        if (known) usedCodes.Add(code);
                        facts.Add(p);
                        TagLast(facts, new TsTag(x, stop, stop != null ? stop.Src : s, false));
                        if (headline == null) headline = p.Short + ".";
                        StoryItem it = new StoryItem();
                        it.Kind = "ts"; it.Src = runCount > 1 || seriesOf[s] != s ? -1 : s; it.Name = "Task sequence"; it.FromRank = x.Rank0; it.ToRank = x.Rank1; it.OutcomeEntry = p.Entry; it.Severity = FactSeverity.Problem;
                        it.Outcome = step != null ? "failed at step '" + step + "'" : "failed";
                        items.Add(it);
                    }
                    else if (x.Ended == 1)
                    {
                        StoryFact g = new StoryFact();
                        g.Severity = runCount > 1 ? FactSeverity.Info : FactSeverity.Good; g.Kind = runCount > 1 ? "tsrun" : "good"; g.Weight = 4; g.Time = x.EndTime; g.Entry = x.EndEntry;
                        g.Text = "The task sequence finished" + total + (x.Steps > 0 ? ", " + StoryText.Plural(x.Steps, "step", "steps") + " completed" : "") + ".";
                        g.Short = "The task sequence finished";
                        facts.Add(g);
                        if (runCount > 1) TagLast(facts, new RunTag(true));
                        else TagLast(facts, new GoodTag("task sequence finished"));
                    }
                    else
                    {
                        string step = x.Step ?? x.LastOk;
                        if (step == null) continue;
                        TsFail before = x.Fails.Count > 0 ? x.Fails[x.Fails.Count - 1] : null;
                        StoryFact g = new StoryFact();
                        g.Severity = FactSeverity.Info; g.Kind = "tsrun"; g.Weight = 4; g.Time = x.Last; g.Entry = x.Step != null ? x.StepEntry : x.LastOkEntry;
                        g.Text = "The task sequence log ends " + (x.Step != null ? "at" : "after") + " step '" + step + "'; LogVice can't see how it ended." + (before != null ? " Step '" + before.Step + "' failed before that." : "");
                        g.Short = "The task sequence log ends at step '" + step + "'";
                        g.Covers = new int[] { g.Entry };
                        facts.Add(g);
                        TagLast(facts, new RunTag(false));
                    }
                }
                return headline;
            }

            void Scripts(List<StoryFact> facts)
            {
                int ok = 0, okEntry = -1;
                foreach (ScriptRun s in scripts)
                {
                    if (s.Ok) { ok++; if (okEntry < 0) okEntry = s.Entry; continue; }
                    // A later run of the same script worked: one quiet note, told once. "A remediation script" has no name to match on.
                    if (!s.Name.StartsWith("A ", StringComparison.Ordinal))
                    {
                        ScriptRun later = LaterOk(scripts, s, delegate (ScriptRun a) { return a.Name; });
                        if (later != null) { Note(facts, "Script " + s.Name, s.Time, s.Entry, later.Time); continue; }
                    }
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Problem; f.Kind = "script"; f.Weight = 8; f.Time = s.Time; f.Entry = s.Entry;
                    f.Text = (s.Name.StartsWith("A ", StringComparison.Ordinal) ? s.Name : "Script " + s.Name) + " failed at " + Fmt(s.Time) + " with exit code " + StoryText.CodeLabel(s.Code) + " (the script's own code; its output in " + s.Where + ".log says why).";
                    f.Short = (s.Name.StartsWith("A ", StringComparison.Ordinal) ? "A remediation script" : s.Name) + " failed (exit code " + StoryText.CodeLabel(s.Code) + ")";
                    FindingRule rule = FindingRules.Find("script-failed");
                    f.Why = rule != null ? rule.Next[0] : "";
                    f.Covers = new int[] { s.Entry };
                    facts.Add(f);
                    TagLast(facts, new ScriptTag(s));
                }
                if (ok > 0)
                {
                    StoryFact g = new StoryFact();
                    g.Severity = FactSeverity.Good; g.Kind = "good"; g.Weight = 1; g.Entry = okEntry;
                    g.Text = StoryText.Plural(ok, "script", "scripts") + " ran with exit code 0.";
                    facts.Add(g);
                    TagLast(facts, new GoodTag(StoryText.Plural(ok, "script", "scripts") + " ran with exit code 0"));
                }
            }

            void Policies(List<StoryFact> facts)
            {
                foreach (ScriptRun p in policies)
                {
                    if (p.Ok) continue;
                    ScriptRun later = p.Id.Length > 0 ? LaterOk(policies, p, delegate (ScriptRun a) { return a.Id; }) : null;
                    if (later != null) { Note(facts, p.Name == "a script policy" ? "A script policy (" + p.Id.Substring(0, 8) + "\u2026)" : p.Name, p.Time, p.Entry, later.Time); continue; }
                    bool dup = false;
                    foreach (ScriptRun s in scripts)
                        if (!s.Ok && s.Time != Store.NoTime && p.Time != Store.NoTime && Math.Abs(s.Time - p.Time) <= 10 * TimeSpan.TicksPerSecond) dup = true;
                    if (dup) continue;
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Problem; f.Kind = "policy"; f.Weight = 7; f.Time = p.Time; f.Entry = p.Entry;
                    f.Text = "Intune reports that " + p.Name + " failed" + (p.Code != -999 ? " (exit code " + StoryText.CodeLabel(p.Code) + ")" : "") + " at " + Fmt(p.Time) + ".";
                    f.Short = p.Name + " failed";
                    FindingRule rule = FindingRules.Find("script-failed");
                    f.Why = rule != null ? rule.Next[0] : "";
                    f.Covers = new int[] { p.Entry };
                    facts.Add(f);
                }
                if (mdmFails > 0)
                {
                    StoryFact f = new StoryFact();
                    f.Severity = FactSeverity.Warning; f.Kind = "policy"; f.Weight = 6; f.Time = mdmFirst; f.Entry = mdmFirstEntry;
                    f.Text = StoryText.Plural(mdmFails, "MDM command", "MDM commands") + " failed" + (mdmCsp != null ? ", the first for " + mdmCsp : "") + (mdmResult != null ? " with the result " + mdmResult : "") + ".";
                    f.Why = "Read the full line for the target setting, then check the policy that sets it in Intune.";
                    facts.Add(f);
                }
            }

            void Msis(List<StoryFact> facts)
            {
                for (int s = 0; s < nsrc; s++)
                {
                    MsiState x = msi[s];
                    if (x == null) continue;
                    if (x.Product == null) { MsiNoProduct(facts, s, x); continue; }
                    string src = st.Sources[s].Name;
                    StoryFact f = new StoryFact();
                    f.Kind = "msi"; f.Weight = 9; f.Time = x.Time; f.Entry = x.OutcomeEntry;
                    StoryItem it = new StoryItem();
                    it.Kind = "msi"; it.Src = s; it.Name = x.Product; it.FromRank = Math.Max(0, x.Rank0); it.ToRank = Math.Max(x.Rank0, x.Rank1); it.OutcomeEntry = x.OutcomeEntry;
                    if (x.Outcome == 2)
                    {
                        f.Severity = FactSeverity.Problem;
                        f.Text = "The Windows Installer log " + src + " says the " + (x.Removal ? "removal" : "install") + " of " + x.Product + " failed" + (x.Code >= 0 ? " with " + StoryText.ExitText(x.Code) : "") + "." + (x.Action != null ? " The action that failed was " + x.Action + "." : "");
                        f.Short = x.Product + " (MSI failed" + (x.Code >= 0 ? " " + StoryText.CodeLabel(x.Code) : "") + ")";
                        f.Why = x.Code >= 0 && !string.IsNullOrEmpty(ErrorAdvice.Next(StoryText.Convert(x.Code), AdviceContext.Install)) ? ErrorAdvice.Next(StoryText.Convert(x.Code), AdviceContext.Install) : "Read the lines just above the failed action in the MSI log.";
                        if (x.ActionEntry >= 0) f.Entry = x.ActionEntry;
                        f.Covers = new int[] { x.OutcomeEntry, x.ActionEntry, x.ExitEntry };
                        it.Severity = FactSeverity.Problem; it.Outcome = "failed" + (x.Code >= 0 ? " with " + StoryText.ExitText(x.Code) : "");
                        facts.Add(f);
                        TagLast(facts, new MsiTag(s, x));
                    }
                    else
                    {
                        it.Severity = FactSeverity.Good; it.Outcome = "completed successfully";
                        if (x.Code == 3010 || x.Code == 1641)
                        {
                            f.Severity = FactSeverity.Info;
                            f.Text = "The Windows Installer log " + src + " says " + x.Product + (x.Removal ? " was removed" : " installed") + ", and a restart is needed (" + StoryText.ExitText(x.Code) + ").";
                            f.Short = x.Product + " (restart needed)";
                            facts.Add(f);
                        }
                        else
                        {
                            f.Severity = FactSeverity.Good;
                            f.Text = "The Windows Installer log " + src + " says " + x.Product + (x.Removal ? " was removed." : " installed.");
                            facts.Add(f);
                            TagLast(facts, new GoodTag(x.Product + (x.Removal ? " removed" : " installed")));
                        }
                    }
                    items.Add(it);
                }
            }

            void HealthFacts(List<StoryFact> facts)
            {
                if (mpFails == 0) return;
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Warning; f.Kind = "health"; f.Weight = 7; f.Time = mpFirst; f.Entry = mpFirstEntry;
                f.Text = "The client had trouble with its management point " + StoryText.Plural(mpFails, "time", "times") + (mpFirst != Store.NoTime && mpLast != Store.NoTime && mpLast > mpFirst ? ", between " + Fmt(mpFirst) + " and " + Fmt(mpLast) : mpFirst != Store.NoTime ? " at " + Fmt(mpFirst) : "") + (mpCode != 0 ? ", for example " + StoryText.HresultText(mpCode) : "") + ".";
                f.Short = "The client had trouble reaching its management point";
                FindingRule rule = FindingRules.Find("pki-client");
                f.Why = "Check that the device reaches the management point (name resolution, firewall, VPN) and that its client certificate is valid. " + (rule != null ? "" : "");
                if (mpCode != 0) usedCodes.Add(mpCode);
                facts.Add(f);
            }

            // "18 Dec 09:23 – 21 Dec 09:20", or "at 09:23" when it is one moment.
            string SpanText(long first, long last)
            {
                if (first != Store.NoTime && last != Store.NoTime && last - first >= TimeSpan.TicksPerMinute) return Fmt(first) + " \u2013 " + Fmt(last);
                long t = first != Store.NoTime ? first : last;
                return t == Store.NoTime ? "" : "at " + Fmt(t);
            }

            // Repeated codes. One that LogVice knows as an error that matters is a problem; the others are warnings, and when a
            // log has more than 3 of them they become one row, so that they do not crowd out what really failed.
            void Clusters(List<StoryFact> facts)
            {
                List<StoryFact> warn = new List<StoryFact>();
                Dictionary<StoryFact, KeyValuePair<uint, Cluster>> of = new Dictionary<StoryFact, KeyValuePair<uint, Cluster>>();
                foreach (KeyValuePair<uint, Cluster> kv in clusters)
                {
                    Cluster c = kv.Value;
                    if (c.Count < 3 || usedCodes.Contains(kv.Key)) continue;
                    bool known = StoryText.Known(kv.Key);
                    StoryFact f = new StoryFact();
                    AdviceContext context = AdviceContext.General;
                    foreach (AdviceContext a in new AdviceContext[] { AdviceContext.Install, AdviceContext.TaskSequence, AdviceContext.Update, AdviceContext.Setup })
                        if (c.Contexts == 1 << (int)a) context = a;
                    // Lines from servicing or Setup among others: only the advice that fits everywhere.
                    if (c.Contexts != 1 << (int)context && (c.Contexts & (1 << (int)AdviceContext.Update | 1 << (int)AdviceContext.Setup)) != 0) context = AdviceContext.Setup;
                    // Every line is from a task sequence run that finished: it went on despite them.
                    bool wentOn = c.TsRuns != null && c.TsCount == c.Count;
                    if (wentOn) foreach (KeyValuePair<TsState, int> run in c.TsRuns) if (run.Key.Ended != 1 || run.Value > run.Key.EndRank) wentOn = false;
                    // Servicing and Setup write codes in their normal work, and an NT status is only decoded: neither is made a problem.
                    bool serious = known && c.Errors >= 20 && !wentOn && context != AdviceContext.Update && context != AdviceContext.Setup && !NtStatus.IsNt(kv.Key);
                    f.Severity = serious ? FactSeverity.Problem : FactSeverity.Warning; f.Kind = "cluster"; f.Weight = 5;
                    f.Time = c.Last; f.Entry = c.FirstEntry;
                    string label = "0x" + kv.Key.ToString("X8", CultureInfo.InvariantCulture);
                    string head;
                    if (known) head = StoryText.HresultText(kv.Key);
                    else
                    {
                        // The log's own words, when it has some. LogVice does not say what an unknown code means.
                        string words = c.Description();
                        head = words != null ? label + " " + words : label;
                    }
                    string span = SpanText(c.First, c.Last);
                    string where = nsrc > 1 && c.LastEntry >= 0 ? ", in " + st.Sources[srcOf[c.LastEntry]].Name : "";
                    f.Text = head + " \u2014 " + StoryText.Times(c.Count) + (span.Length > 0 ? ", " + span : "") + where;
                    if (wentOn) f.Text += " \u2014 the task sequence went on";
                    f.Short = label + " " + StoryText.Times(c.Count);
                    string next = ErrorAdvice.Next(kv.Key, context);
                    f.Why = !string.IsNullOrEmpty(next) ? next : "";
                    f.Covers = c.Samples.ToArray();
                    of[f] = kv;
                    if (f.Severity == FactSeverity.Warning) warn.Add(f);
                    else { facts.Add(f); TagLast(facts, new ClusterTag(kv.Key, c)); }
                }
                // Warnings: by log, in a stable order.
                warn.Sort(delegate (StoryFact a, StoryFact b) { return string.CompareOrdinal(a.Short, b.Short); });
                Dictionary<int, int> perLog = new Dictionary<int, int>();
                foreach (StoryFact f in warn)
                {
                    int src = of[f].Value.LastSrc;
                    int n;
                    perLog.TryGetValue(src, out n);
                    perLog[src] = n + 1;
                }
                List<int> grouped = new List<int>();
                foreach (KeyValuePair<int, int> kv in perLog) if (kv.Value > 3) grouped.Add(kv.Key);
                grouped.Sort();
                foreach (StoryFact f in warn)
                {
                    if (grouped.Contains(of[f].Value.LastSrc)) continue;
                    facts.Add(f);
                    TagLast(facts, new ClusterTag(of[f].Key, of[f].Value));
                }
                foreach (int src in grouped)
                {
                    List<KeyValuePair<uint, Cluster>> m = new List<KeyValuePair<uint, Cluster>>();
                    List<StoryFact> mf = new List<StoryFact>();
                    foreach (StoryFact f in warn) if (of[f].Value.LastSrc == src) { m.Add(of[f]); mf.Add(f); }
                    GroupFact(facts, src, m, mf);
                }
            }

            void GroupFact(List<StoryFact> facts, int src, List<KeyValuePair<uint, Cluster>> m, List<StoryFact> mf)
            {
                int total = 0, errors = 0;
                long first = Store.NoTime, last = Store.NoTime;
                int firstEntry = -1;
                string provider = null;
                bool same = true;
                List<int> covers = new List<int>();
                for (int k = 0; k < m.Count; k++)
                {
                    Cluster c = m[k].Value;
                    total += c.Count; errors += c.Errors;
                    if (c.First != Store.NoTime && (first == Store.NoTime || c.First < first)) { first = c.First; firstEntry = c.FirstEntry; }
                    if (c.Last != Store.NoTime && (last == Store.NoTime || c.Last > last)) last = c.Last;
                    string lab = c.FirstEntry >= 0 ? Label(c.FirstEntry) : "";
                    if (provider == null) provider = lab; else if (provider != lab) same = false;
                    if (covers.Count < 40) foreach (int e in c.Samples) if (covers.Count < 40) covers.Add(e);
                }
                string log = st.Sources[src].Name;
                if (!same || string.IsNullOrEmpty(provider)) provider = log;
                StoryFact g = new StoryFact();
                g.Severity = FactSeverity.Warning; g.Kind = "cluster"; g.Weight = 5;
                g.Members = m.Count; g.Log = log;
                g.Time = last; g.Entry = firstEntry >= 0 ? firstEntry : m[0].Value.FirstEntry;
                string span = SpanText(first, last);
                g.Text = provider + " wrote " + StoryText.Plural(m.Count, "different " + (errors > 0 ? "error" : "warning") + " code", "different " + (errors > 0 ? "error" : "warning") + " codes") + " " + StoryText.Times(total) + (span.Length > 0 ? " (" + span + ")" : "");
                g.Short = log + ": " + StoryText.Plural(m.Count, "code", "codes");
                g.Covers = covers.ToArray();
                facts.Add(g);
                tags[g] = new GroupTag(src, m, mf);
            }

            void Findings(List<StoryFact> facts)
            {
                foreach (Finding fd in findings.Items)
                {
                    if (CoveredFinding(fd, facts) || AllRecovered(fd)) continue;
                    StoryFact f = new StoryFact();
                    f.Severity = fd.Rule.Severity == FindingSeverity.Problem ? FactSeverity.Problem : fd.Rule.Severity == FindingSeverity.Warning ? FactSeverity.Warning : FactSeverity.Info;
                    f.Kind = "finding"; f.Weight = 4;
                    f.Time = fd.First; f.Entry = fd.FirstEntry;
                    f.Text = fd.Rule.Title + " (" + StoryText.Times(fd.Count) + (fd.Seen.Length > 0 ? ", " + string.Join(", ", fd.Seen) : "") + (fd.First != Store.NoTime ? ", first at " + Fmt(fd.First) : "") + "). " + fd.Rule.Meaning;
                    f.Short = fd.Rule.Title;
                    f.Why = fd.Rule.Next.Length > 0 ? fd.Rule.Next[0] : "";
                    if (fd.Rows.Length > 0) f.Covers = new int[] { fd.Rows[0] };
                    facts.Add(f);
                    TagLast(facts, new FindingTag(fd.Rule.Id));
                }
            }

            bool CoveredFinding(Finding fd, List<StoryFact> facts)
            {
                foreach (StoryFact f in facts)
                {
                    if (f.Kind == "good") continue;
                    foreach (int e in f.Covers) if (e >= 0 && fd.Has(e)) return true;
                }
                int[] rows = fd.Rows;
                int[] rank = st.Rank;
                for (int k = 0; k < rows.Length && k < 60; k++)
                {
                    int e = rows[k];
                    if (e >= rank.Length) continue;
                    int rk = rank[e];
                    foreach (StoryItem it in items)
                    {
                        if (it.Severity == FactSeverity.Good || it.Kind == "script") continue;
                        if (rk >= it.FromRank && rk <= it.ToRank) return true;
                    }
                }
                return false;
            }

            void FirstError(List<StoryFact> facts, bool problem)
            {
                if (firstErr < 0 || !SkipSettledErrors()) return;
                foreach (StoryFact f in facts)
                {
                    foreach (int e in f.Covers) if (e == firstErr) return;
                }
                // The first error is part of an install, step or update that a fact already tells.
                foreach (StoryItem it in items)
                    if (it.Severity != FactSeverity.Good && (it.Src < 0 || it.Src == srcOf[firstErr]) && firstErrRank >= it.FromRank && firstErrRank <= it.ToRank) return;
                StoryFact x = new StoryFact();
                x.Severity = problem ? FactSeverity.Info : FactSeverity.Warning; x.Kind = "first"; x.Weight = 2;
                x.Time = firstErrTime; x.Entry = firstErr;
                string where = Label(firstErr);
                x.Text = "The first error" + (firstErrTime != Store.NoTime ? " was at " + Fmt(firstErrTime) : "") + " in " + where + ": " + StoryText.Trim(msg[firstErr], 150) + (errLines > 1 ? " (" + StoryText.Plural(errLines, "error line", "error lines") + " in all)" : "");
                x.Short = "The first error was in " + where;
                // The three rows before it from the same component.
                List<string> before = new List<string>();
                int c = compOf[firstErr], s = srcOf[firstErr];
                for (int o = firstErrRank - 1, steps = 0; o >= 0 && steps < 600 && before.Count < 3; o--, steps++)
                {
                    int i = order != null && o < order.Length ? order[o] : o;
                    if (i >= st.Count || msg[i] == null || compOf[i] != c || srcOf[i] != s) continue;
                    before.Insert(0, StoryText.Trim(msg[i], 90));
                }
                if (before.Count > 0) x.Why = "Just before it, in " + where + ": " + string.Join(" | ", before.ToArray());
                x.Covers = new int[] { firstErr };
                facts.Add(x);
            }

            void GapFacts(List<StoryFact> facts)
            {
                if (gaps.Count == 0) return;
                Gap big = gaps[0];
                foreach (Gap g in gaps) if (g.To - g.From > big.To - big.From) big = g;
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Info; f.Kind = "gap"; f.Weight = 1; f.Time = big.From; f.Entry = big.ToEntry;
                f.Text = "Nothing was logged between " + Fmt(big.From) + " and " + Fmt(big.To) + " (" + StoryText.Duration(big.To - big.From) + ")" + (nsrc > 1 ? " in any of the " + nsrc + " logs." : ".");
                f.Why = "The device may have been asleep, off, or the service not running. Check that logging was on.";
                facts.Add(f);
            }

        }
    }
}
