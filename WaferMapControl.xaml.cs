using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace SsoTemplateFileGenerator
{
    public partial class WaferMapControl : UserControl
    {
        private const double WaferRadiusMm = 150.0;
        private RenderState? _lastRenderState;

        private static readonly Brush[] MarkBrushes =
        [
            new SolidColorBrush(Color.FromRgb(30, 100, 220)),   // blue
            new SolidColorBrush(Color.FromRgb(220, 40, 40)),    // red
            new SolidColorBrush(Color.FromRgb(20, 140, 60)),    // green
            new SolidColorBrush(Color.FromRgb(220, 130, 0)),    // orange
            new SolidColorBrush(Color.FromRgb(140, 40, 180))    // purple
        ];

        public WaferMapControl() => InitializeComponent();

        // Public API

        /// <summary>
        /// Renders the wafer map with the field grid and scattered alignment marks.
        /// </summary>
        public void Render(
            List<List<(double X, double Y)>> scatteredPositions,
            List<IntelMarkSndsData> markDataList,
            double fieldWidthMm, double fieldHeightMm,
            double edgeClearanceMm,
            double gridShiftX, double gridShiftY,
            List<(double X, double Y)>? validFields = null)
        {
            _lastRenderState = new RenderState(
                scatteredPositions.Select(group => group.ToList()).ToList(),
                markDataList.ToList(),
                fieldWidthMm,
                fieldHeightMm,
                edgeClearanceMm,
                gridShiftX,
                gridShiftY,
                validFields?.ToList());

            DrawFromState(_lastRenderState);
        }

        private void DrawFromState(RenderState state)
        {
            double canvasW = MapCanvas.ActualWidth;
            double canvasH = MapCanvas.ActualHeight;
            if (canvasW <= 10 || canvasH <= 10) return;

            EmptyLabel.Visibility = Visibility.Collapsed;
            MapCanvas.Children.Clear();

            double scale = Math.Min(canvasW, canvasH) / (2 * WaferRadiusMm) * 0.92;
            double cx = canvasW / 2;
            double cy = canvasH / 2;

            double ToCanvasX(double xMm) => cx + xMm * scale;
            double ToCanvasY(double yMm) => cy - yMm * scale;

            // Wafer circle: white fill, black outline
            DrawCircle(WaferRadiusMm * scale, cx, cy, Brushes.White, Brushes.Black, 2.0);

            // Edge clearance ring: dark gray dotted
            double usableR = (WaferRadiusMm - state.EdgeClearanceMm) * scale;
            DrawCircleDashed(usableR, cx, cy,
                new SolidColorBrush(Color.FromRgb(100, 100, 100)), 1.0);

            // Field grid
            double fw = state.FieldWidthMm * scale;
            double fh = state.FieldHeightMm * scale;
            var gridStroke = new SolidColorBrush(Color.FromRgb(200, 200, 200));

            if (state.ValidFields != null)
            {
                // Draw only the explicit shot map fields
                foreach (var (fcx, fcy) in state.ValidFields)
                    DrawRect(ToCanvasX(fcx) - fw / 2, ToCanvasY(fcy) - fh / 2,
                             fw, fh, Brushes.Transparent, gridStroke, 0.5);
            }
            else
            {
                // Fallback: draw every field that overlaps the wafer circle
                int iMax = (int)Math.Ceiling(WaferRadiusMm / state.FieldWidthMm) + 1;
                int jMax = (int)Math.Ceiling(WaferRadiusMm / state.FieldHeightMm) + 1;

                for (int i = -iMax; i <= iMax; i++)
                {
                    for (int j = -jMax; j <= jMax; j++)
                    {
                        double fcx = state.GridShiftX + i * state.FieldWidthMm;
                        double fcy = state.GridShiftY + j * state.FieldHeightMm;

                        double nearX = Math.Max(fcx - state.FieldWidthMm / 2, Math.Min(0, fcx + state.FieldWidthMm / 2));
                        double nearY = Math.Max(fcy - state.FieldHeightMm / 2, Math.Min(0, fcy + state.FieldHeightMm / 2));
                        if (nearX * nearX + nearY * nearY <= WaferRadiusMm * WaferRadiusMm)
                        {
                            DrawRect(ToCanvasX(fcx) - fw / 2, ToCanvasY(fcy) - fh / 2,
                                     fw, fh, Brushes.Transparent, gridStroke, 0.5);
                        }
                    }
                }
            }

            // Scattered alignment mark dots
            for (int mIdx = 0; mIdx < state.ScatteredPositions.Count && mIdx < state.MarkDataList.Count; mIdx++)
            {
                Brush brush = MarkBrushes[mIdx % MarkBrushes.Length];
                foreach (var (mx, my) in state.ScatteredPositions[mIdx])
                    DrawDot(ToCanvasX(mx), ToCanvasY(my), 3.5, brush);
            }

            DrawLegend(state.MarkDataList, canvasW, canvasH);
        }

        public void Clear()
        {
            _lastRenderState = null;
            MapCanvas.Children.Clear();
            EmptyLabel.Visibility = Visibility.Visible;
        }

        // Drawing helpers

        private void DrawCircle(double radiusPx, double cx, double cy,
                                 Brush fill, Brush stroke, double strokeThickness)
        {
            var e = new Ellipse
            {
                Width  = radiusPx * 2,
                Height = radiusPx * 2,
                Fill   = fill,
                Stroke = stroke,
                StrokeThickness = strokeThickness
            };
            Canvas.SetLeft(e, cx - radiusPx);
            Canvas.SetTop(e, cy - radiusPx);
            MapCanvas.Children.Add(e);
        }

        private void DrawCircleDashed(double radiusPx, double cx, double cy,
                                        Brush stroke, double strokeThickness)
        {
            var e = new Ellipse
            {
                Width  = radiusPx * 2,
                Height = radiusPx * 2,
                Fill   = Brushes.Transparent,
                Stroke = stroke,
                StrokeThickness = strokeThickness,
                StrokeDashArray = new DoubleCollection([4, 3])
            };
            Canvas.SetLeft(e, cx - radiusPx);
            Canvas.SetTop(e, cy - radiusPx);
            MapCanvas.Children.Add(e);
        }

        private void DrawRect(double left, double top, double width, double height,
                               Brush fill, Brush stroke, double strokeThickness)
        {
            var r = new Rectangle
            {
                Width  = width,
                Height = height,
                Fill   = fill,
                Stroke = stroke,
                StrokeThickness = strokeThickness
            };
            Canvas.SetLeft(r, left);
            Canvas.SetTop(r, top);
            MapCanvas.Children.Add(r);
        }

        private void DrawDot(double cx, double cy, double radius, Brush fill)
        {
            var e = new Ellipse { Width = radius * 2, Height = radius * 2, Fill = fill };
            Canvas.SetLeft(e, cx - radius);
            Canvas.SetTop(e, cy - radius);
            MapCanvas.Children.Add(e);
        }

        private void DrawLegend(List<IntelMarkSndsData> markDataList, double canvasW, double canvasH)
        {
            double x = canvasW - 160;
            double y = 10;
            int idx = 0;
            foreach (var markData in markDataList)
            {
                if (string.IsNullOrEmpty(markData.MarkType)) continue;
                Brush brush = MarkBrushes[idx % MarkBrushes.Length];
                idx++;

                var dot = new Ellipse { Width = 10, Height = 10, Fill = brush };
                Canvas.SetLeft(dot, x);
                Canvas.SetTop(dot, y + 3);
                MapCanvas.Children.Add(dot);

                var lbl = new TextBlock
                {
                    Text       = markData.MarkType,
                    FontSize   = 11,
                    Foreground = Brushes.Black
                };
                Canvas.SetLeft(lbl, x + 14);
                Canvas.SetTop(lbl, y);
                MapCanvas.Children.Add(lbl);

                y += 18;
            }
        }

        private void MapCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_lastRenderState != null)
                DrawFromState(_lastRenderState);
        }

        private sealed record RenderState(
            List<List<(double X, double Y)>> ScatteredPositions,
            List<IntelMarkSndsData> MarkDataList,
            double FieldWidthMm,
            double FieldHeightMm,
            double EdgeClearanceMm,
            double GridShiftX,
            double GridShiftY,
            List<(double X, double Y)>? ValidFields);
    }
}
