using System.IO;

namespace SsoTemplateFileGenerator
{
    public class AlignmentStrategyData
    {
        public string AsName { get; set; } = string.Empty;
        public string FiwaX { get; set; } = string.Empty;
        public string FiwaY { get; set; } = string.Empty;

        /// <summary>
        /// Parses the alignment strategy CSV and returns all rows.
        /// Required columns: "AS Name", "FIWA-X". "FIWA-Y" is optional; falls back to FIWA-X if missing or empty.
        /// </summary>
        public static List<AlignmentStrategyData> LoadFromCsv(string filePath)
        {
            var results = new List<AlignmentStrategyData>();
            var lines = File.ReadAllLines(filePath);
            if (lines.Length < 2)
                throw new Exception("Alignment strategy file has no data rows.");

            var headers = ParseCsvLine(lines[0]);
            int asNameIdx = IndexOf(headers, "AS Name");
            int fiwaXIdx = IndexOf(headers, "FIWA-X");
            int fiwaYIdx = IndexOfOrDefault(headers, "FIWA-Y");

            if (asNameIdx < 0) throw new Exception("Column \"AS Name\" not found in alignment strategy file.");
            if (fiwaXIdx < 0) throw new Exception("Column \"FIWA-X\" not found in alignment strategy file.");

            for (int i = 1; i < lines.Length; i++)
            {
                if (string.IsNullOrWhiteSpace(lines[i])) continue;
                var cols = ParseCsvLine(lines[i]);

                string asName = GetCol(cols, asNameIdx);
                if (string.IsNullOrWhiteSpace(asName)) continue;

                string fiwaX = GetCol(cols, fiwaXIdx);
                string fiwaY = fiwaYIdx >= 0 ? GetCol(cols, fiwaYIdx) : string.Empty;
                if (string.IsNullOrWhiteSpace(fiwaY))
                    fiwaY = fiwaX;

                results.Add(new AlignmentStrategyData { AsName = asName, FiwaX = fiwaX, FiwaY = fiwaY });
            }

            return results;
        }

        private static int IndexOf(List<string> headers, string name) =>
            headers.FindIndex(h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));

        private static int IndexOfOrDefault(List<string> headers, string name) =>
            headers.FindIndex(h => h.Trim().Equals(name, StringComparison.OrdinalIgnoreCase));

        private static string GetCol(List<string> cols, int idx) =>
            idx < cols.Count ? cols[idx].Trim() : string.Empty;

        private static List<string> ParseCsvLine(string line)
        {
            // Basic CSV parser that handles quoted fields
            var fields = new List<string>();
            bool inQuotes = false;
            var current = new System.Text.StringBuilder();
            foreach (char c in line)
            {
                if (c == '"') { inQuotes = !inQuotes; }
                else if (c == ',' && !inQuotes) { fields.Add(current.ToString()); current.Clear(); }
                else { current.Append(c); }
            }
            fields.Add(current.ToString());
            return fields;
        }
    }
}
