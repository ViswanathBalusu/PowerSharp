# PSDL binary format

The binary form of a display list, version 1.2 (major version 1, minor version 2; a list is written with the lowest minor version that holds it, section 11). It is what the managed encoder (`PsdlWriter`) writes, what the managed decoder (`PsdlReader`) reads, what the golden files under `tests/fixtures/psdl/` contain and what the Rust core decodes in `display_list_load`
([spec 03](../spec/03-display-list.md) section 8; FR-DLS-080 to FR-DLS-087, TR-DLS-001, TR-DLS-004, TR-DLS-006; tasks T03.10.01 to T03.10.07 and T26.02.01 to T26.02.07). The text form of the same lists is [psdl-text.md](psdl-text.md).

The words MUST, SHOULD and MAY are used as in RFC 2119. "Encoder" means the one canonical byte sequence that a display list has. "Decoder" means anything that reads the format, managed or native; a decoder accepts exactly the files that this document allows, and rejects every other byte sequence without reading outside its buffer (FR-DLS-083).

Review status: written for the sign-off of the owner of E26, which is acceptance criterion 1 of story S03.10. The sign-off is recorded in the pull request, not in this file.

Status of the types the format names: every construct below exists in `PowerSharp.Graphics`. `GlyphRun.SyntheticStyle` (FR-DLS-063) is encoded in `GLYPH_RUNS` (T03.07.07). `SweepGradientPaint` and `LayerParams.Composite` are encoded by minor version 1 of this format (sections 5.6, 5.9 and 11, task T03.14.05); `LinkTarget.ScreenTip` and the table and list attributes of `StructureTag` by minor version 2 (section 5.10).

## 1. Principles

1. **One byte sequence per display list.** Equal display lists (the same commands and the same resource tables in the same order) encode to equal bytes on every platform and in every process (FR-DLS-083). Numbers are stored as their exact IEEE bit patterns, so `0` and `-0` stay different; this is finer than the text form, which rounds to 1/4096 point. Two lists that are equal as text but numbered differently encode to different bytes; a consumer that needs a numbering-independent key uses `DisplayList.ContentHash`.
2. **Little endian, 8-byte aligned sections, no pointers.** Every multi-byte value is little endian. Every section starts at an offset that is a multiple of 8. Nothing in the file is an address; all references are indexes, ranges or byte offsets inside the file.
3. **Flat arrays.** A section is one array: a count, a record size and the records. Variable-length data (path points, gradient stops, glyphs) lives in arrays of its own, and the records of the owning table name a slice of them. A decoder reads a section with one function.
4. **Exactly what the model holds.** Every field of every resource and command payload that the display list defines is stored, except what is derived (path bounds, element bounds, the element index, flattened geometry) and what only describes how the list was produced (`DroppedCommandCount`). Command bounds are stored in an optional section.
5. **Self-checking.** Every byte that the format does not assign (padding, reserved fields, unused fields) is zero and a decoder verifies it. Every index, range, count and length is checked before it is used, and each check has a defined error class (section 9).
6. **Compatible growth.** A decoder reads files of its own major version and of any minor version (section 11): it skips optional sections it does not know, rejects required ones, reads records longer than it knows up to the fields it knows, and reports a field with meaning that it does not know as unsupported instead of ignoring it.
7. **The native side never parses fonts or images.** Glyphs are outline paths plus a matrix per glyph; images are handles that the managed side resolves through a callback table (FR-DLS-084).

## 2. File layout

```
offset 0                 file header                  16 bytes
offset 16                section table                24 bytes per section
offset 16 + 24n          section 0, then padding to a multiple of 8 bytes
                         section 1, then padding ...
                         last section, then padding to a multiple of 8 bytes   (end of file)
```

### 2.1 Header

| Offset | Type | Field | Value |
|---|---|---|---|
| 0 | 4 bytes | magic | the ASCII bytes `P S D L` (`50 53 44 4C`) |
| 4 | `u16` | major | 1 |
| 6 | `u16` | minor | 0 or 1: the lowest minor version that holds the list (section 11); 1 when it has a sweep gradient or a layer whose composite operator is not SourceOver |
| 8 | `u32` | flags | reserved, 0 |
| 12 | `u32` | section count n | the number of entries in the section table |

### 2.2 Section table

Entry i (0 <= i < n) starts at offset `16 + 24 * i`:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | kind | the section kind of section 4 |
| 4 | `u32` | flags | bit 0 is the required bit: 1 means a decoder that does not know the kind must reject the file, 0 means it may skip the section; bits 1 to 31 are reserved, 0 |
| 8 | `u64` | offset | byte offset of the section from the start of the file |
| 16 | `u64` | length | byte length of the section, not counting the padding after it |

### 2.3 Layout rules

A decoder checks these in order, with 64-bit arithmetic that cannot overflow, before it reads any section:

1. The buffer holds at least the 16 header bytes and the magic is `PSDL`.
2. The major version is 1; any other major version is rejected as an unsupported version. Any minor version is accepted.
3. The header flags and the reserved bits of every table entry are 0, or the file is rejected (section 11 says which class).
4. The table fits: `16 + 24 * n` does not exceed the buffer length.
5. The kinds in the table are strictly ascending. A kind that repeats or goes down is malformed.
6. The first section starts at `16 + 24 * n`, and each following section starts at the end of the previous one rounded up to a multiple of 8. There are no gaps and no overlaps, so the offsets are fully determined by the lengths.
7. Every padding byte (between sections and after the last) is 0.
8. The buffer ends at the end of the last section rounded up to a multiple of 8. A longer or shorter buffer is malformed. A file without sections is malformed, because the `PAGE` section is required.
9. A section whose kind the decoder knows has the required bit that section 4 gives it; any other value is malformed.
10. A section whose kind the decoder does not know is skipped when its required bit is 0, and rejects the file as unsupported when it is 1. Its extent is checked by rules 6 to 8 either way.

Because rules 6 and 8 fix every offset, the table of a valid file carries no information beyond kinds, flags and lengths; the offsets exist so that a decoder can slice sections without summing, and so that a corrupted length is detected by comparison.

### 2.4 Sections and arrays

Every section of this version of the format is one array. Its body is

| Offset | Type | Field |
|---|---|---|
| 0 | `u32` | count: the number of records |
| 4 | `u32` | stride: the number of bytes of one record |
| 8 | count * stride bytes | the records, back to back |

and the section length is exactly `8 + count * stride`. Section offsets are multiples of 8, so the records start 8-aligned and a field at a multiple of 4 bytes inside a record is 4-aligned in memory.

The stride of an array of primitive values (`u8`, `u16`, `f32` pairs, bytes) is fixed by the kind and a decoder rejects any other value. The stride of a record array is at least the record size that section 5 gives and a multiple of 4. A larger stride means that a newer minor version appended fields: the decoder reads the fields it knows and checks that the other bytes of the record are 0 (section 11).

A section with `count` 0 is valid. The encoder omits every section that has no records, except `PAGE`; a decoder treats an absent section as an empty one. The tables below call a section "empty" for this reason.

## 3. Conventions

### 3.1 Types

| Name | Meaning |
|---|---|
| `u8`, `u16`, `u32`, `u64`, `i32` | little-endian unsigned and two's-complement signed integers |
| `f32` | IEEE 754 binary32, little endian. Every `f32` is finite (a NaN or infinity is malformed); `-0` is accepted and kept |
| `bool` | a `u8` that is 0 or 1; any other value is malformed |
| `index` | a `u32` that is a zero-based position in a table named by the field. The value `0xFFFFFFFF` (written NONE) means "no entry" where the field allows it |
| `enum` | a `u8` holding the numeric value of the C# member of section 3.3 |
| `point` | two `f32`: x, y |
| `rect` | four `f32`: x, y, width, height |
| `color` | four `f32`: red, green, blue, alpha; non-linear sRGB, straight alpha (`ColorF`) |
| `matrix` | six `f32`: M11, M12, M21, M22, M31, M32 of a `Matrix3x2`; row vectors, `p' = p x M` |
| `blob id` | 32 bytes: the SHA-256 digest of the content, in the order of its usual hexadecimal text (`BlobId`) |
| `string` | an `index` into `STRING_INDEX` (section 5.3), or NONE where the field allows it |
| `range` | two `u32` fields, first and count, that name `count` consecutive records of another array starting at `first`; the end `first + count` is computed in 64 bits and must not exceed the count of that array |

A point, rect or matrix is finite in every field. Where a field says "in [0, 1]" a NaN is also rejected (it is not finite). Unless a field says otherwise, `reserved` means 0.

### 3.2 Ranges that tile

A slice that a record names must not be shared. For every pair of a table and the array that it slices, the ranges of the records in index order are consecutive: the `first` of record 0 is 0, the `first` of record i + 1 is the `first` plus the `count` of record i (also when a count is 0), and the counts add up to the count of the array. Section 5 names each such pair with the words "tiles". A decoder rejects any other layout. This rule is what keeps a decoder from building quadratically many objects out of a small file, and it makes a slice's position a function of the counts before it.

### 3.3 Enumerations

The numeric values are those of the C# enumerations of `PowerSharp.Graphics`; they never change within major version 1 and new members are appended. A byte that is not listed is malformed in a file whose minor version is not above the decoder's, and unsupported in a newer one (section 11).

| Enumeration | Values |
|---|---|
| `FillRule` | NonZero 0, EvenOdd 1 |
| `StrokeCap` | Flat 0, Square 1, Round 2 |
| `StrokeJoin` | Miter 0, Round 1, Bevel 2 |
| `PaintKind` | Solid 0, LinearGradient 1, RadialGradient 2, RectGradient 3, ShapeGradient 4, Pattern 5, Image 6; SweepGradient 7 (minor version 1; malformed in a file of minor version 0) |
| `CompositeOperator` | SourceOver 0, Clear 1, Copy 2, Destination 3, DestinationOver 4, SourceIn 5, DestinationIn 6, SourceOut 7, DestinationOut 8, SourceAtop 9, DestinationAtop 10, Xor 11, PlusLighter 12 (minor version 1; a value other than SourceOver is malformed in a file of minor version 0) |
| `ExtendMode` | Pad 0, Repeat 1, Reflect 2 |
| `GradientSpace` | Srgb 0, LinearSrgb 1 |
| `AlphaInterpolation` | Premultiplied 0, Straight 1 |
| `ImageTileMode` | None 0, Tile 1, FlipX 2, FlipY 3, FlipXY 4 |
| `ImageAlignment`, `EffectAlignment` | TopLeft 0, Top 1, TopRight 2, Left 3, Center 4, Right 5, BottomLeft 6, Bottom 7, BottomRight 8 |
| `BlendMode` | Normal 0, Multiply 1, Screen 2, Overlay 3, Darken 4, Lighten 5, ColorDodge 6, ColorBurn 7, HardLight 8, SoftLight 9, Difference 10, Exclusion 11, Hue 12, Saturation 13, Color 14, Luminosity 15 |
| `ImageInterpolation` | Bilinear 0, Nearest 1, Bicubic 2, HighQuality 3 |
| `ImageFormat` | Png 0, Jpeg 1, Gif 2, Bmp 3, Tiff 4, WebP 5, Emf 6, Wmf 7, Svg 8, Other 9 |
| `ImageColorSpace` | Srgb 0, Gray 1, Cmyk 2, Lab 3, ProfiledRgb 4 |
| `PageKind` | Slide 0, NotesPage 1, HandoutPage 2, ShapeThumbnail 3, Other 4 |
| `SoftMaskKind` | Alpha 0, Luminosity 1 |
| `EffectKind` | OuterShadow 0, InnerShadow 1, Glow 2, SoftEdge 3, Reflection 4, Blur 5, FillOverlay 6 |
| `ImageEffectKind` | AlphaBiLevel 0, AlphaCeiling 1, AlphaFloor 2, AlphaInverse 3, AlphaModulate 4, AlphaModulateFixed 5, AlphaReplace 6, BiLevel 7, BlurImage 8, ColorChange 9, ColorReplace 10, Duotone 11, FillOverlayImage 12, Grayscale 13, Hsl 14, Luminance 15, Tint 16 |
| `GlyphOrientation` | Horizontal 0, Vertical 1 |
| `VerticalGlyphForm` | Upright 0, Rotated90 1 |
| `FontFaceStretch` | UltraCondensed 1, ExtraCondensed 2, Condensed 3, SemiCondensed 4, Normal 5, SemiExpanded 6, Expanded 7, ExtraExpanded 8, UltraExpanded 9 |
| `FontFaceStyle` | Normal 0, Italic 1, Oblique 2 |
| `ArtifactKind` | Background 0, Pagination 1, Layout 2 |
| `StructureRole` | Document 0, Part 1, Sect 2, H1 3, H2 4, H3 5, H4 6, H5 7, H6 8, P 9, Span 10, L 11, LI 12, Lbl 13, LBody 14, Table 15, TR 16, TH 17, TD 18, Figure 19, Caption 20, Formula 21, Note 22, Link 23, Annot 24 |
| `LinkKind` | Uri 0, Page 1, NamedAction 2, Email 3 |
| `NamedAction` | NextPage 0, PreviousPage 1, FirstPage 2, LastPage 3, EndShow 4 |
| `Opcode` | the values of section 6 |

`LinkKind` and `NamedAction` follow the order of spec 03 section 4.8; the `LinkTarget` type does not exist yet, and whoever adds it makes its members match these values or changes them here with the encoder. The roles `Link` and `Annot` (FR-DLS-104) take the values after `Note` for the same reason.

### 3.4 Strings

Strings are UTF-8 without a byte order mark and without a terminator, stored once each in `STRING_BYTES` and named by `STRING_INDEX`. A decoder validates every string that a field refers to as well-formed UTF-8 (a lone surrogate, an overlong form and a code point above U+10FFFF are malformed), and does not require the strings to be sorted or distinct. The encoder replaces each unpaired UTF-16 surrogate of a .NET string by U+FFFD, as `Encoding.UTF8.GetBytes` does, so that strings with such content are the one place where binary round trip is not exact. The source text of a glyph run is the exception: it is stored as UTF-16 (section 5.20) and stays exact.

The native decoder treats strings as opaque text. The managed decoder applies the rules of the types it builds: language tags are well-formed BCP 47 tags, element refs and media types are not empty, font family names are not empty.

## 4. Section catalog

Kinds are assigned in ascending order of the table, so a new kind is always appended. Kinds 1 to 23 are required (the required bit is 1); kinds 24 to 29 are optional (the bit is 0): a decoder that cannot use them loses nothing it needs to draw the page.

| Kind | Name | Required | Record or element | Stride | Section |
|---|---|---|---|---|---|
| 1 | `PAGE` | yes | the page description (exactly 1) | 56 | 5.1 |
| 2 | `COMMANDS` | yes | one byte of the command streams | 1 | 5.2 |
| 3 | `SUBLISTS` | yes | the command stream of a sub-list | 12 | 5.2 |
| 4 | `STRING_INDEX` | yes | offset and length of a string | 8 | 5.3 |
| 5 | `STRING_BYTES` | yes | one byte of UTF-8 | 1 | 5.3 |
| 6 | `PATHS` | yes | a path: ranges of verbs and points | 16 | 5.4 |
| 7 | `PATH_VERBS` | yes | one verb | 1 | 5.4 |
| 8 | `PATH_POINTS` | yes | one point | 8 | 5.4 |
| 9 | `STROKES` | yes | a stroke style | 24 | 5.5 |
| 10 | `DASHES` | yes | one dash or gap length (`f32`) | 4 | 5.5 |
| 11 | `PAINTS` | yes | a paint | 80 | 5.6 |
| 12 | `GRADIENT_STOPS` | yes | one gradient stop | 20 | 5.6 |
| 13 | `IMAGES` | yes | an image resource | 128 | 5.7 |
| 14 | `IMAGE_EFFECTS` | yes | one image effect | 48 | 5.7 |
| 15 | `GLYPH_OUTLINES` | yes | a glyph outline path | 24 | 5.8 |
| 16 | `GLYPH_RUNS` | yes | a glyph run: range of glyphs | 24 | 5.8 |
| 17 | `GLYPHS` | yes | one glyph: outline and matrix | 32 | 5.8 |
| 18 | `LAYERS` | yes | the parameters of a layer | 40 in minor version 0, 44 from minor version 1 on | 5.9 |
| 19 | `EFFECTS` | yes | one layer effect | 56 | 5.9 |
| 20 | `MASKS` | yes | a soft mask | 288 | 5.9 |
| 21 | `LINKS` | yes | a link target | 16 before minor version 2, 20 in minor version 2 | 5.10 |
| 22 | `TAGS` | yes | a structure tag | 48 before minor version 2, 60 in minor version 2 | 5.10 |
| 23 | `ELEMENTS` | yes | an element annotation | 4 | 5.10 |
| 24 | `BOUNDS` | no | the bounds of one page command | 16 | 5.11 |
| 25 | `RUN_INFO` | no | the managed description of a glyph run | 72 | 5.12 |
| 26 | `GLYPH_INFO` | no | the managed description of a glyph | 24 | 5.12 |
| 27 | `RUN_TEXT` | no | one UTF-16 code unit of glyph-run source text | 2 | 5.12 |
| 28 | `ASSOCIATED_CONTENT` | no | an associated content item of a tag | 16 | 5.10 |
| 29 | `CONTENT_BYTES` | no | one byte of associated content | 1 | 5.10 |

In the words of the story: strings are kinds 4 and 5; paths 6 to 8; strokes 9 and 10; paints 11 and 12; images 13 and 14; glyph outlines 15; glyph runs 16 and 17; the glyph-run info 25 to 27; sub-lists 3; links 21; tags 22, 28 and 29; element annotations 23; commands 2; bounds 24. Pages, layers, effects and soft masks have kinds of their own because their records are not resources of the display list but are named by commands and layers.

Resource IDs of the display list (`PathId`, `PaintId`, `StrokeId`, `ImageId`, `GlyphRunId`, `SubListId`, `LinkId`, `TagId`) are the zero-based positions in the tables `PATHS`, `PAINTS`, `STROKES`, `IMAGES`, `GLYPH_RUNS`, `SUBLISTS`, `LINKS` and `TAGS`.

## 5. Section layouts

Offsets in the record tables are from the start of a record. "Checks" lists what a decoder verifies beyond the rules of section 2 and 3; a failed check is a malformed file unless the section says otherwise. An index into another table is always checked against the count of that table, and NONE is accepted only where the field says so.

### 5.1 PAGE (kind 1)

Exactly one record, stride 56. It is the header of the page that the display list draws and the descriptor of its command stream.

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `f32` | width | page width in points; at least 0 |
| 4 | `f32` | height | page height in points; at least 0 |
| 8 | `color` | background | the page background; all four `f32` are 0 when has_background is 0 |
| 24 | `bool` | has_background | 0: transparent page |
| 25 | `enum` | page_kind | `PageKind` |
| 26 | `u16` | reserved | |
| 28 | `u32` | page_index | zero-based page index; at most 2147483647 |
| 32 | `string` | label | the page label; the empty string is a string |
| 36 | `string` | language | BCP 47 tag, or NONE |
| 40 | `string` | source_element_ref | canonical element ref of spec 38 section 4, or NONE |
| 44 | `u32` | command_count | the number of commands of the page stream |
| 48 | `u32` | command_bytes | the byte length of the page stream; the stream starts at byte 0 of `COMMANDS` |
| 52 | `u32` | reserved | |

Checks: the section has count 1; the string indexes exist; `command_count` does not exceed `MaxDisplayListCommands`.

### 5.2 COMMANDS (kind 2) and SUBLISTS (kind 3)

`COMMANDS` is an array of bytes (stride 1): the command streams of the page and of every sub-list, back to back. A command stream is a sequence of commands, each an opcode byte followed by the payload of that opcode (section 6); the sequence is not padded. `SUBLISTS` has one record of stride 12 per sub-list, in `SubListId` order:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | command_offset | byte offset of the stream in `COMMANDS` |
| 4 | `u32` | command_count | the number of commands of the stream |
| 8 | `u32` | command_bytes | the byte length of the stream |

The streams tile `COMMANDS`: the page stream is bytes `[0, page.command_bytes)`, the stream of sub-list 0 starts where it ends, sub-list k + 1 starts where sub-list k ends, and the last stream ends at the count of `COMMANDS`. Each stream is decoded on its own; its length in bytes and its command count must both be used up exactly, with no byte left over and no command that crosses the end. A stream is balanced (section 6.2). Sub-lists have no tables of their own: the indexes in their commands name the tables of the whole file, which is what the display-list builder guarantees for the sub-lists of one page.

Checks: `count` of `SUBLISTS` does not exceed `MaxDisplayListResourcesPerKind`; every `command_count` does not exceed `MaxDisplayListCommands`; the sub-list references are acyclic and not deeper than `MaxSubListDepth` (section 9.3).

### 5.3 STRING_INDEX (kind 4) and STRING_BYTES (kind 5)

`STRING_BYTES` holds the UTF-8 bytes of all strings (stride 1, count = the number of bytes). `STRING_INDEX` has one record per string, stride 8:

| Offset | Type | Field |
|---|---|---|
| 0 | `u32` | offset into `STRING_BYTES` |
| 4 | `u32` | length in bytes |

Checks: `offset + length` does not exceed the count of `STRING_BYTES` (an empty string may have any offset up to and including that count; the encoder writes 0); every string that a field refers to is well-formed UTF-8. An empty `STRING_BYTES` is absent, and an empty string then has offset 0 and length 0.

### 5.4 PATHS (kind 6), PATH_VERBS (kind 7), PATH_POINTS (kind 8)

`PATH_VERBS` is an array of verb bytes, `PATH_POINTS` an array of points (stride 8: `f32` x, `f32` y). `PATHS` has one record per path in `PathId` order, stride 16:

| Offset | Type | Field |
|---|---|---|
| 0 | `u32` | verb_first |
| 4 | `u32` | verb_count |
| 8 | `u32` | point_first |
| 12 | `u32` | point_count |

Verbs are the values of `PathVerb`: MoveTo 0, LineTo 1, QuadTo 2, CubicTo 3, Close 4. A verb consumes 1, 1, 2, 3 and 0 points. Coordinates are in the space of the command that uses the path (the user space at that command), except for glyph outlines (section 5.8).

Tiling: the verb ranges of the records of `PATHS`, followed by the verb ranges of the records of `GLYPH_OUTLINES` that are embedded, tile `PATH_VERBS`; the point ranges tile `PATH_POINTS` in the same way. An empty path has two empty ranges.

Checks, for every path and for every embedded outline: every verb is at most 4; the points the verbs consume add up to `point_count`; and the verb sequence is canonical (FR-DLS-022): it is empty, or it is one or more subpaths, each being a MoveTo followed by one or more of LineTo, QuadTo and CubicTo and then optionally a Close, or a MoveTo followed directly by a Close (a zero-length subpath, which is kept). No MoveTo follows a MoveTo, nothing but a MoveTo follows a Close, and the path does not end with a MoveTo. The number of paths does not exceed `MaxDisplayListResourcesPerKind`, and `PATH_POINTS` does not hold more than `MaxDisplayListPathPoints` points.

### 5.5 STROKES (kind 9) and DASHES (kind 10)

`DASHES` is an array of `f32` (stride 4). `STROKES` has one record per stroke style in `StrokeId` order, stride 24:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `f32` | width | user-space points; at least 0 (0 is a hairline) |
| 4 | `f32` | miter_limit | at least 1 |
| 8 | `f32` | dash_offset | any finite value, negative allowed |
| 12 | `u32` | dash_first | |
| 16 | `u32` | dash_count | even; 0 for a solid stroke |
| 20 | `enum` | cap | `StrokeCap` |
| 21 | `enum` | join | `StrokeJoin` |
| 22 | `bool` | caps_on_dashes | |
| 23 | `u8` | reserved | |

The dash ranges tile `DASHES`. Checks: every dash entry is finite and greater than 0, and the sum of the entries, added in order in single precision, is finite.

### 5.6 PAINTS (kind 11) and GRADIENT_STOPS (kind 12)

`GRADIENT_STOPS` has one record per stop, stride 20: `f32` offset, then a `color`. `PAINTS` has one record per paint in `PaintId` order, stride 80:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | kind | `PaintKind` |
| 1 | `enum` | extend | `ExtendMode`; 0 for kinds without one |
| 2 | `enum` | space | `GradientSpace`; 0 for kinds without one |
| 3 | `enum` | alpha | `AlphaInterpolation`; 0 for kinds without one |
| 4 | `enum` | tile_mode | `ImageTileMode`; image paints only |
| 5 | `enum` | alignment | `ImageAlignment`; image paints only |
| 6 | `u8` | tile_source | pattern paints: 0 tile is a sub-list, 1 tile is an image |
| 7 | `u8` | reserved | |
| 8 | `u32` | stops_first | gradient paints |
| 12 | `u32` | stops_count | gradient paints; at least 1 |
| 16 | `u32` | ref | an index, by kind (below); 0 when unused |
| 20 | `u32` | reserved | |
| 24 | `matrix` | transform | the paint transform; the identity is stored as `1 0 0 1 0 0`; all 0 for a solid paint |
| 48 | 8 x `f32` | g0 to g7 | geometry, by kind (below); the unused ones are 0 |

The meaning of `ref` and of g0 to g7 by kind:

| Kind | `ref` | Geometry | Other fields |
|---|---|---|---|
| Solid | unused | g0 to g3: the color | no stops, no transform, extend, space and alpha 0 |
| LinearGradient | unused | g0, g1: start; g2, g3: end | stops, extend, space, alpha, transform |
| RadialGradient | unused | g0, g1: focal center; g2, g3: center; g4: focal radius (at least 0); g5: radius (at least 0) | stops, extend, space, alpha, transform |
| RectGradient | unused | g0 to g3: focus rect; g4 to g7: bounds rect (sizes at least 0) | stops, space, alpha, transform; extend 0 |
| ShapeGradient | path index of the boundary | g0 to g3: focus rect (size at least 0) | stops, space, alpha, transform; extend 0 |
| Pattern | by tile_source: sub-list index or image index | g0 to g3: tile rect (width and height greater than 0) | transform; no stops |
| Image | image index | g0: scale x; g1: scale y (both greater than 0) | tile_mode, alignment, transform; no stops |
| SweepGradient (minor version 1) | unused | g0, g1: center; g2: start angle; g3: end angle (radians from the positive x axis toward the positive y axis of the paint space, any finite values, stored as `SweepGradientPaint` holds them, FR-DLS-038) | stops, extend, space, alpha, transform; tile_mode, alignment and tile_source 0 |

Kind 7 is defined by minor version 1: a file of minor version 0 that has it is malformed. The record of a sweep gradient is laid out like that of a linear gradient, with the angles in g2 and g3 in place of the end point.

Gradient stops are stored as the display-list builder normalizes them (FR-DLS-031): offsets in [0, 1] and non-decreasing within a paint; a single stop is a gradient with one stop. The stop ranges tile `GRADIENT_STOPS`. Checks: every color component is finite; `stops_count` is at least 1 for a gradient kind and 0 for the other kinds; the enumerations are defined; unused fields are 0.

### 5.7 IMAGES (kind 13) and IMAGE_EFFECTS (kind 14)

An image record, in `ImageId` order, stride 128:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | format | `ImageFormat` |
| 1 | `enum` | color_space | `ImageColorSpace` |
| 2 | `bool` | is_vector | 1 for a vector image (format Emf, Wmf or Svg), which carries a sub-list |
| 3 | `bool` | has_icc | |
| 4 | `u32` | handle | the image handle of section 8 |
| 8 | `u32` | pixel_width | intrinsic size in pixels; at most 2147483647 |
| 12 | `u32` | pixel_height | |
| 16 | `f32` | dpi_x | at least 0; 0 when the source states none |
| 20 | `f32` | dpi_y | |
| 24 | `rect` | crop | in the unit square of the image; width and height greater than 0; may extend beyond [0, 1] |
| 40 | `u32` | effects_first | range into `IMAGE_EFFECTS`: the top-level chain |
| 44 | `u32` | effects_count | |
| 48 | `u32` | vector_sublist | sub-list index for a vector image, NONE for a raster image |
| 52 | `f32` | vector_width | intrinsic size in points of a vector image, greater than 0; 0 for a raster image |
| 56 | `f32` | vector_height | |
| 60 | `u32` | reserved | |
| 64 | `blob id` | source | the content identity of the encoded image bytes; not all zero |
| 96 | `blob id` | icc_profile | the identity of the ICC profile; all zero when has_icc is 0 |

The record carries no pixels and no file name. Checks: a raster image (`is_vector` 0) has a format other than Emf, Wmf and Svg and a pixel size greater than 0 in both directions; a vector image has one of those formats, a valid sub-list index, finite positive `vector_width` and `vector_height` and a pixel size that may be 0 in either direction; color space ProfiledRgb needs `has_icc` 1; every `handle` is unique within the file.

`IMAGE_EFFECTS` holds the image effects (FR-DLS-052) of all images. A record, stride 48:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | kind | `ImageEffectKind` |
| 1 | `u8` | flag | a `bool`, by kind |
| 2 | `u8` | reserved | |
| 3 | `enum` | blend | `BlendMode`, for FillOverlayImage only; 0 otherwise |
| 4 | `u32` | ref | by kind |
| 8 | `u32` | nested_count | AlphaModulate only; 0 otherwise |
| 12 | 8 x `f32` | p0 to p7 | parameters by kind; the unused ones are 0 |
| 44 | `u32` | reserved | |

| Kind | Fields |
|---|---|
| AlphaBiLevel | p0: threshold in [0, 1] |
| AlphaCeiling, AlphaFloor, Grayscale | none |
| AlphaInverse | flag: has a color; p0 to p3: the color (alpha in [0, 1]); all 0 when the flag is 0 |
| AlphaModulate | ref: first record of the nested chain; nested_count: its length |
| AlphaModulateFixed | p0: amount, at least 0 |
| AlphaReplace | p0: alpha in [0, 1] |
| BiLevel | p0: threshold in [0, 1] |
| BlurImage | p0: radius, at least 0; flag: grow |
| ColorChange | p0 to p3: from color; p4 to p7: to color (alpha of both in [0, 1]); flag: use_alpha |
| ColorReplace | p0 to p3: color (alpha in [0, 1]) |
| Duotone | p0 to p3: first color; p4 to p7: second color (alpha of both in [0, 1]) |
| FillOverlayImage | ref: paint index; blend: the blend mode |
| Hsl | ref: hue in units of 1/60000 degree, at least 0 and less than 21600000; p0: saturation in [-1, 1]; p1: luminance in [-1, 1] |
| Luminance | p0: brightness in [-1, 1]; p1: contrast in [-1, 1] |
| Tint | ref: hue as for Hsl; p0: amount in [-1, 1] |

The chains are laid out depth first, which fixes where each one starts (the tiling rule of section 3.2 for a tree): the encoder writes the top-level chain of image 0, then, for each AlphaModulate record of that chain in order, the nested chain of that record followed in turn by the nested chains of its own AlphaModulate records; then the chain of image 1, and so on. A decoder reads an image's chain starting at a cursor that is 0 for image 0 and the end of the previous image's chains afterwards; each chain (`effects_first`/`effects_count` or `ref`/`nested_count`) must start exactly at the cursor, which then advances by its count, and the chains of the AlphaModulate records of a chain are read next, in order, before the cursor leaves that chain's subtree. At the end the cursor equals the count of `IMAGE_EFFECTS`. AlphaModulate chains are nested at most 16 deep (`AlphaModulateEffect.MaxNestingDepth`). A FillOverlayImage effect names a paint; the paint may in turn name this image only if the sub-list acyclicity rule of section 9.3 still holds.

### 5.8 Glyph runs: GLYPH_OUTLINES (kind 15), GLYPH_RUNS (kind 16), GLYPHS (kind 17)

The native side never parses fonts (FR-DLS-084). A glyph run is stored as a list of glyphs, each an outline and a matrix. This is how the encoder gets them from a `GlyphRun` (the helpers of `GlyphRunGeometry` define the geometry for every backend, so the encoder calls them instead of repeating their arithmetic):

* The outline of a glyph is `IFontFaceRef.GetOutline(glyphId)`: a path in em units, +y up, the origin on the baseline. When the run has a synthetic bold width, the outline is first emboldened with `SyntheticStyle.EmboldenOutline` in em units, so the stored outline is the one that is drawn and the rasterizer never emboldens.
* The matrix of glyph i is `GlyphRunGeometry.GetGlyphTransforms(run, style)[i]`: it maps em-unit outline space to page space and contains the em size, the flip from +y up to +y down, the pen position and offset of the glyph, the orientation and form of the glyph and the oblique skew. Points are transformed as `p' = p x M` and then by the transform stack at the drawing command.
* The outlines are deduplicated: one `GLYPH_OUTLINES` record per distinct (face identity, glyph ID, synthetic bold width as `f32` bits), numbered in order of first use while the encoder walks the glyph runs in `GlyphRunId` order and their glyphs in visual order.

A `GLYPH_OUTLINES` record, stride 24:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | flags | bit 0: the outline is embedded; bits 1 to 31 reserved |
| 4 | `u32` | verb_first | range of the outline's verbs in `PATH_VERBS` |
| 8 | `u32` | verb_count | |
| 12 | `u32` | point_first | range of the outline's points in `PATH_POINTS` |
| 16 | `u32` | point_count | |
| 20 | `u32` | reserved | |

An embedded outline has the canonical path rules of section 5.4; its ranges follow the ranges of the paths of `PATHS` in the tiling of `PATH_VERBS` and `PATH_POINTS`. An outline that is not embedded (bit 0 is 0) has all four range fields 0 and is requested by the native side through the `get_glyph_outline` callback, with its record index as the outline ID (section 8). The encoder of version 1.0 embeds every outline; decoders accept both forms (FR-NAT-028). A space has an embedded outline without verbs.

A `GLYPH_RUNS` record, in `GlyphRunId` order, stride 24:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | glyph_first | range of the run's glyphs in `GLYPHS`, in visual order |
| 4 | `u32` | glyph_count | |
| 8 | `f32` | em_size | greater than 0 |
| 12 | `f32` | bold_width | the synthetic bold width in em units that is already applied to the outlines; at least 0; information only |
| 16 | `f32` | oblique_angle | the synthetic oblique angle in radians that is already applied to the matrices; strictly between -pi/2 and pi/2; information only |
| 20 | `enum` | orientation | `GlyphOrientation` |
| 21 | 3 bytes | reserved | |

A `GLYPHS` record, stride 32:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | outline | index into `GLYPH_OUTLINES` |
| 4 | `matrix` | transform | em-unit outline space to page space, as above |
| 28 | `enum` | form | `VerticalGlyphForm`; Upright in a horizontal run |
| 29 | 3 bytes | reserved | |

The glyph ranges tile `GLYPHS`. A rasterizer draws the glyphs of a run together, as one path of all outlines each moved by its own matrix, filled with `FillRule.NonZero`, exactly as `GlyphRunGeometry.GetOutline` combines them. `bold_width` and `oblique_angle` are for a managed decoder that rebuilds the run and for anyone who wants to know; a rasterizer MUST NOT apply them again. The orientation and the form are information as well, because the matrices already contain them.

Checks: the em size is finite and greater than 0; `bold_width` is finite and at least 0; `oblique_angle` is finite with an absolute value below pi/2; every `outline` index exists; `form` is 1 only in a vertical run; the number of glyph runs does not exceed `MaxDisplayListResourcesPerKind`.

### 5.9 Layers: LAYERS (kind 18), EFFECTS (kind 19), MASKS (kind 20)

A `PushLayer` command names one `LAYERS` record by index. The encoder writes one record per `PushLayer` command, in stream order (the page stream, then the sub-list streams in `SubListId` order); records are not shared. A record has stride 40 in a file of minor version 0 and stride 44 in a file of minor version 1 (the encoder writes the stride of the file's minor version, so all records of a file have the same length):

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `f32` | opacity | in [0, 1] |
| 4 | `enum` | blend | `BlendMode` |
| 5 | `bool` | isolated | |
| 6 | `bool` | has_bounds | |
| 7 | `u8` | reserved | |
| 8 | `u32` | clip_path | path index of the clip around the group, or NONE |
| 12 | `u32` | mask | `MASKS` index, or NONE |
| 16 | `u32` | effects_first | range into `EFFECTS`: the ordered effect stack |
| 20 | `u32` | effects_count | 0 for no effects (an empty stack is stored as none) |
| 24 | `rect` | bounds | the bounds hint in page space; width and height at least 0; all 0 when has_bounds is 0 |
| 40 | `enum` | composite | minor version 1: `CompositeOperator` of `LayerParams.Composite` (FR-DLS-047); the layer result is blended with `blend` and then composited with this operator |
| 41 | 3 bytes | reserved | minor version 1 |

A record of stride 40 has no `composite` field and means SourceOver, in a file of any minor version, so every file of version 1.0 reads as before. A decoder that knows minor version 1 accepts a stride of 40 or of at least 44; in a file of minor version 0 a `composite` other than SourceOver is malformed (the value does not exist in that version), and a minor version 0 decoder that meets stride 44 checks bytes 40 to 43 as appended fields (section 11), so it rejects a non-zero operator as unsupported.

The effect ranges of the layers tile `EFFECTS`. An `EFFECTS` record, stride 56, is one effect of a stack:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | kind | `EffectKind` |
| 1 | `enum` | alignment | `EffectAlignment`; OuterShadow and Reflection only |
| 2 | `bool` | flag | rotate_with_shape (OuterShadow, Reflection) or grow (Blur); 0 otherwise |
| 3 | `enum` | blend | `BlendMode`, FillOverlay only |
| 4 | `u32` | ref | paint index, FillOverlay only |
| 8 | 12 x `f32` | p0 to p11 | parameters by kind; the unused ones are 0 |

| Kind | Parameters |
|---|---|
| OuterShadow | p0 to p3: color; p4: blur radius; p5: distance; p6: direction; p7: scale x; p8: scale y; p9: skew x; p10: skew y; alignment; flag: rotate_with_shape |
| InnerShadow | p0 to p3: color; p4: blur radius; p5: distance; p6: direction |
| Glow | p0 to p3: color; p4: radius |
| SoftEdge | p0: radius |
| Reflection | p0: blur radius; p1: start opacity; p2: end opacity; p3: start position; p4: end position; p5: distance; p6: direction; p7: fade direction; p8: scale x; p9: scale y; p10: skew x; p11: skew y; alignment; flag: rotate_with_shape |
| Blur | p0: radius; flag: grow |
| FillOverlay | ref: paint index; blend |

Lengths and radii are in page-space points after the layer transform (FR-DLS-046); directions are radians. Checks of an effect, as `EffectChecks` makes them: radii and distances are at least 0; opacities and positions are in [0, 1]; angles are finite; scale factors are finite and not 0; a color has finite components and an alpha in [0, 1].

A `MASKS` record is a soft mask (FR-DLS-042), stride 288:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | kind | `SoftMaskKind` |
| 1 | `bool` | has_table | |
| 2 | `u16` | reserved | |
| 4 | `u32` | sublist | the sub-list that is rendered to produce the mask |
| 8 | `color` | backdrop | Luminosity: the backdrop color, every component in [0, 1]; Alpha: all 0 |
| 24 | 8 bytes | reserved | |
| 32 | 256 bytes | table | the transfer table: entry i is the 8-bit value that replaces mask value i; all 0 when has_table is 0 |

Checks of a layer: the clip path, mask and effect ranges are valid; has_bounds agrees with the rect; `composite` is defined and allowed by the file's minor version; unused and reserved fields are 0. The number of layers and masks is bounded by the section length.

### 5.10 Links and structure: LINKS (kind 21), TAGS (kind 22), ELEMENTS (kind 23), ASSOCIATED_CONTENT (kind 28), CONTENT_BYTES (kind 29)

`LINKS` has one record per link target in `LinkId` order, stride 16 in a file of minor version 0 or 1 and stride 20 in a file of minor version 2:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | kind | `LinkKind` |
| 1 | `enum` | action | `NamedAction`, for kind NamedAction; 0 otherwise |
| 2 | `u16` | reserved | |
| 4 | `u32` | a | Uri: the URI (`string`); Page: the zero-based page index (at most 2147483647); NamedAction: unused, 0; Email: the address (`string`) |
| 8 | `u32` | b | Email: the subject (`string`) or NONE; 0 for the other kinds |
| 12 | `u32` | reserved | |
| 16 | `u32` | screen_tip | minor version 2: the index of the screen tip in `STRING_INDEX` plus 1, or 0 for none |

`TAGS` has one record per structure tag in `TagId` order, stride 48 in a file of minor version 0 or 1 and stride 60 in a file of minor version 2. A text attribute that is absent is NONE; an empty alternate text is the empty string (absence is not the empty string):

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `enum` | role | `StructureRole` |
| 1 | `u8` | reserved | |
| 2 | `u16` | flags | bit 0: has_bounding_box; bit 1: has_order; bits 2 to 15 reserved |
| 4 | `string` | alternate_text | or NONE |
| 8 | `string` | actual_text | or NONE |
| 12 | `string` | language | BCP 47 tag, or NONE |
| 16 | `string` | title | or NONE |
| 20 | `rect` | bounding_box | page space, size at least 0; all 0 when bit 0 of flags is 0 |
| 36 | `i32` | order | the reading-order index of FR-DLS-104; 0 when bit 1 of flags is 0 |
| 40 | `u32` | content_first | range of the tag's associated content in `ASSOCIATED_CONTENT` |
| 44 | `u32` | content_count | 0 for none |
| 48 | `u8` | header_scope | minor version 2: 0 when not given, else 1 more than the `TableHeaderScope` (1 Row, 2 Column, 3 Both) |
| 49 | `u8` | list_numbering | minor version 2: 0 when not given, else 1 more than the `ListNumbering` (1 None, 2 Disc, 3 Circle, 4 Square, 5 Decimal, 6 UpperRoman, 7 LowerRoman, 8 UpperAlpha, 9 LowerAlpha) |
| 50 | `u16` | reserved | minor version 2 |
| 52 | `u32` | row_span | minor version 2: the rows that a cell takes, at most 2147483647; 0 when not given |
| 56 | `u32` | column_span | minor version 2: the columns that a cell takes, at most 2147483647; 0 when not given |

A `LINKS` record of stride 16 has no screen tip and a `TAGS` record of stride 48 has none of the last attributes, in a file of any minor version. A longer record in a file of minor version 0 or 1 is read, and a value other than 0 in one of these fields is malformed there.

`ASSOCIATED_CONTENT` has one record per item, stride 16, and the items of the tags tile it in tag order; `CONTENT_BYTES` holds the bytes of all items, back to back (stride 1):

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `string` | media_type | `type/subtype` without parameters (RFC 6838 section 4.2) |
| 4 | `string` | name | or NONE |
| 8 | `u32` | byte_first | |
| 12 | `u32` | byte_length | |

The byte ranges of the items tile `CONTENT_BYTES`. The two content sections are optional: a decoder that skips them reads tags without associated content, and a decoder that does not skip them checks that every `content_count` that is not 0 has its range inside `ASSOCIATED_CONTENT` (a tag with content in a file that lacks the section is malformed). The limits of chapter 05 for associated content apply to a decoder that keeps the bytes (FR-DLS-101); the per-item and per-tag byte limits of the builder are the ones in `BuilderLimits`.

`ELEMENTS` has one record per `BeginElement` command, stride 4: the canonical element ref as a `string`. The encoder numbers the records in stream order (the page stream, then the sub-list streams in `SubListId` order), and the commands name them by that index (section 6).

Checks: the enumerations are defined; every string index exists; `content` ranges and `order` follow their flags; the number of links and tags does not exceed `MaxDisplayListResourcesPerKind`.

### 5.11 BOUNDS (kind 24)

An optional array of `rect` (stride 16), one entry per command of the page stream, in stream order: the conservative page-space bounds of that command as `DisplayList.CommandBounds` defines them (FR-DLS-016). It lets a rasterizer cull and size raster islands without recomputing. The count of the array equals `page.command_count`, every entry is finite with width and height at least 0, and a decoder that does not need it skips it. Sub-lists have no bounds. The element bounds (`ElementIndex`) are not stored; a decoder derives them from the commands and these bounds. A list without command bounds has no `BOUNDS` section.

### 5.12 Glyph-run information: RUN_INFO (kind 25), GLYPH_INFO (kind 26), RUN_TEXT (kind 27)

The three sections are optional and come together. The native side ignores them. A managed decoder needs them to rebuild a `GlyphRun` (`GlyphRun.Create` needs the face, the glyph IDs, the positions, the clusters and the source text), because the main sections hold only outlines and matrices. When a list has glyph runs the encoder writes all of `RUN_INFO` and `GLYPH_INFO`; it omits `RUN_TEXT` when every source text is empty. The encoder offers to leave all three out (the file then can be drawn but not turned back into glyph runs; a managed decoder reports that as an error unless its options say otherwise).

`RUN_INFO` has one record per glyph run in `GlyphRunId` order, stride 72:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `string` | family | font family name of the face identity; not empty |
| 4 | `u32` | weight | 1 to 1000 |
| 8 | `u32` | face_index | index of the face inside its font file; at most 2147483647 |
| 12 | `enum` | stretch | `FontFaceStretch` |
| 13 | `enum` | style | `FontFaceStyle` |
| 14 | `u8` | bidi_level | 0 to 125 |
| 15 | `u8` | reserved | |
| 16 | `point` | origin | the baseline origin of the first glyph in page space (`GlyphRun.Origin`) |
| 24 | `string` | language | BCP 47 tag, or NONE |
| 28 | `u32` | text_first | range of the run's source text in `RUN_TEXT`, in UTF-16 code units |
| 32 | `u32` | text_length | |
| 36 | `u32` | reserved | |
| 40 | 32 bytes | content_hash | SHA-256 of the font program (the `FontFaceIdentity` content hash) |

`GLYPH_INFO` has one record per glyph, parallel to `GLYPHS` (the same index and the same order), stride 24:

| Offset | Type | Field | Meaning |
|---|---|---|---|
| 0 | `u32` | glyph_id | the glyph ID in the font file of the run's face |
| 4 | `f32` | advance | points; zero and negative allowed |
| 8 | `point` | offset | points |
| 16 | `u32` | cluster_start | UTF-16 index into the run's source text |
| 20 | `u32` | cluster_length | in UTF-16 code units |

`RUN_TEXT` is an array of `u16` (stride 2), the UTF-16 code units of the source texts of all runs, little endian, back to back, exactly as the .NET strings hold them (a lone surrogate included). The text ranges of the runs tile it.

A decoder gets the face of a run by handing the identity (family, weight, stretch, style, face index and content hash) to an `IFontFaceResolver`; one identity that several runs share is resolved once. It checks that the counts agree: `RUN_INFO` has as many records as `GLYPH_RUNS`, `GLYPH_INFO` as many as `GLYPHS`, and the glyph IDs are less than the glyph count of the resolved face. For every glyph, `cluster_start + cluster_length` does not exceed `text_length` of its run. The advances and offsets are finite. The matrices of `GLYPHS` and the information describe the same run; a decoder uses the matrices to draw and the information to rebuild, and does not recompute one from the other.

## 6. Commands

### 6.1 Opcodes and payloads

A command is the opcode byte, then the payload of the table. Payloads are packed: no padding, no alignment. The payload length of an opcode is fixed in major version 1, which is what lets a decoder find the next command without knowing the opcode's meaning; a newer minor version adds opcodes at the end of the numbering and never changes a payload. Indexes are checked against the table named in the last column; the stream decodes the commands of section 4.1 of spec 03.

| Opcode | Value | Payload | Bytes | Fields and checks |
|---|---|---|---|---|
| PushTransform | 1 | 6 x `f32` | 24 | the matrix that pre-multiplies the current transform; finite; a singular matrix is allowed |
| PopTransform | 2 | none | 0 | |
| PushClip | 3 | `u32`, `u8`, `u8` | 6 | path index into `PATHS`; fill rule (`FillRule`); antialias (`bool`) |
| PushClipGlyphs | 4 | `u32` | 4 | glyph-run index into `GLYPH_RUNS`: the clip is the run's outlines under `NonZero` |
| PopClip | 5 | none | 0 | |
| PushLayer | 6 | `u32` | 4 | index into `LAYERS` |
| PopLayer | 7 | none | 0 | |
| FillPath | 8 | `u32`, `u32`, `u8` | 9 | path index; paint index; fill rule |
| StrokePath | 9 | `u32`, `u32`, `u32` | 12 | path index; stroke index into `STROKES`; paint index |
| DrawImage | 10 | `u32`, 6 x `f32`, 4 x `f32`, `f32`, `u8` | 49 | image index into `IMAGES`; matrix (unit square to destination); source rect (finite, width and height at least 0, normalized, may extend beyond [0, 1]); opacity in [0, 1]; interpolation (`ImageInterpolation`) |
| DrawGlyphRun | 11 | 4 x `u32` | 16 | glyph-run index; fill paint index or NONE; stroke index or NONE; stroke paint index or NONE; the stroke and its paint are both NONE or both present |
| DrawList | 12 | `u32`, 6 x `f32` | 28 | sub-list index into `SUBLISTS`; matrix that pre-multiplies the current transform while the sub-list is drawn |
| BeginTag | 13 | `u32` | 4 | tag index into `TAGS` |
| EndTag | 14 | none | 0 | |
| BeginArtifact | 15 | `u8` | 1 | `ArtifactKind` |
| EndArtifact | 16 | none | 0 | |
| Link | 17 | `u32`, `u32` | 8 | region path index; link index into `LINKS` |
| BeginElement | 18 | `u32` | 4 | index into `ELEMENTS` |
| EndElement | 19 | none | 0 | |

Opcode 0 (`None`) never appears. Every opcode above 19 is unknown: a decoder rejects it as malformed when the file's minor version is not above the decoder's and as unsupported when it is (section 11). Bytes that remain of a stream after its last command are malformed, and so is a payload that runs past the end of its stream.

### 6.2 Scopes

`PushTransform` is closed by `PopTransform`; `PushClip` and `PushClipGlyphs` by `PopClip`; `PushLayer` by `PopLayer`; `BeginTag` by `EndTag`; `BeginArtifact` by `EndArtifact`; `BeginElement` by `EndElement`. Within one stream scopes nest properly: a closing command closes the innermost open scope and the kinds must match, and no scope is open at the end of the stream (FR-DLS-012). A decoder rejects a pop without a push, a pop of the wrong kind and a scope left open, naming the index of the command in its stream. The page stream and each sub-list stream are balanced on their own.

### 6.3 What the commands mean

Page space, coordinate conventions, fill rules, paints, layers and compositing are those of spec 03 sections 3, 4 and 6; this document only says where each value is stored. Two rules matter to a native decoder: a `PushClip` region and a `Link` region are paths in the user space at the command; and a `DrawGlyphRun` draws the run's glyphs with its fill and its stroke, the stroke being applied to the same combined path as the fill.

## 7. Resolving references

| Field | Table |
|---|---|
| `PAGE.label`, `language`, `source_element_ref`; `LINKS` a and b; `TAGS` strings; `ELEMENTS`; `ASSOCIATED_CONTENT` media type and name; `RUN_INFO` family and language | `STRING_INDEX` |
| a path index (`PushClip`, `FillPath`, `StrokePath`, `Link`, `LAYERS.clip_path`, shape-gradient `ref`) | `PATHS` |
| a paint index (`FillPath`, `StrokePath`, `DrawGlyphRun`, `FillOverlay`, `FillOverlayImage`) | `PAINTS` |
| a stroke index | `STROKES` |
| an image index (`DrawImage`, image paint, image pattern tile) | `IMAGES` |
| a glyph-run index | `GLYPH_RUNS` |
| a sub-list index (`DrawList`, pattern tile, vector image content, soft mask) | `SUBLISTS` |
| `GLYPHS.outline` | `GLYPH_OUTLINES` |
| `LAYERS.mask` | `MASKS` |
| `BeginTag` | `TAGS` |
| `Link` link index | `LINKS` |
| `BeginElement` | `ELEMENTS` |
| `PushLayer` | `LAYERS` |

An index that is NONE where the field does not allow it, or that is not less than the count of its table, is malformed. A resource that no command reaches is allowed (the text form does not write it; the binary form keeps it, because the encoder writes the tables of the list as they are).

## 8. Image handles and the callback table

The native side draws images and image paints through the managed side (FR-DLS-084, FR-NAT-027, FR-NAT-096). It does not decode image files and does not apply crops or effects.

* The `handle` of an image record is an opaque `u32` that the encoder chooses and that is unique within the file. The encoder gets it from its image handle table; a table that numbers images by their `ImageId` makes the bytes depend only on the list, and is what the golden files use.
* The managed side keeps the map from handle to the `ImageResource` of the list that it encoded. When the rasterizer needs the pixels of an image (a `DrawImage`, an image paint, a pattern whose tile is an image, a vector image drawn as pixels), it calls `get_image(user, handle, target_width, target_height, out)` of `PsCallbacks` (spec 26 section 3), which the managed side answers with `IImageMaterializer.Materialize(resource, targetPixelSize)`: decoded, cropped to `ImageResource.Crop`, effects applied, premultiplied RGBA8. `DrawImage.source_rect` is a rectangle of that cropped, processed image. A paint effect (`FillOverlayImage`) is part of the effect chain that the managed side applies.
* A vector image (`is_vector` 1) is drawn by the native side from its sub-list unless it has effects, using the matrix of `VectorImage.DestinationTransform(resource, drawMatrix, sourceRect)`; the record's crop, `vector_width` and `vector_height` are what that needs. When it has effects, or the rasterizer prefers pixels, the same `get_image` call applies.
* Every `get_image` is paired with a `release_image` (FR-NAT-027). The callbacks run on the thread of the render call.
* For an outline that is not embedded, `get_glyph_outline(user, outline_id, sink)` delivers the path of the outline in em units, +y up, with the synthetic bold width already applied, through the path sink functions. The outline ID is the record index in `GLYPH_OUTLINES`. The managed side knows which glyph that is because it built the table.

The file does not name the callback functions and does not depend on them: the callback table is a property of the render call, not of the bytes, so the same file renders from a cache or from another process as long as the handles resolve.

## 9. Validation

### 9.1 What a decoder checks

A decoder checks everything of sections 2 to 6 and, in this order of preference, reports the first violation it finds: the layout (section 2.3), then each section's array header and tiling (sections 2.4, 3.2 and 5), then every record, then the references between sections, then the command streams. Reading must not depend on a check that has not run: in particular no offset, length, count or index is used before its check, every product `count * stride` and every sum `first + count` is computed in 64 bits and an overflow is a limit error, and nothing is allocated whose size is not bounded by the length of the input or by the limits of section 9.4.

### 9.2 Error classes

| Class | When |
|---|---|
| Malformed | The bytes violate this document: bad magic, bad layout, a count, offset, length, index or range that does not fit, a non-zero reserved or unused field, a value outside its range, a non-finite number, invalid UTF-8, unbalanced scopes, an enumeration value or opcode that does not exist in the file's minor version |
| UnsupportedVersion | The major version is not 1 |
| Unsupported | The file is valid for its minor version but uses something this decoder does not know: an unknown required section, a non-zero field beyond the known part of a record, an enumeration value or opcode that a newer minor version defines |
| Limit | A size computation overflows, or a count exceeds a limit of section 9.4 |
| OutOfMemory | An allocation fails (native decoders allocate fallibly) |

The managed decoder throws `InvalidDataException` for every class and puts the byte offset of the violating field (an absolute offset in the file) and the class in the message. The native decoder maps the classes to `PS_ERR_DECODE`, `PS_ERR_UNSUPPORTED_VERSION`, `PS_ERR_UNSUPPORTED`, `PS_ERR_LIMIT` and `PS_ERR_OUT_OF_MEMORY` and reports the section, the command index and the byte offset in `last_error`.

### 9.3 Sub-list references

The references to sub-lists must form an acyclic graph that is at most `MaxSubListDepth` (32) levels deep. For a command stream S (the page, or a sub-list), the sub-lists that S refers to are: the targets of its `DrawList` commands; the tile sub-list of every pattern paint, and the vector content of every image, that a command of S reaches through a paint, an image or a layer effect, transitively; and the sub-list of every soft mask of a layer that S pushes. The depth of a sub-list is 1 plus the largest depth of the sub-lists it refers to (1 when it refers to none). A decoder computes the depths with a traversal that detects a cycle (a sub-list that is reached again while it is being visited) and rejects a cycle or a depth above the limit as malformed or as a limit error respectively. The encoder numbers sub-lists in the order the builder finishes them, so every sub-list refers only to lower IDs; a decoder does not require that.

### 9.4 Limits

A decoder rejects a count above a limit as a limit error before it allocates for it. The limits are those of the display-list builder (spec 03 section 10.1, `docs/reference/limits.md`) and are passed to the decoder with its options:

| Limit | Applies to |
|---|---|
| `MaxDisplayListCommands` | `command_count` of the page and of each sub-list |
| `MaxDisplayListPathPoints` | the count of `PATH_POINTS`, glyph outlines included |
| `MaxDisplayListResourcesPerKind` | the counts of `PATHS`, `PAINTS`, `STROKES`, `IMAGES`, `GLYPH_RUNS`, `SUBLISTS`, `LINKS` and `TAGS` |
| `MaxSubListDepth` | section 9.3 |
| `MaxInputBytes` | the length of the buffer, checked by whoever supplies it |

The other arrays (dashes, stops, glyphs, effects, strings, bytes) have no limit of their own: each is bounded by the length of the input, and no decoder object count may exceed what the sections' lengths imply (the tiling rules of section 3.2 guarantee that).

## 10. Canonical encoding

These rules turn a display list into its one byte sequence (FR-DLS-083, T03.10.02, T03.10.03).

1. The header is `PSDL`, 1, the minor version, flags 0 and the number of sections written. The minor version is the lowest that holds the list: 2 when a link target has a screen tip or a structure tag has a header scope, a span or a list numbering, else 1 when a paint is a sweep gradient or a layer has a composite operator other than SourceOver, 0 otherwise (section 11).
2. The sections are written in ascending kind order, each at the next multiple of 8 after the previous one, with zero padding, and the file is padded to a multiple of 8. A section with no records is not written; `PAGE` is always written. The required bit is set for kinds 1 to 23 and clear for kinds 24 to 29.
3. Every array has its exact stride from section 4 for the file's minor version (`LAYERS`: 40 in minor version 0, 44 from minor version 1 on, with `composite` 0 for a SourceOver layer; `LINKS`: 16, and 20 from minor version 2 on; `TAGS`: 48, and 60 from minor version 2 on).
4. Resource tables are written in resource-ID order, so a list is encoded as it is numbered. Slices of other arrays are written in the order of their owners (section 3.2): dashes by stroke, stops by paint, glyphs by run, layer effects by layer, associated content by tag. Path verbs and points are written for the paths first and then for the embedded outlines, in outline order. Image effects are laid out depth first (section 5.7).
5. `LAYERS` and `ELEMENTS` have one record per `PushLayer` and `BeginElement` command, in stream order (the page stream first, then the sub-list streams in `SubListId` order). `MASKS` has one record per layer that has a mask, in layer order.
6. The strings are the distinct strings (compared by their UTF-8 bytes) that the other sections refer to, sorted by their UTF-8 bytes in ascending unsigned byte order (lexicographically: the first differing byte decides, and a string that is a prefix of another sorts before it), so the table does not depend on the order of the walk. The strings are stored back to back in that order, so each offset is the sum of the lengths before it. The empty string, when used, sorts first and has offset 0.
7. Numbers are written as their bit patterns. A `-0` stays `-0`. A value that the model stores as a `bool` is 0 or 1. Fields that a record does not use, and padding, are 0.
8. The glyph outlines are numbered in order of first use (section 5.8); their paths follow the page's paths. The image handle of each image is that of the handle table (section 8).
9. The command payloads are written exactly as section 6 gives them; a command that names no resource has no payload bytes. `DrawGlyphRun` writes NONE for an absent fill, stroke or stroke paint.
10. `BOUNDS` is written when the list has command bounds. The glyph-run information is written when the list has glyph runs and the caller does not turn it off.

Two lists that are equal (same commands, same tables in the same order, same image handle table) have the same bytes; the converse holds for the parts of a list that the format stores.

## 11. Versioning

This document describes major version 1, minor version 2. The decoder of this document knows minors 0 to 2 (`KNOWN_MINOR` = 2). Besides the rules below, a value that a minor version later than the file's defines (paint kind 7, or a `composite` other than SourceOver, in a file of minor version 0, or a screen tip in one of minor version 1) is malformed, because it does not exist in the file's version (section 9.2).

* **Major version.** It changes when a layout changes incompatibly: the header, the section table, the array header, the meaning or size of an existing field or opcode payload, the tiling rules. A decoder rejects any other major version as an unsupported version.
* **Minor version.** It increases for additions that an older decoder can recognize: fields appended to a record (the stride grows and the new bytes are at the end), new optional sections, new required sections, new enumeration members and new opcodes. Defaults are 0, so an encoder that has nothing to say in a new field writes 0 and an older file means the same as a newer file with zeros. The encoder writes the lowest minor version that holds what it writes, so a list that uses nothing new stays readable by older decoders.
* **A decoder of the same major version reads every minor version** (FR-DLS-086): it skips an unknown optional section, rejects an unknown required one as unsupported, reads a record that is longer than it knows up to the fields it knows and requires the remaining bytes of the record to be 0 (a non-zero byte there is unsupported, since a newer encoder put something there that this decoder would otherwise ignore silently, FR-NAT-075), treats header flags and section flags that it does not know the same way (non-zero is unsupported when the file's minor version is above the decoder's, malformed otherwise), and rejects an unknown enumeration value or opcode as malformed when the file's minor version is not above its own and as unsupported when it is. A decoder that meets an unsupported file lets the binding render that page with the managed backend (FR-NAT-094) instead of dropping the new feature.
* **The native binding** uses the managed backend for a list whose minor version is above `display_list_max_minor` of the library (FR-NAT-075), without calling the decoder's unsupported path.
* **A new minor version** edits this document: it states the minor version it introduces, lists each addition with its byte layout, and adds a golden file (TR-DLS-006). Nothing is removed within a major version.

Minor version 1 (task T03.14.05, FR-DLS-087) adds, without a layout change:

* `PAINTS` gains the kind SweepGradient (7), which uses `ref` 0, g0 and g1 for the center, g2 for the start angle and g3 for the end angle, and the stops, extend, space, alpha and transform fields of a gradient (section 5.6). Version 1.0 files do not contain kind 7; a version 1.0 decoder rejects kind 7 as malformed (file minor 0) or unsupported (file minor 1 or more).
* `LAYERS` gains `composite` (`CompositeOperator`, values SourceOver 0 to PlusLighter 12, section 3.3) as a byte at record offset 40, followed by three reserved bytes, and the stride becomes 44 (section 5.9); a layer record of stride 40 means SourceOver.
* The golden files of the conformance scenes with a sweep gradient or a composite operator (`tests/fixtures/psdl/paint-sweep-*.psdl`, `composite-operator-*.psdl` except `composite-operator-source-over.psdl`, `composite-clip-glyphs-gradient.psdl` and `glyph-gradient-fill.psdl`) are files of minor version 1; every other golden file is unchanged and of minor version 0.
* Associated content of structure tags (`ASSOCIATED_CONTENT`, `CONTENT_BYTES`) and the reading-order index and roles `Link` and `Annot` of tags are part of version 1.0 (kinds 22, 28 and 29); the encoder writes them and the managed decoder reads them back (T03.15.02, FR-DLS-101, FR-DLS-104), and the debug text lists each item by media type, length and SHA-256 (`psdl-text.md` section 5.7). The sections are optional and only written when a tag has an item (`CONTENT_BYTES` only when an item has bytes).

Minor version 2 (task T24.15.02, for FR-PDF-237, FR-PDF-337 and FR-PDF-338) adds, without a layout change:

* `LINKS` gains `screen_tip` as a `u32` at record offset 16, and the stride becomes 20 (section 5.10).
* `TAGS` gains `header_scope`, `list_numbering`, `row_span` and `column_span` at record offsets 48 to 59, and the stride becomes 60 (section 5.10).
* The golden file of the conformance scene `structure-links-and-attributes` is a file of minor version 2; every other golden file is unchanged. Link targets without a screen tip need no new minor version: their record was part of version 1.0 and is written there.

## 12. Example

The smallest useful page, in the text form of [psdl-text.md](psdl-text.md):

```
psdl-text 1
page Slide 0 ""
size 100 50
background none
path1 = M 0 0 L 100 0 L 100 50 Z
paint1 = Solid rgba(1 0 0 1)
FillPath path1 paint1 NonZero
```

It has one path (4 verbs, 3 points), one solid paint, one command, no sub-lists and one string (the empty label). Its file has 7 sections and is 448 bytes. Every offset follows from the lengths by rule 6 of section 2.3.

| Section | Kind | Offset | Length | Content |
|---|---|---|---|---|
| header and table | | 0 | 184 | 16 header bytes and 7 entries of 24 bytes |
| `PAGE` | 1 | 184 | 64 | count 1, stride 56; size 100 x 50; no background; Slide, index 0; label string 0; no language, no source ref; 1 command of 10 bytes |
| `COMMANDS` | 2 | 248 | 18 | count 10, stride 1; FillPath (opcode 8), path 0, paint 0, rule 0 |
| `STRING_INDEX` | 4 | 272 | 16 | count 1, stride 8; string 0 has offset 0 and length 0 |
| `PATHS` | 6 | 288 | 24 | count 1, stride 16; verbs 0 to 4, points 0 to 3 |
| `PATH_VERBS` | 7 | 312 | 12 | count 4, stride 1; MoveTo, LineTo, LineTo, Close |
| `PATH_POINTS` | 8 | 328 | 32 | count 3, stride 8; (0, 0), (100, 0), (100, 50) |
| `PAINTS` | 11 | 360 | 88 | count 1, stride 80; Solid; g0 to g3 = 1 0 0 1 |

The bytes, 16 per line (the offset is in hexadecimal):

```
0000  50 53 44 4c 01 00 00 00 00 00 00 00 07 00 00 00
0010  01 00 00 00 01 00 00 00 b8 00 00 00 00 00 00 00
0020  40 00 00 00 00 00 00 00 02 00 00 00 01 00 00 00
0030  f8 00 00 00 00 00 00 00 12 00 00 00 00 00 00 00
0040  04 00 00 00 01 00 00 00 10 01 00 00 00 00 00 00
0050  10 00 00 00 00 00 00 00 06 00 00 00 01 00 00 00
0060  20 01 00 00 00 00 00 00 18 00 00 00 00 00 00 00
0070  07 00 00 00 01 00 00 00 38 01 00 00 00 00 00 00
0080  0c 00 00 00 00 00 00 00 08 00 00 00 01 00 00 00
0090  48 01 00 00 00 00 00 00 20 00 00 00 00 00 00 00
00a0  0b 00 00 00 01 00 00 00 68 01 00 00 00 00 00 00
00b0  58 00 00 00 00 00 00 00 01 00 00 00 38 00 00 00
00c0  00 00 c8 42 00 00 48 42 00 00 00 00 00 00 00 00
00d0  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
00e0  00 00 00 00 ff ff ff ff ff ff ff ff 01 00 00 00
00f0  0a 00 00 00 00 00 00 00 0a 00 00 00 01 00 00 00
0100  08 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
0110  01 00 00 00 08 00 00 00 00 00 00 00 00 00 00 00
0120  01 00 00 00 10 00 00 00 00 00 00 00 04 00 00 00
0130  00 00 00 00 03 00 00 00 04 00 00 00 01 00 00 00
0140  00 01 01 04 00 00 00 00 03 00 00 00 08 00 00 00
0150  00 00 00 00 00 00 00 00 00 00 c8 42 00 00 00 00
0160  00 00 c8 42 00 00 48 42 01 00 00 00 50 00 00 00
0170  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
0180  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
0190  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
01a0  00 00 80 3f 00 00 00 00 00 00 00 00 00 00 80 3f
01b0  00 00 00 00 00 00 00 00 00 00 00 00 00 00 00 00
```

How to read it:

* `0000` to `000f` is the header: `PSDL`, major 1, minor 0, flags 0, 7 sections.
* `0010` to `00b7` is the section table, 7 entries of kind, flags (1 = required), offset and length. The first entry is kind 1, offset `b8` (184), length `40` (64).
* `00b8` is `PAGE`: count 1, stride `38` (56), then width `42c80000` (100.0), height `42480000` (50.0), the background (all 0), the flags bytes, page index 0, label string 0, language and source element ref `ffffffff` (NONE), command count 1, command bytes `0a` (10) and a reserved word.
* `00f8` is `COMMANDS`: count `0a`, stride 1, then `08` (FillPath), path 0, paint 0, rule 0, and 6 padding bytes up to `0110`.
* `0110` is `STRING_INDEX`, `0120` is `PATHS`, `0138` is `PATH_VERBS` (`00 01 01 04`, 4 padding bytes), `0148` is `PATH_POINTS` and `0168` is `PAINTS`, whose last 32 bytes are g0 to g7, `0000803f 00000000 00000000 0000803f` and four zero words: the color 1 0 0 1.

## 13. Mapping

| Binary | Type |
|---|---|
| `PAGE` | `DisplayList.PageSize`, `Background`, `Info` (`PageInfo`) |
| `COMMANDS`, `SUBLISTS` | `DisplayList.Commands` and `Payloads`, `SubList` |
| `STRING_INDEX`, `STRING_BYTES` | the strings of labels, language tags, element refs, links, tags and font families |
| `PATHS`, `PATH_VERBS`, `PATH_POINTS` | `Path` (verbs and points) |
| `STROKES`, `DASHES` | `StrokeStyle` |
| `PAINTS`, `GRADIENT_STOPS` | `SolidPaint`, `LinearGradientPaint`, `RadialGradientPaint`, `RectGradientPaint`, `ShapeGradientPaint`, `PatternPaint`, `ImagePaint`; `GradientStops` |
| `IMAGES`, `IMAGE_EFFECTS` | `ImageResource`, `ImageEffectChain` and the `ImageEffect` records |
| `GLYPH_OUTLINES`, `GLYPH_RUNS`, `GLYPHS` | `IFontFaceRef.GetOutline` results, and `GlyphRun` through `GlyphRunGeometry` |
| `RUN_INFO`, `GLYPH_INFO`, `RUN_TEXT` | `GlyphRun`, `FontFaceIdentity`, `GlyphPositions`, `GlyphCluster`, `VerticalGlyphForm` |
| `LAYERS`, `EFFECTS`, `MASKS` | `LayerParams`, the effects of `EffectStack`, `SoftMask` |
| `LINKS`, `TAGS`, `ASSOCIATED_CONTENT`, `CONTENT_BYTES` | `LinkTarget`, `StructureTag`, `AssociatedContent` |
| `ELEMENTS` | the element refs of `CommandPayloads` |
| `BOUNDS` | `DisplayList.CommandBounds` |

## 14. Traceability

| Requirement | Where |
|---|---|
| FR-DLS-080 the binary encoding follows spec 03 section 8 and is versioned | sections 1, 2 and 11 |
| FR-DLS-081 documented byte by byte: header, section table, every section layout and every opcode payload | sections 2, 5 and 6; the example of section 12 |
| FR-DLS-082 header magic `PSDL`, major, minor, flags, section count; section table of (kind, flags, offset, length) with 8-byte-aligned offsets | sections 2.1 to 2.3 |
| FR-DLS-083 deterministic encoding; decoders validate every offset, length, count and index | sections 1, 9 and 10 |
| FR-DLS-084 glyph runs as outline references plus per-glyph matrices; images as handles through a callback table | sections 5.7, 5.8 and 8 |
| FR-DLS-085 the managed decoder round-trips to identical debug text | sections 1 (principle 4), 5.12 and 13: every field of the text form is stored |
| FR-DLS-086 required and optional section flag; skip unknown optional, reject unknown required | sections 2.2, 2.3 and 11 |
| FR-DLS-087 sweep gradients and composite operators | sections 3.3, 5.6, 5.9 and 11: minor version 1 |
| TR-DLS-001, TR-DLS-006 golden files shared with the native decoder, regenerated only by the tool | sections 10 and 12; `tests/fixtures/psdl/` (T03.10.05) |
| TR-DLS-004 decoder fuzzed | section 9: every rejection is a defined class |
| NFR-DLS-002 encode and decode under 0.5 ms | flat arrays, fixed strides and tiling rules: encode and decode are single passes with no hashing |
| SR-NAT-001 to SR-NAT-005, FR-NAT-060, FR-NAT-075, FR-NAT-240, FR-NAT-241 | sections 2.3, 9 and 11 |
