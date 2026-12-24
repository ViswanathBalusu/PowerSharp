# Fuzzing of the imaging library

Every decoder, the format sniffer, the metafile interpreters, the SVG loader and the ICC parser are targets of the fuzzer in
[`../PowerSharp.Fuzz`](../PowerSharp.Fuzz) (TR-IMG-017, S14.27). This folder has only these notes: the targets are in
`../PowerSharp.Fuzz/Targets`, because they need nothing but the fuzzer and `PowerSharp.Imaging`.

| Target | What it reads |
|---|---|
| `image-decode` | Any of the formats below, by its signature |
| `image-png`, `image-jpeg`, `image-gif`, `image-bmp`, `image-tiff`, `image-ico`, `image-webp` | One format, with its seeds and a dictionary |
| `image-sniffer` | The signatures of all formats |
| `metafile`, `metafile-emf`, `metafile-emfplus`, `metafile-wmf` | Metafiles and their interpretation |
| `svg` | The SVG loader and its interpretation |
| `icc` | ICC profiles |
| `ccitt` | Fax data as it is in TIFF and PDF files |

## The nightly job

`fuzz-imaging` in [`nightly.yml`](../../.github/workflows/nightly.yml) runs each target for an hour, in a job of its own. A crash, a run over
10 s, an allocation over the limits of `ResourceLimits.Untrusted` and a second result for the same input are findings. The tool makes the
input of a finding smaller and keeps it on the runner; the job opens a draft security advisory, or a public issue when the finding cannot be
a vulnerability. Neither has the input in it.

After the campaign the job cancels the slowest inputs early, in the middle and late in their run. Each has to stop within 100 ms (FR-IMG-704).
The inputs are those of the corpus and the large pictures and drawings of `Targets/SlowInputs.cs`. `ccitt`, `icc`, `image-ico` and
`image-sniffer` have no input of their own that runs for longer than 5 ms, so what is measured there depends on the corpus.

## Triage

1. Run the campaign of the report again. The seed is in the report:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- run image-png --seed <seed> --seconds 3600 --findings artifacts/findings --minimize
   ```

2. `artifacts/findings/image-png/<signature>/` has the input and its smaller version. Do not attach either to a public issue before the fix is
   released ([`SECURITY.md`](../../SECURITY.md)).
3. Fix the cause and add the smaller input to the regression corpus, which the tests of every change replay:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- promote artifacts/findings --target image-png
   ```

4. A cancellation that takes too long has the start of the SHA-256 of its input in the log. Measure it again with the corpus of the job:

   ```bash
   dotnet run --project fuzz/PowerSharp.Fuzz -c Release -- cancel --target image-png --corpus <folder>
   ```

   The usual cause is a loop that does not look at the token for a whole picture; look at it once per row or per block.

The general rules are in [docs/testing/fuzzing.md](../../docs/testing/fuzzing.md).
