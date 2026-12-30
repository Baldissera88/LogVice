namespace LogVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text;
    using System.Text.RegularExpressions;

    // Robustness and speed changes of 3.6: encodings, followed files, opening in the background and reading CBS lines.
    static partial class Program
    {
        static void Robust36All()
        {
            string dir = Path.Combine(Path.GetTempPath(), "logvice-robust-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(dir);
            try
            {
                Robust36CbsSameAsExpression();
                Robust36Ansi(dir);
                Robust36Tail(dir);
                Robust36Open(dir);
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        // As Load, but the file stays open, as it does in the window.
        static Store Robust36Load(string path)
        {
            Store st = new Store();
            LogSource s = new LogSource(path, 0);
            st.Sources.Add(s);
            Loader.ReadAll(st, s, new LoadToken(), delegate (long pos) { });
            st.BuildOrder();
            return st;
        }

        // The quick reader of a CBS line must give what the expression gives, or leave the line to it.
        static void Robust36CbsSameAsExpression()
        {
            Regex old = new Regex(@"^(\d{4})-(\d{2})-(\d{2}) (\d{2}):(\d{2}):(\d{2}), (\w+)\s+(\S+)(?:\s+(.*))?$");
            List<string> lines = new List<string>();
            string[] levels = { "Info", "Error", "Warning", "Perf", "Info_2", "\u00C6rror", "", "I-1" };
            string[] gaps = { " ", "                  ", "\t", " \t ", "\u00A0", "\r", "" };
            string[] comps = { "CBS", "CSI", "DPX:", "x", "" };
            string[] rests = { "", "Exec: done", "  two  spaces ", "Failed [HRESULT = 0x800f081f]", "a\rb", "tail\r", "\t" };
            foreach (string level in levels)
                foreach (string gap in gaps)
                    foreach (string comp in comps)
                        foreach (string rest in rests)
                        {
                            lines.Add("2026-12-01 10:11:12, " + level + gap + comp + gap + rest);
                            lines.Add("2026-12-01 10:11:12, " + level + " " + comp + gap);
                        }
            Random random = new Random(36);
            const string Letters = "0123456789-: ,.abIE_\t\r\u00A0\u0663";
            for (int i = 0; i < 40000; i++)
            {
                char[] c = "2026-12-01 10:11:12, Info                  CBS    Session: 1".ToCharArray();
                for (int k = random.Next(1, 4); k > 0; k--) c[random.Next(c.Length)] = Letters[random.Next(Letters.Length)];
                lines.Add(new string(c, 0, random.Next(10) == 0 ? random.Next(c.Length) : c.Length));
            }
            int quick = 0, wrong = 0;
            foreach (string line in lines)
            {
                string level, comp, msg;
                if (!Parser.CbsPlain(line, out level, out comp, out msg)) continue;
                quick++;
                Match m = old.Match(line);
                if (!m.Success || m.Groups[7].Value != level || m.Groups[8].Value != comp || m.Groups[9].Value != msg
                    || m.Groups[1].Value + "-" + m.Groups[2].Value + "-" + m.Groups[3].Value + " " + m.Groups[4].Value + ":" + m.Groups[5].Value + ":" + m.Groups[6].Value != line.Substring(0, 19)) wrong++;
            }
            Check(quick > 500 && wrong == 0, "the quick CBS reader agrees with the expression (" + quick + " lines, " + wrong + " differ)");
        }

        static string Robust36Cm(string message)
        {
            return "<![LOG[" + message + "]LOG]!><time=\"10:00:00.000-060\" date=\"12-01-2026\" component=\"CAS\" context=\"\" type=\"1\" thread=\"1\" file=\"a\">\r\n";
        }

        static void Robust36Ansi(string dir)
        {
            StringBuilder b = new StringBuilder();
            for (int i = 0; i < 700; i++) b.Append(Robust36Cm("plain line " + i));
            b.Append(Robust36Cm("S\u00F8ren \u00E6ndrede \u00E5ben"));
            string late = Path.Combine(dir, "late.log");
            File.WriteAllText(late, b.ToString(), Encoding.GetEncoding(1252));
            Store st = Robust36Load(late);
            Check(new FileInfo(late).Length > 65536 && st.Msg[st.Count - 1] == "S\u00F8ren \u00E6ndrede \u00E5ben", "ANSI letters after the first 64 KB are read");
            st.Sources[0].Dispose();
            string utf = Path.Combine(dir, "utf.log");
            File.WriteAllText(utf, b.ToString(), new UTF8Encoding(false));
            st = Robust36Load(utf);
            Check(st.Msg[st.Count - 1] == "S\u00F8ren \u00E6ndrede \u00E5ben", "UTF-8 is still read as UTF-8");
            st.Sources[0].Dispose();
            // A UTF-8 letter cut in two by two writes stays one letter.
            string cut = Path.Combine(dir, "cut.log");
            File.WriteAllBytes(cut, Encoding.UTF8.GetBytes(Robust36Cm("first")));
            st = Robust36Load(cut);
            byte[] more = Encoding.UTF8.GetBytes(Robust36Cm("\u00F8"));
            int half = Array.IndexOf(more, (byte)0xC3) + 1;
            foreach (int from in new int[] { 0, half })
            {
                using (FileStream f = new FileStream(cut, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) f.Write(more, from, from == 0 ? half : more.Length - half);
                Loader.ReadMore(st, st.Sources[0]);
            }
            Check(st.Count == 2 && st.Msg[1] == "\u00F8", "a letter written in two halves is read whole");
            st.Sources[0].Dispose();
        }

        static void Robust36Tail(string dir)
        {
            string p = Path.Combine(dir, "A.log");
            File.WriteAllText(p, "");
            Store st = Robust36Load(p);
            Check(TailCheck.Look(st.Sources[0]) == TailState.Same, "an empty log that stays empty is left alone");
            File.AppendAllText(p, Robust36Cm("first"));
            Check(TailCheck.Look(st.Sources[0]) == TailState.Reload, "an empty log that gets text is read again, to learn its format");
            st.Sources[0].Dispose();

            st = Robust36Load(p);
            Check(TailCheck.Look(st.Sources[0]) == TailState.Same, "nothing new");
            File.AppendAllText(p, Robust36Cm("second"));
            Check(TailCheck.Look(st.Sources[0]) == TailState.Grown, "new lines are read on");
            Loader.ReadMore(st, st.Sources[0]);
            Check(TailCheck.Look(st.Sources[0]) == TailState.Same && st.Count == 2, "and only once");
            File.Move(p, p + ".old");
            File.WriteAllText(p, Robust36Cm("another file") + Robust36Cm("that is longer") + Robust36Cm("than the first"));
            Check(TailCheck.Look(st.Sources[0]) == TailState.Reload, "a new, longer file at the same path is noticed");
            st.Sources[0].Dispose();

            st = Robust36Load(p);
            TailCheck.Look(st.Sources[0]);
            using (FileStream f = new FileStream(p, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
            {
                byte[] b = Encoding.UTF8.GetBytes(Robust36Cm("written over") + Robust36Cm("the old text") + Robust36Cm("in the same file") + Robust36Cm("and on"));
                f.SetLength(0);
                f.Write(b, 0, b.Length);
            }
            Check(TailCheck.Look(st.Sources[0]) == TailState.Reload, "a file written over from the start is noticed");
            st.Sources[0].Dispose();

            st = Robust36Load(p);
            File.Delete(p);
            Check(TailCheck.Look(st.Sources[0]) == TailState.Gone && st.Sources[0].Fs == null, "a deleted file is said to be gone, and let go");
            Check(TailCheck.Look(st.Sources[0]) == TailState.Gone, "and stays gone");
            File.WriteAllText(p, Robust36Cm("back"));
            Check(TailCheck.Look(st.Sources[0]) == TailState.Reload, "a file that comes back is read again");
        }

        static void Robust36Open(string dir)
        {
            string p = Path.Combine(dir, "B.log");
            File.WriteAllText(p, "12345");
            Found f = PathCheck.Run(new string[] { p, Path.Combine(dir, "missing.log"), "", "evt:Application" });
            Check(f.Paths.Count == 2 && f.Bytes == 5 && f.Paths[0] == p, "only the files that are there are opened, with their size");
            Check(PathCheck.OnNetwork(@"\\contoso-fs01\logs\a.log"), "a share is on another computer");
            Check(!PathCheck.OnNetwork(p) && !PathCheck.OnNetwork("evt:Application") && !PathCheck.OnNetwork(""), "a local file is not");
        }
    }
}
