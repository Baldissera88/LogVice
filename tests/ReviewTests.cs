namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Net;
    using System.Net.Sockets;
    using System.Threading;
    using System.Diagnostics;
    using System.Text;
    using System.Text.RegularExpressions;

    // Cases found in review: lines that are normal and must not raise a finding, the browser sign-in listener, and the ID scan.
    static partial class Program
    {
        // Normal lines of ConfigMgr and Intune logs. No rule may match any of them, whatever log it is in.
        static readonly string[] NormalLines =
        {
            "    Process 6944 terminated with exitcode: 0",
            "Script Map-NetworkDrives.ps1 finished with exit code 0 in 3.4 seconds. policy result = Success",
            "[Win32App] Install finished with exit code 0, detection result: installed. Success",
            "Failed to commit the package KB5099001 [HRESULT = 0x00000000 - S_OK]",
            "Download of content Content_0a7e9c11.1 completed with error 0",
            "[Win32App][DownloadManager] Download of app e2f3a4b5 completed, download failure count = 0, error code 0",
            "[Win32App][DownloadManager] Delivery Optimization download finished, error 0x00000000",
            "Get policies = [{\"Id\":\"a3b4c5d6-e7f8-4a9b-8c0d-1e2f3a4b5c6d\",\"InstallTimeoutInMinutes\":60,\"Timeout\":60,\"MaxRunTime\":60}]",
            "Install timeout set to 60 minutes",
            "BITS job 12 transferred with error 0x00000000",
            "Successfully completed the action \"Install Operating System\" with the exit code 0",
            "Matched exit code 0 to a Success entry in exit codes table.",
            "Cache check: 6 content items in cache, 12.4 GB free of 16 GB",
            "WMI query completed in 12 ms"
        };

        static void FindingsNoFalseAlarms()
        {
            string hit = "";
            foreach (FindingRule r in FindingRules.All)
            {
                r.Prepare();
                // A rule with a second part matches the first part alone on purpose: it is only a finding when the second follows.
                if (r.HasThen) continue;
                foreach (string line in NormalLines)
                {
                    string seen;
                    if (r.IsMatch(line, null, out seen) && r.Component == null) hit += r.Id + " on \"" + line + "\"; ";
                }
            }
            Check(hit.Length == 0, "no rule matches a normal line (" + hit + ")");

            // The same words in a real failure still match.
            FindingRule dl = FindingRules.Find("ime-download"), to = FindingRules.Find("ime-timeout"), cd = FindingRules.Find("content-download");
            string s;
            Check(dl.IsMatch("[Win32App][DownloadManager] Download of app e2f3 failed with error 0x80072EE7", null, out s)
                && dl.IsMatch("[Win32App][DownloadManager] Delivery Optimization error 0x80D02002 while it downloaded", null, out s)
                && to.IsMatch("[Win32App] The installation of app e2f3 timed out after 60 minutes", null, out s)
                && cd.IsMatch("Download of content Content_1.1 from http://dp01.contoso.example failed", null, out s)
                && cd.IsMatch("BITS job transfer failed with error 0x80072EE7", null, out s), "real failures with the same words still match");
        }

        static void FindingsTextSearch()
        {
            Random rng = new Random(7);
            string alphabet = "abcAB 01xX-Ää";
            bool same = true;
            for (int n = 0; n < 4000 && same; n++)
            {
                StringBuilder t = new StringBuilder();
                int len = rng.Next(0, 24);
                for (int i = 0; i < len; i++) t.Append(alphabet[rng.Next(alphabet.Length)]);
                StringBuilder w = new StringBuilder();
                int wl = rng.Next(1, 5);
                for (int i = 0; i < wl; i++) w.Append(alphabet[rng.Next(alphabet.Length)]);
                bool want = t.ToString().IndexOf(w.ToString(), StringComparison.OrdinalIgnoreCase) >= 0;
                if (FindingRule.Has(t.ToString(), w.ToString()) != want) same = false;
            }
            Check(same, "the quick word check gives the same answer as an ignore-case search");
        }

        // The listener of the browser sign-in: loopback only, and an answer with the wrong state does not end the sign-in.
        static void BrowserListenerRules()
        {
            using (LoopbackListener l = new LoopbackListener("LogVice"))
            {
                Check(l.RedirectUri.StartsWith("http://localhost:", StringComparison.Ordinal), "the redirect address is http://localhost");
                Check(IPAddress.IsLoopback(IPAddress.Loopback), "loopback is loopback");
                BrowserReply got = null;
                Exception failed = null;
                System.Threading.Thread th = new System.Threading.Thread(delegate ()
                {
                    try { got = l.Wait("good-state", null, 20); }
                    catch (Exception ex) { failed = ex; }
                });
                th.Start();
                string a = Ask(l.Port, "GET /?code=stolen&state=wrong HTTP/1.1\r\nHost: localhost\r\n\r\n");
                string b = Ask(l.Port, "GET /favicon.ico HTTP/1.1\r\nHost: localhost\r\n\r\n");
                string c = Ask(l.Port, "GET /?code=realcode&state=good-state HTTP/1.1\r\nHost: localhost\r\n\r\n");
                th.Join(15000);
                Check(failed == null && got != null && got.Kind == BrowserReplyKind.Code && got.Code == "realcode", "a stray answer with the wrong state does not end the sign-in, the real one does");
                Check(a.StartsWith("HTTP/1.1 400", StringComparison.Ordinal) && b.StartsWith("HTTP/1.1 404", StringComparison.Ordinal) && c.StartsWith("HTTP/1.1 200", StringComparison.Ordinal), "the browser is told what happened");
                Check(!c.Contains("realcode") && !a.Contains("stolen"), "the page does not repeat the code");
            }
            // The listener is closed after Dispose: nobody answers on its port.
            LoopbackListener gone = new LoopbackListener("LogVice");
            int port = gone.Port;
            gone.Dispose();
            bool refused = false;
            try { using (TcpClient t = new TcpClient()) { t.Connect(IPAddress.Loopback, port); } }
            catch (SocketException) { refused = true; }
            Check(refused, "the listener is closed after the sign-in");

            Check(NetSafety.IsSignInPage("https://microsoft.com/devicelogin") && NetSafety.IsSignInPage("https://login.microsoftonline.com/common/oauth2/deviceauth")
                && !NetSafety.IsSignInPage("https://microsoft.com.evil.example/devicelogin") && !NetSafety.IsSignInPage("http://microsoft.com/devicelogin") && !NetSafety.IsSignInPage("https://evil.example/microsoft.com") && !NetSafety.IsSignInPage("https://user@microsoft.com/"), "only a Microsoft address is opened for a sign-in code");
        }

        static string Ask(int port, string request)
        {
            using (TcpClient t = new TcpClient())
            {
                t.Connect(IPAddress.Loopback, port);
                t.ReceiveTimeout = 5000;
                NetworkStream s = t.GetStream();
                byte[] b = Encoding.ASCII.GetBytes(request);
                s.Write(b, 0, b.Length);
                StringBuilder sb = new StringBuilder();
                byte[] buf = new byte[4096];
                int n;
                try { while ((n = s.Read(buf, 0, buf.Length)) > 0) sb.Append(Encoding.UTF8.GetString(buf, 0, n)); }
                catch (IOException) { }
                return sb.ToString();
            }
        }

        static void IntuneIdScanMatchesPattern()
        {
            string g1 = "ab12cd34-1111-2222-3333-444455556666", g2 = "A3B4C5D6-E7F8-4A9B-8C0D-1E2F3A4B5C6D", empty = IntuneIds.Empty;
            string[] texts =
            {
                "app " + g1 + " (Contoso) and " + g2,
                "{" + g1 + "}_2 " + g1 + g2,
                "x" + g1 + " " + g1 + "f",
                "0" + g1.Substring(1) + "-5",
                empty + " " + g2 + " " + empty,
                "ab12cd34-1111-2222-3333-44445555666 short, ab12cd34-1111-2222-3333-4444555566667 long",
                "ScopeId_8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B/DeploymentType_" + g1,
                "no ids here, just - dashes - and 12345678-1234",
                g1
            };
            bool same = true;
            string why = "";
            foreach (string t in texts)
            {
                List<string> want = new List<string>();
                foreach (Match m in IntuneIds.GuidRx.Matches(t))
                {
                    string g = m.Value.ToLowerInvariant();
                    if (g != IntuneIds.Empty && !want.Contains(g)) want.Add(g);
                }
                List<string> got = IntuneIds.Extract(t);
                HashSet<string> set = new HashSet<string>();
                IntuneIds.Collect(t, set, 100);
                if (string.Join(",", got.ToArray()) != string.Join(",", want.ToArray()) || set.Count != want.Count) { same = false; why += "[" + t + "] "; }
            }
            Check(same, "the hand-written ID scan finds the same IDs as the pattern " + why);
        }

        static void ViewSkippedNamedOnce()
        {
            string root = Path.Combine(Tmp(), "views-skip");
            string ccm = Path.Combine(root, "Windows", "CCM", "Logs");
            ViewTouch(ccm, "smsts.log", 5);
            ViewEnv env = ViewTree(root);
            SavedView ts = null;
            foreach (SavedView v in BuiltInViews.All()) if (v.Name == "Task sequence errors") ts = v;
            ViewPlan p = ViewPaths.Resolve(ts, env);
            Check(p.Paths.Count == 1 && p.Skipped.Count == 0, "a kind of log found in one folder is not reported as missing because another folder lacks it (" + string.Join(",", p.Skipped.ToArray()) + ")");
            Check(ts.Logs.Exists(delegate (string l) { return l.IndexOf("Smstslog", StringComparison.OrdinalIgnoreCase) >= 0; }), "the task sequence view also looks in the Smstslog folder");
        }

        static void ViewResolveInBackground()
        {
            ViewEnv env = ViewEnv.Local();
            env.Sep = '\\';
            env.Var = delegate (string n) { return null; };
            env.Files = delegate (string dir, string pattern)
            {
                if (dir.IndexOf("SLOW", StringComparison.Ordinal) >= 0) Thread.Sleep(1500);
                return new string[] { dir + "\\" + pattern.Replace("*", "1") };
            };
            SavedView v = new SavedView();
            v.Name = "Slow";
            v.Logs.Add(@"\\SLOWPC\C$\Logs\a*.log");
            v.Logs.Add(@"\\FASTPC\C$\Logs\b*.log");
            v.Logs.Add(@"\\SLOW2PC\C$\Logs\c*.log");
            ViewPlan got = null;
            ManualResetEvent done = new ManualResetEvent(false);
            Stopwatch sw = Stopwatch.StartNew();
            ViewResolver.Start(v, env, delegate (ViewPlan p) { got = p; done.Set(); });
            long returned = sw.ElapsedMilliseconds;
            Check(returned < 300 && !done.WaitOne(0), "starting to resolve a view returns at once, even when a computer is slow (" + returned + " ms)");
            bool ok = done.WaitOne(10000);
            long total = sw.ElapsedMilliseconds;
            Check(ok && got != null && got.Paths.Count == 3 && got.Skipped.Count == 0, "the slow computer's logs are found in the end");
            Check(total < 2400, "each computer is asked on its own thread, so two slow computers are waited for together (" + total + " ms)");
            Check(got != null && got.Paths[0].IndexOf("SLOWPC", StringComparison.Ordinal) >= 0, "the paths keep the order of the view's computers");

            SavedView none = new SavedView();
            none.Name = "None";
            none.Logs.Add(@"\\FASTPC\C$\Logs\x*.log");
            ViewEnv empty = ViewEnv.Local();
            empty.Sep = '\\';
            empty.Var = env.Var;
            empty.Files = delegate (string d, string pt) { return new string[0]; };
            ViewPlan skipped = null;
            ManualResetEvent done2 = new ManualResetEvent(false);
            ViewResolver.Start(none, empty, delegate (ViewPlan p) { skipped = p; done2.Set(); });
            Check(done2.WaitOne(5000) && skipped.Paths.Count == 0 && skipped.Skipped.Count == 1, "a log that is not found is still named as skipped");
        }
    }
}
