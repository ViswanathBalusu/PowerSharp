# Triage of raster findings

What to do with a finding of the fuzz target `raster` (TR-RAS-012, T25.15.04). The general rules for running the fuzzer and for what may be committed are in
[fuzzing.md](fuzzing.md) and [`fuzz/regressions/README.md`](../../fuzz/regressions/README.md).

The target draws a display list with the managed renderer. An input is a record of at most 20 bytes: the kind of the list, its number, the size of the picture and how the list is
placed in it. The [README of the seeds](../../fuzz/PowerSharp.Fuzz.Raster/seeds/README.md) has the table. These rules hold for every input:

| Rule | Value |
|---|---|
| Exceptions | Only `ResourceLimitExceededException`. An invalid list has to be refused by the validator with an `ArgumentException`, which the target catches |
| Limits | `ResourceLimits.Untrusted`; the size of a picture above them is a refusal and no finding |
| Time | 10 seconds |
| Memory | The budget of `Untrusted` for pooled memory; after the render everything has to be given back |
| Pixels | The same for a second render |

## 1. Reproduce it

A finding is a folder `artifacts/findings/raster/<signature>/`. `stack.txt` says what failed and `input.bin` is the input. Copy the input into an empty folder and give that as the seeds:

```bash
mkdir -p artifacts/repro/raster && cp artifacts/findings/raster/<signature>/input.bin artifacts/repro/raster/
```

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- run raster --seeds artifacts/repro --inputs 200 --seconds 60 --in-process
```

The built-in seeds of the target run before it, so the number of inputs has to be above theirs. For a debugger, a unit test is shorter; the bytes are those of
`xxd -p input.bin`:

```csharp
using var scope = new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
RasterFuzzCase.Run(Convert.FromHexString("063F"), scope);
```

## 2. Make it smaller

`campaign` and `run --minimize` do this before they store a finding. For one that is stored as it was found:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- minimize artifacts/findings
```

The result is a shorter record, which is a simpler placement and a smaller picture. The list is still that of its number: `RandomDisplayListGenerator.Generate(seed)` makes it, and
`DisplayListTextWriter` shows it as text. Take commands out of the list by hand until the failure is gone, and keep the last one that fails for the unit test.

## 3. File it

The issue has:

- the message and the frames of `stack.txt`;
- the input as hexadecimal digits, minimized;
- the failing command of step 1, with the commit, the RID and `DOTNET_` variables that were set;
- the limits: `Untrusted`, or which limit was changed. A finding that needs a higher limit than `Untrusted` is a finding of another configuration, so say so in the title;
- for pixels that differ, the first pixel, and the kernels and thread counts of both renders.

A finding that an attacker could use (a crash of the process, memory without a bound) goes the way of `SECURITY.md` and not into a public issue.

| The finding | Kind | Who fixes it |
|---|---|---|
| A frame in `PowerSharp.Rendering.Raster` | The renderer | E25 |
| A frame in `PowerSharp.Graphics` (dashes, outlines, bounds, the validator) | The display list | E03 |
| A frame in `PowerSharp.Imaging` | An image of a scene | E14 |
| `The validator took an invalid list` | The validator, or an invalid list of the generator that is valid | E03, or the generator |
| `The render kept ... bytes of the memory budget` | A rented buffer that is not given back on some path | E25 |
| Another digest for the same input | A cache that changes the pixels, or a value that is not initialized | E25; `DeterminismTests` of the rendering tests names the first pixel |
| Time over the budget | Work outside the clip, or a loop that does not look at the cancellation | The epic of the frame that is running when the watchdog stops it |

## 4. Fix it and keep the input

1. Write a unit test that builds the smallest display list that fails, next to the tests of the part that has the fix.
2. Fix the cause. A limit is not raised and an input is not left out for a finding.
3. Keep the input with its note. The command checks that the target accepts it now, and writes it to `fuzz/regressions/raster/`:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- promote artifacts/findings --target raster
   ```

4. Add a line for it to [`fuzz/regressions/raster/README.md`](../../fuzz/regressions/raster/README.md).

The inputs run with every pull request in two places: the regression suite runs them with the target, and `FuzzRegressionTests` of the rendering tests draws them with the same rules,
beside the other tests of the renderer.

The native renderer has targets of its own, `render_commands` and others: see [`native/fuzz`](../../native/fuzz). Draw a finding of one renderer with the other one too.
