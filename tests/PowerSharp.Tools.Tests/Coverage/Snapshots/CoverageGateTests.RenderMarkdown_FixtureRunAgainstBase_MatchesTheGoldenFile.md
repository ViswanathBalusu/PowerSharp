## Coverage gate

**Failed.** 2 errors, 6 warnings. Milestone M3: coverage targets are reported only until M7.

### Findings

- **Error** PowerSharp.Export.Pdf: line coverage fell from 92.00% to 90.00% (2.00 points; at most 0.50 are allowed). Add tests, or state why in the pull-request description with a line 'Coverage-Justification: <reason>' (FR-TST-442).
- **Error** PowerSharp.Text: line coverage fell from 81.00% to 80.00% (1.00 points; at most 0.50 are allowed). Add tests, or state why in the pull-request description with a line 'Coverage-Justification: <reason>' (FR-TST-442).
- **Warning** PowerSharp: no coverage data in the run, so the target 'Core libraries (FR-TST-441)' cannot be checked (reported only; enforced from M7).
- **Warning** PowerSharp.Graphics: no coverage data in the run, so the target 'Core libraries (FR-TST-441)' cannot be checked (reported only; enforced from M7).
- **Warning** PowerSharp.Imaging: no coverage data in the run, so the target 'Core libraries (FR-TST-441)' cannot be checked (reported only; enforced from M7).
- **Warning** PowerSharp.Packaging: no coverage data in the run, so the target 'Foundation libraries (FR-TST-441)' cannot be checked (reported only; enforced from M7).
- **Warning** PowerSharp.Rendering: no coverage data in the run, so the target 'Core libraries (FR-TST-441)' cannot be checked (reported only; enforced from M7).
- **Warning** PowerSharp.Text: lines coverage 80.00% is below the target 85.00% of 'Core libraries (FR-TST-441)' (reported only; enforced from M7).

### Per assembly

| Assembly | Lines | Branches | Line target | Branch target | Base lines | Change |
|---|---:|---:|---:|---:|---:|---:|
| powersharp-reports | 100.00% | 100.00% | - | - | - | - |
| PowerSharp.Export.Pdf | 90.00% | 0.00% | 80.00% | - | 92.00% | -2.00 |
| PowerSharp.Primitives | 92.00% | 85.00% | 90.00% | 80.00% | 92.00% | +0.00 |
| PowerSharp.Text | 80.00% | 80.00% | 85.00% | 75.00% | 81.00% | -1.00 |
| **(overall)** | 86.80% | 66.00% | 85.00% | - | - | - |
