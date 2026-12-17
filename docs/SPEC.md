# ParaDraft2D Engineering Specification

Version: 1.0  
Target Framework: `.NET 10.0` (`net10.0`)  
License: MIT

---

## 1. Product Overview, Goals, Non-Goals & License Policy

`ParaDraft2D` is a standalone, offline, cross-platform 2D parametric CAD desktop application built for fast mechanical sketching, technical dimensioning, engineering annotation, and fabrication-ready vector export (`SVG`, `DXF`, `PDF`). It combines Fusion-style constraint-based 2D sketching and inline numeric entry with Figma-style canvas ergonomics and zero cloud dependency.

### 1.1 Goals

- **Zero-cloud standalone binary**: Runs completely offline on Windows (`win-x64`), macOS (`osx-arm64`), and Linux (`linux-x64`) with no login, telemetry, or network requirement.
- **Fast Fusion-like 2D parametric workflow**: Live snapping, automatic constraint inference, inline floating dimension HUD while drawing, named parameters with unit-aware math formulas, and real-time geometric constraint solving.
- **Clean engineering annotation**: Driving and driven dimensions (`±` tolerances, prefixes/suffixes, precision control), leader callouts, multi-line notes, center marks, centerlines, closed-profile hatching, and optional scaled Paper Sheets with customizable title blocks.
- **Exact fabrication & documentation exports**: Native, deterministic 1:1 `DXF`, `SVG`, and vector `PDF` exports with `CamOnly` (clean cut geometry) and `FullDrawing` (annotated blueprint) presets.
- **Permissive MIT licensing**: 100% MIT-licensed application code and strictly MIT/Apache-2.0/BSD-licensed dependencies.

### 1.2 Non-Goals (Explicitly Deferred to v2+)

- 3D solid modeling, extrusions, lofts, revolves, or assemblies.
- B-splines, NURBS, Bezier curves, and ellipses (v1 supports points, lines, circles, arcs, and macro builders).
- TrueType font-to-vector-outline sketch geometry (text in v1 is annotation-only, not constrained sketch contours).
- Geometric Dimensioning and Tolerancing (GD&T) feature control frames, weld symbols, or surface finish symbols.
- Proprietary `.dwg` export or full AutoCAD round-trip block/dimension fidelity.
- Real-time multi-user cloud collaboration.

### 1.3 MIT-Only Dependency Policy & Approved Packages

Every NuGet dependency MUST use an MIT, Apache-2.0, BSD-2-Clause, or BSD-3-Clause license. GPL, AGPL, LGPL, and commercial/dual-licensed packages (such as `FluentAssertions` v8+, `netDxf` if license conflicts, or `libslvs`) are strictly forbidden.

| Package ID | Version | License | Purpose |
| :--- | :--- | :--- | :--- |
| `Avalonia` | `12.2.2` | MIT | Cross-platform UI framework |
| `Avalonia.Desktop` | `12.2.2` | MIT | Desktop windowing backend |
| `Avalonia.Themes.Fluent` | `12.2.2` | MIT | Modern dark/light Fluent styling |
| `Avalonia.Fonts.Inter` | `12.2.2` | OFL-1.1 / MIT | Embedded UI typography |
| `SkiaSharp` | `3.116.1` | MIT | GPU 2D viewport rendering & vector PDF generation |
| `ACadSharp` | `3.0.10` | MIT | Native DXF reading and writing (`AC1024`/`AC1032`) |
| `CommunityToolkit.Mvvm` | `8.4.0` | MIT | MVVM observables, commands, and messaging |
| `xunit` | `2.9.3` | Apache-2.0 | Unit and integration test runner |
| `Shouldly` | `4.3.0` | BSD-2-Clause | Readable test assertions (replaces FluentAssertions) |

*(Note: Package minor/patch versions for `SkiaSharp`, `ACadSharp`, `CommunityToolkit.Mvvm`, `xunit`, and `Shouldly` may be updated to latest compatible stable releases matching `net10.0`, while `Avalonia` family packages are pinned to `12.2.2`.)*

---

## 2. System Architecture & Solution Layout

### 2.1 Component Dependency Graph

```mermaid
flowchart TD
    App["ParaDraft.App (Avalonia UI Desktop)"] --> Rendering["ParaDraft.Rendering (SkiaSharp Canvas)"]
    App --> Tools["ParaDraft.Tools (Interactive Tools & Modify Ops)"]
    App --> IO["ParaDraft.IO (p2d / DXF / SVG / PDF / Images)"]
    App --> Document["ParaDraft.Document (Model & Undo/Redo)"]
    Cli["ParaDraft.Cli (Headless Automation & Export)"] --> IO
    Cli --> Document
    Cli --> Solver["ParaDraft.Solver (Pure C# 2D Constraint Solver)"]
    Rendering --> Document
    Rendering --> Core["ParaDraft.Core (Math, Primitives, Units, Tolerances)"]
    Tools --> Document
    Tools --> Solver
    Tools --> Expressions["ParaDraft.Expressions (Formula Parser & DAG)"]
    Tools --> Core
    IO --> Document
    IO --> Core
    Document --> Solver
    Document --> Expressions
    Document --> Core
    Solver --> Core
```

### 2.2 Strict Architectural Boundary Rules

1. `ParaDraft.Core`, `ParaDraft.Expressions`, `ParaDraft.Solver`, `ParaDraft.Document`, `ParaDraft.IO`, and `ParaDraft.Tools` MUST have zero references to `Avalonia`, `SkiaSharp` UI controls, or OS windowing APIs. (`ParaDraft.IO` uses `SkiaSharp` only for headless `SKDocument.CreatePdf` and decoding reference images.)
2. All application state mutations flow through `IUndoableCommand` transactions inside `ParaDraft.Document`.
3. Solver execution is isolated behind `IConstraintSolver` in `ParaDraft.Solver` so a native solver (e.g., an optional future plugin) can be swapped without modifying `ParaDraft.Document` or `ParaDraft.Tools`.

### 2.3 Solution Directory Layout

```text
ParaDraft2D/
├── ParaDraft2D.sln
├── Directory.Build.props
├── LICENSE
├── docs/
│   ├── SPEC.md
│   └── SPEC.agent.md
├── src/
│   ├── ParaDraft.Core/          # Vec2, tolerances, units, spatial R-tree/grid, half-edge loop finder
│   ├── ParaDraft.Expressions/   # Lexer, recursive-descent parser, AST, DAG evaluator
│   ├── ParaDraft.Solver/        # IConstraintSolver, Union-Find, DogLeg/LM, QR/SVD diagnostics
│   ├── ParaDraft.Document/      # Document, Layers, Entities, Constraints, Annotations, Sheets, UndoRedo
│   ├── ParaDraft.IO/            # .p2d JSON serializer, DXF/SVG/PDF exporters, DXF/SVG/Image importers
│   ├── ParaDraft.Tools/         # ITool state machines, snaps, inference, Trim/Fillet/Offset/Patterns
│   ├── ParaDraft.Rendering/     # SkiaSharp viewport renderer, grid, overlays, hit-testing
│   ├── ParaDraft.App/           # Avalonia 12.2.2 desktop app, ViewModels, Themes, Command Palette
│   └── ParaDraft.Cli/           # Headless CLI (`paradraft`) for CI validation and batch export
└── tests/
    ├── ParaDraft.Core.Tests/
    ├── ParaDraft.Expressions.Tests/
    ├── ParaDraft.Solver.Tests/
    ├── ParaDraft.Document.Tests/
    ├── ParaDraft.IO.Tests/
    ├── ParaDraft.Tools.Tests/
    └── ParaDraft.Rendering.Tests/
```

---

## 3. Coordinate System, Units & Numerical Tolerances

### 3.1 World & Screen Coordinate Conventions

- **Internal Canonical Unit**: Every world-space coordinate, radius, length, and paper margin stored in memory and in `.p2d` JSON is stored as IEEE-754 `double` in **millimeters (`mm`)**.
- **Angles**: Stored internally in **radians** (`double`), displayed in **degrees** (`deg`) unless the user chooses radians or uses a `rad` suffix in an expression.
- **World Space Orientation**: Right-handed 2D Cartesian plane: `+X` points right, `+Y` points **up**, counter-clockwise angles are positive (`0` rad along `+X`, `+pi/2` along `+Y`).
- **Screen Space Transform**: Avalonia/Skia screen coordinates have `+Y` pointing **down**. The viewport camera maintains `CameraState(PanX, PanY, ZoomPxPerMm)` where world `(wx, wy)` maps to screen `(sx, sy)`:

```csharp
public readonly record struct CameraState(double PanX, double PanY, double ZoomPxPerMm)
{
    public Vec2 WorldToScreen(Vec2 w, double viewportWidth, double viewportHeight) =>
        new(
            (w.X - PanX) * ZoomPxPerMm + viewportWidth * 0.5,
            viewportHeight * 0.5 - (w.Y - PanY) * ZoomPxPerMm
        );

    public Vec2 ScreenToWorld(Vec2 s, double viewportWidth, double viewportHeight) =>
        new(
            (s.X - viewportWidth * 0.5) / ZoomPxPerMm + PanX,
            (viewportHeight * 0.5 - s.Y) / ZoomPxPerMm + PanY
        );
}
```

### 3.2 Supported Display & Input Units

| Unit Token | Category | Multiplier to Canonical (`mm` or `rad`) |
| :--- | :--- | :--- |
| `mm` | Length | `1.0` |
| `cm` | Length | `10.0` |
| `m` | Length | `1000.0` |
| `in` | Length | `25.4` |
| `ft` | Length | `304.8` |
| `deg` | Angle | `Math.PI / 180.0` |
| `rad` | Angle | `1.0` |

### 3.3 Numerical Tolerance Constants

All geometry, solver, and export modules MUST reference centralized constants in `ParaDraft.Core.Tolerances`:

```csharp
namespace ParaDraft.Core;

public static class Tolerances
{
    public const double GeoEps = 1e-9;            // General geometric coincidence / zero-length check (mm)
    public const double AngleEps = 1e-9;          // Collinearity / parallel dot-product check (rad)
    public const double SolverResidualEps = 1e-10;// Convergence stop threshold for ||f(x)||_inf
    public const double SolverStepEps = 1e-12;    // Minimum parameter delta before termination
    public const double RankPivotEps = 1e-8;      // QR/SVD singular value cutoff for rank/DOF
    public const double MergePointEps = 1e-6;     // Endpoint merge & half-edge loop stitching (mm)
    public const double CurveChordTolMm = 0.01;   // Max chord sagitta when flattening arcs if required
    public const double HitRadiusPx = 8.0;        // Screen-space pointer hit-testing radius (px)
    public const double SnapRadiusPx = 12.0;      // Screen-space pointer magnetic snap radius (px)
}
```

---

## 4. Canonical Document Model & `.p2d` JSON Schema (v1)

### 4.1 Core Entity & Document Records

All document objects use immutable `Guid` identifiers (`EntityId`, `LayerId`, `ConstraintId`, `AnnotationId`, `SheetId`, `ParameterId`).

```csharp
namespace ParaDraft.Document;

public enum DisplayUnit { Millimeters, Centimeters, Meters, Inches, Feet }

public sealed class CadDocument
{
    public int SchemaVersion { get; init; } = 1;
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "Untitled";
    public DisplayUnit DefaultUnit { get; set; } = DisplayUnit.Millimeters;
    public GridSettings Grid { get; set; } = new();
    public List<Layer> Layers { get; } = [];
    public List<ParameterDefinition> Parameters { get; } = [];
    public List<SketchEntity> Entities { get; } = [];
    public List<FeatureGroup> FeatureGroups { get; } = [];
    public List<ConstraintDefinition> Constraints { get; } = [];
    public List<AnnotationEntity> Annotations { get; } = [];
    public List<PaperSheet> Sheets { get; } = [];
    public List<ReferenceImage> ReferenceImages { get; } = [];
}

public sealed class Layer
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public string Name { get; set; } = "0";
    public bool IsVisible { get; set; } = true;
    public bool IsLocked { get; set; } = false;
    public bool IsPrintable { get; set; } = true;
    public bool IsCamExportable { get; set; } = true;
    public string ColorHex { get; set; } = "#E5E7EB";
    public double LineWidthMm { get; set; } = 0.25;
}
```

### 4.2 Sketch Entity Hierarchy

Every 2D sketch primitive owns explicit `PointEntity` endpoints/centers so constraints attach cleanly to points or parent curves without special-casing geometry storage.

```csharp
public abstract class SketchEntity
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public Guid LayerId { get; set; }
    public bool IsConstruction { get; set; }
    public Guid? FeatureGroupId { get; set; } // Tracks Offset / Mirror / Pattern provenance
}

public sealed class PointEntity : SketchEntity
{
    public double X { get; set; }
    public double Y { get; set; }
    public bool IsOrigin { get; init; } // Locked world origin (0,0)
}

public sealed class LineEntity : SketchEntity
{
    public Guid StartPointId { get; set; }
    public Guid EndPointId { get; set; }
}

public sealed class CircleEntity : SketchEntity
{
    public Guid CenterPointId { get; set; }
    public double Radius { get; set; } // Positive (> GeoEps)
}

public sealed class ArcEntity : SketchEntity
{
    public Guid CenterPointId { get; set; }
    public Guid StartPointId { get; set; }
    public Guid EndPointId { get; set; }
    public double Radius { get; set; }
    public bool IsCounterClockwise { get; set; } = true;
}
```

### 4.3 Derived Feature Groups (Parametric Patterns, Offset, Mirror)

`FeatureGroup` records enable parametric regeneration when base geometry changes:
- `MirrorGroup(SourceEntityIds, MirrorLineId, GeneratedEntityIds)` — automatically maintains `Symmetric` constraints between source and mirrored points.
- `LinearPatternGroup(SourceEntityIds, DirectionX, DirectionY, Count, SpacingExpr, GeneratedEntityIds)` — updates transformed positions and creates linked equality/offset constraints.
- `CircularPatternGroup(SourceEntityIds, CenterPointId, Count, TotalAngleExpr, EqualSpacing, GeneratedEntityIds)`.
- `OffsetGroup(SourceEntityIds, OffsetDistanceExpr, SideSign, GeneratedEntityIds)`.

### 4.4 Undo/Redo Transaction Contract

```csharp
public interface IUndoableCommand
{
    string Description { get; }
    void Execute(CadDocument document);
    void Undo(CadDocument document);
}
```

- All mutations run inside `CommandHistory.Execute(IUndoableCommand cmd)` (or `BeginTransaction(name)` / `Commit()` batching multiple sub-commands into one undo step, e.g., drawing a rectangle creates 4 points, 4 lines, 4 coincidence/perpendicular/horizontal constraints, and optional driving dimensions in 1 undo step).
- Interactive dragging previews positions smoothly without pushing undo steps per mouse-move frame; `PointerReleased` commits one single `MoveEntitiesCommand` comparing pre-drag and post-drag state.
- Every `Execute` and `Undo` triggers a deterministic re-evaluation of `ParaDraft.Expressions` followed by `IConstraintSolver.Solve(...)`.

### 4.5 Closed-Profile Loop Extraction (For Hatching & CAM Validation)

To support closed-profile hatching and closed-contour checks:
1. Collect all non-construction `LineEntity`, `ArcEntity`, and `CircleEntity` segments on visible/target layers.
2. Standalone `CircleEntity` forms an immediate single-edge closed loop.
3. Merge endpoints within `Tolerances.MergePointEps`, split intersecting edges at crossing points, and build a planar half-edge graph sorted by outgoing tangent angle at each vertex.
4. Walk minimal counter-clockwise faces via next-clockwise half-edge turning (`turn-left` / minimum interior angle) to extract minimal closed boundary loops and classify outer boundaries vs inner holes using signed shoelace area and winding parity.

### 4.6 Native `.p2d` JSON File Format (v1)

Files use UTF-8 JSON with `.p2d` extension, sorted keys for clean Git diffs, and explicit `$schemaVersion: 1`.

```json
{
  "schemaVersion": 1,
  "id": "8c5d9c6e-1f42-4b5e-9d88-2b6f4e1a9012",
  "name": "MountingBracket",
  "defaultUnit": "Millimeters",
  "grid": { "majorStepMm": 10.0, "subdivisions": 5, "snapEnabled": true },
  "layers": [
    { "id": "11111111-1111-1111-1111-111111111111", "name": "Geometry", "isVisible": true, "isLocked": false, "isPrintable": true, "isCamExportable": true, "colorHex": "#E5E7EB", "lineWidthMm": 0.25 },
    { "id": "22222222-2222-2222-2222-222222222222", "name": "Dimensions", "isVisible": true, "isLocked": false, "isPrintable": true, "isCamExportable": false, "colorHex": "#60A5FA", "lineWidthMm": 0.18 }
  ],
  "parameters": [
    { "id": "33333333-3333-3333-3333-333333333331", "name": "plate_w", "expression": "80 mm", "evaluatedMm": 80.0, "comment": "Overall bracket width" },
    { "id": "33333333-3333-3333-3333-333333333332", "name": "hole_d", "expression": "plate_w / 8", "evaluatedMm": 10.0, "comment": "M10 clearance" }
  ],
  "entities": [
    { "type": "point", "id": "a0000001-0000-0000-0000-000000000001", "layerId": "11111111-1111-1111-1111-111111111111", "x": 0.0, "y": 0.0, "isOrigin": true },
    { "type": "point", "id": "a0000001-0000-0000-0000-000000000002", "layerId": "11111111-1111-1111-1111-111111111111", "x": 80.0, "y": 0.0 },
    { "type": "line", "id": "b0000001-0000-0000-0000-000000000001", "layerId": "11111111-1111-1111-1111-111111111111", "startPointId": "a0000001-0000-0000-0000-000000000001", "endPointId": "a0000001-0000-0000-0000-000000000002", "isConstruction": false }
  ],
  "constraints": [
    { "id": "c0000001-0000-0000-0000-000000000001", "kind": "Horizontal", "entityIds": ["b0000001-0000-0000-0000-000000000001"] },
    { "id": "c0000001-0000-0000-0000-000000000002", "kind": "Distance", "entityIds": ["a0000001-0000-0000-0000-000000000001", "a0000001-0000-0000-0000-000000000002"], "expression": "plate_w", "value": 80.0, "isDriving": true }
  ],
  "annotations": [],
  "sheets": [],
  "referenceImages": []
}
```

---

## 5. Pure C# 2D Constraint Solver (`ParaDraft.Solver`)

### 5.1 `IConstraintSolver` Contract

```csharp
namespace ParaDraft.Solver;

public enum SolveStatus { Converged, UnderConstrained, FullyConstrained, OverConstrainedRedundant, Conflicting, Diverged }
public enum EntityConstraintState { UnderConstrained, FullyConstrained, OverConstrained, Conflicting }

public sealed record DragTarget(Guid PointId, double TargetX, double TargetY, double Weight = 1e-3);

public sealed record SolveOptions(
    int MaxIterations = 100,
    double ResidualTol = 1e-10,
    double StepTol = 1e-12,
    bool ComputeDiagnostics = true,
    DragTarget? DragTarget = null
);

public sealed record SolveResult(
    SolveStatus Status,
    int DegreesOfFreedom,
    int Iterations,
    double MaxResidual,
    IReadOnlyDictionary<Guid, (double X, double Y)> SolvedPoints,
    IReadOnlyDictionary<Guid, double> SolvedRadii,
    IReadOnlyDictionary<Guid, EntityConstraintState> EntityStates,
    IReadOnlyList<Guid> RedundantConstraintIds,
    IReadOnlyList<Guid> ConflictingConstraintIds,
    IReadOnlyDictionary<Guid, double> DrivenDimensionValues
);

public interface IConstraintSolver
{
    SolveResult Solve(SolverSystem system, SolveOptions options);
}
```

### 5.2 Variable Vector Encoding & Structural Equations

Let the free variable vector be $\mathbf{x} \in \mathbb{R}^n$:
1. **Point Union-Find Collapse**: Before building $\mathbf{x}$, every `Coincident(p_a, p_b)` constraint merges `p_a` and `p_b` in a Disjoint-Set (Union-Find) structure. All merged points share a single canonical `(x, y)` variable pair (if any point in the equivalence class is fixed or the world origin, the entire equivalence class is constant and omitted from $\mathbf{x}$). This eliminates trivial linear equality equations, reduces $n$, and prevents singular Jacobians on connected polylines.
2. **Curve Radii**: Each `CircleEntity` adds 1 scalar variable $r > 0$. Each `ArcEntity` adds 1 scalar variable $r > 0$ plus 2 **structural** residual equations enforcing its center $C(x_c, y_c)$ and endpoints $S(x_s, y_s)$, $E(x_e, y_e)$ lie on radius $r$:
   - $f_{\text{arc},1} = (x_s - x_c)^2 + (y_s - y_c)^2 - r^2 = 0$ (or signed distance $\sqrt{(x_s-x_c)^2+(y_s-y_c)^2} - r = 0$ guarded by `hypot`)
   - $f_{\text{arc},2} = \sqrt{(x_e-x_c)^2+(y_e-y_c)^2} - r = 0$
3. **Line Length & Angle Singularity Guards**: When computing $\mathbf{u} = P_2 - P_1$ of length $L = \sqrt{dx^2 + dy^2}$, if $L < 10^{-12}$, clamp denominator to $10^{-12}$ or substitute analytic polynomial form where possible (e.g., cross-product for `Parallel` and dot-product for `Perpendicular`) so zero-length transients never emit `NaN`.

### 5.3 Complete Constraint Residual Catalog (13 Geometric + 6 Dimensional)

| Kind | Operands | Residual Equation(s) $f_k(\mathbf{x}) = 0$ | Eq Count |
| :--- | :--- | :--- | :--- |
| `Coincident` | `(P1, P2)` | Handled via Union-Find collapse (0 residuals; conflict checked if two distinct fixed points merge) | `0` |
| `Fix` | `(P1)` or `(P1, tx, ty)` | $x_1 - t_x = 0$, $y_1 - t_y = 0$ (or eliminated from $\mathbf{x}$) | `2` (or `0`) |
| `PointOnLine` | `(P, Line(A, B))` | Signed perpendicular distance: $\frac{(x_P - x_A)(y_B - y_A) - (y_P - y_A)(x_B - x_A)}{\|B - A\|}$ | `1` |
| `PointOnCircle` | `(P, Circle/Arc(C, r))` | $\sqrt{(x_P - x_C)^2 + (y_P - y_C)^2} - r = 0$ | `1` |
| `Horizontal` | `(Line(A, B))` or `(P1, P2)` | $y_B - y_A = 0$ | `1` |
| `Vertical` | `(Line(A, B))` or `(P1, P2)` | $x_B - x_A = 0$ | `1` |
| `Parallel` | `(L1(A,B), L2(C,D))` | Normalized cross product: $\frac{(x_B-x_A)(y_D-y_C) - (y_B-y_A)(x_D-x_C)}{\|B-A\|\|D-C\|} = 0$ | `1` |
| `Perpendicular` | `(L1(A,B), L2(C,D))` | Normalized dot product: $\frac{(x_B-x_A)(x_D-x_C) + (y_B-y_A)(y_D-y_C)}{\|B-A\|\|D-C\|} = 0$ | `1` |
| `Tangent` | `(Line(A,B), C(O,r))` | Signed line-to-center distance minus $r$: $\left\|\frac{(x_O-x_A)(y_B-y_A)-(y_O-y_A)(x_B-x_A)}{\|B-A\|}\right\| - r = 0$ (sign locked to initial half-plane $s \in \{-1, +1\}$) | `1` |
| `Tangent` | `(C1(O1,r1), C2(O2,r2))` | External ($s=+1$): $\|O_1 - O_2\| - (r_1 + r_2) = 0$; Internal ($s=-1$): $\|O_1 - O_2\| - |r_1 - r_2| = 0$ (mode chosen by initial proximity) | `1` |
| `Concentric` | `(C1, C2)` | Coincident centers via Union-Find: $x_{C1}-x_{C2}=0, y_{C1}-y_{C2}=0$ | `0` (UF) |
| `Equal` | `(L1, L2)` | $\|B-A\| - \|D-C\| = 0$ | `1` |
| `Equal` | `(C1, C2)` | $r_1 - r_2 = 0$ | `1` |
| `Midpoint` | `(P, Line(A, B))` | $x_P - \frac{x_A + x_B}{2} = 0$, $y_P - \frac{y_A + y_B}{2} = 0$ | `2` |
| `Symmetric` | `(P1, P2, Line(A, B))` | Midpoint on line + perpendicular bisector: $\text{PointOnLine}(\frac{P_1+P_2}{2}, L) = 0$ and $(P_2 - P_1) \cdot (B - A) / \|B-A\| = 0$ | `2` |
| `Symmetric` | `(P1, P2, Center P_c)` | $x_1 + x_2 - 2x_c = 0$, $y_1 + y_2 - 2y_c = 0$ | `2` |
| `Distance` | `(P1, P2, d)` | $\sqrt{(x_2 - x_1)^2 + (y_2 - y_1)^2} - d = 0$ | `1` |
| `Distance` | `(P, Line(A, B), d)` | Signed offset $s \cdot \frac{(x_P - x_A)(y_B - y_A) - (y_P - y_A)(x_B - x_A)}{\|B - A\|} - d = 0$ ($s$ captured at creation) | `1` |
| `HorizontalDistance` | `(P1, P2, dx)` | $(x_2 - x_1) - dx = 0$ (signed or initial-sign preserved per dim mode) | `1` |
| `VerticalDistance` | `(P1, P2, dy)` | $(y_2 - y_1) - dy = 0$ | `1` |
| `Angle` | `(L1, L2, theta)` | $\text{atan2}(\mathbf{u}_1 \times \mathbf{u}_2, \mathbf{u}_1 \cdot \mathbf{u}_2) - \theta = 0$ (wrapped to $(-\pi, \pi]$) | `1` |
| `Radius` | `(Circle/Arc, r_target)` | $r - r_{\text{target}} = 0$ | `1` |
| `Diameter` | `(Circle/Arc, d_target)` | $2r - d_{\text{target}} = 0$ | `1` |

*(Note: When `IsDriving == false` on any dimensional constraint, its residual is omitted from the solver system; after solving, the solver computes and returns its measured value in `DrivenDimensionValues`.)*

### 5.4 Five-Stage Solver Execution Pipeline

1. **Stage 1 — Union-Find Collapse & Connected Component Partitioning**:
   - Build equivalence classes for `Coincident` and `Concentric`.
   - Build bipartite graph between constraints and variable blocks; split into independent connected components (`Union-Find` over components). Each component solves independently so editing one part never disturbs disconnected geometry.
2. **Stage 2 — Analytic Jacobian Assembly**:
   - Compute exact analytic derivatives $\mathbf{J} = \frac{\partial \mathbf{f}}{\partial \mathbf{x}} \in \mathbb{R}^{m \times n}$ for every constraint row (with optional central finite-difference verification helper in unit tests).
   - Sparse or dense representation per component: components with $n \le 150$ use dense Householder/Cholesky for maximum cache locality; larger components can use sparse Cholesky/CG if needed.
3. **Stage 3 — Non-Linear Numerical Solve (Powell DogLeg + Damped LM Fallback)**:
   - Solve $\mathbf{J}^T \mathbf{J} \Delta\mathbf{x}_{GN} = -\mathbf{J}^T \mathbf{f}$ via pivoted QR or damped Cholesky; combine Cauchy steepest-descent step and Gauss-Newton step inside a trust region radius $\Delta$.
   - If DogLeg stalls or hits near-singular $\mathbf{J}$, fall back to damped Levenberg-Marquardt: $(\mathbf{J}^T \mathbf{J} + \lambda \mathbf{I})\Delta\mathbf{x} = -\mathbf{J}^T \mathbf{f}$ with adaptive damping $\lambda$.
   - Enforce positivity $r \ge \text{GeoEps}$ via step-halving line search on radius variables.
   - Stop when $\|\mathbf{f}(\mathbf{x})\|_\infty < \text{SolverResidualEps}$ or $\|\Delta\mathbf{x}\|_2 < \text{SolverStepEps}$ or `MaxIterations` reached.
4. **Stage 4 — Interactive Dragging (Soft Target Bias)**:
   - When `DragTarget` is present, append two low-weight soft equations $\sqrt{w}(x_p - x_{\text{target}}) = 0$, $\sqrt{w}(y_p - y_{\text{target}}) = 0$ with $w = 10^{-3}$ (or project onto the nullspace of $\mathbf{J}$). Hard geometric constraints always dominate soft drag targets so constrained shapes slide smoothly along valid degrees of freedom without flipping or exploding.
5. **Stage 5 — Rank, DOF, Redundancy, Conflict & Per-Entity Classification**:
   - Perform column-pivoted QR (or SVD) on $\mathbf{J}$ at the converged solution:
     - $r = \text{rank}(\mathbf{J})$ = count of diagonal pivots $|R_{ii}| > \text{RankPivotEps}$.
     - $\text{DOF} = n - r$.
     - **Redundant constraints**: If $r < m$ and $\|\mathbf{f}\|_\infty \le \text{SolverResidualEps}$, rows below the rank cutoff (or whose removal preserves $r$) are marked `RedundantConstraintIds`.
     - **Conflicting constraints**: If $\|\mathbf{f}\|_\infty > \text{SolverResidualEps}$ after convergence, run greedy/leave-one-out conflict isolation over the component's unsatisfied rows to pinpoint the minimal conflicting constraint subset (`ConflictingConstraintIds`).
     - **Per-entity state**: Compute nullspace basis $\mathbf{N} \in \mathbb{R}^{n \times (n - r)}$ from QR/SVD. A point/radius variable $x_j$ is `FullyConstrained` iff $\|\mathbf{N}_{j,:}\|_2 < 10^{-6}$. An entity (`Line`, `Circle`, `Arc`, `Point`) is `FullyConstrained` iff all its defining variables are fully constrained; `Conflicting` if touched by a conflicting constraint; `OverConstrained` if touched by a redundant constraint; otherwise `UnderConstrained`.

### 5.5 Performance Targets

- Typical sketch (50–200 constraints): **< 5 ms** full solve + diagnostics.
- Interactive drag frame budget: **< 16 ms** end-to-end (solver + spatial index update + Skia render).

---

## 6. Parameters & Math Expression Engine (`ParaDraft.Expressions`)

### 6.1 Formal EBNF Grammar

```ebnf
Expr       := AddExpr ;
AddExpr    := MulExpr ( ("+" | "-") MulExpr )* ;
MulExpr    := PowExpr ( ("*" | "/") PowExpr )* ;
PowExpr    := UnaryExpr ( "^" PowExpr )? ;
UnaryExpr  := ("+" | "-") UnaryExpr | Primary ;
Primary    := NumberWithOptUnit
            | Identifier "(" ArgList? ")"
            | Identifier
            | "(" Expr ")" ;
ArgList    := Expr ( "," Expr )* ;
NumberWithOptUnit := Number UnitToken? ;
UnitToken  := "mm" | "cm" | "m" | "in" | "ft" | "deg" | "rad" ;
```

### 6.2 Built-in Functions & Constants

- **Constants**: `pi` (`3.14159265358979323846`), `tau` (`6.28318530717958647692`).
- **Functions**: `sin(x)`, `cos(x)`, `tan(x)`, `asin(x)`, `acos(x)`, `atan2(y, x)`, `sqrt(x)`, `abs(x)`, `min(a, b, ...)`, `max(a, b, ...)`, `round(x)`, `floor(x)`, `ceil(x)`.
- **Trigonometric units**: `sin`, `cos`, `tan` accept radians (`deg` suffix converts degrees to radians automatically, e.g. `cos(45 deg) * 20 mm`). `asin`, `acos`, `atan2` return radians.

### 6.3 Unit Dimensionality & Evaluation DAG

- Parameters form a directed acyclic graph (DAG). Editing or adding a parameter runs Kahn's topological sort.
- Any cycle (e.g., `a = b + 1`, `b = a + 1`) immediately reports a diagnostic `CircularDependencyError` with the cycle path and highlights the parameter row in red without crashing the solver.
- Bare numeric literals inside a length-typed dimension or parameter default to `Document.DefaultUnit` (converted to `mm`); bare numeric literals inside an `Angle` dimension default to `deg` (converted to `rad`). Explicit unit suffixes (e.g. `2.5 in` inside an `mm` document) always override the default unit.

---

## 7. Interactive Tools, Snapping, Inference & Modify Operations (`ParaDraft.Tools`)

### 7.1 `ITool` State Machine Contract

```csharp
public interface ITool
{
    string Id { get; }
    string DisplayName { get; }
    void OnActivate(ToolContext ctx);
    void OnDeactivate(ToolContext ctx);
    void OnPointerDown(ToolPointerEvent e, ToolContext ctx);
    void OnPointerMove(ToolPointerEvent e, ToolContext ctx);
    void OnPointerUp(ToolPointerEvent e, ToolContext ctx);
    void OnKeyDown(ToolKeyEvent e, ToolContext ctx);
    void RenderOverlay(IRenderOverlay overlay, ToolContext ctx);
}
```

### 7.2 Snapping & Auto-Constraint Inference Priority

Pointer positions pass through `SnapEngine.Evaluate(worldPos, camera, document, excludeEntityIds)` using `Tolerances.SnapRadiusPx = 12.0`:
1. **Endpoint / Center Point** (existing `PointEntity`) → emits `Coincident` auto-constraint.
2. **Midpoint** of `LineEntity` or `ArcEntity` → emits `Midpoint` auto-constraint.
3. **Quadrant** (`0°`, `90°`, `180°`, `270°`) of `CircleEntity` / `ArcEntity`.
4. **Intersection** of two nearby curves → emits `PointOnLine`/`PointOnCircle` pair.
5. **Tangent / Perpendicular** inference from previous segment or nearby curve → emits `Tangent` or `Perpendicular`.
6. **Point-on-Curve** (nearest projection on `Line`, `Circle`, or `Arc`) → emits `PointOnLine` / `PointOnCircle`.
7. **Horizontal / Vertical Alignment** with existing hovered/recent vertices (dashed cyan guide line) → emits `Horizontal` / `Vertical`.
8. **Grid Snap** (lowest priority, when grid snap is enabled).

Holding **`Ctrl`** temporarily suppresses all snaps and auto-constraint creation.

### 7.3 Inline Numeric HUD (Fusion-Style Entry)

While actively drawing a primitive (e.g., Line length & angle, Rectangle width & height, Circle diameter/radius, Arc radius & sweep):
- Floating pill badges render near the cursor/preview showing live numeric values.
- Typing digits or math expressions immediately focuses the active HUD field; pressing **`Tab`** cycles between fields (e.g., `Width` ↔ `Height`, or `Length` ↔ `Angle`).
- Pressing **`Enter`** (or clicking while locked) commits the geometry **and** automatically creates driving `Distance`/`HorizontalDistance`/`VerticalDistance`/`Angle`/`Diameter`/`Radius` constraints populated with the entered expression (including parameter references like `plate_w / 2`).

### 7.4 Drawing Primitives & Macro Builders (v1)

- **Point**, **Line** (continuous chaining until `Esc` or closed loop), **Polyline**, **2-Point Rectangle**, **Center Rectangle** (with construction diagonals + center point), **Center-Radius Circle**, **3-Point Circle**, **3-Point Arc**, **Center-Start-End Arc**, **Center-to-Center Slot** (2 parallel lines + 2 tangent arcs + construction centerline), **Regular Polygon** (inscribed/circumscribed $N$-gon with $N \ge 3$).
- **Construction Toggle (`X`)**: Converts selected entities (or toggles active tool mode) between solid geometry and dashed construction geometry.

### 7.5 Modify Operations Exact Behavior

| Operation | Geometric Algorithm & Constraint Rules |
| :--- | :--- |
| **Trim (`T`)** | Click a curve segment between its two closest intersection points with any visible geometry. Compute exact parameter `t` intersections (`Line-Line`, `Line-Circle`, `Circle-Circle`). Split/shorten the target `Line` or `Arc`, or convert a `Circle` into an `Arc`; preserve still-valid constraints on surviving endpoints and add `Coincident`/`PointOnLine`/`PointOnCircle` at the trim intersection points. |
| **Extend** | Hover near an open endpoint of a `Line` or `Arc`; preview extension ray/arc to nearest intersecting boundary curve; extend endpoint and attach `PointOnLine`/`PointOnCircle`. |
| **Fillet (`F`)** | Select two intersecting/coincident lines (or shared corner vertex) and enter radius `R`. Compute tangent arc of radius `R` trimming both lines back to tangent points; add two `Tangent` constraints + two `Coincident` constraints + `Radius(R)` driving dimension. Reject if `R` exceeds either segment length. |
| **Chamfer** | Select two lines/corner; support equal distance `D`, two distances `D1×D2`, or distance-angle `D×θ`. Trim both lines and insert bevel `LineEntity` with `Coincident` endpoints and driving dimension(s). |
| **Offset (`O`)** | Select a single entity or chained connected loop; offset perpendicular by signed distance `d`. Lines offset parallel; circles/arcs offset concentrically with radius `r ± d` (clamp/omit elements collapsing to radius $\le 0$); trim/extend adjacent offset segments at miter intersections; link via `OffsetGroup` and driving offset parameter. |
| **Mirror** | Select source entities + construction/solid mirror line. Generate mirrored entities connected via `MirrorGroup` and `Symmetric` constraints. |
| **Linear Pattern** | Select source entities, direction vector (or X/Y axis), count `N`, spacing `S` (and optional 2nd axis). Create `LinearPatternGroup` with parametric spacing/count. |
| **Circular Pattern** | Select source entities, center point, count `N`, total angle `θ` (default `360 deg`). Create `CircularPatternGroup`. |

---

## 8. Annotations, Dimensions & Paper Sheets

### 8.1 Dimension Formatting

Every dimensional constraint (`IsDriving = true` or `false`) renders on the canvas as a dimension annotation with configurable properties:
- `DisplayUnitOverride`: Inherit document unit or override (`mm`, `in`, etc.).
- `DecimalPlaces`: Integer `0..6` (default `2`), `SuppressTrailingZeros` (`bool`).
- `Prefix` / `Suffix` (e.g., `"2x Ø"` or `" THRU"`).
- `ToleranceMode`: `None`, `Symmetric` (`±0.05`), `Deviation` (`+0.10 / -0.02`), `Limits`.
- `ShowExpressionName`: Optionally display `plate_w = 80.00` or just `80.00`.

### 8.2 Non-Constraint Annotations

- **`TextNote`**: Multi-line UTF-8 text box anchored at world `(x, y)`, configurable font size (`mm`), rotation, alignment (`Left`/`Center`/`Right`), and optional box border.
- **`LeaderCallout`**: Multi-segment polyline leader with arrow/dot terminator pointing to an anchor coordinate/entity + multi-line text label.
- **`CenterMark`**: Crosshair ticks placed automatically or manually at circle/arc centers, with optional gap and extension lines.
- **`CenterLine`**: Bisector centerline between two parallel lines or opposite arc edges.
- **`HatchRegion`**: Bound to a closed loop extracted via Section 4.5 (updates automatically if the parametric boundary changes). Patterns: `Solid`, `Ansi31` (45° parallel lines), `Cross` (45° + 135°), `Dots`. Configurable scale (`0.1..10.0`), angle (`deg`), and color/opacity.

### 8.3 Paper Sheets / Artboards & Title Blocks

- Users can optionally add one or more `PaperSheet` objects positioned anywhere on the infinite 1:1 world canvas (never mandatory; users can draft purely on the infinite canvas).
- `PaperSheet` properties: `Name`, `StandardSize` (`A4`, `A3`, `Letter`, `Tabloid`, `Custom`), `Orientation` (`Portrait`/`Landscape`), `WidthMm`, `HeightMm`, `OriginX`, `OriginY`, `ScaleNumerator` & `ScaleDenominator` (e.g., `1:1`, `1:2`, `2:1`), `MarginMm`, and `TitleBlock`.
- `TitleBlock` fields: `Title`, `PartNumber`, `Revision`, `Author`, `Date`, `Material`, `Units`, `ScaleText` (auto-filled), `SheetIndexText` (`1 / 1`). Rendered in bottom-right corner inside sheet margins using crisp vector lines and text.
- **Layer Visibility Presets**: Quick one-click workspace toggle between **Design View** (all sketch constraints, construction lines, annotations) and **Clean CAM View** (hides construction geometry, constraints, dimensions, and sheets to preview pure cut paths).

---

## 9. Import & Export Specifications (`ParaDraft.IO`) & Headless CLI (`ParaDraft.Cli`)

### 9.1 Export Presets

Every exporter (`Dxf`, `Svg`, `Pdf`) accepts an `ExportOptions` record:
- `ExportPreset.CamOnly`: Exports ONLY non-construction `LineEntity`, `CircleEntity`, `ArcEntity` on layers where `IsVisible && IsCamExportable`. Excludes dimensions, annotations, constraints, construction lines, center marks, hatching, and paper sheet borders. Always exports at strict **1:1 world scale**.
- `ExportPreset.FullDrawing`: Exports all visible `IsPrintable` layers including geometry, dimensions, text notes, leaders, center marks, centerlines, hatches, and (if a `PaperSheet` is selected) the sheet frame and title block scaled to the sheet's paper size.

### 9.2 DXF Export (`ACadSharp`, MIT)

- Supports `AC1024` (AutoCAD 2010, widest CAM compatibility) and `AC1032` (AutoCAD 2018+). Default: `AC1024`.
- Sets `$INSUNITS` header variable (`4` for `mm`, `1` for `in`, `5` for `cm`, `6` for `m`).
- Maps each document `Layer` to an ACadSharp `Layer` preserving name and AutoCAD Color Index / true color.
- Entity mapping (NO polygonization of curves):
  - `LineEntity` → `ACadSharp.Entities.Line`
  - `CircleEntity` → `ACadSharp.Entities.Circle`
  - `ArcEntity` → `ACadSharp.Entities.Arc` (converted to center + radius + start/end angles in degrees, CCW)
  - `TextNote` / `LeaderCallout` → `MText` + `Leader`
  - `Dimension` → `AlignedDimension` / `RadialDimension` / `DiametricDimension` / `Angular2LineDimension`
  - `HatchRegion` → `Hatch` with boundary loop and pattern lines.

### 9.3 SVG Export (Custom Deterministic SVG 1.1 Writer)

- Writes clean, deterministic UTF-8 XML with exact physical units on root `<svg>`: e.g. `width="210mm" height="297mm" viewBox="0 0 210 297"` (so laser cutters like LightBurn, Glowforge, and Inkscape load at **exact 1:1 mm** without 96 DPI vs 72 DPI scaling errors).
- Groups entities by layer: `<g id="layer-Geometry" stroke="#000000" stroke-width="0.25" fill="none">`.
- Y-axis inversion (`y_svg = boundsMaxY - y_world` or sheet height transform) applied directly to coordinate attributes so `<text>` nodes never appear upside down.
- Entity mapping:
  - `LineEntity` → `<line x1="..." y1="..." x2="..." y2="..."/>`
  - `CircleEntity` → `<circle cx="..." cy="..." r="..."/>`
  - `ArcEntity` → `<path d="M sx sy A r r 0 largeArc sweep ex ey"/>` (true SVG elliptical arc command, never polyline approximated; split $> 180^\circ$ / $360^\circ$ edge cases cleanly).
  - Optional `HairlineMode` (`stroke-width="0.01mm"`) for laser-cutter vector scoring/cutting.

### 9.4 PDF Export (`SkiaSharp` `SKDocument.CreatePdf`)

- Vector PDF output (`72` points per inch, `1 mm = 72.0 / 25.4 pt`).
- Supports exporting:
  - **Single or Multi-Page `PaperSheet` PDF**: Each selected sheet becomes a PDF page sized exactly to `Sheet.WidthMm × Sheet.HeightMm` with sheet scale applied (`1:N`).
  - **Auto-Fit Bounds PDF**: When no `PaperSheet` exists, tightly wraps visible geometry bounds + configurable margin (`10 mm` default) at `1:1` scale (or fit-to-page).
- All geometry, hatching, dimensions, and TrueType text render as sharp resolution-independent vector paths and PDF text objects.

### 9.5 Imports & Reference Images

- **DXF Import**: Reads `LINE`, `CIRCLE`, `ARC`, `LWPOLYLINE`, `POLYLINE` (including bulge arcs), and `MTEXT` via `ACadSharp`; converts units via `$INSUNITS` to `mm`; optionally auto-merges coincident endpoints within `MergePointEps`.
- **SVG Import**: Parses `<line>`, `<circle>`, `<rect>`, `<polyline>`, `<polygon>`, and `<path>` (`M`, `L`, `H`, `V`, `A`, `Z` commands; flattens any cubic/quadratic `C`/`Q` Beziers into circular biarcs or line segments with `CurveChordTolMm`); respects SVG `viewBox` and physical `mm`/`in`/`px` units (`96 DPI` fallback).
- **Reference Image Underlay**: Embeds or links `PNG`/`JPG` onto a dedicated underlay layer with adjustable opacity (`0.1..1.0`), lock toggle, and a **2-Point Scale Calibration Tool** (pick two points on the image, enter real distance e.g. `42.5 mm`, auto-scales image pixels to exact world `mm`).

### 9.6 Headless CLI (`ParaDraft.Cli`)

Binary `paradraft` enables CI verification, automated test suites, and batch CAM generation:
- `paradraft validate <file.p2d>` — parses expressions, runs constraint solver, prints JSON report (`status`, `dof`, `maxResidual`, `conflictingIds`), returns exit code `0` if converged without conflicts, non-zero otherwise.
- `paradraft export <file.p2d> --format dxf|svg|pdf --preset cam|drawing --out <path> [--sheet <name>]`
- `paradraft set-param <file.p2d> <name>=<expr> --save <out.p2d>`

---

## 10. Rendering Engine & Modern UI/UX Specification (`ParaDraft.Rendering`, `ParaDraft.App`)

### 10.1 SkiaSharp Canvas & Spatial Hit-Testing

- Custom Avalonia control `CadViewportControl` implements `ICustomDrawOperation` rendering directly into Avalonia's Skia lease (`ISkiaSharpApiLeaseFeature`) for 60+ FPS hardware-accelerated pan/zoom.
- Screen-space stroke widths stay crisp regardless of zoom (world strokes optionally switch between screen-constant hairline px and physical `LineWidthMm` "Print Lineweights" preview).
- **Spatial Index**: Dynamic uniform grid / R-tree rebuilt incrementally on document changes so pointer hover, hit-testing (`HitRadiusPx = 8.0`), and frustum culling stay `< 1 ms` even at 10,000+ entities.

### 10.2 Theme & Constraint-State Color Tokens

| Semantic Token | Dark Theme Hex | Light Theme Hex | Visual Meaning |
| :--- | :--- | :--- | :--- |
| `CanvasBackground` | `#121418` | `#F8FAFC` | Infinite viewport background |
| `GridMinor` / `GridMajor` | `#1E222A` / `#2A303C` | `#E2E8F0` / `#CBD5E1` | Adaptive world grid |
| `UnderConstrained` | `#60A5FA` (Blue) | `#2563EB` (Blue) | Geometry still has $> 0$ DOF |
| `FullyConstrained` | `#E5E7EB` (Crisp White) | `#0F172A` (Near Black) | Locked geometry ($0$ DOF) |
| `OverConstrained` | `#F59E0B` (Amber) | `#D97706` (Amber) | Redundant constraint warning |
| `Conflicting` | `#EF4444` (Red) | `#DC2626` (Red) | Unsolvable conflicting constraint |
| `Construction` | `#F59E0B` dashed | `#D97706` dashed | Reference/construction lines |
| `Selected` | `#38BDF8` + glow | `#0284C7` + glow | Active selection |
| `SnapGlyph` | `#22C55E` (Green) | `#16A34A` (Green) | Snap / inference badge & guides |

### 10.3 Fusion + Figma Hybrid Workspace Layout

```text
┌────────────────────────────────────────────────────────────────────────────┐
│ [File Tabs: Bracket.p2d* | Plate.p2d | +]        [Design | CAM] [Export ▾] │
├────────────────────────────────────────────────────────────────────────────┤
│ [Select] [Pt][Line][Rect][Circ][Arc][Slot] | [Trim][Fillet][Offset][Mirr]  │
│ [Coinc][H][V][Par][Perp][Tan][Eq][Fix]     | [Dim][Text][Leader][Hatch][◫] │
├───────────────┬────────────────────────────────────────┬───────────────────┤
│ LEFT PANEL    │                                        │ RIGHT INSPECTOR   │
│ ▸ Parameters  │                                        │ Selection Props   │
│   plate_w=80  │           SKIA 2D VIEWPORT             │  - Length / Pos   │
│   hole_d=10   │     (Inline Numeric HUD at cursor)     │  - Layer / Width  │
│ ▸ Layers      │     (Constraint badges on curves)      │  - Construction   │
│   ● Geometry  │                                        │  - Dim Tolerance  │
│   ● Dims      │                                        │  - Sheet Settings │
│ ▸ Sheets      │                                        │                   │
│   A4 (1:1)    │                                        │ Active Constraints│
├───────────────┴────────────────────────────────────────┴───────────────────┤
│ [DOF: Fully Constrained (0) ✓]  X: 40.00 mm  Y: 12.50 mm  Unit: mm  Snap  │
└────────────────────────────────────────────────────────────────────────────┘
```

- **Status Bar DOF Indicator**: Clicking `[DOF: Under Constrained (3)]` highlights all under-constrained entities on canvas; clicking `[Conflicting (2)]` isolates and zooms to conflicting constraints.
- **Selection Semantics**:
  - Left-to-right drag: **Window Selection** (solid blue box, selects entities completely inside).
  - Right-to-left drag: **Crossing Selection** (dashed green box, selects entities touched or inside).
- **Keyboard Shortcuts & Command Palette**:
  - `Ctrl+K`: Fuzzy Command Palette (searches all tools, constraints, parameters, layers, and export actions).
  - `S`: Cursor-centered Quick Radial/Shortcut Menu.
  - `L` (Line), `R` (Rectangle), `C` (Circle), `A` (Arc), `D` (Dimension), `T` (Trim), `F` (Fillet), `O` (Offset), `X` (Construction), `Ctrl+Z`/`Ctrl+Y` (Undo/Redo), `Delete` (Delete), `Esc` (Cancel tool/selection).
  - Middle-drag or `Space+Left-drag` (Pan), Scroll wheel (Zoom to cursor), Double-click middle button or `Z+F` (Zoom to Fit).
- **Settings Persistence**: Theme, recent files, custom shortcuts, grid defaults, and panel layout saved offline in `%APPDATA%/ParaDraft2D/settings.json` (Windows), `~/.config/ParaDraft2D/settings.json` (Linux), `~/Library/Application Support/ParaDraft2D/settings.json` (macOS).

---

## 11. Phased Implementation Roadmap & Verification Plan

### 11.1 Implementation Phases

| Phase | Scope & Deliverables | Exit Criteria / Verification |
| :--- | :--- | :--- |
| **Phase 0: Solution & Core** | Create `.sln`, `Directory.Build.props` (`net10.0`, nullable, warnings-as-errors), `ParaDraft.Core` (`Vec2`, `Tolerances`, units, spatial index, loop finder), `ParaDraft.Expressions`. | Expression DAG unit tests, cycle detection tests, unit conversion & half-edge loop extraction tests pass (`dotnet test`). |
| **Phase 1: Constraint Solver** | Implement `ParaDraft.Solver` (`IConstraintSolver`, Union-Find, all 19 constraints' residuals + analytic Jacobians, DogLeg/LM, QR/SVD DOF & conflict isolation, drag bias). | Golden solver benchmark matrix passes (four-bar linkage, tangency triangle, symmetric bracket, redundant/conflicting detection, `< 5ms` for 200 constraints). |
| **Phase 2: Document & `.p2d` I/O** | Implement `ParaDraft.Document` (entities, layers, parameters, sheets, `IUndoableCommand` history) and `.p2d` JSON serializer in `ParaDraft.IO`. | Undo/redo invariant tests and lossless `.p2d` round-trip serialization tests pass. |
| **Phase 3: Skia Rendering & Shell** | Build `ParaDraft.Rendering` (`CadViewportControl`, adaptive grid, constraint badges, theme tokens) and `ParaDraft.App` (Avalonia `12.2.2` main window, tabs, panels, status bar, `Ctrl+K`). | Headless Skia bitmap regression renders match golden baselines; app launches cleanly offline on desktop. |
| **Phase 4: Interactive Sketch Tools** | Implement `ParaDraft.Tools`: Select (window/crossing), Point, Line, Polyline, Rectangles, Circles, Arcs, Slot, Polygon, SnapEngine, auto-constraints, Inline Numeric HUD, Dragging. | Simulated pointer/key state-machine tests create fully constrained profiles with inline expressions and undo in single transactions. |
| **Phase 5: Modify Operations** | Implement Trim, Extend, Fillet, Chamfer, Offset, Mirror, Linear Pattern, Circular Pattern with parametric `FeatureGroup` regeneration. | Modify operation tests verify exact intersections, constraint preservation, and parametric group updates when base dims change. |
| **Phase 6: Annotations & Sheets** | Implement Dimension formatting/tolerances, TextNote, LeaderCallout, CenterMark, CenterLine, HatchRegion, PaperSheet, TitleBlock, Design vs CAM view toggle. | Closed-profile hatch updates automatically on parameter edit; sheet scale and title block fields compute accurately. |
| **Phase 7: Fabrication I/O & CLI** | Implement DXF exporter/importer (`ACadSharp`), deterministic SVG 1.1 exporter/importer, vector PDF exporter (`SkiaSharp`), reference image calibration, and `ParaDraft.Cli`. | DXF/SVG/PDF round-trip & geometry verification tests confirm true arcs (`ARC`/`<path d="A...">`), exact `1:1` mm dimensions, and `CamOnly` exclusion of annotations. |
| **Phase 8: Polish & Packaging** | Performance profiling (`< 16ms` drag), accessibility/shortcut audit, settings persistence, self-contained single-file publish scripts (`win-x64`, `osx-arm64`, `linux-x64`). | All unit, integration, CLI, and headless render tests pass; self-contained binaries launch with zero external runtime dependencies. |

### 11.2 Golden Verification Matrix (Mandatory Test Suites)

1. **Solver Golden Tests (`ParaDraft.Solver.Tests`)**:
   - Analytic vs finite-difference Jacobian verification (`max error < 1e-6`) for all 19 constraint types.
   - Four-bar crank-rocker linkage continuous drag sweep (360° step test, `max residual < 1e-10`).
   - Line-circle-arc tangent chain + symmetric slotted bracket (`DOF == 0` verified).
   - Redundant constraint test (e.g., rectangle with 4 `Perpendicular` + `Horizontal` reports `OverConstrainedRedundant`, `DOF == 0`).
   - Conflicting constraint test (e.g., triangle with `30 mm`, `40 mm`, `90 mm` side lengths reports `Conflicting` and identifies the conflicting constraints).
2. **Round-Trip & Export Verification (`ParaDraft.IO.Tests`)**:
   - `.p2d` JSON save → load → re-solve produces identical coordinates within `1e-12`.
   - `CamOnly` SVG export contains zero `<text>` or dimension elements and exact `mm` `viewBox` + `<path d="M ... A ...">` for arcs.
   - `ACadSharp` DXF export → re-read verifies `AcadVersion.AC1024`, `$INSUNITS == 4`, true `Arc`/`Circle`/`Line` counts, and exact radii/endpoints within `1e-9`.
   - `SkiaSharp` PDF export produces valid `%PDF-` header, exact page point dimensions (`210 mm = 595.276 pt` for A4 width), and non-empty vector streams.
3. **End-to-End Headless CLI Verification (`ParaDraft.Cli`)**:
   - Automated script creates/mutates parameter via `paradraft set-param`, validates via `paradraft validate`, and exports `dxf`, `svg`, and `pdf` with exit code `0`.
