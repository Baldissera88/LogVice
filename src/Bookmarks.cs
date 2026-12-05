namespace LogVice
{
    using System;
    using System.Collections.Generic;

    // Bookmarks and notes of the open logs. A row is found by the log it is in (the position in the list of open logs)
    // and its line, so they stay put when the list is filtered or the logs are read again.
    public sealed class Bookmarks
    {
        // The most rows one command bookmarks.
        public const int MaxAtOnce = 5000;
        // Notes are one line to a few lines.
        public const int MaxNote = 2000;

        readonly Dictionary<long, string> map = new Dictionary<long, string>();

        public static long Key(int source, int line)
        {
            return ((long)source << 32) | (uint)line;
        }

        public static int SourceOf(long key)
        {
            return (int)(key >> 32);
        }

        public static int LineOf(long key)
        {
            return (int)(key & 0xFFFFFFFFL);
        }

        public int Count
        {
            get { return map.Count; }
        }

        // A row that has no line number cannot be bookmarked.
        public static bool CanMark(int line)
        {
            return line > 0;
        }

        public bool Has(int source, int line)
        {
            return map.ContainsKey(Key(source, line));
        }

        // The note of a row, or null when it has none. Check Has first to tell a bookmark without a note from no bookmark.
        public string NoteOf(int source, int line)
        {
            string n;
            if (!map.TryGetValue(Key(source, line), out n) || string.IsNullOrEmpty(n)) return null;
            return n;
        }

        // 0 not marked, 1 bookmark, 2 bookmark with a note. One lookup, for drawing a row.
        public int Mark(int source, int line)
        {
            string n;
            if (!map.TryGetValue(Key(source, line), out n)) return 0;
            return string.IsNullOrEmpty(n) ? 1 : 2;
        }

        public void Add(int source, int line)
        {
            long k = Key(source, line);
            if (!map.ContainsKey(k)) map[k] = "";
        }

        public bool Remove(int source, int line)
        {
            return map.Remove(Key(source, line));
        }

        // A note makes the row a bookmark. An empty note keeps the bookmark and drops the note.
        public void SetNote(int source, int line, string note)
        {
            map[Key(source, line)] = Clean(note);
        }

        public static string Clean(string note)
        {
            if (string.IsNullOrEmpty(note)) return "";
            string n = note.Replace("\r\n", "\n").Replace('\r', '\n').Trim();
            if (n.Length > MaxNote) n = n.Substring(0, MaxNote);
            return n;
        }

        public void Clear()
        {
            map.Clear();
        }

        // A copy of the keys, for a filter that runs on another thread.
        public HashSet<long> Keys()
        {
            return new HashSet<long>(map.Keys);
        }

        // The bookmarks as they go into a session, sorted by log and line.
        public List<SessionBookmark> ToList()
        {
            List<SessionBookmark> l = new List<SessionBookmark>();
            foreach (KeyValuePair<long, string> kv in map)
            {
                SessionBookmark b = new SessionBookmark();
                b.Source = SourceOf(kv.Key);
                b.Line = LineOf(kv.Key);
                b.Note = kv.Value;
                l.Add(b);
            }
            l.Sort(delegate (SessionBookmark a, SessionBookmark b)
            {
                int c = a.Source.CompareTo(b.Source);
                return c != 0 ? c : a.Line.CompareTo(b.Line);
            });
            return l;
        }
    }

    // One bookmark of a session: the log (an index into the sources of the session), the line and the note.
    public sealed class SessionBookmark
    {
        public int Source, Line;
        public string Note = "";
    }
}
