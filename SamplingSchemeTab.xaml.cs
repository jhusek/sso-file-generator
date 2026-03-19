using Microsoft.Win32;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SsoTemplateFileGenerator
{
    public partial class SamplingSchemeTab : UserControl
    {
        private List<AlignmentStrategyData> _loadedStrategies = [];
        private GeneralSndsData? _sndsData;
        private List<IntelMarkSndsData>? _previewMarkData;
        private List<(double X, double Y)>? _allValidFields;
        private List<(double X, double Y)>? _allShotMapFields;
        private List<List<ScatteredMark>>? _scatteredMarks;

        public SamplingSchemeTab() => InitializeComponent();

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
                _sndsData = null;
                _previewMarkData = null;
                _scatteredMarks = null;
                _allShotMapFields = null;
                WaferMap.Clear();
                LoadSndsAndRenderGrid();
                AutoFillRecipeName();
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

        // ─────────────────────────────────────────────────────────────────────
        // Output folder browse
        // ─────────────────────────────────────────────────────────────────────

        private void OutputBrowseButton_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Navigate to output folder and click Open",
                ValidateNames = false,
                CheckFileExists = false,
                CheckPathExists = true,
                FileName = "(click Open to select this folder)",
                InitialDirectory = Directory.Exists(OutputPathBox.Text.Trim())
                    ? OutputPathBox.Text.Trim()
                    : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
            };
            if (dlg.ShowDialog() != true) return;
            OutputPathBox.Text = Path.GetDirectoryName(dlg.FileName)!;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Strategy selection
        // ─────────────────────────────────────────────────────────────────────

        private void StrategyList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            string? selected = StrategyList.SelectedItem as string;
            SelectedStrategyLabel.Text = selected ?? "None selected";

            if (selected != null)
            {
                // Auto-derive intrafield model from mark count
                var strategy = _loadedStrategies.FirstOrDefault(s => s.AsName == selected);
                if (strategy != null && !string.IsNullOrWhiteSpace(SndsPathBox.Text))
                {
                    try
                    {
                        var marks = IntelMarkSndsData.GetIntelMarkSndsData(
                            SndsPathBox.Text, strategy.FiwaX, strategy.FiwaY);

                        // Count unique intrafield positions per mark type to detect multi-site
                        int xSites = marks.Count > 0
                            ? marks[0].IntrafieldX!.Zip(marks[0].IntrafieldY!, (x, y) => (x, y)).Distinct().Count()
                            : 1;
                        bool multiPos = xSites > 1 || marks.Count > 1;
                        IntrafieldModelLabel.Text = multiPos ? "1st Order" : "None";
                    }
                    catch
                    {
                        IntrafieldModelLabel.Text = "(load SNDS first)";
                    }
                }

                // Auto-fill recipe name if empty
                AutoFillRecipeName();
            }

            UpdateInfoPanel();
            UpdateButtonStates();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Preview
        // ─────────────────────────────────────────────────────────────────────

        private async void PreviewButton_Click(object sender, RoutedEventArgs e)
        {
            _previewMarkData = null;
            _scatteredMarks  = null;
            WriteButton.IsEnabled = false;
            PreviewButton.IsEnabled = false;
            NmuStatsPanel.Visibility = Visibility.Collapsed;

            AutoFillRecipeName(force: true);
            var parameters = BuildParameters();
            if (parameters == null) { PreviewButton.IsEnabled = true; return; }

            string? selectedName = StrategyList.SelectedItem as string;
            if (selectedName == null) { PreviewButton.IsEnabled = true; return; }
            var strategy = _loadedStrategies.First(s => s.AsName == selectedName);

            try
            {
                _sndsData = GeneralSndsData.GetGeneralSndsData(SndsPathBox.Text);
            }
            catch (Exception ex)
            {
                SetStatus($"Error reading SNDS file: {ex.Message}", true);
                PreviewButton.IsEnabled = true;
                return;
            }

            try
            {
                var markList = IntelMarkSndsData.GetIntelMarkSndsData(
                    SndsPathBox.Text, strategy.FiwaX, strategy.FiwaY);
                _previewMarkData = IntelMarkSndsData.CheckForMarkPlacementAndConvertToAsmlMark(markList);
            }
            catch (Exception ex)
            {
                SetStatus($"Error reading mark data: {ex.Message}", true);
                PreviewButton.IsEnabled = true;
                return;
            }

            try
            {
                var shotMapCoords = GeneralSndsData.GetShotMapCoordinates(
                    SndsPathBox.Text, parameters.ShotMapLayerName);

                _allShotMapFields = shotMapCoords != null
                    ? WaferGridGenerator.GetValidFieldCenters(_sndsData, 0.0, shotMapCoords)
                    : WaferGridGenerator.GetValidFieldCenters(_sndsData, 0.0);

                _allValidFields = shotMapCoords != null
                    ? _allShotMapFields
                    : WaferGridGenerator.GetValidFieldCenters(_sndsData, parameters.EdgeClearanceMm);

                double usableR = 150.0 - parameters.EdgeClearanceMm;
                double nmuUsableR2 = usableR * usableR;
                var nmuPopulation = _allValidFields
                    .Where(f => f.X * f.X + f.Y * f.Y <= nmuUsableR2)
                    .ToList();

                // Build intrafield positions per mark type
                var markPositionSets = _previewMarkData.Select(markData =>
                {
                    var positions = (markData.IntrafieldX ?? [])
                        .Zip(markData.IntrafieldY ?? [], (x, y) =>
                            (Math.Round(x, 1), Math.Round(y, 1)))
                        .Distinct().ToList();
                    if (positions.Count == 0)
                    {
                        throw new InvalidOperationException(
                            $"No intrafield positions found for mark '{markData.MarkType}'. " +
                            "The selected strategy marks may not exist in this SNDS file.");
                    }
                    return positions;
                }).ToList();

                SetStatus("Optimizing sampling scheme (genetic algorithm)…", false);

                // Capture for background thread
                var capturedFields = _allValidFields;
                var capturedParams = parameters;

                // Run GA on background thread (per mark type, sequentially)
                _scatteredMarks = await Task.Run(() =>
                {
                    return markPositionSets.Select(positions =>
                        GeneticSamplingOptimizer.Optimize(
                            capturedFields, positions,
                            capturedParams.TotalSamplingPoints, usableR,
                            capturedParams, nmuPopulation)
                    ).ToList();
                });

                // Diagnostic
                if (_scatteredMarks.Count > 0 && _scatteredMarks[0].Count > 0)
                {
                    double maxR = _scatteredMarks
                        .SelectMany(m => m)
                        .Max(m => Math.Sqrt(m.WaferX * m.WaferX + m.WaferY * m.WaferY));
                    SetStatus($"[{parameters.ShotMapLayerName}: {_allValidFields.Count} fields]  " +
                              $"max mark radius: {maxR:F1} mm — building preview…", false);
                }
            }
            catch (Exception ex)
            {
                SetStatus($"Sampling error: {ex.Message}", true);
                PreviewButton.IsEnabled = true;
                return;
            }

            // Render wafer map
            var renderPositions = _scatteredMarks
                .Select(marks => marks.Select(m => (m.WaferX, m.WaferY)).ToList())
                .ToList();

            var capturedPositions2   = renderPositions;
            var capturedMarks2       = _previewMarkData;
            var capturedParams2      = parameters;
            var capturedSnds2        = _sndsData;
            var capturedValidFields2 = _allShotMapFields;
            Dispatcher.InvokeAsync(() =>
            {
                WaferMap.Render(
                    capturedPositions2, capturedMarks2,
                    capturedSnds2.FieldWidth, capturedSnds2.FieldHeight,
                    capturedParams2.EdgeClearanceMm,
                    capturedSnds2.GridShiftX, capturedSnds2.GridShiftY,
                    capturedValidFields2);
            }, System.Windows.Threading.DispatcherPriority.Loaded);

            // nMU statistics — using actual mark positions (not field centers!)
            double nmuUsableR2Post = (150.0 - parameters.EdgeClearanceMm) * (150.0 - parameters.EdgeClearanceMm);
            var nmuPopPost = _allValidFields!
                .Where(f => f.X * f.X + f.Y * f.Y <= nmuUsableR2Post)
                .ToList();

            SamplingStatistics? nmuStatsX = null, nmuStatsY = null;
            try
            {
                if (_scatteredMarks.Count >= 1)
                {
                    var xPositions = _scatteredMarks[0]
                        .Select(s => (s.WaferX, s.WaferY)).ToList();
                    nmuStatsX = SamplingOptimizer.ComputeNmuStatistics(nmuPopPost, xPositions, parameters);
                }
                if (_scatteredMarks.Count >= 2)
                {
                    var yPositions = _scatteredMarks[1]
                        .Select(s => (s.WaferX, s.WaferY)).ToList();
                    nmuStatsY = SamplingOptimizer.ComputeNmuStatistics(nmuPopPost, yPositions, parameters);
                }
            }
            catch { }

            if (nmuStatsX != null || nmuStatsY != null)
            {
                NmuMaxX.Text = nmuStatsX != null ? $"Max nMU X: {nmuStatsX.MaxNmu:F4} σ" : "Max nMU X: —";
                NmuMaxY.Text = nmuStatsY != null ? $"Max nMU Y: {nmuStatsY.MaxNmu:F4} σ" : "Max nMU Y: —";
                NmuStatsPanel.Visibility = Visibility.Visible;
            }
            else
            {
                NmuStatsPanel.Visibility = Visibility.Collapsed;
            }

            int totalMarks = _scatteredMarks.Sum(m => m.Count);
            SetStatus(
                $"[{parameters.ShotMapLayerName}: {_allShotMapFields!.Count} fields, {_allValidFields!.Count} eligible]  " +
                $"{totalMarks} marks placed  " +
                $"({_previewMarkData.Count} mark type(s), {parameters.TotalSamplingPoints} requested/type).", false);
            WriteButton.IsEnabled = true;
            PreviewButton.IsEnabled = true;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Write XML
        // ─────────────────────────────────────────────────────────────────────

        private void WriteButton_Click(object sender, RoutedEventArgs e)
        {
            if (_previewMarkData == null || _allValidFields == null || _scatteredMarks == null) return;

            var parameters = BuildParameters();
            if (parameters == null) return;

            string outputDir = OutputPathBox.Text.Trim();
            if (string.IsNullOrEmpty(outputDir) || !Directory.Exists(outputDir))
            {
                MessageBox.Show($"Output folder does not exist:\n{outputDir}\n\nPlease select a valid folder.",
                    "Invalid Output Path", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            string fileName = $"{parameters.RecipeName}.xml";
            string filePath = Path.Combine(outputDir, fileName);

            try
            {
                AlignmentSamplingSchemeXmlWriter.BuildAndWriteScattered(
                    _allValidFields, _previewMarkData, _scatteredMarks,
                    parameters, filePath);
                SetStatus($"Written: {filePath}", false);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error writing XML: {ex.Message}", "Write Error",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                SetStatus($"Write failed: {ex.Message}", true);
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Helpers
        // ─────────────────────────────────────────────────────────────────────

        private ShotMap GetSelectedShotMap()
        {
            if (ShotMapPrimary.IsChecked == true)      return ShotMap.Primary;
            if (ShotMapIntermediate.IsChecked == true)  return ShotMap.Intermediate;
            return ShotMap.Full;
        }

        private void SpreadWeightSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (SpreadWeightValue == null) return;
            SpreadWeightValue.Text = e.NewValue.ToString("F2");
            Params_Changed(sender, e);
        }

        private WaferSamplingParameters? BuildParameters()
        {
            if (!double.TryParse(EdgeClearanceBox.Text, out double edgeClearance) || edgeClearance < 0)
            {
                SetStatus("Invalid edge clearance value.", true); return null;
            }
            if (!int.TryParse(PointsBox.Text, out int totalPoints) || totalPoints < 2)
            {
                SetStatus("Total sampling points must be an integer ≥ 2.", true); return null;
            }
            if (string.IsNullOrWhiteSpace(RecipeNameBox.Text))
            {
                SetStatus("Recipe name is required.", true); return null;
            }

            return new WaferSamplingParameters
            {
                EdgeClearanceMm    = edgeClearance,
                ShotMap            = GetSelectedShotMap(),
                InterfieldModel    = GetSelectedModel(),
                PolynomialBasis    = CartesianRadio.IsChecked == true ? PolynomialBasis.Cartesian : PolynomialBasis.Zernike,
                TotalSamplingPoints = totalPoints,
                RecipeName         = RecipeNameBox.Text.Trim(),
                SpreadWeight       = SpreadWeightSlider.Value
            };
        }

        private InterfieldModel GetSelectedModel()
        {
            if (ModelCombo?.SelectedItem is not ComboBoxItem item) return InterfieldModel.Howa5;
            return (item.Tag?.ToString()) switch
            {
                "SixPar" => InterfieldModel.SixPar,
                "Howa2"  => InterfieldModel.Howa2,
                "Howa3"  => InterfieldModel.Howa3,
                "Howa4"  => InterfieldModel.Howa4,
                _        => InterfieldModel.Howa5
            };
        }

        private void Params_Changed(object sender, RoutedEventArgs e)
        {
            // Re-render the grid when shot map radio buttons change
            if (sender is RadioButton rb && rb.GroupName == "ShotMap")
                LoadSndsAndRenderGrid();
            UpdateInfoPanel();
        }
        private void Params_Changed(object sender, TextChangedEventArgs e) => UpdateInfoPanel();
        private void Params_Changed(object sender, SelectionChangedEventArgs e) => UpdateInfoPanel();

        /// <summary>
        /// Loads SNDS geometry and renders the shot map field grid immediately,
        /// without requiring a Preview click. Clears any existing sampling dots.
        /// </summary>
        private void LoadSndsAndRenderGrid()
        {
            if (string.IsNullOrWhiteSpace(SndsPathBox.Text)) return;

            try
            {
                _sndsData = GeneralSndsData.GetGeneralSndsData(SndsPathBox.Text);
            }
            catch { return; }

            var shotMap = GetSelectedShotMap();
            var layerName = new WaferSamplingParameters { ShotMap = shotMap }.ShotMapLayerName;

            var shotMapCoords = GeneralSndsData.GetShotMapCoordinates(SndsPathBox.Text, layerName);

            // Display grid = all shot map fields, NO edge clearance filter
            _allShotMapFields = shotMapCoords != null
                ? WaferGridGenerator.GetValidFieldCenters(_sndsData, 0.0, shotMapCoords)
                : WaferGridGenerator.GetValidFieldCenters(_sndsData, 0.0);

            // Clear sampling dots when shot map changes; redraw grid only
            _previewMarkData = null;
            _scatteredMarks = null;
            WriteButton.IsEnabled = false;

            double edgeClearance = double.TryParse(EdgeClearanceBox?.Text, out double ec) ? ec : 10.0;

            Dispatcher.InvokeAsync(() =>
            {
                WaferMap.Render(
                    [], [],
                    _sndsData.FieldWidth, _sndsData.FieldHeight,
                    edgeClearance,
                    _sndsData.GridShiftX, _sndsData.GridShiftY,
                    _allShotMapFields);
            }, System.Windows.Threading.DispatcherPriority.Loaded);

            string debugInfo = string.Empty;
            if (shotMapCoords != null && shotMapCoords.Count > 0)
            {
                int minCol = shotMapCoords.Min(c => c.Col);
                int maxCol = shotMapCoords.Max(c => c.Col);
                int minRow = shotMapCoords.Min(c => c.Row);
                int maxRow = shotMapCoords.Max(c => c.Row);
                int dCol = InferAxisDeltaForDebug(shotMapCoords.Select(c => c.Col), _sndsData.NumFieldCols, isXAxis: true);
                int dRow = InferAxisDeltaForDebug(shotMapCoords.Select(c => c.Row), _sndsData.NumFieldRows, isXAxis: false);
                debugInfo = $"  |  idx X[{minCol}..{maxCol}] Y[{minRow}..{maxRow}] Δ({dCol},{dRow})";
            }

            SetStatus($"Shot map: {layerName}  |  {_allShotMapFields.Count} fields{debugInfo}", false);
        }

        private void AutoFillRecipeName(bool force = false)
        {
            if (!force && !string.IsNullOrWhiteSpace(RecipeNameBox.Text)) return;

            string? selectedStrategy = StrategyList.SelectedItem as string;
            if (string.IsNullOrWhiteSpace(selectedStrategy)) return;

            string? product = GetProductCodeForRecipe();
            if (string.IsNullOrWhiteSpace(product)) return;

            string strategyPrefix = TrimAtSecondUnderscore(selectedStrategy);
            RecipeNameBox.Text = $"{product.ToUpperInvariant()}_SSO_{strategyPrefix}";
        }

        private string? GetProductCodeForRecipe()
        {
            string? current = _sndsData?.Product?.Trim();
            if (!string.IsNullOrWhiteSpace(current))
                return current;

            if (string.IsNullOrWhiteSpace(SndsPathBox.Text))
                return null;

            try
            {
                _sndsData = GeneralSndsData.GetGeneralSndsData(SndsPathBox.Text);
                string? loaded = _sndsData.Product?.Trim();
                return string.IsNullOrWhiteSpace(loaded) ? null : loaded;
            }
            catch
            {
                return null;
            }
        }

        private static string TrimAtSecondUnderscore(string strategyName)
        {
            if (string.IsNullOrWhiteSpace(strategyName))
                return string.Empty;

            int first = strategyName.IndexOf('_');
            if (first < 0) return strategyName.Trim();

            int second = strategyName.IndexOf('_', first + 1);
            if (second < 0) return strategyName.Trim();

            return strategyName[..second].Trim();
        }

        private static int InferAxisDeltaForDebug(IEnumerable<int> values, int fieldCount, bool isXAxis)
        {
            var axisValues = values.ToList();
            if (axisValues.Count == 0 || fieldCount <= 0) return 0;

            double observedCenter = (axisValues.Min() + axisValues.Max()) / 2.0;
            double expectedCenter = fieldCount % 2 != 0 ? 0.0 : (isXAxis ? 0.5 : -0.5);
            double rawDelta = observedCenter - expectedCenter;
            int delta = (int)Math.Round(rawDelta);
            return Math.Abs(rawDelta - delta) <= 0.25 ? delta : 0;
        }

        private void UpdateInfoPanel()
        {
            // Guard: controls may not yet be initialized during XAML loading
            if (InfoFieldCount == null) return;

            try
            {
                var p = new WaferSamplingParameters
                {
                    InterfieldModel = GetSelectedModel(),
                    PolynomialBasis = CartesianRadio.IsChecked == true ? PolynomialBasis.Cartesian : PolynomialBasis.Zernike,
                    TotalSamplingPoints = int.TryParse(PointsBox.Text, out int pts) ? pts : 0
                };
                InfoFieldCount.Text  = $"Fields to select: {p.NumFields}  |  Basis terms: {p.NumBasisTerms}";
                InfoMinFields.Text   = $"Min fields for model: {p.MinFieldsRequired}";
                InfoBasisTerms.Text  = $"Measurements ≈ {p.NumFields} × mark types";

                bool ok = p.NumFields >= p.MinFieldsRequired;
                InfoFieldCount.Foreground = ok
                    ? new SolidColorBrush(Color.FromRgb(29, 78, 216))
                    : Brushes.OrangeRed;
            }
            catch { /* Ignore parse errors during typing */ }

            UpdateButtonStates();
        }

        private void UpdateButtonStates()
        {
            // Guard: controls may not yet be initialized during XAML loading
            if (PreviewButton == null || WriteButton == null) return;

            PreviewButton.IsEnabled = !string.IsNullOrWhiteSpace(SndsPathBox.Text)
                                   && StrategyList.SelectedItem != null
                                   && !string.IsNullOrWhiteSpace(PointsBox.Text)
                                   && !string.IsNullOrWhiteSpace(RecipeNameBox.Text);
            WriteButton.IsEnabled = _previewMarkData != null && _scatteredMarks != null;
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
