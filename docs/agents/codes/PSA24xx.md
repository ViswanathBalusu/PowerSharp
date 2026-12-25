# Rendering error code PSA2401

The error of requests that need measured scenes (spec 24 section 12.2). It rejects the request and changes nothing. Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)).

## PSA2401

- Name: `MeasurementUnavailable`
- Meaning: A measuring request needs PowerSharp.Rendering, which is not available.
- Severity: error
- Raised by: `Describe` with `DescribeOptions.Measure` and no contributor that measures; `fixContrast` without `PowerSharp.Rendering`
- Example: `presentation.Describe(new DescribeOptions(DetailLevel.Layout) { Measure = true })` in a program that references only `PowerSharp`.

Remediation: Reference the package PowerSharp.Rendering: call its presentation.Describe(options, measure: true) for a view with measured fields, and set ApplyOptions.Layout to RenderingLayoutServices.Default for operations that measure. Without the package, ask for the view without measure.
