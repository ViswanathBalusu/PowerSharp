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
| `dash.txt` | The outlines of dashed strokes: number of dashes and points, and a checksum |
| `hairline.txt` | The drawn width and the opacity of strokes thinner than a pixel (`thin`), and the outlines of hairlines (`hairline`) |
| `gradient-lut.txt` | The color tables of 100 sets of stops in both color spaces and both ways to interpolate alpha |
| `gradient-t.txt` | 100 x 100 pixels of each linear, radial and rectangular gradient of the `paint` conformance scenes and of rectangles with the focus on every edge and corner; 64 x 64 pixels of gradients that follow a path |
| `pattern.txt` | 64 x 64 pixels of a pattern whose tile shows an image, at seven scales under six transforms |
| `image-paint.txt` | 64 x 64 pixels of an image paint in each tile mode, at three scales, sampled in three ways |
| `sampling.txt` | 48 x 48 pixels of an image sampled (`sample`) and drawn (`draw`) at three scales under three transforms, whole and cropped, in every mode; the smaller copies of images (`mip`) |
| `edt.txt` | The squared distance to the nearest source in 40 grids of 16 x 16 |
| `resample.txt` | 20 images with every filter, larger and smaller, with sides down to one pixel |
| `blur.txt` | Images blurred on both axes (`blur`) and on one (`axis`) with 15 deviations from 0.5 to 40 |
| `layers.txt` | Pages with nested layers of every kind on 48 x 48 pixels, and with layers of empty bounds (`empty`) |
| `softmask.txt` | Pages with alpha and luminosity masks, with and without a backdrop color and a transfer table |
| `effects.txt` | Pages with a layer that has a blur, a soft edge or a glow at radii from 0.5 to 50 pixels (`blur`), and with every other effect and stacks of them (`stack`) |
| `blend.txt` | Each blend mode on 4,096 pairs of premultiplied colors, 256 to a line |
| `operators.txt` | Each composite operator alone and after each blend mode |
| `sweep.txt` | The sweep gradients of the conformance scenes, of all extend modes with seven ranges of angles under two transforms, and one with two stops at one place |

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

The other files have the inputs that their tests read by position. Images are not in the files: every image has the
premultiplied pixels that `Texture` in `KernelFixtureWriter.Paints.cs` and `texture` in the support module of the Rust tests
compute from the column and the row. The checksum of an image takes each pixel, with its first byte lowest, as one value. Stops
are `offset,red,green,blue,alpha` one after the other. A line of `gradient-t.txt` has two outputs: the gradient with stops whose
colors tell the index into the table, so that the parameter is compared, and the gradient with its own stops. A row of `edt.txt`
is four hexadecimal digits whose lowest bit is the first pixel; the outputs are the first distance and a checksum of all.

A line of `layers.txt`, `softmask.txt` and `effects.txt` has a whole display list as the hexadecimal digits of its file, and
the checksum of what the managed rasterizer draws of it. The pairs of `blend.txt` and `operators.txt` are not in the files:
both sides make them from the SplitMix64 seed that belongs to the mode and the operator. A line of
`sweep.txt` has four outputs: the gradient with stops whose colors tell the index into the table, the gradient with its own
stops, runs of the first one far from the center, and pixels with their colors by the reference evaluator of
`PowerSharp.Graphics`. The kernel is within one step of 255 of those. Pixels are left out where the color changes within a
hundredth of a pixel or by more than one step within half an entry of the color table.

## Updating

A change to a managed kernel fails `KernelFixtureTests`. Regenerate, review and commit the files, and port the change to the
native kernel:

```
POWERSHARP_UPDATE_SNAPSHOTS=1 dotnet test --project tests/PowerSharp.Rendering.Tests -c Release -- --filter "FullyQualifiedName~KernelFixtureTests"
```
