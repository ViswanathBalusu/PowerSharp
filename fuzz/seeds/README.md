# Fuzz seed corpora

The inputs that a fuzz target starts from ([FR-TST-216](../../docs/spec/36-testing-conformance.md), task T36.06.08). A seed corpus is
built per target from small corpus files, parts extracted from larger files, and the output of builders (such as the test package
builder), and it is minimized for size, so a campaign starts from valid and nearly valid inputs and spends its time on mutations.

## Layout

```text
fuzz/seeds/
  README.md              this file
  <target>/              the name of a registered target (`PowerSharp.Fuzz list`)
    <hash>.bin           one seed; <hash> is the first 16 hexadecimal characters of the SHA-256 of its content
    README.md            optional, where the seeds came from and the command that built them
```

A target's seeds are its built-in seeds (`IFuzzTarget.Seeds`) followed by the files of its folder, in file name order, without
duplicates. `PowerSharp.Fuzz smoke --seeds fuzz/seeds` and `run ... --seeds fuzz/seeds` give every target that has a folder its files;
`TargetRegistry.WithSeeds` does the same in code. A seed file is at most 1 MiB; the engine cuts inputs to `--max-length` (4096 by default),
and the builder keeps seeds within `--max-seed-bytes` (4096) for that reason.

## Building a corpus

From files, folders and ZIP packages:

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- seeds safe-xml --from path/to/small/files --zip path/to/deck.pptx --part .xml
```

The command writes `fuzz/seeds/<target>/` (or `--out <folder>`) and removes the other `.bin` files of that folder, so the folder is
exactly the result. From code, `SeedBuilder` takes the same sources and the output of builders:

```csharp
var builder = new SeedBuilder();
builder.AddBytes("minimal-deck", MinimalPptx.Transitional())                 // builder output
       .AddZipParts("minimal-deck.pptx", MinimalPptx.Transitional(), name => name.EndsWith(".xml", StringComparison.Ordinal))  // extracted parts
       .AddDirectory("path/to/small/files");                                  // corpus files
SeedSet set = builder.Build(target);       // runs, distills and minimizes against the target
set.WriteTo("fuzz/seeds/" + target.Name);
```

With a target, `Build` runs every candidate under the oracle, sets the ones that fail aside (they are findings, not seeds), keeps the
smallest input of each behaviour signature (the signature that drives the engine's corpus), shrinks each seed with the structure-aware
passes and delta debugging of the finding minimizer while its behaviour stays the same, and drops what is still longer than the limit.
The result depends on the bytes and names of the sources and on the options, not on the order in which they were added. A source larger than
1 MiB (or ZIP parts that inflate beyond it) is rejected without being read.

## What may be committed

Seeds are copies of their sources. Commit only seeds made from files that are in the repository, files that were generated, and hand-written
inputs. Corpus files are kept outside git and are redistributed only when their license allows (FR-TST-040, FR-TST-483): seeds taken from
them stay in the corpus cache, and `--seeds` accepts any local folder for a campaign that uses them. No personal data (FR-TST-073).
