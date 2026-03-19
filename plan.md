# Implementation Plan: Sampling Scheme Generator

## Problem Statement

The app currently generates SSO alignment template CSV files used to configure mark positions
for ASML XT1980 lithography tools. The next step is to take those mark positions + field
geometry and generate a complete wafer-level alignment *sampling scheme* — an XML file
(`ADELalignmentSamplingScheme_v1.0`) that tells the ASML scanner which fields across the
300mm wafer to measure, optimized for a user-selected polynomial fitting model.

---

## Key Design Decisions

### Mark count per field
- Always 2 in practice: 1 X-direction measurement + 1 Y-direction measurement per field.
- When FIWA-Y is absent (or equals FIWA-X), the same mark is used for both axes; it still
  produces 2 separate `<elt>` entries in the XML MarkList (one X-suffix, one Y-suffix).
- `num_fields_to_select = floor(TotalSamplingPoints / 2)`

### Polynomial basis options
- **Cartesian monomials**: `x^a * y^b` with `a+b ≤ k`. Coords normalized by wafer radius (150 mm).
- **Zernike (Noll convention)**: Orthogonal on the unit disk. Better conditioned.
  Radial order N, `ρ = r / 150`, `φ = atan2(y, x)`.

### Interfield model orders & parameter counts

| Model  | Cartesian params (both X,Y) | Zernike params (both X,Y) | Min fields |
|--------|----------------------------|---------------------------|------------|
| 6-PAR  | 6 (constrained linear)     | 6  (Z1–Z3 × 2)           | 3          |
| HOWA 2 | 12 (2nd order full)        | 12 (Z1–Z6 × 2)           | 6          |
| HOWA 3 | 20 (3rd order full)        | 20 (Z1–Z10 × 2)          | 10         |
| HOWA 4 | 30 (4th order full)        | 30 (Z1–Z15 × 2)          | 15         |
| HOWA 5 | 42 (5th order full)        | 42 (Z1–Z21 × 2)          | 21         |

> Note: ASML's internal HOWA parameter counts differ from full-polynomial Cartesian.
> For our model-aware sampling optimizer, the exact counts above determine model matrix
> dimensions; the optimizer then selects fields that minimize parameter estimation variance.

### OptimizedForModel strings in XML
Inferred from example (`Poly5` = HOWA 5):

| Model  | Cartesian XML string | Zernike XML string  |
|--------|----------------------|---------------------|
| 6-PAR  | `6par`               | `Zernike1`          |
| HOWA 2 | `Poly2`              | `Zernike2`          |
| HOWA 3 | `Poly3`              | `Zernike3`          |
| HOWA 4 | `Poly4`              | `Zernike4`          |
| HOWA 5 | `Poly5`              | `Zernike5`          |

### Sampling algorithm options (user-selectable toggle)
1. **Geometric (Stratified Radial)**: Divide wafer into concentric rings × angular sectors,
   pick the closest valid field center to the center of each zone. Fast, visual, predictable.
2. **D-Optimal (Fedorov Exchange)**: Maximize `det(Φ'Φ)` where Φ is the model matrix built
   from selected field centers. Uses rank-1 update formula for efficiency.
   - Start: greedy forward selection (pick field maximizing `det` increment at each step)
   - Refine: iterate exchange swaps until no swap improves `det`

### Intrafield model (informational, auto-derived)
- 2 marks per field (separate X and Y intrafield positions) → "1st Order"
- Same mark for X and Y (single intrafield position) → "None"
- Does NOT affect XML MarkList content, only used as display label for the user.

---

## Output XML Structure

Based on `ADELalignmentSamplingScheme_v1.0.xsd` and example `8PD5CB_PLYDPR_S13_TC_H5SSO80_5.xml`:

```xml
<ns2:AlignmentSamplingScheme xmlns:ns2="http://www.asml.com/XMLSchema/MT/Generic/ADELalignmentSamplingScheme/v1.0">
  <Header>
    <MachineName>-</MachineName>
    <SoftwareRelease>-</SoftwareRelease>
    <RecipeName>{user-entered}</RecipeName>
    <CreatedBy>SsoTemplateFileGenerator</CreatedBy>
    <CreateTime>{now}</CreateTime>
    <LastModifiedBy>SsoTemplateFileGenerator</LastModifiedBy>
    <LastModifiedTime>{now}</LastModifiedTime>
    <VersionId>1.0</VersionId>
    <DocumentId>{new GUID}</DocumentId>
    <DocumentType>ADELalignmentSamplingScheme</DocumentType>
    <DocumentTypeVersion>v1.0</DocumentTypeVersion>
  </Header>
  <SamplingSchemeSettings>
    <SamplingSchemeList>
      <elt>
        <Context>
          <OptimizedForModel>{model string}</OptimizedForModel>
        </Context>
        <FineSettings>
          <MarkList>
            <!-- Repeated for each mark at each selected field: -->
            <elt>
              <MarkType>{e.g. SSF1u6X}</MarkType>
              <MarkPosition>
                <X unit="mm">{FieldCenterX + Intrafield_X, 6dp}</X>
                <Y unit="mm">{FieldCenterY + Intrafield_Y, 6dp}</Y>
              </MarkPosition>
              <FieldCenterPosition>
                <X unit="mm">{FieldCenterX, 6dp}</X>
                <Y unit="mm">{FieldCenterY, 6dp}</Y>
              </FieldCenterPosition>
            </elt>
          </MarkList>
        </FineSettings>
      </elt>
    </SamplingSchemeList>
  </SamplingSchemeSettings>
</ns2:AlignmentSamplingScheme>
```

No `<Signature>` block — the schema makes it optional (`minOccurs="0"`).

---

## UI Restructure

**MainWindow** becomes a `TabControl` with two tabs:

### Tab 1: "SSO Template Generator"
Exact existing UI unchanged, wrapped in a `TabItem`.

### Tab 2: "Sampling Scheme Generator"
New `SamplingSchemeTab` UserControl. Layout:

```
┌──────────────────────────────────────────────────────────────────────────────┐
│  Top inputs (Card): [SNDS file browse] [Alignment Strategy CSV browse]        │
├──────────────────────────┬───────────────────────────────────────────────────┤
│  Left sidebar (Card)     │  Right panel                                       │
│  • Strategy list         │  ┌─ Parameters (Card) ──────────────────────────┐ │
│    (multi-select)        │  │  Edge clearance (mm):   [___]                 │ │
│  • Paste/Select All      │  │  Interfield model:      [6-PAR ▼]             │ │
│                          │  │  Polynomial basis:      ○ Cartesian  ○ Zernike │ │
│                          │  │  Sampling algorithm:    ○ Geometric ○ D-Optimal│ │
│                          │  │  Total sampling points: [___]                  │ │
│                          │  │  Intrafield model:      [auto: None / 1st Ord] │ │
│                          │  │  Output file name:      [___]                  │ │
│                          │  └──────────────────────────────────────────────┘ │
│                          │  ┌─ Wafer Map (WaferMapControl) ────────────────┐ │
│                          │  │  [Visual canvas: wafer, edge ring, fields,   │ │
│                          │  │   selected fields highlighted, mark dots]     │ │
│                          │  └──────────────────────────────────────────────┘ │
├──────────────────────────┴───────────────────────────────────────────────────┤
│  Bottom bar: [▶ Preview] [💾 Write XML]  Status text           [⚙ Mappings]  │
└──────────────────────────────────────────────────────────────────────────────┘
```

---

## New Files

| File | Purpose |
|------|---------|
| `AdelmAlignmentSamplingScheme.cs` | C# serialization classes from XSD |
| `WaferSamplingParameters.cs` | User parameter model (enum + values) |
| `WaferGridGenerator.cs` | Generates all valid field centers within wafer |
| `ZernikePolynomials.cs` | Noll-convention Zernike evaluator (up to order 5) |
| `CartesianPolynomials.cs` | Monomial basis evaluator (up to order 5) |
| `SamplingOptimizer.cs` | Geometric + D-Optimal selection algorithms |
| `AlignmentSamplingSchemeXmlWriter.cs` | Builds & writes output XML |
| `SamplingSchemeTab.xaml` + `.xaml.cs` | New Tab 2 UserControl |
| `WaferMapControl.xaml` + `.xaml.cs` | Wafer visualization Canvas control |

## Modified Files

| File | Change |
|------|--------|
| `MainWindow.xaml` | Wrap existing content in TabControl with two TabItems |
| `MainWindow.xaml.cs` | Minor: ensure no state bleeds between tabs |

---

## Todos (tracked in SQL)

1. `tab-restructure` — Wrap MainWindow in TabControl
2. `xsd-classes` — Generate C# classes from XSD
3. `wafer-params` — WaferSamplingParameters model
4. `grid-gen` — WaferGridGenerator (depends: wafer-params)
5. `poly-basis` — CartesianPolynomials + ZernikePolynomials (depends: wafer-params)
6. `optimizer` — SamplingOptimizer (depends: grid-gen, poly-basis)
7. `xml-writer` — AlignmentSamplingSchemeXmlWriter (depends: xsd-classes, optimizer)
8. `wafer-map` — WaferMapControl WPF UserControl
9. `sampling-tab-ui` — SamplingSchemeTab (depends: wafer-map, wafer-params)
10. `tab-wire` — Wire Tab 2 into MainWindow (depends: tab-restructure, sampling-tab-ui, xml-writer)
11. `build-validate` — Build & validate (depends: tab-wire)

---

## Algorithm Detail: Wafer Grid Generation

```
R_usable = 150 - EdgeClearance
i_range = [-ceil(150 / FieldWidth), ..., +ceil(150 / FieldWidth)]
j_range = [-ceil(150 / FieldHeight), ..., +ceil(150 / FieldHeight)]
For each (i, j):
  cx = GridShiftX + i * FieldWidth
  cy = GridShiftY + j * FieldHeight
  if sqrt(cx² + cy²) <= R_usable: add (cx, cy) to valid list
```

## Algorithm Detail: D-Optimal Fedorov Exchange

```
Given: candidate matrix Φ (M × p), target N fields
1. Greedy init: for k = 1..N, add field i that maximizes log-det(Φ_sel'Φ_sel + φ_i φ_i')
2. Exchange loop:
   For each selected field s (index in selected set):
     For each candidate field c (not in selected set):
       Compute Δ = log-det after swapping s ↔ c using matrix determinant lemma:
         Δ = log(1 + φ_c' (Φ-s'Φ-s)^{-1} φ_c) - log(1 + φ_s' (Φ-s'Φ-s)^{-1} φ_s)
         where Φ-s = Φ_sel with row s removed
       If Δ > ε: apply swap, update inverse via rank-2 update
3. Repeat exchange loop until no improvement in full pass
```

## Algorithm Detail: Zernike Polynomials (Noll Convention)

Noll index j → (n, m):
- n = floor((-1 + sqrt(1 + 8*j)) / 2)  [radial order]
- m determined by j within the row [azimuthal frequency]

Radial polynomial R_n^|m|(ρ):
```
R_n^m(ρ) = Σ_{s=0}^{(n-m)/2} (-1)^s * C(n-s, s) * C(n-2s, (n-m)/2-s) * ρ^(n-2s)
```

Full Zernike:
- m > 0: Z_j = sqrt(n+1) * R_n^m(ρ) * sqrt(2) * cos(m*φ)
- m < 0: Z_j = sqrt(n+1) * R_n^|m|(ρ) * sqrt(2) * sin(|m|*φ)
- m = 0: Z_j = sqrt(n+1) * R_n^0(ρ)

Normalized so that ∫∫ Z_j² dA = π on the unit disk.

---

## Notes & Assumptions

- Wafer diameter: hardcoded at 300mm (radius 150mm).
- No `<Signature>` in output XML (minOccurs=0, not needed for our tool).
- Output file: written to same UNC output folder as SSO CSVs (with fallback folder picker).
- Output filename: `{RecipeName}.xml` where `RecipeName` comes from user text field.
- `DocumentId`: generated as a new GUID per file write.
- `CreatedBy` / `LastModifiedBy`: hardcoded to `"SsoTemplateFileGenerator"`.
- Intrafield model label is display-only; does not change XML content.
- The `AlignmentRecipeId` optional element is omitted (not used in our flow).
