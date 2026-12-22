# Cross-language kernel fixtures

Plain-text files that pin the native kernels to the managed ones bit for bit (spec 26 RR-NAT-001, FR-NAT-151).
`tests/PowerSharp.Rendering.Tests/NativeFixtures/KernelFixtureWriter*.cs` is their only generator: the expected values are
what the managed code computes. The Rust tests read them.

## Cases

Each function of `math` is checked on 100,000 cases by both sides. The first cases are the boundary inputs, listed with their outputs in
the readable file; the rest are generated from a fixed seed per kernel with SplitMix64, bit operations and IEEE arithmetic,
identically in `KernelFixtureWriter.cs` and in the Rust test. A change to the generator changes both.

| File | Content |
|---|---|
| `math.txt` | Every boundary case of `exp`, `ln`, `pow` (x, y), `sin`, `cos`, `tan` and `atan2` (y, x), at most a few hundred per kernel |
| `math.sums` | Per kernel and per block of 1,000 cases, a checksum of the input bits and one of the output bits |
| `flatten.txt` | Ten transforms, the product of each pair, and the boundary curves (degenerate ones and both ends of the segment count) under two transforms |
| `flatten.sums` | 1,000 random quadratic and 1,000 random cubic curves under each transform, in blocks of 100 |
| `coverage.txt` | The 8-bit coverage of small polygons on 8 x 8 pixels, row by row, for both fill rules, by covered area and by pixel centre |
| `coverage.sums` | 500 random polygons (convex, concave, self-intersecting, slivers and far beyond the surface) on 64 x 64 pixels, in blocks of 5 |
| `clip.txt` | 12 scenes of nested path and glyph clips on 16 x 16 pixels with the coverage after each push, and 40 random ones with its checksum |
| `stroke.txt` | Tolerances of the ten transforms, and stroke outlines: six paths with every join, cap and four miter limits, the switch of the miter limit, degenerate paths and 200 random paths |

## Format

One entry per line, LF line ends:

```
<case id> <input> [<input>] => <expected output>        (math.txt)
<kernel>.<block> <input checksum> => <output checksum>  (math.sums)
```

A case id is `<kernel>.<number>`. Numbers are the IEEE 754 bit patterns of `f64` values as 16 hexadecimal digits. A checksum
is FNV-1a 64 over the eight bytes (lowest first) of every value of the block. A failing block `sin.7` is cases 7,000 to 7,999:
a different input checksum means the two generators differ, a different output checksum means the kernels do.

`flatten.txt` and `flatten.sums` use 8 hexadecimal digits for `f32` values. A curve is the coordinates of its points; the ids
are `<kind>.<number>.<transform>` and `<kind>.t<transform>.<block>`. The output is the number of edges (the closing edge
included) and a checksum of that number and of the four coordinates of each edge, each widened to eight bytes; a curve of at
most eight edges also lists their end points.

In `coverage.txt` a `polygon` line has the points of the contours, separated by `/`, and the next four lines the pixels. In
`coverage.sums` the four outputs are checksums over the pixel bytes in the order of these lines.

In `clip.txt` a `scene` line has the transform to device pixels and each `clip.<scene>.<depth>` line one more clip inside those
before it: a path with its rule and `area` or `centre`, or `glyphs` with the matrix and the outline of each glyph, separated
by `/`. In `stroke.txt` the inputs are the join, the cap, width, miter limit and tolerance, and the path; the outputs are the
points of each contour and a checksum of the bit patterns of all coordinates. Paths are the verbs `M`, `L`, `Q`, `C` and `Z`,
each before its points.

## Updating

A change to a managed kernel fails `KernelFixtureTests`. Regenerate, review and commit the files, and port the change to the
native kernel:

```
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Rendering.Tests -c Release -- --filter "FullyQualifiedName~KernelFixtureTests"
```
