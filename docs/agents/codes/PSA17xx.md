# Chart rendering error codes PSA1701 and PSA1702

The errors of crops and marks of chart elements (spec 17 section 12.3, FR-CHR-174). They reject the request and change nothing. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)); the renderer sets `expected`, `found` and `hint` from the chart.

## PSA1701

- Name: `ChartElementNotDrawn`
- Meaning: A crop or mark request targets a chart element that exists but is not drawn (deleted axis, hidden legend, truncated legend entry); found names the reason.
- Severity: error
- Raised by: `RenderForVision` with `Crop`
- Example: A crop to `slide:0/shape:4/chart/legend` when the legend is hidden; `found` is "the chart has no legend".

Remediation: Ask for an element that the chart draws; `found` says why this one is not drawn. Show it first, for example with setLegend visible or setAxis.

## PSA1702

- Name: `ChartElementNotApplicable`
- Meaning: A chart ref step is valid but does not apply to the chart family (axis:value on a pie, legendEntry:9 beyond the entry count); expected lists the valid steps.
- Severity: error
- Raised by: `RenderForVision` with `Crop`
- Example: A crop to `slide:0/shape:4/chart/axis:value` of a pie chart.

Remediation: Use one of the steps in `expected`; `describe` lists the refs of the chart.

