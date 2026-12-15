namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // Follow an item for Microsoft 365 Apps: the Office CSP, the names, the Click-to-Run setup logs and their error codes.
    static partial class Program
    {
        const string OfficeConfig = "<Configuration><Add OfficeClientEdition=\"64\" Channel=\"Current\"><Product ID=\"O365ProPlusRetail\"><Language ID=\"da-dk\" /><Language ID=\"en-us\" /></Product></Add></Configuration>";

        static void FollowOfficeTests()
        {
            OfficeNames();
            OfficeStates();
            OfficeCspItem();
            OfficeInstalledTerms();
            OfficeLogNames();
            OfficeLineSelection();
            OfficeLogParsing();
            OfficeScan();
            OfficeErrorCodes();
            OfficeNothingFound();
        }

        static void OfficeNames()
        {
            Check(Follow.OfficeName(OfficeConfig) == "Microsoft 365 Apps for enterprise", "an Office install is named from its product ID");
            Check(Follow.OfficeName("<Product ID=\"O365BusinessRetail\"/><Product ID=\"VisioProRetail\"/><Product ID=\"o365businessretail\"/>") == "Microsoft 365 Apps for business + Visio", "several products are joined and shown once");
            Check(Follow.OfficeName("<Product ID=\"LanguagePack.da-dk\"/>") == "LanguagePack.da-dk" && Follow.OfficeName("") == "Microsoft 365 Apps" && Follow.OfficeName(null) == "Microsoft 365 Apps",
                "an unknown product shows its ID, and no configuration gives the general name");
            Check(Follow.WithoutLanguage("Microsoft 365 Apps for enterprise - da-dk") == "Microsoft 365 Apps for enterprise"
                && Follow.WithoutLanguage("Microsoft 365 Apps for business - EN-US") == "Microsoft 365 Apps for business"
                && Follow.WithoutLanguage("Microsoft Office Professional Plus 2019 - sr-latn") == "Microsoft Office Professional Plus 2019",
                "a language at the end of an installed app's name is left out");
            Check(Follow.WithoutLanguage("Fabrikam Viewer - 2.1") == "Fabrikam Viewer - 2.1" && Follow.WithoutLanguage("Contoso Tool - de") == "Contoso Tool - de" && Follow.WithoutLanguage("Contoso - da-dk Tools") == "Contoso - da-dk Tools",
                "other names are not shortened");
            Check(Follow.IsOfficeName("Microsoft 365 Apps for enterprise - da-dk") && Follow.IsOfficeName("Microsoft Office Professional Plus 2019") && Follow.IsOfficeName("Office 16 Click-to-Run Licensing Component")
                && !Follow.IsOfficeName("Fabrikam Viewer") && !Follow.IsOfficeName("Microsoft Edge"), "Office names are recognised");
        }

        static void OfficeStates()
        {
            Check(Follow.OfficeState(70, 0) == "Installed" && Follow.OfficeState(60, 2250) == "Failed, status 2250" && Follow.OfficeState(60, -1) == "Failed"
                && Follow.OfficeState(-1, -1) == "Installing" && Follow.OfficeState(-1, 997) == "Installing" && Follow.OfficeState(-1, 17003) == "Installing, status 17003",
                "the Office CSP state reads as installed, failed with the status, or installing");
        }

        static void OfficeCspItem()
        {
            FollowItem it = Follow.OfficeItem("{6D3B8E52-0C7A-4F19-B4A8-2E5F91C7D013}", 60, 2250, OfficeConfig);
            Check(it != null && it.Kind == Follow.OfficeApps && it.Name == "Microsoft 365 Apps for enterprise" && it.State == "Failed, status 2250" && it.Id == "6d3b8e52-0c7a-4f19-b4a8-2e5f91c7d013" && it.OfficeLogs,
                "an Office CSP key becomes a Microsoft 365 Apps item");
            Check(it != null && it.Terms.Contains("6d3b8e52-0c7a-4f19-b4a8-2e5f91c7d013") && it.Terms.Contains("O365ProPlusRetail") && it.Terms.Contains("OfficeCSP"), "the item is followed by its ID, its product and OfficeCSP");
            Check(it != null && it.Note.Contains("channel Current") && it.Note.Contains("64-bit") && it.Note.Contains("da-dk, en-us") && it.Line2.IndexOf("Office", StringComparison.OrdinalIgnoreCase) >= 0, "the note has the channel, the architecture and the languages");
            Check(Follow.OfficeItem("", 70, 0, OfficeConfig) == null, "a key without a name is left out");
            FollowItem installed = Follow.InstalledItem("O365ProPlusRetail - da-dk", "Microsoft 365 Apps for enterprise - da-dk", "16.0.17928.20156", "Microsoft Corporation", 0, null, null);
            List<FollowItem> merged = Follow.Merge(new List<FollowItem> { it }, new List<FollowItem> { installed });
            Check(merged.Count == 2 && merged[0] == it, "the Office CSP item and the uninstall entry are both listed");
            FollowItem intune = new FollowItem();
            intune.Kind = Follow.IntuneApp; intune.Name = "Zeta"; intune.Id = "e1bdab12-2e72-4351-bf06-908c6a2b7d11";
            List<FollowItem> order = Follow.Merge(new List<FollowItem> { installed, it, intune }, new List<FollowItem>());
            Check(order[0] == intune && order[1] == it && order[2] == installed, "Microsoft 365 Apps come after the Intune apps and before the installed apps");
        }

        static void OfficeInstalledTerms()
        {
            FollowItem a = Follow.InstalledItem("O365ProPlusRetail - da-dk", "Microsoft 365 Apps for enterprise - da-dk", "16.0.17928.20156", "Microsoft Corporation", 0, null, null);
            Check(a != null && a.OfficeLogs && a.Terms.Contains("Microsoft 365 Apps for enterprise") && a.Terms.Contains("OfficeCSP") && a.Terms.Contains("O365ProPlusRetail"), "an installed Microsoft 365 Apps entry gets the name without the language and the Office terms");
            FollowResult r = Follow.Start(a, false);
            Check(r.Terms.Contains("Microsoft 365 Apps for enterprise - da-dk") && r.Terms.Contains("Microsoft 365 Apps for enterprise") && r.Terms.Contains("OfficeCSP"), "following it searches the full name, the short name and the Office terms");
            FollowItem biz = Follow.InstalledItem("x", "Microsoft 365 Apps for business - en-us", "16", null, 0, null, null);
            FollowItem lic = Follow.InstalledItem("y", "Office 16 Click-to-Run Licensing Component", "16", null, 0, null, null);
            Check(biz.Terms.Contains("O365BusinessRetail") && !biz.Terms.Contains("O365ProPlusRetail") && lic.OfficeLogs && lic.Terms.Contains("OfficeCSP") && lic.Terms.Count == 1, "business and Click-to-Run entries get their own terms");
            FollowItem other = Follow.InstalledItem("z", "Fabrikam Viewer - da-dk", "2", null, 0, null, null);
            Check(!other.OfficeLogs && other.Terms.Contains("Fabrikam Viewer") && !other.Terms.Contains("OfficeCSP"), "other apps lose the language but get no Office terms");
            Check(Follow.AnyOffice(new FollowItem[] { other, a }) && !Follow.AnyOffice(new FollowItem[] { other }), "Office items are told from the others");
        }

        static void OfficeLogNames()
        {
            Check(Follow.IsOfficeLogName("CONTOSO-LT0417-20261103-0912.log", "CONTOSO-LT0417") && Follow.IsOfficeLogName("contoso-lt0417-20261103-0912a.LOG", "CONTOSO-LT0417"), "a setup log name has the computer name, the date and the time");
            Check(!Follow.IsOfficeLogName("FABRIKAM-PC02-20261103-0912.log", "CONTOSO-LT0417") && !Follow.IsOfficeLogName("CONTOSO-LT0417-20261103.log", "CONTOSO-LT0417") && !Follow.IsOfficeLogName("CONTOSO-LT0417-20261103-0912.txt", "CONTOSO-LT0417")
                && !Follow.IsOfficeLogName("XCONTOSO-LT0417-20261103-0912.log", "CONTOSO-LT0417") && !Follow.IsOfficeLogName("CONTOSO-LT0417-20261103-0912ab.log", "CONTOSO-LT0417"), "other logs are not setup logs");
            Check(Follow.IsOfficeLogName("FABRIKAM-PC02-20261103-0912.log", null) && Follow.IsOfficeLogName("FABRIKAM-PC02-20261103-0912b.log", "") && !Follow.IsOfficeLogName("setup.log", null) && !Follow.IsOfficeLogName("MpCmdRun.log", null),
                "when the computer name is not known any name of that shape is taken");
        }

        static string OfficeSample()
        {
            return File.ReadAllText(Path.Combine(data, "c2r", "CONTOSO-LT0417-20261103-0912.log"));
        }

        static void OfficeLineSelection()
        {
            List<string> lines = Follow.OfficeLogLines(OfficeSample(), 100);
            string all = string.Join("\n", lines.ToArray());
            Check(lines.Count == 7, "the setup log gives its failures, warnings and the start and end of the install (" + lines.Count + " lines)");
            Check(all.Contains("Error Code: 30088-1015") && all.Contains("HRESULT 0x80072EE2") && all.Contains("exit code 2250") && all.Contains("scenario started") && all.Contains("slow, retrying") && all.Contains("Rolling back"), "the error lines and the key progress lines are in");
            Check(!all.Contains("Checking free disk space") && !all.Contains("Reading the configuration") && !all.Contains("Cleaning up"), "the verbose lines are left out");
            Check(Follow.OfficeLogLines(OfficeSample(), 4).Count == 4 && Follow.OfficeLogLines(OfficeSample(), 4)[0].Contains("setup started") && Follow.OfficeLogLines(OfficeSample(), 4)[3].Contains("exit code 2250"), "a long log keeps its first and its last lines");
            Check(Follow.OfficeLogLines("", 10).Count == 0 && Follow.OfficeLogLines("no tabs here, installation failed", 10).Count == 0 && !Follow.IsOfficeLogLine("not a line"), "text that is not a setup log gives nothing");
            string ex = Follow.OfficeExcerptLine(lines[0], "CONTOSO-LT0417-20261103-0912.log");
            Check(ex.Split('\t').Length == 9 && ex.Contains("[Office setup: CONTOSO-LT0417-20261103-0912.log]") && Regex.IsMatch(ex.Split('\t')[7], Follow.OfficeTag), "an excerpt line keeps its columns and names its log");
        }

        static void OfficeLogParsing()
        {
            Store st = Load(Path.Combine(data, "c2r", "CONTOSO-LT0417-20261103-0912.log"));
            Check(st.Sources[0].Format == "c2r" && Parser.FormatName("c2r") == "Office Click-to-Run setup", "a Click-to-Run setup log is read as its own format");
            Check(st.Count == 11, "every line of the setup log is a row, the header is not (" + st.Count + ")");
            if (st.Count < 11) return;
            int bad = -1, warn = -1, first = -1;
            for (int i = 0; i < st.Count; i++)
            {
                if (st.Msg[i].StartsWith("Installation failed", StringComparison.Ordinal)) bad = i;
                if (st.Msg[i].Contains("slow, retrying")) warn = i;
                if (st.Msg[i].StartsWith("Click-to-Run setup started", StringComparison.Ordinal)) first = i;
            }
            Check(bad >= 0 && st.Sev[bad] == 3 && warn >= 0 && st.Sev[warn] == 2 && first >= 0 && st.Sev[first] == 1, "Unexpected is an error, Monitorable a warning and the rest information");
            Check(first >= 0 && st.Time[first] == new DateTime(2026, 11, 3, 9, 12, 4).Ticks + 1180000 && st.Thread[first] == 0x1a50 && st.CompNames[st.Comp[first]] == "Click-To-Run" && st.Msg[first].IndexOf('\t') < 0,
                "the time, the thread, the area and the message are read from their columns");
            string path = Path.Combine(Path.GetTempPath(), "LogViceTests-c2r-utf16.log");
            try
            {
                File.WriteAllText(path, OfficeSample(), Encoding.Unicode);
                Store u = Load(path);
                Check(u.Count == 11 && u.Sources[0].Format == "c2r" && u.Sev[0] == 1, "a UTF-16 setup log is read the same");
            }
            finally { try { File.Delete(path); } catch (Exception) { } }
            Store day = new Store();
            LogSource src = new LogSource("x", 0);
            src.Format = "c2r";
            day.Sources.Add(src);
            Parser.Parse(day, src, "25/12/2026 08:01:02.500\tP\t0x10\tA\tC\te\tUnexpected\tmessage\tcorr\r\n", true);
            Check(day.Count == 1 && day.Time[0] == new DateTime(2026, 12, 25, 8, 1, 2).Ticks + 5000000, "a day over 12 is read as the day");
        }

        static void OfficeScan()
        {
            string name = Environment.MachineName + "-20261103-0912.log";
            string path = Path.Combine(Path.GetTempPath(), name);
            string excerpt = Path.Combine(Path.GetTempPath(), "LogVice-office-" + name);
            try
            {
                File.WriteAllText(path, OfficeSample(), new UTF8Encoding(false));
                FollowResult r = new FollowResult();
                r.Pattern = "Contoso";
                Follow.ScanOffice(null, r, null, null);
                Check(r.OfficeLogs >= 1 && r.Files.Contains(excerpt) && r.Hits[excerpt] == 7, "the setup log of this computer is read for an Office item");
                Check(r.Total >= 7 && r.Pattern.StartsWith("Contoso|", StringComparison.Ordinal) && r.Pattern.EndsWith(Follow.OfficeTag, StringComparison.Ordinal), "the follow filter also finds the setup log lines");
                if (!File.Exists(excerpt)) { Fail("the excerpt was not written"); return; }
                Store st = Load(excerpt);
                Regex rx = new Regex(r.Pattern);
                int shown = 0;
                for (int i = 0; i < st.Count; i++) if (rx.IsMatch(st.Msg[i])) shown++;
                Check(st.Sources[0].Format == "c2r" && st.Count == 7 && shown == 7 && st.Msg[0].EndsWith("[Office setup: " + name + "]", StringComparison.Ordinal), "all excerpt lines pass the follow filter and say which log they are from");
                File.SetLastWriteTime(path, DateTime.Now.AddDays(-90));
                FollowResult old = new FollowResult();
                Follow.ScanOffice(null, old, null, null);
                Check(!old.Files.Contains(excerpt) && old.Pattern == null, "a setup log older than 60 days is not read");
            }
            finally
            {
                try { File.Delete(path); } catch (Exception) { }
                try { File.Delete(excerpt); } catch (Exception) { }
            }
            FollowResult none = new FollowResult();
            Check(none.OfficeLogs == -1, "a search that did not look at the setup logs says so");
        }

        static void OfficeErrorCodes()
        {
            Codes.Info d = Codes.Describe(2250);
            Check(d.Text != null && d.Text.Contains("Click-to-Run download") && d.Text.Contains("proxy"), "status 2250 of the Office CSP is explained");
            Check(Codes.Describe(17002).Text.Contains("language ID") && Codes.Describe(17003).Text.Contains("already running") && Codes.Describe(17100).Text.Contains("command line"), "the Click-to-Run codes are explained");
            Check(Codes.Find("Click-to-Run setup ended with exit code 2250").Contains(2250), "an exit code of 2250 in a line is linked");
            Check(ErrorAdvice.Meaning(2250) != null && ErrorAdvice.Next(2250).Contains("Temp") && ErrorAdvice.Next(17004) != null, "the ticket text has a next step for the Office codes");
        }

        static void OfficeNothingFound()
        {
            FollowResult r = new FollowResult();
            r.OfficeLogs = 0;
            string m = FollowForm.NothingFound("Microsoft 365 Apps for enterprise - da-dk", true, r, true);
            Check(m.Contains("ConfigMgr and Intune Management Extension logs") && m.Contains("Windows events") && m.Contains(@"Click-to-Run setup logs in %windir%\Temp") && m.Contains("none from the last 60 days"), "an empty answer for an Office item names the setup logs");
            string o = FollowForm.NothingFound("Fabrikam Viewer", false, new FollowResult(), false);
            Check(o.Contains("ConfigMgr and Intune Management Extension logs") && !o.Contains("Windows events") && !o.Contains("Click-to-Run"), "an empty answer for another item names only what was searched");
        }
    }
}
