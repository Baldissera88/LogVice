namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Net;

    // Why a check failed in plain words, the wait that GitHub asks for, the answer kept with its ETag, and the way around the API.
    static partial class Program
    {
        static void UpdateErrorTests()
        {
            UpdateReasonMapping();
            UpdateWaitTimes();
            UpdateTagsAndAssets();
            UpdateChecksWithFakeGitHub();
        }

        static readonly DateTime Noon = new DateTime(2026, 12, 17, 12, 0, 0, DateTimeKind.Utc);

        static long Epoch(DateTime utc)
        {
            return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        }

        static string LocalClock(DateTime utc)
        {
            return DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        static UpdateReply Reply(int code, string reason, string body)
        {
            UpdateReply a = new UpdateReply();
            a.Status = code;
            a.Reason = reason;
            a.Body = body;
            return a;
        }

        static void UpdateReasonMapping()
        {
            DateTime reset = Noon.AddMinutes(42);
            UpdateReply limit = Reply(403, "rate limit exceeded", "{\"message\":\"API rate limit exceeded for 1.2.3.4.\"}");
            limit.RateRemaining = "0";
            limit.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
            UpdateFailure f = UpdateReasons.ForReply(limit, Noon);
            Check(f.Wait && f.RetryUtc == reset && f.Text == "GitHub asked LogVice to wait. It checks again after " + LocalClock(reset) + "." && f.Detail == "ProtocolError 403 rate limit", "403 with no calls left: a wait until the reset, in local time");

            UpdateReply bodyOnly = Reply(403, "Forbidden", "{\"message\":\"You have exceeded a secondary rate limit.\"}");
            Check(UpdateReasons.ForReply(bodyOnly, Noon).Wait, "403 whose text mentions the rate limit is a wait");
            UpdateReply other403 = Reply(403, "Forbidden", "{\"message\":\"Blocked by the web filter\"}");
            other403.RateRemaining = "42";
            f = UpdateReasons.ForReply(other403, Noon);
            Check(!f.Wait && f.Text == "GitHub answered with 403 Forbidden." && f.Detail == "ProtocolError 403", "another 403 is an answer, not a wait");

            UpdateReply tooMany = Reply(429, "Too Many Requests", "");
            tooMany.RetryAfter = "120";
            f = UpdateReasons.ForReply(tooMany, Noon);
            Check(f.Wait && f.RetryUtc == Noon.AddSeconds(120) && f.Detail == "ProtocolError 429 rate limit", "429 with Retry-After waits that long");
            f = UpdateReasons.ForReply(Reply(429, "Too Many Requests", ""), Noon);
            Check(f.Wait && f.RetryUtc == Noon + UpdateReasons.DefaultWait, "429 with no time waits a default");

            f = UpdateReasons.ForReply(Reply(407, "Proxy Authentication Required", ""), Noon);
            Check(f.Text == "The proxy asked for a sign-in, so GitHub could not be reached." && f.Detail == "ProtocolError 407" && !f.Wait, "407: the proxy wants a sign-in");
            f = UpdateReasons.ForReply(Reply(404, "Not Found", ""), Noon);
            Check(f.Text == "No release has been published yet.", "404 stays as it was");
            f = UpdateReasons.ForReply(Reply(502, "Bad Gateway", ""), Noon);
            Check(f.Text == "GitHub answered with 502 Bad Gateway." && f.Detail == "ProtocolError 502", "another status is said with its code and reason");
            f = UpdateReasons.ForReply(Reply(500, "", ""), Noon);
            Check(f.Text == "GitHub answered with 500 Internal Server Error.", "a missing reason is filled in from the status");

            Check(UpdateReasons.ForStatus(WebExceptionStatus.TrustFailure).Text == "The connection to GitHub was not trusted. A proxy that inspects HTTPS may be in the way.", "TrustFailure: not trusted");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.SecureChannelFailure).Text == UpdateReasons.NotTrusted, "SecureChannelFailure: not trusted");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.NameResolutionFailure).Text == "github.com could not be found. Is this PC online?", "NameResolutionFailure: github.com not found");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.ProxyNameResolutionFailure).Text == UpdateReasons.NotFound, "ProxyNameResolutionFailure: github.com not found");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.Timeout).Text == "GitHub did not answer in time.", "Timeout: no answer in time");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.ConnectFailure).Text == "GitHub could not be reached." && UpdateReasons.ForStatus(WebExceptionStatus.ConnectFailure).Detail == "ConnectFailure", "ConnectFailure: could not be reached, with the status as detail");
            Check(UpdateReasons.ForStatus(WebExceptionStatus.TrustFailure).Detail == "TrustFailure" && UpdateReasons.ForStatus(WebExceptionStatus.Timeout).Detail == "Timeout", "the exact status is kept as detail");
            Check(UpdateReasons.ForException(new IOException("x")).Text == "GitHub could not be reached." && UpdateReasons.ForException(new IOException("x")).Detail == "IOException", "any other failure is a plain could not be reached");
            Check(UpdateReasons.ForException(new WebException("x", WebExceptionStatus.Timeout)).Text == UpdateReasons.TimedOut, "a WebException is read by its status");
            Check(UpdateReasons.WaitText(reset).EndsWith(LocalClock(reset) + "."), "the wait names the local time");
        }

        static void UpdateWaitTimes()
        {
            DateTime reset = Noon.AddMinutes(30);
            Check(UpdateReasons.ParseReset(Epoch(reset).ToString(CultureInfo.InvariantCulture), Noon) == reset, "X-RateLimit-Reset is seconds since 1970 in UTC");
            Check(UpdateReasons.ParseReset(null, Noon) == null && UpdateReasons.ParseReset("soon", Noon) == null && UpdateReasons.ParseReset("-5", Noon) == null && UpdateReasons.ParseReset("0", Noon) == null, "a reset that is missing or not a number is not used");
            Check(UpdateReasons.ParseReset(Epoch(Noon.AddDays(30)).ToString(CultureInfo.InvariantCulture), Noon) == null, "a reset a month away is not believed");
            Check(UpdateReasons.ParseRetryAfter("90", Noon) == Noon.AddSeconds(90) && UpdateReasons.ParseRetryAfter("abc", Noon) == null && UpdateReasons.ParseRetryAfter("", Noon) == null, "Retry-After in seconds");
            Check(UpdateReasons.ParseRetryAfter("Thu, 17 Dec 2026 12:10:00 GMT", Noon) == Noon.AddMinutes(10), "Retry-After as a date");
            Check(UpdateReasons.RetryAt(Epoch(reset).ToString(CultureInfo.InvariantCulture), "60", Noon) == reset, "the later of reset and Retry-After");
            Check(UpdateReasons.RetryAt(Epoch(Noon.AddMinutes(1)).ToString(CultureInfo.InvariantCulture), "300", Noon) == Noon.AddSeconds(300), "Retry-After later than the reset wins");
            Check(UpdateReasons.RetryAt(Epoch(Noon.AddMinutes(-5)).ToString(CultureInfo.InvariantCulture), null, Noon) == Noon + UpdateReasons.DefaultWait, "a reset in the past gives the default wait");
            Check(UpdateReasons.RetryAt(null, null, Noon) == Noon + UpdateReasons.DefaultWait, "no time at all gives the default wait");
            Check(UpdateReasons.IsRateLimit(429, null, "") && UpdateReasons.IsRateLimit(403, "0", "") && UpdateReasons.IsRateLimit(403, null, "API Rate Limit exceeded") && !UpdateReasons.IsRateLimit(403, "5", "denied") && !UpdateReasons.IsRateLimit(500, "0", ""), "what is a rate limit");

            DateTime? until = reset;
            Check(UpdateReasons.ShouldSkip(until, Noon, false), "an automatic check waits for the reset");
            Check(!UpdateReasons.ShouldSkip(until, Noon, true), "Check now may always try");
            Check(!UpdateReasons.ShouldSkip(until, reset, false) && !UpdateReasons.ShouldSkip(until, reset.AddSeconds(1), false), "after the reset an automatic check runs");
            Check(!UpdateReasons.ShouldSkip(null, Noon, false), "without a wait nothing is skipped");
        }

        static void UpdateTagsAndAssets()
        {
            string url = Updates.LatestPageUrl;
            Check(url == "https://github.com/Baldissera88/LogVice/releases/latest", "the page of the latest release");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/LogVice/releases/tag/v3.1.1") == "v3.1.1", "the tag is read from the redirect");
            Check(UpdateReasons.TagFromLocation(url, "/Baldissera88/LogVice/releases/tag/v3.2.0") == "v3.2.0", "a redirect with only a path is read too");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/baldissera88/logvice/releases/tag/v3.1.1") == "v3.1.1", "the repository name is not case sensitive");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/LogVice/releases") == null, "no release: the redirect goes to the list");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/Other/LogVice/releases/tag/v9.0.0") == null, "another repository is not taken");
            Check(UpdateReasons.TagFromLocation(url, "https://evil.example/Baldissera88/LogVice/releases/tag/v9.0.0") == null, "another host is not taken");
            Check(UpdateReasons.TagFromLocation(url, "http://github.com/Baldissera88/LogVice/releases/tag/v9.0.0") == null, "http is not taken");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/LogVice/releases/tag/v1%2e0/../x") == null, "a tag with a path in it is not taken");
            Check(UpdateReasons.TagFromLocation(url, "https://github.com/Baldissera88/LogVice/releases/tag/..") == null && UpdateReasons.TagFromLocation(url, null) == null && UpdateReasons.TagFromLocation(url, "") == null, "no tag, no answer");

            Check(UpdateReasons.AssetUrl("v3.1.1", "LogVice.msi") == "https://github.com/Baldissera88/LogVice/releases/download/v3.1.1/LogVice.msi", "the address of the MSI");
            Check(UpdateReasons.AssetUrl("v3.1.1", "LogVice.exe") == "https://github.com/Baldissera88/LogVice/releases/download/v3.1.1/LogVice.exe", "the address of the exe");
            Check(UpdateReasons.AssetUrl("v3.1.1", "SHA256SUMS.txt") == "https://github.com/Baldissera88/LogVice/releases/download/v3.1.1/SHA256SUMS.txt", "the address of the checksums");
            Check(UpdateReasons.AssetUrl("v3.1.1", "Other.msi") == null && UpdateReasons.AssetUrl("../x", "LogVice.msi") == null && UpdateReasons.AssetUrl(null, "LogVice.msi") == null, "no address for another file or a tag with a path");
            Check(Updates.AllowedUrl(UpdateReasons.AssetUrl("v3.1.1", "LogVice.msi")) && Updates.AllowedUrl(UpdateReasons.ChangelogUrl("v3.1.1")) && Updates.AllowedUrl(Updates.LatestPageUrl), "the addresses of the fallback are allowed");
            Check(UpdateReasons.ChangelogUrl("v3.1.1") == "https://raw.githubusercontent.com/Baldissera88/LogVice/v3.1.1/CHANGELOG.md", "the changelog at the tag");
            Check(!Updates.AllowedUrl("https://evil.example/Baldissera88/LogVice/releases/latest") && !Updates.AllowedUrl("http://github.com/Baldissera88/LogVice/releases/latest") && !Updates.AllowedUrl("https://github.com.evil.example/x") && !Updates.AllowedUrl("https://github.com:8443/x") && !Updates.AllowedUrl("https://user@github.com/x") && !Updates.AllowedUrl("https://notgithubusercontent.com/x"), "other hosts are still not allowed");
            bool refused = false;
            try { Updates.NextUrl(Updates.LatestPageUrl, "https://evil.example/Baldissera88/LogVice/releases/tag/v9.9.9"); }
            catch (WebException) { refused = true; }
            Check(refused, "a redirect to another host is still refused");
        }

        const string ApiJson = "{\"tag_name\":\"v99.0.0\",\"html_url\":\"https://github.com/Baldissera88/LogVice/releases/tag/v99.0.0\",\"body\":\"Fixes.\",\"assets\":[{\"browser_download_url\":\"https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/LogVice.msi\"},{\"browser_download_url\":\"https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/LogVice.exe\"},{\"browser_download_url\":\"https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/SHA256SUMS.txt\"}]}";

        static void UpdateChecksWithFakeGitHub()
        {
            Func<string> gate = Updates.Gate;
            Func<UpdateRequest, UpdateReply> send = Updates.Send;
            Func<DateTime> clock = Updates.UtcNow;
            string cachePath = Updates.CachePath;
            bool ro = Settings.ReadOnly;
            string dir = Path.Combine(Path.GetTempPath(), "logvice-updcache-" + Guid.NewGuid().ToString("N"));
            Settings.ReadOnly = true;
            try
            {
                Updates.Gate = delegate { return null; };
                Updates.UtcNow = delegate { return Noon; };
                Updates.WaitUntil = null;
                Updates.LastFailedTry = null;
                List<UpdateRequest> asked = new List<UpdateRequest>();

                // The answer is kept with its ETag; the next check sends it and a 304 reuses the body.
                Updates.CachePath = Path.Combine(dir, "update-latest.txt");
                Settings.ReadOnly = false;
                UpdateCache.Save(Updates.CachePath, "W/\"abc\"", "Wed, 16 Dec 2026 08:00:00 GMT", ApiJson, Noon.AddHours(-3));
                Settings.ReadOnly = true;
                UpdateCache kept = UpdateCache.Load(Updates.CachePath);
                Check(kept != null && kept.ETag == "W/\"abc\"" && kept.LastModified == "Wed, 16 Dec 2026 08:00:00 GMT" && kept.Body == ApiJson && kept.SavedUtc == Noon.AddHours(-3), "the answer, its ETag and its Last-Modified are kept in a file");
                Updates.Send = delegate (UpdateRequest q)
                {
                    asked.Add(q);
                    UpdateReply a = Reply(304, "Not Modified", null);
                    a.RateRemaining = "55";
                    return a;
                };
                UpdateInfo r = Updates.Check(false);
                Check(asked.Count == 1 && asked[0].Url == Updates.ApiUrl && asked[0].IfNoneMatch == "W/\"abc\"" && asked[0].IfModifiedSince == "Wed, 16 Dec 2026 08:00:00 GMT", "the check sends If-None-Match and If-Modified-Since");
                Check(r.Error == null && r.Latest == "99.0.0" && r.Newer && r.MsiUrl != null && r.SumsUrl != null && r.CheckedUtc == Noon, "a 304 reuses the kept answer");
                Check(UpdateCache.Load(Updates.CachePath) == null || UpdateCache.Load(Updates.CachePath).Body == ApiJson, "the kept answer is still the same");

                // A 200 with no kept answer sends no ETag.
                Updates.CachePath = Path.Combine(dir, "none.txt");
                asked.Clear();
                Updates.Send = delegate (UpdateRequest q) { asked.Add(q); UpdateReply a = Reply(200, "OK", ApiJson); a.ETag = "\"e1\""; return a; };
                r = Updates.Check(false);
                Check(asked.Count == 1 && asked[0].IfNoneMatch == null && r.Error == null && r.Newer, "with nothing kept the check asks without an ETag");
                Check(!File.Exists(Updates.CachePath), "a picture or a test run (read-only settings) keeps no file");
                Settings.ReadOnly = false;
                bool wrote;
                try { r = Updates.Check(false); wrote = File.Exists(Updates.CachePath); UpdateCache back = UpdateCache.Load(Updates.CachePath); wrote = wrote && back != null && back.ETag == "\"e1\"" && back.Body == ApiJson; }
                finally { Settings.ReadOnly = true; }
                Check(wrote, "a 200 keeps its ETag and body");
                Settings.ReadOnly = true;
                // A 304 without anything kept cannot be used.
                File.Delete(Updates.CachePath);
                Updates.Send = delegate { return Reply(304, "Not Modified", null); };
                r = Updates.Check(true);
                Check(r.Error == "GitHub answered with 304 Not Modified.", "a 304 with no kept answer is an error, not a guess");
                Updates.CachePath = null;

                // Rate limit: the API says wait, the page of github.com answers without the API.
                DateTime reset = Noon.AddMinutes(42);
                Func<UpdateRequest, UpdateReply> limited = delegate (UpdateRequest q)
                {
                    asked.Add(q);
                    if (q.Url == Updates.ApiUrl)
                    {
                        UpdateReply a = Reply(403, "rate limit exceeded", "{\"message\":\"API rate limit exceeded\"}");
                        a.RateRemaining = "0";
                        a.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
                        return a;
                    }
                    throw new WebException("no", WebExceptionStatus.ConnectFailure);
                };
                asked.Clear();
                Updates.Send = limited;
                r = Updates.Check(false);
                Check(r.Wait && r.Error == UpdateReasons.WaitText(reset) && r.Detail == "ProtocolError 403 rate limit" && r.RetryUtc == reset && r.TriedUtc == Noon, "rate limited and no way around: the wait text with its time and detail");
                Check(Updates.WaitUntil == reset && Updates.LastFailedTry == Noon, "the wait and the try are remembered");
                asked.Clear();
                r = Updates.Check(false);
                Check(asked.Count == 0 && r.Wait && r.Error == UpdateReasons.WaitText(reset), "while the wait lasts an automatic check asks nobody");
                r = Updates.Check(true);
                Check(asked.Count > 0 && asked[0].Url == Updates.ApiUrl && r.Wait, "Check now tries again and shows the wait if it is still limited");
                Updates.UtcNow = delegate { return reset.AddMinutes(1); };
                asked.Clear();
                Updates.Send = delegate (UpdateRequest q) { asked.Add(q); return Reply(200, "OK", ApiJson); };
                r = Updates.Check(false);
                Check(asked.Count == 1 && r.Error == null && !r.Wait && Updates.WaitUntil == null, "after the reset an automatic check asks again and the wait is over");
                Updates.UtcNow = delegate { return Noon; };

                // Without the API: the release page redirects to the tag.
                asked.Clear();
                Updates.WaitUntil = null;
                Updates.Send = delegate (UpdateRequest q)
                {
                    asked.Add(q);
                    if (q.Url == Updates.ApiUrl)
                    {
                        UpdateReply a = Reply(403, "Forbidden", "{\"message\":\"API rate limit exceeded\"}");
                        a.RateRemaining = "0";
                        a.RateReset = Epoch(reset).ToString(CultureInfo.InvariantCulture);
                        return a;
                    }
                    if (q.Url == Updates.LatestPageUrl)
                    {
                        UpdateReply a = Reply(302, "Found", null);
                        a.Location = "https://github.com/Baldissera88/LogVice/releases/tag/v99.0.0";
                        return a;
                    }
                    if (q.Url == UpdateReasons.AssetUrl("v99.0.0", "SHA256SUMS.txt")) return Reply(302, "Found", null);
                    if (q.Url == UpdateReasons.ChangelogUrl("v99.0.0")) return Reply(200, "OK", "# Changelog\n\n## LogVice 99.0.0\n\nA big one.\n\n- Thing\n\n## LogVice 3.0.0\n\n- Old\n");
                    return Reply(404, "Not Found", "");
                };
                r = Updates.Check(true);
                Check(r.Error == null && !r.Wait && r.Latest == "99.0.0" && r.Newer, "the fallback finds the tag from the redirect");
                Check(r.MsiUrl == "https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/LogVice.msi" && r.ExeUrl == "https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/LogVice.exe" && r.SumsUrl == "https://github.com/Baldissera88/LogVice/releases/download/v99.0.0/SHA256SUMS.txt", "the fallback builds the file addresses");
                Check(r.CanInstallWith(true) && r.CanInstallWith(false), "the fallback result can be installed (with the checksum check as before)");
                Check(r.Notes != null && r.Notes.Contains("A big one.") && !r.Notes.Contains("Old"), "the notes are the section of the changelog at the tag");
                bool latestNoFollow = false, sumsHead = false;
                foreach (UpdateRequest q in asked)
                {
                    if (q.Url == Updates.LatestPageUrl && q.NoRedirect) latestNoFollow = true;
                    if (q.Url.EndsWith("SHA256SUMS.txt") && q.Head && q.NoRedirect) sumsHead = true;
                }
                Check(latestNoFollow && sumsHead, "the release page is asked without following the redirect, and the checksums with HEAD");
                Check(Updates.WaitUntil == reset, "the wait stays while only the API is limited");

                // The release exists but its files are not there yet.
                Updates.Send = delegate (UpdateRequest q)
                {
                    if (q.Url == Updates.ApiUrl) return Reply(403, "Forbidden", "rate limit");
                    if (q.Url == Updates.LatestPageUrl) { UpdateReply a = Reply(302, "Found", null); a.Location = "/Baldissera88/LogVice/releases/tag/v99.0.0"; return a; }
                    return Reply(404, "Not Found", "");
                };
                r = Updates.Check(true);
                Check(r.Error != null && r.Error.Contains("is being published") && !r.Newer && r.SumsUrl == null, "no checksums yet: still publishing, nothing to install");

                // A fallback that fails too leaves the reason of the API.
                Updates.Send = delegate (UpdateRequest q)
                {
                    if (q.Url == Updates.ApiUrl) return Reply(403, "Forbidden", "{\"message\":\"Blocked by the web filter\"}");
                    return Reply(403, "Forbidden", "");
                };
                r = Updates.Check(true);
                Check(r.Error == "GitHub answered with 403 Forbidden." && r.Detail == "ProtocolError 403" && !r.Wait, "a blocked API and a blocked page: the answer of the API");
                // A redirect to another host is not trusted.
                Updates.Send = delegate (UpdateRequest q)
                {
                    if (q.Url == Updates.ApiUrl) return Reply(403, "Forbidden", "rate limit");
                    UpdateReply a = Reply(302, "Found", null);
                    a.Location = "https://evil.example/Baldissera88/LogVice/releases/tag/v99.0.0";
                    return a;
                };
                r = Updates.Check(true);
                Check(r.Error != null && r.Latest == null && r.Wait, "a redirect to another host gives nothing");

                // Other failures.
                Updates.WaitUntil = null;
                Updates.Send = delegate { throw new WebException("x", WebExceptionStatus.TrustFailure); };
                r = Updates.Check(true);
                Check(r.Error == UpdateReasons.NotTrusted && r.Detail == "TrustFailure" && !r.Wait && r.TriedUtc == Noon, "a certificate that is not trusted");
                Updates.Send = delegate { throw new WebException("x", WebExceptionStatus.NameResolutionFailure); };
                Check(Updates.Check(true).Error == UpdateReasons.NotFound, "a name that is not found");
                Updates.Send = delegate { throw new WebException("x", WebExceptionStatus.Timeout); };
                Check(Updates.Check(true).Error == UpdateReasons.TimedOut, "a timeout");
                Updates.Send = delegate { return Reply(407, "Proxy Authentication Required", ""); };
                Check(Updates.Check(true).Error == UpdateReasons.ProxySignIn, "a proxy that wants a sign-in");
                Updates.Send = delegate { return Reply(404, "Not Found", ""); };
                Check(Updates.Check(true).Error == UpdateReasons.NoRelease, "no release yet");

                // The last good check stays: only a good check is Last checked, a failed one is Last tried.
                Updates.Send = delegate { return Reply(200, "OK", ApiJson); };
                r = Updates.Check(true);
                Check(r.Error == null && Updates.LastFailedTry == null, "a good check clears the failed try");
                Updates.Send = delegate { throw new WebException("x", WebExceptionStatus.ConnectFailure); };
                r = Updates.Check(true);
                Check(r.Error != null && Updates.LastFailedTry == Noon && r.TriedUtc == Noon, "a failed check is a try");
                Check(UpdatesUi.TriedText(r).StartsWith(" Last tried ") && UpdatesUi.TriedText(r).Contains(LocalClock(Noon)), "the window says when it last tried");
                UpdateInfo good;
                Updates.Send = delegate { return Reply(200, "OK", ApiJson); };
                good = Updates.Check(true);
                Check(UpdatesUi.TriedText(good) == "", "no last try is shown after a good check");
                string text = UpdatesUi.FailedText(r, " Last checked.");
                Check(text.StartsWith("GitHub could not be reached. Last checked.") && text.EndsWith("Details: ConnectFailure"), "the details come under the line");
            }
            finally
            {
                Updates.Gate = gate;
                Updates.Send = send;
                Updates.UtcNow = clock;
                Updates.CachePath = cachePath;
                Updates.WaitUntil = null;
                Updates.LastFailedTry = null;
                Settings.ReadOnly = ro;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
