# PSDL text format

The debug and golden text form of a display list, version 1. It is what `DisplayListTextWriter` writes, what `DisplayListTextReader` reads, what snapshot files (`.dl.txt`) contain and what the structural comparer and the content hash walk
([spec 03](../spec/03-display-list.md) section 9; FR-DLS-090 to FR-DLS-095, NFR-DLS-004; tasks T03.09.01 to T03.09.06). The binary form of the same lists is `docs/formats/psdl.md`.

The words MUST, SHOULD and MAY are used as in RFC 2119. "Writer" means the canonical form: the one and only text that a display list has. "Reader" means what the parser accepts, which is more than the writer produces so that scenes can be written by hand (FR-DLS-092).

Status of the types the format names: every construct below exists in `PowerSharp.Graphics`. `StructureTag` with its associated content, its reading-order index and the roles `Link` and `Annot` is implemented (stories S03.15), and so are the `bold` and `oblique` clauses of a glyph run, which carry `GlyphRun.SyntheticStyle` (FR-DLS-063, T03.07.07).

## 1. Principles

1. **One text per structure.** Two display lists are structurally equal exactly when their canonical texts are identical. Equality is therefore defined at the resolution of the text: every `float` is rounded to 1/4096 (section 3), `-0` and `0` are one value, and resources are told apart by first use (section 6), not by their numeric IDs. Information that is derived or is only about how the list was produced is not written: command bounds, element bounds (`ElementIndex`), `DroppedCommandCount`, resource IDs, and resources that no command reaches.
2. **Deterministic.** The text does not depend on the culture, the platform, the runtime version, the process or the order in which a builder was called. It never contains a hash code, an address, a file path or a timestamp. Lines end with `\n`, the file is UTF-8 without a byte order mark, and it ends with a line break.
3. **Line oriented and readable in a diff.** One command per line, two spaces of indentation per open scope, resources defined on the line before their first use. Anything that can repeat in large numbers (path segments, gradient stops, effects) stays on its line; glyphs get a line each.
4. **Round trip.** `write(read(text))` equals `text` for every text that the writer produced, and `read(write(list))` is structurally equal to `list`.
5. **Enumerations by name.** Every enumeration value is written with its C# member name (`NonZero`, `Multiply`, `HighQuality`), never with a number, and the reader compares names ordinally and case sensitively.

## 2. Lexical structure

The reader works on a sequence of lines. Within a line it reads tokens.

- **Whitespace** separates tokens: spaces, and tabs in the reader. Leading whitespace has no meaning; the indentation of section 6 is only for people. The writer puts one space between tokens, except that it writes none after `(` or `[`, none before `)` or `]` and none between `rgba` and its `(`, and it writes none before a line break.
- **Comments** start with `//` at a token boundary outside a string and run to the end of the line. Blank lines and comment-only lines are ignored. The writer never writes either.
- **Punctuation tokens** are `(` `)` `[` `]` `{` `}` and `=`. They end the word before them and may touch the word after them: `rgba(0 0 0 1)` is the five tokens `rgba`, `(`, `0`, `0`, `0`, `1` and `)` (the writer writes it that way).
- **Words** are runs of the characters `A-Z a-z 0-9 _ . + - : @ #`. A word is read as one of the following, by its first characters and the position it is in:
  - a **keyword**: a letter followed by letters and digits (`FillPath`, `stop`, `NonZero`, `true`), and the one keyword `psdl-text`; keywords are case sensitive;
  - a **name** of a resource (section 5.1);
  - a **number** (section 3), an **integer** (`-`, then digits; no sign other than `-`, no fraction);
  - a **digest** (`sha256:` and 64 hexadecimal digits), a **byte string** (`hex:` and an even number of hexadecimal digits, lowercase from the writer, either case from the reader) or a **symbolic blob name** (`@` and name characters, reader only; section 7);
  - a **hex color** (`#` and 6 or 8 hexadecimal digits, reader only; section 5.2).
- **Strings** are written in double quotes (section 4).

## 3. Numbers

Every `float` in a display list is written as a rounded decimal, so the text does not depend on the last bits of a computation (FR-DLS-091).

**Rounding.** For a finite float x with |x| < 2^31 let `n = RoundHalfEven(double(x) * 4096)`; the value the text stands for is `n / 4096`. (Multiplying a double by 4096 is exact, and the rounding is the IEEE round to nearest, ties to even.) Because n is an integer, `-0` and every value that rounds to zero are the number 0, and the text never contains `-0`. A float of 2^31 or more is not rounded; it has no fractional part.

**Writing.** The writer writes the shortest decimal that reads back as the same n:

1. If |x| is 2^31 or more, write `x.ToString("R", CultureInfo.InvariantCulture)` (the shortest string that round-trips a float; it may use an exponent, for example `3.4028235E+38`). This case does not occur on any page; it only keeps the writer total.
2. If n = 0 write `0`.
3. Otherwise let m = |n|. For k = 0, 1, 2, ... 12 let `P = floor((2 * m * 10^k + 4096) / 8192)` (the integer nearest to `m * 10^k / 4096`), and stop at the first k for which `2 * |P * 4096 - m * 10^k| < 10^k` (P read back with k decimals rounds to m, strictly, so no tie can occur). k = 12 always stops, because `m * 10^12 / 4096` is an integer. Write a minus sign when n is negative, then P with a decimal point k digits from the right (padded on the left with zeros so that at least one digit precedes the point), without trailing zeros. All of it is integer arithmetic (`UInt128` is enough); no floating-point formatting is involved.

The result is never in exponent form and never has a trailing `.`, a trailing zero or a leading `+`.

| Float | Text | Why |
|---|---|---|
| `0`, `-0f`, `0.00001f` | `0` | n = 0 |
| `1`, `-12`, `960` | `1`, `-12`, `960` | integers have k = 0 |
| `0.5`, `10.25` | `0.5`, `10.25` | exact in binary |
| `0.1f` | `0.1` | 0.1 is within half of 1/4096 of n = 410 |
| `1f / 3f` | `0.3333` | n = 1365; `0.333` is 1.03 steps away, `0.3333` is 0.2 steps away |
| `1f / 4096f` | `0.0002` | n = 1; `0.0002` is 0.82 of a step, which reads back as 1 |
| `0.7853982f` (45 degrees) | `0.7854` | n = 3217 |
| `-0.00005f` | `0` | rounds to n = 0 |
| `3000.123f` | `3000.123` | n = 12288504 (the float is 3000.123046875; `3000.123` reads back as the same n) |

**Reading.** A number token is `[-] digits [. digits] [(e|E) [+|-] digits]`. The reader converts it to the nearest double (as `double.Parse` does with the invariant culture), then to a float as follows: if |d| < 2^31 let `n = RoundHalfEven(d * 4096)` and the float is `(float)(n / 4096.0)`; otherwise it is `(float)d`. A number that is not finite as a float is an error. The reader therefore accepts more digits, a leading zero (`007`) and exponents, and quantizes what it reads: `0.1` and `0.10009765625` are the same number. A value that becomes invalid after rounding (for example a tile width of 0.0001, which rounds to 0) is reported as the builder reports it, at the position of the number.

Writer text reads back to the same floats: for |x| < 4096 the value `n / 4096` is exactly a float, and above that a float is already a multiple of 1/2048, so n is even and `n / 4096` is exactly that float.

**Integers** (indexes, sizes in pixels, glyph IDs, cluster ranges, bidi levels, `Angle` units) are written in plain decimal and read as `int` or `uint`; an out-of-range integer is an error.

**Angles** that are `float` radians (gradient angles, effect directions) are numbers like any other. Angles of the image effects `Hsl` and `Tint` are `Angle` values and are written as the integer count of 1/60000 degree (`hue 5400000` is 90 degrees).

## 4. Strings and escaping

A string is `"`, characters, `"`. Every Unicode scalar value is written as itself (UTF-8 in the file) except the following, which the writer MUST escape and the reader accepts in any string:

| Character | Escape |
|---|---|
| `"` | `\"` |
| `\` | `\\` |
| U+000A, U+000D, U+0009 | `\n`, `\r`, `\t` |
| other U+0000 to U+001F, U+007F to U+009F, U+00AD, U+061C, U+180E, U+200B to U+200F, U+2028 to U+202E, U+2060 to U+206F, U+FEFF, U+FFF9 to U+FFFB | `\u{XXXX}`: uppercase hexadecimal, at least four digits |
| a UTF-16 surrogate that is not part of a valid pair (the text of a glyph run is a .NET string and may hold one) | `\u{D800}` to `\u{DFFF}` |

The list of escaped characters is fixed by this table, not by a Unicode property, so it does not change with the runtime's Unicode version. The reader also accepts `\u{X}` with one to six hexadecimal digits for any scalar value up to U+10FFFF (a value above U+FFFF becomes a surrogate pair) and for a lone surrogate. Any other backslash sequence, a raw line break inside a string and an unterminated string are errors.

Strings hold names, labels, language tags, element refs, URIs, alternate text, media types and source text. They are compared and kept exactly (ordinal); the reader does not normalize them.

## 5. Grammar

The grammar uses ISO 14977 style EBNF: `=` defines, `,` concatenates, `|` chooses, `[ ]` is optional, `{ }` repeats zero or more times, `( )` groups, `"..."` is a terminal, `..` is a character range, `(* *)` is a comment. `NL` is the line break (`\n` from the writer, `\n` or `\r\n` from the reader). A production written over several lines is on one text line unless it contains `NL`. "Clauses" are keyword groups that the writer emits in the order listed and that the reader accepts in any order, each at most once, unless the production says `{ }` (repeatable, order kept).

### 5.1 Document, header and names

```ebnf
document        = version , page-line , size-line , background-line , { statement } ;

version         = "psdl-text" , integer , NL ;                       (* 1 *)
page-line       = "page" , page-kind , integer , string ,            (* kind, index, label *)
                  { "lang" , string | "ref" , string } , NL ;        (* language tag, source element ref *)
size-line       = "size" , number , number , NL ;                    (* page size in points *)
background-line = "background" , ( "none" | color ) , NL ;           (* none: transparent *)

page-kind       = "Slide" | "NotesPage" | "HandoutPage" | "ShapeThumbnail" | "Other" ;

statement       = definition | command ;
definition      = path-def | paint-def | stroke-def | image-def | face-def | run-def | sub-def
                | link-def | tag-def ;                               (* each ends its line(s) with NL *)

path-name       = "path"   , suffix ;      paint-name = "paint" , suffix ;
stroke-name     = "stroke" , suffix ;      img-name   = "img"   , suffix ;
face-name       = "face"   , suffix ;      run-name   = "run"   , suffix ;
sub-name        = "sub"    , suffix ;      link-name  = "link"  , suffix ;
tag-name        = "tag"    , suffix ;
suffix          = name-char , { name-char } ;                        (* "1", "2", ... from the writer *)
name-char       = "A" .. "Z" | "a" .. "z" | "0" .. "9" | "_" ;
```

The header is the first four lines, in this order. Its `lang` and `ref` clauses are the language and source element ref of `PageInfo` and are omitted when null; the label is always written (`""` when empty). The version line is `psdl-text 1`; the reader rejects any other version.

**Names.** A resource is named by its kind prefix and a suffix. The writer numbers each kind from 1 in order of first use (section 6): `path1`, `path2`, `paint1`, `stroke1`, `img1`, `face1`, `run1`, `sub1`, `link1`, `tag1`. The reader accepts any suffix of letters, digits and underscores (`pathFrame`, `paint_red`), which the next write renumbers. A name is defined once and only before it is used; the prefix must match the kind of the definition and of the place where the name is used. Names exist only in the text; they are not stored in the list.

### 5.2 Values

```ebnf
point    = "(" , number , number , ")" ;
rect     = "(" , number , number , number , number , ")" ;          (* x, y, width, height *)
matrix   = "[" , number , number , number , number , number , number , "]" ;
                                                                   (* M11 M12 M21 M22 M31 M32, row vectors *)
color    = "rgba" , "(" , number , number , number , number , ")"   (* r g b a: non-linear sRGB, a straight *)
         | hex-color ;                                              (* reader only: #rrggbb or #rrggbbaa *)
blob-ref = digest | "@" , name-char , { name-char } ;                (* "@" form: reader only *)
digest   = "sha256:" , 64 * hex ;
bytes    = "hex:" , { hex , hex } ;
bool     = "true" | "false" ;
integer  = [ "-" ] , digit , { digit } ;
number   = [ "-" ] , digit , { digit } , [ "." , digit , { digit } ] , [ ( "e" | "E" ) , [ "+" | "-" ] , digit , { digit } ] ;
hex      = digit | "a" .. "f" | "A" .. "F" ;  (* the writer writes lowercase *)
```

A color is four numbers in [0, 1]; `ColorF` rejects the others. A hex color is read as `byte / 255` per component (`#ff8000` is `1 0.502 0 1`, rounded as every number is) and is never written. A point or rectangle in a paint is in the paint's space, in a command in the current user space, exactly as the display-list types define them.

### 5.3 Paths

```ebnf
path-def  = path-name , "=" , path-data , NL ;
path-data = "empty" | subpath , { subpath } ;
subpath   = "M" , number , number ,
            ( segment , { segment } , [ "Z" ] | "Z" ) ;
segment   = "L" , number , number
          | "Q" , number , number , number , number
          | "C" , number , number , number , number , number , number ;
```

Absolute coordinates only; every verb letter is repeated for every segment (no implicit repetition). `M` is `MoveTo`, `L` `LineTo`, `Q` `QuadTo` (control point, end point), `C` `CubicTo` (two control points, end point) and `Z` `Close`. A subpath starts with exactly one `M`, the next subpath follows `Z` or the last segment, and zero-length subpaths are kept (`M 5 5 Z`). `empty` is the path without verbs (a clip that removes everything). This is the canonical form of `Path` (FR-DLS-022), so a path that does not satisfy it is an error. Coordinates are in the space of the command that uses the path.

### 5.4 Paints

```ebnf
paint-def = paint-name , "=" , paint-body , NL ;
paint-body =
    "Solid" , color
  | "LinearGradient"  , { "start" , point | "end" , point | gradient-clause }
  | "RadialGradient"  , { "focal" , point | "focalRadius" , number | "center" , point | "radius" , number
                        | gradient-clause }
  | "SweepGradient"   , { "center" , point | "startAngle" , number | "endAngle" , number | gradient-clause }
  | "RectGradient"    , { "focus" , rect | "bounds" , rect | stops-clause | space-clause | alpha-clause | transform-clause }
  | "ShapeGradient"   , path-name , { "focus" , rect | stops-clause | space-clause | alpha-clause | transform-clause }
  | "Pattern"         , ( sub-name | img-name ) , { "tile" , rect | transform-clause }
  | "Image"           , img-name , { "mode" , image-tile-mode | "align" , alignment | "scale" , number , number
                        | transform-clause } ;
gradient-clause = stops-clause | "extend" , extend-mode | space-clause | alpha-clause | transform-clause ;
stops-clause    = "stop" , number , color ;                       (* repeatable, order kept *)
space-clause    = "space" , gradient-space ;
alpha-clause    = "alpha" , alpha-interpolation ;
transform-clause = "transform" , matrix ;

extend-mode         = "Pad" | "Repeat" | "Reflect" ;
gradient-space      = "Srgb" | "LinearSrgb" ;
alpha-interpolation = "Premultiplied" | "Straight" ;
image-tile-mode     = "None" | "Tile" | "FlipX" | "FlipY" | "FlipXY" ;
alignment           = "TopLeft" | "Top" | "TopRight" | "Left" | "Center" | "Right"
                    | "BottomLeft" | "Bottom" | "BottomRight" ;
```

The keyword after `=` is the `PaintKind` name (`Image` is the image paint; `img1` is the name of an image resource). Required: `Solid` its color; the linear gradient `start`, `end` and at least one `stop`; the radial `focal`, `focalRadius`, `center`, `radius` and one `stop`; the sweep `center`, `startAngle`, `endAngle` and one `stop`; the rectangle gradient `focus`, `bounds` and one `stop`; the shape gradient one `stop` and `focus`; the pattern `tile`. Stops are written after build-time normalization (offsets clamped, stable sorted, hard stops in input order, FR-DLS-031), so the text shows what the evaluators see, and a single stop is a gradient with one stop, not a `Solid`. The writer omits a clause whose value is the default: `extend Pad`, `space Srgb`, `alpha Premultiplied`, an identity `transform`, `mode None`, `align TopLeft`, `scale 1 1`. A tile that is a sub-list (`sub1`) or an image (`img1`) is defined before the paint (section 6). `SweepGradient` angles are radians from the positive x axis toward the positive y axis of the paint space (FR-DLS-038). The color line starts at `startAngle` (offset 0) and ends at `endAngle` (offset 1); the angles are written as given (they may lie outside [0, 2π), and the start may be larger than the end) and are numbers of section 3 like every other float. A paint of this kind is written only for a list that uses it, so the text of a list without sweep gradients is the text it had before the kind existed.

### 5.5 Strokes

```ebnf
stroke-def = stroke-name , "=" , "width" , number ,
             { "cap" , stroke-cap | "join" , stroke-join | "miterLimit" , number
             | "dash" , number , number , { number , number }       (* an even number of entries *)
             | "dashOffset" , number | "capsOnDashes" , bool } , NL ;
stroke-cap  = "Flat" | "Square" | "Round" ;
stroke-join = "Miter" | "Round" | "Bevel" ;
```

`width` comes first and is always written (0 is a hairline). Defaults, which the writer omits: `cap Flat`, `join Miter`, `miterLimit 10`, no `dash`, `dashOffset 0`, `capsOnDashes true`; `capsOnDashes false` is written even without a dash array because it is part of the stroke's identity.

### 5.6 Images

```ebnf
image-def = img-name , "=" , ( raster | vector ) , NL ;
raster    = "Raster" , "blob" , blob-ref , "format" , image-format , "size" , integer , integer ,
            { image-clause } ;
vector    = "Vector" , "blob" , blob-ref , "format" , image-format , "content" , sub-name ,
            "intrinsic" , number , number , { image-clause | "size" , integer , integer } ;
image-clause = "dpi" , number , number | "colorSpace" , image-color-space | "icc" , blob-ref
             | "crop" , rect | "effect" , image-effect ;          (* effect: repeatable, order kept *)
image-format      = "Png" | "Jpeg" | "Gif" | "Bmp" | "Tiff" | "WebP" | "Emf" | "Wmf" | "Svg" | "Other" ;
image-color-space = "Srgb" | "Gray" | "Cmyk" | "Lab" | "ProfiledRgb" ;
```

`blob` is the content digest of the image bytes (`ImageResource.Source`), `icc` that of the ICC profile. The text carries no pixels and no file name. Defaults, which the writer omits: `dpi 0 0`, `colorSpace Srgb`, `crop (0 0 1 1)`, no `effect`, and for a vector image `size 0 0` (its raster fallback size). A raster image needs `size`; a vector image needs `content` (the sub-list that draws it, defined before the image) and `intrinsic` (its size in points); `Emf`, `Wmf` and `Svg` are the vector formats.

Image effects are the `ImageEffect` records (FR-DLS-052). Every parameter is written, in this order, even when it has a default:

```ebnf
image-effect =
    "AlphaBiLevel" , "threshold" , number
  | "AlphaCeiling" | "AlphaFloor"
  | "AlphaInverse" , [ "color" , color ]
  | "AlphaModulate" , "(" , { "effect" , image-effect } , ")"       (* the nested chain *)
  | "AlphaModulateFixed" , "amount" , number
  | "AlphaReplace" , "alpha" , number
  | "BiLevel" , "threshold" , number
  | "BlurImage" , "radius" , number , "grow" , bool
  | "ColorChange" , "from" , color , "to" , color , "useAlpha" , bool
  | "ColorReplace" , "color" , color
  | "Duotone" , "color1" , color , "color2" , color
  | "FillOverlayImage" , "paint" , paint-name , "blend" , blend-mode
  | "Grayscale"
  | "Hsl" , "hue" , integer , "saturation" , number , "luminance" , number   (* hue in 1/60000 degree *)
  | "Luminance" , "brightness" , number , "contrast" , number
  | "Tint" , "hue" , integer , "amount" , number ;                          (* hue in 1/60000 degree *)
```

### 5.7 Faces, glyph runs and structure resources

```ebnf
face-def = face-name , "=" , "Face" , string , "weight" , integer , "stretch" , face-stretch ,
           "style" , face-style , "index" , integer , "hash" , digest , NL ;
face-stretch = "UltraCondensed" | "ExtraCondensed" | "Condensed" | "SemiCondensed" | "Normal"
             | "SemiExpanded" | "Expanded" | "ExtraExpanded" | "UltraExpanded" ;
face-style   = "Normal" | "Italic" | "Oblique" ;

run-def = run-name , "=" , "GlyphRun" , "{" , NL ,
          { run-clause } , { glyph-line } , "}" , NL ;
run-clause = ( "face" , face-name | "em" , number | "origin" , point
             | "orientation" , glyph-orientation | "bidi" , integer | "lang" , string
             | "bold" , number | "oblique" , number | "text" , string ) , NL ;
glyph-line = "glyph" , integer , number , point , integer , integer , [ vertical-form ] , NL ;
glyph-orientation = "Horizontal" | "Vertical" ;
vertical-form     = "Upright" | "Rotated90" ;

link-def = link-name , "=" , ( "Uri" , string | "Page" , integer
         | "NamedAction" , named-action | "Email" , string , [ "subject" , string ] ) , [ "tip" , string ] , NL ;
named-action = "NextPage" | "PreviousPage" | "FirstPage" | "LastPage" | "EndShow" ;

tag-def = tag-name , "=" , "Tag" , structure-role ,
          { "alt" , string | "actual" , string | "lang" , string | "title" , string
          | "bbox" , rect | "order" , integer | "scope" , header-scope | "rowspan" , integer | "colspan" , integer
          | "numbering" , list-numbering
          | "content" , string , [ "name" , string ] , ( "length" , integer , digest | "text" , string | bytes ) } , NL ;
header-scope   = "Row" | "Column" | "Both" ;
list-numbering = "None" | "Disc" | "Circle" | "Square" | "Decimal" | "UpperRoman" | "LowerRoman" | "UpperAlpha" | "LowerAlpha" ;
structure-role = "Document" | "Part" | "Sect" | "H1" | "H2" | "H3" | "H4" | "H5" | "H6" | "P" | "Span"
               | "L" | "LI" | "Lbl" | "LBody" | "Table" | "TR" | "TH" | "TD" | "Figure" | "Caption"
               | "Formula" | "Note" | "Link" | "Annot" ;
```

**Face.** A font face is written by its identity only (`FontFaceIdentity`, FR-DLS-061): family, weight, stretch, style, face index and the SHA-256 of the font program. The reader hands the identity to an `IFontFaceResolver` (T03.09.03), which supplies the `IFontFaceRef`; the text holds no outlines and no font bytes.

**Glyph run.** The `GlyphRun` block has one clause per line, then one `glyph` line per glyph. Required: `face`, `em` (greater than 0), `origin` and `text` (the source text, possibly `""`). Defaults, which the writer omits: `orientation Horizontal`, `bidi 0` (0 to 125), no `lang` (a BCP 47 tag), `bold 0`, `oblique 0`, and the form `Upright`. `bold` is the synthetic stroke width in em units and `oblique` the skew angle in radians (FR-DLS-063). A glyph line is `glyph <id> <advance> (<dx> <dy>) <cluster start> <cluster length> [Rotated90]`: the glyph ID, the advance along the run's baseline direction in points, the offset in points, the UTF-16 range of the source text and, in vertical runs, the glyph form. Clusters are written exactly as stored (FR-DLS-062).

**Link** (`LinkTarget`, spec 03 section 4.8): `link1 = Uri "https://example.com/"`, `Page 3` (zero-based index), `NamedAction EndShow`, `Email "a@example.com" subject "Hello"`. A screen tip follows as `tip "..."` when the target has one; no `tip` clause is none.

**Tag** (`StructureTag`, FR-DLS-101, FR-DLS-104): the role and the attributes that are present, in the order `alt`, `actual`, `lang`, `title`, `bbox`, `order` (the reading-order index), `scope` (which cells a header cell describes), `rowspan` and `colspan` (at least 1), `numbering` (what the labels of a list are), then each associated content item as `content "<media type>" [name "<name>"] length <n> sha256:<64 hex>`: the media type, the byte length and the SHA-256 of the bytes. The bytes themselves stay out of the text, so snapshots stay small and a payload is never compared character by character; two items with the same media type, name and bytes give the same text. Absence is not the empty string: `alt ""` is an empty alternate text, no `alt` clause is none. The text of a list without tags is unchanged.

The reader accepts two more forms of an item, for hand-written scenes: `text "<string>"` (the bytes are the UTF-8 encoding of the string) and `hex:<bytes>` (`hex:` alone is an empty item); the next write turns them into the canonical `length` form. A canonical item has no bytes in the text, so the reader asks the caller's content lookup (`DisplayListTextReader.Read(..., contentLookup)`) for the bytes of the digest; it is an error at the digest when there is no lookup, when the lookup does not know the digest, and (at the length, or at the digest) when the bytes it returns do not have the stated length or SHA-256. The limits of chapter 05 for associated content (1 MiB per item and 4 MiB per tag) apply to every form, and an item above them is rejected with the builder's diagnostic, never truncated.

### 5.8 Layers, effects and soft masks

```ebnf
layer-params = "opacity" , number
               { "blend" , blend-mode | "composite" , composite-operator | "isolated"
               | "clip" , path-name | "mask" , soft-mask | "bounds" , rect
               | "effect" , effect } ;                          (* effect: repeatable, order kept *)

soft-mask = "Alpha" , sub-name , [ "table" , bytes ]
          | "Luminosity" , sub-name , { "backdrop" , color | "table" , bytes } ;

blend-mode = "Normal" | "Multiply" | "Screen" | "Overlay" | "Darken" | "Lighten" | "ColorDodge"
           | "ColorBurn" | "HardLight" | "SoftLight" | "Difference" | "Exclusion" | "Hue"
           | "Saturation" | "Color" | "Luminosity" ;
composite-operator = "SourceOver" | "Clear" | "Copy" | "Destination" | "DestinationOver" | "SourceIn"
                   | "DestinationIn" | "SourceOut" | "DestinationOut" | "SourceAtop"
                   | "DestinationAtop" | "Xor" | "PlusLighter" ;

effect =
    "OuterShadow" , "color" , color , "blur" , number , "distance" , number , "direction" , number ,
                    "scale" , number , number , "skew" , number , number , "align" , alignment ,
                    "rotateWithShape" , bool
  | "InnerShadow" , "color" , color , "blur" , number , "distance" , number , "direction" , number
  | "Glow" , "color" , color , "radius" , number
  | "SoftEdge" , "radius" , number
  | "Reflection" , "blur" , number , "startOpacity" , number , "endOpacity" , number ,
                   "startPosition" , number , "endPosition" , number , "distance" , number ,
                   "direction" , number , "fadeDirection" , number , "scale" , number , number ,
                   "skew" , number , number , "align" , alignment , "rotateWithShape" , bool
  | "Blur" , "radius" , number , "grow" , bool
  | "FillOverlay" , "paint" , paint-name , "blend" , blend-mode ;
```

`opacity` is required and always written. `composite` names the `CompositeOperator` that composites the layer result, after its blend mode, with the backdrop (FR-DLS-047); the writer places it between `blend` and `isolated` and only when it is not `SourceOver`, so the text of a list that uses no operator is unchanged. Defaults, which the writer omits: `blend Normal`, `composite SourceOver`, no `isolated`, no `clip`, `mask`, `bounds` or `effect`. `bounds` is the layer's bounds hint (`LayerParams.Bounds`), not a computed bound. `clip` names the layer's clip path (`LayerParams.ClipPathId`). The soft-mask transfer table is 256 bytes (512 hexadecimal digits); a `Luminosity` mask has a backdrop color, `rgba(0 0 0 1)` by default, which the writer omits. Every field of an effect is written, in the order above, with no defaults; the effects of a stack keep their order. `blur`, `distance` and `radius` are in points after the layer transform (FR-DLS-046).

### 5.9 Commands

```ebnf
command =
    "PushTransform" , matrix , NL
  | "PopTransform" , NL
  | "PushClip" , path-name , fill-rule , ( "antialias" | "aliased" ) , NL
  | "PushClipGlyphs" , run-name , NL
  | "PopClip" , NL
  | "PushLayer" , layer-params , NL
  | "PopLayer" , NL
  | "FillPath" , path-name , paint-name , fill-rule , NL
  | "StrokePath" , path-name , stroke-name , paint-name , NL
  | "DrawImage" , img-name , matrix ,
        { "src" , rect | "interpolation" , image-interpolation | "opacity" , number } , NL
  | "DrawGlyphRun" , run-name , { "fill" , paint-name | "stroke" , stroke-name , paint-name } , NL
  | "DrawList" , sub-name , matrix , NL
  | "BeginTag" , tag-name , NL
  | "EndTag" , NL
  | "BeginArtifact" , artifact-kind , NL
  | "EndArtifact" , NL
  | "Link" , path-name , link-name , NL
  | "BeginElement" , string , NL
  | "EndElement" , NL ;
fill-rule           = "NonZero" | "EvenOdd" ;
image-interpolation = "Bilinear" | "Nearest" | "Bicubic" | "HighQuality" ;
artifact-kind       = "Background" | "Pagination" | "Layout" ;

sub-def = sub-name , "=" , "{" , NL , { statement } , "}" , NL ;
```

The command keywords are the `Opcode` names. `DrawImage` defaults, which the writer omits: `src (0 0 1 1)`, `interpolation Bilinear`, `opacity 1`; the matrix maps the unit square to the destination (FR-DLS-055). `DrawGlyphRun` writes `fill` and `stroke` as present, in that order; both may be absent (a glyph run that draws nothing). `PushClip`'s `antialias` is the clip's antialias flag. `BeginElement` carries the canonical element ref of spec 38 section 4 as an opaque string (FR-DLS-019).

**Scopes.** `PushTransform`, `PushClip` and `PushClipGlyphs`, `PushLayer`, `BeginTag`, `BeginArtifact` and `BeginElement` open a scope; the matching `PopTransform`, `PopClip`, `PopLayer`, `EndTag`, `EndArtifact` and `EndElement` close it. Scopes are balanced and nest properly within the page and within each sub-list body; the reader reports an unbalanced or mismatched pop at its line (FR-DLS-012). A `sub-def` body is a complete command stream of its own: its scopes are balanced inside the braces.

**Sub-lists.** A sub-list (`SubList`: master content, pattern tiles, soft masks, vector image content, `DrawList` targets) is defined by a block, `sub1 = {` ... `}`, whose body is the sub-list's statements (definitions of the resources it is the first to use, then its commands). Sub-lists share the resource tables of their page, so a name defined inside a block is valid after it; nesting depth is limited as the builder limits it (FR-DLS-015).

## 6. Canonical form

These rules turn a list into its one text (FR-DLS-090, FR-DLS-091, AC 1 of S03.09). The reader does not enforce them, except where a section above says it must.

1. **Header** as in section 5.1: version, page, size, background.
2. **Commands** in drawing order, one per line, with the keywords and clauses written in the order of the grammar. Defaults are omitted as each section says; every other field is written.
3. **Indentation** is two spaces times the number of scopes that are open when the line starts, where a closing command (`PopTransform`, `PopClip`, `PopLayer`, `EndTag`, `EndArtifact`, `EndElement`) is first moved out one level, so it lines up with its opening command. The body of a `sub-def` and of a `GlyphRun` block is one level deeper than its first line, and its closing `}` lines up with that first line. Only definitions and commands have indentation; the header has none.
4. **Definitions on first use.** The writer walks the commands in order. Before it writes a line that refers to a resource that has no name yet, it writes that resource's definition line (or block) at the same indentation as the line, on the lines just before it. The resources a line refers to are taken in the order they appear on the line from left to right (for `PushLayer`, in the order of its clauses: `clip`, `mask`, then each `effect`; for a definition, in the order of its operands and clauses). A resource that refers to other resources (a shape gradient to its boundary path, a pattern to its tile, an image effect to its paint, a vector image to its content, a soft mask to its sub-list, a glyph run to its face) first gets those defined, recursively, then it is defined itself. The body of a sub-list is walked at its definition, so the resources it uses first are defined inside its block, in the same order.
5. **Names** are `<prefix><n>`, with `n` counting from 1 per kind in the order the definitions are written. Two resource IDs always get two names, even when their text is equal; lists that differ only in the numeric values of their resource IDs, or in the order the builder was called, get identical text (FR-DLS-091). Resources that no command reaches are not written; neither are their names.
6. **Numbers** as in section 3, **strings** as in section 4, **colors** as `rgba(r g b a)`, **booleans** as `true` and `false`.
7. **Line endings and ending:** `\n` after every line including the last; no trailing spaces; no blank lines, no comments.

## 7. Reading

The reader (FR-DLS-092, T03.09.03) accepts a superset of the canonical text and builds the list through the display-list builder, so every rule of the builder applies (FR-DLS-010 to FR-DLS-018: finite values, balanced scopes, valid IDs, stop normalization, interning).

- It ignores indentation, blank lines and `//` comments, accepts tabs, any suffix in names, clauses in any order (each at most once; `stop`, `effect`, `content` and `glyph` repeat), clauses that restate a default, `#rrggbb` colors, `@name` blob references, numbers with exponents, leading zeros or more digits than the writer writes, and `\r\n` line endings.
- **Blob names.** A `blob` or `icc` value that is a digest is parsed as one. An `@name` is handed to the caller's lookup, which returns the `BlobId` (a hand-written scene refers to the test's own image bytes by name); an unknown name is an error. The digest of an image is the whole of what the display list knows about its pixels.
- **Faces** are resolved with the face identity of the definition; a resolver that does not know the identity is an error at the line of the definition.
- **Order.** A name must be defined before it is used, on an earlier line, and defined only once; the kind prefix of a name must be the kind that the position needs. A block `sub1 = { ... }` is fully read before its name can be used.
- **Errors** carry the 1-based line and the 1-based column (in UTF-16 code units, a tab counting as one) of the first token that cannot be accepted, and a message, for example `line 12, column 18: unknown keyword 'FillPth'`. Reading stops at the first error. Errors from the builder (a value invalid after rounding, unbalanced scopes, a resource limit) are reported at the line and column of the token that caused them; an unbalanced scope that is only detected at the end of a block or of the file is reported at the line of the command that opened it.
- A text whose version is not `psdl-text 1` and a header that is out of order or incomplete are errors. A missing line break after the last line is accepted.

## 8. Mapping

| Text | Type |
|---|---|
| header | `DisplayList.PageSize`, `Background`, `Info` (`PageInfo`) |
| `pathN = ...` | `Path` (verbs and points) |
| `paintN = ...` | `SolidPaint`, `LinearGradientPaint`, `RadialGradientPaint`, `SweepGradientPaint`, `RectGradientPaint`, `ShapeGradientPaint`, `PatternPaint`, `ImagePaint`; stops as `GradientStops` |
| `strokeN = ...` | `StrokeStyle` |
| `imgN = ...`, `effect` | `ImageResource`, `ImageEffectChain` and the `ImageEffect` records |
| `faceN`, `runN` | `FontFaceIdentity` (resolved to an `IFontFaceRef`), `GlyphRun` with `GlyphCluster`, `GlyphPositions`, `VerticalGlyphForm` |
| `subN = { }` | `SubList` |
| `linkN`, `tagN` | `LinkTarget`, `StructureTag` with its associated content (media type, name and bytes; the text holds the length and the SHA-256) |
| `PushLayer ...` | `LayerParams`, `SoftMask`, `EffectStack` of `OuterShadowEffect`, `InnerShadowEffect`, `GlowEffect`, `SoftEdgeEffect`, `ReflectionEffect`, `BlurEffect`, `FillOverlayEffect` |
| other commands | the `Opcode` of the same name and its view (`FillPathView` and so on) |

## 9. Example

A complete page. It is in canonical form (what `write(read(example))` gives back) and uses a font face that the test utilities provide: the `BoxGlyphFontFace` of `PowerSharp.Graphics.Testing`, whose identity is the family `PowerSharp Box Glyph`, weight 400, face index 0 and the digest below. The image digest is that of the ASCII text `psdl-text example image`; the display list does not need the bytes.

```
psdl-text 1
page Slide 0 "Title slide" lang "en-US" ref "slide:256"
size 960 540
background rgba(1 1 1 1)
BeginElement "slide:256/shape:2"
  path1 = M 40 40 L 920 40 L 920 500 L 40 500 Z
  paint1 = LinearGradient start (40 40) end (40 500) stop 0 rgba(0.2 0.4 0.8 1) stop 1 rgba(0.05 0.1 0.3 1) extend Reflect space LinearSrgb
  FillPath path1 paint1 NonZero
  stroke1 = width 2 cap Round join Round dash 6 3
  paint2 = Solid rgba(1 1 1 1)
  StrokePath path1 stroke1 paint2
EndElement
PushTransform [1 0 0 1 100 120]
  path2 = M 0 0 L 200 0 L 200 100 L 0 100 Z
  PushClip path2 NonZero antialias
    img1 = Raster blob sha256:8579883620d0ebebb413b4e769f070f2e3cd8b8c477331b8aea645caa1cca74a format Png size 640 320 dpi 96 96 effect Luminance brightness 0.1 contrast 0.2
    DrawImage img1 [200 0 0 100 0 0] interpolation HighQuality opacity 0.9
  PopClip
PopTransform
sub1 = {
  path3 = M 450 80 L 750 80 L 600 300 Z
  FillPath path3 paint2 NonZero
}
PushLayer opacity 0.75 blend Multiply isolated mask Luminosity sub1 bounds (440 70 320 240) effect OuterShadow color rgba(0 0 0 0.5) blur 4 distance 6 direction 0.7854 scale 1 1 skew 0 0 align Bottom rotateWithShape true effect Glow color rgba(1 0.8 0 0.6) radius 5
  paint3 = Solid rgba(0.9 0.2 0.1 1)
  FillPath path3 paint3 NonZero
PopLayer
path4 = M 40 400 L 300 400 L 300 480 L 40 480 Z
sub2 = {
  path5 = M 0 0 L 4 0 L 4 4 L 0 4 Z
  paint4 = Solid rgba(0.3 0.3 0.3 1)
  FillPath path5 paint4 NonZero
}
paint5 = Pattern sub2 tile (0 0 8 8)
FillPath path4 paint5 EvenOdd
DrawList sub2 [1 0 0 1 320 400]
BeginArtifact Pagination
  FillPath path5 paint4 NonZero
EndArtifact
tag1 = Tag H1 alt "Quarterly review" lang "en-US" order 0
BeginTag tag1
  face1 = Face "PowerSharp Box Glyph" weight 400 stretch Normal style Normal index 0 hash sha256:d1f5a8dee52d1359ae4174df9cb00ec126553ee79385d5dee0b4217364cd91e1
  run1 = GlyphRun {
    face face1
    em 24
    origin (60 90)
    lang "en-US"
    text "Hi"
    glyph 43 14.4 (0 0) 0 1
    glyph 44 14.4 (0 0) 1 1
  }
  paint6 = Solid rgba(0.1 0.1 0.1 1)
  DrawGlyphRun run1 fill paint6
EndTag
path6 = M 60 60 L 120 60 L 120 100 L 60 100 Z
link1 = Uri "https://example.com/"
Link path6 link1
```

Things to see in it: `path1` is used twice and defined once; `paint2` is defined by the first command that needs it and reused inside `sub1` and by the stroke; the definitions of `sub1` and `sub2` come before the line that first uses them, at its indentation, and `path5` and `paint4` (first used inside `sub2`) are used again by the artifact; the pattern paint `paint5` is numbered after the paint inside its tile, because dependencies are defined first; the transform, the clip and the element each add one level of indentation to the lines inside them and their closing commands line up with the opening ones.

More fragments for the constructs that the example does not show (each valid after the definitions it names):

```
paint7 = RadialGradient focal (50 50) focalRadius 0 center (50 50) radius 50 stop 0 rgba(1 1 1 1) stop 0.5 rgba(1 0 0 1) stop 0.5 rgba(0 0 1 1)
paint8 = RectGradient focus (40 40 20 20) bounds (0 0 100 100) stop 0 rgba(1 1 0 1) stop 1 rgba(0 0.5 0 1)
paint9 = ShapeGradient path3 focus (500 100 20 20) stop 0 rgba(1 1 1 1) stop 1 rgba(0 0 0 1) space LinearSrgb alpha Straight
paint10 = SweepGradient center (50 50) startAngle 0 endAngle 6.2832 stop 0 rgba(1 0 0 1) stop 1 rgba(0 0 1 1) extend Repeat
paint11 = Image img1 mode FlipXY align Center scale 0.5 0.5 transform [1 0 0 1 10 10]
img2 = Vector blob sha256:8579883620d0ebebb413b4e769f070f2e3cd8b8c477331b8aea645caa1cca74a format Svg content sub1 intrinsic 120 80 effect AlphaModulate (effect Grayscale effect BlurImage radius 2 grow true)
PushLayer opacity 1 composite Xor isolated clip path2 mask Alpha sub1
link2 = Email "info@example.com" subject "Hello"
```

## 10. Traceability

| Requirement | Where |
|---|---|
| FR-DLS-090 stable across runs and platforms | section 1 (2), section 3, section 4, section 6 |
| FR-DLS-091 one line per command, indentation per scope, resources on first use with stable local names, rounding to 1/4096, invariant, no hash codes, addresses or paths | sections 3, 5.9, 6 |
| FR-DLS-092 reader for hand-written scenes, errors with line and column | section 7 |
| FR-DLS-095 hash over the same canonical traversal | section 6 (rules 4 and 5): the hash covers the quantized values n and the definition order, not the characters |
| FR-DLS-087 sweep gradients and composite operators in the text form | sections 5.4 and 5.8 |
| FR-DLS-101, FR-DLS-104 tag content and reading order | section 5.7 |
| NFR-DLS-004 typical slide in under 1 ms | the algorithms of section 3 use integer arithmetic only |
