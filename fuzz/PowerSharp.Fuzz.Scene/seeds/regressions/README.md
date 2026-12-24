# Regression inputs of the `scene-build` target

They are in [`fuzz/regressions/scene-build/`](../../../regressions/README.md), with those of every other target, because the suite that replays the
inputs and the command `promote` that adds them know only that folder. The folder appears with the first input. No finding of this target is waiting for one.

[`FuzzRegressionTests`](../../../../tests/PowerSharp.Rendering.Tests/Scene/Fuzzing/FuzzRegressionTests.cs) builds the pages of every input there, and of the
inputs of `pptx-reader`. How a finding becomes an input is in [docs/testing/fuzz-triage-scene.md](../../../../docs/testing/fuzz-triage-scene.md).
