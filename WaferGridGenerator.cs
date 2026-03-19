namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Generates all valid field center positions for a 300mm wafer given
    /// field geometry from SNDS data and an edge clearance constraint.
    /// </summary>
    public static class WaferGridGenerator
    {
        private const double WaferRadiusMm = 150.0;

        /// <summary>
        /// Returns field centers (X, Y) in mm for an explicit set of shot map coordinates
        /// (integer grid indices from the SNDS XML), filtered by edge clearance.
        /// When edgeClearanceMm is zero or negative, no radius filtering is applied.
        /// </summary>
        public static List<(double X, double Y)> GetValidFieldCenters(
            GeneralSndsData sndsData, double edgeClearanceMm,
            IEnumerable<(int Col, int Row)> shotMapCoords)
        {
            double usableRadius = WaferRadiusMm - edgeClearanceMm;
            double fieldW = sndsData.FieldWidth;
            double fieldH = sndsData.FieldHeight;
            double shiftX = sndsData.GridShiftX;
            double shiftY = sndsData.GridShiftY;

            var centers = new List<(double X, double Y)>();
            var normalizedCoords = NormalizeShotMapCoordinates(
                shotMapCoords, sndsData.NumFieldCols, sndsData.NumFieldRows);

            foreach (var (col, row) in normalizedCoords)
            {
                double cx = shiftX + col * fieldW;
                double cy = shiftY + row * fieldH;
                if (edgeClearanceMm <= 0 || cx * cx + cy * cy <= usableRadius * usableRadius)
                    centers.Add((cx, cy));
            }
            return centers;
        }

        /// <summary>
        /// Returns all field centers (X, Y) in mm whose centers fall within
        /// (WaferRadius - edgeClearanceMm) from the wafer origin.
        /// </summary>
        public static List<(double X, double Y)> GetValidFieldCenters(
            GeneralSndsData sndsData, double edgeClearanceMm)
        {
            double usableRadius = WaferRadiusMm - edgeClearanceMm;
            double fieldW = sndsData.FieldWidth;
            double fieldH = sndsData.FieldHeight;
            double shiftX = sndsData.GridShiftX;
            double shiftY = sndsData.GridShiftY;

            int iMax = (int)Math.Ceiling(WaferRadiusMm / fieldW) + 1;
            int jMax = (int)Math.Ceiling(WaferRadiusMm / fieldH) + 1;

            var centers = new List<(double X, double Y)>();

            for (int i = -iMax; i <= iMax; i++)
            {
                for (int j = -jMax; j <= jMax; j++)
                {
                    double cx = shiftX + i * fieldW;
                    double cy = shiftY + j * fieldH;
                    if (cx * cx + cy * cy <= usableRadius * usableRadius)
                        centers.Add((cx, cy));
                }
            }

            return centers;
        }

        private static List<(int Col, int Row)> NormalizeShotMapCoordinates(
            IEnumerable<(int Col, int Row)> shotMapCoords,
            int numFieldCols,
            int numFieldRows)
        {
            var coords = shotMapCoords.ToList();
            if (coords.Count == 0) return coords;
            if (numFieldCols <= 0 || numFieldRows <= 0) return coords;

            int colDelta = ComputeAxisNormalizationDelta(
                coords.Select(c => c.Col),
                numFieldCols,
                isXAxis: true);

            int rowDelta = ComputeAxisNormalizationDelta(
                coords.Select(c => c.Row),
                numFieldRows,
                isXAxis: false);

            if (colDelta == 0 && rowDelta == 0) return coords;
            return coords.Select(c => (c.Col - colDelta, c.Row - rowDelta)).ToList();
        }

        private static int ComputeAxisNormalizationDelta(
            IEnumerable<int> values,
            int fieldCount,
            bool isXAxis)
        {
            var axisValues = values.ToList();
            if (axisValues.Count == 0) return 0;
            if (fieldCount <= 0) return 0;

            double observedCenter = (axisValues.Min() + axisValues.Max()) / 2.0;
            double expectedCenter = GetExpectedAxisCenterIndex(fieldCount, isXAxis);
            double rawCenterDelta = observedCenter - expectedCenter;
            int centerDelta = (int)Math.Round(rawCenterDelta);
            double centerError = Math.Abs(rawCenterDelta - centerDelta);

            // Normalize only when the observed center is very close to an integer shift.
            return centerError <= 0.25 ? centerDelta : 0;
        }

        private static double GetExpectedAxisCenterIndex(int fieldCount, bool isXAxis)
        {
            if (fieldCount % 2 != 0) return 0.0;
            return isXAxis ? 0.5 : -0.5;
        }
    }
}
