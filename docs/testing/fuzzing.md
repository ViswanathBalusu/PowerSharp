# Fuzzing

The fuzzer feeds damaged input to the readers and renderers of the library and looks for crashes, hangs, excessive memory and results that change from run to run (spec 36 sections 4.10 and 6.7, FR-TST-210 to FR-TST-218). It is `fuzz/PowerSharp.Fuzz`.

## Adding a target

Every parser and importer needs a target; `Parsers_CompiledLibraries_HaveARegisteredFuzzTarget` fails without one.

1. Implement `IFuzzTarget`, in `fuzz/PowerSharp.Fuzz/Targets` or in a folder `fuzz/PowerSharp.Fuzz.<Area>`.
2. Add it to `TargetRegistry.CreateDefault`.
3. Give it a few small seeds that lead to different parts of the parser. The engine keeps 4,096 bytes of an input.
4. Add a test that runs every seed and expects no finding, as `RenderingTargetsTests` does.

| Member | Meaning |
|---|---|
| `Name` | The name on the command line and of the folders of findings, seeds and regressions |
| `InputFormat` | Which mutators the engine uses before those for bytes: ZIP, XML, CFB, records, fonts, images, presentations |
| `Seeds`, `Dictionary` | Inputs to start from, and tokens to insert |
| `CheckDeterminism` | Whether each input runs twice and `Digest` must be equal |
| `Run` | Feeds one input. It returns, throws a `PowerSharpException` or is cancelled; everything else is a finding |

`Run` gets an `OperationScope` with the limits for untrusted input; pass its limits, clock and token on. `Outcome` is a label from a small fixed set and never text of the input, because every new label counts as new behaviour.

A target that builds something checks what must hold for it and throws `InvalidOperationException` when it does not, as `SceneInvariants` does for pages.

## Running

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- list
```

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- run scene-build --seconds 600 --seeds fuzz/seeds --findings artifacts/findings --minimize
```

`smoke` runs every target for 30 seconds or 100,000 inputs, as a pull request does; `run` takes 10 minutes for each named target; `campaign` is the nightly run. The same seed, options and engine version give the same inputs. `help` lists the options.

## Reading a finding

A finding is a folder `<target>/<signature>/` with `input.bin`, `minimized.bin`, `stack.txt` and `meta.json`. One signature is one stack, so many inputs with one cause give one folder.

| Limit | Value |
|---|---|
| Time for an input | 10 seconds |
| Memory | The budget of the scope; a worker that grows past it is stopped |
| Exceptions | `PowerSharpException`, `OperationCanceledException` and documented `ArgumentException`s are answers and no findings |

These limits are not raised for a target. A slow input is a defect of the parser or shows that a resource limit is missing.

## Triage

1. Run the input again with `--in-process` under a debugger.
2. Fix the cause and write a unit test that builds the input.
3. Add it to the regressions, which run with every pull request:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- promote artifacts/findings --target scene-build
   ```

4. A finding that an attacker could use goes the way of `SECURITY.md` and not into a public issue. `report-findings` drafts both.

What may be committed is in [fuzz/regressions/README.md](../../fuzz/regressions/README.md) and [fuzz/seeds/README.md](../../fuzz/seeds/README.md): no input that comes from a corpus file.
