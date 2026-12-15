namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // Names for the IDs in Intune logs. A name comes, in this order, from the log itself, from the cache on this PC
    // (%LOCALAPPDATA%\LogVice\names.json, kept per tenant for 7 days) and from Microsoft Graph after the user has signed in.
    // Only IDs go to Graph, and only to look them up.

    public enum NameSource { Log, Cache }

    public sealed class NameEntry
    {
        public string Name;
        // app, script, remediation, profile, policy, compliance or group. Empty for a name from a log.
        public string Kind = "";
        public NameSource Source;
        public DateTime WhenUtc;
        // Graph does not have this ID: it is not asked again until the entry runs out.
        public bool Absent;
    }

    public static class IntuneIds
    {
        public const string Empty = "00000000-0000-0000-0000-000000000000";

        static readonly Regex RxGuid = new Regex("(?<![0-9A-Fa-f])[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}(?![0-9A-Fa-f])", RegexOptions.Compiled);

        public static Regex GuidRx
        {
            get { return RxGuid; }
        }

        // The first ID in a text as lower case, or null. Braces and a revision suffix such as _2 are ignored.
        public static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return null;
            Match m = RxGuid.Match(s);
            return m.Success ? m.Value.ToLowerInvariant() : null;
        }

        static bool Hex(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        // The IDs of a text as they are, one after the other. Written by hand because it runs over every row of a big log:
        // a regular expression over a million rows takes several seconds, this takes a fraction of that.
        static IEnumerable<string> Raw(string text)
        {
            int n = text.Length;
            int dash = text.IndexOf('-', 8);
            while (dash >= 0 && dash + 28 <= n)
            {
                int s = dash - 8;
                if (text[s + 13] == '-' && text[s + 18] == '-' && text[s + 23] == '-' && (s == 0 || !Hex(text[s - 1])) && (s + 36 == n || !Hex(text[s + 36])))
                {
                    bool ok = true;
                    for (int k = 0; k < 36 && ok; k++)
                    {
                        if (k == 8 || k == 13 || k == 18 || k == 23) continue;
                        if (!Hex(text[s + k])) ok = false;
                    }
                    if (ok)
                    {
                        yield return text.Substring(s, 36);
                        dash = text.IndexOf('-', s + 36);
                        continue;
                    }
                }
                dash = text.IndexOf('-', dash + 1);
            }
        }

        // Every different ID in a text, lower case, in the order they appear. The empty ID is not one.
        public static List<string> Extract(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text) || text.Length < 36) return list;
            foreach (string raw in Raw(text))
            {
                string g = raw.ToLowerInvariant();
                if (g == Empty || list.Contains(g)) continue;
                list.Add(g);
            }
            return list;
        }

        public static void Collect(string text, HashSet<string> into, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length < 36 || into.Count >= max) return;
            foreach (string raw in Raw(text))
            {
                string g = raw.ToLowerInvariant();
                if (g == Empty) continue;
                into.Add(g);
                if (into.Count >= max) return;
            }
        }
    }

    // Finds names that the logs themselves give next to an ID.
    public static class LogNames
    {
        // "ID (Name)", as in "Processing app <ID> (Contoso Timesheet 4.2), intent Required".
        static readonly Regex RxParen = new Regex("(?<![0-9A-Fa-f])([0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12})(?![0-9A-Fa-f])[ \\t]*\\(([A-Za-z0-9][^()\\r\\n\"]{1,100}?)\\)", RegexOptions.Compiled);
        static readonly Regex RxNotName = new Regex("^((intent|retry|attempt|revision|version|v[0-9]|rev|exit|error|result|id|user|device|true|false|null|required|available|uninstall)\\b|0x[0-9a-f]+$|[0-9.,]+$)", RegexOptions.Compiled | RegexOptions.IgnoreCase);

        // Adds the pairs of one message to the dictionary (ID lower case, first name wins). Returns how many were new.
        public static int Find(string msg, Dictionary<string, string> into)
        {
            if (string.IsNullOrEmpty(msg) || msg.Length < 40 || into == null) return 0;
            int added = 0;
            if (msg.IndexOf("Name", StringComparison.Ordinal) > 0)
            {
                foreach (Match m in Follow.RxIme.Matches(msg))
                {
                    string id = m.Groups[1].Value.ToLowerInvariant();
                    string n = Clean(m.Groups[2].Value.Replace("\\\\", "\\").Replace("\\/", "/"));
                    if (id.Length == 36 && n != null && !into.ContainsKey(id) && id != IntuneIds.Empty) { into[id] = n; added++; }
                }
            }
            if (msg.IndexOf('(') > 36)
            {
                foreach (Match m in RxParen.Matches(msg))
                {
                    string id = m.Groups[1].Value.ToLowerInvariant();
                    string n = Clean(m.Groups[2].Value);
                    if (n == null || RxNotName.IsMatch(n) || into.ContainsKey(id) || id == IntuneIds.Empty) continue;
                    into[id] = n;
                    added++;
                }
            }
            return added;
        }

        static string Clean(string n)
        {
            n = (n ?? "").Trim();
            if (n.Length < 2) return null;
            if (n.Length > 120) n = n.Substring(0, 119) + "\u2026";
            if (IntuneIds.Normalize(n) != null && n.Length <= 40) return null;
            return n;
        }
    }

    // The saved names, per tenant. Names run out after KeepDays.
    public sealed class NameCacheStore
    {
        public const int Version = 1;
        public const int KeepDays = 7;
        public const int MaxPerTenant = 30000;

        readonly Dictionary<string, Dictionary<string, NameEntry>> tenants = new Dictionary<string, Dictionary<string, NameEntry>>(StringComparer.OrdinalIgnoreCase);
        // The tenant that was read last.
        public string LastTenant;

        public List<string> Tenants()
        {
            return new List<string>(tenants.Keys);
        }

        public int Count(string tenant)
        {
            Dictionary<string, NameEntry> d;
            return tenant != null && tenants.TryGetValue(tenant, out d) ? d.Count : 0;
        }

        public static bool Fresh(NameEntry e, DateTime nowUtc)
        {
            return e != null && nowUtc - e.WhenUtc < TimeSpan.FromDays(KeepDays) && e.WhenUtc <= nowUtc.AddDays(1);
        }

        // The entry of an ID in a tenant, or null when there is none or it has run out.
        public NameEntry Get(string tenant, string id, DateTime nowUtc)
        {
            Dictionary<string, NameEntry> d;
            NameEntry e;
            if (tenant == null || !tenants.TryGetValue(tenant, out d) || !d.TryGetValue(id, out e)) return null;
            return Fresh(e, nowUtc) ? e : null;
        }

        public void Put(string tenant, string id, NameEntry e)
        {
            Dictionary<string, NameEntry> d;
            if (!tenants.TryGetValue(tenant, out d)) { d = new Dictionary<string, NameEntry>(StringComparer.OrdinalIgnoreCase); tenants[tenant] = d; }
            if (d.Count >= MaxPerTenant && !d.ContainsKey(id)) return;
            d[id] = e;
        }

        public int Prune(DateTime nowUtc)
        {
            int n = 0;
            foreach (string t in new List<string>(tenants.Keys))
            {
                Dictionary<string, NameEntry> d = tenants[t];
                foreach (string id in new List<string>(d.Keys))
                    if (!Fresh(d[id], nowUtc)) { d.Remove(id); n++; }
                if (d.Count == 0) tenants.Remove(t);
            }
            return n;
        }

        // Removes one tenant, or everything when tenant is null.
        public void Clear(string tenant)
        {
            if (tenant == null) { tenants.Clear(); LastTenant = null; return; }
            tenants.Remove(tenant);
            if (string.Equals(LastTenant, tenant, StringComparison.OrdinalIgnoreCase)) LastTenant = null;
        }

        public IEnumerable<KeyValuePair<string, NameEntry>> All(string tenant)
        {
            Dictionary<string, NameEntry> d;
            if (tenant != null && tenants.TryGetValue(tenant, out d)) return d;
            return new KeyValuePair<string, NameEntry>[0];
        }

        static readonly DateTime Epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        public string ToJson()
        {
            JsonWriter w = new JsonWriter();
            w.Begin(null);
            w.Num("version", Version);
            w.Str("last", LastTenant);
            w.Begin("tenants");
            foreach (KeyValuePair<string, Dictionary<string, NameEntry>> t in tenants)
            {
                w.Begin(t.Key);
                foreach (KeyValuePair<string, NameEntry> kv in t.Value)
                {
                    w.Begin(kv.Key);
                    w.Str("n", kv.Value.Absent ? "" : kv.Value.Name);
                    w.Str("k", kv.Value.Kind);
                    w.Num("t", (long)(kv.Value.WhenUtc - Epoch).TotalSeconds);
                    w.End();
                }
                w.End();
            }
            w.End();
            w.End();
            return w.ToString();
        }

        // Reads a saved file. Anything that is not the expected shape is left out, and a newer version is not read.
        public static NameCacheStore Parse(string json)
        {
            NameCacheStore s = new NameCacheStore();
            Dictionary<string, object> root = null;
            try { root = Json.Parse(json) as Dictionary<string, object>; }
            catch (Exception) { }
            if (root == null) return s;
            long? v = Json.Long(Json.Get(root, "version"));
            if (!v.HasValue || v.Value != Version) return s;
            string last = Json.Get(root, "last") as string;
            Dictionary<string, object> ts = Json.Get(root, "tenants") as Dictionary<string, object>;
            if (ts == null) return s;
            foreach (KeyValuePair<string, object> t in ts)
            {
                Dictionary<string, object> names = t.Value as Dictionary<string, object>;
                if (names == null || !SignInConfig.IsGuid(t.Key)) continue;
                foreach (KeyValuePair<string, object> kv in names)
                {
                    Dictionary<string, object> o = kv.Value as Dictionary<string, object>;
                    string id = IntuneIds.Normalize(kv.Key);
                    long? when = o == null ? null : Json.Long(Json.Get(o, "t"));
                    if (o == null || id == null || !when.HasValue) continue;
                    NameEntry e = new NameEntry();
                    e.Name = Json.Get(o, "n") as string ?? "";
                    e.Kind = Json.Get(o, "k") as string ?? "";
                    e.Source = NameSource.Cache;
                    e.WhenUtc = Epoch.AddSeconds(when.Value);
                    e.Absent = e.Name.Length == 0;
                    s.Put(t.Key.ToLowerInvariant(), id, e);
                }
            }
            if (last != null && s.tenants.ContainsKey(last)) s.LastTenant = last;
            return s;
        }
    }

    // Every name LogVice knows right now: the names from the logs and the cache of the active tenant.
    public sealed class NameBook
    {
        // Names read from logs are kept in memory only. A huge log with a different name for every ID must not grow it without end.
        const int MaxLogNames = 100000;
        readonly object sync = new object();
        readonly Dictionary<string, NameEntry> log = new Dictionary<string, NameEntry>(StringComparer.Ordinal);
        NameCacheStore cache = new NameCacheStore();
        readonly string path;
        string tenant;
        volatile int version;
        // A book that is never saved, for the demo logs and tests.
        public bool Memory;
        public Func<DateTime> Clock = delegate { return DateTime.UtcNow; };

        public NameBook(string cachePath)
        {
            path = cachePath;
        }

        public static string DefaultPath()
        {
            string root = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrEmpty(root)) root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(Path.Combine(root, "LogVice"), "names.json");
        }

        // Changes with every new name, so a screen knows when to draw again.
        public int Version
        {
            get { return version; }
        }

        public void Load()
        {
            if (Memory || path == null) return;
            try
            {
                if (!File.Exists(path) || new FileInfo(path).Length > 64 * 1024 * 1024) return;
                NameCacheStore s = NameCacheStore.Parse(File.ReadAllText(path, Encoding.UTF8));
                s.Prune(Clock());
                lock (sync) { cache = s; version++; }
            }
            catch (Exception) { }
        }

        public bool Save()
        {
            if (Memory || path == null) return false;
            try
            {
                string json;
                lock (sync) json = cache.ToJson();
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string tmp = path + ".tmp";
                File.WriteAllText(tmp, json, new UTF8Encoding(false));
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
                return true;
            }
            catch (Exception) { return false; }
        }

        // The tenant whose cached names are used: the one set from the sign-in, else the one read last, else the only one saved.
        public string ActiveTenant
        {
            get
            {
                lock (sync)
                {
                    if (tenant != null) return tenant;
                    if (cache.LastTenant != null) return cache.LastTenant;
                    List<string> all = cache.Tenants();
                    return all.Count == 1 ? all[0] : null;
                }
            }
        }

        public void SetTenant(string t)
        {
            lock (sync)
            {
                string n = SignInConfig.IsGuid(t) ? SignInConfig.CleanGuid(t) : null;
                if (n == tenant) return;
                tenant = n;
                version++;
            }
        }

        public bool AddLog(string id, string name)
        {
            lock (sync)
            {
                NameEntry e;
                if (log.TryGetValue(id, out e) || log.Count >= MaxLogNames) return false;
                e = new NameEntry();
                e.Name = name;
                e.Source = NameSource.Log;
                e.WhenUtc = Clock();
                log[id] = e;
                version++;
                return true;
            }
        }

        // The names in a message. Returns how many were new.
        public int Learn(string msg)
        {
            Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.Ordinal);
            if (LogNames.Find(msg, found) == 0) return 0;
            int n = 0;
            foreach (KeyValuePair<string, string> kv in found) if (AddLog(kv.Key, kv.Value)) n++;
            return n;
        }

        // The name of an ID, from the logs first and then the cache. Null when there is none (also for an ID that Intune does not have).
        public NameEntry Find(string id)
        {
            if (id == null) return null;
            lock (sync)
            {
                NameEntry e;
                if (log.TryGetValue(id, out e)) return e;
                string t = ActiveTenantLocked();
                e = cache.Get(t, id, Clock());
                return e != null && !e.Absent ? e : null;
            }
        }

        // True when the cache says Graph does not have this ID, so it need not be asked.
        public bool IsAbsent(string id)
        {
            lock (sync)
            {
                NameEntry e = cache.Get(ActiveTenantLocked(), id, Clock());
                return e != null && e.Absent;
            }
        }

        string ActiveTenantLocked()
        {
            if (tenant != null) return tenant;
            if (cache.LastTenant != null) return cache.LastTenant;
            List<string> all = cache.Tenants();
            return all.Count == 1 ? all[0] : null;
        }

        public int Count
        {
            get
            {
                lock (sync) return log.Count + cache.Count(ActiveTenantLocked());
            }
        }

        public int CachedCount(string t)
        {
            lock (sync) return cache.Count(t);
        }

        public List<string> Tenants()
        {
            lock (sync) return cache.Tenants();
        }

        // Merges the names of a read into the cache of a tenant, makes it the active one and saves.
        public void Store(string tenantId, Dictionary<string, NameEntry> names)
        {
            string t = SignInConfig.IsGuid(tenantId) ? SignInConfig.CleanGuid(tenantId) : null;
            if (t == null) return;
            lock (sync)
            {
                foreach (KeyValuePair<string, NameEntry> kv in names) cache.Put(t, kv.Key, kv.Value);
                cache.LastTenant = t;
                tenant = t;
                version++;
            }
            Save();
        }

        public void ClearCache(string tenantId)
        {
            lock (sync)
            {
                cache.Clear(tenantId);
                version++;
            }
            Save();
        }

        // The IDs whose name passes the test, at most max of them. The test runs outside the lock: it may be a user's regular
        // expression, and the log list asks the book for names while it draws.
        public List<string> IdsWhere(Func<string, bool> test, int max)
        {
            List<KeyValuePair<string, string>> names = new List<KeyValuePair<string, string>>();
            lock (sync)
            {
                foreach (KeyValuePair<string, NameEntry> kv in log) names.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.Name));
                DateTime now = Clock();
                foreach (KeyValuePair<string, NameEntry> kv in cache.All(ActiveTenantLocked()))
                    if (!kv.Value.Absent && NameCacheStore.Fresh(kv.Value, now) && !log.ContainsKey(kv.Key)) names.Add(new KeyValuePair<string, string>(kv.Key, kv.Value.Name));
            }
            List<string> ids = new List<string>();
            foreach (KeyValuePair<string, string> kv in names)
            {
                if (ids.Count >= max) break;
                if (test(kv.Value)) ids.Add(kv.Key);
            }
            return ids;
        }
    }

    public sealed class NameReadResult
    {
        public Dictionary<string, NameEntry> Names = new Dictionary<string, NameEntry>(StringComparer.Ordinal);
        public int FromLists, FromGroups, Absent, Calls;
        // Plain sentences for what could not be read.
        public List<string> Problems = new List<string>();
    }

    // Reads names from Microsoft Graph: the lists of apps, scripts, remediations, profiles, settings policies and compliance
    // policies with their names only, and then the groups among the IDs that are still without a name.
    public static class NameReader
    {
        public static readonly string[][] Lists =
        {
            new string[] { "apps", "app", "/beta/deviceAppManagement/mobileApps?$select=id,displayName", "displayName" },
            new string[] { "platform scripts", "script", "/beta/deviceManagement/deviceManagementScripts?$select=id,displayName", "displayName" },
            new string[] { "remediations", "remediation", "/beta/deviceManagement/deviceHealthScripts?$select=id,displayName", "displayName" },
            new string[] { "device configuration profiles", "profile", "/beta/deviceManagement/deviceConfigurations?$select=id,displayName", "displayName" },
            new string[] { "settings catalog policies", "policy", "/beta/deviceManagement/configurationPolicies?$select=id,name", "name" },
            new string[] { "compliance policies", "compliance", "/beta/deviceManagement/deviceCompliancePolicies?$select=id,displayName", "displayName" }
        };

        public const string GroupsPath = "/v1.0/directoryObjects/getByIds?$select=id,displayName";
        public const int MaxPages = 100;
        public const int BatchSize = 100;
        public const int MaxGroupIds = 2000;
        // A short pause between calls in a loop, so a long list does not trip the throttle. Tests set it to 0.
        public static int PauseMs = 120;

        // wanted: the IDs seen in the logs. The lists are always read in full, so every name of the tenant is cached.
        // An ID that no list and no group has is saved as absent, but only when every call worked.
        public static NameReadResult Read(IGraphApi api, ICollection<string> wanted, DateTime nowUtc, WaitHandle cancel)
        {
            NameReadResult res = new NameReadResult();
            bool complete = true;
            for (int i = 0; i < Lists.Length; i++)
            {
                try { ReadList(api, Lists[i], res, nowUtc, cancel); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { complete = false; Problem(res, ex); }
            }
            List<string> todo = new List<string>();
            if (wanted != null)
                foreach (string id in wanted)
                    if (id != null && !res.Names.ContainsKey(id) && !todo.Contains(id)) todo.Add(id);
            if (todo.Count > MaxGroupIds)
            {
                res.Problems.Add("More than " + MaxGroupIds + " IDs have no name yet. The rest are asked next time.");
                todo.RemoveRange(MaxGroupIds, todo.Count - MaxGroupIds);
                complete = false;
            }
            for (int at = 0; at < todo.Count; at += BatchSize)
            {
                Check(cancel);
                Pause(cancel);
                List<string> batch = todo.GetRange(at, Math.Min(BatchSize, todo.Count - at));
                try { ReadGroups(api, batch, res, nowUtc); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    complete = false;
                    Problem(res, ex);
                    GraphException ge = ex as GraphException;
                    if (ge != null && ge.Throttled) break;
                }
            }
            if (complete)
            {
                foreach (string id in todo)
                {
                    if (res.Names.ContainsKey(id)) continue;
                    NameEntry e = new NameEntry();
                    e.Name = "";
                    e.Absent = true;
                    e.Source = NameSource.Cache;
                    e.WhenUtc = nowUtc;
                    res.Names[id] = e;
                    res.Absent++;
                }
            }
            return res;
        }

        static void ReadList(IGraphApi api, string[] list, NameReadResult res, DateTime nowUtc, WaitHandle cancel)
        {
            string url = list[2];
            int pages = 0;
            while (!string.IsNullOrEmpty(url) && pages++ < MaxPages)
            {
                Check(cancel);
                if (pages > 1) Pause(cancel);
                res.Calls++;
                GraphReply r = api.Get(url);
                if (r.Status < 200 || r.Status >= 300) throw GraphErrors.Fail(r, "the names of " + list[0], "DeviceManagementApps.Read.All, DeviceManagementScripts.Read.All or DeviceManagementConfiguration.Read.All");
                List<object> value = Json.Get(r.Json, "value") as List<object>;
                if (value != null)
                {
                    foreach (object o in value)
                    {
                        Dictionary<string, object> item = o as Dictionary<string, object>;
                        string id = item == null ? null : IntuneIds.Normalize(Json.Text(Json.Get(item, "id")));
                        string name = item == null ? null : Json.Get(item, list[3]) as string;
                        if (id == null || string.IsNullOrEmpty(name)) continue;
                        res.Names[id] = Make(name, list[1], nowUtc);
                        res.FromLists++;
                    }
                }
                string next = r.Json == null ? null : Json.Get(r.Json, "@odata.nextLink") as string;
                // The next page is read only from Microsoft Graph, because the sign-in goes with every call.
                if (next != null && !NetSafety.IsGraphUrl(next)) throw new GraphException("The list of " + list[0] + " pointed to an address outside Microsoft Graph, so it was not followed.");
                url = next;
            }
        }

        // Only the IDs go to Graph, in one call for up to BatchSize of them.
        static void ReadGroups(IGraphApi api, List<string> ids, NameReadResult res, DateTime nowUtc)
        {
            StringBuilder b = new StringBuilder("{\"ids\":[");
            for (int i = 0; i < ids.Count; i++)
            {
                if (i > 0) b.Append(',');
                b.Append('"').Append(ids[i]).Append('"');
            }
            b.Append("],\"types\":[\"group\"]}");
            res.Calls++;
            GraphReply r = api.Post(GroupsPath, b.ToString());
            if (r.Status < 200 || r.Status >= 300) throw GraphErrors.Fail(r, "the names of groups", "Group.Read.All");
            List<object> value = Json.Get(r.Json, "value") as List<object>;
            if (value == null) return;
            foreach (object o in value)
            {
                Dictionary<string, object> item = o as Dictionary<string, object>;
                string id = item == null ? null : IntuneIds.Normalize(Json.Text(Json.Get(item, "id")));
                string name = item == null ? null : Json.Get(item, "displayName") as string;
                if (id == null || string.IsNullOrEmpty(name)) continue;
                res.Names[id] = Make(name, "group", nowUtc);
                res.FromGroups++;
            }
        }

        static NameEntry Make(string name, string kind, DateTime nowUtc)
        {
            NameEntry e = new NameEntry();
            e.Name = name.Length > 120 ? name.Substring(0, 119) + "\u2026" : name;
            e.Kind = kind;
            e.Source = NameSource.Cache;
            e.WhenUtc = nowUtc;
            return e;
        }

        static void Problem(NameReadResult res, Exception ex)
        {
            string text = GraphErrors.Sentence(ex);
            if (!res.Problems.Contains(text)) res.Problems.Add(text);
        }

        static void Pause(WaitHandle cancel)
        {
            if (PauseMs <= 0) return;
            if (cancel != null) { if (cancel.WaitOne(PauseMs)) throw new OperationCanceledException(); }
            else Thread.Sleep(PauseMs);
        }

        static void Check(WaitHandle cancel)
        {
            if (cancel != null && cancel.WaitOne(0)) throw new OperationCanceledException();
        }
    }

    // One ID of an entry as the detail pane lists it.
    public sealed class IdLine
    {
        public string Id;
        // Null when no name is known.
        public string Name;
        public string Kind = "";
        public NameSource Source;
    }

    // What the window uses: the one book of this run, and the ways to show it.
    public static class IdNames
    {
        public const string ShowPref = "IdNames";
        public const int MaxIdsInEntry = 12;

        public static NameBook Book = new NameBook(NameBook.DefaultPath());

        // Names are drawn next to IDs. Off by a setting, and off when the organization turned the lookup off.
        public static bool Enabled
        {
            get
            {
                int now = Environment.TickCount;
                if (enabledAt == 0 || now - enabledAt > 1000 || now - enabledAt < 0)
                {
                    enabled = Settings.GetBool(ShowPref, true);
                    enabledAt = now == 0 ? 1 : now;
                }
                return enabled;
            }
        }

        static int enabledAt;
        static bool enabled = true;

        // Reads the setting again at the next use.
        public static void Reload()
        {
            enabledAt = 0;
        }

        static NameBook real, demo;

        // The demo logs use a book of their own that is never saved. Leaving the demo brings the real book back.
        public static void UseDemo(bool on)
        {
            if (on)
            {
                if (demo == null)
                {
                    demo = new NameBook(null);
                    demo.Memory = true;
                    DemoNames.Seed(demo);
                }
                if (!ReferenceEquals(Book, demo)) { real = Book; Book = demo; }
            }
            else if (real != null)
            {
                Book = real;
                real = null;
            }
        }

        // The sign-in and the lookup in Intune are hidden by the policy.
        public static bool GraphOff
        {
            get { return GraphPolicy.SignInOff; }
        }

        public static bool Active
        {
            get { return Enabled && Book.Count > 0; }
        }

        // "ab12cd34 \u00B7 Contoso Timesheet 4.2" for an ID with a name.
        public static string Short(string id, string name)
        {
            return id.Substring(0, 8) + "\u2026 \u00B7 " + name;
        }

        // The message as the log list draws it: every ID that has a name shows its first eight characters and the name.
        public static string Display(string msg)
        {
            if (string.IsNullOrEmpty(msg) || msg.Length < 36 || !Active) return msg;
            return IntuneIds.GuidRx.Replace(msg, delegate (Match m)
            {
                NameEntry e = Book.Find(m.Value.ToLowerInvariant());
                return e == null ? m.Value : Short(m.Value.ToLowerInvariant(), e.Name);
            });
        }

        // The IDs of an entry, with their names where known.
        public static List<IdLine> InEntry(string msg)
        {
            List<IdLine> lines = new List<IdLine>();
            foreach (string id in IntuneIds.Extract(msg))
            {
                if (lines.Count >= MaxIdsInEntry) break;
                IdLine l = new IdLine();
                l.Id = id;
                NameEntry e = Book.Find(id);
                if (e != null) { l.Name = e.Name; l.Kind = e.Kind; l.Source = e.Source; }
                lines.Add(l);
            }
            return lines;
        }

        // Find and Filter also match the names: the pattern gets the IDs whose name it matches as a second way to match.
        public static Regex Widen(Regex rx)
        {
            if (rx == null || !Active) return rx;
            List<string> ids = Book.IdsWhere(delegate (string name) { return rx.IsMatch(name); }, 200);
            if (ids.Count == 0) return rx;
            return new Regex("(?:" + rx.ToString() + ")|" + string.Join("|", ids.ToArray()), rx.Options);
        }

        // How many of these IDs have no name and are not known to be absent from Intune.
        public static int Unnamed(IEnumerable<string> ids)
        {
            int n = 0;
            foreach (string id in ids) if (Book.Find(id) == null && !Book.IsAbsent(id)) n++;
            return n;
        }
    }

    // The names of the made-up IDs in the demo logs, as if Intune had given them.
    public static class DemoNames
    {
        public const string Tenant = "5b0e0f3a-1c2d-4e5f-8a9b-0c1d2e3f4a5b";
        public const string Policy = "a3b4c5d6-e7f8-4a9b-8c0d-1e2f3a4b5c6d";
        public const string Script1 = "b4c5d6e7-f8a9-4b0c-9d1e-2f3a4b5c6d7e";
        public const string Remediation = "c5d6e7f8-a9b0-4c1d-8e2f-3a4b5c6d7e8f";
        public const string Script3 = "d6e7f8a9-b0c1-4d2e-9f3a-4b5c6d7e8f90";

        // The made-up ID for a slot, whatever random one the demo made. The demo calls this so its random numbers stay in step.
        public static string Fixed(int slot, string random)
        {
            return slot == 13 ? Policy : slot == 15 ? Script1 : slot == 16 ? Remediation : slot == 17 ? Script3 : random;
        }

        public static void Seed(NameBook book)
        {
            Dictionary<string, NameEntry> d = new Dictionary<string, NameEntry>(StringComparer.Ordinal);
            Add(d, Policy, "Contoso Baseline Security Policy", "policy");
            Add(d, Script1, "Map network drives", "script");
            Add(d, Remediation, "Free up disk space", "remediation");
            Add(d, Script3, "Set BitLocker policy", "script");
            book.Store(Tenant, d);
        }

        static void Add(Dictionary<string, NameEntry> d, string id, string name, string kind)
        {
            NameEntry e = new NameEntry();
            e.Name = name;
            e.Kind = kind;
            e.Source = NameSource.Cache;
            e.WhenUtc = DateTime.UtcNow;
            d[id] = e;
        }
    }
}
