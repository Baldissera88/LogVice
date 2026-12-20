namespace LogVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Text;

    // What an export holds: the rows shown now, in the order of the list.
    public sealed class ExportInput
    {
        public Store Store;
        // The rows to write, as entries of the store. At most Exporter.MaxRows.
        public int[] Rows = new int[0];
        // How many rows the list shows. More than Rows.Length when the export was cut.
        public int Total;
        public string Computer = "";
        public DateTime Now;
        public string Version = "";
        public Session State;
        // The notes of rows, by entry of the store. Null when there are none.
        public Dictionary<int, string> Notes;
        // The findings that touch the rows. Null when there are none.
        public List<Finding> Findings;
        // What happened, for a short section at the top. Null for none.
        public Story Story;
        public Problem Problem;
    }

    // Export rows as CSV or as one HTML report.
    public static class Exporter
    {
        public const int MaxRows = 100000;
        public static readonly string[] CsvHeader = { "Line", "Time", "Severity", "Component", "Thread", "Log file", "Message" };

        // One CSV field, quoted the RFC 4180 way: in quotes when it holds a comma, a quote or a line break, with quotes doubled.
        public static string CsvField(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            // A cell that starts with = + - @ tab or CR gets a leading apostrophe, so Excel does not read it as a formula.
            char first = s[0];
            if (first == '=' || first == '+' || first == '-' || first == '@' || first == '\t' || first == '\r') s = "'" + s;
            if (s.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        public static string IsoTime(long t)
        {
            return t == Store.NoTime ? "" : new DateTime(t).ToString("yyyy-MM-dd'T'HH:mm:ss.fff", CultureInfo.InvariantCulture);
        }

        public static string Severity(byte sev)
        {
            return sev >= 3 ? "Error" : sev == 2 ? "Warning" : "Info";
        }

        static string Number(int n)
        {
            return n > 0 ? n.ToString(CultureInfo.InvariantCulture) : "";
        }

        // Writes the header and one record for each row. Records end with CR LF. The caller writes the byte order mark.
        public static void WriteCsv(TextWriter w, ExportInput input)
        {
            Store st = input.Store;
            w.Write(string.Join(",", CsvHeader));
            w.Write("\r\n");
            foreach (int i in input.Rows)
            {
                int c = st.Comp[i];
                string[] f =
                {
                    Number(st.Line[i]),
                    IsoTime(st.Time[i]),
                    Severity(st.Sev[i]),
                    c >= 0 ? st.CompNames[c] : "",
                    st.Thread[i] >= 0 ? st.Thread[i].ToString(CultureInfo.InvariantCulture) : "",
                    st.Sources[st.Src[i]].Name,
                    st.Msg[i]
                };
                for (int k = 0; k < f.Length; k++)
                {
                    if (k > 0) w.Write(',');
                    w.Write(CsvField(f[k]));
                }
                w.Write("\r\n");
            }
        }

        public static string Csv(ExportInput input)
        {
            using (StringWriter w = new StringWriter(CultureInfo.InvariantCulture))
            {
                WriteCsv(w, input);
                return w.ToString();
            }
        }

        public static string Escape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder b = new StringBuilder(s.Length + 16);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '&': b.Append("&amp;"); break;
                    case '<': b.Append("&lt;"); break;
                    case '>': b.Append("&gt;"); break;
                    case '"': b.Append("&quot;"); break;
                    case '\'': b.Append("&#39;"); break;
                    default:
                        if (c < ' ' && c != '\n' && c != '\r' && c != '\t') b.Append(' ');
                        else b.Append(c);
                        break;
                }
            }
            return b.ToString();
        }

        const string Style =
            "body{font-family:\"Segoe UI\",Arial,sans-serif;font-size:14px;color:#1b1b1b;background:#fff;margin:24px;}" +
            "h1{font-size:22px;font-weight:600;margin:0 0 12px 0;}" +
            "h2{font-size:16px;font-weight:600;margin:28px 0 8px 0;}" +
            "dl{margin:0 0 20px 0;display:grid;grid-template-columns:max-content 1fr;gap:4px 16px;}" +
            "dt{color:#5d5d5d;}dd{margin:0;}" +
            "table{border-collapse:collapse;width:100%;font-size:12.5px;}" +
            "th{text-align:left;background:#f3f3f3;border-bottom:2px solid #c8c8c8;padding:5px 8px;}" +
            "td{border-bottom:1px solid #e3e3e3;padding:4px 8px;vertical-align:top;}" +
            "td.m{font-family:Consolas,\"Courier New\",monospace;white-space:pre-wrap;word-break:break-word;}" +
            "td.n,td.t{white-space:nowrap;}" +
            "td:first-child{border-left:4px solid #b4b4b4;}" +
            "tr.e td:first-child{border-left-color:#c42b1c;}tr.e{background:#fdf1f0;}" +
            "tr.w td:first-child{border-left-color:#d08a00;}tr.w{background:#fff8e8;}" +
            "tr.k td{background:#eef4ff;border-bottom:1px solid #c9d9f2;font-size:12.5px;}tr.k td:first-child{border-left:4px solid #2b6cb0;}" +
            "ul{margin:0;padding-left:20px;}li{margin:3px 0;}" +
            ".note{color:#5d5d5d;margin:10px 0;}" +
            "@media print{body{margin:10mm;}table{font-size:9pt;}thead{display:table-header-group;}tr{page-break-inside:avoid;}}";

        // The report as one HTML file: inline style, no scripts.
        public static void WriteHtml(TextWriter w, ExportInput input)
        {
            Store st = input.Store;
            string[] paths = input.State != null ? input.State.Paths() : new string[0];
            List<string> names = new List<string>();
            for (int i = 0; i < paths.Length && i < 12; i++) names.Add(Ticket.LogName(paths[i]));
            string logs = string.Join(", ", names.ToArray());
            if (paths.Length > 12) logs += " and " + (paths.Length - 12) + " more";
            if (paths.Length > 1) logs += " (merged by time)";
            string filter = input.State != null ? Ticket.Describe(input.State.Filter) : null;
            bool multi = st.Sources.Count > 1;
            bool cut = input.Total > input.Rows.Length;

            w.Write("<!DOCTYPE html>\r\n<html lang=\"en\">\r\n<head>\r\n<meta charset=\"utf-8\">\r\n");
            w.Write("<title>LogVice report" + (logs.Length > 0 ? ": " + Escape(logs) : "") + "</title>\r\n<style>" + Style + "</style>\r\n</head>\r\n<body>\r\n");
            w.Write("<h1>LogVice report</h1>\r\n<dl>\r\n");
            if (logs.Length > 0) w.Write("<dt>Logs</dt><dd>" + Escape(logs) + "</dd>\r\n");
            w.Write("<dt>Filters</dt><dd>" + (filter != null ? Escape(filter) : "none") + "</dd>\r\n");
            if (!string.IsNullOrEmpty(input.Computer)) w.Write("<dt>Computer</dt><dd>" + Escape(input.Computer) + "</dd>\r\n");
            w.Write("<dt>Rows</dt><dd>" + (cut ? input.Rows.Length.ToString("N0", CultureInfo.InvariantCulture) + " of " + input.Total.ToString("N0", CultureInfo.InvariantCulture) : input.Rows.Length.ToString("N0", CultureInfo.InvariantCulture)) + "</dd>\r\n");
            w.Write("<dt>Exported</dt><dd>" + input.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + "</dd>\r\n");
            w.Write("<dt>LogVice</dt><dd>" + Escape(input.Version) + "</dd>\r\n</dl>\r\n");
            if (cut) w.Write("<p class=\"note\">The list shows " + input.Total.ToString("N0", CultureInfo.InvariantCulture) + " rows. Only the first " + MaxRows.ToString("N0", CultureInfo.InvariantCulture) + " are in this report. Filter the list to fewer rows to export the rest.</p>\r\n");
            if (input.Problem != null) w.Write(ProblemText.Html(input.Problem, input.Story));
            if (input.Story != null) w.Write(input.Story.ToHtml());
            w.Write("<table>\r\n<thead><tr><th>Line</th><th>Time</th><th>Severity</th><th>Component</th><th>Thread</th>" + (multi ? "<th>Log file</th>" : "") + "<th>Message</th></tr></thead>\r\n<tbody>\r\n");
            List<uint> codes = new List<uint>();
            foreach (int i in input.Rows)
            {
                int c = st.Comp[i];
                byte sev = st.Sev[i];
                w.Write("<tr class=\"" + (sev >= 3 ? "e" : sev == 2 ? "w" : "i") + "\">");
                w.Write("<td class=\"n\">" + Number(st.Line[i]) + "</td>");
                w.Write("<td class=\"t\">" + IsoTime(st.Time[i]).Replace('T', ' ') + "</td>");
                w.Write("<td>" + Severity(sev) + "</td>");
                w.Write("<td>" + Escape(c >= 0 ? st.CompNames[c] : "") + "</td>");
                w.Write("<td class=\"n\">" + (st.Thread[i] >= 0 ? st.Thread[i].ToString(CultureInfo.InvariantCulture) : "") + "</td>");
                if (multi) w.Write("<td>" + Escape(st.Sources[st.Src[i]].Name) + "</td>");
                w.Write("<td class=\"m\">" + Escape(st.Msg[i].Trim()) + "</td></tr>\r\n");
                string note;
                if (input.Notes != null && input.Notes.TryGetValue(i, out note) && !string.IsNullOrEmpty(note))
                    w.Write("<tr class=\"k\"><td></td><td colspan=\"" + (multi ? 6 : 5) + "\" class=\"m\"><b>Note:</b> " + Escape(note) + "</td></tr>\r\n");
                foreach (uint u in Codes.Find(st.Msg[i])) if (!codes.Contains(u)) codes.Add(u);
            }
            w.Write("</tbody>\r\n</table>\r\n");
            w.Write(FindingsText.Html(input.Findings));
            if (codes.Count > 0)
            {
                w.Write("<h2>Error codes in these rows</h2>\r\n<ul>\r\n");
                for (int k = 0; k < codes.Count && k < 50; k++) w.Write("<li>" + Escape(Ticket.CodeLine(codes[k])) + "</li>\r\n");
                if (codes.Count > 50) w.Write("<li>and " + (codes.Count - 50) + " more</li>\r\n");
                w.Write("</ul>\r\n");
            }
            w.Write("</body>\r\n</html>\r\n");
        }

        public static string Html(ExportInput input)
        {
            using (StringWriter w = new StringWriter(CultureInfo.InvariantCulture))
            {
                WriteHtml(w, input);
                return w.ToString();
            }
        }

        // Writes the file: CSV as UTF-8 with a byte order mark, so Excel reads the characters right.
        public static void Save(string path, ExportInput input, bool html)
        {
            using (StreamWriter w = new StreamWriter(path, false, new UTF8Encoding(!html)))
            {
                if (html) WriteHtml(w, input);
                else WriteCsv(w, input);
            }
        }
    }
}
