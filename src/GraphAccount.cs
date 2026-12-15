namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;

    // What an administrator can set for everyone under HKLM\SOFTWARE\Policies\LogVice. The values are described in policy\LogVice.admx.
    public static class GraphPolicy
    {
        public const string Key = @"HKLM\SOFTWARE\Policies\LogVice";
        public const string ClientIdValue = "GraphClientId", DisableValue = "DisableGraphSignIn";

        // Where the policy is read from. Tests replace it.
        public static IRegSource Source = new LiveRegistry();

        // The client ID of the policy, or null when it is not set or not a GUID.
        public static string ClientId
        {
            get
            {
                string v = Source.Value(Key, ClientIdValue);
                return SignInConfig.IsGuid(v) ? SignInConfig.CleanGuid(v) : null;
            }
        }

        // True when the policy hides the sign-in and the names from Intune.
        public static bool SignInOff
        {
            get
            {
                long n;
                string v = Source.Value(Key, DisableValue);
                return v != null && long.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out n) && n != 0;
            }
        }
    }

    // The sign-in settings that do not depend on the network.
    public static class SignInConfig
    {
        // Microsoft Graph Command Line Tools, the app Microsoft Graph PowerShell signs in with.
        public const string DefaultClientId = "14d82eec-204b-4c2f-b7e8-296a70dab67e";

        // The settings value (HKCU\Software\LogVice) for an app registration of the organization.
        public const string ClientIdPref = "GraphClientId";

        // Read only. Names of apps, scripts, profiles and policies, and of groups. Nothing else.
        public static readonly string[] Permissions =
        {
            "DeviceManagementApps.Read.All",
            "DeviceManagementConfiguration.Read.All",
            "DeviceManagementScripts.Read.All",
            "Group.Read.All"
        };

        static readonly Regex RxGuid = new Regex("^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$", RegexOptions.Compiled);

        public static bool IsGuid(string s)
        {
            return s != null && RxGuid.IsMatch(s.Trim().Trim('{', '}'));
        }

        public static string CleanGuid(string s)
        {
            return s.Trim().Trim('{', '}').ToLowerInvariant();
        }

        // The scopes of one sign-in: the account, a refresh token and the read-only permissions.
        public static string Scopes
        {
            get
            {
                StringBuilder b = new StringBuilder("openid profile offline_access");
                foreach (string p in Permissions) b.Append(" https://graph.microsoft.com/").Append(p);
                return b.ToString();
            }
        }

        // The client ID of the policy first, then the one in Settings, then the Microsoft Graph Command Line Tools app.
        public static string ResolveClientId(string policy, string settings)
        {
            if (IsGuid(policy)) return CleanGuid(policy);
            if (IsGuid(settings)) return CleanGuid(settings);
            return DefaultClientId;
        }

        public static string ClientId
        {
            get { return ResolveClientId(GraphPolicy.ClientId, Settings.Get(ClientIdPref)); }
        }

        // A tenant ID for the sign-in address, or "organizations" when the tenant is not known.
        public static string Authority(string tenant)
        {
            string t = IsGuid(tenant) ? CleanGuid(tenant) : "organizations";
            return "https://login.microsoftonline.com/" + t + "/oauth2/v2.0/";
        }

        // Says what a refusal from the sign-in service means, or null for an error without a known cause.
        public static string Explain(string error, string description)
        {
            string d = description ?? "";
            if (Has(d, "AADSTS50011"))
                return "The app has no redirect address http://localhost. Add it under Mobile and desktop applications in the app registration, or sign in with a code.";
            if (Has(d, "AADSTS700016"))
                return "The app (client ID) was not found in this tenant. Check the client ID in Settings, or ask an administrator.";
            if (Has(d, "AADSTS65001") || Has(d, "AADSTS65002") || Has(d, "AADSTS90094"))
                return "The tenant has not given this app permission to read Intune names. Ask an administrator to consent to " + string.Join(", ", Permissions) + ", or set your own app in Settings.";
            if (Has(d, "AADSTS53003") || Has(d, "AADSTS530003"))
                return "A Conditional Access policy blocked the sign-in from this device.";
            if (Has(d, "AADSTS7000218"))
                return "The app needs public client flows turned on (Allow public client flows) for the sign-in with a code.";
            if (Has(d, "AADSTS50076") || Has(d, "AADSTS50079"))
                return "The sign-in needs multi-factor authentication. Sign in again and finish it in the browser.";
            return null;
        }

        static bool Has(string text, string code)
        {
            return text.IndexOf(code, StringComparison.Ordinal) >= 0;
        }
    }

    public sealed class DeviceCode
    {
        public string Code;
        public string UserCode;
        public string VerificationUri;
        public string Message;
        public int Interval = 5;
        public int ExpiresIn = 900;
    }

    // The claims LogVice reads from the id_token or access token. The token is not validated here: it comes
    // straight from the sign-in service over TLS, and the service checks it again on every call.
    public sealed class TokenClaims
    {
        public string Upn;
        public string Name;
        public string TenantId;
        public string Nonce;

        public static TokenClaims Parse(string jwt)
        {
            TokenClaims c = new TokenClaims();
            try
            {
                string[] parts = (jwt ?? "").Split('.');
                if (parts.Length < 2) return c;
                string p = parts[1].Replace('-', '+').Replace('_', '/');
                while (p.Length % 4 != 0) p += "=";
                Dictionary<string, object> d = Json.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(p))) as Dictionary<string, object>;
                if (d == null) return c;
                c.Upn = Str(d, "preferred_username") ?? Str(d, "upn") ?? Str(d, "unique_name") ?? Str(d, "email");
                c.Name = Str(d, "name");
                c.TenantId = Str(d, "tid");
                c.Nonce = Str(d, "nonce");
            }
            catch (Exception) { }
            return c;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            object v = Json.Get(d, key);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }

    // The Entra sign-in of this run. The tokens stay in memory: nothing about the sign-in is written to disk.
    // Safe to call from several threads.
    public sealed class Account
    {
        static readonly object Gate = new object();
        static Account current;

        readonly ITokenEndpoint endpoint;
        readonly object sync = new object();
        string access, refresh;
        DateTime expires;

        public readonly string ClientId;
        // The tenant the sign-in was asked for: a tenant ID, or "organizations".
        public readonly string Tenant;
        public string Upn { get; private set; }
        public string DisplayName { get; private set; }
        // The tenant of the signed-in account, from the token.
        public string TenantId { get; private set; }

        public Account(ITokenEndpoint endpoint, string clientId, string tenant)
        {
            this.endpoint = endpoint;
            ClientId = SignInConfig.ResolveClientId(clientId, null);
            Tenant = SignInConfig.IsGuid(tenant) ? SignInConfig.CleanGuid(tenant) : "organizations";
        }

        // A new sign-in for this run, with the client ID of the policy or Settings.
        public static Account New()
        {
            return new Account(new GraphTokenEndpoint(), SignInConfig.ClientId, null);
        }

        // The account of this run, set by the window after it signed in, or null.
        public static Account Current
        {
            get { lock (Gate) return current; }
            set { lock (Gate) current = value; }
        }

        public bool SignedIn
        {
            get { lock (sync) return access != null || refresh != null; }
        }

        string Authority
        {
            get { return SignInConfig.Authority(Tenant); }
        }

        public DeviceCode Start()
        {
            Dictionary<string, object> r = endpoint.Post(Authority + "devicecode", "client_id=" + Uri.EscapeDataString(ClientId) + "&scope=" + Uri.EscapeDataString(SignInConfig.Scopes));
            string err = Str(r, "error_description") ?? Str(r, "error");
            if (err != null) throw new GraphException(SignInConfig.Explain(Str(r, "error"), err) ?? err);
            DeviceCode d = new DeviceCode();
            d.Code = Str(r, "device_code");
            d.UserCode = Str(r, "user_code");
            d.VerificationUri = Str(r, "verification_uri");
            if (!NetSafety.IsSignInPage(d.VerificationUri)) d.VerificationUri = "https://microsoft.com/devicelogin";
            d.Message = Str(r, "message");
            long? i = Json.Long(Json.Get(r, "interval"));
            long? e = Json.Long(Json.Get(r, "expires_in"));
            if (i.HasValue && i.Value > 0) d.Interval = (int)i.Value;
            if (e.HasValue && e.Value > 0) d.ExpiresIn = (int)e.Value;
            if (string.IsNullOrEmpty(d.Code) || string.IsNullOrEmpty(d.UserCode)) throw new GraphException("The sign-in service did not return a code.");
            return d;
        }

        // Waits until the person has signed in. pause is how long to wait between polls; tests pass a short one.
        public void Wait(DeviceCode d, WaitHandle cancel, Func<int, bool> pause)
        {
            DateTime until = DateTime.UtcNow.AddSeconds(d.ExpiresIn);
            int interval = d.Interval;
            while (DateTime.UtcNow < until)
            {
                bool cancelled = pause != null ? pause(interval) : cancel != null && cancel.WaitOne(TimeSpan.FromSeconds(interval));
                if (cancelled) throw new OperationCanceledException();
                Dictionary<string, object> r = endpoint.Post(Authority + "token",
                    "grant_type=urn%3Aietf%3Aparams%3Aoauth%3Agrant-type%3Adevice_code&client_id=" + Uri.EscapeDataString(ClientId) + "&device_code=" + Uri.EscapeDataString(d.Code));
                if (Take(r, null)) return;
                string err = Str(r, "error");
                if (err == "authorization_pending") continue;
                if (err == "slow_down") { interval += 5; continue; }
                if (err == "expired_token") throw new GraphException("The code expired. Start again.");
                string known = SignInConfig.Explain(err, Str(r, "error_description"));
                if (known != null) throw new GraphException(known);
                if (err == "authorization_declined" || err == "access_denied") throw new GraphException("The sign-in was declined.");
                throw new GraphException(Str(r, "error_description") ?? err ?? "The sign-in failed.");
            }
            throw new GraphException("The code expired. Start again.");
        }

        // Opens the loopback listener and builds the address for the browser. The caller opens Url and then calls
        // WaitBrowser. loginHint is a user name that is already known, or null. Throws SignInFallbackException when
        // the listener cannot be opened.
        public BrowserSession StartBrowser(string loginHint, bool selectAccount)
        {
            BrowserSession s = new BrowserSession();
            try
            {
                s.Listener = new LoopbackListener("LogVice");
            }
            catch (Exception ex)
            {
                throw new SignInFallbackException("LogVice could not listen on this PC for the browser (" + ex.Message + ").");
            }
            s.RedirectUri = s.Listener.RedirectUri;
            s.Verifier = Pkce.NewVerifier();
            s.State = Pkce.Random(32);
            s.Nonce = Pkce.Random(32);
            s.Url = BrowserAuth.AuthorizeUrl(Tenant, ClientId, s.RedirectUri, SignInConfig.Scopes, s.State, s.Nonce, Pkce.Challenge(s.Verifier), loginHint, selectAccount);
            return s;
        }

        // Waits until the browser comes back, then trades the code for the tokens. The listener is closed on the way out.
        // Throws OperationCanceledException on cancel and GraphException with plain words on any other end.
        public void WaitBrowser(BrowserSession s, WaitHandle cancel, int timeoutSeconds)
        {
            BrowserReply r;
            try { r = s.Listener.Wait(s.State, cancel, timeoutSeconds); }
            catch (TimeoutException)
            {
                throw new GraphException("No answer came from the browser. If the page there shows AADSTS50011, the app needs the redirect address http://localhost; otherwise try again or sign in with a code.");
            }
            finally { s.Dispose(); }
            if (r.Kind == BrowserReplyKind.StateMismatch) throw new GraphException("The answer did not belong to this sign-in. Start again.");
            if (r.Kind == BrowserReplyKind.Error) throw new GraphException(BrowserAuth.ErrorText(r.Error, r.Description));
            Redeem(r.Code, s);
        }

        // Trades the code for the tokens. The code and the verifier are not kept or written anywhere.
        void Redeem(string code, BrowserSession s)
        {
            Dictionary<string, object> t = endpoint.Post(Authority + "token",
                "grant_type=authorization_code&client_id=" + Uri.EscapeDataString(ClientId) + "&code=" + Uri.EscapeDataString(code) +
                "&redirect_uri=" + Uri.EscapeDataString(s.RedirectUri) + "&code_verifier=" + Uri.EscapeDataString(s.Verifier) +
                "&scope=" + Uri.EscapeDataString(SignInConfig.Scopes));
            if (!Take(t, s.Nonce))
            {
                string err = Str(t, "error");
                string desc = Str(t, "error_description");
                throw new GraphException(SignInConfig.Explain(err, desc) ?? (err == "access_denied" ? "The sign-in was declined." : null) ?? BrowserAuth.ErrorText(err, desc));
            }
        }

        // The access token, renewed with the refresh token when it has five minutes or less left.
        public string AccessToken()
        {
            string rt;
            lock (sync)
            {
                if (access != null && DateTime.UtcNow < expires.AddMinutes(-5)) return access;
                if (refresh == null)
                {
                    if (access != null) return access;
                    throw new GraphException("Not signed in.");
                }
                rt = refresh;
            }
            Dictionary<string, object> r = endpoint.Post(Authority + "token",
                "grant_type=refresh_token&client_id=" + Uri.EscapeDataString(ClientId) + "&refresh_token=" + Uri.EscapeDataString(rt) + "&scope=" + Uri.EscapeDataString(SignInConfig.Scopes));
            if (!Take(r, null))
            {
                string err = Str(r, "error");
                if (err == "invalid_grant" || err == "interaction_required")
                {
                    SignOut();
                    throw new GraphException("The sign-in has expired. Sign in again.");
                }
                throw new GraphException(Str(r, "error_description") ?? err ?? "The sign-in could not be renewed.");
            }
            lock (sync) return access;
        }

        // Forgets the tokens.
        public void SignOut()
        {
            lock (sync)
            {
                access = null;
                refresh = null;
                expires = DateTime.MinValue;
            }
        }

        // With a nonce, an id_token that carries another nonce is refused.
        bool Take(Dictionary<string, object> r, string nonce)
        {
            string token = Str(r, "access_token");
            if (string.IsNullOrEmpty(token)) return false;
            if (nonce != null)
            {
                string n = TokenClaims.Parse(Str(r, "id_token")).Nonce;
                if (n != null && n != nonce) throw new GraphException("The sign-in answer did not belong to this sign-in. Start again.");
            }
            lock (sync)
            {
                access = token;
                string rt = Str(r, "refresh_token");
                if (!string.IsNullOrEmpty(rt)) refresh = rt;
                long? e = Json.Long(Json.Get(r, "expires_in"));
                expires = DateTime.UtcNow.AddSeconds(e ?? 3600);
                TokenClaims c = TokenClaims.Parse(Str(r, "id_token"));
                if (c.Upn == null && c.TenantId == null) c = TokenClaims.Parse(token);
                if (c.Upn != null) Upn = c.Upn;
                if (c.Name != null) DisplayName = c.Name;
                if (c.TenantId != null) TenantId = c.TenantId;
            }
            return true;
        }

        static string Str(Dictionary<string, object> d, string key)
        {
            if (d == null) return null;
            object v = Json.Get(d, key);
            return v == null ? null : Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }
}
