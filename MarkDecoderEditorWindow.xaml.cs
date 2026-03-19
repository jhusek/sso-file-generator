using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Media;

namespace SsoTemplateFileGenerator
{
    public partial class MarkDecoderEditorWindow : Window
    {
        private readonly ObservableCollection<MarkMappingRow> _rows = [];

        public MarkDecoderEditorWindow()
        {
            InitializeComponent();

            var decoder = new MarkDecoder();
            foreach (var kv in decoder.MarkTypes)
                _rows.Add(new MarkMappingRow { IntelMark = kv.Key, AsmlMark = kv.Value });

            MappingsGrid.ItemsSource = _rows;

            bool usingFile = File.Exists(Path.Combine(AppContext.BaseDirectory, "MarkMappings.json"));
            SourceLabel.Text = usingFile ? "(loaded from MarkMappings.json)" : "(using built-in defaults)";
        }

        private void ApplyPaste_Click(object sender, RoutedEventArgs e)
        {
            var lines = PasteBox.Text
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(l => l.Trim().TrimEnd('\r'))
                .Where(l => !string.IsNullOrWhiteSpace(l));

            int added = 0;
            var skipped = new List<string>();

            foreach (var line in lines)
            {
                // Split on tab, comma, or any whitespace — covers Excel paste, CSV, and space-separated
                var parts = System.Text.RegularExpressions.Regex
                    .Split(line, @"[\t,\s]+", System.Text.RegularExpressions.RegexOptions.None)
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .ToArray();

                if (parts.Length == 2 && !string.IsNullOrWhiteSpace(parts[0]) && !string.IsNullOrWhiteSpace(parts[1]))
                {
                    _rows.Add(new MarkMappingRow { IntelMark = parts[0].Trim(), AsmlMark = parts[1].Trim() });
                    added++;
                }
                else
                {
                    skipped.Add(line);
                }
            }

            if (added > 0)
                MappingsGrid.ScrollIntoView(_rows[^1]);

            string status = $"Added {added} row(s).";
            if (skipped.Count > 0)
                status += $" {skipped.Count} line(s) skipped (could not parse).";
            SetStatus(status, skipped.Count > 0);
        }

        private void ClearPaste_Click(object sender, RoutedEventArgs e) => PasteBox.Clear();

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            var row = new MarkMappingRow();
            _rows.Add(row);
            MappingsGrid.ScrollIntoView(row);
            MappingsGrid.SelectedItem = row;
        }

        private void DeleteRow_Click(object sender, RoutedEventArgs e)
        {
            if (MappingsGrid.SelectedItem is MarkMappingRow row)
                _rows.Remove(row);
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            // Commit any in-progress cell edit
            MappingsGrid.CommitEdit(System.Windows.Controls.DataGridEditingUnit.Row, true);

            var invalid = _rows.Where(r => string.IsNullOrWhiteSpace(r.IntelMark) || string.IsNullOrWhiteSpace(r.AsmlMark)).ToList();
            if (invalid.Count > 0)
            {
                SetStatus("All rows must have both Intel Mark and ASML Mark values.", true);
                return;
            }

            try
            {
                var dict = _rows.ToDictionary(r => r.IntelMark.Trim(), r => r.AsmlMark.Trim());
                MarkDecoder.SaveToFile(dict);
                SourceLabel.Text = "(loaded from MarkMappings.json)";
                SetStatus("Saved. Changes take effect on the next Preview or Write.", false);
            }
            catch (Exception ex)
            {
                SetStatus($"Save failed: {ex.Message}", true);
            }
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void SetStatus(string message, bool isError)
        {
            StatusText.Text = message;
            StatusText.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(185, 28, 28))
                : new SolidColorBrush(Color.FromRgb(21, 128, 61));
        }
    }

    public class MarkMappingRow : INotifyPropertyChanged
    {
        private string _intelMark = string.Empty;
        private string _asmlMark  = string.Empty;

        public string IntelMark
        {
            get => _intelMark;
            set { _intelMark = value; OnPropertyChanged(); }
        }

        public string AsmlMark
        {
            get => _asmlMark;
            set { _asmlMark = value; OnPropertyChanged(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
