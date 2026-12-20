namespace LogVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Windows.Forms;

    // Save > Export rows as CSV and as an HTML report: the rows the list shows now, with all columns.
    public sealed partial class MainForm
    {
        bool CanExport
        {
            get { return st.Sources.Count > 0 && !loading && viewKind == ViewKind.Logs && viewCount > 0; }
        }

        ExportInput ExportRowsInput()
        {
            ExportInput input = new ExportInput();
            input.Store = st;
            input.Total = viewCount;
            int n = Math.Min(viewCount, Exporter.MaxRows);
            input.Rows = new int[n];
            for (int k = 0; k < n; k++) input.Rows[k] = view[k];
            input.Computer = demoMode ? Demo.Computer : Ticket.ComputerFor(OpenPaths(), Environment.MachineName);
            input.Now = DateTime.Now;
            input.Version = Program.Version;
            input.State = Snapshot();
            input.Notes = NotesOf(input.Rows);
            input.Findings = FindingsForRows(input.Rows);
            input.Story = StoryForText();
            input.Problem = ProblemForRows(input.Rows);
            return input;
        }

        void ExportRows(bool html)
        {
            if (!CanExport) { Note("Open some logs with rows in the list first, then export them."); return; }
            string first = Path.GetFileNameWithoutExtension(st.Sources[0].Name);
            if (st.Sources.Count > 1) first += " and " + (st.Sources.Count - 1) + " more";
            string ext = html ? "html" : "csv";
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Title = html ? "Export rows as an HTML report" : "Export rows as CSV";
                d.Filter = html ? "HTML report (*.html)|*.html" : "CSV files (*.csv)|*.csv";
                d.DefaultExt = ext;
                d.AddExtension = true;
                d.FileName = first + "-rows." + ext;
                try
                {
                    string dir = lastDir != null && Directory.Exists(lastDir) ? lastDir : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (!string.IsNullOrEmpty(dir)) d.InitialDirectory = dir;
                }
                catch (Exception) { }
                if (d.ShowDialog(this) != DialogResult.OK) return;
                ExportRowsTo(d.FileName, html);
            }
        }

        void ExportRowsTo(string path, bool html)
        {
            try
            {
                ExportInput input = ExportRowsInput();
                Exporter.Save(path, input, html);
                if (html) Telemetry.Count("export_html");
                else Telemetry.Count("export_csv");
                string what = input.Rows.Length == 1 ? "1 row" : input.Rows.Length.ToString("N0", CultureInfo.CurrentCulture) + " rows";
                if (input.Total > input.Rows.Length) what = "the first " + what + " of " + input.Total.ToString("N0", CultureInfo.CurrentCulture);
                Note("Exported " + what + " to " + path);
            }
            catch (Exception ex)
            {
                Problem("The rows could not be exported. " + ex.Message);
            }
        }
    }
}
