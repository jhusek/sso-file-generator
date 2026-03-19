# SSO Sample Plan Optimization Methodology and Algorithm (Code-Exact)

## Scope
This document describes the **actual implemented optimization pipeline** used by the Sampling Scheme generator in this repository (not a theoretical/legacy GA design).

Primary implementation files:
- `SamplingSchemeTab.xaml.cs`
- `GeneticSamplingOptimizer.cs`
- `SamplingOptimizer.cs`
- `WaferSamplingParameters.cs`
- `WaferGridGenerator.cs`
- `CartesianPolynomials.cs`
- `ZernikePolynomials.cs`
- `AlignmentSamplingSchemeXmlWriter.cs`

---

## 1) End-to-End Methodology

### 1.1 Operator inputs (UI)
From `SamplingSchemeTab.xaml` + `BuildParameters()`:
- `EdgeClearanceMm` (default `3.0`)
- `ShotMap` (`FULL`, `Primary`, `Intermediate`)
- `InterfieldModel` (`SixPar`, `Howa2`, `Howa3`, `Howa4`, `Howa5`)
- `PolynomialBasis` (`Cartesian` or `Zernike`)
- `TotalSamplingPoints` (default `80`)
- `SpreadWeight` (slider `0..1`, default `0.3`)
- `RecipeName`

### 1.2 Geometry and candidate populations
In `PreviewButton_Click`:
1. Read SNDS geometric data (`GeneralSndsData.GetGeneralSndsData`):
   - `FieldWidth`, `FieldHeight`, `GridShiftX`, `GridShiftY`
2. Read shot-map coordinates (`GetShotMapCoordinates`) for selected layer.
3. Build:
   - `_allShotMapFields`: all shot-map field centers (no edge-clearance filter)
   - `_allValidFields`: eligible centers filtered by `EdgeClearanceMm`
4. Set `usableRadius = 150.0 - EdgeClearanceMm` (mm).
5. Parse selected strategy marks (`IntelMarkSndsData.GetIntelMarkSndsData` + conversion to ASML mark names).
6. For each mark type, build unique intrafield offsets:
   - `(IntrafieldX, IntrafieldY)` zipped, rounded to 0.1, distinct.
   - Fallback to `(0,0)` if none.

### 1.3 Per-mark independent optimization
For each mark-type position set, call:
`GeneticSamplingOptimizer.Optimize(allValidFields, positions, TotalSamplingPoints, usableRadius, parameters, nmuPopulation)`

Important: optimization is run **independently per mark type**; each type gets `TotalSamplingPoints` selected absolute mark locations.

### 1.4 Diagnostics and output
After optimization:
- Render wafer map with selected `(WaferX, WaferY)` points.
- Compute nMU diagnostics per mark type:
  `SamplingOptimizer.ComputeNmuStatistics(...)`
- On write: serialize selected marks into ASML sampling XML via `BuildAndWriteScattered(...)`.

---

## 2) Core Algorithm Actually Used (`GeneticSamplingOptimizer`)

Although class/UI text says "genetic algorithm", current implementation is a **4-phase deterministic hybrid**:

1. Candidate pool generation  
2. Farthest-point initialization from wafer edge  
3. Neighborhood restriction via swap radius  
4. Constrained Fedorov exchange with rank-1 inverse updates and spread-aware scoring

No population, crossover, or mutation are used in this implementation.

---

## 3) Detailed Algorithm Steps

## Step A - Precondition checks
In `Optimize(...)`:
- If `count < MinFieldsRequired`, throw.
- Build all valid mark candidates:
  - For each field center `(fx, fy)` and each intrafield slot `(ifx, ify)`:
    - `wx = fx + ifx`, `wy = fy + ify`
    - keep if `wx^2 + wy^2 <= usableRadius^2`
- If candidate count `<= count`, return all candidates (no optimization needed).

Output candidate record:
`ScatteredMark(FieldIndex, SlotIndex, WaferX, WaferY)`

## Step B - Basis precomputation
For each candidate `i`, compute basis vector:
`phi_i = SamplingOptimizer.EvaluateBasisAt(WaferX_i, WaferY_i, parameters)`

`p = NumBasisPerDirection` where:
- `SixPar`: 3
- `Howa2`: 6
- `Howa3`: 10
- `Howa4`: 15
- `Howa5`: 21

## Step C - Phase 1 initialization (maximin from edge)
`FarthestPointFromEdge(...)`:
1. Seed = candidate with max radial distance (`max(x^2+y^2)`).
2. Maintain `minDist2[i] = min distance^2 from candidate i to any selected point`.
3. Iteratively select the unselected point with maximum `minDist2`.

Result: Poisson-disk-like spread over wafer extent.

## Step D - Phase 2 swap radius calibration
Compute `medianNNDist` among currently selected marks (nearest-neighbor distances).

Model-based swap radius fraction:
- `SixPar`: 0.6
- `Howa2`: 0.7
- `Howa3`: 0.8
- `Howa4`: 0.9
- `Howa5`: 1.0

`swapRadius = medianNNDist * fraction`

Interpretation: higher-order models permit broader relocation during refinement.

## Step E - Phase 3 local neighborhoods
For each selected slot `si`, build candidate neighbors:
- all unselected candidates within `swapRadius` of current selected mark at slot `si`.

This constrains replacements to local moves and preserves global distribution.

## Step F - Phase 4 constrained Fedorov exchange
Initialize information matrix inverse:

`XTX = sum(phi_sel * phi_sel^T) + 1e-9 * I`
`inv = (XTX)^-1`

Then perform up to 5 passes. For each selected slot `si`:
1. Current selected mark index `sIdx`, basis `phiS`.
2. Compute leverage term:
   - `qS = phiS^T inv phiS`
3. Compute optional spread term:
   - `spreadS = minDistToOtherSelected(sIdx, excluding slot si) / medianNNDist`
4. Current score:
   - `scoreCurrent = qS + SpreadWeight * spreadS`
5. For each neighbor candidate `ci` in neighborhood:
   - `qC = phiC^T inv phiC`
   - `spreadC = minDistToOtherSelected(ci, excluding slot si) / medianNNDist`
   - `scoreCandidate = qC + SpreadWeight * spreadC`
   - accept best candidate if `scoreCandidate > scoreCurrent + 1e-9`
6. If swap accepted:
   - update selected set
   - update inverse with rank-1 remove/add:
     - `inv <- RankOneRemove(inv, phiS)`
     - `inv <- RankOneAdd(inv, phiBest)`

Stop when no swap improves any slot or max passes reached.

### Rank-1 update formulas
Let `q = v^T inv v`, `w = inv v`.

Add row (`XTX + vv^T`):
`inv_new = inv - (w w^T) / (1 + q)`

Remove row (`XTX - vv^T`):
`inv_new = inv - scale * (w w^T)` where `scale = -1 / (1 - q)`  
(guard: if denominator near zero, keep current inverse).

---

## 4) Objective Being Optimized

This implementation optimizes a **blended local swap score**:

`score = leverage + SpreadWeight * normalizedNearestNeighborDistance`

Where:
- `leverage = phi^T (XTX^-1) phi` (D-optimal information contribution proxy)
- `normalizedNearestNeighborDistance = minDistToSelected / medianNNDist`

Meaning:
- `SpreadWeight = 0`: pure D-optimal leverage pressure (can cluster)
- higher `SpreadWeight`: stronger anti-clustering pressure

Default UI value is `0.3` (recommended range in UI tooltip is `0.2-0.4`).

---

## 5) Basis and Model Mathematics

### Cartesian basis (`CartesianPolynomials`)
- Coordinates normalized by wafer radius (`x/150`, `y/150`)
- Uses all monomials `x^a y^b` where `a+b <= order`
- Term count: `(order+1)(order+2)/2`

### Zernike basis (`ZernikePolynomials`)
- Uses Noll-indexed Zernike modes on unit disk (`rho = r/150`, `phi = atan2(y,x)`)
- Same term count for each order as Cartesian mode count.

### Model orders and term counts
- `SixPar` -> order 1 -> 3 terms per direction (6 total X+Y)
- `Howa2` -> order 2 -> 6 terms per direction (12 total)
- `Howa3` -> order 3 -> 10 terms per direction (20 total)
- `Howa4` -> order 4 -> 15 terms per direction (30 total)
- `Howa5` -> order 5 -> 21 terms per direction (42 total)

Minimum required fields are identical to per-direction term counts.

---

## 6) nMU Evaluation (Post-Optimization Diagnostic)

`SamplingOptimizer.ComputeNmuStatistics(...)` computes:
- `nMU(x) = sqrt(phi(x)^T (Phi_sel^T Phi_sel)^-1 phi(x))`
- `MaxNmu`, `MeanNmu`, `RmsNmu`
- selected-set nMU summaries

The UI currently displays `Max nMU X` and `Max nMU Y` after preview.

---

## 7) Operational Characteristics and Constraints

- Runtime complexity (per comments): roughly `O(count * neighbors * p^2)` per refinement pass.
- Selection is deterministic for same inputs (no random sampling in current optimizer).
- Optimization is per mark type; X and Y marks are optimized in separate runs.
- Candidate pool obeys wafer usable radius only.
- Output includes both absolute mark position and field-center position per selected mark.

---

## 8) Important Implementation Notes (Exact Current Behavior)

1. **Naming mismatch:** `GeneticSamplingOptimizer` is not genetic in current code path.
2. **Unused parameter:** `nmuPopulation` is passed to `Optimize(...)` but not used internally.
3. **Legacy path exists:** `SamplingOptimizer` still contains older geometric + D-optimal field-center logic; Sampling Scheme tab uses `GeneticSamplingOptimizer` directly.
4. **Early singular handling:** if initial inverse computation fails in constrained exchange, optimizer returns current initialization result.

---

## 9) Pseudocode (faithful to current code)

```text
INPUT: fields, intrafieldSlots, count, usableRadius, params

candidates = {(field + slot) inside usableRadius}
if |candidates| <= count: return candidates

phi[i] = basis(candidates[i])

selected = farthest_point_from_outer_edge(candidates, count)

medianNNDist = median_nearest_neighbor_distance(selected)
swapRadius = medianNNDist * model_fraction(params.InterfieldModel)
neighbors[slot] = unselected candidates within swapRadius of selected[slot]

inv = inverse(sum(phi[s]phi[s]^T + eps*I))
repeat up to 5 passes while improvements exist:
  for each selected slot si:
    score_current = q(selected[si], inv) + spread_weight * spread_norm(selected[si], exclude si)
    best = none
    for each candidate c in neighbors[si]:
      score_c = q(c, inv) + spread_weight * spread_norm(c, exclude si)
      if score_c > score_current + tol: best = c
    if best exists:
      inv = rank_one_remove(inv, phi[selected[si]])
      replace selected[si] with best
      inv = rank_one_add(inv, phi[best])

return selected marks
```

---

## 10) Practical Interpretation

The current optimizer is a **space-filling constrained D-opt refinement**:
- It first guarantees broad wafer coverage.
- Then it performs model-aware local improvements to increase information quality.
- `SpreadWeight` is the explicit control that trades pure nMU-optimal leverage against anti-clustering.

So, the implemented methodology for sample plan optimization is best described as:

**Farthest-point space-filling initialization + neighborhood-constrained Fedorov exchange with rank-1 matrix updates and optional spread regularization.**
