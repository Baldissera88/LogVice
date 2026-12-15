namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;
    using System.Text;
    using System.Threading;

    // Microsoft Graph over HTTP, read only. The sign-in token goes only to graph.microsoft.com and login.microsoftonline.com,
    // over HTTPS, and no call that carries a token follows a redirect. Nothing from a log is ever sent: only IDs.

    public sealed class GraphException : Exception
    {
        // The HTTP status of the answer when there was one, and the technical text for the Details. Not for the status bar.
        public readonly int Status;
        public readonly string Technical;

        public GraphException(string message) : base(message) { }

        public GraphException(string message, int status, string technical) : base(message)
        {
            Status = status;
            Technical = technical;
        }

        public bool Throttled
        {
            get { return Status == 429 || Status == 503; }
        }
    }

    // One answer of Microsoft Graph: the status and the JSON object (null when the body was not one).
    public sealed class GraphReply
    {
        public int Status;
        public Dictionary<string, object> Json;
    }

    // The calls the name lookup makes. The app uses GraphApi, tests use a fake.
    public interface IGraphApi
    {
        GraphReply Get(string pathOrUrl);
        GraphReply Post(string path, string jsonBody);
    }

    // The sign-in service (login.microsoftonline.com). Tests replace it, the app uses GraphTokenEndpoint.
    public interface ITokenEndpoint
    {
        Dictionary<string, object> Post(string url, string form);
    }

    // Rules for the network calls that carry a token, kept apart from the HTTP code so they can be tested.
    public static class NetSafety
    {
        public const string GraphHost = "graph.microsoft.com";
        public const string LoginHost = "login.microsoftonline.com";

        // A token is only sent to Microsoft Graph and the Microsoft sign-in service, over HTTPS on the default port,
        // without a user name in the address.
        public static bool IsTokenUrl(string url)
        {
            Uri u = Parse(url);
            if (u == null) return false;
            return string.Equals(u.Host, GraphHost, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Host, LoginHost, StringComparison.OrdinalIgnoreCase);
        }

        public static bool IsGraphUrl(string url)
        {
            Uri u = Parse(url);
            return u != null && string.Equals(u.Host, GraphHost, StringComparison.OrdinalIgnoreCase);
        }

        // The page where a sign-in code is typed: https, on a Microsoft sign-in address. The address comes from the service, but
        // the person is sent there with a code in the clipboard, so a different host is never opened.
        public static bool IsSignInPage(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return false;
            if (u.Scheme != Uri.UriSchemeHttps || !string.IsNullOrEmpty(u.UserInfo)) return false;
            string h = u.Host.ToLowerInvariant();
            return h == "microsoft.com" || h.EndsWith(".microsoft.com", StringComparison.Ordinal) || h == "microsoftonline.com" || h.EndsWith(".microsoftonline.com", StringComparison.Ordinal);
        }

        static Uri Parse(string url)
        {
            Uri u;
            if (string.IsNullOrEmpty(url) || !Uri.TryCreate(url, UriKind.Absolute, out u)) return null;
            if (u.Scheme != Uri.UriSchemeHttps || !u.IsDefaultPort || !string.IsNullOrEmpty(u.UserInfo)) return null;
            return u;
        }
    }

    // When to try a throttled or busy Microsoft Graph call again.
    public static class Retry
    {
        // Longest time one call may wait in all, over its retries.
        public const int BudgetSeconds = 60;
        public const int MaxAttempts = 5;

        public static bool IsRetryable(int status)
        {
            return status == 429 || status == 503 || status == 502 || status == 504;
        }

        // The Retry-After header: a number of seconds, or an HTTP date. Null when it is missing or makes no sense.
        public static TimeSpan? ParseRetryAfter(string header, DateTime nowUtc)
        {
            if (string.IsNullOrEmpty(header)) return null;
            string h = header.Trim();
            int sec;
            if (int.TryParse(h, NumberStyles.None, CultureInfo.InvariantCulture, out sec))
                return sec > 86400 ? (TimeSpan?)null : TimeSpan.FromSeconds(sec);
            DateTime when;
            if (DateTime.TryParse(h, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out when))
            {
                TimeSpan d = when - nowUtc.ToUniversalTime();
                if (d < TimeSpan.Zero) d = TimeSpan.Zero;
                return d.TotalSeconds > 86400 ? (TimeSpan?)null : d;
            }
            return null;
        }

        // How long to wait before attempt number attempt+1 (attempt counts from 0), or null when to give up. Without
        // Retry-After it doubles from 2 seconds. A little random time is added so many PCs do not come back together.
        public static TimeSpan? Delay(int attempt, TimeSpan? retryAfter, TimeSpan spent, Random rng)
        {
            if (attempt >= MaxAttempts - 1) return null;
            double baseSec = retryAfter.HasValue ? Math.Max(retryAfter.Value.TotalSeconds, 1) : Math.Min(2 * Math.Pow(2, attempt), 16);
            double jitter = (rng ?? new Random()).NextDouble() * Math.Min(1.0 + baseSec * 0.1, 3.0);
            double total = baseSec + jitter;
            if (spent.TotalSeconds + total > BudgetSeconds) return null;
            return TimeSpan.FromSeconds(total);
        }
    }

    // What went wrong with a Microsoft Graph call, in one short plain sentence. Never the raw answer of the service.
    public static class GraphErrors
    {
        public static string Explain(int status, string serviceMessage, string what, string permission)
        {
            what = string.IsNullOrEmpty(what) ? "the data" : what;
            switch (status)
            {
                case 429:
                    return "Intune is busy (too many requests), so " + what + " could not be read. Try again in a minute.";
                case 502:
                case 503:
                case 504:
                    return "Intune is not answering right now (HTTP " + status.ToString(CultureInfo.InvariantCulture) + "), so " + what + " could not be read. Try again in a minute.";
                case 401:
                    return "The sign-in has expired. Sign in again.";
                case 403:
                    return "Access denied to " + what + ". The account needs a role that can read Intune" + (string.IsNullOrEmpty(permission) ? "." : " and consent to " + permission + ".");
                case 404:
                    return Capital(what) + " was not found.";
            }
            if (status >= 300 && status < 400)
                return "Microsoft Graph sent LogVice to another address, which it does not follow, so " + what + " could not be read.";
            string msg = Plain(serviceMessage, 120);
            return "Could not read " + what + " (HTTP " + status.ToString(CultureInfo.InvariantCulture) + (msg == null ? "" : ": " + msg) + ").";
        }

        // The message of the service when it is plain text. JSON, HTML and long texts are dropped.
        public static string Plain(string s, int max)
        {
            if (string.IsNullOrEmpty(s) || s.Trim().Length == 0) return null;
            string t = s.Replace("\r", " ").Replace("\n", " ").Trim();
            if (t.Length == 0 || t[0] == '{' || t[0] == '[' || t[0] == '<') return null;
            if (t.IndexOf("\":", StringComparison.Ordinal) >= 0) return null;
            return t.Length <= max ? t : t.Substring(0, Math.Max(0, max - 1)).TrimEnd() + "\u2026";
        }

        // The text for the status line: the sentence of a GraphException, or a short one for any other exception.
        public static string Sentence(Exception ex)
        {
            if (ex == null) return "Something went wrong.";
            string m = Plain(ex.Message, 200);
            return m ?? "Intune could not be read.";
        }

        // The error of a reply that is not a success, as one sentence.
        public static GraphException Fail(GraphReply r, string what, string permission)
        {
            string msg = null;
            Dictionary<string, object> e = Json.Get(r.Json, "error") as Dictionary<string, object>;
            if (e != null) msg = Json.Text(Json.Get(e, "message"));
            return new GraphException(Explain(r.Status, msg, what, permission), r.Status, msg);
        }

        static string Capital(string s)
        {
            return s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }
    }

    // The HTTP code. Only Account and GraphApi call it.
    public static class GraphHttp
    {
        static HttpWebRequest Request(string url)
        {
            // The sign-in token goes only to Microsoft's own hosts.
            if (!NetSafety.IsTokenUrl(url)) throw new GraphException("LogVice sends the sign-in only to Microsoft Graph and the Microsoft sign-in service.");
            // .NET Framework 4.5 does not offer TLS 1.2 by default.
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch (Exception) { }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.AllowAutoRedirect = false;
            req.Timeout = 60000;
            req.ReadWriteTimeout = 60000;
            req.UserAgent = "LogVice/" + Program.Version;
            try
            {
                req.Proxy = WebRequest.GetSystemWebProxy();
                req.Proxy.Credentials = CredentialCache.DefaultCredentials;
            }
            catch (Exception) { }
            return req;
        }

        // The sign-in service. Answers with the JSON body also for error responses, which carry the error code.
        public static Dictionary<string, object> Post(string url, string form)
        {
            HttpWebRequest req = Request(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            byte[] body = Encoding.UTF8.GetBytes(form);
            req.ContentLength = body.Length;
            using (Stream s = req.GetRequestStream()) s.Write(body, 0, body.Length);
            HttpWebResponse resp;
            try { resp = (HttpWebResponse)req.GetResponse(); }
            catch (WebException ex)
            {
                resp = ex.Response as HttpWebResponse;
                if (resp == null) throw new GraphException("Could not reach " + req.RequestUri.Host + ".");
            }
            using (resp)
            using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                Dictionary<string, object> d = ParseObject(ReadLimited(r));
                if (d == null) throw new GraphException("Unexpected answer from " + req.RequestUri.Host + " (HTTP " + (int)resp.StatusCode + ").");
                return d;
            }
        }

        // One call to Microsoft Graph with the status code, for GET and POST with a JSON body. A busy service is asked again
        // after the time it names in Retry-After, or after a growing wait. All the waiting of one call is at most Retry.BudgetSeconds.
        public static GraphReply Call(string method, string url, string token, string jsonBody, WaitHandle cancel)
        {
            DateTime started = DateTime.UtcNow;
            Random rng = new Random();
            for (int attempt = 0; ; attempt++)
            {
                HttpWebRequest req = Request(url);
                req.Method = method;
                req.Accept = "application/json";
                req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
                if (jsonBody != null)
                {
                    req.ContentType = "application/json";
                    byte[] body = Encoding.UTF8.GetBytes(jsonBody);
                    req.ContentLength = body.Length;
                    using (Stream st = req.GetRequestStream()) st.Write(body, 0, body.Length);
                }
                HttpWebResponse resp;
                try { resp = (HttpWebResponse)req.GetResponse(); }
                catch (WebException ex)
                {
                    resp = ex.Response as HttpWebResponse;
                    if (resp == null) throw new GraphException("Could not reach " + req.RequestUri.Host + ". Check the network and try again.");
                }
                using (resp)
                {
                    int status = (int)resp.StatusCode;
                    if (Retry.IsRetryable(status))
                    {
                        TimeSpan? wait = Retry.Delay(attempt, Retry.ParseRetryAfter(resp.Headers["Retry-After"], DateTime.UtcNow), DateTime.UtcNow - started, rng);
                        if (wait.HasValue)
                        {
                            if (cancel != null) { if (cancel.WaitOne(wait.Value)) throw new OperationCanceledException(); }
                            else Thread.Sleep(wait.Value);
                            continue;
                        }
                    }
                    using (StreamReader r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    {
                        GraphReply g = new GraphReply();
                        g.Status = status;
                        g.Json = ParseObject(ReadLimited(r));
                        return g;
                    }
                }
            }
        }

        // An answer larger than 16 MB is not read.
        static string ReadLimited(StreamReader r)
        {
            StringBuilder b = new StringBuilder();
            char[] buf = new char[8192];
            int n;
            while ((n = r.Read(buf, 0, buf.Length)) > 0)
            {
                b.Append(buf, 0, n);
                if (b.Length > 16 * 1024 * 1024) throw new GraphException("The answer of the service was too large to read.");
            }
            return b.ToString();
        }

        // A reply that is not a JSON object (an HTML error page, an empty body) gives null, never an exception.
        static Dictionary<string, object> ParseObject(string text)
        {
            try { return Json.Parse(text) as Dictionary<string, object>; }
            catch (Exception) { return null; }
        }
    }

    // The sign-in service over HTTP, for Account.
    public sealed class GraphTokenEndpoint : ITokenEndpoint
    {
        public Dictionary<string, object> Post(string url, string form)
        {
            return GraphHttp.Post(url, form);
        }
    }

    // Microsoft Graph over HTTP, with the token of an Account (renewed when needed).
    public sealed class GraphApi : IGraphApi
    {
        const string Root = "https://graph.microsoft.com";
        readonly Account account;
        readonly WaitHandle cancel;

        // cancel ends a wait between two tries of a busy service.
        public GraphApi(Account account, WaitHandle cancel)
        {
            this.account = account;
            this.cancel = cancel;
        }

        static string Url(string pathOrUrl)
        {
            if (pathOrUrl == null) throw new GraphException("No address.");
            // A full address (the next page of a list) is followed only when it is on Microsoft Graph.
            if (pathOrUrl.StartsWith("http", StringComparison.OrdinalIgnoreCase))
            {
                if (!NetSafety.IsGraphUrl(pathOrUrl)) throw new GraphException("Refusing to send the sign-in to another host.");
                return pathOrUrl;
            }
            if (!pathOrUrl.StartsWith("/", StringComparison.Ordinal)) throw new GraphException("Refusing an address that is not a Microsoft Graph path.");
            return Root + pathOrUrl;
        }

        public GraphReply Get(string pathOrUrl)
        {
            return GraphHttp.Call("GET", Url(pathOrUrl), account.AccessToken(), null, cancel);
        }

        public GraphReply Post(string path, string jsonBody)
        {
            return GraphHttp.Call("POST", Url(path), account.AccessToken(), jsonBody, cancel);
        }
    }
}
