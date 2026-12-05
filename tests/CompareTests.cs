namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Text;

    // Compare two logs.
    static partial class Program
    {
        // A CMTrace log from lines of "type|message".
        static string CompareFile(string dir, string name, params string[] lines)
        {
            Directory.CreateDirectory(dir);
            string p = Path.Combine(dir, name);
            StringBuilder sb = new StringBuilder();
            int n = 0;
            foreach (string l in lines)
            {
                string[] parts = l.Split(new char[] { '|' }, 2);
                sb.Append("<![LOG[" + parts[1] + "]LOG]!><time=\"10:00:" + (n % 60).ToString("00") + ".000+000\" date=\"12-5-2026\" component=\"AppEnforce\" context=\"\" type=\"" + parts[0] + "\" thread=\"101\" file=\"\">\r\n");
                n++;
            }
            File.WriteAllText(p, sb.ToString(), new UTF8Encoding(false));
            return p;
        }

        static CompareResult CompareOf(string[] a, string[] b)
        {
            string dir = Tmp();
            try
            {
                Store sa = Load(CompareFile(Path.Combine(dir, "a"), "AppEnforce.log", a));
                Store sb = Load(CompareFile(Path.Combine(dir, "b"), "AppEnforce.log", b));
                return LogCompare.Build(sa, sb, "A.log", "B.log", "a", "b");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void CompareNormalizing()
        {
            string n = LogCompare.Normalize("Started at 10:41:27.123 on 12-05-2026 and 2026-12-05T10:41:27Z");
            Check(!n.Contains("10:41") && !n.Contains("2026") && n.Contains("<time>") && n.Contains("<date>"), "times and dates are taken out");
            Check(LogCompare.Normalize("App {8B1F6A2C-4D3E-4F50-9A6B-7C8D9E0F1A2B} done") == LogCompare.Normalize("App 3f6b2a47-9c1d-4e58-b0a2-61d7c4e90f33 done"), "GUIDs with or without braces are the same");
            Check(LogCompare.Normalize("Buffer at 0x00007FF6A1B2C3D4 and 0x1A2B3C4D") == LogCompare.Normalize("Buffer at 0x000001F2A3B4C5D6 and 0x7F00AABB"), "addresses are taken out");
            Check(LogCompare.Normalize("Failed with 0x87D00324") != LogCompare.Normalize("Failed with 0x87D1041C"), "error codes starting with 8 to F stay");
            Check(LogCompare.Normalize("Process 4312 terminated with exitcode: 0") == LogCompare.Normalize("Process 7788 terminated with exitcode: 0"), "process numbers are taken out");
            Check(LogCompare.Normalize("Process 4312 terminated with exitcode: 0") != LogCompare.Normalize("Process 4312 terminated with exitcode: 1603"), "an exit code of four digits stays");
            Check(LogCompare.Normalize("Unmatched exit code (1603) found") != LogCompare.Normalize("Unmatched exit code (1605) found") && LogCompare.Normalize("Error 1603 in step") != LogCompare.Normalize("Error 1605 in step") && LogCompare.Normalize("Return value 3010.") != LogCompare.Normalize("Return value 3011."), "numbers after error, code and return value stay");
            Check(LogCompare.Normalize("Downloaded 123456 bytes in 1500 ms") == LogCompare.Normalize("Downloaded 98765 bytes in 2300 ms"), "other numbers of four digits or more are taken out");
            Check(LogCompare.Normalize("Step 12 of 30") != LogCompare.Normalize("Step 13 of 30"), "short numbers stay");
            Check(LogCompare.Normalize("Wrote C:\\Windows\\Temp\\tmp7F3A.tmp and ~DF1234.tmp") == LogCompare.Normalize("Wrote C:\\Windows\\Temp\\tmpB2C9.tmp and ~DF99AB.tmp"), "temp file names are taken out");
            Check(LogCompare.Normalize("  Many   spaces\tand CASE ") == "many spaces and case", "spaces and case do not matter");
            Check(LogCompare.Normalize("Thread pool ready") == "thread pool ready", "a word after thread is not a number");
            Check(LogCompare.Normalize(null) == "" && LogCompare.Normalize("") == "", "no message is empty");
        }

        static void CompareIdentical()
        {
            string[] l = { "1|Start", "1|Download 10 MB", "3|Exit code 1603", "1|Done" };
            CompareResult r = CompareOf(l, l);
            Check(r.Same == 4 && r.InA == 0 && r.InB == 0 && r.Differences == 0, "identical logs have no differences");
            Check(r.Store.Count == 4 && r.Side.Length == 4, "identical logs make one row each");
            string[] withTimes = { "1|Start at 10:00:01", "1|Pid 4312 ready" };
            string[] other = { "1|Start at 11:30:59", "1|Pid 7788 ready" };
            Check(CompareOf(withTimes, other).Differences == 0, "logs that differ only in times and numbers are the same");
        }

        static void CompareExtraError()
        {
            string[] a = { "1|Start", "1|Run installer", "1|Exit code 0", "1|Done" };
            string[] b = { "1|Start", "1|Run installer", "3|Exit code 1603", "3|Install failed", "1|Done" };
            CompareResult r = CompareOf(a, b);
            Check(r.Same == 3 && r.InA == 1 && r.InB == 2, "the rows only in one log are counted");
            int k = 0;
            Check(r.Side[0] == LogCompare.Both && r.Side[1] == LogCompare.Both, "the start is in both");
            Check(r.Side[2] == LogCompare.OnlyA && r.Store.Msg[2] == "Exit code 0", "the row only in A comes first");
            Check(r.Side[3] == LogCompare.OnlyB && r.Store.Msg[3] == "Exit code 1603" && r.Side[4] == LogCompare.OnlyB && r.Store.Sources[r.Store.Src[3]].Name == "B.log", "the rows only in B follow, from the B log");
            Check(r.Side[5] == LogCompare.Both && r.Store.Count == 6, "the end is in both");
            Check(r.Store.Order[0] == 0 && r.Store.Order[5] == 5 && r.Store.SevCount[3] == 2, "the list follows the comparison and counts the errors");
            // The same text with another severity is not the same row.
            CompareResult s = CompareOf(new string[] { "1|Retry now" }, new string[] { "3|Retry now" });
            Check(s.InA == 1 && s.InB == 1 && s.Same == 0, "the same message as an error is a difference");
            Check(r.Detail(0).StartsWith("A (A.log, line 1)\r\nStart\r\n\r\nB (B.log, line 1)\r\nStart") && r.Detail(2) == "Exit code 0", "a row in both shows both lines, a single row its own");
            for (int i = 0; i < r.Store.Count; i++) if (r.Side[i] != LogCompare.Both) k++;
            Check(k == 3, "three rows differ");
        }

        static void CompareReordered()
        {
            string[] a = { "1|Intro", "1|Block one", "1|Block one detail", "1|Block two", "1|Block two detail", "1|Outro" };
            string[] b = { "1|Intro", "1|Block two", "1|Block two detail", "1|Block one", "1|Block one detail", "1|Outro" };
            CompareResult r = CompareOf(a, b);
            Check(r.Same + r.InA == 6 && r.Same + r.InB == 6, "every row is in the result once for each log");
            Check(r.Same >= 4 && r.Differences <= 4 && r.Side[0] == LogCompare.Both && r.Side[r.Store.Count - 1] == LogCompare.Both, "a moved block shows as removed in one place and added in the other");
            int none = LogCompare.Both;
            Check(none == 0, "rows in both are 0");
        }

        static void CompareAlignment()
        {
            // Rows that occur once on each side line up large logs without a table.
            int n = 3000;
            int[] a = new int[n], b = new int[n];
            for (int i = 0; i < n; i++) { a[i] = i; b[i] = i; }
            b[1500] = 99999;
            b[10] = 88888;
            Stopwatch sw = Stopwatch.StartNew();
            LogCompare.Alignment al = LogCompare.Align(a, b);
            int same = 0;
            for (int s = 0; s < al.A.Length; s++) if (al.A[s] >= 0 && al.B[s] >= 0) same++;
            Check(same == n - 2 && !al.Approximate, "a large log is lined up on rows that occur once (" + sw.ElapsedMilliseconds + " ms)");
            int m = 2200;
            int[] x = new int[m], y = new int[m];
            for (int i = 0; i < m; i++) { x[i] = i % 2; y[i] = (i + 1) % 2; }
            LogCompare.Alignment ap = LogCompare.Align(x, y);
            int refs = 0;
            for (int s = 0; s < ap.A.Length; s++) { if (ap.A[s] >= 0) refs++; }
            Check(ap.Approximate && refs == m, "a large stretch with nothing to line up on is taken as replaced, and says so");
            LogCompare.Alignment none = LogCompare.Align(new int[0], new int[] { 1, 2 });
            Check(none.A.Length == 2 && none.A[0] == -1 && none.B[1] == 1, "an empty log has every row of the other");
        }

        static void CompareCap()
        {
            Check(LogCompare.MaxRows == 200000, "the cap is 200,000 rows a side");
            Store a = new Store(), b = new Store();
            LogSource sa = new LogSource("a", 0), sb = new LogSource("b", 0);
            a.Sources.Add(sa);
            b.Sources.Add(sb);
            int n = LogCompare.MaxRows + 25;
            for (int i = 0; i < n; i++) { sa.CurLine = i + 1; a.Add(sa, "Row " + (i % 50), Store.NoTime, Store.NoBias, 1, -1, -1, -1); }
            for (int i = 0; i < n; i++) { sb.CurLine = i + 1; b.Add(sb, "Row " + (i % 50), Store.NoTime, Store.NoBias, 1, -1, -1, -1); }
            a.BuildOrder();
            b.BuildOrder();
            CompareResult r = LogCompare.Build(a, b, "A", "B", "a", "b");
            Check(r.Store.Count == LogCompare.MaxRows && r.Note.Contains("rows of each log are compared"), "only the first 200,000 rows of each log are compared, with a note");
        }

        static void CompareWithDemoLogs()
        {
            string dir = Tmp();
            try
            {
                string works, fails;
                Demo.WriteCompare(dir, new DateTime(2026, 12, 5), out works, out fails);
                Store sa = CompareForm.Read(new string[] { works }, new LoadToken(), null);
                Store sb = CompareForm.Read(new string[] { fails }, new LoadToken(), null);
                string na, nb;
                CompareForm.Names(new string[] { works }, new string[] { fails }, out na, out nb);
                Check(na == "AppEnforce.log (CONTOSO-LT0388)" && nb == "AppEnforce.log (CONTOSO-LT0417)", "two logs with one name are told apart by their folders");
                CompareResult r = LogCompare.Build(sa, sb, na, nb, works, fails);
                Check(r.Same >= 10 && r.InB >= 4 && r.InA >= 2, "the made-up pair shares most rows and differs where the install fails (" + r.Summary() + ")");
                bool errorOnlyInB = false, exit0OnlyInA = false;
                for (int i = 0; i < r.Store.Count; i++)
                {
                    if (r.Side[i] == LogCompare.OnlyB && r.Store.Msg[i].Contains("exitcode: 1603") && r.Store.Sev[i] == 3) errorOnlyInB = true;
                    if (r.Side[i] == LogCompare.OnlyA && r.Store.Msg[i].Contains("exitcode: 0")) exit0OnlyInA = true;
                }
                Check(errorOnlyInB && exit0OnlyInA, "the failed exit code is only in B and the good one only in A");
                int shownAll = 0, shownDiff = 0, shownA = 0, shownB = 0;
                for (int i = 0; i < r.Store.Count; i++)
                {
                    if (CompareResult.Passes(r.Side[i], 0)) shownAll++;
                    if (CompareResult.Passes(r.Side[i], 1)) shownDiff++;
                    if (CompareResult.Passes(r.Side[i], 2)) shownA++;
                    if (CompareResult.Passes(r.Side[i], 3)) shownB++;
                }
                Check(shownAll == r.Store.Count && shownDiff == r.Differences && shownA == r.InA && shownB == r.InB, "the four views pick all rows, the differences, only A and only B");

                // Copy for ticket says which side each row is from.
                TicketInput ti = new TicketInput();
                ti.Store = r.Store;
                ti.Rows = new int[] { 0, 1 };
                for (int i = 0; i < r.Store.Count; i++) if (r.Side[i] == LogCompare.OnlyB) { ti.Rows = new int[] { 0, i }; break; }
                ti.Compare = r;
                ti.Now = new DateTime(2026, 12, 5, 10, 0, 0);
                ti.Version = "2.1.0";
                ti.State = Session.ForPaths(new string[] { works, fails });
                ti.State.Sources.Clear();
                string text = Ticket.Build(ti);
                Check(text.Contains("Compare: A is " + na + ", B is " + nb) && text.Contains("A+B  ") && text.Contains("B    "), "the ticket names both logs and the side of each row");
                Check(!text.Contains("merged by time"), "the ticket does not call a comparison a merge");
            }
            finally { Directory.Delete(dir, true); }
        }

        static void TimeLimitLabels()
        {
            long a = new DateTime(2026, 12, 5, 8, 12, 0).Ticks, b = new DateTime(2026, 12, 5, 23, 59, 59).Ticks, c = new DateTime(2026, 12, 6, 0, 0, 1).Ticks;
            Check(!Fmt.SpansDays(new long[] { a, b, Store.NoTime }, 3), "rows on one day do not span days");
            Check(Fmt.SpansDays(new long[] { a, c }, 2) && !Fmt.SpansDays(new long[] { a, c }, 1) && !Fmt.SpansDays(new long[0], 0), "rows on two days span days, and the count limits what is read");
            Check(Fmt.LimitLabel(a, false) == "08:12:00" && Fmt.LimitLabel(a, true) == "2026-12-05 08:12:00", "a limit shows its date only when the rows span days");
        }

        static void CompareNames()
        {
            string x, y;
            CompareForm.Names(new string[] { "/a/One.log" }, new string[] { "/b/Two.log" }, out x, out y);
            Check(x == "One.log" && y == "Two.log", "different names are kept");
            CompareForm.Names(new string[] { "/a/One.log", "/a/Two.log" }, new string[] { "/b/One.log" }, out x, out y);
            Check(x == "One.log and 1 more" && y == "One.log", "a set is named by its first log and how many more");
            CompareForm.Names(new string[] { "/a/One.log" }, new string[] { "/a/One.log" }, out x, out y);
            Check(x == "One.log (A)" && y == "One.log (B)", "the same log twice is told apart by A and B");
        }
    }
}
