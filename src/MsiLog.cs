namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // What a verbose Windows Installer log says: who it is for, when it started, whether it failed, where, and why.
    public sealed class MsiVerdict
    {
        // True when the log has the header or the product line of a verbose installer log.
        public bool IsMsi;
        // "12/5/2026  9:46:02" as the log wrote it, and the time it means; NoTime when it can't be told.
        public string StartText = "";
        public long Start = Store.NoTime;
        public bool StartAmbiguous;
        // The leaf of the MSI file on the "******* Product:" line.
        public string ProductLeaf = "";
        // The product names after "Product: ... --" in the messages.
        public readonly List<string> Names = new List<string>();
        public string ProductCode = "";
        public int ProductCodeLine;
        public int ProductCodeTag = -1;
        // True when a line says "Return value 3".
        public bool Failed;
        public int FailLine;
        public int FailTag = -1;
        // The "Return value 3" line.
        public string FailText = "";
        // The action that failed, or "".
        public string Action = "";
        // The cause from the table, or null.
        public CauseHit Hit;
        public int HitLine;
        public int HitTag = -1;
        public bool HasFinal;
        public long FinalCode;
        public int FinalLine;
        public int FinalTag = -1;
        public int Lines;
        public bool Truncated, Cancelled;
    }

    // Reads a verbose installer log one line at a time. Only the last lines are kept.
    public sealed class MsiScanner
    {
        public const int Ring = 400;
        readonly string[] text = new string[Ring];
        readonly int[] lineOf = new int[Ring];
        readonly int[] tagOf = new int[Ring];
        readonly string[] actionOf = new string[Ring];
        int count;
        string action;
        public readonly MsiVerdict Verdict = new MsiVerdict();
        bool done;

        public bool Done
        {
            get { return done; }
        }

        // Feeds one line. Returns false when the rest of the log does not matter.
        public bool Feed(string m, int line, int tag)
        {
            if (done) return false;
            MsiVerdict v = Verdict;
            v.Lines++;
            if (m == null) m = "";
            int p;
            if (!v.IsMsi || v.StartText.Length == 0)
            {
                p = m.IndexOf("Verbose logging started:", StringComparison.Ordinal);
                if (p >= 0)
                {
                    v.IsMsi = true;
                    string t = m.Substring(p + 24).Trim();
                    int b = t.IndexOf("Build type", StringComparison.Ordinal);
                    if (b > 0) t = t.Substring(0, b).Trim();
                    t = t.TrimEnd('=', ' ');
                    v.StartText = t;
                }
            }
            if (v.ProductLeaf.Length == 0)
            {
                p = m.IndexOf("******* Product:", StringComparison.Ordinal);
                if (p >= 0)
                {
                    v.IsMsi = true;
                    v.ProductLeaf = MsiMatch.Leaf(m.Substring(p + 16).Trim());
                }
            }
            if (v.ProductCode.Length == 0 && m.IndexOf("ProductCode = {", StringComparison.Ordinal) >= 0)
            {
                p = m.IndexOf("ProductCode = ", StringComparison.Ordinal);
                int e = m.IndexOf('}', p);
                if (e > p) { v.ProductCode = m.Substring(p + 14, e - p - 13).ToUpperInvariant(); v.ProductCodeLine = line; v.ProductCodeTag = tag; }
            }
            // "PROPERTY CHANGE: Adding ProductCode property. Its value is '{5C1E...}'." comes early in every verbose log.
            if (v.ProductCode.Length == 0 && m.IndexOf("Adding ProductCode property. Its value is '{", StringComparison.Ordinal) >= 0)
            {
                p = m.IndexOf("'{", StringComparison.Ordinal) + 1;
                int e = m.IndexOf('}', p);
                if (e > p && e - p <= 40) { v.ProductCode = m.Substring(p, e - p + 1).ToUpperInvariant(); v.ProductCodeLine = line; v.ProductCodeTag = tag; }
            }
            p = m.IndexOf("Product: ", StringComparison.Ordinal);
            if (p > 0 && v.Names.Count < 6)
            {
                int q = m.IndexOf(" -- ", p, StringComparison.Ordinal);
                if (q > p)
                {
                    string n = m.Substring(p + 9, q - p - 9).Trim();
                    if (n.Length > 0 && n.Length < 100 && !v.Names.Contains(n)) v.Names.Add(n);
                }
            }
            string a = ActionStart(m);
            if (a != null) action = a;

            if (!v.Failed && m.IndexOf("Return value 3", StringComparison.Ordinal) >= 0)
            {
                v.Failed = true;
                v.FailLine = line;
                v.FailTag = tag;
                v.FailText = m.Length > 300 ? m.Substring(0, 300) : m;
                Evaluate(m);
            }
            else if (v.Failed && m.IndexOf("MainEngineThread is returning ", StringComparison.Ordinal) >= 0)
            {
                p = m.IndexOf("MainEngineThread is returning ", StringComparison.Ordinal);
                long code;
                if (StoryScan.Number(m, p + 30, out code)) { v.HasFinal = true; v.FinalCode = code; v.FinalLine = line; v.FinalTag = tag; }
                done = true;
                return false;
            }
            if (!v.Failed)
            {
                int k = count % Ring;
                text[k] = m;
                lineOf[k] = line;
                tagOf[k] = tag;
                actionOf[k] = action;
                count++;
                if (m.IndexOf("MainEngineThread is returning ", StringComparison.Ordinal) >= 0)
                {
                    p = m.IndexOf("MainEngineThread is returning ", StringComparison.Ordinal);
                    long code;
                    if (StoryScan.Number(m, p + 30, out code)) { v.HasFinal = true; v.FinalCode = code; v.FinalLine = line; v.FinalTag = tag; }
                    done = true;
                    return false;
                }
            }
            return true;
        }

        void Evaluate(string failLine)
        {
            int n = Math.Min(count, Ring);
            List<string> lines = new List<string>(n);
            int first = count - n;
            for (int i = 0; i < n; i++) lines.Add(text[(first + i) % Ring]);
            CauseHit hit = CauseRules.Match(lines);
            string act = null;
            if (hit != null) act = actionOf[(first + hit.Index) % Ring];
            // No known error: the action that ran last. For a deferred action the Return value 3 line names the script
            // (InstallFinalize, InstallExecute); the "Executing op: ActionStart(Name=...)" before it names the action itself.
            if (act == null && n > 0) act = actionOf[(first + n - 1) % Ring];
            if (act == null) act = EndedAction(failLine);
            bool launch = hit == null && (EndedAction(failLine) ?? act) == "LaunchConditions";
            if (launch) hit = CauseRules.LaunchCondition(lines);
            if (hit != null)
            {
                if (!launch) CauseRules.Describe(hit, lines, act);
                Verdict.Hit = hit;
                Verdict.HitLine = lineOf[(first + hit.Index) % Ring];
                Verdict.HitTag = tagOf[(first + hit.Index) % Ring];
            }
            Verdict.Action = act ?? "";
        }

        // "CheckRuntime" in "Action start 9:46:07: CheckRuntime." and in "Executing op: ActionStart(Name=CheckRuntime,".
        static string ActionStart(string m)
        {
            int p = m.IndexOf("Action start ", StringComparison.Ordinal);
            if (p >= 0)
            {
                int c = m.IndexOf(": ", p + 13, StringComparison.Ordinal);
                if (c > 0)
                {
                    string n = m.Substring(c + 2).Trim().TrimEnd('.');
                    if (n.Length > 0 && n.Length < 80) return n;
                }
                return null;
            }
            p = m.IndexOf("ActionStart(Name=", StringComparison.Ordinal);
            if (p >= 0)
            {
                int e = m.IndexOf(',', p + 17);
                if (e > p + 17) return m.Substring(p + 17, e - p - 17).Trim();
            }
            return null;
        }

        // "CheckRuntime" in "Action ended 9:46:08: CheckRuntime. Return value 3."
        static string EndedAction(string m)
        {
            int p = m.IndexOf("Action ended ", StringComparison.Ordinal);
            if (p < 0) return null;
            int c = m.IndexOf(": ", p + 13, StringComparison.Ordinal);
            int r = m.IndexOf("Return value 3", StringComparison.Ordinal);
            if (c < 0 || r <= c + 2) return null;
            string n = m.Substring(c + 2, r - c - 2).Trim().TrimEnd('.', ' ');
            return n.Length > 0 && n.Length < 80 ? n : null;
        }
    }

    public static class MsiLog
    {
        // Reads a log from a stream that can seek: the encoding is found as the loader finds it (BOM, UTF-16 without one, UTF-8, ANSI).
        // At most maxBytes are read. Null when the stream cannot be read.
        public static MsiVerdict Scan(Stream s, long maxBytes, Func<bool> cancelled)
        {
            if (s == null || !s.CanRead || !s.CanSeek) return null;
            byte[] head = new byte[8192];
            int hn = 0;
            s.Position = 0;
            while (hn < head.Length)
            {
                int r = s.Read(head, hn, head.Length - hn);
                if (r <= 0) break;
                hn += r;
            }
            int bom;
            string name;
            Encoding enc = Loader.Detect(head, hn, out bom, out name);
            s.Position = bom;
            MsiScanner sc = new MsiScanner();
            Limited lim = new Limited(s, maxBytes);
            using (StreamReader rd = new StreamReader(lim, enc, false, 1 << 16))
            {
                int line = 0;
                string text;
                while ((text = rd.ReadLine()) != null)
                {
                    line++;
                    if ((line & 4095) == 0 && cancelled != null && cancelled()) { sc.Verdict.Cancelled = true; break; }
                    if (!sc.Feed(text, line, -1)) break;
                }
            }
            sc.Verdict.Truncated = lim.Hit && !sc.Done;
            return sc.Verdict;
        }

        // The same, for the rows of an open log. The tags of the verdict are the entries of the store.
        public static MsiVerdict ScanRows(Store st, int src, Func<bool> cancelled)
        {
            MsiScanner sc = new MsiScanner();
            int n = st.Count;
            for (int e = 0; e < n; e++)
            {
                if ((e & 4095) == 0 && cancelled != null && cancelled()) { sc.Verdict.Cancelled = true; break; }
                if (st.Src[e] != src) continue;
                if (!sc.Feed(st.Msg[e], st.Line[e], e)) break;
            }
            return sc.Verdict;
        }

        // The time in a "Verbose logging started" line. The date may be month first or day first; when both fit, ambiguous is
        // true and the caller uses the time the file was written. NoTime when the text can't be read.
        public static long ParseStart(string text, out bool ambiguous)
        {
            ambiguous = false;
            if (string.IsNullOrEmpty(text)) return Store.NoTime;
            string s = text.Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            string[] formats =
            {
                "M/d/yyyy H:mm:ss", "M/d/yyyy h:mm:ss tt", "d/M/yyyy H:mm:ss", "d/M/yyyy h:mm:ss tt",
                "d.M.yyyy H:mm:ss", "d-M-yyyy H:mm:ss", "yyyy-MM-dd H:mm:ss", "yyyy/MM/dd H:mm:ss", "yyyy.MM.dd H:mm:ss"
            };
            List<long> found = new List<long>();
            foreach (string f in formats)
            {
                DateTime d;
                if (DateTime.TryParseExact(s, f, CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && !found.Contains(d.Ticks)) found.Add(d.Ticks);
            }
            DateTime c;
            if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out c) && !found.Contains(c.Ticks)) found.Add(c.Ticks);
            if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out c) && !found.Contains(c.Ticks)) found.Add(c.Ticks);
            if (found.Count == 0) return Store.NoTime;
            if (found.Count > 1) { ambiguous = true; return Store.NoTime; }
            return found[0];
        }

        sealed class Limited : Stream
        {
            readonly Stream inner;
            long left;
            public bool Hit;

            public Limited(Stream inner, long max)
            {
                this.inner = inner;
                left = max;
            }

            public override int Read(byte[] buffer, int offset, int count)
            {
                if (left <= 0) { Hit = true; return 0; }
                int n = inner.Read(buffer, offset, (int)Math.Min(count, left));
                left -= n;
                return n;
            }

            public override bool CanRead { get { return true; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
        }
    }
}
