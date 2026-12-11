## Nightly dashboard

Run `77`, commit `abc123`

### Regressions

- Nightly regression: code coverage
- Nightly regression: flaky rate above 0.1%
- Nightly regression: failing tests in PowerSharp.Eng.Tests

### Test results

| Leg | Total | Passed | Failed | Flaky | Skipped |
|---|---:|---:|---:|---:|---:|
| linux-musl-x64 | 5 | 5 | 0 | 0 | 0 |
| win-x86 | 7 | 4 | 1 | 1 | 1 |

Flaky rate: 7.143% (1 flaky tests in 14 test executions; limit 0.1%).

### Failed and flaky tests

| Suite | Test | Leg | Outcome |
|---|---|---|---|
| PowerSharp.Eng.Tests | PowerSharp.Eng.Tests.BuildTests.Restore\_LockedMode\_Works | win-x86 | failed |
| PowerSharp.Eng.Tests | PowerSharp.Eng.Tests.WorkflowTests.Lint\_Repository\_IsClean | win-x86 | flaky |

### Corpus subsets

| Harness | Subset | Files | Failing files | Pass rate | Errors | Warnings |
|---|---|---:|---:|---:|---:|---:|
| powersharp-roundtrip | m1-roundtrip | 20 | 2 | 90.00% | 2 | 1 |

### Visual and parity metrics

| Harness | Subset | Metric | Count | Min | Median | Mean | Max |
|---|---|---|---:|---:|---:|---:|---:|
| powersharp-visual | m1-visual | pixelShare | 3 | 0.01 | 0.02 | 0.02 | 0.03 |
| powersharp-visual | m1-visual | ssim | 3 | 0.91 | 0.95 | 0.943333 | 0.97 |

### Fuzzing

| Harness | Subset | Findings | Statistics |
|---|---|---:|---|
| powersharp-fuzz | nightly-15m | 1 | corpusSize 3400, executions 1200000 |

Fuzz findings are handled through the private reporting process and are not listed (FR-TST-503).

### Coverage

| Assembly | Lines | Line coverage | Branch coverage | Line target |
|---|---:|---:|---:|---:|
| PowerSharp.Primitives | 92 / 100 | 92.00% | 85.00% | 90.00% |
| PowerSharp.Text | 80 / 100 | 80.00% | 80.00% | 85.00% |
| (total) | 172 / 200 | 86.00% | 82.50% | 85.00% |

Corpus files are referenced by corpus ID only (FR-TST-483).
