# File size lint rules PSL3401 to PSL3403

The lint rules on the size of a deck (spec 34 section 12, FR-LOW-201). PSL3401 and PSL3403 run in the core package, PSL3402 in PowerSharp.Rendering, because the core package reads no fonts. Their thresholds are options of the linter. The full entries are in [the code reference](../../reference/codes.md). The command line gives the same findings with `powersharp lint`, whose JSON is described by the schemas that [the list of the published schemas](../schemas/README.md) has under "Command line".

## PSL3401

- Name: `RasterImagesWhosePixelSizeExceeds`
- Meaning: Raster images whose pixel size exceeds twice what their largest use needs at the configured DPI (default 220) and that are at least 256 KB.
- Severity: info

Remediation: Apply `compressImages`, with the resolution that the deck is shown at.

## PSL3402

- Name: `EmbeddedFontsNotSubsetWhileDeck`
- Meaning: Embedded fonts not subset while the deck uses fewer than half of their characters.
- Severity: info

Remediation: Apply `compressEmbeddedFonts`. People who edit the deck later can then type only the characters that are in it.

## PSL3403

- Name: `EstimatedDeckSizeAboveThreshold`
- Meaning: Estimated deck size above the threshold (default 100 MB).
- Severity: info

Remediation: Apply `compressPresentation`, which compresses images and fonts and removes what nothing uses.
