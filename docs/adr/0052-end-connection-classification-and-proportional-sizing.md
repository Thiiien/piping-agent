# ADR-0052: End Connection Classification, DN Disambiguation, and Proportional Sizing

- **Status**: Accepted
- **Date**: 2026-11-25
- **Drivers**: Field observation that valves on small-bore/tubing runs rendered disproportionately larger than adjacent pipes

## Context

Inspection of size parsing and 3D CAD valve geometry across the pipeline uncovered four root causes of oversized valves relative to pipes:
1. `NominalSize.ExtractDn` matched bare 2-4 digit numbers (such as pressure ratings `150#`, `300#`, `600#` or line numbers `-100-`) before evaluating explicit inch/metric markers (`1/2"`, `80A`, `DN25`).
2. `IsoBom` assumed column header wording was the sole signal for mm vs inch units, and `IsoGraph.InferTerminalComponents` hardcoded part `"HB1H-4T"` (`18mm` body / `75.2mm` length) across all tubing sizes (`DN6` 1/8" through `DN25` 1").
3. `BuildPlanExtras` initialized `ComponentItem.Od = pipe.Od` without re-resolving from the component's own `Dn`, and defaulted all non-tubing valves (including small-bore `DN <= 50` threaded/socket-weld valves) to `flanged` using ASME B16.5 `90–95mm` flange discs or `80mm` / `120mm` minimum clamps in `AcadBuilder`.

## Decision

1. **Unit-First DN Disambiguation & Value-Aware BOM Units**: Prioritize explicit unit tokens (`"`, `inch`, `NPD`, `DN`, `A`, `MM`) over bare digits in `NominalSize.ExtractDn`, ignore `#`/material suffix numbers (`150#`, `316L`, `1.24T`), and infer BOM mm/inch units from actual column token patterns when column headers are generic (`SIZE`).
2. **Component-Owned OD & Expanded Tubing Catalog**: Resolve `ComponentItem.Od` strictly from `c.Dn` and piping standard (`ASTM-TUBING` vs `ASME-B36.10`). Expand `hylok-spec.json` cleanly across `DN6..DN25`, stop hardcoding `"HB1H-4T"`, and match part numbers strictly by matching `Dn`.
3. **End Connection Classification (`flanged` vs `threaded` / `socket_weld` vs `compression`)**: Classify valves with compact end keywords (`NPT`, `THD`, `SW`, `SOCKET`) or small-bore (`Dn <= 50`) without flange keywords (`FLG`, `FLANGE`, `RF`, `FF`, `150#`, `10K`) into compact valve geometry (`CompactValve` in `AcadBuilder.cs`) with no giant flange discs or `80mm`/`120mm` floor clamps.
4. **Proportional Fallbacks**: Replace all hardcoded millimeter fallbacks in `IsoGraph`, `BuildPlanExtras`, and `AcadBuilder` with proportional ratios of `item.Od`.

## Consequences

- Pressure class ratings (`150#`, `600#`) no longer inflate valve sizes.
- Valves from `DN6` (`3.18mm` OD) up to `DN600` scale proportionately to their pipe OD without synthetic bloating.
