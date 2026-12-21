# ParaDraft2D

Standalone, offline-first, cross-platform 2D parametric CAD desktop application and headless CLI (`paradraft`) built with **.NET 10**, **Avalonia**, and **SkiaSharp**. Designed for fast constraint-based mechanical sketching, technical dimensioning, engineering annotation, and 1:1 fabrication-ready vector export (`DXF`, `SVG`, `PDF`).

## Features

- **Parametric 2D Sketching** — 12 sketch tools (`Select`, `Point`, `Line`, `Polyline`, `2-Point Rectangle`, `Center Rectangle`, `Center-Radius Circle`, `3-Point Circle`, `3-Point Arc`, `Center-Start-End Arc`, `Straight Slot`, `Regular Polygon`) with live snapping, automatic constraint inference, construction geometry mode (`X`), and inline numeric HUD input.
- **Pure C# 2D Constraint Solver** — Real-time DogLeg / Levenberg–Marquardt solver with Union-Find connected-component decomposition and rank/DOF diagnostics (under-, fully-, and over-constrained states, plus redundant and conflicting constraint detection).
  - **13 geometric constraints:** `Coincident`, `Fix`, `Point on Line`, `Point on Circle / Arc`, `Horizontal`, `Vertical`, `Parallel`, `Perpendicular`, `Tangent`, `Concentric`, `Equal`, `Midpoint`, `Symmetric`.
  - **6 dimensional constraints + interactive Smart Dimension (`D`):** `Aligned Distance`, `Horizontal Distance`, `Vertical Distance`, `Angle`, `Radius`, `Diameter` (driving and driven).
- **Named Parameters & Unit-Aware Formulas** — DAG-evaluated expressions supporting `mm`, `cm`, `m`, `in`, `ft`, `deg`, and `rad` (canonical internal storage in `mm` and radians), constants (`pi`, `tau`), and functions (`sin`, `cos`, `tan`, `asin`, `acos`, `atan2`, `sqrt`, `abs`, `round`, `floor`, `ceil`, `min`, `max`).
- **Modify & Pattern Operations** — `Trim`, `Extend`, `Fillet`, `Chamfer`, `Offset`, `Mirror`, `Linear Pattern`, and `Circular Pattern` with parametric feature-group regeneration and full Undo/Redo command history.
- **Annotations & Reference Images** — Text notes, arrowed leader callouts, center marks, centerlines, parametric closed-profile hatching, and 2-point calibrated underlay reference images.
- **Import, Export & Views** — Native `.p2d` JSON project files, `DXF`/`SVG` import, and deterministic 1:1 `DXF` (`ACadSharp`), `SVG`, and vector `PDF` (`SkiaSharp`) export with `CamOnly` (`cam`) and `FullDrawing` (`drawing`) presets, plus Design View and Clean CAM View modes.
- **Desktop Installer & Updates** — Windows installer and optional GitHub Releases delta auto-updates via `Velopack`.

## Getting Started

### Prerequisites

- [.NET 10.0 SDK](https://dotnet.microsoft.com/download) (`net10.0`)

### Build, Run & Test

```bash
# Build the entire solution
dotnet build ParaDraft2D.sln

# Run the desktop application
dotnet run --project src/ParaDraft.App/ParaDraft.App.csproj

# Run all unit and integration tests
dotnet test ParaDraft2D.sln
```

## Headless CLI (`paradraft`)

The `ParaDraft.Cli` project builds the headless `paradraft` tool for CI validation, parameter updates, and batch vector exports.

### Commands

| Command | Description |
| :--- | :--- |
| `validate <file.p2d>` | Solves constraints and prints JSON diagnostics (`status`, `dof`, `maxResidual`, `redundantIds`, `conflictingIds`). Exits `0` when non-conflicting and converged, `1` on conflict or divergence. |
| `export <file.p2d> --format dxf\|svg\|pdf --preset cam\|drawing --out <path>` | Exports the document to `DXF`, `SVG`, or vector `PDF` using `CamOnly` (`cam`) or `FullDrawing` (`drawing`). |
| `set-param <file.p2d> <name>=<expr> [--save <out.p2d>]` | Updates a named parameter expression, re-solves, and writes the `.p2d` file (in-place if `--save` is omitted). |

### Examples

```bash
dotnet run --project src/ParaDraft.Cli/ParaDraft.Cli.csproj -- validate part.p2d

dotnet run --project src/ParaDraft.Cli/ParaDraft.Cli.csproj -- export part.p2d --format dxf --preset cam --out part.dxf

dotnet run --project src/ParaDraft.Cli/ParaDraft.Cli.csproj -- export part.p2d --format pdf --preset drawing --out part.pdf

dotnet run --project src/ParaDraft.Cli/ParaDraft.Cli.csproj -- set-param part.p2d width=120mm --save part-wide.p2d
```

## Keyboard Shortcuts

| Shortcut | Action |
| :--- | :--- |
| `Esc` | Select tool |
| `L` | Line |
| `R` | 2-Point Rectangle |
| `C` | Center-Radius Circle |
| `A` | 3-Point Arc |
| `D` | Smart Dimension |
| `T` | Trim |
| `F` | Fillet |
| `O` | Offset |
| `X` | Toggle Construction Geometry |
| `Z` | Zoom to Fit |
| `Ctrl+Z` | Undo |
| `Ctrl+Y` | Redo |

## Packaging & Releases

### Cross-Platform Self-Contained Binaries

Publish standalone `ParaDraft.App` and `ParaDraft.Cli` binaries to `dist/<rid>/{app,cli}` for `win-x64`, `osx-arm64`, and `linux-x64`:

- **Windows:**
  ```powershell
  .\scripts\publish.ps1
  ```
- **macOS / Linux:**
  ```bash
  ./scripts/publish.sh
  ```

### Windows Velopack Installer

Build a framework-dependent `win-x64` Velopack installer and update packages in `Releases/`:

```powershell
.\scripts\pack-velopack.ps1 -Version 0.1.0
```

### GitHub Actions Release Pipeline

The workflow in [.github/workflows/release.yml](.github/workflows/release.yml) runs `Release` tests, publishes `win-x64`, packs Velopack installer/delta artifacts, and uploads them to GitHub Releases on `v*` tag pushes or manual `workflow_dispatch`.

## Solution Architecture

Core, expression, solver, document, IO, and tool libraries have zero Avalonia/UI dependencies, keeping all modeling, solving, and export logic reusable across both the desktop app and the headless CLI.

```text
ParaDraft2D/
├── ParaDraft2D.sln
├── Directory.Build.props
├── LICENSE
├── docs/
│   └── SPEC.md                  # Engineering specification (v1.0 design doc)
├── scripts/
│   ├── pack-velopack.ps1        # Windows Velopack installer packaging
│   ├── publish.ps1              # Cross-platform publish (PowerShell)
│   └── publish.sh               # Cross-platform publish (Bash)
├── src/
│   ├── ParaDraft.Core/          # Math, Vec2, tolerances, units, spatial index, loop finder
│   ├── ParaDraft.Expressions/   # Lexer, parser, AST, unit-aware DAG parameter evaluator
│   ├── ParaDraft.Solver/        # IConstraintSolver, Union-Find, DogLeg/LM solver, diagnostics
│   ├── ParaDraft.Document/      # CadDocument, layers, entities, constraints, annotations, undo/redo
│   ├── ParaDraft.IO/            # .p2d JSON serializer, DXF/SVG/PDF exporters, DXF/SVG/image importers
│   ├── ParaDraft.Tools/         # Interactive tools, snapping, inference, modify & pattern ops
│   ├── ParaDraft.Rendering/     # SkiaSharp viewport renderer, grid, overlays, hit-testing
│   ├── ParaDraft.App/           # Avalonia desktop UI, ViewModels, icons, Velopack updater
│   └── ParaDraft.Cli/           # Headless CLI (`paradraft`) for validation and batch export
└── tests/
    ├── ParaDraft.Core.Tests/
    ├── ParaDraft.Expressions.Tests/
    ├── ParaDraft.Solver.Tests/
    ├── ParaDraft.Document.Tests/
    ├── ParaDraft.IO.Tests/
    ├── ParaDraft.Tools.Tests/
    ├── ParaDraft.Rendering.Tests/
    └── ParaDraft.App.Tests/
```

For deeper engineering and architecture details, see [docs/SPEC.md](docs/SPEC.md) (v1.0 design specification).

## Key Dependencies

| Package | Version | Purpose |
| :--- | :--- | :--- |
| `Avalonia` (`Desktop`, `Fonts.Inter`, `Themes.Fluent`) | `12.2.2` | Cross-platform desktop UI framework |
| `SkiaSharp` | `3.116.1` | GPU 2D viewport rendering & vector PDF export |
| `ACadSharp` | `3.1.12` | Native DXF reading and writing |
| `CommunityToolkit.Mvvm` | `8.4.0` | MVVM observables and commands |
| `Velopack` | `1.2.161` | Windows installer and delta auto-updates |

## License

Licensed under the [MIT License](LICENSE). Copyright © 2026 Jan Hruby.
