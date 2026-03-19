# Research Report: Sample Plan Optimization (Sampling Scheme Generator)

_Generated: 2026-03-17_

## 1. Project Overview
`SsoTemplateFileGenerator` is a .NET 8 WPF app (`net8.0-windows`) that generates ASML alignment artifacts from SNDS XML + alignment strategy CSV.

The optimization flow of interest is in the **Sampling Scheme** tab and selects wafer mark positions for an alignment sampling scheme XML.

Primary files:
- `SamplingSchemeTab.xaml.cs` (orchestration/UI)
- `GeneticSamplingOptimizer.cs` (main optimizer implementation)
- `SamplingOptimizer.cs` (basis evaluation, nMU metrics, matrix math)
- `WaferSamplingParameters.cs` (model definitions and constraints)
- `WaferGridGenerator.cs` (eligible wafer field centers)
- `CartesianPolynomials.cs`, `ZernikePolynomials.cs` (basis functions)
- `AlignmentSamplingSchemeXmlWriter.cs` (output XML)

## 2. Architecture Summary
Trigger path:
`SamplingSchemeTab.PreviewButton_Click`  
→ read SNDS geometry + mark definitions  
→ build candidate field centers (shot-map constrained)  
→ per mark-type call `GeneticSamplingOptimizer.Optimize(...)`  
→ render mark distribution preview  
→ compute nMU diagnostics via `SamplingOptimizer.ComputeNmuStatistics(...)`  
→ on write, serialize with `AlignmentSamplingSchemeXmlWriter.BuildAndWriteScattered(...)`.

## 3. Primary Data Flows
1. **Preview click** (`SamplingSchemeTab.xaml.cs:145+`)
   - Build `WaferSamplingParameters` from UI: edge clearance, model, basis, total points, spread weight.
   - Parse SNDS:
     - `GeneralSndsData.GetGeneralSndsData(...)`
     - `GeneralSndsData.GetShotMapCoordinates(...)`
   - Build field populations:
     - `_allShotMapFields`: no clearance filter (display population)
     - `_allValidFields`: clearance-filtered eligible optimization population
   - Parse mark definitions:
     - `IntelMarkSndsData.GetIntelMarkSndsData(...)`
     - `IntelMarkSndsData.CheckForMarkPlacementAndConvertToAsmlMark(...)`
   - Build unique intrafield position sets per mark type.
   - Run optimization per mark type:
     `GeneticSamplingOptimizer.Optimize(validFields, positions, totalSamplingPoints, usableRadius, parameters, nmuPopulation)`

2. **Scoring diagnostics**
   - Compute nMU stats from selected mark coordinates:
     `SamplingOptimizer.ComputeNmuStatistics(...)`
   - Report `Max nMU X`, `Max nMU Y`.

3. **Write XML**
   - `AlignmentSamplingSchemeXmlWriter.BuildAndWriteScattered(...)` writes ADEL alignment sampling XML.

## 4. Key Components
### `GeneticSamplingOptimizer`
Despite name, current logic is deterministic **space-filling + constrained Fedorov exchange**:
- Candidate construction on absolute wafer coordinates.
- Farthest-point initialization from outer wafer edge.
- Local swap neighborhoods based on median nearest-neighbor distance.
- Rank-1 updated inverse information matrix for efficient exchange scoring.
- Optional spread bonus via `SpreadWeight`.

### `SamplingOptimizer`
- Evaluates polynomial basis at field/mark positions (`EvaluateBasisAt`).
- Computes nMU: `sqrt(phi^T (Phi^T Phi)^-1 phi)`.
- Contains legacy field-center D-optimal functions still present but not the primary path used by current Sampling Scheme tab.

### `WaferSamplingParameters`
Defines model complexity:
- `InterfieldModel`: `SixPar`, `Howa2`, `Howa3`, `Howa4`, `Howa5`
- `PolynomialBasis`: Cartesian or Zernike
- Derived `MinFieldsRequired`, `NumBasisTerms`, `NumBasisPerDirection`, `PolynomialOrder`
- Tunable `SpreadWeight` (UI slider default `0.3`)

## 5. External Dependencies
No external runtime optimization service. Optimization is local in-process C#.

Input dependencies:
- SNDS XML with Aladdin + FABREPORTS structures.
- Alignment strategy CSV.

Output:
- Sampling scheme XML using ASML namespace in `AlignmentSamplingSchemeXmlWriter`.

## 6. Configuration
UI defaults in `SamplingSchemeTab.xaml`:
- Edge clearance: `3 mm`
- Model: `HOWA5`
- Basis: `Cartesian`
- Total sampling points: `80`
- Spread weight: `0.3` (`0..1`, snap 0.05)

Model-dependent minimums are enforced in code (`WaferSamplingParameters.MinFieldsRequired`).

## 7. Test Coverage
No automated tests were found in this repository.  
Validation is currently interactive (preview visualization + nMU readout).

## 8. Focus Area Analysis
### Files/classes directly involved
- `SamplingSchemeTab` preview/write workflow
- `GeneticSamplingOptimizer.Optimize` and its private phases
- `SamplingOptimizer.EvaluateBasisAt`, `InvertMatrix`, `ComputeNmuStatistics`
- `CartesianPolynomials`, `ZernikePolynomials`
- `WaferSamplingParameters`, `WaferGridGenerator`

### Affected code paths
Preview optimization path only; output serialization path for final XML.

### Invariants/constraints
- Must select exactly requested `TotalSamplingPoints` per mark type (unless candidate pool is smaller, then all are returned).
- Must respect usable radius `(150 - edgeClearance)`.
- Must satisfy model minimum point count.
- Basis dimension must match selected model order and basis family.

### Risks/cautions
- `GeneticSamplingOptimizer` takes `nmuPopulation` argument but does not currently use it.
- Class naming suggests GA, but algorithm is not evolutionary now; this can mislead maintenance.
- No test harness for regression on nMU/spatial spread behavior.

### Missing coverage
- No reproducibility or numeric regression tests for selected coordinates / nMU stats.

## 9. Recommended Starting Points
1. `GeneticSamplingOptimizer.cs` (actual algorithm behavior)
2. `SamplingSchemeTab.xaml.cs` (inputs, orchestration, per-mark execution)
3. `SamplingOptimizer.cs` (math primitives, nMU computation)
4. `WaferSamplingParameters.cs` (model constraints and basis dimensions)
5. `SamplingSchemeTab.xaml` (operator controls and defaults)

## 10. Open Questions / Unknowns
1. Should `nmuPopulation` be removed or wired into optimization scoring?
2. Is the class name `GeneticSamplingOptimizer` intentionally retained for compatibility/UI wording, or should it be renamed?
3. Are there expected quantitative acceptance thresholds for `Max nMU` per model?

## 11. Focus Update: Wafer/Grid Display Sync (2026-03-17)
- **Files inspected**
  - `SamplingSchemeTab.xaml.cs` (`LoadSndsAndRenderGrid`, `PreviewButton_Click`)
  - `WaferMapControl.xaml.cs` (`Render`, `MapCanvas_SizeChanged`)
  - `WaferGridGenerator.cs`, `SndsData.cs`
- **Findings**
  - Field centers and mark positions are generated in the same wafer-centered mm coordinate system.
  - The display path had a rendering lifecycle risk: `WaferMapControl.Render` could draw before `MapCanvas` had its final size, using fallback control dimensions.
  - `MapCanvas_SizeChanged` was empty, so later size/layout changes did not re-render from current dimensions.
- **Risk**
  - On some UI timing/resize scenarios, users can see a visually shifted map because drawing was not guaranteed to be recomputed against the final canvas size.
- **Fix direction**
  - Cache render inputs in `WaferMapControl`.
  - Re-render from cached state on `MapCanvas.SizeChanged`.
  - Draw only when `MapCanvas.ActualWidth/ActualHeight` are valid, removing fallback geometry assumptions.

## 12. Root Cause: Shifted-Up Grid in Specific SNDS (1280_1X80CR_SNDS_f300702.xml)
- Observed shot-map index ranges differ from prior convention:
  - New file: X[-5..6], Y[-4..5]
  - Reference files: X[-6..5], Y[-5..4]
- This is a +1 index offset on both axes relative to the expected even-grid index span.
- Existing grid conversion used indices directly, so this produced a one-field visual shift.
- Fix implemented: normalize shot-map coordinates in WaferGridGenerator.GetValidFieldCenters(..., shotMapCoords) when index span matches the +1-shifted convention, using NumFieldCols/NumFieldRows from GeneralSndsData.

## 13. Hardening Update: Future-Proof Shot-Map Normalization (2026-03-18)
- **New issue observed**
  - For `1280_1X80CR_SNDS_f300702_edited.xml`, shot-map ranges are `X[-5..6]`, `Y[-4..5]` (center `0.5, 0.5`).
  - Prior normalization still produced a false `colDelta=+1` from bounds fallback, causing a one-column left shift.
- **Root cause**
  - `ComputeAxisNormalizationDelta` mixed center-based and bounds-based logic.
  - Even when center alignment indicated no shift (`delta=0`), bounds fallback could still force a shift.
  - Axis-specific expected centers (`X=0.5`, `Y=-0.5`) were too brittle across SNDS variants.
- **Hardening implemented (`WaferGridGenerator.cs`)**
  - Replaced axis-specific center assumption with **candidate centers** based on parity:
    - odd field count: `{0.0}`
    - even field count: `{-0.5, +0.5}`
  - For each candidate, compute `rounded(observedCenter - expectedCenter)` and pick the smallest alignment error.
  - Apply normalization only when alignment error is confidently small (`<= 0.25`); otherwise apply no normalization.
  - Removed fragile bounds fallback path that could over-normalize partial or already-aligned shot maps.
- **Why this is more resilient**
  - Handles both common even-index conventions without hardcoding per-axis behavior.
  - Prevents accidental one-field shifts when incoming data is already aligned.
  - Keeps behavior deterministic and localized to a single normalization function.

