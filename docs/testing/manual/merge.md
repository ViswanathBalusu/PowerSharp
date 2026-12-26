# Merge acceptance

Checks that PowerPoint opens merged presentations without a repair (TR-LOW-003; T34.12.03). The merges in each formatting mode, with other slide sizes, each scaling and with and without a section for each source are automated in
`tests/PowerSharp.Conformance/Conversion/MergeAcceptanceTests.cs`: the results are checked against the schemas and read again. The opening in PowerPoint needs Windows with PowerPoint installed.

## Procedure

1. Build the open check: `dotnet build tools/reference-render -c Release`.
2. Set `POWERSHARP_REFERENCE_RENDER` to the path of the built `powersharp-reference-render.dll`.
3. Run the test `EveryMerge_OpensInPowerPoint` of `tests/PowerSharp.Conformance`. It writes one merge for each mode, scaling and kind of sections and a damaged control file, opens each in PowerPoint and passes when every merge
   opens with its number of slides and PowerPoint refuses the control file. Without the variable the test is inconclusive.
4. Record the run below: date, PowerPoint version and build, numbers and every exception. Never commit the files.

## Record

| Date | PowerPoint | Merges | Result |
|---|---|---|---|
| | | | Not run yet. |
