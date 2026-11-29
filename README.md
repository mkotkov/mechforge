# MechForge — Engineering PDM & CAD Automation Workspace

**MechForge** is a C# (.NET 10) and WPF desktop application for designing stepped shafts inside multi-mechanism machine assemblies (`Mechanism -> MechanismConnection -> SubAssembly -> Part -> ShaftPart`), validating engineering & manufacturing rules in real time, and automating 3D part generation via **SolidWorks COM API** (with an autonomous `FakeCadService` simulator when SolidWorks is not installed).

## Solution Architecture

```text
MechForge.slnx
├── MechForge.Core          Pure domain model, DDD Value Objects, BOM & kinematic graph,
│                              polymorphic shaft features, standards, validation engine, async runner
├── MechForge.Persistence   Normalized relational EF Core (SQLite) with TPH inheritance,
│                              split CAD tables (CadExports, CadMassProperties, CadFiles BLOB),
│                              and atomic JSON storage
├── MechForge.Cad           SolidWorks COM late-binding adapter, autonomous FakeCadService
│                              with analytical IMassProperty & PNG thumbnail renderer, AdaptiveCadService
├── MechForge.Wpf           Modern MVVM WPF UI (CommunityToolkit.Mvvm), custom 2D ShaftPreview
│                              canvas with bearing overlay & zoom, DI host (Microsoft.Extensions.Hosting)
└── MechForge.Tests         xUnit unit & integration test suite (Core, Persistence, CAD)
```

## Key Features Across All 5 Stages

1. **Stage 1 — Core Domain & Engineering Validation (`MechForge.Core`)**:
   - **DDD Value Objects**: `PositiveDimension` and `TorqueLoad` ($d_{\min} = \sqrt[3]{\frac{16T}{\pi[\tau]}}$).
   - **BOM & Kinematic Graph**: `Mechanism` $\rightarrow$ `MechanismConnection` (gear ratio $i$, efficiency $\eta$, torque propagation $T_2 = T_1 \cdot i \cdot \eta$) $\rightarrow$ `SubAssembly` (mass aggregation) $\rightarrow$ `Part` (`ShaftPart` or `StandardPart` bearings/gears).
   - **Polymorphic Shaft Features**: `ShaftFeatureBase` with `KeywayFeature`, `ChamferFeature`, and `FilletFeature`.
   - **Context-Aware Validation**: checks torsional minimum diameter, Ra40/GOST 6636 standard diameters, 5 mm bearing seat rule, shoulder heights, fillet radii, DIN 6885 keyway dimensions, slenderness $L/d$, and **sub-assembly bearing mountability** (ensuring bearings can physically slide onto their seats without hitting larger steps).
   - **Standard Shaft Templates**: Reducer Input Shaft, Intermediate Shaft, and Output Shaft presets.

2. **Stage 2 — Normalized Relational Persistence & JSON (`MechForge.Persistence`)**:
   - **EF Core + SQLite**: normalized relational schema (`Projects`, `Mechanisms`, `MechanismConnections`, `SubAssemblies`, `Parts` with TPH, `ShaftSteps`, `ShaftFeatures` with TPH).
   - **Split CAD Tables**: `CadExports`, `CadMassProperties`, and isolated `CadFiles` (`PartFileBinary` BLOB + `PreviewImagePng` BLOB) loaded lazily on demand.
   - **Atomic JSON Persistence**: crash-safe `.tmp` write + atomic move.

3. **Stage 3 & 4 — Modern WPF UI & Interactive 2D Blueprint (`MechForge.Wpf`)**:
   - Light cool-gray minimalist dashboard (`#F5F6F8`), rounded cards, pill navigation tabs, live KPI badges, Product BOM `TreeView`, step editor `DataGrid`, feature tabs (`Keyways`, `Chamfers`, `Fillets`), and custom `ShaftPreview` canvas with zoom, centerlines, keyway slots, and mounted bearing overlays.

4. **Stage 5 — Bidirectional SolidWorks Integration (`MechForge.Cad`)**:
   - `SolidWorksCadService` uses COM late-binding (`SldWorks.Application`) to build `.SLDPRT` models and read back `IMassProperty` (mass, volume, surface area, center of mass, axial moment of inertia $I_{xx}$) and preview thumbnails.
   - `FakeCadService` provides full offline simulation, analytical `IMassProperty`, and rendered PNG preview thumbnails when SolidWorks is unavailable.

## Quick Start

```bash
dotnet restore MechForge.slnx
dotnet test MechForge.slnx -c Release
dotnet run --project MechForge.Wpf/MechForge.Wpf.csproj
```
