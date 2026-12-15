namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // Names for Intune IDs, the Graph port and the sign-in rules. Nothing here reaches the network: the Graph is a fake.
    static partial class Program
    {
        const string IdA = "a1b2c3d4-e5f6-4a7b-8c9d-0e1f2a3b4c5d";
        const string IdB = "b2c3d4e5-f6a7-4b8c-9d0e-1f2a3b4c5d6e";
        const string IdC = "c3d4e5f6-a7b8-4c9d-8e1f-2a3b4c5d6e7f";
        const string TenantOne = "11111111-2222-4333-8444-555555555555";
        const string TenantTwo = "66666666-7777-4888-9999-aaaaaaaaaaaa";

        // Answers the way Microsoft Graph does, from a table. Every call is recorded.
        sealed class FakeGraph : IGraphApi
        {
            public readonly List<string> Gets = new List<string>(), Posts = new List<string>(), PostBodies = new List<string>();
            public readonly Dictionary<string, string> Answers = new Dictionary<string, string>();
            public readonly Dictionary<string, int> Statuses = new Dictionary<string, int>();
            public readonly Dictionary<string, string> Groups = new Dictionary<string, string>();

            public GraphReply Get(string pathOrUrl)
            {
                Gets.Add(pathOrUrl);
                GraphReply r = new GraphReply();
                int st;
                r.Status = Statuses.TryGetValue(pathOrUrl, out st) ? st : 200;
                string json;
                if (Answers.TryGetValue(pathOrUrl, out json)) r.Json = Json.Parse(json) as Dictionary<string, object>;
                else r.Json = Json.Parse("{\"value\":[]}") as Dictionary<string, object>;
                return r;
            }

            public GraphReply Post(string path, string jsonBody)
            {
                Posts.Add(path);
                PostBodies.Add(jsonBody);
                Dictionary<string, object> body = Json.Parse(jsonBody) as Dictionary<string, object>;
                List<object> ids = Json.Get(body, "ids") as List<object>;
                StringBuilder b = new StringBuilder("{\"value\":[");
                bool first = true;
                foreach (object o in ids)
                {
                    string name;
                    if (!Groups.TryGetValue((string)o, out name)) continue;
                    if (!first) b.Append(',');
                    first = false;
                    b.Append("{\"id\":\"" + o + "\",\"displayName\":\"" + name + "\"}");
                }
                b.Append("]}");
                GraphReply r = new GraphReply();
                r.Status = 200;
                r.Json = Json.Parse(b.ToString()) as Dictionary<string, object>;
                return r;
            }
        }

        static string ListJson(params string[] idName)
        {
            StringBuilder b = new StringBuilder("{\"value\":[");
            for (int i = 0; i + 1 < idName.Length; i += 2)
            {
                if (i > 0) b.Append(',');
                b.Append("{\"id\":\"" + idName[i] + "\",\"displayName\":\"" + idName[i + 1] + "\",\"name\":\"" + idName[i + 1] + "\"}");
            }
            return b.Append("]}").ToString();
        }

        static string NamesTemp()
        {
            return Path.Combine(Tmp(), "names.json");
        }

        static NameEntry GraphEntry(string name, DateTime when)
        {
            NameEntry e = new NameEntry();
            e.Name = name;
            e.Kind = "app";
            e.Source = NameSource.Cache;
            e.WhenUtc = when;
            return e;
        }

        static void IntuneIdExtraction()
        {
            string text = "Processing app {" + IdA.ToUpperInvariant() + "} in C:\\IMECache\\" + IdB + "_2\\setup.exe, again " + IdA + " and " + IntuneIds.Empty + " and 1234567-89ab-4cde-8f01-23456789abcdef";
            List<string> ids = IntuneIds.Extract(text);
            Check(ids.Count == 2 && ids[0] == IdA && ids[1] == IdB, "IDs are found in capitals, in braces and with a revision suffix, once each, and the empty ID is not one");
            Check(IntuneIds.Normalize("{" + IdC.ToUpperInvariant() + "}_3") == IdC && IntuneIds.Normalize("no id here") == null && IntuneIds.Normalize(null) == null, "an ID is cleaned to lower case");
            Check(IntuneIds.Extract("abc").Count == 0 && IntuneIds.Extract(null).Count == 0, "a text without IDs gives none");
            HashSet<string> set = new HashSet<string>();
            IntuneIds.Collect(text, set, 1);
            Check(set.Count == 1, "collecting stops at the limit");

            Dictionary<string, string> found = new Dictionary<string, string>();
            string json = "Get policies = [{\\\"Id\\\":\\\"" + IdA + "\\\",\\\"Name\\\":\\\"Contoso Timesheet 4.2\\\",\\\"Version\\\":1},{\"Id\":\"" + IdB + "\",\"Name\":\"Fabrikam \\\\ Reader\",\"Version\":2}]";
            LogNames.Find(json, found);
            Check(found.Count == 2 && found[IdA] == "Contoso Timesheet 4.2" && found[IdB] == "Fabrikam \\ Reader", "names come from the Id and Name pairs of Intune logs");
            found.Clear();
            LogNames.Find("[Win32App][V3Processor] Processing app " + IdC + " (Woodgrove VPN Client 5.2), intent Required", found);
            Check(found.Count == 1 && found[IdC] == "Woodgrove VPN Client 5.2", "names come from an ID followed by a name in brackets");
            found.Clear();
            LogNames.Find("[Win32App] Reporting app " + IdC + " (intent Required) state and more text to pass the length test", found);
            LogNames.Find("[Win32App] Reporting app " + IdC + " (0x87D1041C) state and more text to pass the length test", found);
            Check(found.Count == 0, "words such as intent and codes in brackets are not names");
        }

        static void IntuneNameOrder()
        {
            string path = NamesTemp();
            DateTime now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            NameBook book = new NameBook(path);
            book.Clock = delegate { return now; };
            Dictionary<string, NameEntry> read = new Dictionary<string, NameEntry>();
            read[IdA] = GraphEntry("Graph name of A", now);
            read[IdB] = GraphEntry("Graph name of B", now);
            book.Store(TenantOne, read);
            Check(book.Find(IdA).Name == "Graph name of A" && book.Find(IdA).Source == NameSource.Cache, "a saved name is used when the log has none");
            book.AddLog(IdA, "Log name of A");
            Check(book.Find(IdA).Name == "Log name of A" && book.Find(IdA).Source == NameSource.Log && book.Find(IdB).Name == "Graph name of B", "the log comes before the saved names");
            Check(book.Find(IdC) == null && book.Find(null) == null, "an ID without a name has none");
            Check(!book.AddLog(IdA, "Another name"), "the first name from the logs stays");

            // The cache is per tenant and survives a restart.
            Dictionary<string, NameEntry> other = new Dictionary<string, NameEntry>();
            other[IdC] = GraphEntry("Tenant two app", now);
            book.Store(TenantTwo, other);
            NameBook again = new NameBook(path);
            again.Clock = delegate { return now; };
            again.Load();
            Check(again.ActiveTenant == TenantTwo && again.Find(IdC) != null && again.Find(IdB) == null, "the cache is kept per tenant, and the tenant read last is used");
            again.SetTenant(TenantOne);
            Check(again.Find(IdB).Name == "Graph name of B" && again.Find(IdC) == null && again.CachedCount(TenantOne) == 2 && again.CachedCount(TenantTwo) == 1, "another tenant has its own names");
            Check(again.Tenants().Count == 2, "both tenants are in the file");

            // Names run out after seven days.
            NameBook late = new NameBook(path);
            late.Clock = delegate { return now.AddDays(6); };
            late.Load();
            late.SetTenant(TenantOne);
            Check(late.Find(IdA) != null, "a name is still used after six days");
            NameBook gone = new NameBook(path);
            gone.Clock = delegate { return now.AddDays(8); };
            gone.Load();
            gone.SetTenant(TenantOne);
            Check(gone.Find(IdA) == null && gone.Count == 0 && gone.Tenants().Count == 0, "a name is not used after seven days, and the file is read without it");

            // A file that is not ours, or newer, is left out without an error.
            File.WriteAllText(path, "not json at all");
            NameBook bad = new NameBook(path);
            bad.Load();
            File.WriteAllText(path, "{\"version\": 99, \"tenants\": {}}");
            NameBook newer = new NameBook(path);
            newer.Load();
            Check(bad.Count == 0 && newer.Count == 0, "a damaged or newer cache file is ignored");
            again.ClearCache(null);
            Check(again.Count == 0 && again.Tenants().Count == 0, "Clear the cache removes every tenant");
            try { Directory.Delete(Path.GetDirectoryName(path), true); } catch (Exception) { }
        }

        static void IntuneAbsentIds()
        {
            DateTime now = DateTime.UtcNow;
            NameBook book = new NameBook(null);
            book.Memory = true;
            Dictionary<string, NameEntry> d = new Dictionary<string, NameEntry>();
            NameEntry gone = new NameEntry();
            gone.Name = "";
            gone.Absent = true;
            gone.WhenUtc = now;
            d[IdA] = gone;
            book.Store(TenantOne, d);
            Check(book.Find(IdA) == null && book.IsAbsent(IdA) && !book.IsAbsent(IdB), "an ID that Intune does not have is remembered, and shows no name");
        }

        static void IntuneNameReading()
        {
            // The lists first, with a second page, and then the groups among what is left.
            FakeGraph g = new FakeGraph();
            string appsUrl = NameReader.Lists[0][2];
            string next = "https://graph.microsoft.com/beta/deviceAppManagement/mobileApps?$select=id,displayName&$skiptoken=2";
            g.Answers[appsUrl] = "{\"value\":[{\"id\":\"" + IdA + "\",\"displayName\":\"Contoso Timesheet 4.2\"}],\"@odata.nextLink\":\"" + next + "\"}";
            g.Answers[next] = ListJson(IdB, "Fabrikam Reader");
            g.Answers[NameReader.Lists[4][2]] = "{\"value\":[{\"id\":\"" + IdC + "\",\"name\":\"Windows hardening\"}]}";
            string grp = "d4e5f6a7-b8c9-4d0e-9f1a-2b3c4d5e6f70";
            g.Groups[grp] = "Contoso All Laptops";
            NameReader.PauseMs = 0;
            List<string> want = new List<string> { IdA, grp, "e5f6a7b8-c9d0-4e1f-8a2b-3c4d5e6f7081" };
            DateTime now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
            NameReadResult r = NameReader.Read(g, want, now, null);
            Check(r.Names[IdA].Name == "Contoso Timesheet 4.2" && r.Names[IdA].Kind == "app" && r.Names[IdB].Name == "Fabrikam Reader", "names come from the lists, over every page");
            Check(r.Names[IdC].Name == "Windows hardening" && r.Names[IdC].Kind == "policy", "a settings policy is named by its name field");
            Check(r.Names[grp].Name == "Contoso All Laptops" && r.Names[grp].Kind == "group", "a group is named by looking its ID up");
            Check(r.Names["e5f6a7b8-c9d0-4e1f-8a2b-3c4d5e6f7081"].Absent && r.Absent == 1, "an ID that no list and no group has is saved as absent");
            Check(!r.Names.ContainsKey(IdA) || !r.Names[IdA].Absent, "an ID from a list is not absent");
            Check(g.Gets.Count == NameReader.Lists.Length + 1 && g.Posts.Count == 1, "six lists, one more page and one group call (" + g.Gets.Count + " reads, " + g.Posts.Count + " lookups)");
            bool readOnly = true;
            foreach (string u in g.Gets) if (!u.StartsWith("https://graph.microsoft.com/", StringComparison.Ordinal) && !u.StartsWith("/beta/", StringComparison.Ordinal)) readOnly = false;
            Check(readOnly && g.Posts[0] == NameReader.GroupsPath, "reads go to Graph lists, and the one POST is the lookup of groups by ID");

            // Many IDs go in batches, and only IDs are sent.
            FakeGraph many = new FakeGraph();
            List<string> ids = new List<string>();
            for (int i = 0; i < 250; i++) ids.Add(Guid.NewGuid().ToString());
            NameReadResult rm = NameReader.Read(many, ids, now, null);
            Check(many.Posts.Count == 3, "250 IDs are looked up in three calls of at most 100");
            bool onlyIds = true;
            Regex shape = new Regex("^\\{\"ids\":\\[\"[0-9a-f-]{36}\"(,\"[0-9a-f-]{36}\")*\\],\"types\":\\[\"group\"\\]\\}$");
            int sent = 0;
            foreach (string body in many.PostBodies)
            {
                if (!shape.IsMatch(body)) onlyIds = false;
                sent += Regex.Matches(body, "[0-9a-f]{8}-").Count;
            }
            Check(onlyIds && sent == 250, "a lookup carries only the IDs, nothing from the logs");
            Check(rm.Absent == 250, "IDs nobody knows are saved as absent so they are not asked again");

            // A failed list means nothing is saved as absent.
            FakeGraph denied = new FakeGraph();
            denied.Statuses[NameReader.Lists[0][2]] = 403;
            NameReadResult rd = NameReader.Read(denied, new List<string> { IdA }, now, null);
            Check(rd.Problems.Count == 1 && rd.Absent == 0 && !rd.Names.ContainsKey(IdA), "when a list is refused, the problem is said in one sentence and no ID is called absent");
            Check(rd.Problems[0].IndexOf("Access denied", StringComparison.Ordinal) >= 0 && rd.Problems[0].IndexOf('{') < 0, "the sentence is plain");

            // A next page outside Graph is not followed, and the sign-in does not go with it.
            FakeGraph evil = new FakeGraph();
            evil.Answers[NameReader.Lists[0][2]] = "{\"value\":[],\"@odata.nextLink\":\"https://evil.example/steal\"}";
            NameReadResult re = NameReader.Read(evil, null, now, null);
            bool followed = false;
            foreach (string u in evil.Gets) if (u.IndexOf("evil.example", StringComparison.Ordinal) >= 0) followed = true;
            Check(!followed && re.Problems.Count == 1, "a next page on another host is not followed");

            // Cancel stops the read.
            ManualResetEvent stop = new ManualResetEvent(true);
            bool cancelled = false;
            try { NameReader.Read(new FakeGraph(), null, now, stop); }
            catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "a read stops when it is cancelled");
            NameReader.PauseMs = 120;
        }

        static void IntuneNameDisplay()
        {
            NameBook saved = IdNames.Book;
            try
            {
                NameBook book = new NameBook(null);
                book.Memory = true;
                IdNames.Book = book;
                Check(IdNames.Display("Processing app " + IdA + " now") == "Processing app " + IdA + " now", "nothing changes while no name is known");
                book.AddLog(IdA, "Contoso Timesheet 4.2");
                string shown = IdNames.Display("Processing app " + IdA.ToUpperInvariant() + " now, not " + IdB);
                Check(shown == "Processing app " + IdA.Substring(0, 8) + "\u2026 \u00B7 Contoso Timesheet 4.2 now, not " + IdB, "a known ID shows its first characters and its name (" + shown + ")");
                List<IdLine> lines = IdNames.InEntry("a " + IdA + " b " + IdB + " c " + IdA);
                Check(lines.Count == 2 && lines[0].Name == "Contoso Timesheet 4.2" && lines[0].Source == NameSource.Log && lines[1].Name == null, "the list of an entry names what it can and keeps the others");
                Check(IdNames.Unnamed(new string[] { IdA, IdB }) == 1, "the IDs without a name are counted");

                // Find and Filter match the names.
                Regex plain = new Regex("timesheet", RegexOptions.IgnoreCase);
                Regex wide = IdNames.Widen(plain);
                Check(wide.IsMatch("Reporting app " + IdA + " as Installed") && wide.IsMatch("A Timesheet line") && !wide.IsMatch("Reporting app " + IdB), "a pattern also matches the IDs whose name it matches");
                Regex none = new Regex("zzz");
                Check(ReferenceEquals(IdNames.Widen(none), none), "a pattern that matches no name is not changed");
                Regex anchored = IdNames.Widen(new Regex("^Reporting|Timesheet$", RegexOptions.IgnoreCase));
                Check(anchored.IsMatch("Reporting x") && anchored.IsMatch("x Timesheet") && !anchored.IsMatch("Installed 1"), "a pattern with alternatives and anchors still means what it did");
                Regex alt = IdNames.Widen(new Regex("zzz|Contoso", RegexOptions.IgnoreCase));
                Check(alt.IsMatch(IdA) && alt.IsMatch("zzz") && !alt.IsMatch("something else"), "the old pattern keeps working beside the IDs");
            }
            finally { IdNames.Book = saved; }
        }

        static void GraphSignInRules()
        {
            string[] scopes = SignInConfig.Scopes.Split(' ');
            bool readOnly = true;
            int graph = 0;
            foreach (string s in scopes)
            {
                if (s.StartsWith("https://graph.microsoft.com/", StringComparison.Ordinal)) { graph++; if (!s.EndsWith(".Read.All", StringComparison.Ordinal)) readOnly = false; }
            }
            Check(readOnly && graph == 4 && SignInConfig.Scopes.IndexOf("ReadWrite", StringComparison.Ordinal) < 0, "the sign-in asks for four read-only permissions and nothing that can write");
            Check(SignInConfig.Scopes.StartsWith("openid profile offline_access ", StringComparison.Ordinal) && SignInConfig.Scopes.Contains("Group.Read.All") && SignInConfig.Scopes.Contains("DeviceManagementApps.Read.All"), "the scopes name the account, a refresh token and the permissions");
            Check(SignInConfig.DefaultClientId == "14d82eec-204b-4c2f-b7e8-296a70dab67e", "the default is the Microsoft Graph Command Line Tools app");
            Check(SignInConfig.ResolveClientId(null, null) == SignInConfig.DefaultClientId
                && SignInConfig.ResolveClientId("not an id", " {" + IdB.ToUpperInvariant() + "} ") == IdB
                && SignInConfig.ResolveClientId(IdA, IdB) == IdA, "the policy client ID comes before the one in Settings, and a bad one is skipped");
            Check(SignInConfig.Authority(TenantOne) == "https://login.microsoftonline.com/" + TenantOne + "/oauth2/v2.0/" && SignInConfig.Authority("x").Contains("/organizations/"), "the sign-in address uses the tenant or organizations");

            FakeReg reg = new FakeReg();
            IRegSource old = GraphPolicy.Source;
            try
            {
                GraphPolicy.Source = reg;
                Check(GraphPolicy.ClientId == null && !GraphPolicy.SignInOff, "without a policy the sign-in is on and the client ID is the default");
                reg.Values[GraphPolicy.Key + "|GraphClientId"] = "{" + IdC.ToUpperInvariant() + "}";
                reg.Values[GraphPolicy.Key + "|DisableGraphSignIn"] = "1";
                Check(GraphPolicy.ClientId == IdC && GraphPolicy.SignInOff && SignInConfig.ResolveClientId(GraphPolicy.ClientId, IdA) == IdC, "the policy sets the client ID and can turn the sign-in off");
                reg.Values[GraphPolicy.Key + "|GraphClientId"] = "junk";
                reg.Values[GraphPolicy.Key + "|DisableGraphSignIn"] = "0";
                Check(GraphPolicy.ClientId == null && !GraphPolicy.SignInOff, "a client ID that is not an ID, and a zero, change nothing");
                Check(GraphPolicy.Key == @"HKLM\SOFTWARE\Policies\LogVice" && GraphPolicy.ClientIdValue == "GraphClientId" && GraphPolicy.DisableValue == "DisableGraphSignIn", "the policy names match the ADMX file");
            }
            finally { GraphPolicy.Source = old; }

            string admx = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "LogVice.admx"));
            string adml = File.ReadAllText(Path.Combine(RepoRoot(), "policy", "en-US", "LogVice.adml"));
            Check(admx.Contains("valueName=\"DisableGraphSignIn\"") && admx.Contains("valueName=\"GraphClientId\"") && adml.Contains("id=\"DisableGraphSignIn_Help\"") && adml.Contains("id=\"GraphClientId_Help\""), "both policies are in the ADMX and ADML files");

            Check(NetSafety.IsTokenUrl("https://graph.microsoft.com/v1.0/me") && NetSafety.IsTokenUrl("https://login.microsoftonline.com/x/oauth2/v2.0/token")
                && !NetSafety.IsTokenUrl("http://graph.microsoft.com/v1.0/me") && !NetSafety.IsTokenUrl("https://graph.microsoft.com.evil.example/") && !NetSafety.IsTokenUrl("https://user@graph.microsoft.com/")
                && !NetSafety.IsTokenUrl("https://graph.microsoft.com:8443/") && !NetSafety.IsTokenUrl("https://evil.example/graph.microsoft.com") && !NetSafety.IsGraphUrl("https://login.microsoftonline.com/"), "a token goes only to Graph and the sign-in service over HTTPS");

            // The PKCE example of RFC 7636 and the browser answer.
            Check(Pkce.Challenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", "the PKCE challenge is the one of RFC 7636");
            string v = Pkce.NewVerifier();
            Check(Pkce.VerifierOk(v) && v != Pkce.NewVerifier() && !Pkce.VerifierOk("short"), "a verifier is long, random and made of the allowed characters");
            string url = BrowserAuth.AuthorizeUrl(TenantOne, IdA, "http://localhost:5000/", SignInConfig.Scopes, "st", "no", "ch", "who@contoso.example", false);
            Check(url.StartsWith("https://login.microsoftonline.com/" + TenantOne + "/oauth2/v2.0/authorize?", StringComparison.Ordinal) && url.Contains("code_challenge_method=S256") && url.Contains("response_type=code") && url.Contains("login_hint=who%40contoso.example"), "the browser address asks for a code with PKCE");
            Check(BrowserAuth.Parse("GET /?code=abc&state=st HTTP/1.1", "st").Kind == BrowserReplyKind.Code
                && BrowserAuth.Parse("GET /?code=abc&state=other HTTP/1.1", "st").Kind == BrowserReplyKind.StateMismatch
                && BrowserAuth.Parse("GET /favicon.ico HTTP/1.1", "st").Kind == BrowserReplyKind.Ignore
                && BrowserAuth.Parse("POST /?code=abc&state=st HTTP/1.1", "st").Kind == BrowserReplyKind.Ignore
                && BrowserAuth.Parse("GET /?error=access_denied&state=st HTTP/1.1", "st").Kind == BrowserReplyKind.Error, "the answer of the browser counts only with the right state");
            Check(Retry.Delay(0, TimeSpan.FromSeconds(30), TimeSpan.Zero, new Random(1)).HasValue && !Retry.Delay(0, TimeSpan.FromSeconds(70), TimeSpan.Zero, new Random(1)).HasValue && !Retry.Delay(Retry.MaxAttempts, null, TimeSpan.Zero, null).HasValue, "a busy service is asked again, within a budget");
        }

        sealed class FakeTokens : ITokenEndpoint
        {
            public readonly List<string> Forms = new List<string>();
            public int Polls;

            static string Jwt(string claims)
            {
                string p = Convert.ToBase64String(Encoding.UTF8.GetBytes(claims)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
                return "e30." + p + ".sig";
            }

            public Dictionary<string, object> Post(string url, string form)
            {
                Forms.Add(url + " " + form);
                string json;
                if (url.EndsWith("/devicecode", StringComparison.Ordinal)) json = "{\"device_code\":\"dc\",\"user_code\":\"ABCD1234\",\"verification_uri\":\"https://microsoft.com/devicelogin\",\"interval\":1,\"expires_in\":600}";
                else if (form.StartsWith("grant_type=urn", StringComparison.Ordinal) && ++Polls < 3) json = "{\"error\":\"authorization_pending\"}";
                else json = "{\"access_token\":\"tok" + Forms.Count + "\",\"refresh_token\":\"ref\",\"expires_in\":3600,\"id_token\":\"" + Jwt("{\"preferred_username\":\"ana@contoso.example\",\"name\":\"Ana\",\"tid\":\"" + TenantOne + "\"}") + "\"}";
                return Json.Parse(json) as Dictionary<string, object>;
            }
        }

        static void GraphAccountFlow()
        {
            FakeTokens tokens = new FakeTokens();
            Account a = new Account(tokens, IdA, null);
            Check(!a.SignedIn && a.Tenant == "organizations", "a new account is not signed in");
            DeviceCode d = a.Start();
            Check(d.UserCode == "ABCD1234" && tokens.Forms[0].Contains("scope=") && tokens.Forms[0].Contains("Group.Read.All"), "the code sign-in asks with the read-only scopes");
            a.Wait(d, null, delegate (int s) { return false; });
            Check(a.SignedIn && a.Upn == "ana@contoso.example" && a.TenantId == TenantOne && a.DisplayName == "Ana" && tokens.Polls == 3, "the sign-in waits while it is pending, then reads the account and the tenant");
            Check(a.AccessToken().StartsWith("tok", StringComparison.Ordinal), "the token is given while it is fresh");
            a.SignOut();
            bool threw = false;
            try { a.AccessToken(); } catch (GraphException) { threw = true; }
            Check(!a.SignedIn && threw, "signing out forgets the tokens, and nothing is written to disk");
        }

        static string RepoRoot()
        {
            string dir = Path.GetFullPath(data);
            while (dir != null && !File.Exists(Path.Combine(dir, "build.sh"))) dir = Path.GetDirectoryName(dir);
            return dir ?? Path.GetFullPath(".");
        }

        static void NamesSettingsCatalog()
        {
            string[] ids = { "namesshow", "namesaccount", "namestenant", "namesrefresh", "namescache", "namesclient" };
            bool ok = true;
            foreach (string id in ids) { SettingDef d = SettingsCatalog.Find(id); if (d == null || d.Page != SettingsCatalog.Names) ok = false; }
            Check(ok && SettingsCatalog.Page("names").Title == "Intune names", "every setting of the Intune names page is in the catalog");
            bool signIn = false;
            foreach (SettingDef d in SettingsCatalog.Search("sign in")) if (d.Id == "namesaccount") signIn = true;
            Check(signIn, "search finds the sign-in setting");
            bool hit = false;
            foreach (SettingDef d in SettingsCatalog.Search("guid")) if (d.Id == "namesshow") hit = true;
            Check(hit, "search finds the names setting by the word ID");
            Check(Array.IndexOf(SettingsCatalog.Find("namesshow").Keys, IdNames.ShowPref) >= 0 && SettingsCatalog.Find("namesshow").Resettable, "the names toggle can be reset");
        }
    }
}
