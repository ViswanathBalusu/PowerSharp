# Triage of scene findings

What to do with a finding of the fuzz target `scene-build` (TR-SCN-018, FR-SCN-511, T24.28.04). The general rules for running the fuzzer and for
what may be committed are in [fuzzing.md](fuzzing.md) and [`fuzz/regressions/README.md`](../../fuzz/regressions/README.md).

The target loads a package and builds its slides, layouts, masters, notes pages and handouts. A refusal while loading is allowed. After that nothing may
throw, and every page has to keep the rules of [`SceneInvariants.cs`](../../fuzz/PowerSharp.Fuzz.Scene/SceneInvariants.cs).

## 1. Make the input smaller

`campaign` and `run --minimize` do this before they store a finding. For one that is stored as it was found:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- minimize artifacts/findings
```

Read the smaller package with `unzip -l` and look at the part that is left. If more than one part is left, remove by hand what the message does not
need, and check that the signature stays the same.

## 2. Classify it

| The finding | Kind | Who fixes it |
|---|---|---|
| `The presentation loaded, but a page of it could not be built` with a frame in `PowerSharp.Rendering.Scene` | Scene construction expects something that the model does not promise | E24 |
| The same with the deepest frame in `PowerSharp.Formats.Pptx` or in the model (`Shapes`, `Charts`, `Tables`, `Themes`) | The reader took a value that the model cannot answer for | The epic of the model: E21 for the reader, E08 shapes, E11 tables, E12 charts, E17 themes |
| A frame in `PowerSharp.Text` | Layout of the text | E10 |
| A message of `SceneInvariants` | A page that is not balanced, has a number that is not finite, or leaves its limits | E24, or the epic that drew the command |
| Another digest for the same input | An order that depends on hash codes, time or threads | The epic of the page that differs; compare the texts of both lists |
| Time or memory over the budget | A loop without a limit or without a look at the cancellation | The epic of the frame that is running when the watchdog stops it |

The rule for a model-side finding: the reader or the setter refuses or repairs the value, with a diagnostic, and scene construction is not made to guard against
it. A guard in the scene hides the same problem from the exporters. When a document that PowerPoint opens has the value, the model has to hold it, and
the scene is what changes.

## 3. Fix it and keep the input

1. Write a unit test that builds the smallest document with the value, next to the tests of the epic that has the fix.
2. Fix the cause.
3. Keep the input with its note. The command checks that the target accepts it now:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- promote artifacts/findings --target scene-build
   ```

The inputs of `fuzz/regressions/scene-build/` run with every pull request in two places: the regression suite runs them with the target, and
`FuzzRegressionTests` of the rendering tests builds their pages with the settings of an application.

## 4. Look for the same mistake

One finding stops its campaign from getting past the same place. Run the target again from the corpus of the finding for at least as long as it took to
find it:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- campaign --target scene-build --corpus artifacts/scene-corpus --seconds 3600
```

The job `fuzz-nightly` gives the target its share of the time every night. A run of 24 hours without a finding is asked for before a release.
