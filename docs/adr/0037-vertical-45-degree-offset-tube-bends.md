# ADR-0037: Vertical 45-Degree Offset Tube Bends and 3D Slanted Run Resolution

## Status
Accepted

## Context
When inspecting 3D tubing models generated in AutoCAD from isometric drawings containing vertical offsets (specifically `0.5_T-AIR-001-S3H3-N_SH1-Model.pdf`), the middle branch was erroneously modeled as two 90-degree elbows connected by a vertical riser instead of the intended vertical 45-degree offset.

Vector and semantic analysis revealed the following root causes:
1. **Z-Elevation Stripping in `ToModel`**:
   In `IsoGraph.ToModel`, `EndElevation` was only assigned when `chain[0].Axis == IsoAxis.Up`. For slanted or skew runs (`IsoAxis.Skew`), `EndElevation` was discarded (`null`) and the run was flattened to 2D plan coordinates at constant elevation $a.Z$, losing its vertical elevation change.
2. **Missing 3D Slanted Run Support in `GraphBuilder`**:
   In `GraphBuilder.cs`, polylines constructed for runs with `EndElevation.HasValue` were assumed to be purely vertical risers (`r.PlanPoints[0].At(zStart)` to `r.PlanPoints[0].At(zEnd)`), collapsing 3D slanted runs to a single plan point.
3. **Spurious Vertical Riser Insertion**:
   Because the skew run was flattened to horizontal at elevation $Z_1$, while the downstream horizontal run was at elevation $Z_2$, `GraphBuilder.AddRisers` detected two coincident plan points at different elevations and synthesized a vertical riser with two 90° elbows.
4. **Collinear Segment Directional Reversal**:
   Following an offset skew, subsequent collinear horizontal segments reversed direction (turning 180° backwards) due to isolated `Sign()` evaluations that lacked context of the preceding segment's displacement.

## Decision

### 1. 3D Slanted/Skew Run Elevation Preservation in `IsoGraph.ToModel`
- In `IsoGraph.ToModel`, detect slanted 3D runs where `Math.Abs(a.Z - b.Z) >= 0.5` and `chain[0].Axis != IsoAxis.Up`.
- Assign `EndElevation = (vertical || isSlanted) ? b.Z : (double?)null`.
- Preserve both start and end plan points: `PlanPoints = vertical ? new List<Point2> { a.Plan } : new List<Point2> { a.Plan, b.Plan }`.

### 2. Multi-Point 3D Polyline Resolution in `GraphBuilder`
- In `GraphBuilder.Build`, construct 3D polylines for runs with `EndElevation.HasValue`:
  - Single plan point (`Count == 1`): pure vertical riser from `r.PlanPoints[0].At(zStart)` to `r.PlanPoints[0].At(zEnd)`.
  - Multi-point (`Count >= 2`): 3D slanted/skew run from `r.PlanPoints[0].At(zStart)` to `r.PlanPoints[r.PlanPoints.Count - 1].At(zEnd)`.
- Classify segment as `SegmentKind.Sloped` for slanted runs and `SegmentKind.Riser` for vertical runs.
- In `SplitAtTees`, gate vertical tee splitting on `run.EndElevation.HasValue && run.PlanPoints.Count == 1`.

### 3. Collinear Continuous Forward Step Propagation
- In `IsoGraph.Step`, pass `IsoResult r` and inspect collinear preceding segments (`prevSeg.Axis == s.Axis`).
- If the preceding segment advanced in direction $\vec{d}$, the contiguous subsequent segment along the same axis inherits $\vec{d}$, preventing 180° reversals.

### 4. Tubing 45-Degree Bend Geometry
- Both 45° elbows evaluate with `Angle = 45.0°` and standard tubing bending radius $R = 45.0\text{ mm}$ ($DN = 15$).
- Tangent lengths are calculated as $T = R \cdot \tan(45^\circ / 2) = 18.64\text{ mm}$, accurately trimming the incoming, slanted, and outgoing spools.

## Consequences
- The middle branch forms an exact vertical 45-degree offset with two 45° elbows ($R=45\text{ mm}$) and a 45° slanted riser.
- Spurious 90-degree risers and 180° backward hooks are completely eliminated.
- Unit tests (`Inspect_Segments_And_Geometry` and `Test_BuildPlan_Pipes_And_Elbows`) pass with exact 45.0° angles.
