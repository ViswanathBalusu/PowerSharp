# TIFF tag dumps

The tags of the TIFF files that `OutputFormatMatrixTests` of `tests/PowerSharp.Rendering.Tests` writes (spec 25 section 5, SR-RAS-005,
SR-RAS-006), one file per compression, pixel format and number of pages. Strip offsets, strip lengths and color maps are given by their
number of values only, and the version in the Software tag is left out.

The test writes these files only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set; review a change like code.
