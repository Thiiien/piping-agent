# ADR-0036: Pipe Spool Blocks, Directional Reducer Orientation, and BOM-Constrained Reconciliation

## Status
Accepted

## Context
When inspecting 3D piping models generated in AutoCAD from isometric drawings (notably `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`), four critical fidelity and user inspection defects were observed:
1. **False Terminal Valves at Open Ends**:
   Geometric symbol classification erroneously inferred `tube_ball_valve` at open ends (e.g. continuation arrowheads, vent/drain stubs, sheet match lines) because forward lines (arrows, leader lines, frame lines) exceeded heuristic thresholds, creating 3 valves on a drawing whose BOM and annotations contained only 1 valve (`MV-4102`).
2. **Reversed Reducer Cone and Inverted Spool Sizing**:
   The concentric reducer cone between the 1/2" main branch and the 1/4" instrument riser had its orientation inverted ($DN_{NEAR}$ and $DN_{FAR}$ swapped), causing the big end to face North towards the 1/4" elbow instead of South towards the 1/2" tee. Consequently, `PortToPortAssembler` propagated $DN=15$ ($OD=12.7\text{ mm}$) onto the downstream 1/4" pipe spool (`seg-005`), leaving an open axial gap and producing incorrect diameter geometry.
3. **Inconsistent Tubing Bend Radii**:
   Elbows along tubing lines require exact bending radii matching instrumentation benders ($R=24\text{ mm}$ for 1/4" tubing $DN=8$, $R=45\text{ mm}$ for 1/2" tubing $DN=15$).
4. **Missing Object Properties on Pipe Spools**:
   AutoCAD `AcadBuilder` only encapsulated fittings (`ComponentItem`, `ElbowItem`, `TeeItem`) into AutoCAD `BlockReference`s with `BlockTableRecord` attributes. Pipe spools (`PipeItem`) were emitted as raw `Solid3d` entities without block identity, depriving users of editable parameters (`TAG`, `PART_NUMBER`, `DN`, `OD`, `LENGTH`, `PORT_A`, `PORT_B`).

## Decision

### 1. BOM-Constrained Component Reconciliation and Non-Invasive Terminal Classification
- In `SymbolClassifier.ClassifyTerminal`, open ends without explicit valve text tags (`MV-`, `HV-`, `V-`, `VALVE`, `BV-`) are strictly classified as `open_end` (`continuation` or `unconnected`). Heuristic line counts (such as arrowheads or border lines) will no longer trigger automatic valve synthesis.
- In `IsoGraph.InferTerminalComponents`, terminal components reconcile against BOM valve counts (`bomValvesCount`). If the model already contains all valves enumerated in the BOM, spurious terminal fittings are suppressed.
- The actual drawing tag (e.g. `MV-4102`) is extracted from proximal text and assigned as `comp.Tag`.

### 2. Directional Reducer Orientation & Topological Port Alignment
- In `BuildPlan.Create`, for `NodeKind.Reducer`, the canonical axis vector `Axis` is defined to point strictly from `pipeLarge` towards `pipeSmall` (`dirToSmall = Direction(node, pipeSmall, nodes)`).
- Port A (`Position - Axis * (H / 2)`) faces `pipeLarge`: $DN_{NEAR} = dnLarge$, $OD_{NEAR} = pipeLarge.Od$.
- Port B (`Position + Axis * (H / 2)`) faces `pipeSmall`: $DN_{FAR} = dnSmall$, $OD_{FAR} = pipeSmall.Od$.
- `AcadBuilder` constructs the ACIS frustum with base radius $rNear = OD_{NEAR}/2 \ge rFar = OD_{FAR}/2$, aligning base to Port A and top to Port B.
- In `BuildPlanExtras.AddExtras`, duplicate reducers retain their topologically resolved `Dims` to prevent overwriting from non-directional heuristic estimates.
- Downstream tubing spools (`seg-005`) snap to Port B with exact 1/4" size ($DN=8, OD=6.35\text{ mm}$) and 0 mm gap.

### 3. Tubing Bend Radii Standardization
- Standardized instrumentation tubing bend radii across `GraphBuilder`:
  - $DN \le 8$ (1/4"): $R = 24.0\text{ mm}$ (center-to-end tangent $24.0\text{ mm}$ for 90°).
  - $DN = 15$ (1/2"): $R = 45.0\text{ mm}$ (center-to-end tangent $18.64\text{ mm}$ for 45°, $45.0\text{ mm}$ for 90°).

### 4. Pipe Spool Block Encapsulation and Block Attributes
- In `AcadBuilder`, all `PipeItem` elements are packaged as native AutoCAD `BlockReference`s named `PIPE_<LineTag>_<SpoolId>` (e.g. `PIPE_AIR001_seg_005`).
- Each block contains a full suite of editable `AttributeDefinition` and `AttributeReference` entries:
  - `TAG`: Line tag and segment identifier (e.g. `0.5_T-AIR-001-S3H3-N_SH1:seg-005`).
  - `PART_NUMBER`: Component identifier (e.g. `PIPE_DN8`).
  - `DN`: Nominal size (e.g. `8`).
  - `OD`: Outside diameter in mm (e.g. `6.4`).
  - `LENGTH`: Exact cut length in mm (e.g. `109.6`).
  - `PORT_A`: Port coordinate, size, and connected mate (e.g. `A@83,1541.4,795.8 (DN8, OD6.3) -> comp-001:B`).
  - `PORT_B`: Port coordinate, size, and connected mate (e.g. `B@83,1651,795.8 (DN8, OD6.3) -> node-005:B`).
  - `PORT_BRANCH`: `N/A`.

## Consequences
- Single authentic valve `MV-4102` is modeled; all phantom valves at continuation stubs are eliminated.
- Reducer properly tapers from DN15 (South) to DN8 (North); downstream piping and elbows are accurately sized as 1/4" tubing.
- Zero gaps in the assembly line: every port connection is closed with $0\text{ mm}$ tolerance.
- Users can click any pipe spool or fitting in AutoCAD to view and edit dimensional attributes and connectivity in the Properties palette.
