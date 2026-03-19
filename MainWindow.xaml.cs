using Microsoft.Win32;
using System.Data;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SsoTemplateFileGenerator
{
    public partial class MainWindow : Window
    {
        private List<AlignmentStrategyData> _loadedStrategies = [];
        private Dictionary<string, List<IntelMarkSndsData>> _previewMarkData = [];
        private GeneralSndsData? _previewSndsData;

        public MainWindow() => InitializeComponent();

        // ─────────────────────────────────────────────────────────────────────
        // File browse
        // ─────────────────────────────────────────────────────────────────────

        private void SndsButton_Click(object sender, RoutedEventArgs e)
        {
            const string networkPath = @"\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\SndsXmlFiles";
            var dlg = new OpenFileDialog
            {
                Title = "Select SNDS XML File",
                Filter = "SNDS XML Files (*.xml)|*.xml|All Files (*.*)|*.*",
                InitialDirectory = Directory.Exists(networkPath)
                    ? networkPath
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() == true)
            {
                SndsPathBox.Text = dlg.FileName;
                UpdateButtonStates();
            }
        }

        private void AsButton_Click(object sender, RoutedEventArgs e)
        {
            const string networkPath = @"\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\AlignStrategyCsvFiles";
            var dlg = new OpenFileDialog
            {
                Title = "Select Alignment Strategy CSV",
                Filter = "CSV Files (*.csv)|*.csv|All Files (*.*)|*.*",
                InitialDirectory = Directory.Exists(networkPath)
                    ? networkPath
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() != true) return;

            try
            {
                AsPathBox.Text = dlg.FileName;
                _loadedStrategies = AlignmentStrategyData.LoadFromCsv(dlg.FileName);

                StrategyList.Items.Clear();
                foreach (var s in _loadedStrategies)
                    StrategyList.Items.Add(s.AsName);

                StrategyCountLabel.Text = $"  ({_loadedStrategies.Count} loaded)";
                SetStatus($"Loaded {_loadedStrategies.Count} strategies.", false);
                UpdateButtonStates();
            }
            catch (Exception ex)
            {
                SetStatus($"Error loading strategy file: {ex.Message}", true);
            }
        }

        private void CsvOutputBrowseButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Navigate to output folder and click Open",
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "(click Open to select this folder)",
                InitialDirectory = Directory.Exists(CsvOutputPathBox.Text.Trim())
                    ? CsvOutputPathBox.Text.Trim()
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() != true) return;
            CsvOutputPathBox.Text = Path.GetDirectoryName(dlg.FileName)!;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Strategy selection
        // ─────────────────────────────────────────────────────────────────────

        private void StrategyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            SelectedCountLabel.Text = $"{StrategyList.SelectedItems.Count} selected";
            UpdateButtonStates();
        }

        private void SelectAll_Click(object sender, RoutedEventArgs e) => StrategyList.SelectAll();
        private void ClearAll_Click(object sender, RoutedEventArgs e) => StrategyList.UnselectAll();

        private void ApplyPaste_Click(object sender, RoutedEventArgs e)
        {
            var pasted = PasteBox.Text
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim().TrimEnd('\r'))
                .Where(s => !string.IsNullOrEmpty(s))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            if (pasted.Count == 0) return;

            StrategyList.UnselectAll();
            int matched = 0;
            foreach (string item in StrategyList.Items)
            {
                if (pasted.Contains(item))
                {
                    StrategyList.SelectedItems.Add(item);
                    matched++;
                }
            }

            SetStatus($"Matched {matched} of {pasted.Count} pasted strategies.", matched < pasted.Count);
        }

        private void ClearPaste_Click(object sender, RoutedEventArgs e) => PasteBox.Clear();

        // ─────────────────────────────────────────────────────────────────────
        // Preview
        // ─────────────────────────────────────────────────────────────────────

        private TabItem CreateTab(string asName, UIElement content)
        {
            var tab = new TabItem();

            var header = new StackPanel { Orientation = Orientation.Horizontal };
            header.Children.Add(new TextBlock { Text = asName, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });

            var closeBtn = new Button
            {
                Content = "✕",
                Width = 18, Height = 18,
                Margin = new Thickness(6, 0, 0, 0),
                Padding = new Thickness(0),
                FontSize = 10,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
                Cursor = System.Windows.Input.Cursors.Hand,
                VerticalContentAlignment = VerticalAlignment.Center,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                ToolTip = "Close tab (strategy will still be written to CSV)"
            };
            closeBtn.Click += (_, _) => PreviewTabs.Items.Remove(tab);
            header.Children.Add(closeBtn);

            tab.Header = header;
            tab.Content = content;
            return tab;
        }

        private void PreviewButton_Click(object sender, RoutedEventArgs e)
        {
            PreviewTabs.Items.Clear();
            _previewMarkData.Clear();
            _previewSndsData = null;
            WriteButton.IsEnabled = false;

            var selected = StrategyList.SelectedItems.Cast<string>().ToList();

            try
            {
                _previewSndsData = GeneralSndsData.GetGeneralSndsData(SndsPathBox.Text);
            }
            catch (Exception ex)
            {
                SetStatus($"Error reading SNDS file: {ex.Message}", true);
                return;
            }

            int errors = 0;
            foreach (string asName in selected)
            {
                var strategy = _loadedStrategies.First(s => s.AsName == asName);
                TabItem tab;
                try
                {
                    var markList = IntelMarkSndsData.GetIntelMarkSndsData(SndsPathBox.Text, strategy.FiwaX, strategy.FiwaY);
                    var updated = IntelMarkSndsData.CheckForMarkPlacementAndConvertToAsmlMark(markList);
                    _previewMarkData[asName] = updated;
                    tab = CreateTab(asName, BuildPreviewGrid(updated, _previewSndsData));
                }
                catch (Exception ex)
                {
                    tab = CreateTab(asName + " ⚠", new TextBlock
                    {
                        Text = $"Error: {ex.Message}",
                        Foreground = Brushes.Red,
                        Margin = new Thickness(16),
                        TextWrapping = TextWrapping.Wrap,
                        FontSize = 13
                    });
                    errors++;
                }

                PreviewTabs.Items.Add(tab);
            }

            if (PreviewTabs.Items.Count > 0)
                PreviewTabs.SelectedIndex = 0;

            int success = selected.Count - errors;
            SetStatus($"Preview: {success} succeeded{(errors > 0 ? $", {errors} failed" : "")}.", errors > 0);
            WriteButton.IsEnabled = _previewMarkData.Count > 0;
        }

        private static DataGrid BuildPreviewGrid(List<IntelMarkSndsData> markDataList, GeneralSndsData sndsData)
        {
            var table = new DataTable();
            foreach (var col in new[] { "Intrafield_X", "Intrafield_Y", "Mark_Type", "Field_W", "Field_H", "Grid_shift_X", "Grid_shift_Y" })
                table.Columns.Add(col);

            bool firstRow = true;
            foreach (var mark in markDataList)
            {
                if (mark.IntrafieldX == null || mark.IntrafieldY == null) continue;
                for (int i = 0; i < mark.IntrafieldX.Count; i++)
                {
                    table.Rows.Add(firstRow
                        ? [mark.IntrafieldX[i], mark.IntrafieldY[i], mark.MarkType,
                           sndsData.FieldWidth, sndsData.FieldHeight, sndsData.GridShiftX, sndsData.GridShiftY]
                        : [mark.IntrafieldX[i], mark.IntrafieldY[i], mark.MarkType, "", "", "", ""]);
                    firstRow = false;
                }
            }

            return new DataGrid
            {
                ItemsSource = table.DefaultView,
                AutoGenerateColumns = true,
                IsReadOnly = true,
                CanUserAddRows = false,
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
                AlternatingRowBackground = new SolidColorBrush(Color.FromRgb(248, 250, 252)),
                BorderThickness = new Thickness(0),
                Margin = new Thickness(4)
            };
        }

        // ─────────────────────────────────────────────────────────────────────
        // Write All to CSV
        // ─────────────────────────────────────────────────────────────────────

        private void WriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (_previewSndsData == null || _previewMarkData.Count == 0) return;

            string outputBase = CsvOutputPathBox.Text.Trim();
            if (string.IsNullOrEmpty(outputBase) || !Directory.Exists(outputBase))
            {
                MessageBox.Show($"Output folder does not exist:\n{outputBase}\n\nPlease select a valid folder.",
                    "Invalid Output Path", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            int success = 0, errors = 0;
            foreach (var (asName, markData) in _previewMarkData)
            {
                try
                {
                    // Trim AS name at the second underscore (e.g. DPRDPR_B2_RyRx → DPRDPR_B2)
                    string trimmedAsName = TrimAtSecondUnderscore(asName);
                    string fileName = $"{_previewSndsData.Product!.ToUpper()}_SSO_{trimmedAsName}.csv";
                    WriteCsv(Path.Combine(outputBase, fileName), markData, _previewSndsData);
                    success++;
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Error writing '{asName}': {ex.Message}", "Write Error",
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    errors++;
                }
            }

            SetStatus($"Written {success} CSV file(s) to {outputBase}.{(errors > 0 ? $" {errors} failed." : "")}", errors > 0);
        }

        private static void WriteCsv(string fullPath, List<IntelMarkSndsData> markDataList, GeneralSndsData sndsData)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Intrafield_X,Intrafield_Y,Mark_Type,Field_W,Field_H,Grid_shift_X,Grid_shift_Y");

            bool firstRow = true;
            foreach (var mark in markDataList)
            {
                if (mark.IntrafieldX == null || mark.IntrafieldY == null) continue;
                for (int i = 0; i < mark.IntrafieldX.Count; i++)
                {
                    sb.AppendLine(firstRow
                        ? $"{mark.IntrafieldX[i]},{mark.IntrafieldY[i]},{mark.MarkType},{sndsData.FieldWidth},{sndsData.FieldHeight},{sndsData.GridShiftX},{sndsData.GridShiftY}"
                        : $"{mark.IntrafieldX[i]},{mark.IntrafieldY[i]},{mark.MarkType},,,");
                    firstRow = false;
                }
            }

            File.WriteAllText(fullPath, sb.ToString());
        }

        private void MarkMappings_Click(object sender, RoutedEventArgs e)
        {
            new MarkDecoderEditorWindow { Owner = this }.ShowDialog();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────────

        private static string TrimAtSecondUnderscore(string value)
        {
            int first = value.IndexOf('_');
            if (first < 0) return value;
            int second = value.IndexOf('_', first + 1);
            return second < 0 ? value : value[..second];
        }

        private void UpdateButtonStates()
        {
            PreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(SndsPathBox.Text)
                                   && StrategyList.SelectedItems.Count > 0;
            WriteButton.IsEnabled = _previewMarkData.Count > 0;
        }

        private void SetStatus(string message, bool isError)
        {
            StatusText.Text = message;
            StatusText.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(185, 28, 28))
                : new SolidColorBrush(Color.FromRgb(21, 128, 61));
        }
    }
}
