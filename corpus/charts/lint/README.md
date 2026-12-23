# Chart lint fixtures

The charts that break one lint rule each (PSL1601 to PSL1614, spec 16 section 12.5) are built in code by `ChartLintCases` in `tests/PowerSharp.Tests/Agent/Charts/ChartLintRulesATests.cs`, so that no deck lies in the repository. `ChartLintFixVerificationTests` applies the suggested operations of each finding and checks that the finding is gone.
