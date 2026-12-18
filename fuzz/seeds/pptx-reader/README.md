# Seeds of the `pptx-reader` target

The `pptx-reader` target ([`fuzz/PowerSharp.Fuzz/Targets/PptxReaderTarget.cs`](../../PowerSharp.Fuzz/Targets/PptxReaderTarget.cs), T21.18.01, TR-PPTX-012) runs the stages of the PPTX reader on a package: opening the package, finding the main part, the part graph, the presentation, the masters and layouts, the slides, the notes and the text scan. The package is the input as the structure-aware mutator ([`PptxPackageMutator`](../../PowerSharp.Fuzz/Mutators/PptxPackageMutator.cs)) leaves it: edited ZIP entries, content types, relationships, XML structure, attribute values and markup compatibility blocks.

This is the committed corpus of T21.18.02. The backlog names it `fuzz/PptxReader/seeds/`; the harness keeps every target's seeds in `fuzz/seeds/<target>/` ([../README.md](../README.md)), so this is the place, and `--seeds fuzz/seeds` of `smoke`, `run` and `campaign` finds it.

## Where the seeds come from

The built-in seeds of the target (`PptxSeedPackages`: a presentation of one slide, one with markup compatibility blocks and a hyperlink, one with notes and comments, and the Strict form) are not copied here. The files of this folder are the **minimized evolved corpus** of a campaign over them: the inputs that the mutator made from those packages and that gave the target a behaviour the earlier inputs did not, one per behaviour (the signature of the engine: outcome, parts read and failed, the digest of what was read), each shrunk with the structure-aware passes and delta debugging of the finding minimizer while its behaviour stayed the same, and the 256 smallest of them. They are mostly damaged and nearly valid packages: a part that is not well-formed, a relationship to a part that is not there, a content type that does not fit, a limit that is reached, so a night starts from the places where the reader repairs, refuses or stops, and spends its time beyond them. The seeds are generated; no file of anyone is among them (FR-TST-073).

They run after the built-in seeds, in file name order, and are not copied into the evolved corpus of the nightly job.

## Build it again

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- campaign --target pptx-reader --corpus artifacts/pptx-corpus --seconds 300
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds pptx-reader --from artifacts/pptx-corpus/pptx-reader --max-seeds 256 --budget 300
```

The second command writes this folder and removes the other `.bin` files in it. Do it when the reader gained stages that the corpus does not reach (a new part kind in the load), and commit the result with the change; a corpus that grew in the nightly job stays in the cache of the job and is not committed. Findings are never seeds: a minimized finding becomes a regression input in `fuzz/regressions/pptx-reader/` once it is fixed (FR-TST-215, T21.18.03).

## Input length

The engine cuts every input to `--max-length` (4096 bytes), the length that the seed packages and the mutator keep to. The seeds are far below it (4 to 714 bytes, 256 files, 117,063 bytes in all), because they are minimized; the mutator adds content back when it needs room.

## Run it

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- smoke --target pptx-reader --seeds fuzz/seeds
```

The nightly job `fuzz-pptx-reader` of `.github/workflows/nightly.yml` runs the target for 30 minutes a night (`fuzz-minutes` when started by hand), and the campaign of `.github/workflows/fuzz-nightly.yml` runs it with every other target.
