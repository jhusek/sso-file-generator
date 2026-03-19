# Research Report: Sampling Scheme Generator — GA Optimization Analysis

_Generated: 2026-03-16_

---

## 1. Project Overview

**SsoTemplateFileGenerator** is a .NET 8 WPF desktop application for semiconductor lithography at Intel. It has two tabs:

- **Tab 1 (SSO Template Generator):** Generates SSO alignment template CSV files from SNDS XML + Alignment Strategy CSV.
- **Tab 2 (Sampling Scheme Generator):** Generates wafer-level alignment sampling scheme XML files (`ADELalignmentSamplingScheme_v1.0`) that tell the ASML scanner which fields across a 300mm wafer to measure.

---

## 2. Architecture Summary (Sampling Scheme Pipeline)

```
SamplingSchemeTab.xaml.cs (UI + orchestrator)
  ├── GeneralSndsData.cs          → field geometry from SNDS XML
  ├── IntelMarkSndsData.cs        → intrafield mark coords from SNDS XML  
  ├── WaferGridGenerator.cs       → generates valid field centers within wafer
  ├── WaferSamplingParameters.cs  → model enums + parameter calculations
  ├── CartesianPolynomials.cs     → Cartesian monomial basis evaluator
  ├── ZernikePolynomials.cs       → Noll-convention Zernike basis evaluator
  ├── SamplingOptimizer.cs        → Geometric + D-Optimal + nMU computation
  ├── GeneticSamplingOptimizer.cs → GA optimizer (current main algorithm)
  └── AlignmentSamplingSchemeXmlWriter.cs → builds & writes output XML
```

---

## 3. Current Sampling Algorithm Flow

### Preview Button (SamplingSchemeTab.xaml.cs lines 145–309)

1. Parse SNDS → field geometry (FieldWidth, FieldHeight, GridShiftX, GridShiftY)
2. Parse mark data → intrafield X/Y positions per mark type
3. Generate all valid field centers via `WaferGridGenerator`
4. Build intrafield position list per mark type
5. **Call `GeneticSamplingOptimizer.Optimize()` per mark type** (on background thread)
6. Render wafer map with selected mark positions
7. Compute nMU statistics from actual mark positions

---

## 4. Current GA Implementation (`GeneticSamplingOptimizer.cs`)

### Overview
The genetic algorithm works at the **actual mark position level** (field center + intrafield offset), not at field centers alone. Each "gene" in a chromosome is an index into a candidate pool of `ScatteredMark` entries:
```
candidate = (FieldIndex, SlotIndex, WaferX=fx+ifx, WaferY=fy+ify)
```

### Parameters (Hardcoded Constants)
| Parameter | Value | Notes |
|-----------|-------|-------|
| PopulationSize | 150 | GA population |
| MaxGenerations | 200 | Upper bound |
| StagnationLimit | 30 | Stop after 30 gen with no improvement |
| TournamentSize | 3 | Selection pressure |
| CrossoverRate | 0.85 | Uniform crossover |
| MutationRate | 0.20 | Single/slot/multi swap |
| ElitePercent | 10% | ~15 elites carried over |
| DistributionWeight | 0.3 | Weight for spatial uniformity penalty |

### Fitness Function
```
fitness = maxNmu + 0.3 × CV(nearest-neighbor-distances)
```
- **maxNmu**: Maximum nMU across all valid field positions (worst-case prediction uncertainty)
- **CV penalty**: Coefficient of variation of nearest-neighbor distances among selected marks. Penalizes uneven spatial distribution.

### Seeding Strategy
- **1 seed** from farthest-point algorithm (starts from point nearest to origin = center!)
- Remaining 149 chromosomes are random subsets of the candidate pool

### Crossover
Uniform crossover with deduplication. For each gene position, randomly take from parent 1 or parent 2. If already used, take the other parent's gene. Fill remaining slots with random unused candidates.

### Mutation (3 types, randomly chosen)
1. **Single swap (50%)**: Replace one gene with random unused candidate
2. **Slot mutation (30%)**: Keep same field, change intrafield position
3. **Multi-swap (20%)**: Replace 2–4 genes for larger exploration

---

## 5. Identified Problems

### 5.1 Build is Broken
`SamplingOptimizer.SelectFields()` references `SamplingAlgorithm` enum and `parameters.SamplingAlgorithm` property — neither exists. The UI bypasses this method (calls GA directly), but the dead code prevents compilation.

### 5.2 Center-Biased Seeding
The farthest-point seed starts from the point **nearest to the wafer center** (origin). This creates an initial distribution heavily biased toward the center. The GA may not fully overcome this bias in 200 generations with only 30 stagnation tolerance.

### 5.3 Weak Spatial Distribution Penalty
`distributionWeight = 0.3` may be insufficient. The fitness function is:
```
fitness = maxNmu + 0.3 × CV(NN-distances)
```
Since maxNmu can be >> 1.0 for poor designs, and CV is typically 0.2–0.8, the distribution term has minimal influence relative to the nMU term. This means the GA overwhelmingly optimizes for nMU and largely ignores distribution.

### 5.4 Single-Objective Fitness
Only **max nMU** is minimized. This can lead to designs that achieve a low maximum but have poor **mean nMU** or poor condition number. A multi-criterion approach would produce more robust schemes.

### 5.5 No Model-Adaptive Parameters
All models (6-PAR through HOWA5) use identical GA parameters. Higher-order models (HOWA4/5 with 15/21 basis terms per direction) have vastly larger solution spaces and would benefit from:
- Larger populations
- More generations
- Stronger distribution enforcement

### 5.6 Limited Population Diversity
Only 1 of 150 initial chromosomes is non-random. Adding multiple intelligent seeds (D-Optimal, Geometric, Latin Hypercube) would improve convergence.

---

## 6. Proposed Improvements

### 6.1 Fix Build Error
Remove or fix the dead `SamplingAlgorithm` reference in `SamplingOptimizer.SelectFields()`.

### 6.2 Improved Seeding
1. **Farthest-point from edge**: Start from the outermost point (max radius) instead of center
2. **D-Optimal seed**: Run greedy D-Optimal on mark positions for a statistically good starting point
3. **Geometric (stratified) seed**: Divide wafer into rings × sectors, pick representative marks
4. **Diverse random seeds**: Ensure initial population covers different regions of solution space

### 6.3 Multi-Objective Fitness
Replace single scalar fitness with a weighted combination:
```
fitness = w1 × maxNmu + w2 × meanNmu + w3 × conditionPenalty + w4 × distributionCV
```
Where:
- `w1 = 1.0` (primary: minimize worst-case)
- `w2 = 0.3` (secondary: minimize average uncertainty)
- `w3 = 0.2` (tertiary: penalize ill-conditioning)
- `w4 = 0.5` (stronger distribution enforcement)

### 6.4 Model-Adaptive GA Parameters

| Model | Population | Generations | Stagnation | DistWeight |
|-------|-----------|-------------|------------|------------|
| 6-PAR | 100 | 150 | 25 | 0.6 |
| HOWA2 | 120 | 175 | 30 | 0.5 |
| HOWA3 | 150 | 200 | 35 | 0.4 |
| HOWA4 | 200 | 300 | 50 | 0.4 |
| HOWA5 | 250 | 400 | 60 | 0.3 |

### 6.5 Adaptive Mutation
When stagnation counter exceeds 50% of limit, temporarily increase mutation rate (e.g., 0.20 → 0.40) and use more multi-swaps to escape local optima.

### 6.6 Local Search After GA
After GA converges, perform a deterministic local search (try swapping each selected mark with each unselected candidate) to fine-tune the solution. This is essentially a Fedorov exchange but at the mark level.

---

## 7. Model-Dependent Behavior Analysis

The polynomial basis functions already change with model order:

| Model | Cartesian basis (per dir) | Zernike terms (per dir) |
|-------|--------------------------|------------------------|
| 6-PAR | 3 (1, x, y) | 3 (Z1, Z2, Z3) |
| HOWA2 | 6 (+ x², xy, y²) | 6 (Z1–Z6) |
| HOWA3 | 10 (+ cubic terms) | 10 (Z1–Z10) |
| HOWA4 | 15 (+ quartic terms) | 15 (Z1–Z15) |
| HOWA5 | 21 (+ quintic terms) | 21 (Z1–Z21) |

**Why models produce different selections:** The nMU at each field position depends on the basis vector φ(x,y) and the inverse information matrix (ΦᵀΦ)⁻¹. Higher-order models have more basis functions → the information matrix is larger → more marks are needed in different positions to keep the matrix well-conditioned. Specifically:

- **6-PAR**: Only linear terms → marks at extremes (edges) are most informative for constraining slopes. Center adds little information.
- **HOWA2**: Quadratic terms → need coverage at center AND edges to pin down curvature.
- **HOWA3–5**: Higher-order terms → need marks at specific radial positions to constrain high-frequency oscillations (Runge's phenomenon analogue for polynomial fitting).

This means different models should naturally produce different mark distributions *if* the GA converges properly.

---

## 8. Key Files for Implementation

| File | Action |
|------|--------|
| `GeneticSamplingOptimizer.cs` | Major rework: improved seeding, multi-objective fitness, adaptive params, local search |
| `SamplingOptimizer.cs` | Fix build error (remove dead `SamplingAlgorithm` ref), make `EvaluateBasisAt` and matrix helpers accessible for GA seeding |
| `WaferSamplingParameters.cs` | Add model-adaptive GA parameter properties |
| `SamplingSchemeTab.xaml.cs` | Update GA call to pass model-adaptive parameters |

---

## 9. Open Questions

1. **nMU target**: What is an acceptable max nMU value? This affects how aggressively to trade distribution for nMU.
2. **Performance budget**: The GA currently runs on a background thread. With larger populations/generations for HOWA5, runtime could increase from ~1s to ~5–10s. Is this acceptable?
3. **Determinism**: The GA uses `Random(42)` for reproducibility. Should results be deterministic across runs, or is a "best of N" approach preferred?
- `BF{size}V/H` → Box FIWA (vertical/horizontal), B-series (e.g., `BF2u8V`)

Mark data loads from `MarkMappings.json` (deployed to output dir); falls back to hardcoded `FallbackMarkTypes` dictionary if file is missing or corrupt.

### `AlignmentStrategyData` (in `AlignmentStrategyData.cs`)
CSV parser for the alignment strategy input file.

- Required columns: `AS Name`, `FIWA-X`
- Optional column: `FIWA-Y` — if missing or empty, falls back to `FIWA-X` value
- Handles quoted CSV fields
- `AsName` → strategy name shown in UI list (e.g., `DPRDPR_B2_RyRx`)
- `FiwaX` / `FiwaY` → Intel mark identifiers (e.g., `4DNU-F1_3.2-FB5`)

### `HelperMethods` (in `HelperMethods.cs`)
Static XPath utility methods for LINQ-to-XML (`XDocument`/`XElement`).

- `SelectRequiredNode` — throws if XPath not found
- `SelectEitherRequiredNode` — tries first XPath, falls back to second
- `SelectRequiredNodeList` — returns `IEnumerable<XElement>` (note: does NOT throw if empty)
- `GetInt`, `GetDouble`, `GetString` — typed value extraction from child elements

### `MarkDecoderEditorWindow` (in `MarkDecoderEditorWindow.xaml.cs`)
Modal dialog for viewing/editing/adding mark mappings. Features:
- Editable DataGrid bound to `ObservableCollection<MarkMappingRow>`
- Add row / delete selected row
- Paste import: parses tab/comma/space-separated pairs
- Save: validates no empty rows, writes to `MarkMappings.json` via `MarkDecoder.SaveToFile()`
- Shows source label: "(loaded from MarkMappings.json)" or "(using built-in defaults)"

---

## 5. Output CSV Format

**Filename:** `{PRODUCT}_SSO_{AS_NAME_TRIMMED}.csv`
- `PRODUCT` = `GeneralSndsData.Product` uppercased (from `ProjectName` XML attribute)
- `AS_NAME_TRIMMED` = `AsName` truncated at the second underscore  
  (e.g. `DPRDPR_B2_RyRx` → `DPRDPR_B2`)

**CSV structure:**
```
Intrafield_X,Intrafield_Y,Mark_Type,Field_W,Field_H,Grid_shift_X,Grid_shift_Y
-2.5,3.1,SF3u20-X,26.0,33.0,-0.5,0.25
-2.5,-3.1,SF3u20-X,,,
2.5,3.1,SF3u20-Y,,,
2.5,-3.1,SF3u20-Y,,,
```

- **Only the first data row** includes `Field_W`, `Field_H`, `Grid_shift_X`, `Grid_shift_Y`; all subsequent rows leave those 4 columns empty.
- X marks are written first, Y marks second (order determined by `AlignmentStrategyData.FiwaX` → `FiwaY`).
- All numeric values rounded to 6 decimal places.

---

## 6. External Dependencies

| Package | Purpose |
|---|---|
| `AspNetCore.Base` (2024.371.0) | Internal Intel base package |
| `CoreNet` (2024.271.0) | Internal Intel core library |
| `EntityFramework` (2024.231.1) | Possibly pulled in by dependencies; not visibly used |
| `LithoCommon.IMConnect` (2024.255.0) | Internal lithography connectivity library |

> Note: `SndsData.cs` imports `Elastic.Apm.Api` and `Elastic.Apm.Api.Kubernetes` — these appear to be leftover imports not actually used in the current code.

---

## 7. Configuration

- **No `appsettings.json`** — all configuration is hardcoded.
- **Network paths hardcoded** in `MainWindow.xaml.cs`:
  - Input: `\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\SndsXmlFiles`
  - Output: `\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\SsoCsvFiles`
  - Strategy: `\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\AlignStrategyCsvFiles`
- If UNC paths are unavailable, the app gracefully falls back to `My Documents` for input and prompts user for output folder.
- `MarkMappings.json` is the only persisted user configuration (deployed to output dir, editable via UI).

---

## 8. Test Coverage

**None.** There are no test projects, no unit tests, no integration tests.

---

## 9. Known Issues / Code Smells

1. **Unused imports in `SndsData.cs`:** `Elastic.Apm.Api`, `Elastic.Apm.Api.Kubernetes`, `static System.Runtime.InteropServices.JavaScript.JSType` — all leftover from copy-paste or scaffolding.
2. **`SelectRequiredNodeList` is misleadingly named** — it does not throw if the XPath returns 0 elements; it silently returns an empty enumerable.
3. **`GetDouble()` in `HelperMethods`** uses `double.Parse(@string)` without `CultureInfo.InvariantCulture` — could fail on non-English locales (unlike `GetInt()` which correctly uses `InvariantCulture`).
4. **`Product` can be null:** `GeneralSndsData.Product` is nullable but `WriteCsv()` calls `_previewSndsData.Product!.ToUpper()` with a null-forgiving operator — will throw at runtime if `ProjectName` is missing from SNDS XML.
5. **`MarkDecoder.DecodeAsmlMarkFromIntelMark()`** — the fallback to non-3/4 keys happens even when the first character matched. Edge case: a mark starting with `4` that has no matching key will silently try the B-series marks.
6. **`IntelMarkSndsData.CheckForMarkPlacementAndConvertToAsmlMark()`** — the coordinate out-of-bounds folding described in the copilot instructions is mentioned but **not implemented** in current code. There is no bounds checking against field limits.

---

## 10. Recommended Starting Points

When planning new features or fixes, start with:
1. `SndsData.cs` — all business logic (parsing + mark conversion)
2. `MainWindow.xaml.cs` — UI orchestration and CSV writing
3. `MarkDecoder.cs` + `MarkMappings.json` — mark name translation
4. `AlignmentStrategyData.cs` — input strategy parsing
5. `HelperMethods.cs` — XML utilities (rarely needs changing)

---

## 11. Open Questions / Unknowns

1. **Units for `FABREPORTS` mark coordinates:** The `X_1X`/`Y_1X` values read by `IntelMarkSndsData.ProcessCells()` are not divided by 1000 — are they already in mm, or is there a missing conversion? The `AladdinReports` values explicitly divide by 1000 (µm → mm).
2. **Out-of-bounds coordinate folding:** The copilot instructions mention folding out-of-bounds coordinates back into the field, but this logic is not in the code. Was it removed, planned, or never implemented?
3. **`EntityFramework` dependency:** Not visibly used in code. Is it required by one of the internal packages?
4. **`LithoCommon.IMConnect`:** Not visibly used in code either. Required transitively?
5. **Multiple marks with same name but different positions:** If `FABREPORTS` contains duplicate `LABEL+ORIENT` pairs at different coordinates, all are collected into `IntrafieldX`/`IntrafieldY` lists. Is this expected behavior?
