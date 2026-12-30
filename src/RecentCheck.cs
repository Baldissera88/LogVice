namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Threading;

    // Whether the files of the recent list still exist, checked in the background. A log on another computer that is off
    // or out of reach can take half a minute to answer, so the window never waits for it.
    public static class RecentCheck
    {
        static readonly Dictionary<string, bool> known = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> queued = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly object gate = new object();

        // Called on a background thread when results came in.
        public static event Action Changed;

        // True only when the path was checked and is not there. Paths not checked yet count as there.
        public static bool Missing(string path)
        {
            if (string.IsNullOrEmpty(path) || EventLogs.IsChannel(path)) return false;
            lock (gate)
            {
                bool there;
                return known.TryGetValue(path, out there) && !there;
            }
        }

        // The computer of a UNC path, or "" for a path on this PC.
        public static string Host(string path)
        {
            if (path == null || !path.StartsWith(@"\\", StringComparison.Ordinal)) return "";
            int end = path.IndexOf('\\', 2);
            return end < 0 ? path.Substring(2) : path.Substring(2, end - 2);
        }

        // Starts checking the paths not checked yet: one background thread per computer, so one computer that does not
        // answer does not hold up the others.
        public static void Check(IEnumerable<string> paths)
        {
            Dictionary<string, List<string>> byHost = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            lock (gate)
            {
                foreach (string p in paths)
                {
                    if (string.IsNullOrEmpty(p) || EventLogs.IsChannel(p) || known.ContainsKey(p) || !queued.Add(p)) continue;
                    string h = Host(p);
                    List<string> list;
                    if (!byHost.TryGetValue(h, out list)) { list = new List<string>(); byHost[h] = list; }
                    list.Add(p);
                }
            }
            foreach (List<string> group in byHost.Values)
            {
                List<string> work = group;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    bool hostDown = false;
                    foreach (string p in work)
                    {
                        bool there = false;
                        if (!hostDown)
                        {
                            try { there = File.Exists(p); } catch (Exception) { there = false; }
                            // When the first file on another computer is not there, the computer is often not reachable:
                            // the other files on it are not asked for, so the check does not wait again for each one.
                            if (!there && Host(p).Length > 0) hostDown = !ShareReachable(p);
                        }
                        lock (gate) { known[p] = there; queued.Remove(p); }
                    }
                    Action c = Changed;
                    if (c != null) { try { c(); } catch (Exception) { } }
                });
            }
        }

        static bool ShareReachable(string path)
        {
            try
            {
                string root = Path.GetPathRoot(path);
                return !string.IsNullOrEmpty(root) && Directory.Exists(root);
            }
            catch (Exception) { return false; }
        }

        // Forgets the results, for example after the recent list was cleared.
        public static void Reset()
        {
            lock (gate) known.Clear();
        }
    }

    // The files to open: which are there and how large they are together.
    public sealed class Found
    {
        public readonly List<string> Paths = new List<string>();
        public long Bytes;
    }

    public static class PathCheck
    {
        // True for a path on another computer, where asking for a file can take half a minute. Replaced in the tests.
        public static Func<string, bool> Slow = OnNetwork;

        public static bool OnNetwork(string path)
        {
            if (string.IsNullOrEmpty(path) || EventLogs.IsChannel(path)) return false;
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return true;
            try
            {
                string root = Path.GetPathRoot(path);
                return root != null && root.Length > 1 && root[1] == ':' && new DriveInfo(root).DriveType == DriveType.Network;
            }
            catch (Exception) { return false; }
        }

        public static bool AnySlow(IEnumerable<string> paths)
        {
            foreach (string p in paths) if (Slow(p)) return true;
            return false;
        }

        public static Found Run(IEnumerable<string> paths)
        {
            Found f = new Found();
            foreach (string p in paths)
            {
                if (string.IsNullOrEmpty(p)) continue;
                if (EventLogs.IsChannel(p)) { f.Paths.Add(p); continue; }
                try
                {
                    if (!File.Exists(p)) continue;
                    string full = Path.GetFullPath(p);
                    f.Paths.Add(full);
                    f.Bytes += new FileInfo(full).Length;
                }
                catch (Exception) { }
            }
            return f;
        }
    }

    public enum TailState { Same, Grown, Reload, Gone }

    // What happened to a followed log since it was last read.
    public static class TailCheck
    {
        const int HeadBytes = 256;

        sealed class Seen
        {
            public byte[] Head;
            public bool Gone;
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<LogSource, Seen> seen = new System.Runtime.CompilerServices.ConditionalWeakTable<LogSource, Seen>();

        // Grown: read on from where the file was left. Reload: it is another file, or it was empty and now has text.
        // Gone: nothing is at the path. The handle is then let go, so the writer can make the file again.
        public static TailState Look(LogSource src)
        {
            Seen s = seen.GetOrCreateValue(src);
            FileInfo fi = new FileInfo(src.Path);
            if (s.Gone) return fi.Exists ? TailState.Reload : TailState.Gone;
            if (src.Fs == null) return TailState.Same;
            long len = src.Fs.Length;
            if (len < src.Pos) return TailState.Reload;
            if (!fi.Exists)
            {
                // What was written before it went is read first.
                if (len > src.Pos) return TailState.Grown;
                s.Gone = true;
                src.Dispose();
                return TailState.Gone;
            }
            if (fi.Length < src.Pos) return TailState.Reload;
            // Nothing was read at first (empty, or only a byte order mark): the format and encoding are not known yet.
            if (src.Entries == 0 && len > src.Pos && (src.Pos <= 3 || src.NotBefore == long.MinValue && src.Format == "plain")) return TailState.Reload;
            int n = (int)Math.Min(HeadBytes, src.Pos);
            if (n > 0)
            {
                byte[] mine = Head(src.Fs, n);
                if (s.Head != null && !Same(s.Head, mine)) return TailState.Reload;
                s.Head = mine;
                if (fi.Length != len)
                {
                    using (FileStream now = new FileStream(src.Path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        if (!Same(mine, Head(now, n))) return TailState.Reload;
                }
            }
            return len > src.Pos ? TailState.Grown : TailState.Same;
        }

        static byte[] Head(FileStream fs, int n)
        {
            byte[] b = new byte[n];
            fs.Position = 0;
            int got = 0;
            while (got < n)
            {
                int r = fs.Read(b, got, n - got);
                if (r <= 0) break;
                got += r;
            }
            return b;
        }

        // The bytes both have in common are compared: the first may be shorter, from when less had been read.
        static bool Same(byte[] a, byte[] b)
        {
            for (int i = 0; i < a.Length && i < b.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
    }
}
