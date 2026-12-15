namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Diagnostics.Eventing.Reader;
    using System.Management;
    using System.Security;
    using System.Text;
    using System.Text.RegularExpressions;

    public sealed class FollowItem
    {
        public string Kind;
        public string Name;
        public string Id;
        public string State;
        public string Source;
        public string Note;
        public bool NameIsTerm;
        public readonly List<string> Terms = new List<string>();
        internal string WmiAppId;
        internal string WmiAppRevision;
        internal bool WmiAppMachine;
        // The item is about Microsoft 365 Apps or Office, so the Click-to-Run setup logs are read too.
        public bool OfficeLogs;

        public string Line2
        {
            get
            {
                StringBuilder sb = new StringBuilder(Kind);
                if (!string.IsNullOrEmpty(State)) sb.Append("  \u00B7  ").Append(State);
                if (!string.IsNullOrEmpty(Note)) sb.Append("  \u00B7  ").Append(Note);
                if (!string.IsNullOrEmpty(Id)) sb.Append("  \u00B7  ").Append(Id);
                return sb.ToString();
            }
        }
    }

    public sealed class FollowResult
    {
        public readonly List<string> Files = new List<string>();
        public readonly List<string> Terms = new List<string>();
        public readonly Dictionary<string, int> Hits = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        public int Total;
        public int Events;
        public string Pattern;
        public string Note;
        // The Office Click-to-Run setup logs: how many were read, and -1 when they were not searched.
        public int OfficeLogs = -1;
    }

    public static class Follow
    {
        public const string Application = "Application";
        public const string DeploymentType = "Deployment type";
        public const string Update = "Software update";
        public const string Package = "Package";
        public const string Baseline = "Configuration baseline";
        public const string IntuneApp = "Intune app";
        public const string StoreApp = "Store app";
        public const string Remediation = "Remediation";
        public const string Script = "Platform script";
        public const string Installed = "Installed app";
        public const string OfficeApps = "Microsoft 365 Apps";

        public static readonly string[] EventChannels =
        {
            "Application",
            "System",
            "Microsoft-Windows-DeviceManagement-Enterprise-Diagnostics-Provider/Admin",
            "Microsoft-Windows-AppxDeploymentServer/Operational",
            "Microsoft-Windows-WindowsUpdateClient/Operational"
        };

        const int EventLimit = 50000;
        const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
        const string GuidRx = @"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}";

        static readonly Regex RxGuid = new Regex(@"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}", RegexOptions.Compiled);
        static readonly Regex RxDt = new Regex("App DT \"([^\"]+)\" ApplicationDeliveryType - (ScopeId_[^/\\s]+/DeploymentType_[0-9A-Fa-f-]{36}), Revision - (\\d+)", RegexOptions.Compiled);
        static readonly Regex RxUpdate = new Regex(@"Update \((Site_[^/\s]+/SUM_([0-9A-Fa-f-]{36}))\) Name \((.*?)\) ArticleID \((\d+)\)", RegexOptions.Compiled);
        static readonly Regex RxProgram = new Regex(@"package ([A-Z0-9]{3}[0-9A-F]{5}) program (.+?) state change", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        internal static readonly Regex RxIme = new Regex("\\\\?\"Id\\\\?\"\\s*:\\s*\\\\?\"([0-9a-fA-F-]{36})\\\\?\"\\s*,\\s*\\\\?\"Name\\\\?\"\\s*:\\s*\\\\?\"((?:[^\"\\\\]|\\\\[^\"])+)\\\\?\"", RegexOptions.Compiled);
        static readonly Regex RxProductCode = new Regex("ProductCode[\\\\\"]*\\s*:\\s*[\\\\\"]*\\{?(" + GuidRx + ")", RegexOptions.Compiled);
        static readonly Regex RxMsiUninstall = new Regex("msiexec(?:\\.exe)?\\s+/x\\s*[\\\\\"]*\\{(" + GuidRx + ")\\}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxPackageId = new Regex("PackageIdentifier[\\\\\"]*\\s*:\\s*[\\\\\"]*([A-Za-z0-9][A-Za-z0-9._-]{2,})", RegexOptions.Compiled);
        static readonly Regex RxHsPolicy = new Regex(@"\[HS\] (?:ProcessScript PolicyId: |Processing policy with id = )(" + GuidRx + ")", RegexOptions.Compiled);
        static readonly Regex RxHsCompliance = new Regex(@"compliance result for (" + GuidRx + @") is (True|False)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxHsOutput = new Regex(@"\[HS\] std output = ([^\r\n\]]*)", RegexOptions.Compiled);
        static readonly Regex RxHealthType = new Regex(@"policy (" + GuidRx + @"), type = DeviceHealthScript", RegexOptions.Compiled);
        static readonly Regex RxPsPolicy = new Regex(@"\[PowerShell\] Processing policy with id = (" + GuidRx + ")", RegexOptions.Compiled);
        static readonly Regex RxPsResult = new Regex(@"\[PowerShell\][^\r\n]*?Policy id = (" + GuidRx + @"), policy result = (\w+)", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxPsFile = new Regex(@"Policies\\Scripts\\" + GuidRx + "_(" + GuidRx + @")\.ps1", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxContent = new Regex(@"Content_([0-9A-Fa-f]{8}-[0-9A-Fa-f-]{27})", RegexOptions.Compiled);
        static readonly Regex RxJob = new Regex(@"(?:CTM job|DTS job|job ID|JobID|job)\s*[:=]?\s*\{?([0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})\}?", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        public static List<string> Folders(string computer)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer))
            {
                string win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
                string ccm = null;
                try
                {
                    using (Microsoft.Win32.RegistryKey b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
                    using (Microsoft.Win32.RegistryKey k = b.OpenSubKey(@"SOFTWARE\Microsoft\CCM\Logging\@Global"))
                        if (k != null) ccm = k.GetValue("LogDirectory") as string;
                }
                catch (Exception) { }
                if (string.IsNullOrEmpty(ccm)) ccm = Path.Combine(win, @"CCM\Logs");
                list.Add(ccm);
                list.Add(Path.Combine(ccm, "SMSTSLog"));
                list.Add(Path.Combine(win, @"ccmsetup\Logs"));
                list.Add(Path.Combine(data, @"Microsoft\IntuneManagementExtension\Logs"));
            }
            else
            {
                string root = @"\\" + RemoteLogin.Host(computer) + @"\";
                list.Add(root + @"admin$\CCM\Logs");
                list.Add(root + @"admin$\CCM\Logs\SMSTSLog");
                list.Add(root + @"admin$\ccmsetup\Logs");
                list.Add(root + @"C$\ProgramData\Microsoft\IntuneManagementExtension\Logs");
            }
            return list;
        }

        public static List<string> LogFiles(IEnumerable<string> folders)
        {
            List<string> files = new List<string>();
            foreach (string d in folders)
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d))
                    {
                        string ext = Path.GetExtension(f).ToLowerInvariant();
                        if (ext == ".log" || ext == ".lo_") files.Add(f);
                    }
                }
                catch (Exception) { }
            }
            return files;
        }

        public static List<FollowItem> DiscoverWmi(string computer, out string note)
        {
            List<FollowItem> items = new List<FollowItem>();
            Dictionary<string, FollowItem> byId = new Dictionary<string, FollowItem>(StringComparer.OrdinalIgnoreCase);
            note = null;
            try { FromWmi(computer, items, byId); }
            catch (UnauthorizedAccessException) { note = "The ConfigMgr client's WMI needs administrator rights, so ConfigMgr items come only from the logs."; }
            catch (ManagementException ex)
            {
                note = ex.ErrorCode == ManagementStatus.InvalidNamespace
                    ? "There is no ConfigMgr client on " + (string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer) ? "this computer" : computer) + "."
                    : "The ConfigMgr client's WMI could not be read (" + Short(ex) + "), so ConfigMgr items come only from the logs.";
            }
            catch (Exception ex) { note = "The ConfigMgr client's WMI could not be read (" + Short(ex) + "), so ConfigMgr items come only from the logs."; }
            Sort(items);
            return items;
        }

        public static List<FollowItem> DiscoverLogs(string computer)
        {
            return DiscoverFiles(LogFiles(Folders(computer)));
        }

        public static List<FollowItem> Merge(List<FollowItem> a, List<FollowItem> b)
        {
            List<FollowItem> all = new List<FollowItem>(a);
            Dictionary<string, FollowItem> seen = new Dictionary<string, FollowItem>(StringComparer.OrdinalIgnoreCase);
            foreach (FollowItem it in a)
            {
                if (!string.IsNullOrEmpty(it.Id)) seen[it.Id] = it;
                foreach (string t in it.Terms) seen[t] = it;
            }
            foreach (FollowItem it in b)
            {
                FollowItem same = null;
                if (!string.IsNullOrEmpty(it.Id)) seen.TryGetValue(it.Id, out same);
                foreach (string t in it.Terms) if (same == null) seen.TryGetValue(t, out same);
                if (same != null && it.Kind == Installed && same.Kind == OfficeApps) same = null;
                if (same == null)
                {
                    all.Add(it);
                    continue;
                }
                if (it.Kind == Installed && same.Kind != Installed && string.IsNullOrEmpty(same.State))
                    same.State = string.IsNullOrEmpty(it.State) ? "Installed" : "Installed " + it.State;
            }
            Sort(all);
            return all;
        }

        public static List<FollowItem> DiscoverFiles(List<string> files)
        {
            List<FollowItem> items = new List<FollowItem>();
            FromLogs(files, items, new Dictionary<string, FollowItem>(StringComparer.OrdinalIgnoreCase));
            Sort(items);
            return items;
        }

        static void Sort(List<FollowItem> items)
        {
            items.Sort(delegate (FollowItem a, FollowItem b)
            {
                int c = Order(a.Kind).CompareTo(Order(b.Kind));
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase);
            });
        }

        static int Order(string kind)
        {
            switch (kind)
            {
                case Application: return 0;
                case DeploymentType: return 1;
                case IntuneApp: return 2;
                case OfficeApps: return 3;
                case StoreApp: return 4;
                case Remediation: return 5;
                case Script: return 6;
                case Update: return 7;
                case Package: return 8;
                case Installed: return 10;
                default: return 9;
            }
        }

        static string Short(Exception ex)
        {
            string m = (ex.Message ?? ex.GetType().Name).Trim();
            int i = m.IndexOfAny(new char[] { '\r', '\n' });
            if (i > 0) m = m.Substring(0, i);
            return m.TrimEnd('.', ' ');
        }

        static ManagementScope Scope(string computer, string ns)
        {
            ConnectionOptions o = new ConnectionOptions();
            o.Impersonation = ImpersonationLevel.Impersonate;
            o.Authentication = AuthenticationLevel.PacketPrivacy;
            o.Timeout = TimeSpan.FromSeconds(30);
            string path;
            if (string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer)) path = @"\\.\" + ns;
            else
            {
                string host = RemoteLogin.Host(computer);
                path = @"\\" + host + @"\" + ns;
                string domain, user;
                SecureString pwd;
                if (RemoteLogin.SessionCredential(host, out domain, out user, out pwd))
                {
                    o.Username = domain != null ? domain + "\\" + user : user;
                    o.SecurePassword = pwd;
                }
            }
            ManagementScope s = new ManagementScope(path, o);
            s.Connect();
            return s;
        }

        static ManagementObjectCollection Query(ManagementScope scope, string wql)
        {
            EnumerationOptions e = new EnumerationOptions();
            e.ReturnImmediately = true;
            e.Rewindable = false;
            e.Timeout = TimeSpan.FromSeconds(90);
            using (ManagementObjectSearcher s = new ManagementObjectSearcher(scope, new ObjectQuery(wql), e))
                return s.Get();
        }

        static string Str(ManagementBaseObject o, string name)
        {
            try
            {
                object v = o[name];
                return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
            }
            catch (ManagementException) { return null; }
        }

        static void FromWmi(string computer, List<FollowItem> items, Dictionary<string, FollowItem> byId)
        {
            ManagementScope sdk = Scope(computer, @"root\ccm\ClientSDK");
            try
            {
                foreach (ManagementBaseObject o in Query(sdk, "SELECT Id, Name, Revision, IsMachineTarget, InstallState, ApplicabilityState FROM CCM_Application"))
                    using (o)
                    {
                        string id = Str(o, "Id");
                        if (string.IsNullOrEmpty(id) || byId.ContainsKey(id)) continue;
                        FollowItem it = new FollowItem();
                        it.Kind = Application;
                        it.Name = Str(o, "Name") ?? id;
                        it.Id = id;
                        it.State = AppState(Str(o, "InstallState"), Str(o, "ApplicabilityState"));
                        it.Source = "WMI";
                        it.WmiAppId = id;
                        it.WmiAppRevision = Str(o, "Revision");
                        it.WmiAppMachine = string.Equals(Str(o, "IsMachineTarget"), "True", StringComparison.OrdinalIgnoreCase);
                        AddGuidTerms(it, id);
                        Add(items, byId, it);
                    }
            }
            catch (ManagementException) { }
            try
            {
                foreach (ManagementBaseObject o in Query(sdk, "SELECT ArticleID, UpdateID, Name, EvaluationState FROM CCM_SoftwareUpdate"))
                    using (o)
                    {
                        string uid = Str(o, "UpdateID");
                        if (string.IsNullOrEmpty(uid) || byId.ContainsKey(uid)) continue;
                        FollowItem it = UpdateItem(uid, Str(o, "Name"), Str(o, "ArticleID"));
                        it.State = UpdateState(Str(o, "EvaluationState"));
                        it.Source = "WMI";
                        Add(items, byId, it);
                    }
            }
            catch (ManagementException) { }
            try
            {
                foreach (ManagementBaseObject o in Query(sdk, "SELECT PackageID, ProgramID, Name FROM CCM_Program"))
                    using (o)
                    {
                        string pkg = Str(o, "PackageID");
                        string prg = Str(o, "ProgramID");
                        if (string.IsNullOrEmpty(pkg)) continue;
                        string key = pkg + ":" + prg;
                        if (byId.ContainsKey(key)) continue;
                        FollowItem it = new FollowItem();
                        it.Kind = Package;
                        it.Name = (Str(o, "Name") ?? pkg) + (string.IsNullOrEmpty(prg) ? "" : " (" + prg + ")");
                        it.Id = key;
                        it.Source = "WMI";
                        it.Terms.Add(pkg);
                        byId[key] = it;
                        items.Add(it);
                    }
            }
            catch (ManagementException) { }
            try
            {
                ManagementScope dcm = Scope(computer, @"root\ccm\dcm");
                foreach (ManagementBaseObject o in Query(dcm, "SELECT DisplayName, Name, Version, LastComplianceStatus FROM SMS_DesiredConfiguration"))
                    using (o)
                    {
                        string id = Str(o, "Name");
                        if (string.IsNullOrEmpty(id) || byId.ContainsKey(id)) continue;
                        FollowItem it = new FollowItem();
                        it.Kind = Baseline;
                        it.Name = Str(o, "DisplayName") ?? id;
                        it.Id = id;
                        string c = Str(o, "LastComplianceStatus");
                        it.State = c == "1" ? "Compliant" : c == "0" ? "Non-compliant" : c == "4" ? "Error" : null;
                        it.Source = "WMI";
                        AddGuidTerms(it, id);
                        if (it.Terms.Count == 0) it.Terms.Add(id);
                        Add(items, byId, it);
                    }
            }
            catch (ManagementException) { }
        }

        static string AppState(string install, string applicability)
        {
            if (string.Equals(install, "Installed", StringComparison.OrdinalIgnoreCase)) return "Installed";
            if (string.Equals(applicability, "NotApplicable", StringComparison.OrdinalIgnoreCase)) return "Not applicable";
            if (string.Equals(install, "NotInstalled", StringComparison.OrdinalIgnoreCase)) return "Not installed";
            return install;
        }

        static string UpdateState(string s)
        {
            switch (s)
            {
                case "0": return "Not started";
                case "1": return "Available";
                case "2": return "Submitted";
                case "3": return "Detecting";
                case "5": return "Downloading";
                case "6": return "Waiting to install";
                case "7": return "Installing";
                case "8":
                case "9":
                case "10": return "Restart pending";
                case "11": return "Verifying";
                case "12": return "Installed";
                case "13": return "Failed";
                case "14": return "Waiting for maintenance window";
                default: return null;
            }
        }

        static FollowItem UpdateItem(string updateId, string name, string article)
        {
            FollowItem it = new FollowItem();
            it.Kind = Update;
            it.Name = string.IsNullOrEmpty(name) ? "Update " + updateId : name;
            it.Id = string.IsNullOrEmpty(article) ? updateId : "KB" + article;
            it.Terms.Add(updateId);
            if (!string.IsNullOrEmpty(article)) it.Terms.Add("KB" + article);
            return it;
        }

        static void AddGuidTerms(FollowItem it, string id)
        {
            string g = LastGuid(id);
            if (g != null && !Contains(it.Terms, g)) it.Terms.Add(g);
        }

        static string LastGuid(string id)
        {
            MatchCollection mc = RxGuid.Matches(id ?? "");
            return mc.Count > 0 ? mc[mc.Count - 1].Value : null;
        }

        static bool Contains(List<string> list, string s)
        {
            foreach (string x in list) if (string.Equals(x, s, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void Add(List<FollowItem> items, Dictionary<string, FollowItem> byId, FollowItem it)
        {
            byId[it.Id] = it;
            foreach (string t in it.Terms) if (!byId.ContainsKey(t)) byId[t] = it;
            items.Add(it);
        }

        static void FromLogs(List<string> files, List<FollowItem> items, Dictionary<string, FollowItem> byId)
        {
            HashSet<string> health = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> later = new List<string>();
            foreach (string f in files)
            {
                string name = Path.GetFileName(f).ToLowerInvariant();
                int kind = name.StartsWith("appenforce") ? 1 : name.StartsWith("updatesdeployment") ? 2 : name.StartsWith("execmgr") ? 3
                    : name.StartsWith("intunemanagementextension") || name.StartsWith("appworkload") ? 4
                    : name.StartsWith("healthscripts") ? 5 : name.StartsWith("agentexecutor") ? 6 : 0;
                if (kind == 0) continue;
                if (kind == 4 || kind == 6) later.Add(f);
                string text;
                try { text = ReadText(f); } catch (Exception) { continue; }
                if (kind == 1)
                {
                    foreach (Match m in RxDt.Matches(text))
                    {
                        string id = m.Groups[2].Value;
                        FollowItem known;
                        if (byId.TryGetValue(id, out known)) continue;
                        string g = LastGuid(id);
                        if (g != null && byId.TryGetValue(g, out known)) continue;
                        FollowItem it = new FollowItem();
                        it.Kind = DeploymentType;
                        it.Name = m.Groups[1].Value;
                        it.Id = id;
                        it.State = "Revision " + m.Groups[3].Value;
                        it.Source = "logs";
                        AddGuidTerms(it, id);
                        Add(items, byId, it);
                    }
                }
                else if (kind == 2)
                {
                    foreach (Match m in RxUpdate.Matches(text))
                    {
                        string uid = m.Groups[2].Value;
                        if (byId.ContainsKey(uid)) continue;
                        FollowItem it = UpdateItem(uid, m.Groups[3].Value, m.Groups[4].Value);
                        it.Source = "logs";
                        Add(items, byId, it);
                    }
                }
                else if (kind == 3)
                {
                    foreach (Match m in RxProgram.Matches(text))
                    {
                        string pkg = m.Groups[1].Value.ToUpperInvariant();
                        string prg = m.Groups[2].Value.Trim();
                        string key = pkg + ":" + prg;
                        if (byId.ContainsKey(key)) continue;
                        FollowItem it = new FollowItem();
                        it.Kind = Package;
                        it.Name = pkg + " (" + prg + ")";
                        it.Id = key;
                        it.Source = "logs";
                        it.Terms.Add(pkg);
                        byId[key] = it;
                        items.Add(it);
                    }
                }
                else if (kind == 4)
                {
                    IntuneApps(text, items, byId);
                    foreach (Match m in RxHealthType.Matches(text)) health.Add(m.Groups[1].Value);
                }
                else if (kind == 5)
                {
                    Remediations(text, items, byId);
                }
            }
            foreach (FollowItem it in items) if (it.Kind == Remediation) health.Add(it.Id);
            foreach (string f in later)
            {
                string text;
                try { text = ReadText(f); } catch (Exception) { continue; }
                Scripts(text, health, items, byId);
            }
        }

        static void IntuneApps(string text, List<FollowItem> items, Dictionary<string, FollowItem> byId)
        {
            MatchCollection all = RxIme.Matches(text);
            for (int i = 0; i < all.Count; i++)
            {
                Match m = all[i];
                string id = m.Groups[1].Value;
                int end = i + 1 < all.Count ? all[i + 1].Index : Math.Min(text.Length, m.Index + 30000);
                string block = text.Substring(m.Index, Math.Max(0, Math.Min(end, m.Index + 30000) - m.Index));
                FollowItem it;
                if (!byId.TryGetValue(id, out it))
                {
                    string n = m.Groups[2].Value.Replace("\\\\", "\\").Replace("\\/", "/");
                    if (n.Length == 0) continue;
                    it = new FollowItem();
                    it.Kind = IntuneApp;
                    it.Name = n;
                    it.Id = id;
                    it.Source = "logs";
                    it.Terms.Add(id);
                    Add(items, byId, it);
                }
                if (it.Kind != IntuneApp && it.Kind != StoreApp) continue;
                Match pc = RxProductCode.Match(block);
                if (!pc.Success) pc = RxMsiUninstall.Match(block);
                if (pc.Success && AddTerm(it, pc.Groups[1].Value.ToUpperInvariant()))
                {
                    byId[pc.Groups[1].Value] = it;
                    if (it.Note == null) it.Note = "MSI {" + pc.Groups[1].Value.ToUpperInvariant() + "}";
                }
                Match pk = RxPackageId.Match(block);
                if (pk.Success)
                {
                    it.Kind = StoreApp;
                    if (AddTerm(it, pk.Groups[1].Value)) it.Note = pk.Groups[1].Value;
                }
            }
        }

        static void Remediations(string text, List<FollowItem> items, Dictionary<string, FollowItem> byId)
        {
            string current = null;
            foreach (string line in text.Split('\n'))
            {
                Match m = RxHsPolicy.Match(line);
                if (m.Success)
                {
                    current = m.Groups[1].Value;
                    if (!byId.ContainsKey(current))
                    {
                        FollowItem it = new FollowItem();
                        it.Kind = Remediation;
                        it.Name = "Remediation " + current.Substring(0, 8);
                        it.Id = current;
                        it.Source = "logs";
                        it.Terms.Add(current);
                        Add(items, byId, it);
                    }
                    continue;
                }
                FollowItem item;
                Match c = RxHsCompliance.Match(line);
                if (c.Success && byId.TryGetValue(c.Groups[1].Value, out item) && item.Kind == Remediation)
                {
                    item.State = string.Equals(c.Groups[2].Value, "True", StringComparison.OrdinalIgnoreCase) ? "Compliant" : "Not compliant";
                    continue;
                }
                Match o = RxHsOutput.Match(line);
                if (o.Success && current != null && byId.TryGetValue(current, out item) && item.Kind == Remediation)
                {
                    string output = o.Groups[1].Value.Trim();
                    if (output.Length > 0) item.Note = "Output: " + (output.Length > 120 ? output.Substring(0, 117) + "..." : output);
                }
            }
        }

        static void Scripts(string text, HashSet<string> health, List<FollowItem> items, Dictionary<string, FollowItem> byId)
        {
            foreach (Regex rx in new Regex[] { RxPsPolicy, RxPsFile, RxPsResult })
                foreach (Match m in rx.Matches(text))
                {
                    string id = m.Groups[1].Value;
                    if (health.Contains(id)) continue;
                    FollowItem it;
                    if (!byId.TryGetValue(id, out it))
                    {
                        if (rx == RxPsResult) continue;
                        it = new FollowItem();
                        it.Kind = Script;
                        it.Name = "Platform script " + id.Substring(0, 8);
                        it.Id = id;
                        it.Source = "logs";
                        it.Terms.Add(id);
                        Add(items, byId, it);
                    }
                    if (rx == RxPsResult && it.Kind == Script) it.State = m.Groups[2].Value;
                }
        }

        static bool AddTerm(FollowItem it, string term)
        {
            if (string.IsNullOrEmpty(term) || Contains(it.Terms, term)) return false;
            it.Terms.Add(term);
            return true;
        }

        public static List<FollowItem> DiscoverInstalled(string computer, out string note)
        {
            note = null;
            List<FollowItem> items = new List<FollowItem>();
            try
            {
                if (string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer)) InstalledLocal(items);
                else InstalledRemote(computer, items);
            }
            catch (UnauthorizedAccessException) { note = "Installed apps need administrator rights on that computer."; }
            catch (Exception ex) { note = "Installed apps could not be read (" + Short(ex) + ")."; }
            try
            {
                if (string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer)) OfficeLocal(items);
                else OfficeRemote(computer, items);
            }
            catch (Exception) { }
            Sort(items);
            return items;
        }

        static void InstalledLocal(List<FollowItem> items)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Microsoft.Win32.RegistryView view in new Microsoft.Win32.RegistryView[] { Microsoft.Win32.RegistryView.Registry64, Microsoft.Win32.RegistryView.Registry32 })
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, view))
                        ReadUninstall(b, items, seen);
                }
                catch (Exception) { }
            }
            try { ReadUninstall(Microsoft.Win32.Registry.CurrentUser, items, seen); }
            catch (Exception) { }
        }

        public static void ReadUninstall(Microsoft.Win32.RegistryKey root, List<FollowItem> items, HashSet<string> seen)
        {
            using (Microsoft.Win32.RegistryKey u = root.OpenSubKey(UninstallKey))
            {
                if (u == null) return;
                foreach (string sub in u.GetSubKeyNames())
                {
                    try
                    {
                        using (Microsoft.Win32.RegistryKey k = u.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            object sc = k.GetValue("SystemComponent");
                            FollowItem it = InstalledItem(sub, k.GetValue("DisplayName") as string, Convert.ToString(k.GetValue("DisplayVersion"), CultureInfo.InvariantCulture),
                                k.GetValue("Publisher") as string, sc is int ? (int)sc : 0, k.GetValue("ParentKeyName") as string, k.GetValue("ReleaseType") as string);
                            AddInstalled(items, seen, it);
                        }
                    }
                    catch (Exception) { }
                }
            }
        }

        public static FollowItem InstalledItem(string key, string name, string version, string publisher, int systemComponent, string parent, string releaseType)
        {
            if (string.IsNullOrWhiteSpace(name) || systemComponent == 1 || !string.IsNullOrEmpty(parent)) return null;
            if (!string.IsNullOrEmpty(releaseType) && (releaseType.IndexOf("Update", StringComparison.OrdinalIgnoreCase) >= 0 || releaseType.IndexOf("Hotfix", StringComparison.OrdinalIgnoreCase) >= 0)) return null;
            FollowItem it = new FollowItem();
            it.Kind = Installed;
            it.Name = name.Trim();
            it.State = string.IsNullOrWhiteSpace(version) ? null : version.Trim();
            it.Note = string.IsNullOrWhiteSpace(publisher) ? null : publisher.Trim();
            it.Source = "registry";
            it.NameIsTerm = true;
            string plain = WithoutLanguage(it.Name);
            if (plain.Length >= 4 && !string.Equals(plain, it.Name, StringComparison.OrdinalIgnoreCase)) it.Terms.Add(plain);
            if (IsOfficeName(it.Name))
            {
                it.OfficeLogs = true;
                foreach (string t in OfficeTerms(it.Name)) AddTerm(it, t);
            }
            string k = (key ?? "").Trim();
            Match m = RxGuid.Match(k);
            if (m.Success && k.StartsWith("{", StringComparison.Ordinal) && k.Length == 38)
            {
                it.Id = "{" + m.Value.ToUpperInvariant() + "}";
                it.Terms.Add(m.Value.ToUpperInvariant());
            }
            return it;
        }

        static void AddInstalled(List<FollowItem> items, HashSet<string> seen, FollowItem it)
        {
            if (it == null) return;
            if (!seen.Add(it.Name + "|" + it.State + "|" + it.Id)) return;
            items.Add(it);
        }

        static void InstalledRemote(string computer, List<FollowItem> items)
        {
            const uint Hklm = 0x80000002;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            ManagementScope scope = Scope(computer, @"root\default");
            using (ManagementClass reg = new ManagementClass(scope, new ManagementPath("StdRegProv"), null))
            {
                foreach (string path in new string[] { UninstallKey, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
                {
                    string[] subs = RegCall(reg, "EnumKey", Hklm, path, null) as string[];
                    if (subs == null) continue;
                    foreach (string sub in subs)
                    {
                        string kp = path + "\\" + sub;
                        string name = RegCall(reg, "GetStringValue", Hklm, kp, "DisplayName") as string;
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        object sc = RegCall(reg, "GetDWORDValue", Hklm, kp, "SystemComponent");
                        FollowItem it = InstalledItem(sub, name, RegCall(reg, "GetStringValue", Hklm, kp, "DisplayVersion") as string,
                            RegCall(reg, "GetStringValue", Hklm, kp, "Publisher") as string, sc != null ? Convert.ToInt32(sc, CultureInfo.InvariantCulture) : 0,
                            RegCall(reg, "GetStringValue", Hklm, kp, "ParentKeyName") as string, null);
                        AddInstalled(items, seen, it);
                    }
                }
            }
        }

        static object RegCall(ManagementClass reg, string method, uint hive, string key, string value)
        {
            using (ManagementBaseObject input = reg.GetMethodParameters(method))
            {
                input["hDefKey"] = hive;
                input["sSubKeyName"] = key;
                if (value != null) input["sValueName"] = value;
                using (ManagementBaseObject output = reg.InvokeMethod(method, input, null))
                {
                    if (output == null || Convert.ToUInt32(output["ReturnValue"], CultureInfo.InvariantCulture) != 0) return null;
                    return method == "EnumKey" ? output["sNames"] : method == "GetDWORDValue" ? output["uValue"] : output["sValue"];
                }
            }
        }

        // ---- Microsoft 365 Apps and Office: the Office CSP and the Click-to-Run setup logs ----

        const string OfficeCspKey = @"SOFTWARE\Microsoft\OfficeCSP";
        // Setup logs older than this are not read, and no more than this many.
        const int OfficeLogDays = 60, OfficeLogCount = 8;
        // The most that is read of one setup log (its end, where an install ends), and the most lines that are kept in all.
        const int OfficeLogBytes = 4 << 20, OfficeLineLimit = 3000;

        static readonly Regex RxOfficeProduct = new Regex("Product ID=\"(?<p>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxOfficeAttr = new Regex("(?<n>Channel|OfficeClientEdition)=\"(?<v>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxOfficeLanguage = new Regex("Language ID=\"(?<l>[^\"]+)\"", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxLanguageSuffix = new Regex(@" - [a-z]{2}-[a-z]{2,4}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxC2RAnyName = new Regex(@"^[A-Za-z0-9_-]+-\d{8}-\d{4}[a-z]?\.log$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // The tag that an excerpt line ends with, and so the part of the follow filter that finds the excerpt lines.
        public const string OfficeTag = @"\[Office setup: [^\]]+\]\s*$";
        static readonly Regex RxC2RFailure = new Regex(@"\b(?:fail(?:ed|ure|ures)?|exception|HRESULT|abort(?:ed)?|cancel(?:l?ed)?|rolling back|rolled back|rollback)\b|\berror\b\W{0,4}(?:code\W{0,4})?(?:0x[0-9a-f]*[1-9a-f][0-9a-f]*|[1-9]\d*)|\b\d{5}-\d{1,4}\b|0x8[0-9a-f]{7}", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex RxC2RProgress = new Regex(@"\b(?:install(?:ation)?|setup|update|download|scenario|operation)\b.{0,60}\b(?:start(?:ed|ing)?|begin(?:ning)?|complete[d]?|finish(?:ed)?|end(?:ed)?|succeeded|success|cancel(?:l?ed)?)\b|\b(?:start(?:ed|ing)?|begin(?:ning)?|complete[d]?|finish(?:ed)?|end(?:ed)?)\b.{0,40}\b(?:install(?:ation)?|setup|update|download|scenario|operation)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // The name of an installed app without a language at the end: "Microsoft 365 Apps for enterprise - da-dk" gives "Microsoft 365 Apps for enterprise".
        public static string WithoutLanguage(string name)
        {
            string n = (name ?? "").Trim();
            return RxLanguageSuffix.Replace(n, "").Trim();
        }

        // Is this an installed app that Office setup (Click-to-Run) puts in?
        public static bool IsOfficeName(string name)
        {
            string n = (name ?? "").Trim();
            return n.StartsWith("Microsoft 365 Apps", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Microsoft Office", StringComparison.OrdinalIgnoreCase)
                || n.StartsWith("Office 16 Click-to-Run", StringComparison.OrdinalIgnoreCase);
        }

        // What the logs of the Office CSP and Intune call an Office install, for an installed app of that name.
        public static List<string> OfficeTerms(string name)
        {
            List<string> terms = new List<string>();
            terms.Add("OfficeCSP");
            string n = name ?? "";
            if (n.StartsWith("Microsoft 365 Apps", StringComparison.OrdinalIgnoreCase))
            {
                if (n.IndexOf("enterprise", StringComparison.OrdinalIgnoreCase) >= 0) terms.Add("O365ProPlusRetail");
                else if (n.IndexOf("business", StringComparison.OrdinalIgnoreCase) >= 0) terms.Add("O365BusinessRetail");
            }
            return terms;
        }

        // The name of the Office install in the configuration XML of the Office CSP.
        public static string OfficeName(string config)
        {
            List<string> names = new List<string>();
            foreach (Match m in RxOfficeProduct.Matches(config ?? ""))
            {
                string p = m.Groups["p"].Value, n;
                switch (p.ToLowerInvariant())
                {
                    case "o365proplusretail": n = "Microsoft 365 Apps for enterprise"; break;
                    case "o365businessretail": n = "Microsoft 365 Apps for business"; break;
                    case "visioproretail": n = "Visio"; break;
                    case "projectproretail": n = "Project"; break;
                    default: n = p; break;
                }
                if (!names.Contains(n)) names.Add(n);
            }
            return names.Count == 0 ? "Microsoft 365 Apps" : string.Join(" + ", names.ToArray());
        }

        // FinalStatus 70 is installed and 60 is failed. Until it is set, the install is running. Status is the error.
        public static string OfficeState(long finalStatus, long status)
        {
            if (finalStatus == 70) return "Installed";
            if (finalStatus == 60) return status > 0 ? "Failed, status " + status.ToString(CultureInfo.InvariantCulture) : "Failed";
            return status > 0 && status != 997 ? "Installing, status " + status.ToString(CultureInfo.InvariantCulture) : "Installing";
        }

        // One Office install from the Office CSP: its key name, FinalStatus, Status (-1 when not set) and the configuration XML.
        public static FollowItem OfficeItem(string id, long finalStatus, long status, string config)
        {
            string g = (id ?? "").Trim().Trim('{', '}');
            if (g.Length == 0) return null;
            FollowItem it = new FollowItem();
            it.Kind = OfficeApps;
            it.Name = OfficeName(config);
            it.Id = g.ToLowerInvariant();
            it.State = OfficeState(finalStatus, status);
            it.Source = "registry";
            it.OfficeLogs = true;
            it.Terms.Add(g.ToLowerInvariant());
            foreach (Match m in RxOfficeProduct.Matches(config ?? "")) AddTerm(it, m.Groups["p"].Value);
            it.Terms.Add("OfficeCSP");
            StringBuilder note = new StringBuilder("Office CSP");
            foreach (Match m in RxOfficeAttr.Matches(config ?? ""))
            {
                bool channel = m.Groups["n"].Value.Equals("Channel", StringComparison.OrdinalIgnoreCase);
                note.Append(", ").Append(channel ? "channel " + m.Groups["v"].Value : m.Groups["v"].Value + "-bit");
            }
            List<string> langs = new List<string>();
            foreach (Match m in RxOfficeLanguage.Matches(config ?? "")) if (!langs.Contains(m.Groups["l"].Value)) langs.Add(m.Groups["l"].Value);
            if (langs.Count > 0) note.Append(", ").Append(string.Join(", ", langs.ToArray()));
            it.Note = note.ToString();
            return it;
        }

        static long OfficeNumber(object v)
        {
            if (v == null) return -1;
            long n;
            if (v is int) return (int)v;
            if (v is long) return (long)v;
            return long.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n) ? n : -1;
        }

        static void OfficeLocal(List<FollowItem> items)
        {
            using (Microsoft.Win32.RegistryKey b = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64))
            using (Microsoft.Win32.RegistryKey u = b.OpenSubKey(OfficeCspKey))
            {
                if (u == null) return;
                foreach (string sub in u.GetSubKeyNames())
                {
                    try
                    {
                        using (Microsoft.Win32.RegistryKey k = u.OpenSubKey(sub))
                        {
                            if (k == null) continue;
                            FollowItem it = OfficeItem(sub, OfficeNumber(k.GetValue("FinalStatus")), OfficeNumber(k.GetValue("Status")), k.GetValue("") as string);
                            if (it != null) items.Add(it);
                        }
                    }
                    catch (Exception) { }
                }
            }
        }

        static void OfficeRemote(string computer, List<FollowItem> items)
        {
            const uint Hklm = 0x80000002;
            ManagementScope scope = Scope(computer, @"root\default");
            using (ManagementClass reg = new ManagementClass(scope, new ManagementPath("StdRegProv"), null))
            {
                string[] subs = RegCall(reg, "EnumKey", Hklm, OfficeCspKey, null) as string[];
                if (subs == null) return;
                foreach (string sub in subs)
                {
                    string kp = OfficeCspKey + "\\" + sub;
                    long final = OfficeNumber(RegCall(reg, "GetDWORDValue", Hklm, kp, "FinalStatus"));
                    long status = OfficeNumber(RegCall(reg, "GetDWORDValue", Hklm, kp, "Status"));
                    FollowItem it = OfficeItem(sub, final, status, RegCall(reg, "GetStringValue", Hklm, kp, "") as string);
                    if (it != null) items.Add(it);
                }
            }
        }

        public static bool AnyOffice(IEnumerable<FollowItem> items)
        {
            foreach (FollowItem it in items) if (it.OfficeLogs || it.Kind == OfficeApps) return true;
            return false;
        }

        // Is this the name of a Click-to-Run setup log? <COMPUTERNAME>-<yyyyMMdd>-<HHmm>.log, with a letter added when there are
        // several in a minute. When the computer name is not known, any name of that shape is taken.
        public static bool IsOfficeLogName(string file, string computerName)
        {
            if (string.IsNullOrEmpty(file)) return false;
            if (string.IsNullOrEmpty(computerName)) return RxC2RAnyName.IsMatch(file);
            return Regex.IsMatch(file, "^" + Regex.Escape(computerName) + @"-\d{8}-\d{4}[a-z]?\.log$", RegexOptions.IgnoreCase);
        }

        // The setup logs to read: the newest first, up to OfficeLogCount, and none older than OfficeLogDays.
        public static List<string> OfficeLogFiles(string computer, DateTime now)
        {
            bool local = string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer);
            List<string> dirs = new List<string>();
            string name;
            if (local)
            {
                dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp"));
                try { dirs.Add(Path.GetTempPath()); } catch (Exception) { }
                name = Environment.MachineName;
            }
            else
            {
                string host = RemoteLogin.Host(computer);
                dirs.Add(@"\\" + host + @"\admin$\Temp");
                System.Net.IPAddress ip;
                int dot = host.IndexOf('.');
                name = System.Net.IPAddress.TryParse(host, out ip) ? null : dot > 0 ? host.Substring(0, dot) : host;
            }
            List<FileInfo> found = new List<FileInfo>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string d in dirs)
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, "*.log"))
                    {
                        if (!IsOfficeLogName(Path.GetFileName(f), name) || !seen.Add(Path.GetFullPath(f))) continue;
                        FileInfo fi = new FileInfo(f);
                        if (fi.LastWriteTime >= now.AddDays(-OfficeLogDays)) found.Add(fi);
                    }
                }
                catch (Exception) { }
            }
            found.Sort(delegate (FileInfo a, FileInfo b) { return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc); });
            List<string> files = new List<string>();
            foreach (FileInfo fi in found) if (files.Count < OfficeLogCount) files.Add(fi.FullName);
            return files;
        }

        // The columns of a Click-to-Run setup log line (Timestamp, Process, TID, Area, Category, EventID, Level, Message, Correlation),
        // or null when the line is not one.
        public static string[] OfficeColumns(string line)
        {
            if (string.IsNullOrEmpty(line) || line[0] < '0' || line[0] > '9') return null;
            string[] c = line.Split('\t');
            if (c.Length < 8 || c[0].IndexOf('/') < 0 || c[0].IndexOf(':') < 0) return null;
            return c;
        }

        // Is this line worth showing: an error or warning level, a failure or an error code, or the start or end of an install?
        public static bool IsOfficeLogLine(string line)
        {
            string[] c = OfficeColumns(line);
            if (c == null) return false;
            string level = c[6].Trim();
            if (level.Equals("Unexpected", StringComparison.OrdinalIgnoreCase) || level.Equals("Critical", StringComparison.OrdinalIgnoreCase)
                || level.Equals("Error", StringComparison.OrdinalIgnoreCase) || level.Equals("Monitorable", StringComparison.OrdinalIgnoreCase)) return true;
            string msg = c[7];
            return RxC2RFailure.IsMatch(msg) || RxC2RProgress.IsMatch(msg);
        }

        // The lines of one setup log to show, at most max: the first ones and the last ones when there are more.
        public static List<string> OfficeLogLines(string text, int max)
        {
            List<string> all = new List<string>();
            foreach (string raw in (text ?? "").Split('\n'))
            {
                string line = raw.TrimEnd('\r');
                if (IsOfficeLogLine(line)) all.Add(line);
            }
            if (all.Count <= max) return all;
            int head = max / 4;
            List<string> cut = all.GetRange(0, head);
            cut.AddRange(all.GetRange(all.Count - (max - head), max - head));
            return cut;
        }

        // One line of the excerpt: the line as it is, with the log it is from at the end of the message.
        public static string OfficeExcerptLine(string line, string fileName)
        {
            string[] c = OfficeColumns(line);
            if (c == null) return line + "  [Office setup: " + fileName + "]";
            c[7] = c[7].TrimEnd() + "  [Office setup: " + fileName + "]";
            return string.Join("\t", c);
        }

        static string ReadTail(string path, int limit)
        {
            byte[] b;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, fs.Length - limit);
                start -= start % 2;
                fs.Seek(start, SeekOrigin.Begin);
                b = new byte[fs.Length - start];
                int n = 0;
                while (n < b.Length)
                {
                    int r = fs.Read(b, n, b.Length - n);
                    if (r <= 0) break;
                    n += r;
                }
                if (n < b.Length) Array.Resize(ref b, n);
                string text = Decode(b);
                if (start > 0)
                {
                    int nl = text.IndexOf('\n');
                    if (nl >= 0) text = text.Substring(nl + 1);
                }
                return text;
            }
        }

        // Reads the Click-to-Run setup logs of the computer and writes the lines worth showing to one small log per setup log.
        // They are added to the result with the number of lines in each. The setup logs are about Office only, so no term has to be in a line.
        public static void ScanOffice(string computer, FollowResult r, Func<bool> cancelled, Action<string, int, int> progress)
        {
            List<string> files = OfficeLogFiles(computer, DateTime.Now);
            r.OfficeLogs = files.Count;
            int left = OfficeLineLimit;
            bool wrote = false;
            for (int i = 0; i < files.Count && left > 0; i++)
            {
                if (cancelled != null && cancelled()) break;
                string name = Path.GetFileName(files[i]);
                if (progress != null) progress(name, i, files.Count);
                List<string> lines;
                try { lines = OfficeLogLines(ReadTail(files[i], OfficeLogBytes), Math.Min(left, OfficeLineLimit / 2)); }
                catch (Exception) { continue; }
                if (lines.Count == 0) continue;
                left -= lines.Count;
                StringBuilder sb = new StringBuilder();
                sb.Append("Timestamp\tProcess\tTID\tArea\tCategory\tEventID\tLevel\tMessage\tCorrelation\r\n");
                foreach (string l in lines) sb.Append(OfficeExcerptLine(l, name)).Append("\r\n");
                string path = Path.Combine(Path.GetTempPath(), "LogVice-office-" + name);
                try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false)); }
                catch (Exception)
                {
                    path = Path.Combine(Path.GetTempPath(), "LogVice-office-" + Guid.NewGuid().ToString("N").Substring(0, 6) + "-" + name);
                    try { File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false)); }
                    catch (Exception) { continue; }
                }
                r.Files.Add(path);
                r.Hits[path] = lines.Count;
                r.Total += lines.Count;
                wrote = true;
            }
            if (wrote) r.Pattern = string.IsNullOrEmpty(r.Pattern) ? OfficeTag : r.Pattern + "|" + OfficeTag;
        }

        public static string ReadText(string path)
        {
            byte[] b;
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long len = fs.Length;
                if (len > int.MaxValue / 2) len = int.MaxValue / 2;
                b = new byte[len];
                int n = 0;
                while (n < b.Length)
                {
                    int r = fs.Read(b, n, b.Length - n);
                    if (r <= 0) break;
                    n += r;
                }
                if (n < b.Length) Array.Resize(ref b, n);
            }
            return Decode(b);
        }

        static string Decode(byte[] b)
        {
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(b, 2, b.Length - 2);
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
            int zeros = 0, probe = Math.Min(b.Length, 4096);
            for (int i = 1; i < probe; i += 2) if (b[i] == 0) zeros++;
            if (probe > 16 && zeros > probe / 4) return Encoding.Unicode.GetString(b);
            return Encoding.UTF8.GetString(b);
        }

        public static void Expand(string computer, FollowItem item)
        {
            if (item.WmiAppId == null) return;
            ManagementScope sdk = Scope(computer, @"root\ccm\ClientSDK");
            string path = "CCM_Application.Id=\"" + item.WmiAppId.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\",IsMachineTarget=" + (item.WmiAppMachine ? "TRUE" : "FALSE") + ",Revision=\"" + (item.WmiAppRevision ?? "") + "\"";
            using (ManagementObject app = new ManagementObject(sdk, new ManagementPath(path), null))
            {
                app.Get();
                ManagementBaseObject[] dts = app["AppDTs"] as ManagementBaseObject[];
                if (dts == null) return;
                foreach (ManagementBaseObject dt in dts)
                {
                    AddGuidTerms(item, Str(dt, "Id"));
                    dt.Dispose();
                }
            }
        }

        public static FollowResult Scan(string computer, IList<FollowItem> items, bool names, bool events, Func<bool> cancelled, Action<string, int, int> progress)
        {
            foreach (FollowItem it in items)
            {
                try { Expand(computer, it); } catch (Exception) { }
            }
            FollowResult r = Start(items, names);
            if (r.Terms.Count == 0) return r;
            ScanFiles(LogFiles(Folders(computer)), r, cancelled, progress);
            if (AnyOffice(items) && (cancelled == null || !cancelled())) ScanOffice(computer, r, cancelled, progress);
            if (events && (cancelled == null || !cancelled())) ScanEvents(computer, r, cancelled, progress);
            return r;
        }

        public static void ScanEvents(string computer, FollowResult r, Func<bool> cancelled, Action<string, int, int> progress)
        {
            bool local = string.IsNullOrEmpty(computer) || LogLocations.IsLocal(computer);
            string[] low = new string[r.Terms.Count];
            for (int t = 0; t < low.Length; t++) low[t] = r.Terms[t].ToLowerInvariant();
            object session;
            try { session = OpenSession(local ? null : computer); }
            catch (Exception ex)
            {
                r.Note = "Windows events were not searched (" + Short(ex) + ").";
                return;
            }
            int failed = 0;
            for (int c = 0; c < EventChannels.Length; c++)
            {
                if (cancelled != null && cancelled()) break;
                string channel = EventChannels[c];
                if (progress != null) progress(EventLogs.Short(channel) + " events", c, EventChannels.Length);
                int hits;
                try { hits = CountEvents(session, channel, low, cancelled); }
                catch (Exception) { failed++; continue; }
                if (hits <= 0) continue;
                string path = EventLogs.Make(local ? null : computer, channel);
                r.Files.Add(path);
                r.Hits[path] = hits;
                r.Total += hits;
                r.Events += hits;
            }
            if (failed == EventChannels.Length) r.Note = "Windows events could not be read" + (local ? "." : " on " + computer + ". Enable the firewall rule group Remote Event Log Management on it.");
        }

        static object OpenSession(string computer)
        {
            return EventLogs.Session(computer);
        }

        static int CountEvents(object session, string channel, string[] low, Func<bool> cancelled)
        {
            int hits = 0;
            EventLogQuery q = new EventLogQuery(channel, PathType.LogName);
            q.Session = (EventLogSession)session;
            q.ReverseDirection = true;
            try
            {
                using (EventLogReader reader = new EventLogReader(q))
                {
                    for (int n = 0; n < EventLimit; n++)
                    {
                        if ((n & 1023) == 0 && cancelled != null && cancelled()) break;
                        EventRecord e = reader.ReadEvent();
                        if (e == null) break;
                        using (e) if (EventMatches(e, low)) hits++;
                    }
                }
            }
            catch (EventLogNotFoundException) { return 0; }
            return hits;
        }

        static bool EventMatches(EventRecord e, string[] low)
        {
            StringBuilder sb = new StringBuilder();
            try { sb.Append(e.ProviderName).Append(' '); } catch (Exception) { }
            try
            {
                IList<EventProperty> props = e.Properties;
                if (props != null)
                    foreach (EventProperty p in props)
                    {
                        object v = p.Value;
                        if (v != null && !(v is byte[])) sb.Append(Convert.ToString(v, CultureInfo.InvariantCulture)).Append(' ');
                    }
            }
            catch (Exception) { }
            if (!AnyTerm(sb.ToString(), low)) return false;
            string desc = null;
            try { desc = e.FormatDescription(); } catch (Exception) { }
            return string.IsNullOrEmpty(desc) || AnyTerm(desc, low);
        }

        public static bool AnyTerm(string text, string[] lowerTerms)
        {
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string t in lowerTerms) if (t.Length > 0 && Find(text, t, 0) >= 0) return true;
            return false;
        }

        public static void ScanFiles(List<string> files, FollowResult r, Func<bool> cancelled, Action<string, int, int> progress)
        {
            HashSet<int>[] seen = new HashSet<int>[files.Count];
            for (int k = 0; k < seen.Length; k++) seen[k] = new HashSet<int>();
            List<string> derived = new List<string>();
            const int Levels = 3;
            int total = files.Count * (Levels + 1);
            Pass(files, r.Terms, seen, derived, r.Terms, cancelled, progress, 0, total);
            for (int level = 1; level <= Levels && derived.Count > 0; level++)
            {
                if (cancelled != null && cancelled()) break;
                List<string> next = new List<string>();
                List<string> known = new List<string>(r.Terms);
                known.AddRange(derived);
                Pass(files, derived, seen, level < Levels ? next : null, known, cancelled, progress, files.Count * level, total);
                r.Terms.AddRange(derived);
                derived = next;
            }
            for (int k = 0; k < files.Count; k++)
            {
                int n = seen[k].Count;
                if (n == 0) continue;
                r.Files.Add(files[k]);
                r.Hits[files[k]] = n;
                r.Total += n;
            }
            StringBuilder sb = new StringBuilder();
            foreach (string t in r.Terms)
            {
                if (sb.Length > 0) sb.Append('|');
                sb.Append(Regex.Escape(t));
            }
            r.Pattern = sb.ToString();
        }

        public static FollowResult Start(FollowItem item, bool names)
        {
            return Start(new FollowItem[] { item }, names);
        }

        public static FollowResult Start(IList<FollowItem> items, bool names)
        {
            FollowResult r = new FollowResult();
            foreach (FollowItem item in items)
            {
                foreach (string t in item.Terms) if (t.Length >= 4 && !Contains(r.Terms, t)) r.Terms.Add(t);
                string n = (item.Name ?? "").Trim();
                if ((names || item.NameIsTerm) && n.Length >= (item.NameIsTerm ? 4 : 5) && !Contains(r.Terms, n)) r.Terms.Add(n);
            }
            return r;
        }

        static void Pass(List<string> files, List<string> terms, HashSet<int>[] seen, List<string> derived, List<string> known,
            Func<bool> cancelled, Action<string, int, int> progress, int offset, int total)
        {
            string[] low = new string[terms.Count];
            for (int t = 0; t < low.Length; t++) low[t] = terms[t].ToLowerInvariant();
            object gate = new object();
            int done = 0;
            System.Threading.Tasks.ParallelOptions po = new System.Threading.Tasks.ParallelOptions();
            po.MaxDegreeOfParallelism = Math.Max(1, Math.Min(Environment.ProcessorCount, 4));
            System.Threading.Tasks.Parallel.For(0, files.Count, po, delegate (int i, System.Threading.Tasks.ParallelLoopState state)
            {
                if (cancelled != null && cancelled()) { state.Stop(); return; }
                string f = files[i];
                string text;
                try { text = ReadText(f); } catch (Exception) { text = null; }
                List<int> starts = new List<int>();
                List<string> found = derived != null ? new List<string>() : null;
                if (text != null)
                {
                    HashSet<int> mine = seen[i];
                    HashSet<int> local = new HashSet<int>();
                    foreach (string t in low)
                    {
                        if (t.Length == 0) continue;
                        int p = 0;
                        while (p < text.Length)
                        {
                            int h = Find(text, t, p);
                            if (h < 0) break;
                            int ls = h == 0 ? 0 : text.LastIndexOf('\n', h - 1) + 1;
                            int le = text.IndexOf('\n', h);
                            if (le < 0) le = text.Length;
                            bool fresh;
                            lock (mine) fresh = !mine.Contains(ls);
                            if (fresh && local.Add(ls))
                            {
                                starts.Add(ls);
                                if (found != null && found.Count < 40) Derive(text.Substring(ls, le - ls), found, known);
                            }
                            p = le + 1;
                        }
                    }
                    lock (mine) foreach (int ls in starts) mine.Add(ls);
                }
                lock (gate)
                {
                    if (found != null)
                        foreach (string g in found)
                            if (derived.Count < 40 && !Contains(derived, g) && !Contains(known, g)) derived.Add(g);
                    done++;
                    if (progress != null) progress(Path.GetFileName(f), offset + done, total);
                }
            });
        }

        static int Find(string text, string lower, int from)
        {
            char a = lower[0], b = char.ToUpperInvariant(a);
            int n = lower.Length, last = text.Length - n;
            char[] any = a == b ? null : new char[] { a, b };
            int p = from;
            while (p <= last)
            {
                int h = any == null ? text.IndexOf(a, p, last - p + 1) : text.IndexOfAny(any, p, last - p + 1);
                if (h < 0) return -1;
                if (n == 1 || string.Compare(text, h + 1, lower, 1, n - 1, StringComparison.OrdinalIgnoreCase) == 0) return h;
                p = h + 1;
            }
            return -1;
        }

        static void Derive(string line, List<string> derived, List<string> known)
        {
            foreach (Match m in RxContent.Matches(line))
            {
                string g = m.Groups[1].Value;
                if (!Contains(known, g) && !Contains(derived, g)) derived.Add(g);
            }
            if (line.IndexOf("job", StringComparison.OrdinalIgnoreCase) < 0) return;
            foreach (Match m in RxJob.Matches(line))
            {
                string g = m.Groups[1].Value;
                if (!Contains(known, g) && !Contains(derived, g)) derived.Add(g);
            }
        }
    }
}
