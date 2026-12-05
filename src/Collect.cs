namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.IO.Compression;
    using System.Text;
    using System.Text.RegularExpressions;

    // One group of logs the user can collect.
    public sealed class CollectKind
    {
        public string Id, Title, What, Top;
        // Only on this PC: the report needs a tool that runs here.
        public bool ThisPcOnly;
    }

    // Where the folders are, on this PC or on another computer through its admin shares.
    public sealed class CollectRoots
    {
        public string WinDir, DataDir, SystemDrive;
        public string Computer;
        public bool Remote;

        public static CollectRoots ForThisPc()
        {
            CollectRoots r = new CollectRoots();
            r.WinDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            r.DataDir = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            string drive = null;
            try { if (!string.IsNullOrEmpty(r.WinDir)) drive = Path.GetPathRoot(r.WinDir); } catch (Exception) { }
            if (string.IsNullOrEmpty(drive)) drive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").TrimEnd('\\') + "\\";
            r.SystemDrive = drive;
            r.Computer = Environment.MachineName;
            return r;
        }

        public static CollectRoots ForComputer(string computer)
        {
            string pc = RemoteLogin.PathHost(computer);
            CollectRoots r = new CollectRoots();
            r.Remote = true;
            r.Computer = RemoteLogin.Host(computer);
            r.WinDir = @"\\" + pc + @"\admin$";
            r.SystemDrive = @"\\" + pc + @"\C$\";
            r.DataDir = @"\\" + pc + @"\C$\ProgramData";
            return r;
        }
    }

    // A folder of a kind: where it is, the folder it gets inside the top folder of the zip, and which files.
    public sealed class CollectFolder
    {
        public string Path, Sub, Pattern;
        public bool Recurse;
    }

    // One file to put in the zip.
    public sealed class CollectFile
    {
        public string Kind, Path, Entry;
        public long Size;
        public DateTime Modified;
        // An event log: exported on this PC, copied from the other computer.
        public string Channel;
    }

    public sealed class CollectSkip
    {
        public string Kind, What, Reason;

        public CollectSkip(string kind, string what, string reason)
        {
            Kind = kind;
            What = what;
            Reason = reason;
        }
    }

    // What was chosen, found and left out.
    public sealed class CollectPlan
    {
        public List<CollectFile> Files = new List<CollectFile>();
        public List<CollectSkip> Skipped = new List<CollectSkip>();
        public bool Denied;
        // The kinds that need a tool run on this PC and are in the plan, in order.
        public List<string> Reports = new List<string>();
    }

    public sealed class CollectRequest
    {
        public CollectRoots Roots;
        public List<string> Kinds = new List<string>();
        // 0 for everything, else the last 1, 7 or 30 days, by the time a file was written.
        public int Days;
        public DateTime Now;
        public string Version = "";
        // Exports an event log (channel, file). Null copies the .evtx file of the channel, which is what another computer gets.
        public Func<string, string, bool> ExportEvents;
        // Runs the MDM diagnostics tool (zip file). Null when it is not wanted or not there.
        public Func<string, bool> MdmReport;
    }

    public sealed class CollectCancel
    {
        public volatile bool Cancelled;
    }

    public sealed class CollectKindResult
    {
        public string Kind;
        public int Files;
        public long Bytes;
    }

    public sealed class CollectResult
    {
        public string ZipPath;
        public int Files;
        public long Bytes;
        public List<CollectKindResult> Kinds = new List<CollectKindResult>();
        public List<CollectSkip> Skipped = new List<CollectSkip>();
        public bool Denied, Cancelled;
        public string Error;
        public string Summary = "";
    }

    public static class Collector
    {
        public const string SummaryName = "LogVice-collect.txt";
        public const int MaxFilesPerKind = 20000;

        public static readonly CollectKind[] Kinds =
        {
            K("ccm", "ConfigMgr client logs", "Everything in C:\\Windows\\CCM\\Logs and C:\\Windows\\ccmsetup\\Logs: AppEnforce, CAS, client and setup logs.", "ConfigMgr-client"),
            K("intune", "Intune Management Extension logs", "C:\\ProgramData\\Microsoft\\IntuneManagementExtension\\Logs: app installs, scripts and the agent.", "Intune-Management-Extension"),
            K("wu", "Windows Update traces", "The .etl files in C:\\Windows\\Logs\\WindowsUpdate. Open them in LogVice, which decodes them.", "Windows-Update"),
            K("cbs", "CBS and DISM logs", "C:\\Windows\\Logs\\CBS and C:\\Windows\\Logs\\DISM: servicing and component store repairs.", "CBS-and-DISM"),
            K("setup", "Setup and upgrade logs", "C:\\Windows\\Panther and C:\\Windows\\Logs\\MoSetup: Windows setup and feature updates.", "Setup"),
            K("ts", "Task sequence logs", "smsts*.log and the SMSTSLog and _SMSTaskSequence folders.", "Task-sequence"),
            K("events", "Windows event logs", "Application, System and the MDM, app deployment, Autopilot and Windows Update logs, as .evtx files. Always whole, whatever the time range.", "Event-logs"),
            Report("mdm", "MDM diagnostics report", "A zip made by MdmDiagnosticsTool for enrollment, provisioning and Autopilot. Only on this PC.", "MDM-diagnostics")
        };

        static CollectKind K(string id, string title, string what, string top)
        {
            CollectKind k = new CollectKind();
            k.Id = id; k.Title = title; k.What = what; k.Top = top;
            return k;
        }

        static CollectKind Report(string id, string title, string what, string top)
        {
            CollectKind k = K(id, title, what, top);
            k.ThisPcOnly = true;
            return k;
        }

        // The event logs that are collected. Each is a log LogVice reads, or Application and System.
        public static readonly string[] EventChannels =
        {
            "Application",
            "System",
            "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin",
            "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Operational",
            "Microsoft-Windows-AAD/Operational",
            "Microsoft-Windows-User Device Registration/Admin",
            "Microsoft-Windows-ModernDeployment-Diagnostics-Provider/Autopilot",
            "Microsoft-Windows-Provisioning-Diagnostics-Provider/Admin",
            "Microsoft-Windows-AppxDeploymentServer/Operational",
            "Microsoft-Windows-WindowsUpdateClient/Operational"
        };

        public static CollectKind Find(string id)
        {
            foreach (CollectKind k in Kinds) if (k.Id == id) return k;
            return null;
        }

        static string P(params string[] parts)
        {
            try { return Path.Combine(parts); } catch (Exception) { return ""; }
        }

        static CollectFolder F(string path, string sub, string pattern, bool recurse)
        {
            CollectFolder f = new CollectFolder();
            f.Path = path; f.Sub = sub; f.Pattern = pattern; f.Recurse = recurse;
            return f;
        }

        // The folders of a kind. Event logs and the report are not folders.
        public static List<CollectFolder> Folders(string kind, CollectRoots r)
        {
            List<CollectFolder> l = new List<CollectFolder>();
            switch (kind)
            {
                case "ccm":
                    l.Add(F(P(r.WinDir, "CCM", "Logs"), "", "*", true));
                    l.Add(F(P(r.WinDir, "ccmsetup", "Logs"), "ccmsetup", "*", true));
                    break;
                case "intune":
                    l.Add(F(P(r.DataDir, "Microsoft", "IntuneManagementExtension", "Logs"), "", "*", true));
                    break;
                case "wu":
                    l.Add(F(P(r.WinDir, "Logs", "WindowsUpdate"), "", "*.etl", false));
                    break;
                case "cbs":
                    l.Add(F(P(r.WinDir, "Logs", "CBS"), "CBS", "*", true));
                    l.Add(F(P(r.WinDir, "Logs", "DISM"), "DISM", "*", true));
                    break;
                case "setup":
                    l.Add(F(P(r.WinDir, "Panther"), "Panther", "*", true));
                    l.Add(F(P(r.WinDir, "Logs", "MoSetup"), "MoSetup", "*", true));
                    break;
                case "ts":
                    l.Add(F(P(r.WinDir, "CCM", "Logs"), "CCM-Logs", "smsts*.log;smsts*.lo_", false));
                    l.Add(F(P(r.WinDir, "CCM", "Logs", "SMSTSLog"), "SMSTSLog", "*.log;*.lo_", true));
                    l.Add(F(P(r.SystemDrive, "_SMSTaskSequence", "Logs"), "_SMSTaskSequence", "*.log;*.lo_", true));
                    break;
            }
            return l;
        }

        static Regex PatternRx(string pattern)
        {
            List<string> parts = new List<string>();
            foreach (string p in pattern.Split(';'))
            {
                string t = p.Trim();
                if (t.Length > 0) parts.Add(Regex.Escape(t).Replace("\\*", ".*").Replace("\\?", "."));
            }
            return new Regex("^(" + string.Join("|", parts.ToArray()) + ")$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }

        // The .evtx file of a channel inside the event log folder: Microsoft-Windows-AAD/Operational is Microsoft-Windows-AAD%4Operational.evtx.
        public static string EvtxName(string channel)
        {
            return channel.Replace("/", "%4") + ".evtx";
        }

        // The name in the zip: the channel with a dash where it has a slash.
        public static string EventEntryName(string channel)
        {
            return channel.Replace('/', '-') + ".evtx";
        }

        public static string EventFile(CollectRoots r, string channel)
        {
            return P(r.WinDir, "System32", "winevt", "Logs", EvtxName(channel));
        }

        // The cut-off of a time range: files written before it are left out. MinValue for everything.
        public static DateTime Cutoff(DateTime now, int days)
        {
            return days <= 0 ? DateTime.MinValue : now.AddDays(-days);
        }

        public static string RangeText(int days)
        {
            return days <= 0 ? "everything" : days == 1 ? "the last day" : "the last " + days + " days";
        }

        static string Join(string a, string b)
        {
            if (string.IsNullOrEmpty(a)) return b;
            return a + "/" + b;
        }

        // Finds what a request collects. Nothing is copied.
        public static CollectPlan Plan(CollectRequest req)
        {
            CollectPlan plan = new CollectPlan();
            DateTime cutoff = Cutoff(req.Now, req.Days);
            foreach (string id in req.Kinds)
            {
                CollectKind kind = Find(id);
                if (kind == null) continue;
                if (id == "events") { PlanEvents(req, kind, plan); continue; }
                if (id == "mdm")
                {
                    if (req.Roots.Remote) plan.Skipped.Add(new CollectSkip(kind.Title, "", "Only available for this PC."));
                    else if (req.MdmReport == null) plan.Skipped.Add(new CollectSkip(kind.Title, "", "MdmDiagnosticsTool.exe was not found on this PC."));
                    else plan.Reports.Add(id);
                    continue;
                }
                int found = 0, old = 0;
                Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (CollectFolder folder in Folders(id, req.Roots))
                {
                    if (!Directory.Exists(folder.Path))
                    {
                        // A folder of a kind that does not exist here is not an error: say so once.
                        plan.Skipped.Add(new CollectSkip(kind.Title, folder.Path, "The folder was not found."));
                        continue;
                    }
                    bool denied = false;
                    Walk(folder, folder.Path, "", PatternRx(folder.Pattern), cutoff, kind, plan, seen, ref found, ref old, ref denied);
                    if (denied) { plan.Denied = true; plan.Skipped.Add(new CollectSkip(kind.Title, folder.Path, "Needs administrator rights.")); }
                }
                if (found == 0 && old > 0) plan.Skipped.Add(new CollectSkip(kind.Title, "", "No file was written in " + RangeText(req.Days) + " (" + old.ToString("N0", CultureInfo.InvariantCulture) + " older files left out)."));
            }
            return plan;
        }

        static void Walk(CollectFolder folder, string dir, string rel, Regex rx, DateTime cutoff, CollectKind kind, CollectPlan plan, Dictionary<string, bool> seen, ref int found, ref int old, ref bool denied)
        {
            IEnumerable<FileInfo> files;
            try { files = new DirectoryInfo(dir).EnumerateFiles(); }
            catch (UnauthorizedAccessException) { denied = true; return; }
            catch (Exception) { return; }
            try
            {
                foreach (FileInfo f in files)
                {
                    if (!rx.IsMatch(f.Name)) continue;
                    DateTime m = f.LastWriteTime;
                    if (m < cutoff) { old++; continue; }
                    if (found >= MaxFilesPerKind) { plan.Skipped.Add(new CollectSkip(kind.Title, folder.Path, "More than " + MaxFilesPerKind.ToString("N0", CultureInfo.InvariantCulture) + " files. The newest are not guaranteed to be in the zip.")); found++; return; }
                    CollectFile cf = new CollectFile();
                    cf.Kind = kind.Id;
                    cf.Path = f.FullName;
                    string entry = Join(kind.Top, Join(folder.Sub, Join(rel, f.Name)));
                    // The same name twice, such as one folder listed under two kinds: the first is kept.
                    if (seen.ContainsKey(entry)) continue;
                    seen[entry] = true;
                    cf.Entry = entry;
                    cf.Size = f.Length;
                    cf.Modified = m;
                    plan.Files.Add(cf);
                    found++;
                }
            }
            catch (UnauthorizedAccessException) { denied = true; }
            catch (Exception) { }
            if (!folder.Recurse) return;
            IEnumerable<DirectoryInfo> dirs;
            try { dirs = new DirectoryInfo(dir).EnumerateDirectories(); }
            catch (Exception) { return; }
            try
            {
                foreach (DirectoryInfo d in dirs)
                {
                    if ((d.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                    bool sub = false;
                    Walk(folder, d.FullName, Join(rel, d.Name), rx, cutoff, kind, plan, seen, ref found, ref old, ref sub);
                    if (sub) denied = true;
                }
            }
            catch (Exception) { }
        }

        static void PlanEvents(CollectRequest req, CollectKind kind, CollectPlan plan)
        {
            List<string> missing = new List<string>();
            foreach (string channel in EventChannels)
            {
                string file = EventFile(req.Roots, channel);
                FileInfo fi = null;
                try { fi = new FileInfo(file); } catch (Exception) { }
                if (fi == null || !fi.Exists) { missing.Add(EventLogs.Short(channel)); continue; }
                CollectFile cf = new CollectFile();
                cf.Kind = kind.Id;
                cf.Channel = channel;
                cf.Path = file;
                cf.Entry = Join(kind.Top, EventEntryName(channel));
                cf.Size = fi.Length;
                cf.Modified = fi.LastWriteTime;
                plan.Files.Add(cf);
            }
            if (missing.Count > 0) plan.Skipped.Add(new CollectSkip(kind.Title, string.Join(", ", missing.ToArray()), "These event logs are not on the computer."));
        }

        // The size of one kind, for the list. Files and bytes; bytes is -1 when it is not known.
        public static void SizeOf(string kind, CollectRoots roots, out int files, out long bytes)
        {
            files = 0;
            bytes = -1;
            if (kind == "mdm") return;
            CollectRequest req = new CollectRequest();
            req.Roots = roots;
            req.Kinds.Add(kind);
            req.Now = DateTime.Now;
            // Sizes of event logs come from their files, so the plan needs no export.
            CollectPlan plan = Plan(req);
            long b = 0;
            foreach (CollectFile f in plan.Files) b += f.Size;
            files = plan.Files.Count;
            bytes = b;
        }

        // ---------- the zip ----------

        const int Chunk = 81920;

        // Collects into a zip. Progress gets the bytes done, the bytes planned and the name of the file being copied.
        public static CollectResult Run(CollectRequest req, string zipPath, CollectCancel cancel, Action<long, long, string> progress)
        {
            CollectResult res = new CollectResult();
            res.ZipPath = zipPath;
            string part = zipPath + ".part";
            CollectPlan plan = Plan(req);
            res.Denied = plan.Denied;
            res.Skipped.AddRange(plan.Skipped);
            long total = 0;
            foreach (CollectFile f in plan.Files) total += f.Size;
            long done = 0;
            Dictionary<string, CollectKindResult> byKind = new Dictionary<string, CollectKindResult>();
            List<string> temps = new List<string>();
            try
            {
                using (FileStream zs = new FileStream(part, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                using (ZipArchive zip = new ZipArchive(zs, ZipArchiveMode.Create))
                {
                    foreach (CollectFile f in plan.Files)
                    {
                        if (cancel != null && cancel.Cancelled) break;
                        if (progress != null) progress(done, total, Path.GetFileName(f.Entry));
                        string source = f.Path;
                        long size = f.Size;
                        if (f.Channel != null && !req.Roots.Remote && req.ExportEvents != null)
                        {
                            string tmp = Path.Combine(Path.GetTempPath(), "LogVice-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".evtx");
                            temps.Add(tmp);
                            bool ok = false;
                            try { ok = req.ExportEvents(f.Channel, tmp) && File.Exists(tmp); } catch (Exception) { }
                            if (!ok) { res.Skipped.Add(new CollectSkip(KindTitle(f.Kind), EventLogs.Short(f.Channel), "The event log could not be exported.")); continue; }
                            source = tmp;
                            size = new FileInfo(tmp).Length;
                        }
                        string why;
                        long copied = CopyIn(zip, f.Entry, source, f.Modified, cancel, delegate (long n) { if (progress != null) progress(done + n, total, Path.GetFileName(f.Entry)); }, out why);
                        if (copied < 0)
                        {
                            if (why == "denied") res.Denied = true;
                            res.Skipped.Add(new CollectSkip(KindTitle(f.Kind), f.Channel != null ? EventLogs.Short(f.Channel) : f.Path, why == "denied" ? "Needs administrator rights." : why));
                            done += f.Size;
                            continue;
                        }
                        done += Math.Max(size, f.Size);
                        Add(byKind, res, f.Kind, copied);
                        res.Files++;
                        res.Bytes += copied;
                    }
                    if (!(cancel != null && cancel.Cancelled)) foreach (string id in plan.Reports) AddReport(zip, req, id, byKind, res, temps, cancel);
                    if (cancel != null && cancel.Cancelled) res.Cancelled = true;
                    else
                    {
                        res.Summary = Summary(req, res);
                        ZipArchiveEntry se = zip.CreateEntry(SummaryName, CompressionLevel.Optimal);
                        se.LastWriteTime = new DateTimeOffset(req.Now);
                        using (Stream es = se.Open())
                        {
                            byte[] bytes = new UTF8Encoding(true).GetPreamble();
                            byte[] text = Encoding.UTF8.GetBytes(res.Summary);
                            es.Write(bytes, 0, bytes.Length);
                            es.Write(text, 0, text.Length);
                        }
                    }
                }
                if (res.Cancelled) { TryDelete(part); }
                else
                {
                    TryDelete(zipPath);
                    File.Move(part, zipPath);
                }
            }
            catch (Exception ex)
            {
                res.Error = ex.Message;
                TryDelete(part);
            }
            finally
            {
                foreach (string t in temps) TryDelete(t);
            }
            return res;
        }

        static string KindTitle(string id)
        {
            CollectKind k = Find(id);
            return k == null ? id : k.Title;
        }

        static void Add(Dictionary<string, CollectKindResult> byKind, CollectResult res, string kind, long bytes)
        {
            CollectKindResult r;
            if (!byKind.TryGetValue(kind, out r))
            {
                r = new CollectKindResult();
                r.Kind = kind;
                byKind[kind] = r;
                res.Kinds.Add(r);
            }
            r.Files++;
            r.Bytes += bytes;
        }

        static void TryDelete(string path)
        {
            try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { }
        }

        // Copies one file into the zip. Files that other programs write to are opened with sharing, and only the bytes
        // there when it was opened are copied. Returns the bytes, or -1 and the reason.
        static long CopyIn(ZipArchive zip, string entry, string source, DateTime modified, CollectCancel cancel, Action<long> progress, out string why)
        {
            why = null;
            FileStream fs;
            try { fs = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, Chunk); }
            catch (UnauthorizedAccessException) { why = "denied"; return -1; }
            catch (FileNotFoundException) { why = "The file is gone."; return -1; }
            catch (DirectoryNotFoundException) { why = "The file is gone."; return -1; }
            catch (IOException ex) { why = "The file is in use and could not be read. " + ex.Message; return -1; }
            using (fs)
            {
                long len = fs.Length;
                ZipArchiveEntry ze = zip.CreateEntry(entry, CompressionLevel.Optimal);
                try { ze.LastWriteTime = new DateTimeOffset(modified < new DateTime(1980, 1, 1) ? new DateTime(1980, 1, 1) : modified); } catch (Exception) { }
                long n = 0;
                using (Stream zs = ze.Open())
                {
                    byte[] buf = new byte[Chunk];
                    while (n < len)
                    {
                        if (cancel != null && cancel.Cancelled) return n;
                        int want = (int)Math.Min(buf.Length, len - n);
                        int got = fs.Read(buf, 0, want);
                        if (got <= 0) break;
                        zs.Write(buf, 0, got);
                        n += got;
                        if (progress != null) progress(n);
                    }
                }
                return n;
            }
        }

        static void AddReport(ZipArchive zip, CollectRequest req, string id, Dictionary<string, CollectKindResult> byKind, CollectResult res, List<string> temps, CollectCancel cancel)
        {
            CollectKind kind = Find(id);
            string tmp = Path.Combine(Path.GetTempPath(), "LogVice-mdm-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".zip");
            temps.Add(tmp);
            bool ok = false;
            try { ok = req.MdmReport(tmp) && File.Exists(tmp); } catch (Exception) { }
            if (!ok) { res.Skipped.Add(new CollectSkip(kind.Title, "", "The report could not be made. The tool may need administrator rights.")); return; }
            string why;
            long n = CopyIn(zip, kind.Top + "/MDMDiagnostics.zip", tmp, req.Now, cancel, null, out why);
            if (n < 0) { res.Skipped.Add(new CollectSkip(kind.Title, "", why == "denied" ? "Needs administrator rights." : why)); return; }
            Add(byKind, res, id, n);
            res.Files++;
            res.Bytes += n;
        }

        // The text of LogVice-collect.txt.
        public static string Summary(CollectRequest req, CollectResult res)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("LogVice collected logs\r\n\r\n");
            sb.Append("Computer:   ").Append(req.Roots.Computer).Append("\r\n");
            sb.Append("Collected:  ").Append(req.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append(" (").Append(Utc(req.Now)).Append(")\r\n");
            sb.Append("LogVice:    ").Append(req.Version).Append("\r\n");
            sb.Append("Time range: ").Append(req.Days <= 0 ? "everything" : "files written in " + RangeText(req.Days));
            sb.Append(req.Days > 0 ? ". Event logs are exported whole.\r\n" : "\r\n");
            sb.Append("\r\nCollected\r\n");
            if (res.Kinds.Count == 0) sb.Append("  Nothing.\r\n");
            foreach (CollectKindResult k in res.Kinds)
                sb.Append("  ").Append(KindTitle(k.Kind)).Append(": ").Append(k.Files.ToString("N0", CultureInfo.InvariantCulture)).Append(k.Files == 1 ? " file, " : " files, ").Append(Fmt.Size(k.Bytes)).Append("\r\n");
            sb.Append("  In all ").Append(res.Files.ToString("N0", CultureInfo.InvariantCulture)).Append(res.Files == 1 ? " file, " : " files, ").Append(Fmt.Size(res.Bytes)).Append(" before zipping.\r\n");
            sb.Append("\r\nSkipped\r\n");
            if (res.Skipped.Count == 0) sb.Append("  Nothing.\r\n");
            int shown = 0;
            foreach (CollectSkip s in res.Skipped)
            {
                if (++shown > 200) { sb.Append("  and ").Append(res.Skipped.Count - 200).Append(" more.\r\n"); break; }
                sb.Append("  ").Append(s.Kind);
                if (!string.IsNullOrEmpty(s.What)) sb.Append(": ").Append(s.What);
                sb.Append(" - ").Append(s.Reason).Append("\r\n");
            }
            return sb.ToString();
        }

        static string Utc(DateTime now)
        {
            TimeSpan o = TimeZoneInfo.Local.GetUtcOffset(now);
            return "UTC" + (o < TimeSpan.Zero ? "-" : "+") + Math.Abs(o.Hours).ToString("00", CultureInfo.InvariantCulture) + ":" + Math.Abs(o.Minutes).ToString("00", CultureInfo.InvariantCulture);
        }

        // The name of the zip: <computer>-logs-<yyyyMMdd-HHmm>.zip
        public static string DefaultName(string computer, DateTime now)
        {
            StringBuilder b = new StringBuilder();
            foreach (char c in computer ?? "") b.Append(Array.IndexOf(Path.GetInvalidFileNameChars(), c) >= 0 ? '_' : c);
            if (b.Length == 0) b.Append("PC");
            return b + "-logs-" + now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".zip";
        }

        // ---------- tools on this PC ----------

        // wevtutil epl <channel> <file>. True when the file was made.
        public static bool ExportWithWevtutil(string channel, string file)
        {
            string tool = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wevtutil.exe");
            if (!File.Exists(tool)) return false;
            return RunTool(tool, "epl \"" + channel + "\" \"" + file + "\" /ow:true", 120000) && File.Exists(file);
        }

        public static string MdmTool()
        {
            string p = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "MdmDiagnosticsTool.exe");
            try { return File.Exists(p) ? p : null; } catch (Exception) { return null; }
        }

        public static bool RunMdmReport(string zipFile)
        {
            string tool = MdmTool();
            if (tool == null) return false;
            return RunTool(tool, "-area \"DeviceEnrollment;DeviceProvisioning;Autopilot\" -zip \"" + zipFile + "\"", 180000);
        }

        static bool RunTool(string exe, string args, int timeoutMs)
        {
            ProcessStartInfo psi = new ProcessStartInfo(exe, args);
            psi.CreateNoWindow = true;
            psi.UseShellExecute = false;
            using (Process p = Process.Start(psi))
            {
                if (p == null) return false;
                if (!p.WaitForExit(timeoutMs))
                {
                    try { p.Kill(); } catch (Exception) { }
                    return false;
                }
                return p.ExitCode == 0;
            }
        }

        // ---------- opening a zip in LogVice ----------

        static readonly string[] OpenExtensions = { ".log", ".lo_", ".etl", ".evtx", ".json", ".jsonl", ".ndjson" };

        // Unpacks the logs of a zip into a new folder in Temp and returns their paths, the newest first. At most max.
        public static List<string> Unpack(string zipPath, string folder, int max, out int left)
        {
            left = 0;
            List<KeyValuePair<DateTime, string>> found = new List<KeyValuePair<DateTime, string>>();
            Directory.CreateDirectory(folder);
            using (FileStream fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    if (string.IsNullOrEmpty(e.Name)) continue;
                    if (Array.IndexOf(OpenExtensions, Path.GetExtension(e.Name).ToLowerInvariant()) < 0) continue;
                    string rel = e.FullName.Replace('/', Path.DirectorySeparatorChar);
                    string dest = Path.GetFullPath(Path.Combine(folder, rel));
                    // A name that leaves the folder is not written.
                    if (!dest.StartsWith(Path.GetFullPath(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    e.ExtractToFile(dest, true);
                    found.Add(new KeyValuePair<DateTime, string>(e.LastWriteTime.DateTime, dest));
                }
            }
            found.Sort(delegate (KeyValuePair<DateTime, string> a, KeyValuePair<DateTime, string> b) { return b.Key.CompareTo(a.Key); });
            List<string> paths = new List<string>();
            foreach (KeyValuePair<DateTime, string> kv in found)
            {
                if (paths.Count >= max) { left++; continue; }
                paths.Add(kv.Value);
            }
            return paths;
        }
    }
}
