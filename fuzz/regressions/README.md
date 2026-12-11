# Fuzz regression inputs

Every fixed fuzz finding becomes an input here, and the PR test suite runs it against its target again, so a fixed bug cannot come
back unnoticed ([FR-TST-215](../../docs/spec/36-testing-conformance.md), task T36.06.08). The fuzzer itself is in
[`fuzz/PowerSharp.Fuzz`](../PowerSharp.Fuzz); its findings are written to a findings folder as `<target>/<signature-hash>/`
([SR-TST-006](../../docs/spec/36-testing-conformance.md)), and this folder keeps the ones that are fixed.

## Layout

```text
fuzz/regressions/
  README.md                                    this file
  <target>/                                    the name of a registered target (`PowerSharp.Fuzz list`)
    <signature-hash>-<content-hash>.bin        the input, the bytes the target gets
    <signature-hash>-<content-hash>.json       optional note: the meta.json of the finding (kind, seed, engine, first and last seen)
    README.md                                  optional, what the inputs of the target are about
```

- The folder name is the target name. When a target is renamed, its folder moves with it; an input whose target is not registered fails
  the suite.
- Only `.bin` files are inputs. A file with another extension, a note without its input, a subfolder, or an input larger than 1 MiB
  makes the suite fail, so a misnamed file cannot silently stop running.
- The file name is the stack signature hash of the finding (the folder name in the findings folder) and the first 8 hexadecimal
  characters of the SHA-256 of the input. Two different inputs of one signature are both kept.

## Adding a regression input

1. Reproduce and fix the bug. A finding that is not minimized yet: `PowerSharp.Fuzz minimize <findings-folder>`.
2. With the fix in place, from the repository root:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- promote <findings-folder> --target <target> --signature <hash>
   ```

   The command takes the minimized input (or the input), checks that the target accepts it now, and writes it here with its note.
   An input that still fails is not written (`--force` writes it anyway, for a finding that must stay red on purpose).
3. Commit the new files with the fix. The commit message names the bug.

`PowerSharp.Fuzz regress [--target <name>] [--dir <folder>]` runs the inputs from the command line; the test class
`FuzzRegressionTests` in `tests/PowerSharp.Conformance/Fuzz` runs them in the PR suite (category `Fuzz`).

## What may be committed

- Only minimized inputs that the fuzzer made from seeds that are in the repository or were generated, and inputs that were written by
  hand. An input that came out of a corpus file that must not be redistributed (FR-TST-483) is not committed; the bug is fixed with a
  unit test that builds the input, and the finding stays in the private artifact store (FR-TST-500).
- No personal data (FR-TST-073). A regression input is a few hundred bytes at most; a larger one needs more minimizing first.

## How the inputs run

An input runs in the test process, the way one input of a campaign runs: in a new operation scope with `ResourceLimits.Untrusted`,
judged by the oracle of FR-TST-213 (an unexpected exception, a debug assertion, the time budget of 10 s, the memory budget, a
different result on a repeated run for targets that ask for it). Campaigns run in worker processes (FR-TST-217) because they look for
inputs that crash or hang the process; a fixed finding does neither any more, and one that comes back crashes or hangs the test host,
which reports it.
