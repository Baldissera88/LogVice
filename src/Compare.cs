namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // Compare two logs: one that works and one that fails. The rows are lined up by their messages, after taking out what
    // always differs between two runs (times, dates, GUIDs, addresses, process and thread numbers, long numbers, temp names).
    public static class LogCompare
    {
        // The most rows of each log that are compared.
        public const int MaxRows = 200000;
        // Gaps up to this many cells are lined up exactly. Larger gaps use the lines that occur once on each side.
        const long ExactCells = 4000000;
        const int MaxDepth = 64;

        public const byte Both = 0, OnlyA = 1, OnlyB = 2;

        static readonly Regex Guid = new Regex(@"\{?\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b\}?", RegexOptions.Compiled);
        // 0x and nine or more digits, or eight digits that do not start like a failure code (8 to F): an address, not an error code.
        static readonly Regex Hex = new Regex(@"\b0x(?:[0-9a-fA-F]{9,}|[0-7][0-9a-fA-F]{7})\b", RegexOptions.Compiled);
        static readonly Regex Date = new Regex(@"\b\d{4}-\d{1,2}-\d{1,2}\b|\b\d{1,2}[/.-]\d{1,2}[/.-]\d{2,4}\b", RegexOptions.Compiled);
        static readonly Regex Time = new Regex(@"\b\d{1,2}:\d{2}(?::\d{2}(?:[.,]\d+)?)?(?:\s?[AaPp][Mm])?(?:Z|[+-]\d{2}:?\d{2})?", RegexOptions.Compiled);
        static readonly Regex TempPath = new Regex(@"(\\temp\\|%temp%\\|/tmp/)[^\\/\s""'<>|]+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex TempName = new Regex(@"(?<![\w])[~\w-]*\.tmp\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex Ids = new Regex(@"\b(process\s?id|process|pid|ppid|thread\s?id|thread|tid|session\s?id)(\s*[:=#]?\s*)(?:0x[0-9a-fA-F]+|\d[0-9a-fA-F]*)\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        // A number of four digits or more, unless it is a result: exit codes and error numbers are what the comparison is for.
        static readonly Regex Long = new Regex(@"(?<!(?:exit\s?code|exitcode|error(?:\s?code)?|code|result|return\s?value|status|hr|hresult|exception|errno)\s*[:=(]?\s*)(?<![\w.])\d{4,}(?![\w])", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        static readonly Regex Space = new Regex(@"\s+", RegexOptions.Compiled);

        // The message as it is compared: the same for two runs that did the same thing.
        public static string Normalize(string msg)
        {
            if (string.IsNullOrEmpty(msg)) return "";
            string s = msg;
            bool digits = false;
            foreach (char c in s) if (c >= '0' && c <= '9') { digits = true; break; }
            if (digits)
            {
                s = Guid.Replace(s, "<id>");
                s = Hex.Replace(s, "<hex>");
                s = Date.Replace(s, "<date>");
                s = Time.Replace(s, "<time>");
                s = Ids.Replace(s, "$1$2<n>");
            }
            if (s.IndexOf(".tmp", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("temp", StringComparison.OrdinalIgnoreCase) >= 0 || s.IndexOf("/tmp/", StringComparison.Ordinal) >= 0)
            {
                s = TempPath.Replace(s, "$1<tmp>");
                s = TempName.Replace(s, "<tmp>");
            }
            if (digits) s = Long.Replace(s, "<n>");
            s = Space.Replace(s, " ").Trim();
            return s.ToLowerInvariant();
        }

        // The lined-up rows: for each step a position in A or -1, and a position in B or -1. Both set: the same row.
        public sealed class Alignment
        {
            public int[] A, B;
            // Some part was too large to line up exactly and was taken as a replacement.
            public bool Approximate;
        }

        // Lines up two lists of row numbers (equal numbers are the same row).
        public static Alignment Align(int[] a, int[] b)
        {
            Differ d = new Differ(a, b);
            d.Range(0, a.Length, 0, b.Length, 0);
            Alignment r = new Alignment();
            r.A = d.OutA.ToArray();
            r.B = d.OutB.ToArray();
            r.Approximate = d.Approximate;
            return r;
        }

        sealed class Differ
        {
            readonly int[] a, b;
            public readonly List<int> OutA = new List<int>(), OutB = new List<int>();
            public bool Approximate;

            public Differ(int[] a, int[] b)
            {
                this.a = a;
                this.b = b;
            }

            void Emit(int i, int j)
            {
                OutA.Add(i);
                OutB.Add(j);
            }

            void Replace(int al, int ah, int bl, int bh)
            {
                for (int i = al; i < ah; i++) Emit(i, -1);
                for (int j = bl; j < bh; j++) Emit(-1, j);
            }

            public void Range(int al, int ah, int bl, int bh, int depth)
            {
                while (al < ah && bl < bh && a[al] == b[bl]) Emit(al++, bl++);
                int sa = ah, sb = bh;
                while (al < sa && bl < sb && a[sa - 1] == b[sb - 1]) { sa--; sb--; }
                int na = sa - al, nb = sb - bl;
                if (na == 0 || nb == 0) Replace(al, sa, bl, sb);
                else if ((long)na * nb <= ExactCells) Exact(al, sa, bl, sb);
                else if (depth >= MaxDepth || !Anchored(al, sa, bl, sb, depth))
                {
                    Approximate = true;
                    Replace(al, sa, bl, sb);
                }
                for (int k = 0; k < ah - sa; k++) Emit(sa + k, sb + k);
            }

            // The longest common run of rows by a table of the sizes of the common parts.
            void Exact(int al, int ah, int bl, int bh)
            {
                int na = ah - al, nb = bh - bl;
                int w = nb + 1;
                ushort[] t = new ushort[(na + 1) * w];
                for (int i = na - 1; i >= 0; i--)
                {
                    int ia = a[al + i];
                    for (int j = nb - 1; j >= 0; j--)
                    {
                        if (ia == b[bl + j]) t[i * w + j] = (ushort)(t[(i + 1) * w + j + 1] + 1);
                        else
                        {
                            ushort down = t[(i + 1) * w + j], right = t[i * w + j + 1];
                            t[i * w + j] = down >= right ? down : right;
                        }
                    }
                }
                int x = 0, y = 0;
                while (x < na && y < nb)
                {
                    if (a[al + x] == b[bl + y]) { Emit(al + x, bl + y); x++; y++; }
                    else if (t[(x + 1) * w + y] >= t[x * w + y + 1]) { Emit(al + x, -1); x++; }
                    else { Emit(-1, bl + y); y++; }
                }
                for (; x < na; x++) Emit(al + x, -1);
                for (; y < nb; y++) Emit(-1, bl + y);
            }

            // Rows that occur once on each side are fixed points. The longest run of them that keeps its order is used, and
            // what lies between is lined up the same way. False when there is no such row.
            bool Anchored(int al, int ah, int bl, int bh, int depth)
            {
                Dictionary<int, int> countA = new Dictionary<int, int>();
                for (int i = al; i < ah; i++)
                {
                    int c;
                    countA.TryGetValue(a[i], out c);
                    countA[a[i]] = c + 1;
                }
                Dictionary<int, int> posB = new Dictionary<int, int>();
                HashSet<int> twiceB = new HashSet<int>();
                for (int j = bl; j < bh; j++)
                {
                    if (posB.ContainsKey(b[j])) twiceB.Add(b[j]);
                    else posB[b[j]] = j;
                }
                List<int> ia = new List<int>(), ib = new List<int>();
                for (int i = al; i < ah; i++)
                {
                    int p;
                    if (countA[a[i]] == 1 && !twiceB.Contains(a[i]) && posB.TryGetValue(a[i], out p)) { ia.Add(i); ib.Add(p); }
                }
                if (ia.Count == 0) return false;
                // The longest increasing run of B positions.
                int n = ia.Count;
                int[] tails = new int[n];
                int[] prev = new int[n];
                int len = 0;
                for (int k = 0; k < n; k++)
                {
                    int lo = 0, hi = len;
                    while (lo < hi)
                    {
                        int mid = (lo + hi) >> 1;
                        if (ib[tails[mid]] < ib[k]) lo = mid + 1; else hi = mid;
                    }
                    prev[k] = lo > 0 ? tails[lo - 1] : -1;
                    tails[lo] = k;
                    if (lo == len) len++;
                }
                int[] chain = new int[len];
                int cur = tails[len - 1];
                for (int k = len - 1; k >= 0; k--) { chain[k] = cur; cur = prev[cur]; }
                int pa = al, pb = bl;
                foreach (int k in chain)
                {
                    Range(pa, ia[k], pb, ib[k], depth + 1);
                    Emit(ia[k], ib[k]);
                    pa = ia[k] + 1;
                    pb = ib[k] + 1;
                }
                Range(pa, ah, pb, bh, depth + 1);
                return true;
            }
        }

        // The rows of a store in the order of its list, at most MaxRows of them.
        static int[] Rows(Store s)
        {
            int n = Math.Min(s.Count, MaxRows);
            int[] r = new int[n];
            Array.Copy(s.Order, r, n);
            return r;
        }

        // Two logs read into stores, lined up into one store whose rows follow the comparison.
        public static CompareResult Build(Store a, Store b, string nameA, string nameB, string pathA, string pathB)
        {
            int[] ra = Rows(a), rb = Rows(b);
            Dictionary<string, int> ids = new Dictionary<string, int>(StringComparer.Ordinal);
            int[] ka = Keys(a, ra, ids), kb = Keys(b, rb, ids);
            Alignment al = Align(ka, kb);

            CompareResult r = new CompareResult();
            r.NameA = nameA;
            r.NameB = nameB;
            Store o = new Store();
            LogSource sa = new LogSource(pathA, 0), sb = new LogSource(pathB, 1);
            sa.Name = nameA;
            sb.Name = nameB;
            sa.Format = FormatOf(a);
            sb.Format = FormatOf(b);
            o.Sources.Add(sa);
            o.Sources.Add(sb);
            int n = al.A.Length;
            byte[] side = new byte[n];
            r.BothInfo = new Dictionary<int, CompareBoth>();
            int k = 0;
            for (int s = 0; s < n; s++)
            {
                int i = al.A[s], j = al.B[s];
                if (i >= 0 && j >= 0)
                {
                    Copy(o, sa, a, ra[i], k, 0);
                    CompareBoth cb = new CompareBoth();
                    cb.Line = b.Line[rb[j]];
                    cb.Msg = b.Msg[rb[j]];
                    r.BothInfo[k] = cb;
                    side[k] = Both;
                    r.Same++;
                }
                else if (i >= 0)
                {
                    Copy(o, sa, a, ra[i], k, 0);
                    side[k] = OnlyA;
                    r.InA++;
                }
                else
                {
                    Copy(o, sb, b, rb[j], k, 1);
                    side[k] = OnlyB;
                    r.InB++;
                }
                k++;
            }
            o.Trim(0);
            o.BuildOrder();
            r.Store = o;
            r.Side = side;
            r.Approximate = al.Approximate;
            StringBuilder note = new StringBuilder();
            if (a.Count > MaxRows || b.Count > MaxRows)
                note.Append("Only the first ").Append(MaxRows.ToString("N0", CultureInfo.CurrentCulture)).Append(" rows of each log are compared. ");
            if (al.Approximate) note.Append("Some long stretches had nothing in common to line up on, so they are shown as replaced. ");
            r.Note = note.ToString().Trim();
            return r;
        }

        static string FormatOf(Store s)
        {
            foreach (LogSource x in s.Sources) if (x.Format != null) return x.Format;
            return "plain";
        }

        // The key of a row: its severity and its normalised message, as a number shared by both logs.
        static int[] Keys(Store s, int[] rows, Dictionary<string, int> ids)
        {
            int[] k = new int[rows.Length];
            for (int x = 0; x < rows.Length; x++)
            {
                int e = rows[x];
                string key = (s.Sev[e] >= 3 ? "E" : s.Sev[e] == 2 ? "W" : "I") + LogCompare.Normalize(s.Msg[e]);
                int id;
                if (!ids.TryGetValue(key, out id)) { id = ids.Count; ids[key] = id; }
                k[x] = id;
            }
            return k;
        }

        static void Copy(Store o, LogSource src, Store from, int e, int seq, int index)
        {
            int c = from.Comp[e];
            int f = from.CFile[e];
            src.CurLine = from.Line[e];
            o.Add(src, from.Msg[e], from.Time[e], from.Bias[e], from.Sev[e], c >= 0 ? o.CompId(from.CompNames[c]) : -1, from.Thread[e], f >= 0 ? o.CFileId(from.CFNames[f]) : -1);
            o.Key[o.Count - 1] = seq;
        }
    }

    // What a row that is in both logs has on the B side.
    public sealed class CompareBoth
    {
        public int Line;
        public string Msg;
    }

    // Two logs compared: one store with a row for each step, and which side each row is from.
    public sealed class CompareResult
    {
        public Store Store;
        // By row of the store: LogCompare.Both, OnlyA or OnlyB.
        public byte[] Side;
        public Dictionary<int, CompareBoth> BothInfo = new Dictionary<int, CompareBoth>();
        public string NameA = "A", NameB = "B", Note = "";
        public int Same, InA, InB;
        public bool Approximate;

        public int Differences
        {
            get { return InA + InB; }
        }

        public static string SideName(byte side)
        {
            return side == LogCompare.OnlyA ? "Only in A" : side == LogCompare.OnlyB ? "Only in B" : "Both";
        }

        // The short label for the list and for a ticket.
        public static string SideTag(byte side)
        {
            return side == LogCompare.OnlyA ? "A" : side == LogCompare.OnlyB ? "B" : "A+B";
        }

        // What the detail pane shows for a row: the line of each side that has it.
        public string Detail(int e)
        {
            byte s = Side[e];
            if (s != LogCompare.Both) return Store.Msg[e];
            CompareBoth b;
            string other = BothInfo.TryGetValue(e, out b) ? b.Msg : "";
            string a = Store.Msg[e];
            string la = Store.Line[e] > 0 ? ", line " + Store.Line[e].ToString("N0", CultureInfo.CurrentCulture) : "";
            string lb = b != null && b.Line > 0 ? ", line " + b.Line.ToString("N0", CultureInfo.CurrentCulture) : "";
            return "A (" + NameA + la + ")\r\n" + a + "\r\n\r\nB (" + NameB + lb + ")\r\n" + other;
        }

        // The rows that pass a view: 0 all rows, 1 only the differences, 2 only in A, 3 only in B.
        public static bool Passes(byte side, int mode)
        {
            return mode == 0 || (mode == 1 && side != LogCompare.Both) || (mode == 2 && side == LogCompare.OnlyA) || (mode == 3 && side == LogCompare.OnlyB);
        }

        // The text under the compare bar: how the two logs differ.
        public string Summary()
        {
            return Same.ToString("N0", CultureInfo.CurrentCulture) + " rows in both, " + InA.ToString("N0", CultureInfo.CurrentCulture) + " only in A, " + InB.ToString("N0", CultureInfo.CurrentCulture) + " only in B";
        }
    }
}
