namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Predicted nMU (non-correctable Mark Uniformity) statistics for a sampling scheme.
    /// Values are normalized prediction standard deviations (multiply by measurement σ for nm).
    /// nMU(x) = √(φ(x)ᵀ (ΦᵀΦ)⁻¹ φ(x)) — a measure of model prediction uncertainty at each field.
    /// </summary>
    public record SamplingStatistics
    {
        /// <summary>Maximum nMU across all valid fields on the wafer (worst-case uncertainty).</summary>
        public double MaxNmu { get; init; }

        /// <summary>Mean nMU across all valid fields on the wafer.</summary>
        public double MeanNmu { get; init; }

        /// <summary>RMS nMU across all valid fields on the wafer.</summary>
        public double RmsNmu { get; init; }

        /// <summary>Maximum leverage (nMU) among selected fields.</summary>
        public double SelectedMaxNmu { get; init; }

        /// <summary>Mean leverage (nMU) among selected fields.</summary>
        public double SelectedMeanNmu { get; init; }

        /// <summary>nMU value at each valid field position (same order as validFields list).</summary>
        public double[] PerFieldNmu { get; init; } = [];
    }

    /// <summary>
    /// A single mark selected by farthest-point sampling, tracking its origin field and slot.
    /// </summary>
    public record struct ScatteredMark(int FieldIndex, int SlotIndex, double WaferX, double WaferY);

    /// <summary>
    /// Selects a subset of N field centers from the full valid-field grid,
    /// optimized for fitting the polynomial alignment model.
    /// </summary>
    public static class SamplingOptimizer
    {
        // ─────────────────────────────────────────────────────────────────────
        // Public entry point
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Returns the selected field centers (X, Y) in mm.
        /// Throws if fewer valid fields exist than the requested count.
        /// </summary>
        public static List<(double X, double Y)> SelectFields(
            List<(double X, double Y)> validFields,
            WaferSamplingParameters parameters)
        {
            int nFields = parameters.NumFields;

            if (validFields.Count == 0)
                throw new InvalidOperationException("No valid fields found within the specified edge clearance.");
            if (nFields < parameters.MinFieldsRequired)
                throw new InvalidOperationException(
                    $"Requested {nFields} fields but the {parameters.InterfieldModel} model requires at least " +
                    $"{parameters.MinFieldsRequired}. Increase total sampling points.");
            if (nFields > validFields.Count)
                throw new InvalidOperationException(
                    $"Requested {nFields} fields but only {validFields.Count} valid fields exist " +
                    $"within the edge clearance zone.");

            // Legacy entry point — always uses D-Optimal with Geometric seed.
            // The primary path now goes through GeneticSamplingOptimizer.Optimize().
            return SelectDOptimal(validFields, parameters);
        }

        // ─────────────────────────────────────────────────────────────────────
        // nMU statistics
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Computes predicted nMU (non-correctable Mark Uniformity) statistics.
        /// For each field position, nMU = √(φᵀ(ΦᵀΦ)⁻¹φ) where Φ is built from
        /// the selected fields. This is the normalized prediction standard deviation
        /// — multiply by measurement noise σ to get nMU in nm.
        /// </summary>
        public static SamplingStatistics ComputeNmuStatistics(
            List<(double X, double Y)> validFields,
            List<(double X, double Y)> selectedFields,
            WaferSamplingParameters parameters)
        {
            int p = parameters.NumBasisPerDirection;
            var selectedSet = new HashSet<(double X, double Y)>(selectedFields);

            // Build model matrix for selected fields and compute (Φ_sel'Φ_sel)⁻¹
            double[][] phiSel = BuildModelMatrix(selectedFields, parameters);
            double[,] inv = BuildInverseFromRows(phiSel, p);

            // Evaluate nMU at every valid field position
            double[] perFieldNmu = new double[validFields.Count];
            double sumNmu = 0, sumNmu2 = 0;
            double maxNmu = 0;
            double selMaxNmu = 0, selSumNmu = 0;
            int selCount = 0;

            for (int i = 0; i < validFields.Count; i++)
            {
                double[] phi_i = EvaluateBasis(validFields[i], parameters);
                double variance = VecMatVec(phi_i, inv, p);
                double nmu = Math.Sqrt(Math.Max(0, variance));
                perFieldNmu[i] = nmu;

                sumNmu += nmu;
                sumNmu2 += nmu * nmu;
                if (nmu > maxNmu) maxNmu = nmu;

                if (selectedSet.Contains(validFields[i]))
                {
                    if (nmu > selMaxNmu) selMaxNmu = nmu;
                    selSumNmu += nmu;
                    selCount++;
                }
            }

            int n = validFields.Count;
            return new SamplingStatistics
            {
                MaxNmu          = maxNmu,
                MeanNmu         = n > 0 ? sumNmu / n : 0,
                RmsNmu          = n > 0 ? Math.Sqrt(sumNmu2 / n) : 0,
                SelectedMaxNmu  = selMaxNmu,
                SelectedMeanNmu = selCount > 0 ? selSumNmu / selCount : 0,
                PerFieldNmu     = perFieldNmu
            };
        }

        private static double[] EvaluateBasis((double X, double Y) field, WaferSamplingParameters parameters)
        {
            int p = parameters.NumBasisPerDirection;
            int order = parameters.PolynomialOrder;
            return parameters.PolynomialBasis == PolynomialBasis.Zernike
                ? ZernikePolynomials.Evaluate(field.X, field.Y, p)[..p]
                : CartesianPolynomials.Monomials(field.X / 150.0, field.Y / 150.0, order);
        }

        /// <summary>Evaluates the polynomial basis at an arbitrary wafer position.</summary>
        internal static double[] EvaluateBasisAt(double x, double y, WaferSamplingParameters parameters)
            => EvaluateBasis((x, y), parameters);

        /// <summary>Computes vᵀ M v for a p-dimensional vector and p×p matrix.</summary>
        internal static double VecMatVecPublic(double[] v, double[,] m, int p) => VecMatVec(v, m, p);

        /// <summary>Gauss-Jordan inversion for small p×p matrices.</summary>
        internal static double[,] InvertMatrix(double[,] a, int p) => MatInvert(a, p);

        private static double[,] BuildInverseFromRows(double[][] phi, int p)
        {
            double[,] xtx = new double[p, p];
            double reg = 1e-9;
            for (int i = 0; i < p; i++) xtx[i, i] = reg;
            foreach (var row in phi)
                for (int a = 0; a < p; a++)
                    for (int b = 0; b < p; b++)
                        xtx[a, b] += row[a] * row[b];
            return MatInvert(xtx, p);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Geometric (Stratified Radial) algorithm
        // ─────────────────────────────────────────────────────────────────────

        private static List<(double X, double Y)> SelectGeometric(
            List<(double X, double Y)> validFields, int nFields)
        {
            // Determine ring structure: sqrt(N) rings × sqrt(N) sectors ≈ N zones
            int nRings = Math.Max(1, (int)Math.Round(Math.Sqrt(nFields * 0.6)));
            int nSectors = Math.Max(1, (int)Math.Ceiling((double)nFields / nRings));

            double maxR = validFields.Max(f => Math.Sqrt(f.X * f.X + f.Y * f.Y));
            if (maxR < 1e-9) maxR = 1;

            var selected = new List<(double X, double Y)>();
            var used = new HashSet<int>();

            for (int ri = 0; ri < nRings && selected.Count < nFields; ri++)
            {
                double rInner = maxR * ri / nRings;
                double rOuter = maxR * (ri + 1) / nRings;

                for (int si = 0; si < nSectors && selected.Count < nFields; si++)
                {
                    double angCenter = 2 * Math.PI * si / nSectors;
                    double targetX = (rInner + rOuter) / 2 * Math.Cos(angCenter);
                    double targetY = (rInner + rOuter) / 2 * Math.Sin(angCenter);

                    // Find closest unused field to zone center
                    int best = -1;
                    double bestDist = double.MaxValue;
                    for (int k = 0; k < validFields.Count; k++)
                    {
                        if (used.Contains(k)) continue;
                        double r = Math.Sqrt(validFields[k].X * validFields[k].X +
                                             validFields[k].Y * validFields[k].Y);
                        if (r < rInner || r > rOuter) continue;
                        double dx = validFields[k].X - targetX;
                        double dy = validFields[k].Y - targetY;
                        double dist = dx * dx + dy * dy;
                        if (dist < bestDist) { bestDist = dist; best = k; }
                    }

                    // Fallback: any unused field
                    if (best == -1)
                    {
                        for (int k = 0; k < validFields.Count; k++)
                        {
                            if (used.Contains(k)) continue;
                            double dx = validFields[k].X - targetX;
                            double dy = validFields[k].Y - targetY;
                            double dist = dx * dx + dy * dy;
                            if (dist < bestDist) { bestDist = dist; best = k; }
                        }
                    }

                    if (best >= 0)
                    {
                        used.Add(best);
                        selected.Add(validFields[best]);
                    }
                }
            }

            // Fill remaining slots with closest unselected fields to wafer center
            if (selected.Count < nFields)
            {
                var remaining = validFields
                    .Select((f, k) => (f, k))
                    .Where(t => !used.Contains(t.k))
                    .OrderBy(t => t.f.X * t.f.X + t.f.Y * t.f.Y)
                    .ToList();
                foreach (var (f, k) in remaining)
                {
                    if (selected.Count >= nFields) break;
                    selected.Add(f);
                    used.Add(k);
                }
            }

            return selected;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Balanced random mark assignment
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// For a mark type with <paramref name="numSlots"/> unique intrafield positions
        /// and <paramref name="numFields"/> selected field locations, returns an assignment
        /// array where assignment[fieldIdx] gives the slot index (0-based) for that field.
        ///
        /// The array is balanced: each slot appears either floor(N/k) or ceil(N/k) times,
        /// then Fisher-Yates shuffled so there is no spatial correlation between field order
        /// and which mark position is used.
        /// </summary>
        public static int[] GenerateBalancedRandomAssignment(int numFields, int numSlots)
        {
            if (numSlots <= 1) return new int[numFields]; // all zeros — only one option

            var rng = Random.Shared;
            var assignment = new int[numFields];
            for (int i = 0; i < numFields; i++)
                assignment[i] = i % numSlots;

            // Fisher-Yates shuffle
            for (int i = numFields - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                (assignment[i], assignment[j]) = (assignment[j], assignment[i]);
            }

            return assignment;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Farthest-point scattered mark selection
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// From all possible mark positions (field center + intrafield offset) that lie
        /// within the usable wafer radius, selects <paramref name="count"/> positions
        /// using farthest-point (greedy maximin) sampling for uniform spatial coverage.
        /// </summary>
        public static List<ScatteredMark> SelectScatteredMarks(
            List<(double X, double Y)> allFields,
            List<(double ifX, double ifY)> intrafieldPositions,
            int count,
            double usableRadius)
        {
            // Build all candidate positions
            var candidates = new List<ScatteredMark>();
            double r2 = usableRadius * usableRadius;

            for (int fi = 0; fi < allFields.Count; fi++)
            {
                var (fx, fy) = allFields[fi];
                for (int si = 0; si < intrafieldPositions.Count; si++)
                {
                    var (ifx, ify) = intrafieldPositions[si];
                    double wx = fx + ifx;
                    double wy = fy + ify;
                    if (wx * wx + wy * wy <= r2)
                        candidates.Add(new ScatteredMark(fi, si, wx, wy));
                }
            }

            if (candidates.Count <= count)
                return candidates;

            // Farthest-point greedy: start with the point nearest to the origin
            var selected = new List<ScatteredMark>(count);
            var used = new bool[candidates.Count];

            int seedIdx = 0;
            double minSeedDist = double.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                double d2 = candidates[i].WaferX * candidates[i].WaferX
                          + candidates[i].WaferY * candidates[i].WaferY;
                if (d2 < minSeedDist) { minSeedDist = d2; seedIdx = i; }
            }
            selected.Add(candidates[seedIdx]);
            used[seedIdx] = true;

            // Track min squared-distance from each candidate to the nearest selected point
            var minDist2 = new double[candidates.Count];
            for (int i = 0; i < candidates.Count; i++)
            {
                double dx = candidates[i].WaferX - candidates[seedIdx].WaferX;
                double dy = candidates[i].WaferY - candidates[seedIdx].WaferY;
                minDist2[i] = dx * dx + dy * dy;
            }

            while (selected.Count < count)
            {
                // Pick the candidate farthest from all selected points
                int bestIdx = -1;
                double bestDist = -1;
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (used[i]) continue;
                    if (minDist2[i] > bestDist)
                    {
                        bestDist = minDist2[i];
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                selected.Add(candidates[bestIdx]);
                used[bestIdx] = true;

                // Update minimum distances
                var newPt = candidates[bestIdx];
                for (int i = 0; i < candidates.Count; i++)
                {
                    if (used[i]) continue;
                    double dx = candidates[i].WaferX - newPt.WaferX;
                    double dy = candidates[i].WaferY - newPt.WaferY;
                    double d2New = dx * dx + dy * dy;
                    if (d2New < minDist2[i]) minDist2[i] = d2New;
                }
            }

            return selected;
        }

        // ─────────────────────────────────────────────────────────────────────
        // D-Optimal (Fedorov Exchange) algorithm
        // ─────────────────────────────────────────────────────────────────────

        private static List<(double X, double Y)> SelectDOptimal(
            List<(double X, double Y)> validFields,
            WaferSamplingParameters parameters)
        {
            int n = validFields.Count;
            int nFields = parameters.NumFields;
            int p = parameters.NumBasisPerDirection; // basis terms per direction

            // Build model matrix Φ (n × p) — use single-direction basis for conditioning
            double[][] phi = BuildModelMatrix(validFields, parameters);

            // Initialize from geometric (spatially-uniform) distribution rather than
            // purely greedy D-Optimal, so Fedorov exchange refines toward a design that
            // is both statistically optimal AND visually well-spread (less ring-like).
            var geoFields = SelectGeometric(validFields, nFields);
            var selectedIdx = geoFields
                .Select(g =>
                {
                    int best = 0;
                    double bestD2 = double.MaxValue;
                    for (int i = 0; i < n; i++)
                    {
                        double dx = validFields[i].X - g.X, dy = validFields[i].Y - g.Y;
                        double d2 = dx * dx + dy * dy;
                        if (d2 < bestD2) { bestD2 = d2; best = i; }
                    }
                    return best;
                })
                .Distinct()
                .Take(nFields)
                .ToList();

            // Pad with greedy if Distinct reduced the count (rare)
            if (selectedIdx.Count < nFields)
            {
                var greedyExtra = GreedyInit(phi, n, p, nFields);
                foreach (int idx in greedyExtra)
                {
                    if (selectedIdx.Count >= nFields) break;
                    if (!selectedIdx.Contains(idx)) selectedIdx.Add(idx);
                }
            }

            // Fedorov exchange refinement
            FedorovExchange(phi, selectedIdx, n, p);

            return selectedIdx.Select(i => validFields[i]).ToList();
        }

        private static double[][] BuildModelMatrix(
            List<(double X, double Y)> fields,
            WaferSamplingParameters parameters)
        {
            int p = parameters.NumBasisPerDirection;
            int order = parameters.PolynomialOrder;
            int n = fields.Count;

            double[][] phi = new double[n][];
            for (int i = 0; i < n; i++)
            {
                double[] row = parameters.PolynomialBasis == PolynomialBasis.Zernike
                    ? ZernikePolynomials.Evaluate(fields[i].X, fields[i].Y, p)[..p]
                    : CartesianPolynomials.Monomials(
                        fields[i].X / 150.0, fields[i].Y / 150.0, order);
                phi[i] = row;
            }
            return phi;
        }

        /// <summary>
        /// Greedy forward selection: at each step add the candidate field
        /// that maximally increases log-det(Φ'Φ).
        /// </summary>
        private static List<int> GreedyInit(double[][] phi, int n, int p, int nFields)
        {
            var selected = new List<int>(nFields);
            var remaining = Enumerable.Range(0, n).ToList();

            // Φ'Φ accumulator (p×p)
            double[,] xtx = new double[p, p];
            // Regularization to handle zero matrix at start
            double reg = 1e-6;
            for (int i = 0; i < p; i++) xtx[i, i] = reg;

            double[,] inv = MatInvert(xtx, p);

            for (int step = 0; step < nFields; step++)
            {
                double bestDelta = double.NegativeInfinity;
                int bestIdx = remaining[0];

                foreach (int k in remaining)
                {
                    // delta = log(1 + φ_k' * inv * φ_k)  (determinant lemma increment)
                    double val = 1.0 + VecMatVec(phi[k], inv, p);
                    double delta = Math.Log(val);
                    if (delta > bestDelta) { bestDelta = delta; bestIdx = k; }
                }

                selected.Add(bestIdx);
                remaining.Remove(bestIdx);

                // Rank-1 update: inv -= (inv φ φ' inv) / (1 + φ' inv φ)
                RankOneUpdate(inv, phi[bestIdx], p, add: true);
                // Update XtX
                for (int a = 0; a < p; a++)
                    for (int b = 0; b < p; b++)
                        xtx[a, b] += phi[bestIdx][a] * phi[bestIdx][b];
            }

            return selected;
        }

        /// <summary>
        /// Fedorov exchange: repeatedly try swapping each selected field with each
        /// unselected field; accept swaps that improve log-det. Stops when stable.
        /// </summary>
        private static void FedorovExchange(double[][] phi, List<int> selected, int n, int p)
        {
            var selectedSet = new HashSet<int>(selected);
            var unselected = Enumerable.Range(0, n).Where(i => !selectedSet.Contains(i)).ToList();

            // Build (Φ_sel' Φ_sel)^{-1}
            double[,] inv = BuildInverse(phi, selected, p);

            bool improved = true;
            int maxIter = 50;
            while (improved && maxIter-- > 0)
            {
                improved = false;
                for (int si = 0; si < selected.Count; si++)
                {
                    int s = selected[si];
                    double[] phis = phi[s];

                    // Remove s: inv_minus = inv updated by removing row s
                    double[,] invMinus = RankOneRemove(inv, phis, p);
                    double denom_s = 1.0 + VecMatVec(phis, inv, p);

                    for (int ci = 0; ci < unselected.Count; ci++)
                    {
                        int c = unselected[ci];
                        double[] phic = phi[c];

                        // Δ = log[(1 + φ_c' inv_minus φ_c) / (1 + φ_s' inv φ_s - 1)]
                        // Simplified: accept if φ_c' inv_minus φ_c > φ_s' inv_minus φ_s
                        double q_c = VecMatVec(phic, invMinus, p);
                        double q_s = VecMatVec(phis, invMinus, p);
                        if (q_c > q_s + 1e-9)
                        {
                            // Apply swap
                            inv = RankOneAdd(invMinus, phic, p);
                            selected[si] = c;
                            unselected[ci] = s;
                            improved = true;
                            break;
                        }
                    }
                    if (improved) break; // restart outer loop after any swap
                }
            }
        }

        // ─────────────────────────────────────────────────────────────────────
        // Matrix helpers (small p×p matrices, p ≤ ~21)
        // ─────────────────────────────────────────────────────────────────────

        private static double[,] BuildInverse(double[][] phi, List<int> selected, int p)
        {
            double[,] xtx = new double[p, p];
            double reg = 1e-9;
            for (int i = 0; i < p; i++) xtx[i, i] = reg;
            foreach (int idx in selected)
                for (int a = 0; a < p; a++)
                    for (int b = 0; b < p; b++)
                        xtx[a, b] += phi[idx][a] * phi[idx][b];
            return MatInvert(xtx, p);
        }

        private static double[,] RankOneAdd(double[,] inv, double[] v, int p)
        {
            double scale = 1.0 / (1.0 + VecMatVec(v, inv, p));
            double[] w = MatVec(inv, v, p);
            double[,] result = (double[,])inv.Clone();
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    result[a, b] -= scale * w[a] * w[b];
            return result;
        }

        private static double[,] RankOneRemove(double[,] inv, double[] v, int p)
        {
            double scale = -1.0 / (1.0 - VecMatVec(v, inv, p));
            double[] w = MatVec(inv, v, p);
            double[,] result = (double[,])inv.Clone();
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    result[a, b] -= scale * w[a] * w[b];
            return result;
        }

        private static void RankOneUpdate(double[,] inv, double[] v, int p, bool add)
        {
            double q = VecMatVec(v, inv, p);
            double scale = add ? 1.0 / (1.0 + q) : -1.0 / (1.0 - q);
            double[] w = MatVec(inv, v, p);
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    inv[a, b] -= scale * w[a] * w[b];
        }

        private static double VecMatVec(double[] v, double[,] m, int p)
        {
            double result = 0;
            for (int a = 0; a < p; a++)
            {
                double t = 0;
                for (int b = 0; b < p; b++) t += m[a, b] * v[b];
                result += v[a] * t;
            }
            return result;
        }

        private static double[] MatVec(double[,] m, double[] v, int p)
        {
            double[] result = new double[p];
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    result[a] += m[a, b] * v[b];
            return result;
        }

        /// <summary>Gauss-Jordan matrix inversion for small p×p matrices.</summary>
        private static double[,] MatInvert(double[,] a, int p)
        {
            double[,] m = (double[,])a.Clone();
            double[,] inv = new double[p, p];
            for (int i = 0; i < p; i++) inv[i, i] = 1;

            for (int col = 0; col < p; col++)
            {
                // Partial pivot
                int pivot = col;
                for (int row = col + 1; row < p; row++)
                    if (Math.Abs(m[row, col]) > Math.Abs(m[pivot, col]))
                        pivot = row;

                // Swap rows
                for (int k = 0; k < p; k++)
                {
                    (m[col, k], m[pivot, k]) = (m[pivot, k], m[col, k]);
                    (inv[col, k], inv[pivot, k]) = (inv[pivot, k], inv[col, k]);
                }

                double diag = m[col, col];
                if (Math.Abs(diag) < 1e-14)
                    throw new InvalidOperationException(
                        "Model matrix is singular — increase sampling points or reduce model order.");

                for (int k = 0; k < p; k++) { m[col, k] /= diag; inv[col, k] /= diag; }

                for (int row = 0; row < p; row++)
                {
                    if (row == col) continue;
                    double factor = m[row, col];
                    for (int k = 0; k < p; k++)
                    {
                        m[row, k]   -= factor * m[col, k];
                        inv[row, k] -= factor * inv[col, k];
                    }
                }
            }
            return inv;
        }
    }
}
