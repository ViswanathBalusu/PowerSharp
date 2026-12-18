# Seeds of the `psdl` target

The `psdl` target ([`fuzz/PowerSharp.Fuzz/Targets/PsdlDecoderTarget.cs`](../../PowerSharp.Fuzz/Targets/PsdlDecoderTarget.cs), T03.10.06, TR-DLS-004) feeds `PsdlReader.Read` with arbitrary bytes. The decoder may accept the input or reject it with an `InvalidDataException` (an outcome of the run: `malformed`, `unsupported-version`, `unsupported` or `limit`, each with the bucket of the byte offset); any other exception is a finding.

## Where the seeds come from

The seeds are the golden files of [`tests/fixtures/psdl`](../../../tests/fixtures/psdl/README.md): one `.psdl` per conformance scene, minor versions 0 and 1, the shared test input of the managed and the native decoder (TR-DLS-001). The target reads them from that folder when the tool runs inside the repository (it looks for `tests/fixtures/psdl` above the tool's assembly and above the current directory), in file name order, followed by a display list without a command that `PsdlWriter` writes. There are **no copies** of the files in this folder: a regenerated golden file (`tools/RegeneratePsdlGoldens`) is a new seed on the next run, and the fuzzer and the tests can never disagree about the bytes.

This folder holds no `*.bin` file, so `--seeds fuzz/seeds` adds nothing for `psdl` by itself. To start a campaign from files of your own (a corpus that grew in a campaign, a file that a user reported), put them here as `<hash>.bin` (`PowerSharp.Fuzz seeds psdl --from <folder>` writes them, see [../README.md](../README.md)); they run after the built-in seeds.

## Input length

The engine cuts every input to `--max-length` (4096 bytes by default). Six golden files are longer (`composite-blend-modes`, `composite-groups-isolation`, `glyph-gradient-fill`, `glyph-size-tiny`, `glyph-synthetic-bold-oblique` and `glyph-vertical-mixed`, up to 7,536 bytes): with the default they start the mutations as truncated files. Run a campaign with `--max-length 8192` to mutate them whole.

## Run it

```bash
dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- smoke --target psdl
```

The nightly campaign (`.github/workflows/fuzz-nightly.yml`) runs every registered target, this one included.
