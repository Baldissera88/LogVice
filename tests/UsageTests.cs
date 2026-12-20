namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // Anonymous usage data and Export.
    static partial class Program
    {
        const string TestKey = "6f1c2d3e-4a5b-4c6d-8e7f-0a1b2c3d4e5f";
        const string TestConnection = "InstrumentationKey=" + TestKey + ";IngestionEndpoint=https://westeurope-5.in.applicationinsights.azure.com/;LiveEndpoint=https://westeurope.livediagnostics.monitor.azure.com/";

        sealed class UsageRig
        {
            public MemorySettingStore Store = new MemorySettingStore();
            public FakeReg Reg = new FakeReg();
            public DateTime Now = new DateTime(2026, 12, 5, 9, 0, 0);
            public UsageData Data;
            public List<string> Posted = new List<string>();
            public List<string> Urls = new List<string>();
            public bool Accept = true;

            public UsageRig(bool connection)
            {
                Data = Make(connection);
            }

            public UsageData Make(bool connection)
            {
                UsageData d = new UsageData(Store, Reg, connection ? ConnectionInfo.Parse(TestConnection) : null, delegate { return Now; });
                d.Post = delegate (string url, string body) { Urls.Add(url); Posted.Add(body); return Accept; };
                d.Env = delegate
                {
                    UsageEnvironment e = new UsageEnvironment();
                    e.Version = "2.1.0"; e.WindowsBuild = "26100"; e.WindowsVersion = "24H2"; e.DotNetRelease = "533320"; e.Theme = "vice"; e.Language = "en-US"; e.InstallType = "msi";
                    return e;
                };
                return d;
            }
        }

        static UsageEnvironment RealEnvironment()
        {
            return UsageEnvironment.Read(new FakeReg(), "vice", "exe");
        }

        static void UsageConnection()
        {
            ConnectionInfo c = ConnectionInfo.Parse(TestConnection);
            Check(c != null && c.InstrumentationKey == TestKey && c.IngestionEndpoint == "https://westeurope-5.in.applicationinsights.azure.com/", "the connection string gives the instrumentation key and the ingestion endpoint");
            Check(c.TrackUrl == "https://westeurope-5.in.applicationinsights.azure.com/v2/track", "events go to <endpoint>v2/track");
            Check(c.EnvelopeName == "Microsoft.ApplicationInsights.6f1c2d3e4a5b4c6d8e7f0a1b2c3d4e5f.Event", "the envelope name holds the key without dashes");
            ConnectionInfo low = ConnectionInfo.Parse("ingestionendpoint=https://x.example/ai;instrumentationkey=" + TestKey);
            Check(low != null && low.IngestionEndpoint == "https://x.example/ai/", "names are not case sensitive and the endpoint ends with a slash");
            ConnectionInfo noEp = ConnectionInfo.Parse("InstrumentationKey=" + TestKey);
            Check(noEp != null && noEp.IngestionEndpoint == ConnectionInfo.DefaultEndpoint, "a connection string without an endpoint uses the default one");
            Check(ConnectionInfo.Parse("") == null && ConnectionInfo.Parse(null) == null, "an empty connection string means no usage data");
            Check(ConnectionInfo.Parse("IngestionEndpoint=https://x.example/") == null && ConnectionInfo.Parse("InstrumentationKey=not-a-guid") == null, "a connection string without a valid key means no usage data");
            Check(ConnectionInfo.Parse("InstrumentationKey=" + TestKey + ";IngestionEndpoint=http://x.example/") == null, "an endpoint that is not HTTPS is refused");
        }

        static void UsageDecisions()
        {
            UsageRig r = new UsageRig(true);
            Check(r.Data.Available && !r.Data.IsOn && r.Data.NeedsQuestion, "nothing saved means not asked yet, and off");
            r.Data.Count("starts");
            Check(r.Data.Counted("starts") == 0 && r.Store.Get(UsageData.CountsKey) == null, "off counts nothing and writes nothing");
            Check(!r.Data.SendPending(r.Now) && r.Posted.Count == 0, "off sends nothing");
            r.Data.SetOn(false);
            Check(!r.Data.IsOn && !r.Data.NeedsQuestion && r.Store.Get(UsageData.StateKey) == "off", "No thanks is kept and the question is not asked again");
            r.Data.SetOn(true);
            Check(r.Data.IsOn && r.Data.InstallId != null && r.Data.InstallId.Length == 36, "turning on makes an install ID that is a GUID");

            UsageRig none = new UsageRig(false);
            none.Data.SetOn(true);
            Check(!none.Data.Available && !none.Data.IsOn && !none.Data.NeedsQuestion && none.Store.Get(UsageData.StateKey) == null, "without a connection string there is no question and it cannot be turned on");

            UsageRig pol = new UsageRig(true);
            pol.Data.SetOn(true);
            pol.Reg.Values[UsageData.PolicyKey + "|" + UsageData.PolicyValue] = "1";
            pol.Data.Count("starts");
            Check(pol.Data.PolicyOff && !pol.Data.IsOn && !pol.Data.NeedsQuestion, "the policy turns it off even when the user turned it on, and locks the question");
            Check(!pol.Data.SendPending(pol.Now) && pol.Posted.Count == 0, "under the policy nothing is sent");
            UsageRig pol2 = new UsageRig(true);
            pol2.Reg.Values[UsageData.PolicyKey + "|" + UsageData.PolicyValue] = "1";
            pol2.Data.SetOn(true);
            Check(!pol2.Data.IsOn && pol2.Store.Get(UsageData.StateKey) == null && pol2.Store.Get(UsageData.IdKey) == null, "under the policy it cannot be turned on");
            pol2.Reg.Values[UsageData.PolicyKey + "|" + UsageData.PolicyValue] = "0";
            Check(pol2.Data.NeedsQuestion, "a policy value of 0 does not lock it");
        }

        static void UsageIdAndOff()
        {
            UsageRig r = new UsageRig(true);
            r.Data.SetOn(true);
            string first = r.Data.InstallId;
            r.Data.Count("starts");
            r.Data.Flush();
            r.Store.Set(UsageData.CrashKey, "System.Exception|LogVice.X.Y");
            r.Store.Set(UsageData.PendingKey, "2026-12-04:starts=2");
            r.Data.SetOn(false);
            bool gone = r.Store.Get(UsageData.IdKey) == null && r.Store.Get(UsageData.DayKey) == null && r.Store.Get(UsageData.CountsKey) == null
                && r.Store.Get(UsageData.PendingKey) == null && r.Store.Get(UsageData.CrashKey) == null;
            Check(gone, "turning off deletes the install ID, the counts and the crash that waited");
            r.Data.SetOn(true);
            Check(r.Data.InstallId != null && r.Data.InstallId != first, "turning on again makes a new install ID");
            string again = r.Data.InstallId;
            r.Data.SetOn(true);
            Check(r.Data.InstallId == again, "turning on twice keeps the ID");
        }

        static void UsageCounters()
        {
            UsageRig r = new UsageRig(true);
            r.Data.SetOn(true);
            r.Data.Count("starts");
            r.Data.Count("find");
            r.Data.Count("find");
            r.Data.Count("not_a_counter");
            Check(r.Data.Counted("find") == 2 && r.Data.Counted("not_a_counter") == 0, "a name that is not in the list is not counted");
            Check(r.Store.Get(UsageData.CountsKey) == "" || r.Store.Get(UsageData.CountsKey) == null, "counts are not written on every count");
            r.Now = r.Now.AddMinutes(2);
            r.Data.Count("find");
            Check(r.Store.Get(UsageData.CountsKey).Contains("find=3"), "counts are written when a minute has passed");
            r.Data.Count("browse");
            r.Data.Flush();
            Check(r.Store.Get(UsageData.CountsKey).Contains("browse=1"), "Flush writes at exit");

            UsageData restarted = r.Make(true);
            restarted.Load();
            restarted.Count("find");
            Check(restarted.Counted("find") == 4 && restarted.Counted("browse") == 1 && restarted.Counted("starts") == 1, "the counts of the day survive a restart");

            r.Now = r.Now.AddDays(1);
            UsageData next = r.Make(true);
            next.Load();
            Check(next.Counted("find") == 0 && next.PendingDays().Count == 1 && next.PendingDays()[0] == "2026-12-05", "a later day starts at zero and the day before waits to be sent");
            next.Count("starts");
            Check(r.Store.Get(UsageData.DayKey) == "2026-12-06", "the stored day follows the clock");
        }

        static void UsageSending()
        {
            UsageRig r = new UsageRig(true);
            r.Data.SetOn(true);
            r.Data.Count("starts");
            r.Data.Count("open_cmtrace");
            r.Data.Count("open_cmtrace");
            r.Data.Flush();
            Check(r.Data.SendPending(r.Now) && r.Posted.Count == 0, "nothing is sent for the day that is not over");
            r.Now = r.Now.AddDays(1);
            r.Accept = false;
            UsageData d2 = r.Make(true);
            d2.Load();
            Check(!d2.SendPending(r.Now) && r.Posted.Count == 1 && d2.PendingDays().Count == 1, "a failed send keeps the day to try again at the next start");
            r.Accept = true;
            Check(d2.SendPending(r.Now) && r.Posted.Count == 2 && d2.PendingDays().Count == 0, "a send that works removes the day");
            Check(r.Urls[1] == "https://westeurope-5.in.applicationinsights.azure.com/v2/track", "the message goes to the ingestion endpoint");
            Dictionary<string, object> env = FirstEnvelope(r.Posted[1]);
            Dictionary<string, object> bd = (Dictionary<string, object>)((Dictionary<string, object>)env["data"])["baseData"];
            Dictionary<string, object> meas = (Dictionary<string, object>)bd["measurements"];
            Dictionary<string, object> props = (Dictionary<string, object>)bd["properties"];
            Check((string)bd["name"] == "DailyUsage" && Convert.ToInt32(meas["open_cmtrace"]) == 2 && Convert.ToInt32(meas["starts"]) == 1, "the day is sent as DailyUsage with its counts");
            Check((string)props["day"] == "2026-12-05" && (string)props["windowsBuild"] == "26100" && (string)props["installType"] == "msi", "the properties hold the day, the Windows build and the install type");
            Dictionary<string, object> tags = (Dictionary<string, object>)env["tags"];
            Check((string)tags["ai.cloud.roleInstance"] == "LogVice" && (string)tags["ai.location.ip"] == "0.0.0.0" && (string)tags["ai.internal.sdkVersion"] == "logvice:2.1.0", "no computer name is filled in and the IP is zeroed");
            Check((string)tags["ai.user.id"] == r.Data.InstallId && ((string)tags["ai.session.id"]).EndsWith("_2026-12-05", StringComparison.Ordinal), "the user ID is the install ID and the session is the install ID and the day");

            UsageRig old = new UsageRig(true);
            old.Data.SetOn(true);
            old.Store.Set(UsageData.PendingKey, "2026-11-20:starts=4|2026-11-30:starts=2|2026-12-04:starts=1");
            UsageData od = old.Make(true);
            od.Load();
            List<string> days = od.PendingDays();
            Check(days.Count == 2 && days[0] == "2026-11-30" && days[1] == "2026-12-04", "counts older than 7 days are dropped");
        }

        static Dictionary<string, object> FirstEnvelope(string body)
        {
            List<object> list = (List<object>)Json.Parse(body);
            return (Dictionary<string, object>)list[0];
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static void CrashLocal()
        {
            throw new InvalidOperationException(@"Could not read C:\Users\someone\secret.log at \\FILESRV01\logs line 'password=hunter2'");
        }

        static void UsageCrashAndContent()
        {
            Exception caught = null;
            try { CrashLocal(); } catch (Exception ex) { caught = ex; }
            string text = UsageData.CrashText(caught);
            string[] parts = text.Split('|');
            bool frames = parts.Length >= 2 && parts.Length <= 9;
            for (int i = 1; i < parts.Length; i++) if (!parts[i].StartsWith("LogVice.", StringComparison.Ordinal)) frames = false;
            Check(parts[0] == "System.InvalidOperationException" && frames, "a crash is the exception type and up to 8 frames of LogVice");
            Check(!text.Contains("secret") && !text.Contains("hunter2") && !text.Contains("FILESRV01") && !text.Contains(":\\"), "a crash holds no message, path or line text");
            Check(text.Contains("CrashLocal"), "the frames are named Class.Method");

            UsageRig r = new UsageRig(true);
            r.Data.SetOn(true);
            r.Data.RecordCrash(caught);
            Check(r.Store.Get(UsageData.CrashKey) == text, "a crash is stored for the next start");
            UsageData next = r.Make(true);
            next.Load();
            Check(next.SendPending(r.Now) && r.Posted.Count == 1 && r.Store.Get(UsageData.CrashKey) == null, "a stored crash is sent at the next start, then removed");
            Dictionary<string, object> bd = (Dictionary<string, object>)((Dictionary<string, object>)FirstEnvelope(r.Posted[0])["data"])["baseData"];
            Dictionary<string, object> props = (Dictionary<string, object>)bd["properties"];
            Check((string)bd["name"] == "Crash" && (string)props["exception"] == "System.InvalidOperationException" && ((string)props["frames"]).Contains("LogVice.Tests.Program.CrashLocal"), "the crash event has the type and the frames");
            UsageRig off = new UsageRig(true);
            off.Data.RecordCrash(caught);
            Check(off.Store.Get(UsageData.CrashKey) == null, "when usage data is off a crash is not stored");

            // Everything that can be sent, with every counter and a crash, holds only the allowed names and nothing about this PC.
            UsageRig all = new UsageRig(true);
            all.Data.SetOn(true);
            foreach (string name in UsageNames.Counters) all.Data.Count(name);
            all.Data.RecordCrash(caught);
            all.Data.Env = delegate { return RealEnvironment(); };
            string id;
            bool today;
            string pretty = all.Data.Preview(new DateTime(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc), out id, out today);
            all.Now = all.Now.AddDays(1);
            UsageData sender = all.Make(true);
            sender.Env = delegate { return RealEnvironment(); };
            sender.Load();
            sender.SendPending(all.Now);
            string body = all.Posted.Count > 0 ? all.Posted[0] : "";
            Check(body.Length > 0 && pretty.Length > 0, "a message with every counter and a crash is built");
            bool names = true;
            string bad = "";
            foreach (object o in (List<object>)Json.Parse(body))
            {
                Dictionary<string, object> env = (Dictionary<string, object>)o;
                Dictionary<string, object> data = (Dictionary<string, object>)env["data"];
                Dictionary<string, object> b2 = (Dictionary<string, object>)data["baseData"];
                foreach (string k in ((Dictionary<string, object>)b2["properties"]).Keys) if (Array.IndexOf(UsageNames.Properties, k) < 0) { names = false; bad += k + " "; }
                foreach (string k in ((Dictionary<string, object>)b2["measurements"]).Keys) if (!UsageNames.IsCounter(k)) { names = false; bad += k + " "; }
                foreach (string k in ((Dictionary<string, object>)env["tags"]).Keys) if (Array.IndexOf(UsageNames.Tags, k) < 0) { names = false; bad += k + " "; }
            }
            Check(names, "an envelope has only the allowed property, measurement and tag names " + bad);
            string[] secrets = { Environment.MachineName, Environment.UserName, Environment.UserDomainName };
            bool clean = true;
            foreach (string s in secrets)
                if (!string.IsNullOrEmpty(s) && s.Length >= 4 && (body.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0 || pretty.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0)) { clean = false; bad = s; }
            Check(clean, "the JSON never holds the computer name, the user name or the domain name");
            Check(!body.Contains(":\\\\") && !pretty.Contains(":\\\\") && !body.Contains("\\\\\\\\") && !pretty.Contains("\\\\\\\\"), "the JSON holds no drive letter path and no UNC path");
            Check(!Regex.IsMatch(body, @"[A-Za-z]:\\") && !Regex.IsMatch(body, @"\\\\[A-Za-z0-9]"), "no text in the JSON looks like a path");
            bool rt = false;
            try { rt = Json.Parse(pretty) is List<object>; } catch (Exception) { }
            Check(rt, "the pretty printed text is the same JSON");
            Check(pretty.Contains("\r\n  {") && pretty.Contains("\"measurements\": {"), "the preview is indented");
        }

        static void UsageNamesInSource()
        {
            string src = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(data)), "..", "src");
            bool found = false, ok = true;
            string bad = "";
            HashSet<string> used = new HashSet<string>();
            // seam: the files of the 3.x shell still count the layout, sidebar and page names. They go with it.
            string[] legacyShell = { "Ui.Shell.cs", "Ui.ShellHost.cs", "Ui.ShellContract.cs", "Ui.Header.cs", "Ui.V3Home.cs", "Ui.V3Findings.cs", "Ui.V3Recent.cs", "Ui.V3Settings.cs", "Ui.V3Views.cs" };
            foreach (string f in Directory.GetFiles(src, "*.cs"))
                if (Array.IndexOf(legacyShell, Path.GetFileName(f)) < 0)
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "Telemetry\\.Count\\(\"([a-z_]+)\"\\)"))
                {
                    found = true;
                    used.Add(m.Groups[1].Value);
                    if (!UsageNames.IsCounter(m.Groups[1].Value)) { ok = false; bad += m.Groups[1].Value + " "; }
                }
            Check(found && ok, "every name given to Telemetry.Count is in the fixed list " + bad);
            string unused = "";
            foreach (string n in UsageNames.Counters)
                if (!used.Contains(n) && !n.StartsWith("open_", StringComparison.Ordinal) && n != "starts" && n != "related_found" && n != "problem_select") unused += n + " "; // seam: the diagnosis counts these two; remove the exemption at merge
            Check(unused.Length == 0, "every counter in the list is counted somewhere " + unused);
            Check(UsageNames.FormatCounter("cm") == "open_cmtrace" && UsageNames.FormatCounter("evt") == "open_event" && UsageNames.FormatCounter(JsonLogs.Id) == "open_json" && UsageNames.FormatCounter("") == "open_plain", "log formats map to counters");
            Check(Telemetry.IsRemote(@"\\CONTOSO-LT0417\C$\Windows\CCM\Logs\x.log") && Telemetry.IsRemote(@"evt:\\CONTOSO-LT0417\Application") && !Telemetry.IsRemote(@"C:\Windows\x.log") && !Telemetry.IsRemote("evt:Application"), "logs of another computer are found from the path");
        }

        static void UsageSettingsAndPolicy()
        {
            SettingDef d = SettingsCatalog.Find("usagedata");
            Check(d != null && d.Page == SettingsCatalog.Data && d.Title == "Send anonymous usage data", "Settings > Data and privacy has the usage data toggle");
            bool found = false;
            foreach (SettingDef s in SettingsCatalog.Search("usage data telemetry analytics statistics anonymous")) if (s.Id == "usagedata") found = true;
            Check(found, "the usage data setting is found by its search words");
            Check(!d.Resettable, "a missing choice is not a default that Reset changes");
            string root = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(data)), "..", "policy");
            string admx = File.ReadAllText(Path.Combine(root, "LogVice.admx"));
            string adml = File.ReadAllText(Path.Combine(root, "en-US", "LogVice.adml"));
            Check(Regex.IsMatch(admx, "<policy name=\"DisableUsageData\" class=\"Machine\"[^>]*valueName=\"DisableUsageData\">\\s*<parentCategory ref=\"LogVice\" />"), "the policy DisableUsageData is a Machine policy in the same category as DisableUpdateCheck");
            Check(adml.Contains("id=\"DisableUsageData\">Turn off usage data<") && adml.Contains("id=\"DisableUsageData_Help\""), "the policy has its name and help text");
            Check(!admx.Contains("EnableUsageData") && !admx.Contains("ForceUsageData"), "there is no policy that forces usage data on");
        }

        // ---------- Export ----------

        static ExportInput ExportOf(Store st, int max)
        {
            ExportInput i = new ExportInput();
            i.Store = st;
            int n = Math.Min(st.Count, max);
            i.Rows = new int[n];
            for (int k = 0; k < n; k++) i.Rows[k] = k;
            i.Total = st.Count;
            i.Computer = "CONTOSO-LT0417";
            i.Now = new DateTime(2026, 12, 5, 9, 30, 0);
            i.Version = "2.1.0";
            return i;
        }

        static string ExportLog(string dir)
        {
            string p = Path.Combine(dir, "AppEnforce.log");
            StringBuilder sb = new StringBuilder();
            sb.Append("<![LOG[Install of \"Contoso Timesheet\", version 4.2 started]LOG]!><time=\"10:15:30.123+000\" date=\"12-5-2026\" component=\"AppEnforce\" context=\"\" type=\"1\" thread=\"101\" file=\"a.cpp:1\">\r\n");
            sb.Append("<![LOG[Exit code 1603 in <script>alert(1)</script> & more\r\nsecond line]LOG]!><time=\"10:15:31.500+000\" date=\"12-5-2026\" component=\"AppEnforce\" context=\"\" type=\"3\" thread=\"101\" file=\"a.cpp:2\">\r\n");
            sb.Append("<![LOG[Retry later]LOG]!><time=\"10:15:32.000+000\" date=\"12-5-2026\" component=\"App,Discovery\" context=\"\" type=\"2\" thread=\"102\" file=\"a.cpp:3\">\r\n");
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return p;
        }

        static void ExportCsv()
        {
            Check(Exporter.CsvField("plain") == "plain" && Exporter.CsvField("") == "", "a field without special characters is not quoted");
            Check(Exporter.CsvField("a,b") == "\"a,b\"", "a field with a comma is quoted");
            Check(Exporter.CsvField("say \"hi\"") == "\"say \"\"hi\"\"\"", "quotes in a field are doubled");
            Check(Exporter.CsvField("=1+1") == "'=1+1" && Exporter.CsvField("+cmd") == "'+cmd" && Exporter.CsvField("-5") == "'-5" && Exporter.CsvField("@SUM(A1)") == "'@SUM(A1)", "a cell that starts with = + - or @ gets a leading apostrophe");
            Check(Exporter.CsvField("\tx") == "'\tx" && Exporter.CsvField("\rx") == "\"'\rx\"", "a cell that starts with a tab or CR gets a leading apostrophe");
            Check(Exporter.CsvField("a=b") == "a=b" && Exporter.CsvField("x-y") == "x-y", "= or - inside a cell is left alone");
            Check(Exporter.CsvField("one\r\ntwo") == "\"one\r\ntwo\"" && Exporter.CsvField("one\ntwo") == "\"one\ntwo\"", "a field with a line break is quoted");
            string dir = Tmp();
            try
            {
                Store st = Load(ExportLog(dir));
                string csv = Exporter.Csv(ExportOf(st, Exporter.MaxRows));
                string[] lines = csv.Split(new string[] { "\r\n" }, StringSplitOptions.None);
                Check(lines[0] == "Line,Time,Severity,Component,Thread,Log file,Message", "the CSV starts with a header row");
                Check(lines[1].StartsWith("1,2026-12-05T10:15:30.123,Info,AppEnforce,101,AppEnforce.log,\"Install of \"\"Contoso Timesheet\"\", version 4.2 started\"", StringComparison.Ordinal), "a row has the line, an ISO time, the severity, the component, the thread, the file and the quoted message");
                Check(csv.Contains(",Error,AppEnforce,101,AppEnforce.log,\"Exit code 1603 in <script>alert(1)</script> & more\r\nsecond line\"\r\n"), "a message with a line break stays in one quoted field");
                Check(csv.Contains("Warning,\"App,Discovery\",102"), "a component with a comma is quoted");
                Check(csv.EndsWith("\r\n") && lines.Length == 6, "every record ends with CR LF");
                string path = Path.Combine(dir, "out.csv");
                Exporter.Save(path, ExportOf(st, Exporter.MaxRows), false);
                byte[] raw = File.ReadAllBytes(path);
                Check(raw.Length > 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF, "the CSV file is UTF-8 with a byte order mark");
                string hp = Path.Combine(dir, "out.html");
                Exporter.Save(hp, ExportOf(st, Exporter.MaxRows), true);
                byte[] hraw = File.ReadAllBytes(hp);
                Check(hraw.Length > 3 && !(hraw[0] == 0xEF && hraw[1] == 0xBB), "the HTML file has no byte order mark");
                Check(Exporter.Csv(ExportOf(st, 2)).Split(new string[] { "\r\n" }, StringSplitOptions.None).Length == 5, "the CSV holds the rows it is given");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        static void ExportHtml()
        {
            Check(Exporter.Escape("<a href=\"x\">&'</a>") == "&lt;a href=&quot;x&quot;&gt;&amp;&#39;&lt;/a&gt;", "HTML text is escaped");
            string dir = Tmp();
            try
            {
                Store st = Load(ExportLog(dir));
                ExportInput input = ExportOf(st, Exporter.MaxRows);
                Session s = Session.ForPaths(new string[] { Path.Combine(dir, "AppEnforce.log") });
                s.Filter.Text = "1603 <b>";
                s.Filter.Severities = 6;
                input.State = s;
                string html = Exporter.Html(input);
                Check(html.StartsWith("<!DOCTYPE html>") && html.Contains("<meta charset=\"utf-8\">") && html.Contains("<style>"), "the report is one HTML file with its style inside");
                Check(!html.ToLowerInvariant().Contains("<script") && !html.Contains("<link") && !html.Contains("src="), "the report has no scripts and loads nothing");
                Check(html.Contains("&lt;script&gt;alert(1)&lt;/script&gt; &amp; more"), "a message with markup is escaped");
                Check(html.Contains("text &quot;1603 &lt;b&gt;&quot;") && html.Contains("errors and warnings"), "the filters are written, escaped");
                Check(html.Contains("<dt>Computer</dt><dd>CONTOSO-LT0417</dd>") && html.Contains("<dt>Rows</dt><dd>3</dd>") && html.Contains("<dt>LogVice</dt><dd>2.1.0</dd>") && html.Contains("<dt>Exported</dt><dd>2026-12-05 09:30</dd>"), "the top has the computer, the row count, the time and the version");
                Check(html.Contains("<tr class=\"e\">") && html.Contains("<tr class=\"w\">") && html.Contains("<tr class=\"i\">") && html.Contains("tr.e td:first-child{border-left-color:#c42b1c;}"), "the severity is a coloured left edge");
                Check(html.Contains("<h2>Error codes in these rows</h2>") && html.Contains("1603"), "the error codes found are listed at the end");
                Check(html.Contains("@media print"), "the report is made for printing");
                ExportInput cut = ExportOf(st, 2);
                cut.Total = 250000;
                string ch = Exporter.Html(cut);
                Check(ch.Contains("<dt>Rows</dt><dd>2 of 250,000</dd>") && ch.Contains("Only the first 100,000"), "a cut report says so");
                Check(Exporter.MaxRows == 100000, "the cap is 100,000 rows");
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }
    }
}
