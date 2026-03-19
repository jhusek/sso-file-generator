# Copilot Instructions

## Project Overview

**SsoTemplateFileGenerator** is a .NET 8 console application that reads SNDS (lithography recipe) XML files and generates SSO alignment template CSV files for ASML lithography tools used in semiconductor manufacturing.

## Build & Run

```bash
dotnet build
dotnet run
```

There are no automated tests in this project.

## Architecture

The pipeline runs in `Program.cs` and has two modes:
- **Batch mode** (active): Configure `sndsFiles` and `alignmentConfigurations` lists in `Program.cs`, confirm at the prompt, and all combinations are processed.
- **Interactive mode**: Commented out at the top of `Program.cs`; prompts user for each field individually.

Data flow:
1. `GeneralSndsData.GetGeneralSndsData()` — parses field dimensions and grid shift from the `AladdinReports` section of the SNDS XML.
2. `IntelMarkSndsData.GetIntelMarkSndsData()` — parses X and Y alignment mark coordinates from the `FABREPORTS/FABREPORT/ASML/ASML_BODY/ASML_CELL` section.
3. `IntelMarkSndsData.CheckForMarkPlacementAndConvertToAsmlMark()` — validates mark coordinates are within field limits (folding out-of-bounds values back in), and translates Intel mark names to ASML mark names via `MarkDecoder`.
4. `GenerateOutputFile()` in `Program.cs` — writes the CSV with header `Intrafield_X,Intrafield_Y,Mark_Type,Field_W,Field_H,Grid_shift_X,Grid_shift_Y`. Only the first row includes field/grid data; subsequent rows leave those columns empty.

## Key Conventions

### Hardcoded Network Paths
Input SNDS XML files are read from and output CSV files are written to fixed UNC paths:
- Input: `\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\SndsXmlFiles`
- Output: `\\VMSPFSFSEG03\DryASML_Recipes\ASML_XT1980_Recipes\RecipeGenerator\SsoCsvFiles`

### Coordinate Units
Raw values from SNDS XML are in **microns (µm)**. All coordinates are divided by 1000 before use/output to convert to **millimeters**.

### Grid Shift Calculation
Grid shift depends on whether field rows/columns are even or odd:
- Even columns: `GridShiftX = -(FieldWidth / 2) + XOffset`
- Odd columns: `GridShiftX = XOffset`
- Even rows: `GridShiftY = (FieldHeight / 2) + YOffset`
- Odd rows: `GridShiftY = YOffset`

### Intel → ASML Mark Name Mapping
`MarkDecoder` maps Intel mark identifiers (e.g., `4DNU-F1_3.2-FB5`) to ASML mark names (e.g., `SF3u20-X`). The lookup uses the size suffix after the first `-` in the Intel mark name (e.g., `F1_3.2`) and filters by the leading digit (`3` or `4`). When two marks are provided (X and Y), `X/Y` in the decoded ASML name is replaced with `X` or `Y` respectively.

### Two XML Schemas in One File
SNDS files contain two distinct XML structures at different XPaths:
- `AladdinReports/AladdinReport/Layer/...` — field geometry, layer name (`METALS` or `FULL`)
- `FABREPORTS/FABREPORT/ASML/ASML_BODY/ASML_CELL` — per-cell mark data (`LABEL`, `ORIENT`, `X_1X`, `Y_1X`)

### HelperMethods XML Utilities
All XML navigation goes through `HelperMethods` (XPath-based). Use:
- `SelectRequiredNode` — single element, throws if missing
- `SelectEitherRequiredNode` — tries first XPath, falls back to second
- `SelectRequiredNodeList` — returns `IEnumerable<XElement>`
- `GetInt` / `GetDouble` / `GetString` — typed value extraction from a node's text content
