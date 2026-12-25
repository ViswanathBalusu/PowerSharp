# Regression inputs of the `raster` target

They are in [`fuzz/regressions/raster/`](../../../regressions/raster/README.md), with those of every other target, because the suite that replays the inputs and the command
`promote` that adds them know only that folder.

[`FuzzRegressionTests`](../../../../tests/PowerSharp.Rendering.Tests/Raster/Fuzz/FuzzRegressionTests.cs) draws every input there with the assertions of the target. How a finding
becomes an input is in [docs/testing/raster-fuzzing.md](../../../../docs/testing/raster-fuzzing.md).
