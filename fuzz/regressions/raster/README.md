# Regression inputs of the `raster` target

The target ([`RasterFuzzTarget.cs`](../../PowerSharp.Fuzz.Raster/RasterFuzzTarget.cs), T25.15.03) draws a display list that the input describes; the bytes are explained in the
[README of its seeds](../../PowerSharp.Fuzz.Raster/seeds/README.md). How a finding becomes an input is in [docs/testing/raster-fuzzing.md](../../../docs/testing/raster-fuzzing.md).

| File | What it draws | The finding |
|---|---|---|
| `dashes-of-a-long-path.bin` | Generated list 63 on a picture of 1 x 1 pixel | The outline of a dashed stroke, on a path much longer than the picture, went over the memory budget (T25.15.05). It was found before the target had a findings folder, so the file has no signature in its name and no note |
