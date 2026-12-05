namespace LogVice
{
    using System;
    using System.Globalization;

    // The error timeline: the time span of the rows shown, split into buckets with the errors and warnings of each.
    public sealed class TimelineData
    {
        public bool HasTimes;
        public int Buckets;
        public long Start, End;
        public int[] Errors = new int[0], Warnings = new int[0], Rows = new int[0];
        // The first row of each bucket (a position in the list) with an error, a warning, and of any kind. -1 when none.
        public int[] FirstError = new int[0], FirstWarning = new int[0], FirstRow = new int[0];
        // The most errors and warnings together in one bucket.
        public int Peak;
        public int TimedRows;

        // The first pass: the earliest and the latest time of the rows, and how many rows have a time.
        public static int Span(Store st, int[] view, int count, out long min, out long max)
        {
            min = long.MaxValue;
            max = long.MinValue;
            if (st == null || view == null || count <= 0) return 0;
            long[] time = st.Time;
            int timed = 0;
            for (int p = 0; p < count; p++)
            {
                long t = time[view[p]];
                if (t == Store.NoTime) continue;
                timed++;
                if (t < min) min = t;
                if (t > max) max = t;
            }
            return timed;
        }

        public static TimelineData Compute(Store st, int[] view, int count, int buckets)
        {
            long min, max;
            int timed = Span(st, view, count, out min, out max);
            return Compute(st, view, count, buckets, min, max, timed);
        }

        // The second pass fills the buckets. A million rows take two quick passes.
        public static TimelineData Compute(Store st, int[] view, int count, int buckets, long min, long max, int timed)
        {
            TimelineData d = new TimelineData();
            if (st == null || view == null || count <= 0 || buckets < 1 || timed == 0) return d;
            long[] time = st.Time;
            d.HasTimes = true;
            d.TimedRows = timed;
            d.Buckets = buckets;
            d.Start = min;
            // One tick of room, so a single moment still has a span.
            d.End = max > min ? max : min + TimeSpan.TicksPerSecond;
            d.Errors = new int[buckets];
            d.Warnings = new int[buckets];
            d.Rows = new int[buckets];
            d.FirstError = new int[buckets];
            d.FirstWarning = new int[buckets];
            d.FirstRow = new int[buckets];
            for (int b = 0; b < buckets; b++) d.FirstError[b] = d.FirstWarning[b] = d.FirstRow[b] = -1;
            long span = d.End - d.Start;
            byte[] sev = st.Sev;
            for (int p = 0; p < count; p++)
            {
                int i = view[p];
                long t = time[i];
                if (t == Store.NoTime) continue;
                int b = d.BucketOf(t, span);
                d.Rows[b]++;
                if (d.FirstRow[b] < 0) d.FirstRow[b] = p;
                byte s = sev[i];
                if (s >= 3)
                {
                    d.Errors[b]++;
                    if (d.FirstError[b] < 0) d.FirstError[b] = p;
                }
                else if (s == 2)
                {
                    d.Warnings[b]++;
                    if (d.FirstWarning[b] < 0) d.FirstWarning[b] = p;
                }
            }
            for (int b = 0; b < buckets; b++) d.Peak = Math.Max(d.Peak, d.Errors[b] + d.Warnings[b]);
            return d;
        }

        int BucketOf(long t, long span)
        {
            int b = (int)((t - Start) * (long)Buckets / span);
            return b < 0 ? 0 : b >= Buckets ? Buckets - 1 : b;
        }

        public int BucketAt(long t)
        {
            if (!HasTimes) return -1;
            return BucketOf(t, End - Start);
        }

        public long BucketStart(int b)
        {
            return Start + (End - Start) * b / Buckets;
        }

        // The last moment that belongs to the bucket.
        public long BucketEnd(int b)
        {
            return b >= Buckets - 1 ? End : BucketStart(b + 1) - 1;
        }

        // The row to jump to when a bucket is clicked: the first error, else the first warning, else the first row. -1 when empty.
        public int JumpPos(int b)
        {
            if (b < 0 || b >= Buckets) return -1;
            if (FirstError[b] >= 0) return FirstError[b];
            if (FirstWarning[b] >= 0) return FirstWarning[b];
            return FirstRow[b];
        }

        // True when the span covers more than a day, so labels need the date.
        public bool Long
        {
            get { return HasTimes && new DateTime(End).Date != new DateTime(Start).Date; }
        }

        public string Label(long t)
        {
            DateTime d = new DateTime(t);
            return d.ToString(Long ? "yyyy-MM-dd HH:mm:ss" : "HH:mm:ss", CultureInfo.InvariantCulture);
        }

        static string Count(int n, string one, string many)
        {
            return n.ToString("N0", CultureInfo.InvariantCulture) + " " + (n == 1 ? one : many);
        }

        // The text of the tooltip of a bucket.
        public string Describe(int b)
        {
            if (b < 0 || b >= Buckets) return "";
            string text = Label(BucketStart(b)) + " to " + Label(BucketEnd(b));
            text += "\r\n" + Count(Errors[b], "error", "errors") + ", " + Count(Warnings[b], "warning", "warnings") + ", " + Count(Rows[b], "row", "rows");
            return text;
        }

        // The tooltip of a dragged range.
        public string DescribeRange(int lo, int hi)
        {
            return Label(BucketStart(lo)) + " to " + Label(BucketEnd(hi));
        }
    }
}
