namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;

    // The second half of the engine: the facts of the first pass become problems with a status, attempts, a span, a code,
    // a cause that a rule has proved (or "where it failed"), checks, evidence and ranges. Every sentence about a cause comes
    // from a rule that matched a line; when none did, the problem says so.
    public static partial class StoryEngine
    {
        const string FallbackInstaller = "LogVice can't tell the cause from these logs. The installer's own log would say more.";
        const string FallbackScript = "LogVice can't tell the cause from these logs. AgentExecutor.log has the script's output.";
        const string FallbackUpdate = "LogVice can't tell the cause from these logs. The lines before the error in CBS.log say more.";
        const string FallbackCode = "LogVice can't tell the cause from these logs.";
        const int MaxEvidence = 400;
        const int MaxProblems = 60;
        const int MaxNotes = 3;

        sealed class DlErr
        {
            public int Entry, Rank, Src;
            public long Time;
            public uint Code;
            public bool HasCode;
            public string AppId = "", ContentId = "";
            public byte Sev;
            // A DNS timeout event that names the host of the download: the host.
            public string Dns = "";
        }

        sealed class DiscHit
        {
            public int Entry;
            public long Time;
            public string Code = "";
            public bool Found;
        }

        sealed partial class AppRun
        {
            public readonly List<int> Evid = new List<int>();
            public readonly List<DlErr> Dl = new List<DlErr>();
            public readonly List<string> ContentIds = new List<string>();
            public int CmdEntry = -1;
        }

        sealed partial class TsState
        {
            public readonly int[] RingE = new int[10];
            public readonly int[] RingR = new int[10];
            public int RingN;
            public string StepCmd = "";
        }

        sealed partial class TsFail
        {
            public string Cmd = "";
            public long StepStart = Store.NoTime;
            public int StepRank = -1, Rank;
            public readonly List<string> Lines = new List<string>();
            public readonly List<int> LineEntries = new List<int>();
        }

        sealed partial class KbState
        {
            public readonly List<long> FailTimes = new List<long>();
            public readonly List<int> FailEntries = new List<int>();
        }

        sealed partial class ScriptRun
        {
        }

        sealed partial class MsiState
        {
        }

        // What a fact came from, so that its problem can say more than the fact did.
        sealed class AppTag
        {
            public List<AppRun> L;
            public AppRun Fin;
            public string Mode;
            public AppTag(List<AppRun> l, AppRun fin, string mode) { L = l; Fin = fin; Mode = mode; }
        }

        sealed class GoodTag
        {
            public string Phrase;
            public GoodTag(string phrase) { Phrase = phrase; }
        }

        sealed class TsTag
        {
            public TsState X;
            public TsFail Fail;
            public int Src;
            public bool Warn;
            public TsTag(TsState x, TsFail fail, int src, bool warn) { X = x; Fail = fail; Src = src; Warn = warn; }
        }

        sealed class KbTag
        {
            public KbState K;
            public bool Recovered;
            public KbTag(KbState k, bool recovered) { K = k; Recovered = recovered; }
        }

        sealed class RestartTag
        {
            public string Kb;
            public RestartTag(string kb) { Kb = kb; }
        }

        sealed class ScriptTag
        {
            public ScriptRun S;
            public ScriptTag(ScriptRun s) { S = s; }
        }

        sealed class MsiTag
        {
            public int Src;
            public MsiState X;
            public MsiTag(int src, MsiState x) { Src = src; X = x; }
        }

        sealed class ClusterTag
        {
            public uint Code;
            public Cluster C;
            public ClusterTag(uint code, Cluster c) { Code = code; C = c; }
        }

        sealed class GroupTag
        {
            public int Src;
            public List<KeyValuePair<uint, Cluster>> Members;
            public List<StoryFact> Facts;
            public GroupTag(int src, List<KeyValuePair<uint, Cluster>> members, List<StoryFact> facts) { Src = src; Members = members; Facts = facts; }
        }

        // A task sequence run that is told as a row of its own: finished, or a log that ends in it.
        sealed class RunTag
        {
            public bool Finished;
            public RunTag(bool finished) { Finished = finished; }
        }

        sealed class FindingTag
        {
            public string Rule;
            public FindingTag(string rule) { Rule = rule; }
        }

        sealed partial class Run
        {
            readonly Dictionary<StoryFact, object> tags = new Dictionary<StoryFact, object>();
            readonly Dictionary<string, List<DetectionRule>> rules = new Dictionary<string, List<DetectionRule>>(StringComparer.Ordinal);
            readonly List<DiscHit> discs = new List<DiscHit>();
            readonly List<DlErr> dls = new List<DlErr>();
            readonly HashSet<int> msiLog = new HashSet<int>();

            void TagLast(List<StoryFact> facts, object tag)
            {
                if (facts.Count > 0) tags[facts[facts.Count - 1]] = tag;
            }

            // ---------- hooks of the first pass ----------

            void Ev(AppRun r, int i)
            {
                if (r != null && r.Evid.Count < MaxEvidence) r.Evid.Add(i);
            }

            void ContentSeen(AppRun r, string m)
            {
                string id = ContentIdOf(m);
                if (id != null && r.ContentIds.Count < 8 && !r.ContentIds.Contains(id)) r.ContentIds.Add(id);
            }

            static string ContentIdOf(string m)
            {
                int p = m.IndexOf("Content_", StringComparison.Ordinal);
                if (p < 0 || p + 8 + 36 > m.Length) return null;
                string g = m.Substring(p + 8, 36);
                int at;
                if (StoryScan.Guid(g, out at) == null || at != 0) return null;
                return "content_" + g.ToLowerInvariant();
            }

            // "Woodgrove VPN Client 5.2" in "(id=..., name = Woodgrove VPN Client 5.2) with mode = DetectInstall".
            static string NameAfter(string m)
            {
                string[] marks = { "name = ", "name=", ", name " };
                foreach (string mk in marks)
                {
                    int p = m.IndexOf(mk, StringComparison.Ordinal);
                    if (p < 0) continue;
                    int a = p + mk.Length;
                    int e = a;
                    while (e < m.Length && m[e] != ')' && m[e] != ',') e++;
                    string n = m.Substring(a, e - a).Trim().Trim('\'', '"');
                    if (n.Length >= 2 && n.Length <= 100) return n;
                }
                return null;
            }

            static bool IsDownloadCode(uint c)
            {
                if (c == 0x80072EE7 || c == 0x80072EFD || c == 0x80072EE2 || c == 0x80072F8F) return true;
                if ((c & 0xFFFF0000) == 0x80D00000) return StoryText.Known(c);
                if ((c & 0xFFFFF000) == 0x80200000) return StoryText.Known(c);
                return false;
            }

            // A line that says a download failed: a code of the download stack with the word download, or the words of the clients.
            static bool DownloadError(string m, out uint code, out bool has)
            {
                has = StoryScan.Hresult(m, out code);
                bool failWord = m.IndexOf("ail", StringComparison.Ordinal) >= 0 || m.IndexOf("rror", StringComparison.Ordinal) >= 0 || m.IndexOf("timed out", StringComparison.Ordinal) >= 0;
                if (!failWord) return false;
                bool dl = m.IndexOf("ownload", StringComparison.Ordinal) >= 0;
                bool words = m.IndexOf("ontent download failed", StringComparison.Ordinal) >= 0 || m.IndexOf("ailed to download", StringComparison.Ordinal) >= 0
                    || (m.IndexOf("DTSJob", StringComparison.Ordinal) >= 0 && m.IndexOf("RetryingDownload", StringComparison.Ordinal) >= 0)
                    || (m.IndexOf("CTM job", StringComparison.Ordinal) >= 0 && m.IndexOf("ailed", StringComparison.Ordinal) >= 0);
                if (has && dl && IsDownloadCode(code)) return true;
                return words;
            }

            void DlLine(string m, int i, int o, long t, int src, AppRun r)
            {
                if (dls.Count >= 600) return;
                uint code;
                bool has;
                if (!DownloadError(m, out code, out has)) return;
                DlErr d = new DlErr();
                d.Entry = i; d.Rank = o; d.Src = src; d.Time = t; d.Code = has ? code : 0; d.HasCode = has; d.Sev = sev[i];
                d.ContentId = ContentIdOf(m) ?? "";
                if ((kinds[src] & K.Ime) != 0)
                {
                    int at;
                    string id = StoryScan.Guid(m, out at);
                    if (id != null) d.AppId = id;
                }
                dls.Add(d);
                if (r != null && (d.AppId.Length == 0 || d.AppId == r.Key))
                {
                    if (r.Dl.Count < 100) r.Dl.Add(d);
                    Ev(r, i);
                }
            }

            void CasLine(string m, int i, int o, long t, int src)
            {
                if (m.IndexOf("ownload", StringComparison.Ordinal) >= 0 || m.IndexOf("CTM job", StringComparison.Ordinal) >= 0 || m.IndexOf("DTSJob", StringComparison.Ordinal) >= 0) DlLine(m, i, o, t, src, null);
            }

            void Disc(string m, int i, int o, long t, int src)
            {
                if (discs.Count >= 400 || m.IndexOf("MSI Product Code", StringComparison.Ordinal) < 0) return;
                string pc;
                bool found;
                if (!Detection.Discovery(m, out pc, out found)) return;
                DiscHit d = new DiscHit();
                d.Entry = i; d.Time = t; d.Code = pc; d.Found = found;
                discs.Add(d);
            }

            // Lines of a task sequence that start a step in the words of "an instruction", and the command of a step.
            bool TsInstruction(TsState s, string m, int i, int o, long t)
            {
                int c = m.IndexOf("xecuting command line:", StringComparison.Ordinal);
                if (c >= 0)
                {
                    string cmd = m.Substring(c + 22).Trim();
                    // smsts.log adds " with options (0, 4)" after the command; it is not part of it.
                    int w = cmd.LastIndexOf(" with options (", StringComparison.Ordinal);
                    if (w > 0) cmd = cmd.Substring(0, w).TrimEnd();
                    s.StepCmd = cmd;
                    return false;
                }
                if (m.IndexOf("tart executing an instruction", StringComparison.Ordinal) >= 0)
                {
                    int n = m.IndexOf("Instruction name:", StringComparison.Ordinal);
                    if (n >= 0)
                    {
                        string name = m.Substring(n + 17).Trim();
                        int d = name.IndexOf(". Instruction pointer", StringComparison.Ordinal);
                        if (d > 0) name = name.Substring(0, d);
                        name = name.TrimEnd('.', ' ');
                        if (name.Length > 0 && name.Length < 100)
                        {
                            s.Step = name;
                            s.StepRank = o; s.StepEntry = i; s.StepStart = t; s.StepCmd = "";
                            return true;
                        }
                    }
                }
                return false;
            }

            // The command, the start of the step and its last ten lines, kept when a step fails.
            void TsFailExtra(TsState s, TsFail f, int o)
            {
                f.Cmd = s.StepCmd;
                f.StepStart = s.Step != null ? s.StepStart : Store.NoTime;
                f.StepRank = s.Step != null ? s.StepRank : -1;
                f.Rank = o;
                int min = f.StepRank >= 0 ? f.StepRank : int.MinValue;
                int n = Math.Min(s.RingN, 10);
                for (int k = s.RingN - n; k < s.RingN; k++)
                {
                    int idx = k % 10;
                    if (s.RingR[idx] < min) continue;
                    int e = s.RingE[idx];
                    f.LineEntries.Add(e);
                    long t = TimeOf(e);
                    string tm = t == Store.NoTime ? "" : StoryText.Clock(t, false, true) + "  ";
                    f.Lines.Add(tm + StoryText.Trim(msg[e], 300));
                }
            }

            // Two groups of runs for the same app name, one from ConfigMgr and one from Intune, are one app.
            void MergeSameName(List<string> keys, Dictionary<string, List<AppRun>> groups)
            {
                Dictionary<string, string> byName = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (string k in new List<string>(keys))
                {
                    List<AppRun> l = groups[k];
                    string nm = l[0].Name.ToLowerInvariant();
                    if (l[0].Ime && nm.StartsWith("app ", StringComparison.Ordinal) && nm.IndexOf('\u2026') > 0) continue;
                    string nk = l[0].Verb + "|" + nm;
                    string other;
                    if (byName.TryGetValue(nk, out other) && other != k && groups[other][0].Ime != l[0].Ime)
                    {
                        List<AppRun> o = groups[other];
                        o.AddRange(l);
                        o.Sort(delegate (AppRun a, AppRun b) { return a.StartRank.CompareTo(b.StartRank); });
                        groups.Remove(k);
                        keys.Remove(k);
                    }
                    else if (!byName.ContainsKey(nk)) byName[nk] = k;
                }
            }

            // ---------- the problems ----------

            static void AddEv(Problem p, int e)
            {
                if (e >= 0 && p.Evidence.Count < MaxEvidence && !p.Evidence.Contains(e)) p.Evidence.Add(e);
            }

            static string Short300(string s)
            {
                if (s == null) return "";
                s = s.Trim();
                return s.Length > 300 ? s.Substring(0, 299) + "\u2026" : s;
            }

            static string Attempts(int n, string last)
            {
                string w = n == 1 ? "1 attempt" : n.ToString(CultureInfo.InvariantCulture) + " attempts";
                if (last.Length == 0) return w;
                return n == 1 ? w + ", at " + last : w + ", last at " + last;
            }

            static string Join(params string[] parts)
            {
                StringBuilder sb = new StringBuilder();
                foreach (string s in parts)
                {
                    if (string.IsNullOrEmpty(s)) continue;
                    if (sb.Length > 0) sb.Append(" \u00B7 ");
                    sb.Append(s);
                }
                return sb.ToString();
            }

            static string HexLabel(uint u)
            {
                return "0x" + u.ToString("X8", CultureInfo.InvariantCulture);
            }

            // "1603 (0x643, fatal error during installation)" for small codes, "0x80070005 (...)" for big ones.
            static string TsCodeText(uint u)
            {
                if (u >= 0x10000) return StoryText.HresultText(u);
                string meaning = StoryText.ExitMeaning(u);
                return u.ToString(CultureInfo.InvariantCulture) + " (0x" + u.ToString("X", CultureInfo.InvariantCulture) + ", " + (meaning ?? "not in LogVice's tables, search it with Lookup") + ")";
            }

            // ---------- the reports of the Intune extension: "... Report delta: {"EnforcementState":{"OldValue":..,"NewValue":..}}" ----------

            // The new value of a field in a report, without quotes, or null when the report does not have it.
            static string DeltaNew(string m, string field)
            {
                int p = m.IndexOf("\"" + field + "\":{", StringComparison.Ordinal);
                if (p < 0) return null;
                int end = m.IndexOf('}', p);
                int n = m.IndexOf("\"NewValue\":", p, StringComparison.Ordinal);
                if (n < 0 || end < 0 || n > end) return null;
                return m.Substring(n + 11, end - n - 11).Trim().Trim('"');
            }

            static bool DeltaFailed(string value)
            {
                return value == "Error" || value == "Failed";
            }

            static uint DeltaCode(string m, string field)
            {
                long v;
                string s = DeltaNew(m, field);
                return s != null && long.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out v) && v != 0 ? unchecked((uint)v) : 0;
            }

            static readonly string[] DeltaStates = { "EnforcementState", "DetectionState", "ApplicabilityState", "DownloadState" };
            static readonly string[] DeltaCodes = { "EnforcementErrorCode", "DetectionErrorCode", "ApplicabilityErrorCode", "DownloadErrorCode", "ErrorCode" };

            static bool DeltaSaysError(string m)
            {
                if (m.IndexOf("Report delta:", StringComparison.Ordinal) < 0) return false;
                foreach (string f in DeltaStates) if (DeltaFailed(DeltaNew(m, f))) return true;
                foreach (string f in DeltaCodes) if (DeltaCode(m, f) != 0) return true;
                return false;
            }

            // Only EnforcementState says how an install ended. Other values are not read.
            void Delta(string m, int i, int o, long t, int src)
            {
                string state = DeltaNew(m, "EnforcementState");
                bool failed = DeltaFailed(state);
                if (!failed && state != "Success") return;
                int p = m.IndexOf("app with id: ", StringComparison.Ordinal);
                int at;
                string id = p < 0 ? null : StoryScan.Guid(m.Substring(p), out at);
                if (id == null) return;
                uint code = 0;
                if (failed) { code = DeltaCode(m, "EnforcementErrorCode"); if (code == 0) code = DeltaCode(m, "ErrorCode"); }
                AppRun r = curRun[src];
                if (r != null && r.Key == id)
                {
                    // Success for an app whose installer did not run here says only that it is there.
                    if (failed || r.HasExit)
                    {
                        r.Reported = failed ? 2 : 1;
                        if (code != 0) r.ReportCode = code;
                        r.Finish = t; r.EndEntry = i; r.EndRank = o; Ev(r, i);
                        Finish(r, src);
                        curRun[src] = null;
                        return;
                    }
                }
                AppRun was = null;
                for (int k = runs.Count - 1; k >= 0 && was == null; k--) if (runs[k].Key == id) was = runs[k];
                if (!failed && (was == null || !Bad(was.Outcome))) return;
                // The same run, told a second time.
                if (failed && was != null && Bad(was.Outcome) && t != Store.NoTime && was.Finish != Store.NoTime && t - was.Finish <= 2 * TimeSpan.TicksPerMinute)
                {
                    if (was.ReportCode == 0) was.ReportCode = code;
                    if (was.Evid.Count < MaxEvidence) was.Evid.Add(i);
                    return;
                }
                AppRun n = new AppRun();
                n.Ime = true; n.Key = id; n.Src = src;
                n.Name = was != null ? was.Name : AppName(id, null);
                n.Verb = was != null ? was.Verb : DeltaNew(m, "DesiredState") == "NotPresent" ? "remove" : "install";
                n.Start = t; n.Finish = t; n.StartEntry = i; n.EndEntry = i; n.StartRank = o; n.EndRank = o;
                n.Where = Label(i);
                n.Reported = failed ? 2 : 1;
                n.ReportCode = code;
                Ev(n, i);
                Finish(n, src);
            }

            // ---------- what failed and then worked ----------

            sealed class Turn
            {
                public string What = "";
                public readonly List<int> Fails = new List<int>();
                public long FailTime = Store.NoTime, OkTime = Store.NoTime;
                public bool Ok;
            }

            readonly Dictionary<string, Turn> turns = new Dictionary<string, Turn>(StringComparer.Ordinal);
            // Lines of failures that a later success of the same thing has settled.
            readonly HashSet<int> settled = new HashSet<int>();
            Turn scan;
            uint scanCode;

            // The word after a marker, up to a blank, a bracket or a comma.
            static string Word(string m, string marker)
            {
                int p = m.IndexOf(marker, StringComparison.Ordinal);
                if (p < 0) return null;
                p += marker.Length;
                int e = p;
                while (e < m.Length && m[e] != ' ' && m[e] != ')' && m[e] != ',') e++;
                return e > p ? m.Substring(p, e - p) : null;
            }

            void Turned(string key, string what, bool ok, int i, long t)
            {
                Turn x;
                if (!turns.TryGetValue(key, out x))
                {
                    if (ok || turns.Count >= 1000) return;
                    x = new Turn();
                    x.What = what;
                    turns[key] = x;
                }
                if (ok) { x.Ok = true; x.OkTime = t; return; }
                x.Ok = false; x.FailTime = t;
                if (x.Fails.Count < 200) x.Fails.Add(i);
            }

            // Updates, downloads and update scans, each matched on its own id only.
            void Outcomes(string m, int i, long t, int src, K k)
            {
                if ((k & K.Upd) != 0)
                {
                    string id = Word(m, "/SUM_");
                    if (id == null) return;
                    if (m.IndexOf("ciStateError", StringComparison.Ordinal) >= 0) Turned("upd|" + id, "A software update", false, i, t);
                    else if (m.IndexOf("ciStateInstallComplete", StringComparison.Ordinal) >= 0) Turned("upd|" + id, "A software update", true, i, t);
                }
                else if ((k & K.Cas) != 0)
                {
                    string content = Word(m, "Download failed for content ");
                    if (content != null) { Turned("content|" + content, "The download of content " + content, false, i, t); return; }
                    content = Word(m, "Download completed for content ");
                    if (content != null) { Turned("content|" + content, "", true, i, t); return; }
                    int at;
                    int p = m.IndexOf("CTM job ", StringComparison.Ordinal);
                    string job = p < 0 ? null : StoryScan.Guid(m.Substring(p), out at);
                    if (job == null) return;
                    if (m.IndexOf("successfully processed download completion", StringComparison.Ordinal) >= 0) Turned("job|" + job, "", true, i, t);
                    else if (sev[i] >= 2) Turned("job|" + job, "A content download", false, i, t);
                }
                else if ((k & K.Wua) != 0)
                {
                    if (m.IndexOf("Successfully completed scan", StringComparison.Ordinal) >= 0) { if (scan != null) { scan.Ok = true; scan.OkTime = t; } return; }
                    if (m.IndexOf("Scan failed with error", StringComparison.Ordinal) < 0 && m.IndexOf("Failed to end search job", StringComparison.Ordinal) < 0) return;
                    uint code;
                    if (!StoryScan.Hresult(m, out code)) return;
                    if (scan == null) scan = new Turn();
                    // A failure after a scan that worked starts again.
                    if (scan.Ok) { foreach (int e in scan.Fails) settled.Add(e); scan.Fails.Clear(); scan.Ok = false; }
                    scanCode = code; scan.FailTime = t;
                    usedCodes.Add(code);
                    if (scan.Fails.Count < 200) scan.Fails.Add(i);
                }
            }

            void ScanFacts(List<StoryFact> facts)
            {
                if (scan == null) return;
                if (scan.Ok) { scan.What = "The update scan"; turns["scan"] = scan; return; }
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Warning; f.Kind = "scan"; f.Weight = 6; f.Time = scan.FailTime; f.Entry = scan.Fails[scan.Fails.Count - 1];
                f.Text = "The update scan failed: " + StoryText.HresultText(scanCode) + ".";
                f.Short = "The update scan failed (0x" + scanCode.ToString("X8", CultureInfo.InvariantCulture) + ")";
                bool network = scanCode >= 0x80244000 && scanCode <= 0x80244FFF || scanCode >= 0x80072EE0 && scanCode <= 0x80072F9F;
                f.Why = network ? "Check DNS and the proxy on the device, and that it reaches its update service (WSUS or Windows Update)."
                    : "Look in WindowsUpdate.log for the first error at this time, and check that the device reaches its update service (WSUS or Windows Update).";
                f.Covers = scan.Fails.ToArray();
                facts.Add(f);
            }

            void Note(List<StoryFact> facts, string what, long failed, int failEntry, long worked)
            {
                settled.Add(failEntry);
                what = char.ToUpperInvariant(what[0]) + what.Substring(1);
                string text = what + " failed" + (failed != Store.NoTime ? " at " + Fmt(failed) : "") + " and worked " + (worked != Store.NoTime ? "at " + Fmt(worked) : "later") + ".";
                foreach (StoryFact x in facts) if (x.Kind == "later" && x.Text.StartsWith(what + " failed", StringComparison.Ordinal)) return;
                StoryFact f = new StoryFact();
                f.Severity = FactSeverity.Info; f.Kind = "later"; f.Weight = 3; f.Time = worked; f.Entry = failEntry;
                f.Text = text;
                f.Short = what + " failed, then worked";
                f.Covers = new int[] { failEntry };
                facts.Add(f);
            }

            void RecoveredFacts(List<StoryFact> facts)
            {
                foreach (Turn x in turns.Values)
                {
                    if (!x.Ok || x.Fails.Count == 0) continue;
                    foreach (int e in x.Fails) settled.Add(e);
                    // A download job says nothing an admin needs; the content does.
                    if (x.What == "A content download") continue;
                    Note(facts, x.What, x.FailTime, x.Fails[0], x.OkTime);
                }
            }

            static ScriptRun LaterOk(List<ScriptRun> all, ScriptRun bad, Func<ScriptRun, string> idOf)
            {
                ScriptRun last = null;
                foreach (ScriptRun s in all) if (idOf(s) == idOf(bad) && s.Rank > bad.Rank) last = s;
                return last != null && last.Ok ? last : null;
            }

            // Every row of a finding is a failure that was settled: it is not told as a problem.
            bool AllRecovered(Finding fd)
            {
                if (fd.Capped || fd.Rows.Length == 0) return false;
                foreach (int e in fd.Rows) if (!settled.Contains(e)) return false;
                return true;
            }

            // ---------- errors that are not worth telling ----------

            static bool MsiGood(long code)
            {
                return code == 0 || code == 1641 || code == 3010;
            }

            // An installer log that ended well, with no failed action in it.
            bool MsiEndedWell(int src)
            {
                MsiState x = msi[src];
                return x != null && !x.HadFail && (x.Outcome == 1 || x.Code >= 0 && MsiGood(x.Code));
            }

            bool Settled(int entry)
            {
                return settled.Contains(entry) || MsiEndedWell(srcOf[entry]);
            }

            // Moves the first error past what was settled. False when no error is left.
            bool SkipSettledErrors()
            {
                if (!Settled(firstErr)) return true;
                int found = -1;
                errLines = 0;
                for (int o = 0; o < count; o++)
                {
                    int i = order != null && o < order.Length ? order[o] : o;
                    if (i < 0 || i >= st.Count || msg[i] == null || srcOf[i] >= nsrc || sev[i] != 3 && !DeltaSaysError(msg[i]) || Settled(i)) continue;
                    errLines++;
                    if (found < 0) { found = i; firstErrRank = o; firstErrTime = TimeOf(i); }
                }
                firstErr = found;
                return found >= 0;
            }

            // An installer run that stopped before it had a product line or a failed action: 1618, 1619, 1625 and the like.
            void MsiNoProduct(List<StoryFact> facts, int src, MsiState x)
            {
                long code = x.Code;
                if (code < 1601 || code > 1654 || code == 1602 || code == 1604 || code == 1641 || x.Action != null) return;
                // An install of an app that ended with the same code is told already.
                foreach (AppRun r in runs) if (r.HasExit && r.Exit == code) return;
                bool waits = code == 1618;
                bool never = waits || code == 1619 || code == 1620 || code == 1624 || code == 1625 || code == 1633 || code == 1639;
                StoryFact f = new StoryFact();
                f.Kind = "msirun"; f.Weight = 9; f.Time = x.Time; f.Entry = x.ExitEntry;
                f.Severity = waits ? FactSeverity.Warning : FactSeverity.Problem;
                f.Text = "The install " + (never ? "did not start" : "failed") + ": " + StoryText.ExitText(code) + " (" + st.Sources[src].Name + ").";
                f.Short = st.Sources[src].Name + (never ? " did not start (" : " failed (") + StoryText.CodeLabel(code) + ")";
                f.Why = ErrorAdvice.Next(StoryText.Convert(code), AdviceContext.Install) ?? "";
                f.Covers = new int[] { x.ExitEntry };
                facts.Add(f);
                StoryItem it = new StoryItem();
                it.Kind = "msi"; it.Src = src; it.Name = st.Sources[src].Name; it.FromRank = 0; it.ToRank = count; it.OutcomeEntry = x.ExitEntry;
                it.Severity = f.Severity; it.Outcome = (never ? "did not start: " : "failed with ") + StoryText.ExitText(code);
                items.Add(it);
            }

            void BuildProblems(Story story, List<StoryFact> facts)
            {
                story.Problems.Clear();
                story.Good = null;
                Dictionary<int, MsiVerdict> verdicts = new Dictionary<int, MsiVerdict>();
                for (int s = 0; s < nsrc; s++)
                {
                    if (!msiLog.Contains(s) && !(msi[s] != null && msi[s].Product != null)) continue;
                    MsiVerdict v = MsiLog.ScanRows(st, s, cancelled);
                    verdicts[s] = v;
                }
                HashSet<uint> clusterCodes = new HashSet<uint>();
                foreach (StoryFact f in facts)
                {
                    object tg;
                    if (tags.TryGetValue(f, out tg) && tg is ClusterTag) clusterCodes.Add(((ClusterTag)tg).Code);
                    if (tg is GroupTag) foreach (KeyValuePair<uint, Cluster> mk in ((GroupTag)tg).Members) clusterCodes.Add(mk.Key);
                }
                Dictionary<uint, List<DlErr>> pendingDl = new Dictionary<uint, List<DlErr>>();
                Dictionary<uint, int> chainLines = new Dictionary<uint, int>();

                List<Problem> list = new List<Problem>();
                List<string> goodPhrases = new List<string>();
                List<int> goodEv = new List<int>();
                StoryFact firstGood = null;
                List<KeyValuePair<Problem, ClusterTag>> clusterProbs = new List<KeyValuePair<Problem, ClusterTag>>();
                List<KeyValuePair<Problem, RestartTag>> restartProbs = new List<KeyValuePair<Problem, RestartTag>>();
                List<KeyValuePair<Problem, MsiTag>> msiProbs = new List<KeyValuePair<Problem, MsiTag>>();
                List<Problem> appProbs = new List<Problem>();
                Dictionary<Problem, KbState> kbProbs = new Dictionary<Problem, KbState>();

                foreach (StoryFact f in facts)
                {
                    object tag;
                    tags.TryGetValue(f, out tag);
                    if (f.Severity == FactSeverity.Good)
                    {
                        if (firstGood == null) firstGood = f;
                        GoodTag gt = tag as GoodTag;
                        string phrase = gt != null ? gt.Phrase : f.Text.TrimEnd('.');
                        if (!goodPhrases.Contains(phrase)) goodPhrases.Add(phrase);
                        if (f.Entry >= 0 && goodEv.Count < 20) goodEv.Add(f.Entry);
                        continue;
                    }
                    Problem p = null;
                    AppTag at = tag as AppTag;
                    TsTag tt = tag as TsTag;
                    KbTag kt = tag as KbTag;
                    ScriptTag st2 = tag as ScriptTag;
                    MsiTag mt = tag as MsiTag;
                    ClusterTag ct = tag as ClusterTag;
                    RestartTag rt = tag as RestartTag;
                    RunTag run = tag as RunTag;
                    if (at != null) { p = AppProblem(f, at, clusterCodes, pendingDl, chainLines); appProbs.Add(p); }
                    else if (tt != null) p = TsProblem(f, tt);
                    else if (kt != null) { p = KbProblem(f, kt); kbProbs[p] = kt.K; }
                    else if (st2 != null) p = ScriptProblem(f, st2.S);
                    else if (mt != null) { p = MsiProblem(f, mt, verdicts); msiProbs.Add(new KeyValuePair<Problem, MsiTag>(p, mt)); }
                    else p = GenericProblem(f, tag);
                    if (run != null)
                    {
                        p.Kind = "ts";
                        p.Status = run.Finished ? ProblemStatus.Good : ProblemStatus.Note;
                        p.Id = "tsrun|" + f.Entry.ToString(CultureInfo.InvariantCulture);
                        p.Meta = f.Text;
                    }
                    if (ct != null) clusterProbs.Add(new KeyValuePair<Problem, ClusterTag>(p, ct));
                    if (rt != null) restartProbs.Add(new KeyValuePair<Problem, RestartTag>(p, rt));
                    list.Add(p);
                }

                // An open installer log whose product is the app folds into the app's problem.
                HashSet<int> folded = new HashSet<int>();
                foreach (Problem p in appProbs) AttachOpenLogs(p, verdicts, folded);
                foreach (KeyValuePair<Problem, MsiTag> kv in msiProbs) if (folded.Contains(kv.Value.Src)) list.Remove(kv.Key);
                // A repeated error that the download chain already tells is not told twice.
                foreach (KeyValuePair<Problem, ClusterTag> kv in clusterProbs)
                {
                    int n;
                    if (chainLines.TryGetValue(kv.Value.Code, out n) && kv.Value.C.Count <= n) list.Remove(kv.Key);
                }
                // A restart that a failed update already tells is not told twice.
                foreach (KeyValuePair<Problem, RestartTag> kv in restartProbs)
                {
                    foreach (KeyValuePair<Problem, KbState> k in kbProbs)
                    {
                        if (k.Key.Status != ProblemStatus.RestartNeeded) continue;
                        if (kv.Value.Kb == null || kv.Value.Kb == k.Value.Kb) { list.Remove(kv.Key); break; }
                    }
                }
                // Download errors that are near a failed install but not proved to be its cause are problems of their own.
                foreach (KeyValuePair<uint, List<DlErr>> kv in pendingDl)
                {
                    if (clusterCodes.Contains(kv.Key)) continue;
                    list.Add(DownloadProblem(kv.Key, kv.Value));
                }
                EventProblems(list, appProbs);
                UniqueIds(list);

                // Real problems come before repeated codes, even when the codes are known errors.
                List<Problem> problems = new List<Problem>(), warnings = new List<Problem>(), notes = new List<Problem>(), repeated = new List<Problem>();
                foreach (Problem p in list)
                {
                    if (p.Severity == FactSeverity.Problem && p.Kind == "cluster") repeated.Add(p);
                    else if (p.Severity == FactSeverity.Problem) problems.Add(p);
                    else if (p.Severity == FactSeverity.Warning) warnings.Add(p);
                    else notes.Add(p);
                }
                // Within a severity the newest comes first, so what is old ranks below what is recent. Finished runs come last.
                NewestFirst(problems);
                NewestFirst(repeated);
                NewestFirst(warnings);
                NewestFirst(notes);
                MergeUpdates(problems);
                MergeUpdates(warnings);
                List<Problem> kept = new List<Problem>();
                foreach (Problem p in problems) if (kept.Count < MaxProblems) kept.Add(p);
                foreach (Problem p in repeated) if (kept.Count < MaxProblems) kept.Add(p);
                foreach (Problem p in warnings) if (kept.Count < MaxProblems) kept.Add(p);
                int noteCount = 0;
                foreach (Problem p in notes)
                {
                    if (p.Status == ProblemStatus.Note && p.Kind != "ts" && noteCount++ >= MaxNotes) continue;
                    kept.Add(p);
                }
                // With more than a month of logs, what is older than 30 days before the newest line says how old it is.
                if (first != Store.NoTime && last != Store.NoTime && last - first > 30 * TimeSpan.TicksPerDay)
                    foreach (Problem p in kept) p.Age = StoryText.Age(p.Last, last);
                story.Problems.AddRange(kept);
                EventLinks.Link(story);
                if (firstGood != null)
                {
                    Problem g = new Problem();
                    g.Id = "good";
                    g.Kind = "good";
                    g.Severity = FactSeverity.Good;
                    g.Status = ProblemStatus.Good;
                    g.Title = string.Join(" \u00B7 ", goodPhrases.ToArray());
                    g.Sentence = g.Title + ".";
                    g.First = firstGood.Time; g.Last = firstGood.Time;
                    foreach (int e in goodEv) g.Evidence.Add(e);
                    g.KeyEntry = firstGood.Entry;
                    g.Fact = firstGood;
                    story.Good = g;
                }
            }

            static void NewestFirst(List<Problem> list)
            {
                Dictionary<Problem, int> was = new Dictionary<Problem, int>();
                for (int i = 0; i < list.Count; i++) was[list[i]] = i;
                list.Sort(delegate (Problem a, Problem b)
                {
                    int c = (a.Status == ProblemStatus.Good ? 1 : 0).CompareTo(b.Status == ProblemStatus.Good ? 1 : 0);
                    if (c != 0) return c;
                    long ta = a.Last == Store.NoTime ? long.MinValue : a.Last, tb = b.Last == Store.NoTime ? long.MinValue : b.Last;
                    c = tb.CompareTo(ta);
                    return c != 0 ? c : was[a].CompareTo(was[b]);
                });
            }

            static bool SameUpdateRow(Problem a, Problem b)
            {
                return a.Kind == "update" && b.Kind == "update" && a.Id.StartsWith("update|", StringComparison.Ordinal) && b.Id.StartsWith("update|", StringComparison.Ordinal)
                    && a.Status == b.Status && a.Severity == b.Severity && a.HasCode && b.HasCode && a.Code == b.Code
                    && string.Join("\n", a.Checks.ToArray()) == string.Join("\n", b.Checks.ToArray());
            }

            // Updates in a row that failed with the same code and have the same advice are one row.
            static void MergeUpdates(List<Problem> list)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    Problem p = list[i];
                    List<string> names = new List<string>();
                    while (i + 1 < list.Count && SameUpdateRow(p, list[i + 1]))
                    {
                        Problem q = list[i + 1];
                        if (names.Count == 0) names.Add(p.Id.Substring(7));
                        names.Add(q.Id.Substring(7));
                        p.Attempts += q.Attempts;
                        if (q.First != Store.NoTime && (p.First == Store.NoTime || q.First < p.First)) p.First = q.First;
                        foreach (int e in q.Evidence) AddEv(p, e);
                        p.Ranges.AddRange(q.Ranges);
                        list.RemoveAt(i + 1);
                    }
                    if (names.Count == 0) continue;
                    p.Members = names.Count;
                    string n = names.Count.ToString(CultureInfo.InvariantCulture);
                    string all = names.Count <= 8 ? string.Join(", ", names.ToArray()) : string.Join(", ", names.GetRange(0, 8).ToArray()) + " and " + (names.Count - 8) + " more";
                    string code = StoryText.HresultText((uint)p.Code);
                    if (p.Status == ProblemStatus.Warning) p.Sentence = "An error was logged for " + n + " updates, " + code + ": " + all + ".";
                    else if (p.Status == ProblemStatus.Recovered) p.Sentence = n + " Windows updates installed after they failed with " + code + ": " + all + ".";
                    else p.Sentence = n + " Windows updates failed with " + code + ": " + all + ".";
                    p.Title = n + " Windows updates";
                    p.Meta = p.Sentence;
                }
            }

            static void UniqueIds(List<Problem> list)
            {
                Dictionary<string, int> seen = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (Problem p in list)
                {
                    int n;
                    seen.TryGetValue(p.Id, out n);
                    seen[p.Id] = n + 1;
                    if (n > 0) p.Id = p.Id + "#" + (n + 1).ToString(CultureInfo.InvariantCulture);
                }
            }

            // The problems that the facts did not need a tag for: a repeated error, a finding, the first error, a gap, a restart.
            Problem GenericProblem(StoryFact f, object tag)
            {
                Problem p = new Problem();
                p.Kind = f.Kind;
                p.Fact = f;
                p.Severity = f.Severity;
                p.Title = f.Short.Length > 0 ? f.Short : StoryText.Trim(f.Text, 80);
                p.Sentence = f.Text;
                string tm = f.Time == Store.NoTime ? "" : Fmt(f.Time);
                p.Sub = tm;
                p.Attempts = 1;
                p.First = f.Time; p.Last = f.Time;
                p.KeyEntry = f.Entry;
                AddEv(p, f.Entry);
                foreach (int e in f.Covers) AddEv(p, e);
                // What came just before and what a gap may mean are not things to check: they are told once, in Meta.
                if (f.Why.Length > 0 && f.Kind != "setup" && f.Kind != "first" && f.Kind != "gap") p.Checks.Add(f.Why);
                ClusterTag ct = tag as ClusterTag;
                GroupTag gt = tag as GroupTag;
                FindingTag ft = tag as FindingTag;
                RestartTag rt = tag as RestartTag;
                if (gt != null)
                {
                    p.Id = "group|" + f.Log;
                    p.Title = f.Short;
                    p.Status = ProblemStatus.Warning;
                    p.Members = gt.Members.Count;
                    p.Attempts = 0;
                    p.First = Store.NoTime; p.Last = Store.NoTime;
                    List<KeyValuePair<uint, Cluster>> ordered = new List<KeyValuePair<uint, Cluster>>(gt.Members);
                    ordered.Sort(delegate (KeyValuePair<uint, Cluster> a, KeyValuePair<uint, Cluster> b)
                    {
                        int c = b.Value.Count.CompareTo(a.Value.Count);
                        return c != 0 ? c : a.Key.CompareTo(b.Key);
                    });
                    foreach (KeyValuePair<uint, Cluster> mk in ordered)
                    {
                        Cluster c = mk.Value;
                        p.Attempts += c.Count;
                        if (c.First != Store.NoTime && (p.First == Store.NoTime || c.First < p.First)) p.First = c.First;
                        if (c.Last != Store.NoTime && (p.Last == Store.NoTime || c.Last > p.Last)) p.Last = c.Last;
                        p.Codes.Add(HexLabel(mk.Key));
                        string lab = HexLabel(mk.Key), sentence = lab;
                        foreach (StoryFact x in gt.Facts) if (x.Short.StartsWith(lab, StringComparison.Ordinal)) { sentence = x.Text; break; }
                        p.Parts.Add(lab + "|" + sentence);
                    }
                    p.Sub = Join(StoryText.Times(p.Attempts), tm);
                    p.Meta = f.Text;
                }
                else if (ct != null)
                {
                    p.Id = "code|" + HexLabel(ct.Code);
                    p.Title = HexLabel(ct.Code) + " " + StoryText.Times(ct.C.Count);
                    p.HasCode = true; p.Code = ct.Code; p.CodeText = HexLabel(ct.Code);
                    p.Status = f.Severity == FactSeverity.Problem ? ProblemStatus.Failed : ProblemStatus.Warning;
                    p.Attempts = ct.C.Count;
                    p.First = ct.C.First; p.Last = ct.C.Last;
                    p.Sub = Join(StoryText.Times(ct.C.Count), tm);
                    p.Meta = f.Text;
                    foreach (int e in ct.C.Samples) AddEv(p, e);
                    if (!StoryText.Known(ct.Code)) p.Fallback = "Not in LogVice's tables.";
                }
                else if (ft != null)
                {
                    p.Id = "finding|" + ft.Rule;
                    p.Status = f.Severity == FactSeverity.Problem ? ProblemStatus.Failed : f.Severity == FactSeverity.Warning ? ProblemStatus.Warning : ProblemStatus.Note;
                    p.Meta = tm;
                }
                else if (f.Kind == "setup") { p.Id = "setup|errors"; p.Status = ProblemStatus.Warning; p.Fallback = f.Why; p.Meta = Join(tm, f.Why); }
                else if (f.Kind == "cbsnote") { p.Id = "cbsnote"; p.Status = ProblemStatus.Note; p.Meta = f.Text; }
                else if (f.Kind == "first") { p.Id = "first"; p.Status = f.Severity == FactSeverity.Warning ? ProblemStatus.Warning : ProblemStatus.Note; p.Meta = f.Why; }
                else if (f.Kind == "gap") { p.Id = "gap"; p.Status = ProblemStatus.Note; p.Meta = f.Why; }
                else
                {
                    p.Id = f.Kind + "|" + p.Title;
                    p.Status = f.Severity == FactSeverity.Problem ? ProblemStatus.Failed : f.Severity == FactSeverity.Warning ? (f.Kind == "restart" ? ProblemStatus.RestartNeeded : ProblemStatus.Warning) : ProblemStatus.Note;
                    p.Meta = tm;
                }
                if (rt != null)
                {
                    p.Id = "restart|" + (rt.Kb ?? "update");
                    p.Status = ProblemStatus.RestartNeeded;
                    p.Title = "A restart is needed";
                    p.Meta = Join(tm, "Servicing finishes the update during the restart");
                }
                return p;
            }

            // ---------- apps ----------

            List<DlErr> LinkedDownloads(AppRun fin, List<AppRun> l)
            {
                List<DlErr> linked = new List<DlErr>();
                if (fin.HasExit) return linked;
                foreach (DlErr d in fin.Dl) if (!linked.Contains(d)) linked.Add(d);
                long from = fin.Start != Store.NoTime ? fin.Start : Store.NoTime;
                long to = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                foreach (DlErr d in dls)
                {
                    if (linked.Contains(d) || d.Time == Store.NoTime || from == Store.NoTime || to == Store.NoTime) continue;
                    if (fin.Ime && d.AppId.Length > 0 && d.AppId == fin.Key && d.Time >= from - 5 * TimeSpan.TicksPerMinute && d.Time <= to + 2 * TimeSpan.TicksPerMinute) linked.Add(d);
                    else if (!fin.Ime && d.ContentId.Length > 0 && fin.ContentIds.Contains(d.ContentId) && d.Time >= from - 2 * TimeSpan.TicksPerHour && d.Time <= to) linked.Add(d);
                }
                linked.Sort(delegate (DlErr a, DlErr b) { return a.Rank.CompareTo(b.Rank); });
                return linked;
            }

            Problem AppProblem(StoryFact f, AppTag t, HashSet<uint> clusterCodes, Dictionary<uint, List<DlErr>> pendingDl, Dictionary<uint, int> chainLines)
            {
                AppRun fin = t.Fin;
                List<AppRun> l = t.L;
                Problem p = new Problem();
                p.Kind = "app";
                p.Fact = f;
                p.Severity = f.Severity;
                p.App = fin.Name;
                p.Title = fin.Name;
                string ident = fin.Name.ToLowerInvariant();
                foreach (AppRun r in l) if (r.Ime) { ident = r.Key; break; }
                p.Id = "app|" + fin.Verb + "|" + ident;
                p.Attempts = l.Count;
                p.First = l[0].Start != Store.NoTime ? l[0].Start : l[0].Finish;
                p.Last = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                p.KeyEntry = f.Entry;
                foreach (AppRun r in l)
                {
                    ProblemTry pt = new ProblemTry();
                    pt.Start = r.Start; pt.Finish = r.Finish != Store.NoTime ? r.Finish : r.Start; pt.Command = r.Cmd; pt.Failed = Bad(r.Outcome) || r.Outcome == Outcome_Retry;
                    p.Tries.Add(pt);
                    ProblemRange pr = new ProblemRange();
                    pr.Src = r.Src; pr.FromRank = r.StartRank; pr.ToRank = Math.Max(r.EndRank, r.StartRank);
                    p.Ranges.Add(pr);
                    foreach (int e in r.Evid) AddEv(p, e);
                }
                AddEv(p, f.Entry);
                for (int k = l.Count - 1; k >= 0; k--) if (l[k].Cmd.Length > 0) { p.Command = Short300(l[k].Cmd); break; }
                string last = p.Last == Store.NoTime ? "" : Fmt(p.Last);
                string lastShort = last;
                string codeText = "";
                if (fin.HasExit && !GoodExit(fin.Exit))
                {
                    p.HasCode = true; p.Code = fin.Exit; p.CodeText = StoryText.CodeLabel(fin.Exit);
                    codeText = StoryText.ExitText(fin.Exit);
                }
                else if (fin.ReportCode != 0 && t.Mode == "failed")
                {
                    p.HasCode = true; p.Code = fin.ReportCode; p.CodeText = HexLabel(fin.ReportCode);
                    codeText = StoryText.HresultText(fin.ReportCode);
                }
                string verbWord = fin.Verb == "remove" ? "removal" : "install";
                switch (t.Mode)
                {
                    case "failed":
                        {
                            bool detect = fin.Outcome == Outcome_NotDetected || fin.Outcome == Outcome_StillThere;
                            p.Status = fin.Outcome == Outcome_NotDetected ? ProblemStatus.NotDetected : fin.Outcome == Outcome_StillThere ? ProblemStatus.StillThere : ProblemStatus.Failed;
                            if (fin.Outcome == Outcome_NotDetected) p.Sentence = fin.Name + " installed, but was not detected afterwards.";
                            else if (fin.Outcome == Outcome_StillThere) p.Sentence = "The removal of " + fin.Name + " ended, but the app was still detected afterwards.";
                            else p.Sentence = fin.Verb == "remove" ? fin.Name + " could not be removed." : fin.Name + " failed to install.";
                            string sub0 = fin.Outcome == Outcome_NotDetected ? "installed, not detected" : fin.Outcome == Outcome_StillThere ? "removed, still detected" : p.HasCode ? p.CodeText : "failed";
                            p.Sub = Join(sub0, l.Count > 1 ? l.Count.ToString(CultureInfo.InvariantCulture) + " attempts" : "", lastShort);
                            p.Meta = Join(Attempts(l.Count, last), codeText);
                            FillRule(p, fin);
                            if (detect) DetectCause(p, fin);
                            else if (!ChainCause(p, f, fin, l, clusterCodes, pendingDl, chainLines))
                            {
                                if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                            }
                            if (p.Cause == null && !detect && p.Fallback.Length == 0) p.Fallback = FallbackInstaller;
                            LoggedAlready(p);
                            break;
                        }
                    case "retry":
                        p.Status = ProblemStatus.Retrying;
                        p.Sentence = fin.Name + " could not start because another installation was in progress. The client tries again later.";
                        p.Sub = Join(p.HasCode ? p.CodeText : "waiting", l.Count > 1 ? l.Count.ToString(CultureInfo.InvariantCulture) + " tries" : "", lastShort);
                        p.Meta = Join(Attempts(l.Count, last), codeText);
                        if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                        break;
                    case "recovered":
                        p.Status = ProblemStatus.Recovered;
                        p.Sentence = fin.Name + (fin.Outcome == Outcome_Removed ? " was removed" : " installed") + " on attempt " + l.Count.ToString(CultureInfo.InvariantCulture) + ".";
                        p.Sub = Join("needed " + l.Count.ToString(CultureInfo.InvariantCulture) + " attempts", lastShort);
                        p.Meta = f.Text;
                        if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                        break;
                    case "found":
                        p.Status = ProblemStatus.Recovered;
                        p.Sentence = fin.Name + " failed, but a later check found the app installed.";
                        p.Sub = Join("found installed later", lastShort);
                        p.Meta = f.Text;
                        if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                        break;
                    default:
                        p.Status = ProblemStatus.RestartNeeded;
                        p.Sentence = fin.Name + " installed, and a restart is needed to finish.";
                        p.Sub = Join("restart needed", lastShort);
                        p.Meta = f.Text;
                        if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                        break;
                }
                if (verbWord.Length == 0) p.Meta = p.Meta + "";
                return p;
            }

            // "Add /l*v to the command" is no help when the command already writes a verbose log: point at that log.
            static void LoggedAlready(Problem p)
            {
                string arg = "";
                for (int i = p.Tries.Count - 1; i >= 0 && arg.Length == 0; i--) arg = MsiMatch.LogArg(p.Tries[i].Command);
                if (arg.Length == 0) return;
                for (int i = 0; i < p.Checks.Count; i++)
                    if (p.Checks[i].IndexOf("Add /l*v", StringComparison.OrdinalIgnoreCase) >= 0)
                        p.Checks[i] = "Open the MSI log that the command writes, " + MsiMatch.Leaf(arg) + ", and look for \"Return value 3\": the lines above it say why.";
            }

            // The rule that Intune checked the app with, in words, from the policy line or from AppDiscovery.log.
            void FillRule(Problem p, AppRun fin)
            {
                List<DetectionRule> rl;
                if (fin.Ime && rules.TryGetValue(fin.Key, out rl))
                {
                    string d = Detection.Describe(rl);
                    if (d.Length > 0) p.Rule = "Detection rule: " + d;
                    p.RuleProductCode = Detection.ProductCode(rl);
                }
                if (p.RuleProductCode.Length > 0 || fin.Start == Store.NoTime) return;
                long to = fin.Finish != Store.NoTime ? fin.Finish : fin.Start;
                // AppDiscovery.log does not say which app a product code line is for. Only when one product code was looked for
                // in the time of the run is it this app's; with two or more it could be another app's, so none is taken.
                string code = null;
                foreach (DiscHit d in discs)
                {
                    if (d.Time == Store.NoTime) continue;
                    if (d.Time < fin.Start - TimeSpan.TicksPerMinute || d.Time > to + 2 * TimeSpan.TicksPerMinute) continue;
                    if (code != null && !string.Equals(code, d.Code, StringComparison.OrdinalIgnoreCase)) return;
                    code = d.Code;
                    if (d.Found) return;
                }
                if (code != null) p.RuleProductCode = code;
            }

            // Installed, but not detected: only when the installer itself said success is the rule the cause.
            void DetectCause(Problem p, AppRun fin)
            {
                string nd = fin.Ime ? "detection rule" : "detection method";
                FindingRule fr = FindingRules.Find(fin.Ime ? "ime-detect" : "detect-after-install");
                if (fr != null) foreach (string s in fr.Next) if (p.Checks.Count < 3) p.Checks.Add(s);
                if (!fin.HasExit || !(fin.Exit == 0 || fin.Exit == 1707)) return;
                Cause k = new Cause();
                k.Rule = "detect-rule";
                k.Certain = true;
                k.Text = "The installer ended with " + fin.Exit.ToString(CultureInfo.InvariantCulture) + " (success), but the " + nd + " did not find the app: the " + (fin.Ime ? "rule" : "method") + " does not match what the installer wrote.";
                k.Entry = fin.DetectEntry >= 0 ? fin.DetectEntry : -1;
                if (k.Entry >= 0) k.LogText = Short300(msg[k.Entry]);
                p.Cause = k;
                if (k.Entry >= 0) AddEv(p, k.Entry);
            }

            // Download failed first: proved by the same app id (Intune) or the same content id (ConfigMgr), and the installer never ran.
            bool ChainCause(Problem p, StoryFact f, AppRun fin, List<AppRun> l, HashSet<uint> clusterCodes, Dictionary<uint, List<DlErr>> pendingDl, Dictionary<uint, int> chainLines)
            {
                List<DlErr> all = LinkedDownloads(fin, l);
                // A DNS timeout event is evidence that goes with the download errors; it is not a download attempt.
                List<DlErr> linked = new List<DlErr>();
                DlErr dnsHit = null;
                foreach (DlErr d in all) { if (d.Dns.Length > 0) { if (dnsHit == null) dnsHit = d; } else linked.Add(d); }
                if (linked.Count > 0)
                {
                    uint code = 0;
                    bool has = false;
                    foreach (DlErr d in linked) if (d.HasCode) { code = d.Code; has = true; }
                    DlErr lastDl = linked[linked.Count - 1];
                    foreach (DlErr d in linked)
                    {
                        AddEv(p, d.Entry);
                        if (has && d.HasCode && d.Code == code && d.Sev >= 2)
                        {
                            int n;
                            chainLines.TryGetValue(code, out n);
                            chainLines[code] = n + 1;
                        }
                    }
                    foreach (DlErr d in all) if (d.Dns.Length > 0) AddEv(p, d.Entry);
                    string when = lastDl.Time == Store.NoTime ? "" : Fmt(lastDl.Time);
                    p.Sentence = p.Sentence + " The download failed first.";
                    p.Sub = Join("download failed \u2192 " + (fin.Verb == "remove" ? "removal" : "install"), when);
                    p.Meta = Join(StoryText.Plural(linked.Count, "download attempt", "download attempts") + (when.Length > 0 ? ", last at " + when : ""), has ? StoryText.HresultText(code) : "");
                    Cause k = new Cause();
                    k.Rule = "download-chain";
                    k.Certain = true;
                    k.Text = "The content could not be downloaded (" + (has ? HexLabel(code) + ", " : "") + StoryText.Times(linked.Count) + "), so the install could not run." + (dnsHit != null ? " Windows also logged that resolving the name " + dnsHit.Dns + " timed out (DNS Client event 1014)." : "");
                    k.Entry = lastDl.Entry;
                    k.LogText = Short300(msg[lastDl.Entry]);
                    p.Cause = k;
                    p.KeyEntry = lastDl.Entry;
                    p.Checks.Add("Check DNS and the network connection of the device.");
                    p.Checks.Add("Check the proxy and the firewall for the download address.");
                    p.Checks.Add("Check the Delivery Optimization settings.");
                    return true;
                }
                // Not proved: say what was seen before, and leave the cause open.
                if (fin.Start != Store.NoTime)
                {
                    DlErr near = null;
                    foreach (DlErr d in dls)
                    {
                        if (d.Dns.Length > 0 || d.Time == Store.NoTime || d.Time >= fin.Start || d.Time < fin.Start - 10 * TimeSpan.TicksPerMinute) continue;
                        if (near == null || d.Time > near.Time) near = d;
                    }
                    if (near != null)
                    {
                        long mins = (fin.Start - near.Time) / TimeSpan.TicksPerMinute;
                        p.Also = "Also: a download error happened " + (mins < 1 ? "just" : mins.ToString(CultureInfo.InvariantCulture) + " min") + " before" + (near.HasCode ? " (" + HexLabel(near.Code) + ")" : "") + ".";
                        uint c = near.HasCode ? near.Code : 0;
                        if (near.HasCode && clusterCodes.Contains(c)) p.Related.Add("code|" + HexLabel(c));
                        else
                        {
                            List<DlErr> pl;
                            if (!pendingDl.TryGetValue(c, out pl)) { pl = new List<DlErr>(); pendingDl[c] = pl; }
                            foreach (DlErr d in dls) if (d.Dns.Length == 0 && d.HasCode == near.HasCode && d.Code == c && !pl.Contains(d)) pl.Add(d);
                            p.Related.Add("download|" + (near.HasCode ? HexLabel(c) : "words"));
                        }
                    }
                }
                return false;
            }

            Problem DownloadProblem(uint code, List<DlErr> errs)
            {
                bool has = code != 0;
                Problem p = new Problem();
                p.Kind = "download";
                p.Id = "download|" + (has ? HexLabel(code) : "words");
                p.Severity = FactSeverity.Warning;
                p.Status = ProblemStatus.Warning;
                p.Title = has ? "Download error " + HexLabel(code) : "Download errors";
                p.Attempts = errs.Count;
                long first = Store.NoTime, lastT = Store.NoTime;
                foreach (DlErr d in errs)
                {
                    AddEv(p, d.Entry);
                    if (d.Time == Store.NoTime) continue;
                    if (first == Store.NoTime || d.Time < first) first = d.Time;
                    if (lastT == Store.NoTime || d.Time > lastT) lastT = d.Time;
                }
                p.First = first; p.Last = lastT;
                p.KeyEntry = errs.Count > 0 ? errs[0].Entry : -1;
                p.Sentence = (has ? "A download failed with " + StoryText.HresultText(code) : "A download failed") + ", " + StoryText.Times(errs.Count) + ".";
                p.Sub = Join(StoryText.Times(errs.Count), lastT == Store.NoTime ? "" : Fmt(lastT));
                p.Meta = p.Sentence;
                if (has)
                {
                    p.HasCode = true; p.Code = code; p.CodeText = HexLabel(code);
                    string next = ErrorAdvice.Next(code, AdviceContext.Install);
                    if (!string.IsNullOrEmpty(next)) p.Checks.Add(next);
                    else if (!StoryText.Known(code)) p.Fallback = "LogVice does not know this code. Search it with Lookup.";
                }
                return p;
            }

            // ---------- task sequence ----------

            Problem TsProblem(StoryFact f, TsTag t)
            {
                TsState x = t.X;
                TsFail fl = t.Fail;
                string log = st.Sources[t.Src].Name ?? "";
                // A step that is not set to continue on error went on all the same.
                bool set = fl != null && fl.Continued;
                Problem p = new Problem();
                p.Kind = "ts";
                p.Fact = f;
                p.Severity = f.Severity;
                p.Attempts = 1;
                uint code = 0;
                bool known = false;
                if (fl != null && fl.HasCode) { code = fl.Code; known = true; }
                else if (!t.Warn && x.EndCode != 0) { code = StoryText.Convert(x.EndCode); known = true; }
                string step = fl != null ? fl.Step : x.Step;
                if (known) { p.HasCode = true; p.Code = code; p.CodeText = code >= 0x10000 ? HexLabel(code) : code.ToString(CultureInfo.InvariantCulture); }
                long when = fl != null ? fl.Time : x.EndTime;
                p.Last = when; p.First = fl != null && fl.StepStart != Store.NoTime ? fl.StepStart : when;
                p.KeyEntry = f.Entry;
                AddEv(p, f.Entry);
                string at = when == Store.NoTime ? "" : "at " + Fmt(when);
                string codeText = known ? TsCodeText(code) : "";
                if (t.Warn)
                {
                    p.Id = "step|" + step;
                    p.Status = ProblemStatus.Warning;
                    p.Title = "Step '" + step + "' failed";
                    p.Sentence = "Task sequence step '" + step + "' failed, and the task sequence went on.";
                    p.Sub = Join(known ? p.CodeText : "", when == Store.NoTime ? "" : Fmt(when));
                    p.Meta = Join(at, codeText, set ? "the step is set to continue on error" : "later steps ran");
                    if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                }
                else
                {
                    p.Id = "ts|" + log;
                    p.Status = ProblemStatus.Failed;
                    p.Title = "Task sequence failed";
                    p.Sentence = "The task sequence failed" + (step != null ? " at step '" + step + "'." : ".");
                    p.Sub = Join(step != null ? "step '" + step + "'" : "", known ? p.CodeText : "", when == Store.NoTime ? "" : Fmt(when));
                    string ran = x.First != Store.NoTime && when != Store.NoTime && when > x.First ? "ran for " + StoryText.Duration(when - x.First) : "";
                    string worked = x.LastOk != null ? "last step that worked: '" + x.LastOk + "'" : "";
                    p.Meta = Join(at, codeText, ran, worked);
                    if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                }
                if (fl != null)
                {
                    p.Command = Short300(fl.Cmd);
                    foreach (string line in fl.Lines) p.Lines.Add(line);
                    foreach (int e in fl.LineEntries) AddEv(p, e);
                    int from = fl.StepRank >= 0 ? fl.StepRank : Math.Max(0, fl.Rank - 9);
                    ProblemRange pr = new ProblemRange();
                    pr.Src = t.Src; pr.FromRank = from; pr.ToRank = fl.Rank;
                    p.Ranges.Add(pr);
                    ProblemTry pt = new ProblemTry();
                    pt.Start = fl.StepStart != Store.NoTime ? fl.StepStart : x.First; pt.Finish = fl.Time; pt.Command = fl.Cmd; pt.Failed = true;
                    p.Tries.Add(pt);
                    if (step != null)
                    {
                        Cause k = new Cause();
                        k.Rule = "ts-step";
                        k.Certain = false;
                        k.Text = "The step '" + step + "' failed" + (known ? " with " + codeText : "") + (when == Store.NoTime ? "" : " " + at) + ".";
                        k.Entry = fl.Entry;
                        k.LogText = Short300(msg[fl.Entry]);
                        p.Cause = k;
                    }
                }
                return p;
            }

            // ---------- updates ----------

            Problem KbProblem(StoryFact f, KbTag t)
            {
                KbState k = t.K;
                Problem p = new Problem();
                p.Kind = "update";
                p.Fact = f;
                p.Severity = f.Severity;
                p.Id = "update|" + k.Kb;
                p.Title = "Windows update " + k.Kb;
                int attempts = 0;
                long prev = Store.NoTime;
                foreach (long ft in k.FailTimes)
                {
                    if (prev == Store.NoTime || ft == Store.NoTime || ft - prev > 2 * TimeSpan.TicksPerMinute) attempts++;
                    if (ft != Store.NoTime) prev = ft;
                }
                int starts = 0;
                long prevStart = Store.NoTime;
                foreach (long stt in k.StartTimes)
                {
                    if (prevStart == Store.NoTime || stt == Store.NoTime || stt - prevStart > 2 * TimeSpan.TicksPerMinute) starts++;
                    if (stt != Store.NoTime) prevStart = stt;
                }
                if (starts > attempts) attempts = starts;
                if (attempts == 0) attempts = 1;
                p.Attempts = attempts;
                if (k.Fails == 0)
                {
                    // An error that names the update, and no line that says the update failed.
                    p.Status = ProblemStatus.Warning;
                    p.Attempts = k.Notes;
                    p.First = k.LastNoteTime; p.Last = k.LastNoteTime; p.KeyEntry = k.NoteEntry;
                    p.HasCode = true; p.Code = k.NoteCode; p.CodeText = HexLabel(k.NoteCode);
                    foreach (int e in k.NoteEntries) AddEv(p, e);
                    p.Sentence = f.Text;
                    p.Sub = Join(p.CodeText, k.LastNoteTime == Store.NoTime ? "" : Fmt(k.LastNoteTime));
                    p.Meta = f.Text;
                    ProblemRange nr = new ProblemRange();
                    nr.Src = k.Src; nr.FromRank = Math.Max(0, k.Rank0); nr.ToRank = Math.Max(k.Rank0, k.Rank1);
                    p.Ranges.Add(nr);
                    if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                    p.Fallback = "The logs do not say that the update failed.";
                    return p;
                }
                p.First = k.FailTime;
                p.Last = t.Recovered ? k.OkTime : k.LastFailTime;
                p.KeyEntry = f.Entry;
                p.HasCode = true; p.Code = k.FailCode; p.CodeText = HexLabel(k.FailCode);
                foreach (int e in k.FailEntries) AddEv(p, e);
                AddEv(p, k.OkEntry);
                AddEv(p, f.Entry);
                ProblemRange pr = new ProblemRange();
                pr.Src = k.Src; pr.FromRank = Math.Max(0, k.Rank0); pr.ToRank = Math.Max(k.Rank0, k.Rank1);
                p.Ranges.Add(pr);
                foreach (int[] o in k.Others)
                {
                    ProblemRange po = new ProblemRange();
                    po.Src = o[0]; po.FromRank = Math.Max(0, o[1]); po.ToRank = Math.Max(po.FromRank, o[2]);
                    p.Ranges.Add(po);
                }
                bool pending = rebootAsked >= 0 && (lastBoot == Store.NoTime || rebootAskedTime == Store.NoTime || lastBoot < rebootAskedTime) && rebootKb == k.Kb;
                string last = p.Last == Store.NoTime ? "" : Fmt(p.Last);
                if (t.Recovered)
                {
                    p.Status = ProblemStatus.Recovered;
                    p.Sentence = "Windows update " + k.Kb + " installed after it failed with " + StoryText.HresultText(k.FailCode) + ".";
                    p.Sub = Join(HexLabel(k.FailCode), "needed another try", last);
                    p.Meta = f.Text;
                    if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                    return p;
                }
                p.Status = pending ? ProblemStatus.RestartNeeded : ProblemStatus.Failed;
                p.Sentence = "Windows update " + k.Kb + " failed with " + StoryText.HresultText(k.FailCode) + ".";
                p.Sub = Join(HexLabel(k.FailCode), attempts > 1 ? attempts.ToString(CultureInfo.InvariantCulture) + " attempts" : "", pending ? "restart pending" : last);
                p.Meta = Join(Attempts(attempts, last), StoryText.HresultText(k.FailCode), pending ? "a restart is pending" : "");
                if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                if (pending) p.Checks.Add("Restart the device, then run the update again.");
                string log = k.FailEntry >= 0 ? st.Sources[srcOf[k.FailEntry]].Name : null;
                p.Fallback = string.IsNullOrEmpty(log) ? FallbackUpdate : FallbackUpdate.Replace("CBS.log", log);
                return p;
            }

            // ---------- scripts ----------

            Problem ScriptProblem(StoryFact f, ScriptRun s)
            {
                Problem p = new Problem();
                p.Kind = "script";
                p.Fact = f;
                p.Severity = f.Severity;
                string name = s.Name.StartsWith("A ", StringComparison.Ordinal) ? "A remediation script" : s.Name;
                p.Id = "script|" + name;
                p.Title = name;
                p.Status = ProblemStatus.Failed;
                p.Attempts = 1;
                p.First = s.Time; p.Last = s.Time;
                p.HasCode = true; p.Code = s.Code; p.CodeText = StoryText.CodeLabel(s.Code);
                p.Sentence = (name.StartsWith("A ", StringComparison.Ordinal) ? name : "Script " + name) + " failed with exit code " + p.CodeText + " (the script's own code).";
                p.Sub = Join(p.CodeText, s.Time == Store.NoTime ? "" : Fmt(s.Time));
                p.Meta = Join(s.Time == Store.NoTime ? "" : "at " + Fmt(s.Time), "exit code " + p.CodeText + " (the script's own code)");
                p.KeyEntry = s.Entry;
                AddEv(p, s.Entry);
                ProblemRange pr = new ProblemRange();
                pr.Src = s.Src; pr.FromRank = Math.Max(0, s.Rank - 6); pr.ToRank = s.Rank;
                p.Ranges.Add(pr);
                if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                p.Fallback = FallbackScript;
                return p;
            }

            // ---------- Windows Installer logs ----------

            Problem MsiProblem(StoryFact f, MsiTag t, Dictionary<int, MsiVerdict> verdicts)
            {
                MsiState x = t.X;
                LogSource ls = st.Sources[t.Src];
                string leaf = MsiMatch.Leaf(ls.Path);
                Problem p = new Problem();
                p.Kind = "msi";
                p.Fact = f;
                p.Severity = f.Severity;
                p.Id = "msi|" + leaf;
                p.Title = x.Product;
                p.App = x.Product;
                p.Status = ProblemStatus.Failed;
                p.Attempts = 1;
                p.First = x.Time; p.Last = x.Time;
                p.Sentence = "The " + (x.Removal ? "removal" : "install") + " of " + x.Product + " failed.";
                string codeText = x.Code >= 0 ? StoryText.ExitText(x.Code) : "";
                if (x.Code >= 0) { p.HasCode = true; p.Code = x.Code; p.CodeText = StoryText.CodeLabel(x.Code); }
                p.Sub = Join(p.HasCode ? p.CodeText : "MSI failed", leaf);
                p.Meta = Join("in " + leaf, codeText);
                p.KeyEntry = f.Entry;
                AddEv(p, f.Entry);
                ProblemRange pr = new ProblemRange();
                pr.Src = t.Src; pr.FromRank = Math.Max(0, x.Rank0); pr.ToRank = Math.Max(x.Rank0, x.Rank1);
                p.Ranges.Add(pr);
                RelatedLog log = new RelatedLog();
                log.Path = ls.Path; log.Open = true; log.Why = "it is open";
                p.Log = log;
                MsiVerdict v;
                if (verdicts.TryGetValue(t.Src, out v) && (v.Hit != null || v.Failed))
                {
                    RelatedLogs.Apply(p, ls.Path, true, "open", v);
                    p.Log = log;
                    if (p.Cause != null && p.Cause.Entry >= 0) { p.KeyEntry = p.Cause.Entry; AddEv(p, p.Cause.Entry); }
                    if (v.Failed && v.FailTag >= 0) AddEv(p, v.FailTag);
                }
                else
                {
                    if (!string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                    p.Fallback = FallbackInstaller;
                }
                if (p.Checks.Count == 0 && !string.IsNullOrEmpty(f.Why)) p.Checks.Add(f.Why);
                return p;
            }

            // An installer log that is open and belongs to the failed install: its cause becomes the app's cause.
            void AttachOpenLogs(Problem p, Dictionary<int, MsiVerdict> verdicts, HashSet<int> folded)
            {
                if (p.Status != ProblemStatus.Failed && p.Status != ProblemStatus.NotDetected) return;
                if (p.Status == ProblemStatus.Failed && p.Cause != null && p.Cause.Certain) return;
                foreach (KeyValuePair<int, MsiVerdict> kv in verdicts)
                {
                    MsiVerdict v = kv.Value;
                    if (!v.IsMsi && !v.Failed) continue;
                    LogSource ls = st.Sources[kv.Key];
                    bool amb;
                    long when = MsiLog.ParseStart(v.StartText, out amb);
                    string how = "";
                    for (int i = p.Tries.Count - 1; i >= 0 && how.Length == 0; i--) how = MsiMatch.Matches(p.Tries[i], p.App, ls.Path, false, v, when);
                    if (how.Length == 0) continue;
                    ProblemStatus keep = p.Status;
                    Cause before = p.Cause;
                    RelatedLogs.Apply(p, ls.Path, true, how, v);
                    folded.Add(kv.Key);
                    if (p.Cause != null && p.Cause != before && p.Cause.Entry >= 0)
                    {
                        AddEv(p, p.Cause.Entry);
                        p.KeyEntry = p.Cause.Entry;
                        int rk = p.Cause.Entry < st.Rank.Length ? st.Rank[p.Cause.Entry] : -1;
                        if (rk >= 0)
                        {
                            ProblemRange pr = new ProblemRange();
                            pr.Src = kv.Key; pr.FromRank = Math.Max(0, rk - 10);
                            int endRank = v.FailTag >= 0 && v.FailTag < st.Rank.Length ? st.Rank[v.FailTag] : rk;
                            pr.ToRank = Math.Max(rk, endRank) + 3;
                            p.Ranges.Add(pr);
                        }
                    }
                    p.Status = keep;
                    if (p.Log != null && p.Log.Why.Length > 0 && how.Length > 0) p.Log.Why = p.Log.Why + " (open)";
                    break;
                }
            }
        }
    }
}
