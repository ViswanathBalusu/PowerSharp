# Seeds of the `raster` target

The target ([`RasterFuzzTarget.cs`](../RasterFuzzTarget.cs), T25.15.03, TR-RAS-012) reads a record of 20 bytes ([`RasterFuzzCase.cs`](../RasterFuzzCase.cs)); missing bytes are zero.

| Bytes | Meaning |
|---|---|
| 0 | Modulo 3: 0 a generated list, 1 an invalid list for the validator, 2 a conformance scene |
| 1 to 4 | The seed of the generator, or the number of the scene, little-endian |
| 5 to 8 | The width and the height in pixels less 1, 16 bits each |
| 9 | Flags of the placement: 1 turned, 2 sheared, 4 moved, 8 in a layer, 16 drawn again as its mirror image |
| 10 to 19 | The numbers that the flags use |

No seed files are stored here. The built-in seeds are one input for each scene of [`tests/scenes`](../../../tests/scenes/README.md), whose files are embedded in the fuzzer, 16 generated lists, one invalid list of each kind, and pictures at and above the limits.

A fixed finding becomes a regression input in [`fuzz/regressions/raster/`](../../regressions/raster/README.md); the steps are in [docs/testing/raster-fuzzing.md](../../../docs/testing/raster-fuzzing.md).
