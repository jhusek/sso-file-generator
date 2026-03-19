namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Space-Filling Optimized Sampling (SFOS) for alignment sampling schemes.
    ///
    /// Algorithm:
    /// 1. Farthest-point initialization from the wafer edge → guarantees uniform
    ///    spatial coverage across the entire wafer (Poisson-disk-like pattern).
    /// 2. Constrained Fedorov exchange refinement → improves nMU by swapping each
    ///    mark with nearby candidates (within a swap radius), preserving the overall
    ///    distribution while optimizing for the selected polynomial model.
    ///
    /// Different models (6-PAR through HOWA5) produce different mark selections
    /// because the Fedorov exchange uses model-specific polynomial basis functions
    /// to evaluate which local swaps improve the information matrix.
    ///
    /// Performance: O(count × neighbors × p²) per refinement pass, typically &lt;1 second.
    /// </summary>
    public static class GeneticSamplingOptimizer
    {
        /// <summary>
        /// Selects mark positions optimized for the given polynomial model
        /// while maintaining uniform spatial distribution across the wafer.
        /// </summary>
        public static List<ScatteredMark> Optimize(
            List<(double X, double Y)> allFields,
            List<(double ifX, double ifY)> intrafieldPositions,
            int count,
            double usableRadius,
            WaferSamplingParameters parameters,
            List<(double X, double Y)> nmuPopulation)
        {
            if (count < parameters.MinFieldsRequired)
                throw new InvalidOperationException(
                    $"Requested {count} marks but the {parameters.InterfieldModel} model requires " +
                    $"at least {parameters.MinFieldsRequired}.");

            // Build candidate pool: all (field × slot) within usable radius
            var candidates = BuildCandidatePool(allFields, intrafieldPositions, usableRadius);
            if (candidates.Count <= count)
                return candidates;

            int p = parameters.NumBasisPerDirection;

            // Pre-compute basis vectors for all candidates
            double[][] candidateBasis = new double[candidates.Count][];
            for (int i = 0; i < candidates.Count; i++)
                candidateBasis[i] = SamplingOptimizer.EvaluateBasisAt(
                    candidates[i].WaferX, candidates[i].WaferY, parameters);

            // ── Phase 1: Farthest-point from edge (uniform spatial coverage) ──
            int[] selected = FarthestPointFromEdge(candidates, count);

            // ── Phase 2: Compute swap radius (median NN distance × fraction) ──
            // The swap radius controls how far marks can move during refinement.
            // Larger fraction = more freedom to optimize nMU but risk distribution.
            double swapRadiusFraction = parameters.InterfieldModel switch
            {
                InterfieldModel.SixPar => 0.6,
                InterfieldModel.Howa2  => 0.7,
                InterfieldModel.Howa3  => 0.8,
                InterfieldModel.Howa4  => 0.9,
                InterfieldModel.Howa5  => 1.0,
                _                      => 0.8
            };
            double medianNNDist = ComputeMedianNNDistance(candidates, selected);
            double swapRadius = medianNNDist * swapRadiusFraction;

            // ── Phase 3: Build neighbor lists for fast lookup ──
            var neighbors = BuildNeighborLists(candidates, selected, swapRadius);

            // ── Phase 4: Constrained Fedorov exchange refinement ──
            selected = ConstrainedFedorovExchange(
                selected, candidateBasis, candidates, neighbors, p,
                parameters.SpreadWeight, medianNNDist);

            return selected.Select(i => candidates[i]).ToList();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Candidate pool
        // ─────────────────────────────────────────────────────────────────────

        private static List<ScatteredMark> BuildCandidatePool(
            List<(double X, double Y)> allFields,
            List<(double ifX, double ifY)> intrafieldPositions,
            double usableRadius)
        {
            var candidates = new List<ScatteredMark>();
            double r2 = usableRadius * usableRadius;

            for (int fi = 0; fi < allFields.Count; fi++)
            {
                var (fx, fy) = allFields[fi];
                for (int si = 0; si < intrafieldPositions.Count; si++)
                {
                    var (ifx, ify) = intrafieldPositions[si];
                    double wx = fx + ifx, wy = fy + ify;
                    if (wx * wx + wy * wy <= r2)
                        candidates.Add(new ScatteredMark(fi, si, wx, wy));
                }
            }
            return candidates;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Phase 1: Farthest-point initialization from edge
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Selects count marks using farthest-point (maximin) sampling,
        /// starting from the outermost candidate. Produces a Poisson-disk-like
        /// pattern with marks spread uniformly across the entire wafer.
        /// </summary>
        private static int[] FarthestPointFromEdge(
            List<ScatteredMark> candidates, int count)
        {
            int n = candidates.Count;
            var selected = new List<int>(count);
            var used = new bool[n];

            // Start from the outermost candidate (max radius)
            int seedIdx = 0;
            double maxDist = -1;
            for (int i = 0; i < n; i++)
            {
                double d2 = candidates[i].WaferX * candidates[i].WaferX
                          + candidates[i].WaferY * candidates[i].WaferY;
                if (d2 > maxDist) { maxDist = d2; seedIdx = i; }
            }
            selected.Add(seedIdx);
            used[seedIdx] = true;

            // Track min squared-distance from each candidate to nearest selected
            var minDist2 = new double[n];
            for (int i = 0; i < n; i++)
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
                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;
                    if (minDist2[i] > bestDist)
                    {
                        bestDist = minDist2[i];
                        bestIdx = i;
                    }
                }
                if (bestIdx < 0) break;

                selected.Add(bestIdx);
                used[bestIdx] = true;

                // Update minimum distances
                var newPt = candidates[bestIdx];
                for (int i = 0; i < n; i++)
                {
                    if (used[i]) continue;
                    double dx = candidates[i].WaferX - newPt.WaferX;
                    double dy = candidates[i].WaferY - newPt.WaferY;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < minDist2[i]) minDist2[i] = d2;
                }
            }

            return selected.ToArray();
        }

        // ─────────────────────────────────────────────────────────────────────
        // Phase 2: Compute swap radius
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Computes the median nearest-neighbor distance among selected marks.
        /// Used to set the swap radius for constrained refinement.
        /// </summary>
        private static double ComputeMedianNNDistance(
            List<ScatteredMark> candidates, int[] selected)
        {
            int n = selected.Length;
            if (n < 2) return 50.0; // fallback

            double[] nnDists = new double[n];
            for (int i = 0; i < n; i++)
            {
                double minD2 = double.MaxValue;
                var ci = candidates[selected[i]];
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    var cj = candidates[selected[j]];
                    double dx = ci.WaferX - cj.WaferX;
                    double dy = ci.WaferY - cj.WaferY;
                    double d2 = dx * dx + dy * dy;
                    if (d2 < minD2) minD2 = d2;
                }
                nnDists[i] = Math.Sqrt(minD2);
            }

            Array.Sort(nnDists);
            return nnDists[n / 2]; // median
        }

        // ─────────────────────────────────────────────────────────────────────
        // Phase 3: Build neighbor lists
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// For each selected mark, finds all unselected candidates within swapRadius.
        /// These are the only candidates considered during Fedorov refinement,
        /// which preserves the overall spatial distribution.
        /// </summary>
        private static List<int>[] BuildNeighborLists(
            List<ScatteredMark> candidates, int[] selected, double swapRadius)
        {
            var selectedSet = new HashSet<int>(selected);
            double r2 = swapRadius * swapRadius;
            var neighbors = new List<int>[selected.Length];

            for (int si = 0; si < selected.Length; si++)
            {
                neighbors[si] = new List<int>();
                var s = candidates[selected[si]];

                for (int ci = 0; ci < candidates.Count; ci++)
                {
                    if (selectedSet.Contains(ci)) continue;
                    var c = candidates[ci];
                    double dx = s.WaferX - c.WaferX;
                    double dy = s.WaferY - c.WaferY;
                    if (dx * dx + dy * dy <= r2)
                        neighbors[si].Add(ci);
                }
            }

            return neighbors;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Phase 4: Constrained Fedorov exchange (rank-1 updates)
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>
        /// Refines the mark selection by swapping each selected mark with its
        /// best nearby candidate (within the pre-computed neighbor list).
        /// Uses rank-1 matrix updates so each swap evaluation is O(p²).
        /// Preserves spatial distribution because swaps are distance-constrained.
        ///
        /// The swap score blends leverage (nMU optimization) with a spread bonus
        /// (distance to nearest remaining neighbor), controlled by spreadWeight:
        ///   score = qC + spreadWeight * (minDistToNeighbors / medianNNDist)
        /// This allows candidates that are slightly sub-optimal in leverage but
        /// significantly better distributed to win the swap, reducing clustering.
        /// </summary>
        private static int[] ConstrainedFedorovExchange(
            int[] selected,
            double[][] candidateBasis,
            List<ScatteredMark> candidates,
            List<int>[] neighbors,
            int p,
            double spreadWeight,
            double medianNNDist)
        {
            var result = (int[])selected.Clone();
            var selectedSet = new HashSet<int>(result);

            // Build (ΦᵀΦ)⁻¹ from current selection
            double[,] xtx = new double[p, p];
            for (int i = 0; i < p; i++) xtx[i, i] = 1e-9;
            foreach (int idx in result)
            {
                double[] row = candidateBasis[idx];
                for (int a = 0; a < p; a++)
                    for (int b = 0; b < p; b++)
                        xtx[a, b] += row[a] * row[b];
            }

            double[,] inv;
            try { inv = SamplingOptimizer.InvertMatrix(xtx, p); }
            catch { return result; }

            bool improved = true;
            int maxPasses = 5;
            while (improved && maxPasses-- > 0)
            {
                improved = false;
                for (int si = 0; si < result.Length; si++)
                {
                    int sIdx = result[si];
                    double[] phiS = candidateBasis[sIdx];

                    double qS = VecMatVec(phiS, inv, p);

                    // Spread score for the current mark: its distance to nearest other selected
                    double spreadS = spreadWeight > 0.0
                        ? MinDistToOthers(sIdx, si, result, candidates) / medianNNDist
                        : 0.0;
                    double currentScore = qS + spreadWeight * spreadS;

                    int bestSwap = -1;
                    double bestScore = currentScore;

                    foreach (int ci in neighbors[si])
                    {
                        if (selectedSet.Contains(ci)) continue;
                        double[] phiC = candidateBasis[ci];
                        double qC = VecMatVec(phiC, inv, p);

                        // Spread score for this candidate: its distance to nearest other selected
                        // (the mark at result[si] is being swapped out, so exclude it)
                        double spreadC = spreadWeight > 0.0
                            ? MinDistToOthers(ci, si, result, candidates) / medianNNDist
                            : 0.0;
                        double candidateScore = qC + spreadWeight * spreadC;

                        if (candidateScore > bestScore + 1e-9)
                        {
                            bestScore = candidateScore;
                            bestSwap = ci;
                        }
                    }

                    if (bestSwap >= 0)
                    {
                        selectedSet.Remove(sIdx);
                        selectedSet.Add(bestSwap);
                        result[si] = bestSwap;

                        inv = RankOneRemove(inv, phiS, p);
                        inv = RankOneAdd(inv, candidateBasis[bestSwap], p);
                        improved = true;
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Returns the minimum Euclidean distance from candidate <paramref name="candIdx"/>
        /// to any selected mark in <paramref name="result"/>, excluding the slot
        /// <paramref name="excludeSlot"/> (the mark being swapped out).
        /// </summary>
        private static double MinDistToOthers(
            int candIdx, int excludeSlot, int[] result, List<ScatteredMark> candidates)
        {
            var c = candidates[candIdx];
            double minD2 = double.MaxValue;
            for (int i = 0; i < result.Length; i++)
            {
                if (i == excludeSlot) continue;
                var s = candidates[result[i]];
                double dx = c.WaferX - s.WaferX;
                double dy = c.WaferY - s.WaferY;
                double d2 = dx * dx + dy * dy;
                if (d2 < minD2) minD2 = d2;
            }
            return minD2 == double.MaxValue ? 0.0 : Math.Sqrt(minD2);
        }

        // ─────────────────────────────────────────────────────────────────────
        // Rank-1 matrix updates (Woodbury identity)
        // ─────────────────────────────────────────────────────────────────────

        private static double[,] RankOneAdd(double[,] inv, double[] v, int p)
        {
            double q = VecMatVec(v, inv, p);
            double scale = 1.0 / (1.0 + q);
            double[] w = MatVec(inv, v, p);
            double[,] result = (double[,])inv.Clone();
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    result[a, b] -= scale * w[a] * w[b];
            return result;
        }

        private static double[,] RankOneRemove(double[,] inv, double[] v, int p)
        {
            double q = VecMatVec(v, inv, p);
            double denom = 1.0 - q;
            if (Math.Abs(denom) < 1e-12) return inv;
            double scale = -1.0 / denom;
            double[] w = MatVec(inv, v, p);
            double[,] result = (double[,])inv.Clone();
            for (int a = 0; a < p; a++)
                for (int b = 0; b < p; b++)
                    result[a, b] -= scale * w[a] * w[b];
            return result;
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
    }
}
