# OpenDocument lint rules PSL2301 to PSL2303

The lint rules that say what a deck loses when it is saved as ODP, OTP or FODP (spec 23 section 12.3). They run for the targets of `LintOptions.TargetFormats` and take their findings from the planner that a save uses. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL2301

- Name: `ElementWouldBeLostOrApproximated2`
- Meaning: An element would be lost or approximated with severity Major or DataLoss when saved as ODF.
- Severity: warning
- Raised by: lint
- Example: A picture with a reflection, in a deck that is checked for OpenDocument.

Remediation: Keep the PPTX, or accept the loss. The message has the feature and what is written in its place; the threshold `minSeverity` says from which severity losses are reported.

## PSL2302

- Name: `ColorsAndFontsUseThemeReferences`
- Meaning: Colors and fonts use theme references that ODF output fixes to values.
- Severity: info
- Raised by: lint
- Example: A deck whose titles use the theme color Accent 1.

Remediation: Nothing to do. The saved file looks the same, but a later change of the theme does not reach it, so change the theme before the conversion.

## PSL2303

- Name: `ChartTypeWithoutODFChartClass`
- Meaning: Chart type without an ODF chart class (written as a picture).
- Severity: warning
- Raised by: lint
- Example: A waterfall chart; the finding suggests `addChart` with `clusteredColumn` and the same data, and `deleteElement` for the old chart.

Remediation: Apply the suggested operations, which replace the chart, or accept that the chart becomes a picture.
