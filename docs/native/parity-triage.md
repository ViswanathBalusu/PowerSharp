# Parity triage

What to do when the native core draws a page differently from the managed rasterizer (T26.13.04, RR-NAT-002, RR-NAT-003). The
managed rasterizer is the reference ([ADR-0003](../spec/adr/0003-managed-first-rendering.md)), and the tolerance is that of
[spec 03 section 7](../spec/03-display-list.md): at least 99.9% of the pixels within 2/255 per channel, none beyond 16/255, and an
SSIM of at least 0.995. Scenes marked `integer-exact` have to be byte-identical.

## 1. Read the report

The `parity` job of the `native` workflow uploads `parity-<rid>`. Each folder in it holds one run of `NativeParitySuite`:

| File | What |
|---|---|
| `parity-report.md` | The pages with the lowest SSIM first |
| `parity-report.json` | The same with all fields; the schema is `tests/PowerSharp.Rendering.Native.Tests/Parity/parity-report.schema.json` |
| `*-difference.png` | The difference of each channel times 16, for pages that failed |

A page that the core did not draw fails too, with the status of the core in the message; that is a missing feature or a refused
list, and not a difference of pixels.

A failing nightly run also opens an issue for each page that differs, with its entries of the reports of all RIDs. It opens none for a
page whose issue is still open, and at most ten in a night, so look at the reports when there are that many.

## 2. Reproduce it

Build the core and run the suite for the same resolution:

```bash
cd native && cargo build --release --locked
```

```bash
POWERSHARP_PARITY_OUTPUT=artifacts/parity dotnet test --project tests/PowerSharp.Rendering.Native.Tests -c Release -- --filter "FullyQualifiedName~NativeParitySuite"
```

Pages of the corpus need the cache of the corpus store; without it those tests are inconclusive.

If the page passes here, compare the RIDs and the CPU of the report. Every path has to give the same bytes (RR-NAT-004), so force
the paths one after the other: `PS_NATIVE_FORCE_SIMD=scalar`, then the one of the failing machine, with the AppContext switch
`PowerSharp.Rendering.Native.AllowForcedSimd`. When only one path fails, the kernel in `native/crates/ps-simd` is wrong.

## 3. Reduce it

`ParityReducer.Reduce(page, dpi, managed, native)` in the same test project draws prefixes of the page and finds the first command
that takes the outputs out of the tolerance. The result has the command with the scopes around it, or all commands up to it when
it is only wrong together with them. `Write(folder, name)` writes a `.dl.txt` file.

## 4. Decide which side is wrong

1. Look up the rule of the command in spec 03 section 6 and spec 25 section 6. The rule decides, not the picture.
2. Compare both pictures with the reference evaluator (`tests/PowerSharp.Graphics.Testing`), which follows the spec without being fast.
3. The native side is wrong: fix the crate. The managed side is wrong: fix it, port the same change, and regenerate the golden images
   as `tests/scenes/README.md` tells.
4. The spec does not decide it: fix the chapter first, or add a decision.

Never widen the tolerance and never take the page out of the suite.

## 5. Keep it

Add the reduced list as `tests/scenes/regressions/<name>.dl.txt` with an entry in `tests/scenes/scenes.json` (category
`regressions`), so that every backend draws it from then on. The purpose names what was wrong. Commit it together with the fix.
