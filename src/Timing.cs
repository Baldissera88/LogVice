namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Globalization;
    using System.IO;
    using System.Text;
    using System.Threading;

    // --timing: writes how long each step of the start took to %TEMP%\LogVice-start.txt, to find out why a start is slow.
    public static class StartTiming
    {
        public static bool On;
        static readonly Stopwatch watch = new Stopwatch();
        static readonly List<string> lines = new List<string>();
        static DateTime mainAt;

        public static void Begin()
        {
            On = true;
            mainAt = DateTime.Now;
            watch.Start();
            string before = "unknown";
            try
            {
                using (Process p = Process.GetCurrentProcess())
                    before = ((long)(mainAt - p.StartTime).TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + " ms";
            }
            catch (Exception) { }
            lines.Add("LogVice " + Program.Version + " started " + mainAt.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture));
            lines.Add("Before LogVice's own code ran (Windows, .NET, antivirus): " + before);
            lines.Add("");
            Mark("Main");
            ui = Thread.CurrentThread;
            Thread w = new Thread(Watch);
            w.IsBackground = true;
            w.Start();
        }

        static Thread ui;
        static long lastMark;
        static volatile bool done;
        static readonly object gate = new object();

        // The start is over: no more samples of the window's thread.
        public static void Done() { done = true; }

        // While one step takes more than a second, writes the calls the window's thread is in: at most 12 times, 1.5 seconds apart.
        static void Watch()
        {
            int samples = 0;
            string before = null;
            while (!done && samples < 12)
            {
                Thread.Sleep(250);
                if (done || watch.ElapsedMilliseconds - Interlocked.Read(ref lastMark) < 1000) continue;
                string at = Stack();
                samples++;
                lock (gate) lines.Add(watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " ms  waiting in:" + (at == before ? " the same calls" : Environment.NewLine + at));
                before = at;
                Write();
                Thread.Sleep(1250);
            }
        }

        // The calls of the window's thread. It is paused while they are read; a second thread lets it go on after 2 seconds
        // whatever happens, so that the measurement can never stop LogVice for good.
#pragma warning disable 612, 618
        static string Stack()
        {
            StackTrace trace = null;
            string error = null;
            using (ManualResetEvent ready = new ManualResetEvent(false))
            using (ManualResetEvent read = new ManualResetEvent(false))
            {
                Thread release = new Thread(delegate ()
                {
                    ready.Set();
                    read.WaitOne(2000);
                    try { ui.Resume(); } catch (Exception) { }
                });
                release.IsBackground = true;
                release.Start();
                ready.WaitOne();
                try { ui.Suspend(); trace = new StackTrace(ui, false); }
                catch (Exception ex) { error = ex.GetType().Name; }
                read.Set();
                release.Join();
            }
            if (trace == null) return "            (could not be read: " + error + ")";
            StringBuilder b = new StringBuilder();
            int n = 0;
            foreach (StackFrame f in trace.GetFrames() ?? new StackFrame[0])
            {
                System.Reflection.MethodBase m = f.GetMethod();
                if (m == null) continue;
                if (n++ > 0) b.Append(Environment.NewLine);
                b.Append("            ").Append(m.DeclaringType == null ? "" : m.DeclaringType.FullName + ".").Append(m.Name);
                if (n >= 40) break;
            }
            return b.ToString();
        }
#pragma warning restore 612, 618

        public static void Mark(string step)
        {
            if (!On) return;
            lock (gate) lines.Add(watch.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture).PadLeft(7) + " ms  " + step);
            Interlocked.Exchange(ref lastMark, watch.ElapsedMilliseconds);
            Write();
        }

        static void Write()
        {
            lock (gate)
            try { File.WriteAllText(Path.Combine(Path.GetTempPath(), "LogVice-start.txt"), string.Join(Environment.NewLine, lines.ToArray()) + Environment.NewLine, Encoding.UTF8); }
            catch (Exception) { }
        }
    }
}
