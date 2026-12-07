# ADR-0051: Parametric 3D Instruments, Branch Makeup Trimming, and Port Marker Layering

- **Status**: Accepted
- **Date**: 2026-11-25
- **Drivers**: AutoCAD 3D visual & topological audit of `0.5_T-GHe-001-S6G3-N(Cont.1)_SH4-Model`

## Context

Visual inspection of built 3D DWG output inside AutoCAD revealed three structural CAD defects:
1. Instruments (`PG-210`, Pressure Gauge) fell into the generic `VALVE` layer (Red #1) and shared the `olet`/`nipple` single-cylinder frustum routine in `AcadBuilder.cs`, creating an oversized blunt red cylinder.
2. Intermediate nodes along multi-anchor collinear chains were left un-reconciled in `IsoGraph.Walk()`, causing anchor paths to fold back on themselves and leaving vertical risers disconnected above horizontal tees (`RunAxis == BranchDirection`).
3. Short skew branches connecting a Tee branch directly to an adjacent Elbow overshot the Elbow tangent because `GraphBuilder.CheckTrims` trimmed the segment proportionally while `BuildPlan.PlanNode` used the untrimmed nominal `centerToBranch`.
4. Port Marker rings (`PortRing`) defaulted onto `PA-...-PORT` always visible, cluttering shaded 3D inspection views.

## Decision

1. **Instrument Layer & 3D Geometry**: Route `instrument` and `instrument_gauge` to the dedicated `INSTRUMENT` layer (Yellow #2) and build a dedicated multi-part parametric solid (hex adapter nut + upright neck stem + circular dial housing with bezel).
2. **Proportional Multi-Anchor Reconciliation & Tree Coordinate Sync**: Update `IsoGraph.ReconcileChain` to distribute missing dimension spans proportionally by `PaperLength` across all segments in a constrained chain, avoid clobbering already-reconciled axes in Pass 2, and add a tree BFS coordinate sync pass after anchor reconciliation so child risers/branches inherit updated coordinates.
3. **Tee Center-to-Branch Makeup**: Trim `TeeItem.CenterToBranch` by the actual trimmed distance on the branch segment in `BuildPlan.PlanNode` so Tee branches mate seamlessly tangent-to-tangent with adjacent Elbows.
4. **MEP Color Standardization & Port Marker Layer**: Standardize MEP layer colors (`PIPE` Magenta #6, `FITTING`/`ELBOW`/`TEE` Cyan #4, `FLANGE` Blue #5, `INSTRUMENT` Yellow #2, `VALVE` Red #1) and isolate open/connected port rings to `PIPE_PORTS_OPEN` / `PIPE_PORTS_CONNECTED`, controlled by `BuildOptions.ShowPortMarkers` (default `false` layer visibility off, toggleable in Piping 3D Build Studio).

## Consequences

- Pressure gauges and instruments appear as recognizable 3D yellow gauges with zero red cylinder confusion.
- Zero internal disconnections between risers, tees, and skew elbows.
- Shaded AutoCAD views are clean by default while allowing one-click inspection of port rings via layer controls or Build Studio checkbox.
- **Đính chính bổ sung (2026-12-01)**: Đồng bộ `BuildPlanExtras` bật `OverlapsPipe = true` cho `instrument` gắn theo nhánh phụ (`BranchDirection`), đồng thời giữ cổng `BRANCH`/`HOST` của `olet` tại tim nối gốc nhánh (`c.Position`, khớp đầu đoạn ống nhánh với `gap = 0`) trong khi thân khối 3D của `olet` trong `AcadBuilder` bám từ vỏ ngoài ống chính (`RUNOD/2`) để vừa khít topology vừa chuẩn hình học 3D.
