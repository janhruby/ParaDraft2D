# ParaDraft2D — Implementation Plan & Specification Overview

## Goal Description

Create a standalone, offline, cross-platform 2D parametric CAD desktop application (**ParaDraft2D**) with a modern Fusion 360 + Figma hybrid UX, pure C# 2D geometric/dimensional constraint solver, unit-aware parameter expressions, clean engineering annotations, and deterministic 1:1 `DXF`, `SVG`, and `PDF` exports.

This deliverable completes the full engineering specification ([SPEC.md](SPEC.md)) and its token-compressed twin for implementing agents ([SPEC.agent.md](SPEC.agent.md)) prior to scaffolding or writing application code.

---

### Locked Architecture & Product Decisions

- **Tech Stack**: `.NET 10.0` (`net10.0`), **Avalonia UI `12.2.2`**, **SkiaSharp** (GPU viewport + vector PDF), **ACadSharp** (DXF I/O), custom deterministic SVG 1.1 writer, `CommunityToolkit.Mvvm`, `xUnit`, `Shouldly`.
- **License**: **MIT** (strictly MIT/Apache-2.0/BSD dependencies; zero GPL/LGPL packages).
- **Constraint Solver**: Pure C# 2D solver behind `IConstraintSolver` (Union-Find coincident collapse, connected-component partitioning, analytic Jacobians, Powell DogLeg + damped Levenberg-Marquardt, pivoted QR/SVD DOF + redundancy/conflict isolation, soft-target interactive drag).
- **Document Model**: Hybrid infinite 1:1 world canvas (`mm` canonical) + toggleable layers + optional scaled `PaperSheet` artboards with `TitleBlock`s.
- **v1 Scope ("Solid Mechanical v1" + "Clean Engineering Annotation v1")**:
  - Primitives: Point, Line, Polyline, Rectangles, Circles, Arcs, Slot, Regular Polygon, Construction toggle.
  - Modify Ops: Trim, Extend, Fillet, Chamfer, Offset, Mirror, Linear Pattern, Circular Pattern (`FeatureGroup` parametric regeneration).
  - Constraints: 13 geometric + 6 dimensional (driving & driven) + named parameter expression DAG.
  - Annotations: Formatted dimensions (`±` tolerances, prefix/suffix), TextNote, LeaderCallout, CenterMark, CenterLine, closed-profile HatchRegion (`Solid`, `Ansi31`, `Cross`, `Dots`).
  - I/O & CLI: `.p2d` JSON v1, `CamOnly` & `FullDrawing` presets for `DXF`/`SVG`/`PDF`, basic DXF/SVG import, calibrated PNG/JPG reference underlay, headless `ParaDraft.Cli`.
  - Deferred to v2+: B-splines/Beziers, Ellipses, vector-outlined TrueType sketch text, 3D modeling, GD&T frames, `.dwg` export.

---

## Proposed Changes

### Specifications Created

#### [NEW] [SPEC.md](SPEC.md)
Full 11-section engineering specification covering architecture, `.p2d` schema, exact residual equations for all 19 constraints, expression EBNF, tool state machines, export mappings, UI/UX layout, and verification matrix.

#### [NEW] [SPEC.agent.md](SPEC.agent.md)
Caveman-compressed specification preserving all headings, fenced code blocks, inline code spans, file paths, and numeric tolerances verbatim, validated against `SPEC.md` using `caveman-compress/scripts/validate.py` (`Valid: True`).

---

## Implementation Roadmap (For Next Phase)

```mermaid
flowchart TD
    P0["Phase 0: Solution, Core & Expressions"] --> P1["Phase 1: Pure C# 2D Constraint Solver"]
    P1 --> P2["Phase 2: Document Model & .p2d JSON"]
    P2 --> P3["Phase 3: Skia Rendering & Avalonia Shell"]
    P3 --> P4["Phase 4: Interactive Sketch Tools & HUD"]
    P4 --> P5["Phase 5: Modify Ops & FeatureGroups"]
    P5 --> P6["Phase 6: Annotations, Hatching & Sheets"]
    P6 --> P7["Phase 7: DXF / SVG / PDF I/O & CLI"]
    P7 --> P8["Phase 8: Profiling & Self-Contained Packaging"]
```

---

## Verification Plan

### Planned Verification During Code Implementation
- `dotnet test` across all 7 test projects (`ParaDraft.Core.Tests`, `ParaDraft.Expressions.Tests`, `ParaDraft.Solver.Tests`, `ParaDraft.Document.Tests`, `ParaDraft.IO.Tests`, `ParaDraft.Tools.Tests`, `ParaDraft.Rendering.Tests`).
- Finite-difference Jacobian verification (`< 1e-6`), 4-bar linkage drag sweep (`< 1e-10` residual), redundant/conflicting detection tests.
- `ACadSharp` DXF round-trip, deterministic SVG `mm` `viewBox`/arc verification, `SkiaSharp` PDF vector checks, and `paradraft` CLI end-to-end checks.
