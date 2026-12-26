# 12. Fonts and text layout engine

Status: Draft 0.1 · Area code: LYT · Epic: [E12](../backlog/E12-fonts-text-layout.md) · Depends on: [01](01-architecture.md), [02](02-platform-build-packaging.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [11](11-text-model.md), [14](14-pictures-imaging.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **Font files** (`PowerSharp.Text`): parsing of TrueType and OpenType fonts (`glyf`, `CFF `, `CFF2` outlines), font collections (TTC/OTC), every table layout needs, the `MATH` table for [19], variable fonts (`fvar`, `avar` 1 and 2, `gvar`, `HVAR`, `VVAR`, `MVAR`, `STAT`, feature variations) and colour fonts (`COLR` v0 and v1 with `CPAL`, `SVG `, `sbix`, `CBDT`/`CBLC`), glyph outlines and metrics for every backend (03 §4.7), and the font programs embedded in PDF files that [31] imports (bare name-keyed and CID-keyed CFF, damaged or subset TrueType loaded in an embedded-program tolerance mode).
- **Font sources and resolution**: font sources (system folders, caller folders and files, memory fonts, fonts embedded in the presentation), per-OS discovery, the font index, family and style matching, substitution rules, fallback rules and per-cluster fallback, theme font scripts (`a:font@script`), default fonts, symbol fonts.
- **Unicode algorithms** on Unicode 17.0 or later, with data generated from the UCD at build time: UAX #9 (bidi, including isolates and paired brackets), UAX #11, UAX #14 with PowerPoint's `eaLnBrk`, `latinLnBrk`, `hangingPunct` and kinsoku tailorings, UAX #15, UAX #24, UAX #29, UAX #50 and UTS #51 (emoji sequences including ZWJ sequences).
- **OpenType shaping**: GSUB lookup types 1–8, GPOS lookup types 1–9, feature selection per script and language, the Arabic, Hebrew, Indic, Khmer, Myanmar, Universal Shaping Engine, Hangul and Thai/Lao shapers, vertical alternates, legacy `kern` fallback, fallback mark positioning, ligature control.
- **Paragraph and text-box layout**: itemization, font fallback per cluster, shaping, line breaking, tabs, indents, bullets and automatic-number labels for all 41 schemes, PowerPoint-compatible line metrics, space before and after, alignment and justification, vertical anchoring, insets, overflow, columns, vertical text modes, rotation and upright text, autofit algorithms that reproduce PowerPoint's `fontScale`/`lnSpcReduction` steps and shape resizing, text warp (41 presets), decorations, synthetic bold and italic, caps and small caps, baseline shift.
- **Measurement and explanation**: text measurement APIs (rectangles, line counts, run coordinates, column texts, hit testing), the explain-layout API for agents, fit helpers, the text-transform hook used for pseudo-localization (chapter 40).
- **Embedding formats and subsetting**: WOFF 1.0, WOFF 2.0, EOT with MicroType Express decoding (PowerPoint `.fntdata`), the XPS ODTTF obfuscation helper, TrueType and CFF subsetting, OS/2 `fsType` rules, the PPTX embedded font list and the save-time font-embedding service.
- **Font management API**: used fonts, embedded fonts (add, remove, replace, compress), font replacement across a deck, substitution reports, font bytes, embedding permissions, font options and providers.
- **Caches and performance budgets** for parsing, shaping and layout.
- **AI surface**: font and layout fields in DeckView, the explain-layout read, font operations and font/layout lint rules.

Out of scope (and where it lives):

- The text model, its effective values and automatic-number label strings: [11](11-text-model.md). Theme font schemes: [08](08-themes-styles.md). Text rectangles of geometries and guide evaluation: [09](09-shapes-geometry.md).
- Turning a text layout into display-list commands, paints for text fills and effects: [24](24-scene-construction.md). Rasterization: [25](25-raster-backend.md), [26](26-native-core.md).
- Font dictionaries, ToUnicode and font file streams in PDF: [27](27-pdf-export.md); XPS font parts: [28](28-xps-export.md); SVG and HTML font embedding controllers: [29](29-svg-emf-export.md), [30](30-web-exports.md). They use the decoders, encoders and subsetter of this chapter.
- Math layout: [19](19-math.md) (it uses this chapter's `MATH` table reader, shaping and fonts).
- Pseudo-localization workflow, RTL mirroring of slides, XLIFF and security scanning of embedded fonts: chapter 40 ([40](40-enhancements.md)). This chapter provides the hooks they use.
- TrueType bytecode hinting, AAT `morx`/`kerx` shaping, Graphite and Type 1 fonts: P3 (section 13).

## 2. Normative references

The newest published edition is normative ([ADR-0008](adr/0008-latest-standards-policy.md)).

- OpenType Specification 1.9.1 or later (Microsoft Typography) and ISO/IEC 14496-22 (Open Font Format), latest edition: tables `cmap`, `head`, `hhea`, `hmtx`, `maxp`, `name`, `OS/2`, `post`, `glyf`, `loca`, `CFF `, `CFF2`, `VORG`, `vhea`, `vmtx`, `kern`, `GDEF`, `GSUB`, `GPOS`, `BASE`, `MATH`, `fvar`, `avar` (versions 1 and 2), `gvar`, `HVAR`, `VVAR`, `MVAR`, `STAT`, `COLR` (versions 0 and 1), `CPAL`, `SVG `, `sbix`, `CBDT`, `CBLC`, `gasp`, `cvt `, `fpgm`, `prep`; the OpenType layout tag registries (scripts, language systems, features).
- Microsoft Typography script development specifications: Arabic, Hebrew, Devanagari, Bengali, Gujarati, Gurmukhi, Kannada, Malayalam, Odia, Tamil, Telugu, Khmer, Myanmar, Thai and Lao, Hangul, and "Creating and supporting OpenType fonts for the Universal Shaping Engine".
- Adobe Technical Note #5176 (Compact Font Format) and #5177 (Type 2 Charstring Format).
- The Unicode Standard 17.0 or later, with UAX #9, UAX #11, UAX #14, UAX #15, UAX #24, UAX #29, UAX #44, UAX #50, UTS #51 and UTR #53 at the revision matching the UCD version used, §3.12 (Hangul syllables), and the conformance files `BidiTest.txt`, `BidiCharacterTest.txt`, `LineBreakTest.txt`, `GraphemeBreakTest.txt`, `WordBreakTest.txt`, `NormalizationTest.txt`, `emoji-test.txt`.
- W3C WOFF File Format 1.0; W3C WOFF File Format 2.0 (current edition); RFC 7932 (Brotli); RFC 1950 and RFC 1951 (zlib, deflate).
- W3C Member Submissions "Embedded OpenType (EOT) File Format" and "MicroType Express (MTX) Font Format" (2008).
- ECMA-376-1:2016 §19 (PresentationML): `p:embeddedFontLst`, `p:embeddedFont`, `p:font`, `p:regular`, `p:bold`, `p:italic`, `p:boldItalic`, `p:presentation@embedTrueTypeFonts`, `@saveSubsetFonts`, `p:kinsoku`; DrawingML theme fonts `a:majorFont`, `a:minorFont`, `a:font@script`; the font relationship type.
- ECMA-388 (OpenXPS): obfuscated font parts (ODTTF).
- W3C CSS Fonts Module Level 4: §5.2 font matching; weight, stretch and style matching; variation axes `wght`, `wdth`, `slnt`, `ital`, `opsz`.
- W3C Group Notes "Requirements for Japanese Text Layout" (JLREQ), "Requirements for Chinese Text Layout" (CLREQ) and "Requirements for Hangul Text Layout and Typography" (KLREQ), applied where PowerPoint behaviour allows.
- [MS-OI29500] notes for the text attributes whose layout meaning this chapter defines; [MS-ODRAWXML].
- ISO 15924 script codes; RFC 5646 (BCP 47) language tags.
- D. E. Knuth and M. F. Plass, "Breaking Paragraphs into Lines" (1981), informative, for the optional optimal line breaker.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Font face | One font in a file or collection (`FontFace`): outlines, metrics, layout tables, names. Immutable and thread-safe. |
| Font family | Faces sharing a family name (name ID 1, the Windows GDI family; or name ID 16, the typographic family). |
| Font source | Where faces come from: system folders, caller folders and files, memory fonts, fonts embedded in the presentation. |
| Font provider | `IFontProvider`: resolves a typeface request to faces using its sources, rules and caches; versioned. |
| Font slot | The DrawingML font a character uses: Latin (`a:latin`), East Asian (`a:ea`), complex script (`a:cs`) or symbol (`a:sym`) (section 6.4.2). |
| Substitution | Replacing a requested typeface that is missing (or by an `Always` rule) with another family. |
| Fallback | Choosing another face for a grapheme cluster the resolved face cannot render. |
| Item | A maximal run of text with one bidi level, script, face, size, shaping features and orientation; the unit of shaping. |
| Shaped text | Glyph IDs, clusters, advances and offsets produced by shaping one item. |
| Line | Glyph runs between two line breaks within one column, with ascent, descent and baseline. |
| Text rectangle | The rectangle of the shape's geometry reserved for text ([09]), before insets. |
| Text area | The text rectangle minus insets; columns divide it. |
| Calibration constant | A layout parameter whose PowerPoint value is measured on reference renders (section 6.21). |

### 3.2 Invariants

1. Layout is deterministic: identical inputs, options and font files give bit-identical results on every RID (C8). Nothing depends on host culture, installed locale data, the clock or thread scheduling.
2. Layout never mutates the model. Values it computes for saving (`fontScale`, `lnSpcReduction`, shape extents, font subsets) are written only by save-time services (01 §3.2) or explicit calls.
3. Font faces, glyph outlines and shaping plans are immutable after creation and safe to share across threads.
4. Every parser bounds-checks every offset and count, honours the limits of section 8.2 and fails per face, never per presentation.
5. Text output is resolution-independent: no hinting and no pixel snapping, so raster, PDF, XPS and SVG outputs place glyphs identically.
6. Rendering and measurement use the same engine (FR-AIX-051).

### 3.3 Fonts (`PowerSharp.Primitives.Fonts` and `PowerSharp.Text.Fonts`)

The font-source contracts that the document core's options carry (`LoadOptions.Fonts`, `SaveOptions`, `CreateOptions`; chapter 07) are plain data and live in the L0 assembly `PowerSharp.Primitives`, namespace `PowerSharp.Primitives.Fonts`, so the core references only Primitives and Packaging (01 §3). They are `FontOptions`, `FontSources`, `FontSubstitutionRule`, `FontFallbackRule` and `FontSubstitutionCondition`. Everything that parses, indexes or resolves fonts (`FontFace`, `IFontProvider`, `FontProvider`) stays in `PowerSharp.Text.Fonts`; `FontProvider.Create` consumes a `FontOptions`.

```csharp
namespace PowerSharp.Primitives.Fonts;        // assembly PowerSharp.Primitives (L0); no parsing, no file access

public sealed record FontSources
{
    public IReadOnlyList<string> Folders { get; init; } = [];             // scanned recursively
    public IReadOnlyList<string> Files { get; init; } = [];
    public IReadOnlyList<ReadOnlyMemory<byte>> MemoryFonts { get; init; } = [];
    public bool IncludeSystemFonts { get; init; } = true;
    public bool IncludeDocumentFonts { get; init; } = true;               // p:embeddedFontLst of the presentation
    public bool PreferInstalledOverDocument { get; init; }
    public string? IndexCacheDirectory { get; init; }                     // Enhancement: persistent index (FR-LYT-045)
}

public sealed record FontOptions
{
    public static FontOptions Default { get; }
    public FontSources Sources { get; init; } = new();
    public IReadOnlyList<FontSubstitutionRule> SubstitutionRules { get; init; } = [];
    public IReadOnlyList<FontFallbackRule> FallbackRules { get; init; } = [];
    public bool UseBuiltInSubstitutions { get; init; } = true;            // section 6.6
    public bool UseBuiltInFallbacks { get; init; } = true;                // section 6.7
    public string DefaultRegularFont { get; init; } = "Calibri";          // Latin and complex-script slots
    public string DefaultEastAsianFont { get; init; } = "Yu Gothic";
    public string DefaultSymbolFont { get; init; } = "Segoe UI Symbol";
    public string DefaultHanScript { get; init; } = "Hans";               // section 6.4.3
    public IReadOnlyList<string> MathFallbackFonts { get; init; } = [];   // [19]; empty = built-in list
}
public enum FontSubstitutionCondition { WhenMissing, Always }
public sealed record FontSubstitutionRule(string SourceFamily, string TargetFamily,
    FontSubstitutionCondition Condition = FontSubstitutionCondition.WhenMissing);
public sealed record FontFallbackRule(int FirstCodePoint, int LastCodePoint, IReadOnlyList<string> Families);
```

```csharp
namespace PowerSharp.Text.Fonts;

public sealed class FontFace : IFontFaceRef                    // IFontFaceRef of 03 §4.7
{
    public FontFaceId Id { get; }                              // source, face index, SHA-256 of the font data
    public string FamilyName { get; }                          // name ID 1, Windows en-US preferred
    public string? TypographicFamilyName { get; }              // name ID 16
    public string SubfamilyName { get; }                       // name ID 2 (or 17)
    public string FullName { get; }                            // name ID 4
    public string? PostScriptName { get; }                     // name ID 6
    public IReadOnlyList<FontName> Names { get; }              // every decoded name record
    public FontWeight Weight { get; }                          // OS/2 usWeightClass (or wght default)
    public FontStretch Stretch { get; }                        // OS/2 usWidthClass
    public FontSlope Slope { get; }                            // Upright, Italic, Oblique
    public bool IsBold { get; }                                // OS/2 fsSelection bit 5 or head.macStyle bit 0
    public bool IsItalic { get; }                              // fsSelection bit 0 or macStyle bit 1
    public FontOutlineFormat OutlineFormat { get; }            // TrueType, Cff, Cff2, BitmapOnly
    public FontEmbeddingPermissions EmbeddingPermissions { get; }   // OS/2 fsType
    public bool IsSymbolFont { get; }                          // cmap (3,0) present
    public int UnitsPerEm { get; }
    public int GlyphCount { get; }
    public FontMetrics Metrics { get; }                        // hhea, OS/2 typo and win metrics, x-height, cap height, underline, strikeout, sub/superscript
    public bool HasMathTable { get; }
    public IReadOnlyList<VariationAxis> Axes { get; }          // fvar; empty for static fonts
    public IReadOnlyList<NamedInstance> NamedInstances { get; }
    public ColorGlyphFormats ColorFormats { get; }             // [Flags] ColrV0, ColrV1, Svg, Sbix, Cbdt
    public bool TryGetGlyph(int codePoint, out ushort glyphId);
    public bool TryGetGlyph(int codePoint, int variationSelector, out ushort glyphId);   // cmap format 14
    public GlyphMetrics GetGlyphMetrics(ushort glyphId, in VariationCoordinates coordinates = default, bool vertical = false);
    public GlyphOutline GetOutline(ushort glyphId, in VariationCoordinates coordinates = default);  // font units
    public ReadOnlyMemory<byte> GetTable(OpenTypeTag tag);     // raw table bytes, empty when absent
    public ReadOnlyMemory<byte> GetFontProgram();              // standalone sfnt (extracted from a collection if needed)
    public static IReadOnlyList<FontFace> Load(ReadOnlyMemory<byte> data, FontLoadOptions? options = null);   // sfnt, TTC/OTC, WOFF, WOFF2, EOT
    public static FontFace LoadCff(ReadOnlyMemory<byte> cff, FontLoadOptions? options = null);              // bare CFF (Type1C, CIDFontType0C)
    public bool TryGetGlyphByName(string glyphName, out ushort glyphId);
    public bool TryGetGlyphByCid(int cid, out ushort glyphId);
    public bool TryGetGlyphByCode(byte code, out ushort glyphId);                                          // CFF encoding or (3,0)/(1,0) cmap
}

[Flags] public enum FontEmbeddingPermissions                  // OS/2 fsType bits
{ Installable = 0, Restricted = 0x0002, PreviewAndPrint = 0x0004, Editable = 0x0008, NoSubsetting = 0x0100, BitmapOnly = 0x0200 }
[Flags] public enum FontFaceStyle { Regular = 0, Bold = 1, Italic = 2, BoldItalic = 3 }
public enum FontEmbeddingScope { UsedCharacters, AllCharacters }             // p:presentation@saveSubsetFonts
public sealed record FontLoadOptions(FontTolerance Tolerance = FontTolerance.Tolerant,   // Strict, Tolerant, Embedded
    FontMetricOverrides? Metrics = null, int? FaceIndex = null);                            // Metrics: advances by glyph ID, ascent, descent, family name

public interface IFontProvider                                // thread-safe; the only interface callers implement
{
    long Version { get; }                                      // changes whenever sources or rules change
    FontResolution Resolve(in FontRequest request);            // family, style, slot, script, language
    FontFace? FindFallback(in FallbackRequest request);        // a face covering one grapheme cluster
    IReadOnlyList<FontFamilyInfo> GetFamilies();
}

public sealed class FontProvider : IFontProvider, IDisposable
{
    public static FontProvider Create(FontOptions? options = null);   // FontOptions: PowerSharp.Primitives.Fonts (see below)
    public static IReadOnlyList<string> GetDefaultSystemFolders();         // per OS, section 6.2
    public FontProvider WithDocumentFonts(IReadOnlyList<FontFace> faces);  // overlay; the base is not changed
    public void ClearCaches();
}

public sealed record FontSubstitutionInfo(string RequestedTypeface, FontSlot Slot, string UsedFamily, FontFaceId UsedFace,
    SubstitutionReason Reason, IReadOnlyList<ElementRef> Where);   // Reason: Missing, RuleAlways, RuleWhenMissing, BuiltIn, Default, Fallback, Embedded, SyntheticStyle
```

### 3.4 Unicode, shaping and layout (`PowerSharp.Text.Unicode`, `.Shaping`, `.Layout`)

```csharp
namespace PowerSharp.Text.Unicode;
public static class UnicodeData { public static Version UnicodeVersion { get; } /* property lookups by code point */ }
public sealed class BidiParagraph                              // UAX #9
{
    public static BidiParagraph Create(ReadOnlySpan<char> text, BidiDirection baseDirection);   // LeftToRight, RightToLeft, Auto
    public ReadOnlySpan<byte> Levels { get; }
    public void ReorderLine(int start, int length, Span<int> visualToLogical);                  // rules L1, L2, L4 data
}
public ref struct LineBreakEnumerator { /* UAX #14 opportunities with LineBreakTailoring */ }
public sealed record LineBreakTailoring(bool EastAsianLineBreak, bool LatinLineBreak, KinsokuSet? Kinsoku, ConditionalJapaneseStarter CjMode);
public ref struct GraphemeEnumerator { }    public ref struct WordBoundaryEnumerator { }    public ref struct EmojiSequenceEnumerator { }
public static class ScriptItemizer { }      public static class Normalizer { }               public static class VerticalOrientation { }

namespace PowerSharp.Text.Shaping;
public sealed class TextShaper
{
    public static TextShaper Shared { get; }
    public ShapedText Shape(ReadOnlySpan<char> context, int start, int length, in ShapingRequest request);
}
public readonly record struct ShapingRequest(FontFace Face, float EmSize, TextDirection Direction, ScriptTag Script,
    LanguageSystemTag Language, FeatureSettings Features, VariationCoordinates Variations, bool Vertical);
public sealed class ShapedText
{
    public ReadOnlySpan<ushort> GlyphIds { get; }
    public ReadOnlySpan<int> Clusters { get; }                 // UTF-16 index of each glyph's cluster start
    public ReadOnlySpan<GlyphPosition> Positions { get; }       // advance and offset in font units
    public ReadOnlySpan<GlyphFlags> Flags { get; }              // UnsafeToBreak, UnsafeToConcat, Mark, Ligature
}

namespace PowerSharp.Text.Layout;
public sealed record TextLayoutInput
{
    public required SizeF TextRectangle { get; init; }          // points, before insets
    public required TextBoxSettings Box { get; init; }          // insets, wrap, anchor, vertical type, columns, overflow, rotation, upright, warp, autofit
    public required IReadOnlyList<LayoutParagraph> Paragraphs { get; init; }
    public KinsokuSet? Kinsoku { get; init; }                   // p:kinsoku of the presentation
    public ITextTransform? Transform { get; init; }             // FR-LYT-210
}
public interface ITextTransform { TransformedText Transform(string text, string language); }
public sealed class TransformedText                             // the text to lay out and the original offset of each code unit
{
    public TransformedText(string text, IReadOnlyList<int> sourceOffsets);
    public string Text { get; }
    public IReadOnlyList<int> SourceOffsets { get; }
}
public sealed record LayoutParagraph(LayoutParagraphStyle Style, IReadOnlyList<LayoutInline> Inlines,
    LayoutRunStyle EndStyle, LayoutBullet? Bullet, int SourceIndex)
{
    public bool HasEndStyle { get; init; }                      // the paragraph mark has properties of its own (section 6.11.2)
}
public readonly record struct FontSlotRequest(string Typeface, ThemeScriptMap? Scripts = null);
public readonly record struct FontSlotRequests(FontSlotRequest Latin, FontSlotRequest EastAsian,
    FontSlotRequest ComplexScript, FontSlotRequest? Symbol = null);
public sealed record LayoutRunStyle                             // effective values from [11], already resolved
{
    public required FontSlotRequests Fonts { get; init; }
    public required float SizePt { get; init; }
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public LayoutCaps Caps { get; init; }
    public float SpacingPt { get; init; }
    public float KerningMinSizePt { get; init; }                // 0: no kerning
    public float BaselineShift { get; init; }
    public required string Language { get; init; }
    public string? AlternateLanguage { get; init; }
    public UnderlineStyle Underline { get; init; }
    public StrikeStyle Strike { get; init; }
    public bool RightToLeft { get; init; }
    public bool Kumimoji { get; init; }
    public bool NormalizeHeight { get; init; }
    public int StyleKey { get; init; }                          // opaque handle the scene builder maps to paints
}
public abstract record LayoutInline                             // Style, SourceOffset, SourceLength
{
    public sealed record Text(string Value, LayoutRunStyle Style, int SourceOffset, int SourceLength, bool IsField = false) : LayoutInline;
    public sealed record Break(LayoutRunStyle Style, int SourceOffset) : LayoutInline;
    public sealed record Object(InlineObjectMetrics Metrics, int ObjectId, LayoutRunStyle Style, int SourceOffset) : LayoutInline;   // math, U+FFFC items
}
public readonly record struct InlineObjectMetrics(float WidthPt, float AscentPt, float DescentPt);
public sealed record LayoutCompatibility                        // the constants and rules of section 6.21; no public members but the two profiles
{
    public static LayoutCompatibility PowerPoint { get; }
    public static LayoutCompatibility Typographic { get; }      // line heights and baselines of the fonts, UAX #14 line breaks
}
public sealed record TextLayoutOptions
{
    public static TextLayoutOptions Default { get; }
    public LayoutCompatibility Compatibility { get; init; } = LayoutCompatibility.PowerPoint;
    public bool DisableLigatures { get; init; }
    public bool BreakWords { get; init; } = true;               // false measures the widest word (13 section 6.10)
    // Added by their tasks:
    public LineBreakingMode LineBreaking { get; init; } = LineBreakingMode.Greedy;              // Optimal is an Enhancement
    public JustificationQuality Justification { get; init; } = JustificationQuality.Standard;   // High is an Enhancement
    public bool RecomputeDirtyAutofit { get; init; } = true;
    public CjkTypography CjkTypography { get; init; } = CjkTypography.PowerPointCompatible;     // Enhancement: Jlreq, Clreq, Klreq
}
public sealed class TextLayout
{
    public IReadOnlyList<LayoutColumn> Columns { get; }
    public IReadOnlyList<LayoutLine> Lines { get; }             // range, baseline, ascent, descent, width, break reason
    public IReadOnlyList<PositionedGlyphRun> GlyphRuns { get; } // 03 §4.7 content, page-independent frame
    public IReadOnlyList<PositionedDecoration> Decorations { get; }
    public IReadOnlyList<PositionedBullet> Bullets { get; }
    public RectangleF ContentBounds { get; }
    public Matrix3x2 FrameTransform { get; }                    // frame to points from the top left corner of the text rectangle: insets, vertical modes, rotation, upright
    public OverflowInfo Overflow { get; }                       // fits, excess in points, hidden lines, clip rectangle
    public AutofitResult? Autofit { get; }                      // chosen font scale and line-spacing reduction or shape size
    public TextHitTestResult HitTest(PointF point);
    public IReadOnlyList<RectangleF> GetRangeRectangles(int paragraph, int start, int length);
    public IReadOnlyList<TextClusterBox> GetClusterBoxes(int line);   // the places of ligatures and letters with their accents, for word and letter markers (24 §6.20)
}
public readonly record struct TextClusterBox(int Start, int Length, float Left, float Right);
public sealed record LayoutColumn(int FirstLine, int LineCount, RectangleF Bounds);
public sealed record OverflowInfo(bool Fits, float ExcessHeightPt, float ExcessWidthPt, int HiddenLineCount, int FirstHiddenParagraph, int FirstHiddenOffset, RectangleF? ClipRectangle);
public sealed record AutofitResult(LayoutAutofitKind Kind, float FontScale, float LineSpacingReduction)
{
    public float? RequiredWidthPt { get; init; }                // shape autofit: text rectangle with insets; null when the side does not follow the text
    public float? RequiredHeightPt { get; init; }
    public PointF FixedPoint { get; init; }                     // the point of the shape that stays, as fractions of its size
}
public static class TextLayoutEngine
{
    public static TextLayout Layout(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken ct = default);
    public static LayoutExplanation Explain(TextLayoutInput input, IFontProvider fonts, TextLayoutOptions? options = null);
}
```

### 3.5 Rendering-side services and font management (`PowerSharp.Rendering`)

```csharp
namespace PowerSharp.Rendering.Text;

public static class TextLayoutExtensions                         // C# 14 extension members over the document core
{
    public static TextMeasurement MeasureText(this TextBody body, MeasureOptions? options = null, CancellationToken cancellationToken = default);
    public static LayoutExplanation ExplainTextLayout(this TextBody body, MeasureOptions? options = null, int? maxTokens = null, CancellationToken cancellationToken = default);
    public static IReadOnlyList<string> SplitByColumns(this TextBody body, MeasureOptions? options = null, CancellationToken cancellationToken = default); // one text per column, empty columns too
    public static Length FindMaxFontSize(this TextBody body, FitOptions? options = null, CancellationToken cancellationToken = default);  // Enhancement fit helper
    public static TextCapacity EstimateCapacity(this TextBody body, string sampleText, MeasureOptions? options = null, CancellationToken cancellationToken = default); // used by TemplateView ([38] §5.2)
    public static void RecomputeAutofit(this TextBody body, MeasureOptions? options = null, CancellationToken cancellationToken = default);
}

public static class PresentationFontExtensions
{
    public static IReadOnlyList<FontSubstitutionUse> GetSubstitutions(this Presentation p, IFontProvider? fonts = null, IReadOnlyList<Slide>? slides = null, CancellationToken cancellationToken = default); // FontSubstitutionInfo Info, IReadOnlyList<ElementRef> Refs
    public static EmbeddedFont AddEmbeddedFont(this PresentationFonts fonts, string typeface, FontEmbeddingScope scope, IFontProvider? provider = null);
    public static EmbeddedFont AddEmbeddedFont(this PresentationFonts fonts, ReadOnlyMemory<byte> fontData, FontEmbeddingScope scope);   // and overloads with a face index and a diagnostics sink
    public static int CompressEmbeddedFonts(this Presentation p, IDiagnosticsSink? diagnostics = null);   // re-subset to used characters; the number of fonts changed
    public static ReadOnlyMemory<byte> GetFontBytes(this Presentation p, string typeface, bool bold = false, bool italic = false, IFontProvider? provider = null);
    public static GlyphCoverageReport AnalyzeGlyphCoverage(this Presentation p, IFontProvider? provider = null);   // Enhancement
}
// MeasureOptions: Fonts (IFontProvider?; null: the system fonts). FitOptions: Fonts, MinFontSize (1 pt), MaxFontSize (400 pt).
// TextCapacity(int Characters, int Lines).
// RenderingLayoutServices.Default implements ITextFitService and IFontEmbeddingService (01 §3.2); RenderingLayoutServices.Create(IFontProvider)
// gives the same services with other fonts.
```

The document core holds the font data model (no parsing): `Presentation.Fonts` of type `PresentationFonts` with `GetUsedFonts()`, `EmbeddedFonts` (`IReadOnlyList<EmbeddedFont>`: typeface, PANOSE, pitch family, character set, available styles, blob per style, container format, subset flag), `RemoveEmbeddedFont`, `ReplaceFont`, `ReplaceFonts`, `EmbedTrueTypeFonts`, `EmbedScope`; and `Presentation.TextSettings.Kinsoku` (`p:kinsoku`).

### 3.6 Embedding formats (`PowerSharp.Text.Embedding`)

```csharp
namespace PowerSharp.Text.Embedding;
public static class WoffCodec  { public static byte[] Decode(ReadOnlySpan<byte> woff); public static byte[] Encode(ReadOnlySpan<byte> sfnt); }
public static class Woff2Codec { public static byte[] Decode(ReadOnlySpan<byte> woff2); public static byte[] Encode(ReadOnlySpan<byte> sfnt, Woff2EncodeOptions? options = null); }
public static class EotCodec   { public static EotFont Decode(ReadOnlySpan<byte> eot); public static byte[] Encode(ReadOnlySpan<byte> sfnt, EotEncodeOptions? options = null); }
public static class MtxDecoder { public static byte[] Decode(ReadOnlySpan<byte> mtx); }            // MicroType Express to sfnt
public static class OdttfObfuscation { public static void Apply(Span<byte> fontData, Guid key); }  // XOR first 32 bytes; symmetric
public static class FontSubsetter
{
    public static FontSubset Subset(FontFace face, SubsetRequest request);   // code points and/or glyph IDs, closure, table policy
}
public sealed record SubsetRequest(IReadOnlySet<int> CodePoints, IReadOnlySet<ushort>? ExtraGlyphs = null,
    bool LayoutClosure = true, bool RetainGlyphIds = false, bool KeepHinting = false, bool KeepLayoutTables = true,
    SubsetNameTable Names = SubsetNameTable.Keep, VariationCoordinates? Instance = null);
```

## 4. Functional requirements

### 4.1 Font file parsing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-001 | The sfnt reader MUST parse the offset table (`0x00010000`, `true`, `OTTO`) and table records, reject records whose offset plus length exceeds the data, keep the first of duplicate tags with PS1202, and not require tags to be sorted. | P0 | M2 | U, F |
| FR-LYT-002 | Font collections (`ttcf` headers version 1 and 2, TTC and OTC) MUST expose every face by index, sharing table data between faces. | P0 | M2 | U |
| FR-LYT-003 | Opening a face MUST read only the table directory and the small tables (`head`, `hhea`, `maxp`, `OS/2`, `name`, `post`, `cmap` header); other tables MUST load on first use from a blob-store-backed source without copying the whole file into memory. Indexing a file MUST open it once for all of its faces and tables. | P0 | M2 | B |
| FR-LYT-004 | `head` MUST supply units per em (16–16384), flags, `macStyle`, `indexToLocFormat` and the font bounding box; a wrong magic number MUST be reported with PS1202 and tolerated. | P0 | M2 | U |
| FR-LYT-005 | `hhea` and `hmtx` MUST supply ascender, descender, line gap and per-glyph advance and left side bearing, repeating the last advance for glyphs beyond `numberOfHMetrics`. | P0 | M2 | U |
| FR-LYT-006 | `maxp` versions 0.5 and 1.0 MUST supply the glyph count, which bounds every glyph ID used. | P0 | M2 | U |
| FR-LYT-007 | `OS/2` versions 0–5 MUST supply weight and width classes, `fsType`, `fsSelection` (italic, bold, regular, `USE_TYPO_METRICS`, WWS, oblique), typographic and Windows ascent and descent, line gap, x-height, cap height, strikeout and sub/superscript metrics, Unicode and code-page ranges, PANOSE and vendor ID; a font without `OS/2` MUST get defaults derived from `hhea` and `head`. | P0 | M2 | U |
| FR-LYT-008 | `name` MUST decode every record on platform 3 and 0 (UTF-16BE) and platform 1 encoding 0 (Mac Roman) and expose name IDs 1, 2, 4, 6, 16, 17, 21, 22 and 25 per language, including `name` version 1 language-tag records; other Mac encodings are P2. | P0 | M2 | U |
| FR-LYT-009 | `post` versions 1, 2, 2.5 and 3 MUST supply italic angle, underline position and thickness, fixed-pitch flag and, where present, glyph names. | P0 | M2 | U |
| FR-LYT-010 | `cmap` formats 0, 4, 6, 12, 13 and 14 MUST be supported (format 2 P2, format 10 P3); subtables MUST be chosen in the order of section 6.1.2. | P0 | M2 | U |
| FR-LYT-011 | Symbol fonts (`cmap` platform 3 encoding 0) MUST map code points U+0020–U+00FF to U+F020–U+F0FF before lookup, as Windows does. | P0 | M2 | U |
| FR-LYT-012 | `glyf` and `loca` (short and long) MUST yield simple glyphs (contours, on- and off-curve points with implied midpoints) and composite glyphs with every component flag (word arguments, offsets versus point matching, scale, x/y scale, 2×2, `USE_MY_METRICS`, scaled and unscaled component offsets), with component recursion limited to `Font.MaxCompositeDepth`. | P0 | M2 | U, F |
| FR-LYT-013 | The `CFF ` reader MUST parse header, Name, Top DICT, String and Global Subr INDEXes, CharStrings, Private DICT and local Subrs, CID-keyed fonts (ROS, FDArray, FDSelect formats 0 and 3), charsets (formats 0–2) and encodings. | P0 | M2 | U, F |
| FR-LYT-014 | The Type 2 charstring interpreter MUST implement every operator, including flex and hint-mask skipping, subroutine calls with bias, the operand-stack limit of 48 and a subroutine depth limit of 10; widths MUST come from `hmtx`. | P0 | M2 | U, F |
| FR-LYT-015 | `CFF2` charstrings MUST be interpreted with `blend`, `vsindex` and the item variation store and an operand-stack limit of 513. | P1 | M3 | U |
| FR-LYT-016 | Vertical metrics MUST come from `vhea` and `vmtx` (and `VORG` for CFF); without them the vertical advance MUST be the typographic ascender minus descender and the top side bearing derived from the glyph bounds. | P0 | M2 | U |
| FR-LYT-017 | The `kern` table MUST be read: Microsoft version 0 with subtable formats 0 and 2 (horizontal, not cross-stream); Apple version 1.0 format 0 is P2. | P0 | M2 | U |
| FR-LYT-018 | `GDEF` MUST supply glyph classes, attachment points, ligature carets, mark attachment classes, mark glyph sets (1.2) and the item variation store (1.3). | P0 | M2 | U |
| FR-LYT-019 | `GSUB` and `GPOS` readers MUST parse script, feature and lookup lists, feature variations (1.1), extension lookups, coverage and class definition formats 1 and 2, device and variation-index tables, validating every offset. | P0 | M2 | U, F |
| FR-LYT-020 | `BASE` MUST supply baseline tags (`romn`, `ideo`, `hang`, `icfb`, `icft`, `idtp`, `math`) and min/max extents per script for mixed-script line alignment. | P1 | M2 | U |
| FR-LYT-021 | The `MATH` table MUST be parsed (constants, glyph info with italics correction, top-accent attachment, extended shapes and math kerning, variants with glyph constructions and assemblies) and exposed to [19]. | P1 | M4 | U |
| FR-LYT-022 | `FontFace` MUST expose the members of section 3.3 as an immutable, thread-safe object. | P0 | M2 | U |
| FR-LYT-023 | `GetOutline` MUST return the glyph outline in font units with quadratic and cubic segments, composites flattened with their transforms, for the requested variation coordinates. | P0 | M2 | U |
| FR-LYT-024 | In tolerant mode (default) the parser MUST repair common faults and report PS1202: checksum mismatches, unordered `loca` entries, short `hmtx`, malformed `cmap` 4 segments (skipped), undecodable name records (skipped). | P0 | M2 | U, F |
| FR-LYT-025 | `GetFontProgram` MUST return a standalone sfnt; for a face in a collection it MUST build one containing only that face's tables. | P0 | M3 | U |
| FR-LYT-026 | Faces without outlines (bitmap-only) MUST be indexed with `FontOutlineFormat.BitmapOnly` and used only when no outline face matches. | P2 | M2 | U |
| FR-LYT-027 | `gasp`, `hdmx`, `VDMX`, `cvt `, `fpgm`, `prep`, `DSIG`, `LTSH` and `PCLT` MUST NOT affect layout; subsetting keeps or drops them per its options. | P0 | M2 | U |
| FR-LYT-028 | Type 1 (PFA/PFB), bitmap BDF/PCF and Mac resource-fork fonts MUST be skipped with PS1201. | P1 | M2 | U |
| FR-LYT-029 | WOFF, WOFF2 and EOT data MUST be accepted wherever font data is accepted, decoded by section 4.14. | P0 | M3 | U |
| FR-LYT-030 | `FontFace.LoadCff` MUST build a face from a bare CFF font program without an sfnt wrapper, both name-keyed (PDF `FontFile3` subtype `Type1C`) and CID-keyed (`CIDFontType0C`), taking outlines from the charstrings, advances from the charstring widths with `defaultWidthX`/`nominalWidthX`, units from `FontMatrix`, and ascent and descent from `FontBBox`. | P1 | M6 | U, F |
| FR-LYT-031 | `FontLoadOptions.Tolerance = Embedded` MUST load subset and damaged embedded font programs without throwing: missing `cmap`, `OS/2`, `post`, `name`, `hhea` or `hmtx`, bad checksums, `loca` entries past the end of `glyf` or out of order, and truncated glyphs, each repaired or defaulted with PS1202 naming the table and the fault; only a missing or unusable `head` together with unusable outlines makes the face unusable (PS1201). | P1 | M6 | U, F |
| FR-LYT-032 | Faces loaded for embedded programs MUST accept caller-supplied metric overrides (advance per glyph ID, ascent, descent, family name) and MUST expose glyph lookup by glyph ID, CID (CID-keyed CFF charset or identity), CFF encoding code and glyph name, so importers can map PDF character codes without a `cmap`. | P1 | M6 | U |

### 4.2 Font sources and discovery

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-040 | `FontSources` MUST combine folders (scanned recursively for `.ttf`, `.otf`, `.ttc`, `.otc`, `.woff`, `.woff2`), files, memory fonts, system fonts and document fonts, as in section 3.3. | P0 | M2 | U |
| FR-LYT-041 | System font discovery MUST use only file-system enumeration of the folders of section 6.2: no registry, no platform font APIs, no fontconfig library calls (C3). | P0 | M2 | U |
| FR-LYT-042 | On Linux, discovery SHOULD also read `<dir>` and `<include>` entries of `/etc/fonts/fonts.conf` and `$XDG_CONFIG_HOME/fontconfig/fonts.conf` as data, without executing anything. | P2 | M2 | U |
| FR-LYT-043 | Discovery MUST honour cancellation and the limits `Font.MaxFilesScanned` and `Font.MaxFileSize`, skipping offending files with PS1201. | P0 | M2 | U |
| FR-LYT-044 | The font index MUST record, per face: all names, weight, width, slope, bold and italic flags, outline format, permissions, file location and face index, file size and last-write time; Unicode coverage MUST be computed lazily from `cmap` on the first fallback query. | P0 | M2 | U |
| FR-LYT-045 | Enhancement: with `IndexCacheDirectory`, the index MUST be persisted keyed by path, size, last-write time and a SHA-256 of the first 64 KiB, reused on later starts and rebuilt for changed entries; it MUST never change resolution results. One file for each set of sources (`fonts-<16 hexadecimal digits>.psfontindex`) with a format version, the version of the library and a SHA-256 of its content; a file that does not pass every check is ignored and written anew, and so is one above 64 MiB. A font file whose parsing reported something is not kept, so that it reports it on every start. | P2 | M7 | U, B |
| FR-LYT-046 | Memory and document fonts MUST be indexed when registered and deduplicated by content hash. | P0 | M2 | U |
| FR-LYT-047 | `IFontProvider` MUST expose `Resolve`, `FindFallback`, `GetFamilies` and a `Version` that changes whenever its sources or rules change. | P0 | M2 | A |
| FR-LYT-048 | `FontProvider` MUST be immutable once created and thread-safe; `PowerSharpDefaults.FontProvider` MUST be a lazily created system-fonts provider. | P0 | M2 | U |
| FR-LYT-049 | Fonts embedded in a presentation MUST be layered over the caller's provider per presentation (`WithDocumentFonts`) without changing the shared provider; `PreferInstalledOverDocument` MUST decide which wins for equal families. | P0 | M3 | U |
| FR-LYT-050 | On platforms without readable system fonts (browser-wasm, wasi-wasm, sandboxed iOS) system discovery MUST return no faces and report PS1216 once per provider. | P0 | M2 | U |
| FR-LYT-051 | Enhancement: with `IncludeSystemFonts = false` and explicit font sources, layout results MUST be identical on every RID, which is the documented configuration for reproducible server rendering. | P1 | M2 | U |
| FR-LYT-052 | `ClearCaches()` MUST drop parsed tables, outlines, shaping and layout caches; `GetDefaultSystemFolders()` MUST return the folders of section 6.2 for the current OS. | P0 | M2 | U |

### 4.3 Font resolution, matching, substitution and fallback

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-060 | Each character MUST be assigned a font slot (Latin, East Asian, complex script, symbol) by the classification of section 6.4.2, using the run's language for characters of ambiguous East Asian width. | P0 | M2 | U |
| FR-LYT-061 | A slot's typeface MUST be the run's effective typeface for that slot ([11]); theme references MUST already be resolved, and an empty East Asian or complex-script theme typeface MUST be resolved from the theme script map (section 6.4.3). | P0 | M2 | U |
| FR-LYT-062 | Theme script entries MUST be looked up by ISO 15924 code including Office's pseudo-scripts `Viet` (Vietnamese Latin text) and `Uigh` (Uyghur text). | P1 | M2 | U |
| FR-LYT-063 | Typeface names MUST match faces by name IDs 1, 16, 4, 6 and 21 in any language, ignoring case and leading or trailing spaces; a leading `@` MUST select the same family with vertical-font semantics. | P0 | M2 | U |
| FR-LYT-064 | Style selection within a family MUST follow section 6.5. | P0 | M2 | U |
| FR-LYT-065 | Substitution MUST apply caller rules in order (`Always` rules even when the font exists, `WhenMissing` rules only when it is missing), then the built-in table of section 6.6 when enabled, then the default font of the slot. | P0 | M2 | U |
| FR-LYT-066 | `DefaultRegularFont`, `DefaultEastAsianFont` and `DefaultSymbolFont` MUST be used when a slot has no typeface and when every substitution fails. | P0 | M2 | U |
| FR-LYT-067 | Per-cluster fallback MUST send a grapheme cluster that the resolved face cannot render completely (ignoring default-ignorable code points and variation selectors whose base is covered) through: caller fallback rules by code-point range, the built-in script chains of section 6.7, any indexed face covering the cluster in family-name order, then the primary face's `.notdef`. | P0 | M2 | U |
| FR-LYT-068 | A fallback face MUST be the style of the fallback family closest to the requested weight and slope (section 6.5). | P0 | M2 | U |
| FR-LYT-069 | Emoji sequences with emoji presentation (UTS #51) MUST prefer colour emoji families unless the sequence ends with U+FE0E. For text presentation, a face that has the characters in colours only (no outlines) MUST come after every other face that covers them, so symbols such as bullets keep the colour of the text. | P0 | M2 | U |
| FR-LYT-070 | Runs resolved to a symbol font MUST apply FR-LYT-011, and the symbol slot (`a:sym`) MUST be used for characters in U+F000–U+F0FF. | P0 | M2 | U |
| FR-LYT-071 | Bullet characters MUST be resolved through the same pipeline with the effective bullet typeface ([11]). | P0 | M2 | U |
| FR-LYT-072 | Enhancement: when a symbol font such as Wingdings, Webdings or Symbol is missing, characters in U+F020–U+F0FF MUST be remapped to their Unicode equivalents from a team-authored table built from Unicode's published Wingdings and Webdings mappings before fallback, so common bullets keep their shape. | P1 | M2 | U, V |
| FR-LYT-073 | Every substitution, fallback and synthesized style MUST be recorded as `FontSubstitutionInfo` with the reason and the element refs, and `GetSubstitutions` MUST return them for a deck or a set of slides. | P0 | M2 | U |
| FR-LYT-074 | Resolution results MUST be cached per (typeface, style, slot, script, language, provider version). | P0 | M2 | B |
| FR-LYT-075 | Enhancement: `AnalyzeGlyphCoverage` MUST list the characters no available face can render, with their refs, and the faces used per script. | P1 | M2 | U |

### 4.4 Unicode algorithms

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-100 | A build-time generator (`tools/UnicodeGen`) MUST read the pinned UCD files (17.0 or later, verified by SHA-256) and emit compact multi-stage lookup tables: the full set into `PowerSharp.Text` and the core subset of section 6.3 into `PowerSharp.Primitives`; regeneration MUST be byte-identical. | P0 | M2 | C |
| FR-LYT-101 | The tables MUST provide the properties listed in section 6.3, and `UnicodeData.UnicodeVersion` MUST report the version used. | P0 | M2 | U |
| FR-LYT-102 | UAX #9 MUST be implemented completely: explicit embeddings, overrides and isolates (LRI, RLI, FSI, PDI) with depth 125, weak types W1–W7, paired brackets N0 with canonical equivalents, neutrals N1–N2, implicit levels I1–I2, and per-line rules L1, L2 and L4 applied after line breaking. | P0 | M2 | U |
| FR-LYT-103 | The paragraph base direction MUST come from the effective `rtl` of [11], not from P2/P3; other callers MAY request P2/P3 with `BidiDirection.Auto`. | P0 | M2 | U |
| FR-LYT-104 | The bidi implementation MUST pass 100 % of `BidiTest.txt` and `BidiCharacterTest.txt` for the UCD version used. | P0 | M2 | U |
| FR-LYT-105 | A run with an effective right-to-left flag (`a:rtl`) MUST be treated as an RTL embedding (as if enclosed in RLE … PDF). | P2 | M2 | U |
| FR-LYT-106 | UAX #14 MUST implement rules LB1–LB31 of the matching revision, including the Brahmic, numeric, regional-indicator and emoji rules, and pass 100 % of `LineBreakTest.txt` with default tailoring. | P0 | M2 | U |
| FR-LYT-107 | Line breaking MUST apply the PowerPoint tailorings of section 6.9: `eaLnBrk`, `latinLnBrk`, kinsoku sets from `p:kinsoku` or the defaults, and hanging punctuation. | P0 | M2 | U, V |
| FR-LYT-108 | UAX #24 itemization MUST use Script_Extensions, resolve Common and Inherited characters to the surrounding script, and keep paired punctuation in the script of its opening character. | P0 | M2 | U |
| FR-LYT-109 | UAX #29 extended grapheme clusters (including the Indic conjunct rule) and word boundaries MUST be implemented and pass 100 % of `GraphemeBreakTest.txt` and `WordBreakTest.txt`. | P0 | M2 | U |
| FR-LYT-110 | UAX #50 Vertical_Orientation MUST drive vertical layout: `U` upright, `R` rotated, `Tu` upright with vertical alternates and `Tr` rotated unless a vertical alternate exists. | P0 | M2 | U |
| FR-LYT-111 | UTS #51 emoji sequences (keycap, modifier, flag, tag and ZWJ sequences) MUST be recognized as single clusters with their presentation, and recognition MUST match `emoji-test.txt` for every fully-qualified sequence. | P0 | M2 | U |
| FR-LYT-112 | UAX #15 NFC and NFD MUST be implemented from UCD data, pass 100 % of `NormalizationTest.txt` and be used only by the shaping normalization stage, never on model text. | P0 | M2 | U |
| FR-LYT-113 | UAX #11 East Asian Width MUST be available for slot classification and vertical layout. | P0 | M2 | U |
| FR-LYT-114 | Full case mapping including `SpecialCasing.txt` (final sigma, Turkish and Azerbaijani dotted I, Lithuanian) MUST be available for caps transformation, selected by the run language. | P0 | M2 | U |
| FR-LYT-115 | Each new Unicode release MUST be adopted within one PowerSharp release by regenerating the tables and conformance tests ([ADR-0008](adr/0008-latest-standards-policy.md)). | P1 | M7 | C |
| FR-LYT-116 | Text of the SA line-break class (Thai, Lao, Khmer, Myanmar and other SA scripts) MUST be segmented into words with a dictionary-based segmenter whose word lists are generated at build time from Unicode-licensed sources, falling back to grapheme boundaries where no word boundary is found (section 6.9.1). | P1 | M2 | U, V |
| FR-LYT-117 | UAX #15 NFKC and NFKD (compatibility decompositions) MUST be available for text extraction and importers, and `NormalizationTest.txt` MUST pass for all four normalization forms. | P1 | M2 | U |

### 4.5 OpenType shaping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-140 | `TextShaper.Shape` MUST take a text span with surrounding context and a `ShapingRequest` and return glyph IDs, cluster indices, advances, offsets and flags (`UnsafeToBreak`, `UnsafeToConcat`) in font units. | P0 | M2 | U |
| FR-LYT-141 | Shaping MUST run the stages of section 6.10.1 in order: normalization, character-to-glyph mapping with variation selectors, RTL mirroring, script-shaper preprocessing, GSUB feature stages, GPOS, fallback positioning, default-ignorable handling. | P0 | M2 | U |
| FR-LYT-142 | GSUB lookup types 1–8 (single, multiple, alternate, ligature, context formats 1–3, chaining context formats 1–3, extension, reverse chaining single) MUST be implemented with every lookup flag and mark filtering set. | P0 | M2 | U |
| FR-LYT-143 | GPOS lookup types 1–9 (single, pair formats 1 and 2, cursive, mark-to-base, mark-to-ligature, mark-to-mark, context, chaining context, extension) MUST be implemented; device tables MUST be ignored and variation-index deltas applied. | P0 | M2 | U |
| FR-LYT-144 | Feature selection MUST map ISO 15924 scripts to OpenType script tags (preferring the new Indic tags such as `dev2`, `bng2`, `knd2`, `mym2`), map BCP 47 languages to language-system tags with a table generated from the OpenType language-tag registry, fall back to the default language system and `DFLT`, and apply the required feature. The language systems `PGR ` and `KGE ` are selected only by `el-polyton` and `ka-Geok`. | P0 | M2 | U |
| FR-LYT-145 | Default features MUST be those of section 6.10.3 for each shaper, with `kern` controlled by the run's kerning threshold ([11]). | P0 | M2 | U |
| FR-LYT-146 | When GPOS has no `kern` feature for the script, the legacy `kern` table MUST supply pair adjustments. | P0 | M2 | U |
| FR-LYT-147 | When GPOS does not position a combining mark, fallback mark positioning MUST place it by canonical combining class relative to the base glyph's bounds (section 6.10.4). | P1 | M2 | U, V |
| FR-LYT-148 | `liga` and `clig` MUST be off for scripts without a shaper of their own (Latin, Greek, Cyrillic and others of the default shaper), as in PowerPoint 16.0 build 20625 (calibration `SimpleScriptLigatures`; `LayoutCompatibility.Typographic` applies them). `TextLayoutOptions.DisableLigatures` MUST turn off `liga`, `clig`, `dlig` and `hlig`, and a run with non-zero character spacing MUST also turn them off; required features (`rlig`, `ccmp`, script features) MUST never be disabled. | P0 | M2 | U |
| FR-LYT-149 | Cluster values MUST be monotonic within an item and merged to grapheme clusters, so every glyph maps to a UTF-16 range for hit testing, `ActualText` and ToUnicode. | P0 | M2 | U |
| FR-LYT-150 | Line breaking MUST reuse shaped glyphs across a break and reshape only around breaks flagged `UnsafeToBreak`. | P0 | M2 | U |
| FR-LYT-151 | For variable fonts, shaping MUST apply feature variations and GDEF/GPOS variation deltas for the instance coordinates. | P1 | M3 | U |
| FR-LYT-152 | Small caps requested by [11] MUST enable `smcp` when the face has it; otherwise the layout synthesizes them (FR-LYT-293). | P0 | M2 | U |
| FR-LYT-153 | Shaping MUST be deterministic across RIDs and MUST stop with PS1220 and an unshaped fallback when a buffer exceeds `Shaping.MaxOperationsFactor` operations per input character. | P0 | M2 | U, F |

### 4.6 Complex-script shapers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-170 | The Arabic shaper MUST serve Arabic, Syriac, N'Ko, Mongolian, Mandaic, Manichaean, Psalter Pahlavi, Adlam, Hanifi Rohingya and Sogdian: joining analysis from Joining_Type with ZWJ and ZWNJ, features `isol`, `fina`, `fin2`, `fin3`, `medi`, `med2`, `init`, `rlig`, `calt`, `mset`, and mark reordering per UTR #53. An Alaph without a letter before it takes `isol`. | P0 | M2 | U, V |
| FR-LYT-171 | Mongolian free variation selectors (U+180B–U+180D and U+180F) MUST be honoured through the font's `cmap` format 14 or GSUB. | P1 | M2 | U |
| FR-LYT-172 | Hebrew MUST use the default shaper plus composition to presentation forms (U+FB1D–U+FB4F) when the font lacks GPOS mark positioning. | P1 | M2 | U |
| FR-LYT-173 | The Indic shaper MUST cover Devanagari, Bengali, Gurmukhi, Gujarati, Odia, Tamil, Telugu, Kannada and Malayalam: syllable identification, base consonant selection, reph, pre-base matras, halant handling, the feature sequence of the Microsoft specification, old and new script-tag behaviour, and a dotted circle (U+25CC) for broken clusters. Reph follows every vowel sign in Devanagari and Gujarati; Telugu forms it only for RA, virama and ZWJ; a consonant, virama and ZWJ at the end of a syllable is a half form; a ZWJ in the input of an Indic feature other than `abvm` and `blwm` is not skipped. | P0 | M2 | U, V |
| FR-LYT-174 | Khmer and Myanmar MUST use their dedicated shapers per their Microsoft specifications. Khmer subscripts take `blwf` and `pstf`. | P1 | M2 | U |
| FR-LYT-175 | Scripts the Universal Shaping Engine specification assigns to it MUST use a USE shaper with USE categories generated from the UCD and the specification's overrides. Sinhala U+0DCA after a vowel sign counts as a vowel sign above; a form that `pref` replaces by the same glyph is reordered too. | P1 | M2 | U |
| FR-LYT-176 | Hangul MUST compose jamo sequences to precomposed syllables when the font has them, otherwise apply `ljmo`, `vjmo` and `tjmo`. | P0 | M2 | U |
| FR-LYT-177 | Thai and Lao MUST decompose SARA AM (U+0E33, U+0EB3) when the font maps both parts, so that the nikhahit stands below a tone mark, and position marks; the legacy Windows PUA fallback for fonts without layout tables is P2. | P0 | M2 | U |
| FR-LYT-178 | Emoji ZWJ, modifier, keycap, tag and flag sequences MUST shape as one cluster through the font's GSUB or colour tables, falling back to their components when the font has no ligature. | P0 | M2 | U, V |

### 4.7 Paragraph layout

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-190 | `PowerSharp.Rendering` MUST build `TextLayoutInput` from the effective values of [11], mapping every property of `EffectiveRunProperties`, `EffectiveParagraphProperties`, `EffectiveBullet` and `EffectiveTextBodyProperties`, with field values evaluated (FR-TXT-169) and math items as inline objects measured by [19]. | P0 | M2 | U |
| FR-LYT-191 | Itemization MUST split text at changes of bidi level, script, font slot, resolved face (after fallback), size, shaping-relevant style, language and vertical orientation. | P0 | M2 | U |
| FR-LYT-192 | Caps MUST be applied before shaping: `all` by full case mapping in the run's language, `small` by FR-LYT-152 or synthesis, with cluster maps kept against model offsets. | P0 | M2 | U |
| FR-LYT-193 | Character spacing (`spc`) MUST be added after every grapheme cluster of the run, including its last one (section 6.11.3). | P0 | M2 | U, V |
| FR-LYT-194 | Line breaking MUST be greedy first-fit over the tailored break opportunities, with available width = column width − `marL` − `marR` − (`indent` on the first line), trailing white space hanging, and no automatic breaks when `wrap` is `none`. | P0 | M2 | U, V |
| FR-LYT-195 | A word wider than the available width MUST be broken at the last grapheme boundary that fits (at least one cluster per line) and reported as an emergency break (PS1213 once per body). | P0 | M2 | U |
| FR-LYT-196 | Enhancement: `LineBreakingMode.Optimal` MUST break paragraphs with a Knuth–Plass total-fit algorithm without hyphenation; it MUST never be the default because PowerPoint breaks greedily. The number of lines comes first and the sum of demerits second, so that text never gets more lines than with greedy breaking; there are no fitness classes and no shrinking. A ragged line stretches by 2 em, a justified one by half of each word space; a soft hyphen has the penalty 50. A paragraph whose search takes more than 4,000,000 steps breaks greedily. | P2 | M7 | U |
| FR-LYT-197 | Tabs MUST follow section 6.11.5: stops measured from the start edge of the text area, default stops every `defTabSz`, alignments left, center, right and decimal, and a line break when the next stop lies beyond the line. | P0 | M2 | U, V |
| FR-LYT-198 | Indents MUST follow section 6.11.6: first line at `marL + indent`, other lines at `marL`, hanging bullets at `marL + indent`. | P0 | M2 | U, V |
| FR-LYT-199 | Bullets MUST be laid out per section 6.11.7 with the effective bullet font, size and colour key, picture bullets as inline images, automatic-number labels from [11], placed on the start side in the paragraph direction and excluded from justification. | P0 | M2 | V |
| FR-LYT-200 | Line heights MUST follow the PowerPoint-compatible metrics model of section 6.11.2 (font metric source, percentage and exact spacing, first-line placement). | P0 | M2 | V |
| FR-LYT-201 | Space before and after MUST follow section 6.11.4, including the PowerPoint behaviour for the first and last paragraph and `spcFirstLastPara`. | P0 | M2 | V |
| FR-LYT-202 | Alignment `l`, `ctr` and `r` MUST position each line within the available width; alignment is absolute in RTL paragraphs per the [11] deviation register. | P0 | M2 | V |
| FR-LYT-203 | Justification MUST follow section 6.11.8, with the PowerPoint rules by default and the typographic rules (lines before a line break keep their width, `justLow` behaves like `just`) under `LayoutCompatibility.Typographic`. | P0 | M2 | V |
| FR-LYT-204 | Enhancement: `JustificationQuality.High` MUST add bounded glyph-advance and letter-spacing adjustments to reduce rivers, off by default. A word space first grows by half of its width, the stretch of FR-LYT-196. What is left goes between the letters of the words, by at most 2% of the advance of the glyph and 0.03 em each, and what is left then to the gaps of section 6.11.8. Outlines are not stretched, and line breaks and line widths do not change. Only letters of Latin, Greek, Cyrillic, Armenian and Georgian and characters common to all scripts take space; `dist` lines, `thaiDist` lines with letters of complex scripts, lines with East Asian characters and lines without a gap stay as they are. | P2 | M7 | V |
| FR-LYT-205 | Runs of different sizes or fonts on one line MUST be aligned by the effective `fontAlgn` (baseline, top, center, bottom) as section 6.11.9 says, using `BASE` data under `LayoutCompatibility.Typographic` only. | P1 | M2 | V |
| FR-LYT-206 | Bidi reordering MUST happen per line after line breaking, producing glyph runs in visual order; RTL paragraphs measure tabs and bullets from the right. | P0 | M2 | U, V |
| FR-LYT-207 | Inline objects MUST be unbreakable clusters with the width, ascent and descent their provider reports, aligned on the baseline. | P0 | M4 | U |
| FR-LYT-208 | A line break item MUST end the line; a line that contains only a break MUST take its height from the break's run style. | P0 | M2 | U, V |
| FR-LYT-209 | An empty paragraph MUST take one line whose height comes from its end-of-paragraph style ([11] RR-TXT-002). | P0 | M2 | V |
| FR-LYT-210 | Enhancement: `ITextTransform` MUST let callers transform paragraph text before layout (pseudo-localization of chapter 40, overflow testing) and MUST provide an offset map so measurement results refer to model offsets. | P1 | M2 | U |
| FR-LYT-211 | In `eaVert` and `mongolianVert` text, runs with `kumimoji` MUST set ASCII digits side by side in cells of at most two digits ("345" gives "34" and "5"), centred on the column; a cell is as high as the typographic ascent, descent and line gap of the font (measured with Arial at 20 pt). `LayoutCompatibility.Typographic` uses four digits and one em (tate-chu-yoko). | P2 | M2 | V |
| FR-LYT-212 | With `hangingPunct`, the characters of section 6.9.4 at a line end MUST be allowed to hang outside the available width instead of being moved to the next line. | P1 | M2 | V |
| FR-LYT-213 | Enhancement: `CjkTypography.Jlreq`, `Clreq` and `Klreq` MUST apply punctuation-width adjustment, line-start and line-end adjustment and inter-script spacing from the W3C requirements documents; the default stays `PowerPointCompatible`. | P2 | M7 | V |
| FR-LYT-214 | Identical `TextLayoutInput`, options and font files MUST produce bit-identical `TextLayout` on every RID. | P0 | M2 | U |

### 4.8 Text box layout

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-240 | The text area MUST be the geometry's text rectangle ([09]) minus the effective insets; a non-positive width or height MUST lay text out in a zero-size area (one cluster per line) without error. | P0 | M2 | U |
| FR-LYT-241 | Vertical anchoring MUST place the text block at the top, middle or bottom of the area; `just` and `dist` in horizontal text MUST behave as section 6.12.1 says. | P0 | M2 | V |
| FR-LYT-242 | `anchorCtr` MUST center the block of lines horizontally as a unit (by its widest line) while lines keep their own alignment. | P1 | M2 | V |
| FR-LYT-243 | Vertical overflow MUST follow section 6.12.2: `overflow` lets text extend past the area away from the anchor (down for top, up for bottom, both ways for middle), `clip` clips to the text rectangle, `ellipsis` truncates after the last fully visible line and ends it with U+2026. | P0 | M2 | V |
| FR-LYT-244 | Horizontal overflow for `wrap="none"` MUST extend lines past the area (keeping their alignment point); `horzOverflow="clip"` MUST clip what is outside the text rectangle, with and without wrapping. | P1 | M2 | V |
| FR-LYT-245 | Columns MUST divide the area into `numCol` columns separated by `spcCol`, filled one after another from the start column (`rtlCol` reverses the order); text that does not fit is balanced or cut as section 6.12.3 says. | P0 | M2 | V |
| FR-LYT-246 | Vertical text MUST support `vert`, `vert270`, `eaVert`, `mongolianVert`, `wordArtVert` and `wordArtVertRtl` per section 6.12.4, laid out in a rotated frame returned as `FrameTransform`. | P0 | M2 | V |
| FR-LYT-247 | Body rotation (`rot`) MUST rotate the text frame about the text rectangle's center; `upright` MUST cancel the shape's rotation for the text frame (section 6.12.5). | P1 | M2 | V |
| FR-LYT-248 | Layout MUST report overflow (fits, excess height and width in points, number of hidden lines, the paragraph and offset of the first hidden character) for lint and DeckView. | P0 | M2 | U |

### 4.9 Autofit

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-260 | For `normAutofit`, rendering MUST apply the declared `fontScale` to every run size and bullet size and subtract `lnSpcReduction` from percentage line spacing as section 6.13.2 says; everything given in points stays. | P0 | M2 | V |
| FR-LYT-261 | When a body is layout-dirty ([11] FR-TXT-014) and `RecomputeDirtyAutofit` is set, rendering MUST compute the fit of section 6.13.1 for display without changing the model. | P0 | M2 | U, V |
| FR-LYT-262 | The normal-autofit search MUST walk the step table of section 6.13.1 and choose the first (font scale, line-spacing reduction) at which the text fits. The table is meant to reproduce the values PowerPoint stores; that is not yet measured. | P0 | M2 | U, V |
| FR-LYT-263 | Scaled font sizes MUST be rounded as the calibration constant `AutofitSizeRounding` says (section 6.21). | P0 | M2 | U |
| FR-LYT-264 | For `spAutoFit`, the fit service MUST compute the shape height that fits the text plus insets (and the width when `wrap="none"`), keeping the anchor edge fixed and the rotation centre consistent (section 6.13.3). | P0 | M2 | U, V |
| FR-LYT-265 | `ITextFitService` (in `RenderingLayoutServices.Default`) MUST, at save, recompute and write `fontScale`/`lnSpcReduction` or shape extents for layout-dirty bodies with autofit, or for all autofit bodies when `SaveOptions.Layout.RecomputeAutofit` is `Always`, and leave other bodies untouched. The values are derived: writing them MUST NOT change `Presentation.Version` or enter the undo history, and a value that the computation does not change MUST NOT be written. Table cells and SmartArt points have no autofit and MUST be left as they are; a group is not resized when a shape in it grows. | P0 | M2 | U, R |
| FR-LYT-266 | `RecomputeAutofit()` MUST run the same computation on demand and write the result into the model, as one edit that can be undone. | P0 | M2 | U |
| FR-LYT-267 | Enhancement: `FindMaxFontSize` MUST return the largest uniform size, in 0.5 pt steps, between `FitOptions.MinFontSize` and `MaxFontSize` at which the body's text fits its area, or `Length.Zero` when it does not fit at any of them, and `EstimateCapacity` MUST return the characters and lines that fit at the effective size for a sample text, which is repeated to fill the area; a word that is cut at the end counts with the characters that fit. | P1 | M2 | U |

### 4.10 Text warp

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-280 | The 41 text-warp presets MUST be evaluated from the team's copy of `presetTextWarpDefinitions.xml` with their adjustments through the guide engine of [09]. | P0 | M2 | U |
| FR-LYT-281 | Warped text MUST be laid out unwarped, then mapped through the preset's envelope (section 6.14) as outlines. | P0 | M2 | V |
| FR-LYT-282 | Warps with one path MUST bend text along the path, warps with two paths MUST map the line block between them, and warps with four or six paths MUST distribute lines over the pairs of paths in order (section 6.14). | P0 | M2 | V |
| FR-LYT-283 | `textNoShape` MUST lay out normally, and text between paths MUST stretch to fill the envelope as PowerPoint does; text along one path keeps its size unless it is longer than the path (section 6.14). | P0 | M2 | V |

### 4.11 Decorations and synthetic styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-290 | Underline position and thickness MUST come from `post` (or `MVAR`), scaled to the run size; `u="words"` MUST skip white-space clusters. | P0 | M2 | V |
| FR-LYT-291 | All 18 underline styles MUST produce the geometry of section 6.15.1. | P0 | M2 | V |
| FR-LYT-292 | Strikethrough MUST use `OS/2` `yStrikeoutPosition` and `yStrikeoutSize` (fallback: half the x-height, underline thickness); double strike MUST draw two lines one thickness apart. | P0 | M2 | V |
| FR-LYT-293 | Synthesized small caps MUST render lower-case letters as capitals scaled by `SmallCapsScale` (section 6.21). The glyph run MUST carry the lower-case letters as its source text, as with `smcp`, so that extraction does not depend on the font; runs with caps `all` carry the capitals. | P0 | M2 | V |
| FR-LYT-294 | A non-zero baseline MUST raise or lower the run by baseline × size and scale it by `SuperSubScale` (section 6.21). | P0 | M2 | V |
| FR-LYT-295 | When a family lacks a bold face, bold MUST be synthesized with stroke strength `SyntheticBoldStrength` × size and the advance widened by the same amount; variable fonts with a `wght` axis MUST use the axis instead. | P0 | M2 | V |
| FR-LYT-296 | When a family lacks an italic face, italic MUST be synthesized by an oblique skew of `SyntheticObliqueAngle`; variable fonts with `ital` or `slnt` MUST use the axis instead. | P0 | M2 | V |
| FR-LYT-297 | Highlight geometry MUST cover the run's extent over the line band of section 6.15.2. | P1 | M2 | V |
| FR-LYT-298 | `normalizeH` MUST scale each glyph vertically so that its bounds reach from the baseline to the ascent of the line, as measured in PowerPoint (P2 behaviour, calibrated). | P2 | M2 | V |
| FR-LYT-299 | Layout output MUST carry style keys only; paints for fills, outlines, underlines and highlights are built by [24]. | P0 | M2 | A |

### 4.12 Measurement and explanation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-310 | `MeasureText` MUST return per paragraph its line count and bounds, per run segment its rectangles and baseline origin, the bounds of all text, the overflow state and the autofit result, in slide coordinates (points and EMU) and frame-local coordinates. | P0 | M2 | U |
| FR-LYT-311 | `SplitByColumns` MUST return the agent text laid out in each column. | P1 | M2 | U |
| FR-LYT-312 | Hit testing MUST map a point to (paragraph, agent offset) at grapheme boundaries, and caret positions MUST be available for every boundary. | P1 | M2 | U |
| FR-LYT-313 | Each line MUST report its agent-text range, baseline, ascent, descent, width, justification ratio and break reason (`Opportunity`, `LineBreak`, `ParagraphEnd`, `Emergency`, `ColumnEnd`, `Tab`: the line ends at a tab, because the tab or the text behind it does not fit). | P0 | M2 | U |
| FR-LYT-314 | Enhancement: `ExplainTextLayout` MUST return a deterministic JSON explanation: requested and used fonts per run with substitution reasons, each line break with its position and reason, the overflow cause (needed versus available height and the first paragraph that does not fit), the autofit candidates tried and the one chosen, and warnings (missing glyphs, synthetic styles, emergency breaks). | P1 | M2 | U |
| FR-LYT-315 | `paragraph.RenderToImage(options)` MUST render one paragraph's region through [24] and [25]. | P2 | M2 | V |

### 4.13 Variable and colour fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-330 | Named instances (`fvar`) MUST be selectable by family and style name (for example "Bahnschrift SemiBold"), with the default instance otherwise. | P1 | M3 | U |
| FR-LYT-331 | Bold and italic requests on a variable family MUST set `wght` 700 and `ital` 1 or `slnt` to the default italic angle when those axes exist, through `avar` version 1 and version 2 normalization. | P1 | M3 | U, V |
| FR-LYT-332 | `gvar` (shared tuples, private point numbers, interpolation of untouched points), `CFF2` blend, `HVAR`/`VVAR` advances (phantom points when absent) and `MVAR` metrics MUST be applied for the instance. | P1 | M3 | U |
| FR-LYT-333 | Glyph outlines and metrics MUST be cached per (face, instance coordinates, glyph). | P1 | M3 | B |
| FR-LYT-334 | `COLR` version 0 layers with `CPAL` palette 0 MUST render as layered glyphs with solid colours, palette index 0xFFFF meaning the run's text colour. | P1 | M3 | V |
| FR-LYT-335 | `COLR` version 1 paint graphs MUST be supported: layer lists, solid, linear, radial and sweep gradients (with variable forms), glyph and colour-glyph paints, every transform paint and every composite mode, with clip boxes. | P1 | M3 | V |
| FR-LYT-336 | `SVG ` table glyphs MUST render through the SVG interpreter of [14] in the glyph's em coordinate system, with `context-fill` and `context-stroke`. | P1 | M3 | V |
| FR-LYT-337 | `sbix` and `CBDT`/`CBLC` bitmap glyphs MUST use the strike with the smallest ppem at or above the target (else the largest), decoded by [14]. | P1 | M3 | V |
| FR-LYT-338 | Colour glyphs MUST be chosen in the order `COLR` v1, `COLR` v0, `SVG `, bitmap, outline; `RenderOptions.ColorGlyphs` ([24 §3.3](24-scene-construction.md)) says when they are drawn: `PowerPoint` (default) by the rule of section 6.17, `Always`, or `Never`, which MUST use the monochrome outline and report PS1211. | P1 | M3 | V |

### 4.14 Embedding formats and subsetting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-350 | The WOFF 1.0 decoder MUST validate the header and table directory (no overlaps, sizes within bounds), inflate tables whose compressed length is smaller than the original, verify lengths, and ignore metadata and private blocks. | P0 | M3 | U, F |
| FR-LYT-351 | The WOFF 1.0 encoder MUST deflate each table (zlib) only when smaller, align to 4 bytes and be deterministic. | P1 | M3 | U |
| FR-LYT-352 | The WOFF 2.0 decoder MUST read the header, the table directory with known-tag flags, the Brotli stream (`BrotliDecoder`), transformed `glyf`/`loca` (triplet encoding, bounding-box bitmap, composite and instruction streams, overlap flags), transformed `hmtx`, and collection directories, enforcing `Font.MaxDecompressedSize`. | P0 | M3 | U, F |
| FR-LYT-353 | The WOFF 2.0 encoder MUST write null-transformed tables with Brotli (quality configurable, default 11); the `glyf`/`loca` and `hmtx` transforms are P2. | P1 | M3 | U |
| FR-LYT-354 | The EOT decoder MUST read versions 0x00010000, 0x00020001 and 0x00020002 with every header field, undo XOR obfuscation (`TTEMBED_XORENCRYPTDATA`, key 0x50) and MicroType Express compression (`TTEMBED_TTCOMPRESSED`), and record the subset flag. | P0 | M3 | U, F |
| FR-LYT-355 | The MicroType Express decoder MUST implement LZCOMP decompression and the compact table format (glyph data, push and instruction streams, `loca` and `cvt ` reconstruction) to rebuild a standard sfnt. | P0 | M3 | U, F |
| FR-LYT-356 | The EOT encoder MUST write uncompressed, unobfuscated version 0x00020001 files with the header fields of SR-LYT-014, for PPTX `.fntdata` parts and EOT in HTML. | P0 | M3 | U, R |
| FR-LYT-357 | The ODTTF helper MUST XOR the first 32 bytes of the font with the key derived from the part's GUID as ECMA-388 specifies, in both directions. | P1 | M3 | U |
| FR-LYT-358 | The TrueType subsetter MUST keep `.notdef`, the glyphs of the requested code points and glyph IDs, their composite components and, with `LayoutClosure`, the GSUB closure of section 6.18.4; and MUST rebuild `head`, `hhea`, `hmtx`, `maxp`, `cmap` (format 4, plus 12 when needed, plus (3,0) for symbol fonts), `glyf`, `loca`, `post`, `name`, `OS/2`, `vhea`/`vmtx` and, when kept, subset `GSUB`/`GPOS`/`GDEF` and `kern`. | P0 | M3 | U |
| FR-LYT-359 | `RetainGlyphIds` MUST keep original glyph IDs with empty unused glyphs (for PDF CID mapping); otherwise glyphs MUST be renumbered in ascending original order. | P0 | M3 | U |
| FR-LYT-360 | The CFF subsetter MUST keep the charstrings of kept glyphs, keep only reachable subroutines (or desubroutinize on request), rebuild charset and offsets, subset FDSelect and FDArray for CID-keyed fonts; `CFF2` subsetting is P1. | P0 | M3 | U |
| FR-LYT-361 | Subset output MUST be deterministic (table order by tag, 4-byte padding, recomputed checksums and `checkSumAdjustment`) and MUST re-parse without errors. | P0 | M3 | U |
| FR-LYT-362 | Embedding MUST follow the `fsType` policy of section 6.18.5 for every target (PPTX, PDF, XPS, SVG, HTML); restricted fonts MUST NOT be embedded (PS1205). | P0 | M3 | U |
| FR-LYT-363 | Embedding a face from a collection MUST produce a standalone font. | P0 | M3 | U |
| FR-LYT-364 | A static instance of a variable font MUST be produced for targets that cannot carry variations (PDF, EOT), applying the instance's outline, metric and layout deltas. | P1 | M3 | U, V |

### 4.15 Font management

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-390 | `Presentation.Fonts.GetUsedFonts()` (document core) MUST list every typeface referenced by text, fields, bullets, math, list styles and theme fonts, with theme references resolved, per slot, with usage counts and element refs, without needing installed fonts. | P0 | M1 | U |
| FR-LYT-391 | `EmbeddedFonts` MUST list the entries of `p:embeddedFontLst` with typeface, PANOSE, pitch family, character set, available styles, container format and subset flag. | P0 | M1 | U, R |
| FR-LYT-392 | `RemoveEmbeddedFont(typeface)` MUST remove the entry, and the writer MUST drop its parts and relationships. | P0 | M1 | U, R |
| FR-LYT-393 | `AddEmbeddedFont` MUST accept an installed typeface (embedding every available style of the family) or font data (sfnt, collection face, WOFF, WOFF2), check `fsType`, subset per `FontEmbeddingScope`, encode EOT and set `embedTrueTypeFonts` and `saveSubsetFonts`. | P0 | M3 | U, R |
| FR-LYT-394 | With `UsedCharacters`, subsets MUST cover every character the deck uses in that typeface (slides, layouts, masters, notes, handout master) plus the layout closure, and the font-embedding service MUST re-subset at save when text changed; without the original font data it MUST keep the existing subset and report PS1217. | P0 | M3 | U |
| FR-LYT-395 | `ReplaceFont(from, to, options)` (document core) MUST rewrite every matching typeface reference (run slots chosen by options, bullet fonts, list styles, master text styles, the default text style, and optionally theme fonts and math runs), clear the PANOSE of rewritten references, and return the number of changes. | P0 | M1 | U |
| FR-LYT-396 | `ReplaceFonts(rules)` MUST apply a list of `FontSubstitutionRule` values with `Always` semantics in order. | P1 | M1 | U |
| FR-LYT-397 | `GetSubstitutions` MUST lay out the requested slides with the given provider and return the substitutions of FR-LYT-073. | P0 | M2 | U |
| FR-LYT-398 | `GetFontBytes(typeface, style)` MUST return the standalone font that layout would use (embedded or installed), or empty when none resolves. | P1 | M3 | U |
| FR-LYT-399 | `FontEmbeddingPermissions` MUST be obtainable from font data without loading a presentation. | P0 | M3 | U |
| FR-LYT-400 | `CompressEmbeddedFonts` MUST re-subset every embedded font to the characters the deck uses and the space, keeping fonts whose original data is unavailable. | P1 | M3 | U |
| FR-LYT-401 | `FontOptions` and `FontSources` MUST be immutable sealed records validated on construction, and font settings MUST be passed as a `FontOptions` through `LoadOptions.Fonts`, render options and export options (the `IFontProvider` is created from them by `FontProvider.Create` or supplied explicitly where an API takes one), never through global mutable state. | P0 | M2 | U |

### 4.16 Caches

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-410 | Parsed face data MUST be cached with an LRU bound by bytes (`Font.FaceCacheBytes`, default 64 MiB). | P0 | M2 | B |
| FR-LYT-411 | Glyph outlines MUST be cached per (face, instance, glyph) with an LRU bound (`Font.OutlineCacheBytes`, default 32 MiB), shared by rasterizers and exporters. | P0 | M2 | B |
| FR-LYT-412 | Shaping results MUST be cached per (text, face, instance, script, language, direction, features) with an LRU bound (`Shaping.CacheEntries`, default 16,384). | P0 | M2 | B |
| FR-LYT-413 | Text layouts MUST be cached per (layout content, which is the text and its effective styles, text-rectangle size, provider version, options hash). | P0 | M2 | B |
| FR-LYT-414 | Caches MUST be thread-safe, bounded, cleared by `ClearCaches()`, and report hits and misses through `Meter("PowerSharp")`. | P0 | M2 | U |

### 4.17 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-LYT-001 | `PowerSharp.Text` MUST reference only `PowerSharp.Primitives`, `PowerSharp.Graphics` and the BCL (01 §3), and MUST NOT reference the document model. | P0 | M2 | A |
| IR-LYT-002 | Public font, shaping and layout types MUST follow API1–API12; `IFontProvider` is the only interface intended for caller implementation. | P0 | M2 | A |
| IR-LYT-003 | Layout-dependent text APIs on document-core types MUST be extension members in `PowerSharp.Rendering` (IR-TXT-003). | P0 | M2 | A |
| IR-LYT-004 | Low-level shaping and table APIs MUST carry `[EditorBrowsable(EditorBrowsableState.Advanced)]`. | P1 | M2 | A |
| IR-LYT-005 | `FontOptions`, `FontSources`, `FontSubstitutionRule`, `FontFallbackRule` and `FontSubstitutionCondition` MUST be declared in the `PowerSharp.Primitives` assembly, namespace `PowerSharp.Primitives.Fonts`, and MUST NOT depend on any type of `PowerSharp.Text`, so that `LoadOptions`, `SaveOptions` and `CreateOptions` in the document core can carry them without referencing `PowerSharp.Text`. | P0 | M1 | A |

## 5. Serialization mapping

This chapter owns the PPTX mapping of embedded fonts and kinsoku settings; text properties are mapped by [11] and theme fonts by [08].

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-LYT-001 | `p:presentation/p:embeddedFontLst` (`CT_EmbeddedFontList`) MUST map to `PresentationFonts.EmbeddedFonts`, one entry per `p:embeddedFont`, in document order. | P0 | M1 | R |
| SR-LYT-002 | `p:embeddedFont/p:font` (`CT_TextFont`) MUST map to the entry's typeface, PANOSE, pitch family and character set with the byte rules of SR-TXT-099. | P0 | M1 | R |
| SR-LYT-003 | `p:regular`, `p:bold`, `p:italic` and `p:boldItalic` (`@r:id`) MUST map to the entry's style data through relationships of type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/font`. | P0 | M1 | R |
| SR-LYT-004 | Readers MUST accept font parts with content types `application/x-fontdata`, `application/x-font-ttf`, `application/x-font-otf`, `font/ttf`, `font/otf`, `font/sfnt` and `application/vnd.openxmlformats-officedocument.obfuscatedFont`; writers MUST use `application/x-fontdata`. | P0 | M1 | R |
| SR-LYT-005 | The font data format MUST be detected from content, not the content type: EOT (magic 0x504C at offset 34), sfnt signatures, `wOFF`, `wOF2`, or obfuscated data (obfuscated content type and a GUID-shaped part name); undecodable data MUST be preserved, not used, and reported with PS1206. | P0 | M3 | U |
| SR-LYT-006 | New font parts MUST be named `/ppt/fonts/font{N}.fntdata` with *N* starting at 1 in order of first reference, skipping names already used. | P0 | M3 | R |
| SR-LYT-007 | Unchanged embedded font parts MUST be copied byte for byte. | P0 | M1 | R |
| SR-LYT-008 | Fonts added or re-subset by PowerSharp MUST be written as uncompressed EOT (FR-LYT-356) with `TTEMBED_SUBSET` set when subset. PowerPoint 16.0 does not draw with embedded fonts that have CFF outlines, although it opens the deck and lists the font (measured, docs/research/embedded-fonts-checks.md); they are embedded as they are. | P0 | M3 | R |
| SR-LYT-009 | `p:presentation@embedTrueTypeFonts` (default false) MUST map to `PresentationFonts.EmbedTrueTypeFonts`, and `@saveSubsetFonts` (default false) to `EmbedScope` (`UsedCharacters` when true). | P0 | M1 | R |
| SR-LYT-010 | `p:presentation/p:kinsoku` (`CT_Kinsoku`: `@lang`, required `@invalStChars`, required `@invalEndChars`) MUST map to `Presentation.TextSettings.Kinsoku` entries and be passed to layout. | P1 | M1 | R |
| SR-LYT-011 | An embedded-font entry whose parts are missing MUST be preserved and reported with PS1206. | P1 | M1 | R |
| SR-LYT-012 | The presentation-part writer of [21] MUST place `p:embeddedFontLst` and `p:kinsoku` at their `CT_Presentation` sequence positions. | P0 | M1 | C |
| SR-LYT-013 | Theme `a:font@script`/`@typeface` entries of `a:majorFont` and `a:minorFont` ([08]) MUST be exposed to resolution as the theme script map. | P0 | M2 | U |
| SR-LYT-014 | Written EOT headers MUST carry: family, style, version and full names from name IDs 1, 2, 5 and 4; PANOSE, weight, italic flag, `fsType`, Unicode and code-page ranges from `OS/2`; `CheckSumAdjustment` from `head`; charset 1; empty root string; EUDC code page 0. | P0 | M3 | U |
| SR-LYT-015 | The ODTTF key MUST be the GUID in the part name with its 16 bytes taken in the reversed order ECMA-388 defines; [28] places the parts. | P1 | M3 | U |
| SR-LYT-016 | Relationship IDs and part order for embedded fonts MUST be deterministic (C8). | P0 | M3 | R |

## 6. Behaviour and algorithms

### 6.1 Font file parsing

#### 6.1.1 Bounds

Every read goes through a bounds-checked reader over the table's span. An out-of-range offset or count invalidates that table only (PS1202): a broken `GPOS` means no positioning, a broken `kern` no kerning, a broken glyph an empty outline. A broken `head`, `maxp`, `cmap` or outline table makes the face unusable (PS1201).

#### 6.1.2 `cmap` subtable preference

1. Platform 3 encoding 10, then platform 0 encodings 6 and 4 (full repertoire, formats 12 and 13).
2. Platform 3 encoding 1, then platform 0 encodings 3, 1 and 0 (BMP, format 4).
3. Platform 3 encoding 0 (symbol fonts, FR-LYT-011).
4. Platform 1 encoding 0 (Mac Roman via a generated mapping table).
5. Format 13 subtables only when nothing else maps the code point. Variation sequences come from the platform 0 encoding 5 subtable (format 14).

#### 6.1.3 Names and metrics

Names prefer platform 3 language 0x0409, then any platform 3 language, then platform 0, then platform 1. `FontMetrics` takes x-height and cap height from `OS/2` version 2 or later, otherwise from the bounds of the glyphs for `x` and `H`; strikeout metrics from `OS/2`, otherwise half the x-height and the underline thickness.

### 6.2 System font folders

| OS | Folders scanned (FR-LYT-041) |
|---|---|
| Windows | `Environment.GetFolderPath(SpecialFolder.Fonts)`, `%LOCALAPPDATA%\Microsoft\Windows\Fonts` |
| macOS | `/System/Library/Fonts`, `/System/Library/Fonts/Supplemental`, `/Library/Fonts`, `~/Library/Fonts`; downloadable asset folders under `/System/Library/AssetsV2` are P2 |
| Linux and other Unix | `$XDG_DATA_HOME/fonts` (default `~/.local/share/fonts`), `<dir>/fonts` for each `$XDG_DATA_DIRS` entry (default `/usr/local/share/fonts`, `/usr/share/fonts`), `~/.fonts`, fontconfig `<dir>` entries (FR-LYT-042) |
| Android | `/system/fonts`, `/product/fonts` |
| iOS, tvOS | none (callers supply fonts); Mac Catalyst uses the macOS folders that are readable |
| browser-wasm, wasi-wasm | none |

This is the only OS-dependent branch in `PowerSharp.Text` (02 §3).

### 6.3 Unicode data generation

`tools/UnicodeGen` (a C# file-based app) reads UCD files from `eng/unicode/<version>/`, pinned by SHA-256 in `eng/unicode/versions.json`, and an MSBuild target regenerates `src/PowerSharp.Text/Unicode/Generated/` and `src/PowerSharp.Primitives/Unicode/Generated/` when inputs change. CI fails if regeneration changes committed output. Tables are multi-stage tries of packed values (properties read together share one value per code point); the generator tries two- and three-stage layouts and keeps the smallest, within the NFR-LYT-011 budget. Data is emitted as C# span literals, not resources (T12.07.02 measured three-stage at 166 KB against 424 KB for a two-stage `codePoint >> 7` layout).

| Set | Properties |
|---|---|
| Full (`PowerSharp.Text`) | General_Category, Bidi_Class, Bidi_Paired_Bracket and type, Bidi_Mirroring_Glyph, Line_Break, East_Asian_Width, Script, Script_Extensions, Grapheme_Cluster_Break, Word_Break, Indic_Conjunct_Break, Extended_Pictographic, Emoji, Emoji_Presentation, Emoji_Modifier, Emoji_Modifier_Base, Emoji_Component, Regional_Indicator, Vertical_Orientation, Joining_Type, Joining_Group, Canonical_Combining_Class, canonical and compatibility decompositions, composition exclusions, Indic_Syllabic_Category, Indic_Positional_Category, derived USE categories, Default_Ignorable_Code_Point, full and special case mappings, Hangul_Syllable_Type, emoji ZWJ sequence list |
| Core subset (`PowerSharp.Primitives`) | General_Category, Script, East_Asian_Width, Default_Ignorable_Code_Point and the font-slot classifier of section 6.4.2, used by the document core for whole-word search, language lint and used-font computation |

### 6.4 Font resolution

#### 6.4.1 Steps

For each paragraph, after itemization by slot:

1. Classify each character into a slot (section 6.4.2).
2. Take the slot's effective typeface from [11] (`ResolvedTextFont`). If it came from a theme reference and is empty, resolve it from the theme script map (section 6.4.3).
3. If still empty, use the slot's default font (`FontOptions`).
4. Apply caller `Always` rules whose source equals the typeface (case-insensitive).
5. Look up the family: document fonts first unless `PreferInstalledOverDocument`, then memory fonts, caller files and folders, system fonts.
6. If missing: caller `WhenMissing` rules in order, then the built-in table (section 6.6), then the slot default. Record the substitution.
7. Select the face by style (section 6.5), synthesizing missing bold or italic.
8. Check coverage per grapheme cluster and apply fallback (section 6.7) to clusters the face cannot render.
9. Record every change as `FontSubstitutionInfo`.

#### 6.4.2 Font slot classification

1. U+F000–U+F0FF: the symbol slot when the run has an effective `a:sym` typeface, otherwise the Latin slot.
2. Characters whose Script is Han, Hiragana, Katakana, Hangul, Bopomofo or Yi, and Common characters in the blocks CJK Symbols and Punctuation, Halfwidth and Fullwidth Forms, Enclosed CJK Letters and Months, CJK Compatibility, CJK Compatibility Forms, Vertical Forms, Small Form Variants, Kanbun, CJK Strokes, Ideographic Description Characters, Enclosed Ideographic Supplement and Ideographic Symbols and Punctuation: East Asian slot.
3. Characters whose Script is Arabic, Hebrew, Syriac, Thaana, N'Ko, Samaritan, Mandaic, Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam, Sinhala, Thai, Lao, Tibetan, Myanmar or Khmer: complex-script slot.
4. Other characters with a strong script: Latin slot.
5. Common and Inherited characters take the slot of the nearest preceding strong character in the same run, else the following one. In a run without strong characters the slot follows the run language: East Asian for `ja`, `zh`, `ko`; complex script for `ar`, `fa`, `ur`, `ps`, `he`, `yi`, `syr`, `dv`, `th`, `lo`, `km`, `my`, `bo`, `hi`, `mr`, `ne`, `sa`, `bn`, `as`, `pa`, `gu`, `or`, `ta`, `te`, `kn`, `ml`, `si`; Latin otherwise.
6. When the run language (or `altLang`) is `ja`, `zh` or `ko`, Common characters with East_Asian_Width A, F or W use the East Asian slot even next to Latin text.

#### 6.4.3 Theme script map

The map contains the `a:font@script` entries of the major or minor theme font collection that the reference names (`+mj-*` or `+mn-*`).

- East Asian slot: script from the run language (`ja` → `Jpan`, `ko` → `Hang`, `zh` with script `Hant` or region TW, HK, MO → `Hant`, other `zh` → `Hans`), else from `altLang` the same way, else from the cluster's script (Hiragana and Katakana → `Jpan`, Hangul → `Hang`, Bopomofo → `Hant`, Han → `FontOptions.DefaultHanScript`, Yi → `Yiii`).
- Complex-script slot: the ISO 15924 code of the cluster's script (`Arab`, `Hebr`, `Thai`, `Deva`, `Beng`, `Guru`, `Gujr`, `Orya`, `Taml`, `Telu`, `Knda`, `Mlym`, `Sinh`, `Laoo`, `Khmr`, `Mymr`, `Tibt`, `Syrc`, `Thaa`, `Nkoo`), with language `ug` → `Uigh`.
- Latin slot: `Viet` when the run language is `vi`; otherwise the cluster's script code when the map has an entry for it (for example `Geor`, `Armn`, `Ethi`, `Cher`), else the collection's Latin typeface.
- No entry: the slot default.

### 6.5 Family and style matching

1. Candidates: faces whose name ID 1 (GDI family) equals the typeface; else name ID 16; else name ID 21; else a face whose name ID 4 or 6 equals it exactly.
2. Candidates from name ID 1: choose the face whose bold and italic flags (`fsSelection`, else `macStyle`) equal the request. For bold italic without such a face, take the bold or the italic face whose weight is closer to 700, synthesizing the missing style; otherwise take the regular face and synthesize.
3. Candidates from name IDs 16, 21, 4 or 6: apply the CSS Fonts Level 4 §5.2 matching steps with weight 700 or 400, style italic or normal and stretch normal; synthesize bold when the chosen weight is below 600 and italic when the chosen face is upright.
4. Variable faces: set axes per FR-LYT-331 instead of synthesizing.
5. Ties: document fonts, then memory fonts, then caller files and folders, then system folders, each in ordinal path order, then face index.

### 6.6 Built-in substitutions

Used only when the requested family is missing. Metric-compatible substitutes keep PowerPoint's line breaks; the others only keep the text readable.

| Requested | Substitutes, in order |
|---|---|
| Calibri, Calibri Light | Carlito |
| Cambria | Caladea |
| Arial | Liberation Sans, Arimo, Helvetica |
| Arial Narrow | Liberation Sans Narrow |
| Helvetica | Liberation Sans, Arimo, Arial |
| Times New Roman | Liberation Serif, Tinos, Times |
| Times | Liberation Serif, Tinos, Times New Roman |
| Courier New | Liberation Mono, Cousine, Courier |
| Courier | Liberation Mono, Cousine, Courier New |
| Georgia | Gelasio |
| Segoe UI | Selawik |
| Symbol, Wingdings, Wingdings 2, Wingdings 3, Webdings | Character remapping of FR-LYT-072, then fallback |

### 6.7 Built-in fallback chains

| Script or kind | Families, in order |
|---|---|
| Latin, Greek, Cyrillic | Segoe UI, Arial, Helvetica, Liberation Sans, DejaVu Sans, Noto Sans |
| Arabic | Segoe UI, Arial, Tahoma, Geeza Pro, Noto Naskh Arabic, Noto Sans Arabic, DejaVu Sans |
| Hebrew | Segoe UI, Arial, Arial Hebrew, Noto Sans Hebrew, DejaVu Sans |
| Thai, Lao | Leelawadee UI, Tahoma, Thonburi, Noto Sans Thai, Noto Sans Lao |
| Indic scripts | Nirmala UI, Kohinoor Devanagari, Noto Sans (script name), for example Noto Sans Devanagari |
| Japanese | Yu Gothic UI, Yu Gothic, Meiryo, MS Gothic, Hiragino Sans, Hiragino Kaku Gothic ProN, Noto Sans CJK JP, Noto Sans JP |
| Simplified Chinese | Microsoft YaHei, SimSun, PingFang SC, Noto Sans CJK SC, Noto Sans SC |
| Traditional Chinese | Microsoft JhengHei, PMingLiU, PingFang TC, Noto Sans CJK TC, Noto Sans TC |
| Korean | Malgun Gothic, Gulim, Apple SD Gothic Neo, Noto Sans CJK KR, Noto Sans KR |
| Emoji | Segoe UI Emoji, Apple Color Emoji, Noto Color Emoji, Twemoji Mozilla |
| Symbols | Segoe UI Symbol, Apple Symbols, Noto Sans Symbols 2, Noto Sans Symbols, DejaVu Sans |
| Mathematical symbols | Cambria Math, STIX Two Math, Noto Sans Math |
| Anything else | Any indexed face covering the cluster, in ordinal family-name order |

The Han, Hiragana and Katakana chains are ordered by the run language (`ja` first Japanese, `zh-Hant` Traditional, other `zh` Simplified, `ko` Korean); without a CJK language they follow `DefaultHanScript`.

### 6.8 Bidi details

- The bidi paragraph is the DrawingML paragraph. A line break item enters the bidi text as U+2028 (white space, not a paragraph separator); a tab as U+0009 (segment separator); fields' text as itself; inline objects and preserved items as U+FFFC.
- Bullets and automatic-number labels are not part of the paragraph's bidi text; a label is resolved as its own bidi paragraph with the paragraph's direction.
- Mirroring: a character is replaced by its Bidi_Mirroring_Glyph when the face maps that; only the other characters of an odd level get the feature `rtlm`.

### 6.9 Line-breaking tailoring

#### 6.9.1 Base classes

`LayoutCompatibility.PowerPoint` (the default) breaks where PowerPoint 16.0 build 20625 was measured to break (T12.05.03):

- Outside East Asian text a line breaks only after spaces, U+002D, U+2013, U+2014 and a soft hyphen, also between digits (`10-|20`), and before a tab. It does not break after `/`, `?`, `!`, `|`, `…` or U+200B.
- Hangul breaks at spaces only, not between syllables.
- CJ resolves to NS: small kana and `ー` never start a line.
- Characters that were not measured follow their UAX #14 class.

`LayoutCompatibility.Typographic` uses the UAX #14 classes with the default resolution of AI, SG and XX to AL, and CJ to ID ("normal" line breaking). SA characters (Thai, Lao, Khmer, Myanmar and the other SA scripts) are segmented with a dictionary-based word segmenter (FR-LYT-116); where the dictionary gives no boundary inside a long sequence, breaks fall back to grapheme boundaries.

#### 6.9.2 Kinsoku

When `p:kinsoku` has an entry whose `lang` matches the run language (by primary language subtag), characters in `invalStChars` are given class CL (no break before them) and characters in `invalEndChars` class OP (no break after them) for text in that language. Without an entry the defaults are UAX #14 behaviour, which already forbids breaks before closing punctuation, iteration marks and small kana conditions defined by the CJ resolution above.

#### 6.9.3 `eaLnBrk` and `latinLnBrk`

- `eaLnBrk = false`: only the rules about the first and last characters of a line are off; lines still break between ideographs, as in PowerPoint. With `LayoutCompatibility.Typographic`: remove break opportunities between two ID-class characters and between ID characters and adjacent AL, HL or NU characters, so East Asian text breaks only at spaces and explicit opportunities.
- `latinLnBrk = true`: add a break opportunity between any two grapheme clusters inside AL, HL and NU sequences, and inside Hangul words, except before CM and ZWJ and inside emoji sequences.

#### 6.9.4 Hanging punctuation

With `hangingPunct`, U+3001, U+3002, U+FF0C, U+FF0E, U+002C and U+002E may hang up to one em beyond the end of the line when moving them would otherwise break the line before the preceding character. One mark hangs at most, and only after an East Asian character or in Japanese text, as in PowerPoint (Chinese and Korean text is assumed to be the same).

#### 6.9.5 Other characters

U+00AD (soft hyphen) is a break opportunity that renders a hyphen-minus when the line breaks there; U+00A0, U+2011, U+202F and U+2060 never break; U+200B is a break opportunity of zero width with `LayoutCompatibility.Typographic` only; a line breaks before a tab, not after it.

### 6.10 Shaping pipeline

#### 6.10.1 Stages

1. **Normalize** (shaper-dependent): decompose each cluster to NFD, then recompose to the longest sequence the font maps, so precomposed or decomposed glyphs are used as available.
2. **Map** code points to glyphs with `cmap`, using format 14 for variation sequences; unmapped code points map to glyph 0 and mark the cluster for fallback (handled before shaping by section 6.4).
3. **Mirror** characters at odd bidi levels (section 6.8).
4. **Preprocess** with the script shaper: Arabic joining forms, Indic and USE syllable analysis and reordering, Hangul composition, Thai SARA AM decomposition.
5. **Substitute**: apply GSUB features by stage (section 6.10.3); within one stage lookups run in lookup-list order with each lookup's flags.
6. **Position**: start from `hmtx` (or `vmtx`) advances, apply GPOS features, the legacy `kern` table when GPOS has no `kern`, fallback mark positioning, and zero the advance of glyphs whose GDEF class is mark: after positioning by default and for Arabic, Hebrew, Thai and Lao; before positioning for Myanmar and USE; never for Indic, Khmer and Hangul, whose fonts class spacing vowel signs as marks.
7. **Finish**: hide default-ignorable code points (zero-advance invisible glyph), merge clusters to grapheme boundaries, compute `UnsafeToBreak` flags.

#### 6.10.2 Shaper selection

| Shaper | Scripts |
|---|---|
| Arabic | Arabic, Syriac, N'Ko, Mongolian, Mandaic, Manichaean, Psalter Pahlavi, Adlam, Hanifi Rohingya, Sogdian, Old Uyghur, Chorasmian |
| Hebrew | Hebrew |
| Indic | Devanagari, Bengali, Gurmukhi, Gujarati, Oriya, Tamil, Telugu, Kannada, Malayalam |
| Khmer | Khmer |
| Myanmar | Myanmar |
| USE | Every script the USE specification lists |
| Hangul | Hangul |
| Thai | Thai, Lao |
| Default | All other scripts |

#### 6.10.3 Default features

| Shaper | Features in stage order |
|---|---|
| All horizontal | `ccmp`, `locl`, then shaper features, then `rlig`, `rclt`, `calt`, `clig`, `liga`; positioning `kern`, `mark`, `mkmk`, `curs`, `dist` |
| All vertical | as horizontal plus `vert` and `vrt2` in the substitution stage; `vkrn` and `vpal` P2 |
| Arabic | `isol`, `fina`, `fin2`, `fin3`, `medi`, `med2`, `init`, `rlig`, `calt`, `mset` (`stch` P2) |
| Indic | `nukt`, `akhn`, `rphf`, `rkrf`, `pref`, `blwf`, `abvf`, `half`, `pstf`, `vatu`, `cjct`, then `init`, `pres`, `abvs`, `blws`, `psts`, `haln` |
| Khmer | `pref`, `blwf`, `abvf`, `pstf`, `cfar`, then `pres`, `abvs`, `blws`, `psts` |
| Myanmar | `rphf`, `pref`, `blwf`, `pstf`, then `pres`, `abvs`, `blws`, `psts` |
| USE | `rphf`, `pref`, `rkrf`, `abvf`, `blwf`, `half`, `pstf`, `vatu`, `cjct`, `isol`, `init`, `medi`, `fina`, `abvs`, `blws`, `haln`, `pres`, `psts` |
| Hangul | `ljmo`, `vjmo`, `tjmo` |

`liga` and `clig` follow FR-LYT-148; `kern` follows the run's kerning threshold; `smcp` follows FR-LYT-152.

#### 6.10.4 Fallback mark positioning

When GPOS leaves a mark unpositioned, marks with canonical combining class 230 (and other above classes) are centred above the base glyph's bounds with a gap of 0.05 em, class 220 (and other below classes) centred below, classes 202 and 214–218 attached to the base's bottom or top edge, and stacked marks offset from the previous mark of the same side.

### 6.11 Paragraph layout

#### 6.11.1 Steps

1. Build the paragraph's logical text (runs, U+2028 for breaks, evaluated fields, U+FFFC for objects); apply the text transform hook if any.
2. Run bidi (section 6.8) and script itemization; classify slots; resolve faces; split items.
3. Apply caps; shape each item; apply character spacing.
4. Break lines (section 6.9) against the available width of each line (section 6.11.6); reshape at unsafe breaks.
5. Reorder each line visually (bidi L1–L4) and place tabs (section 6.11.5).
6. Compute line metrics (section 6.11.2), align and justify.
7. Place the bullet on the first line (section 6.11.7).
8. Stack lines and paragraphs with spacing (section 6.11.4) into columns (section 6.12.3).

#### 6.11.2 Line metrics

The size of a line is H₁ = 1.2 × the largest font size on it (after autofit scaling; superscript and subscript count with 2/3 of it, `SuperSubScale`, whatever the shift is, small capitals with the full size), whatever the fonts are. The ascent *A* and descent *D* of a face are the `OS/2` typographic ascender plus line gap and the typographic descender when `USE_TYPO_METRICS` is set, else `usWinAscent` and `usWinDescent`, else those of `hhea`. For each segment of size *s* they are scaled to share the single line: *A*′ = 1.2 · *s* · *A* / (*A* + *D*) and *D*′ = 1.2 · *s* · *D* / (*A* + *D*). With several segments the maxima of *A*′ and *D*′ are scaled again so that they sum to H₁. Measured in PowerPoint 16.0 build 20625 (T12.05.06).

- The line box height is *p* × H₁ for percentage spacing *p* (after `lnSpcReduction`) and *q* for point spacing *q*.
- The baseline lies at 0.75 × box − max(0, *D*′ − 0.25 × H₁) below the box top. When the box is at most H₁, or 0.25 × box < *D*′, it is at least box − *D*′ below it.
- The text ends at the last baseline + *D*′: extra spacing below the last baseline does not count for the content height.
- A line break, or a paragraph mark with properties of its own (`a:endParaRPr`), adds the proportions of its font at the size of the text before it (the size before the reduction of superscript and subscript, and reduced only when the mark itself is superscript or subscript). On a line without text its own size counts.
- `LayoutCompatibility.Typographic` uses H₁ = max *A* + max *D* of the fonts instead.
- Line boxes stack without gaps inside a paragraph.

#### 6.11.3 Character spacing

`spc` × (autofit font scale) is added to the advance of the last glyph of every grapheme cluster of the run, including the last cluster of the run, and is not added to hanging trailing white space at a line end.

#### 6.11.4 Space before and after

Points are used as they are (scaled by the autofit font scale). A percentage is a fraction of H₁ of the paragraph's first line (space before) or last line (space after), whatever the line spacing. Space after and the space before the next paragraph add up. The first paragraph's space before and the last paragraph's space after apply only with `spcFirstLastPara="1"` (measured, T12.05.06).

#### 6.11.5 Tabs

Tab positions are measured from the start edge of the text area (left for LTR, right for RTL paragraphs). The effective tab stops are followed by implicit stops at every multiple of `defTabSz` beyond the last explicit stop. In a paragraph with a negative `indent`, `marL` is also a left stop, and the implicit stops begin after it. In a right-to-left paragraph explicit `l` and `r` stops exchange their meaning; implicit stops do not. A tab advances to the next stop after the current pen position: left stops start the following text there, right stops end it there, center stops center it, decimal stops align the decimal separator of the run language there (in German "1.234,5" the comma); the "following text" extends to the next tab or line end. A right, center or decimal stop beyond the end of the line ends the following text at the end of the line. A center or decimal stop inside the line whose text would pass the end of the line moves the text back so that it ends there; the text wraps only when it does not fit behind the tab. A left stop beyond the line puts the text before the tab, the tab and the text after it on three lines (calibration `TabBeyondLine`).

#### 6.11.6 Indents

The first line starts at `marL` + `indent` and later lines at `marL`, both from the start edge, and every line ends `marR` before the end edge. `indent` may be negative (hanging); a start position below zero is clamped to zero.

#### 6.11.7 Bullets

- Size: follows text → the first run's size; percent → percent × the first run's size; points → the value; each scaled by the autofit font scale.
- Character bullets are shaped with the bullet face (resolved per FR-LYT-071) and coloured with the bullet colour key. Picture bullets are inline images whose height is 11/16 of the bullet size and whose width keeps the image aspect ratio, aligned per calibration `PictureBulletAlignment` (proposed: bottom on the baseline).
- The bullet starts at `marL` + min(`indent`, 0), at least 0. The text of the first line starts at the later of `marL` + max(`indent`, 0) and the end of the bullet (calibration `BulletOverlapRule`). On a line that alignment moves, the bullet moves with the text and keeps its distance to it, also in right-to-left paragraphs (measured in PowerPoint 16.0 build 20625).
- In RTL paragraphs the bullet is on the right; bullets never take part in justification and never wrap.

#### 6.11.8 Alignment and justification

- `l`, `ctr`, `r`: the content without the white space at its end is placed in the available width, also on the last line. Left and right are absolute in right-to-left paragraphs.
- `just`: every line but the last is widened, including lines that end with a line break. A last line at whose end punctuation hangs is widened too. There is a gap after U+0020 and U+00A0, and before and after East Asian characters (U+3000 is one of them). First each space grows to at most 0.5 em, by need when the extra space is too small; the rest is shared equally by all gaps. After a tab only the text behind the last tab is widened.
- `dist`: every line, with gaps between all clusters and the same first step. Letters of complex scripts stay together. A last line without a gap is centred.
- `thaiDist`: the same lines as `just`. A line with letters of complex scripts shares the space equally between letters and spaces; other lines widen spaces only.
- `justLow`: as `just`, but only spaces are widened, and lines with Thai or Hebrew text stay as they are. Kashida insertion for Arabic (`justLow` and `thaiDist`) is P2; until then spaces are widened.
- Punctuation that hangs stands wholly behind the end of a justified line. In other lines the text keeps its start.

The rules were measured in PowerPoint 16.0 build 20625 (T12.05.07). `LayoutCompatibility.Typographic` leaves lines before a line break as they are and treats `justLow` like `just`.

#### 6.11.9 Mixed sizes on one line

With `fontAlgn` `auto` or `base`, segments share the roman baseline. With `t`, tops align; with `ctr`, middles align; with `b`, the middles of the descents align, not the bottoms. PowerPoint does not use `BASE` tables; `LayoutCompatibility.Typographic` moves the baselines of scripts to the roman baseline with them.

### 6.12 Text box layout

#### 6.12.1 Anchoring

The area is the text rectangle without the insets; insets that leave nothing give an area without extent in the middle between them. With content height H꜀ (line boxes plus paragraph spacing) and area height Hₐ: top places the block at the area top; middle at (Hₐ − H꜀) / 2; bottom at Hₐ − H꜀; negative values mean overflow above. `just` and `dist` anchor at the bottom (calibration `AnchorJustDist`). With `anchorCtr` the lines are aligned in a column as wide as the widest line with the margins of its paragraph, without the white space at its end, and this column is centred in the area; it can reach out on both sides. Justified lines fill the area. `anchorCtr` has no effect with several columns. Measured in PowerPoint 16.0 build 20625 (T12.09.01).

#### 6.12.2 Overflow

Measured in PowerPoint 16.0 build 20625 (T12.09.02):

- `overflow` keeps all lines.
- `clip` and `ellipsis` drop the first line whose text ends below the area, and all lines after it. The first line of the body always stays. The rest is anchored with its own height, in which the space after the last visible line counts. What still reaches out is clipped to the text rectangle before the insets (calibration `ClipRectangle`), across the lines only.
- `ellipsis` puts U+2026 behind the last visible line, in the style of the first hidden text and without the white space before it. When it does not fit, the line is cut at its last break opportunity that leaves room, else between two grapheme clusters; when not even one cluster and the ellipsis fit, there is none. The line keeps its alignment but is not justified. An empty last line shows the ellipsis alone. The style of an empty hidden paragraph is that of its paragraph mark (assumed).
- `horzOverflow="clip"` clips to the text rectangle before the insets along the lines, with and without wrapping.
- In vertical text "across" and "along" are the axes of the frame.

#### 6.12.3 Columns

Column width = (area width − (`numCol` − 1) × `spcCol`) / `numCol`; when that is negative, columns have no width and are spread over the area. Lines fill the first column top to bottom, then the next; a paragraph continues across columns. A column starts without the space before its first line, and the space after its last line does not count for its height. `rtlCol` orders columns from right to left. Lines always wrap, also with `wrap="none"`. The tallest column is anchored and the others start at the same height (calibration `ColumnAnchoring`).

When the lines do not fit, the columns are as high as they have to be for all lines to have a place, which balances them; every column then overflows alike. With `clip` and `ellipsis` nothing is balanced: the columns are filled to the height of the area and the other lines are hidden. Measured in PowerPoint 16.0 build 20625 (T12.09.03).

#### 6.12.4 Vertical text

| `vert` | Frame |
|---|---|
| `horz` | Normal horizontal layout |
| `vert` | Lay out horizontally in a frame with width and height swapped, then rotate 90° clockwise (the first line ends up on the right) |
| `vert270` | As `vert`, rotated 270° (the first line on the left, text reading bottom to top) |
| `eaVert` | Lines run top to bottom and stack right to left; characters with Vertical_Orientation U or Tu stand upright (with `vert`/`vrt2` alternates), others rotate 90° clockwise |
| `mongolianVert` | As `eaVert` but lines stack left to right. The space before a paragraph is at the right of its first line and the space after it at the left of its last line (measured) |
| `wordArtVert` | Every grapheme cluster stands upright in a cell of its own, stacked top to bottom, with the glyphs of horizontal text; lines stack left to right, with the spaces of `mongolianVert` |
| `wordArtVertRtl` | As `wordArtVert` with lines stacking right to left |

The first line is at the side that the anchor `t` names; insets stay on their sides of the shape. Vertical advances come from `vmtx` (or the FR-LYT-016 fallback).

A cell of `wordArtVert` and `wordArtVertRtl` is 7/6 × (*A* + *D*) of its font high (calibration `StackedCellHeight`; *A* and *D* as in section 6.11.2), its baseline is *D* above its lower end, and the glyph is centred by its advance. Spaces have cells too, and words wrap. The line is as wide as its highest cell, with the font of the paragraph mark, and all characters stand on its centre. Punctuation with a vertical alternate (Vertical_Orientation Tu or Tr) has that glyph and its vertical advance instead of a cell (T24.03.06). Measured in PowerPoint 16.0 build 20625 (T12.09.04).

In `eaVert` and `mongolianVert` every run stands on the centre line of the column: upright glyphs by half of their advance, and runs that lie on their side by the middle of the *A* and *D* of their own font, not on a common baseline (measured in PowerPoint 16.0 build 20625, T24.03.06). `LayoutCompatibility.Typographic` keeps the common baseline. `PositionedGlyphRun.HasVerticalMetrics` tells whether the origins of an upright run are vertical origins or baseline origins.

#### 6.12.5 Rotation and upright

`rot` rotates the text frame about the text rectangle's centre in addition to the shape rotation; width and height are not exchanged. With `upright`, the text frame is counter-rotated by the shape rotation so text stays horizontal on the page, and `rot` still applies; the text rectangle keeps its centre, and when the shape rotation is from 45° up to 135° or from 225° up to 315° its width and height are exchanged before the insets are taken off. Measured in PowerPoint 16.0 build 20625 (T12.09.05). The resulting matrix is `FrameTransform`.

### 6.13 Autofit

#### 6.13.1 Normal autofit search

Step tables (calibration `AutofitSteps`, proposed from values PowerPoint writes): font scales 100, 92.5, 85, 77.5, 70, 62.5, 55, 47.5, 40, 32.5 and 25 %; line-spacing reductions 0, 10 and 20 %.

1. If the text fits at (100 %, 0 %), the result is `<a:normAutofit/>`.
2. Otherwise try, for each font scale in descending order, each reduction in ascending order, skipping (100 %, 0 %); the first pair at which the content height fits the area height (with a tolerance of 0.01 pt) is the result.
3. If nothing fits, the result is the last pair (25 %, 20 %) and PS1214 is reported.

Only height is fitted. Each trial reuses shaping results; only line breaking and metrics are recomputed. The steps and their order are proposed, not measured: PowerPoint computes them only for a presentation with a window.

#### 6.13.2 Applying a scale

Run sizes and bullet sizes are multiplied by the font scale and rounded to whole points, half a point up and at least 1 pt (calibration `AutofitSizeRounding`); at 100 % nothing is rounded. The sizes of superscript, subscript and percentage bullets follow from the rounded size (for bullets this is assumed). Percentage line spacing is reduced by the reduction (90 % − 20 % = 70 %) to at least 1 %. Point line spacing, the space before and after paragraphs, character spacing, indents, tabs and insets do not change (calibration `AutofitScalesSpacing`); percentages of the space before and after refer to the scaled line and are not reduced. Measured in PowerPoint 16.0 build 20625 (T12.10.01).

#### 6.13.3 Shape autofit

The new text-rectangle height is the content height plus top and bottom insets; with `wrap="none"` the width is the widest line with the margins of its paragraph plus left and right insets. The text of columns is balanced first. For vertical text the roles of width and height swap.

The fit service converts the text-rectangle size to the shape's `a:xfrm` extents through the geometry's text-rectangle formula ([09]): the extent is the required size times the smallest factor 1 + *k* × 5/512 (*k* from 1 to 512) at which the text rectangle is large enough, so that a plain rectangle gets 1.0098 times the size its text needs. Extents are rounded to whole EMU.

An unrotated shape keeps the edge named by the anchor (top, bottom, or the centre for middle; for vertical text the side of the first line for `t`), and with `wrap="none"` the edge named by the alignment of the first paragraph (left, right, else the centre; calibration `ShapeAutofitFixedEdge`). A rotated shape keeps its centre in both directions. Measured in PowerPoint 16.0 build 20625 (T12.10.03).

#### 6.13.4 When fits are recomputed

| Situation | `normAutofit` | `spAutoFit` |
|---|---|---|
| Rendering an unchanged body | Use declared values | Use stored geometry |
| Rendering a layout-dirty body with `RecomputeDirtyAutofit` | Compute for display only | Compute height for display only |
| Saving with `ITextFitService`, body layout-dirty or `RecomputeAutofit = Always` | Write new values | Write new extents |
| Saving without the service | Keep values, PS1110 ([11]) | Keep extents, PS1110 |
| `RecomputeAutofit()` or `setAutofit` with `recompute` | Write new values | Write new extents |

### 6.14 Text warp

The steps are measured in PowerPoint 16.0 build 20625 (T24.03.08). Insets, the anchor and the text direction have no effect on text between paths.

1. Lay out the text unwarped in the text area without clipping and take the ink bounds: those of all painted outlines (glyphs, bullets, highlights, underlines) without their strokes.
2. Evaluate the preset's paths for the text rectangle and the adjustments, flatten them (tolerance 0.02 pt) and parameterize each by normalized arc length *t* ∈ [0, 1] (calibration `WarpParameterization`).
3. Map the outlines:
   - Two, four or six paths are pairs P (top) and Q (bottom). The lines are dealt to the pairs in order, the first pairs getting one more when they do not divide evenly. A point maps to P(*u*) + *v* × (Q(*u*) − P(*u*)), with *u* and *v* counted in the ink bounds of the lines of its pair. All pairs share the vertical scale of the highest block, and lower blocks are centred; they also share one horizontal scale, the smallest quotient of the mean path length and the ink width of a pair, and each block is aligned like its first paragraph.
   - One or three paths: the text follows the path and keeps its size, unless it is longer than the path and shrinks. The path runs through the box of the line at 0.65 of its height from the top (0.648 to 0.652 in eight fonts). The last line stands on the path of `textArchUp`, `textCircle` and the upper path of `textButton`, the first line on that of `textArchDown` and its lower path, and the centre of the block on the middle path when it has two lines or more. A glyph is not bent: it is turned about the middle of its advance. Underlines and highlights are bent, and go on straight before the middle of the first glyph and after that of the last.
4. Emit the mapped outlines as filled paths with the source text attached for `ActualText` (RR-LYT-005).

Because the ink bounds map onto the whole envelope, text between paths stretches to fill the shape, as in PowerPoint; that includes `textPlain`.

### 6.15 Decorations

#### 6.15.1 Underline styles

Thickness *t* = `post.underlineThickness` × *s* / upm (minimum 0.05 × *s* when the font gives 0); position from `post.underlinePosition` (top of the line, negative below the baseline). Dash patterns are multiples of *t*, start at the segment's start and use butt caps (round for dotted). Values are calibrated in S12.25.

| Style | Geometry |
|---|---|
| `sng` | One line |
| `dbl` | Two lines of *t*/2, the upper one *t* above the top of a single line and the lower one ending *t* below it |
| `heavy` | One line of 1.5*t* whose top lies *t* higher |
| `dotted`, `dottedHeavy` | Dots of length *t* and gap *t*; heavy ones are 1.5*t* high and start *t* higher |
| `dash`, `dashHeavy` | Dash 3*t*, gap 2*t* |
| `dashLong`, `dashLongHeavy` | Dash 7*t*, gap 4*t* |
| `dotDash`, `dotDashHeavy` | Dash 3*t*, gap 2*t*, dot *t*, gap 2*t* |
| `dotDotDash`, `dotDotDashHeavy` | Dash 3*t*, gap 2*t*, dot *t*, gap 2*t*, dot *t*, gap 2*t* |
| `wavy` | Triangular wave 2*t* high with a period of 4*t*, drawn as a hairline (one device pixel wide at every resolution; `TextDecoration.IsHairline`) |
| `wavyHeavy` | Triangular wave 1.5*t* high with a period of 3*t*, *t*/2 thick |
| `wavyDbl` | Two triangular waves *t* high with a period of 2*t*, one *t* above the other, as hairlines |
| `words` | `sng` drawn under non-white-space clusters only |

The values follow PowerPoint 16.0 build 20625 as measured in T12.12.01. PowerPoint gives contiguous underlined text one position and one thickness, the averages of its runs weighted by width, across sizes and styles, and the default does the same. `LayoutCompatibility.Typographic` gives each style and size its own decoration; there, adjacent segments with the same style key, size and baseline merge so that patterns continue.

In `eaVert`, `mongolianVert`, `wordArtVert` and `wordArtVertRtl` bodies PowerPoint 16.0 build 20625 draws underlines on the right side of the column: the near edge of a single line is half of *A* + *D* away from the centre line, for the smallest font height among the runs that lie on their side (or among all runs when none does), and the other styles keep their place relative to it. A strikethrough runs along the centre line in `eaVert` and `mongolianVert`; in the stacked modes every character has one of its own across the column, as wide as its advance. Not reproduced: a `dbl` underline is about 0.6*t* narrower there than in horizontal text, and in stacked text at 32 pt underlines lie 1.5 to 3 pt further out (T24.03.06).

#### 6.15.2 Highlight band

The highlight rectangle spans the run segment's advance; it ends at the descent of the line and is as high as the font, not as the line box, as measured in PowerPoint 16.0 build 20625 (T12.12.02). Adjacent highlighted segments with the same colour key merge. Where a line wraps, the highlight also covers the white space at the wrap, which hangs behind the end of the line, up to the edge of the shape; white space before a line break or the end of the paragraph is not highlighted, and underlines and strikethroughs never cover it (T11.24.01).

### 6.16 Measurement and explanation

Measurement results carry both frame-local coordinates (points, origin at the text rectangle's top-left before rotation) and slide coordinates (points and EMU after the shape and frame transforms). `ExplainTextLayout` returns:

```json
{ "ref": "slide:257/shape:4/text", "fits": false,
  "available": { "width": 612.0, "height": 120.0 }, "needed": { "height": 168.4 }, "firstOverflowParagraph": 3,
  "autofit": { "mode": "normal", "tried": [[100, 0], [100, 10], [100, 20], [92.5, 0]], "chosen": null, "reason": "notRecomputed" },
  "fonts": [ { "requested": "Calibri", "slot": "latin", "used": "Carlito", "reason": "BuiltIn", "refs": ["slide:257/shape:4/text/para:0/run:1"] } ],
  "lines": [ { "para": 0, "range": [0, 42], "break": "Opportunity", "width": 590.2, "baseline": 21.6 } ],
  "warnings": [ { "code": "PS1213", "ref": "slide:257/shape:4/text/para:2", "message": "emergency break inside a word" } ] }
```

`autofit.reason` is `declared` (the values of the file are used), `firstFit`, `minimumReached` or `notRecomputed`. A font whose style is made from another face has `synthetic` (`bold`, `italic`, `boldItalic`).

The explanation is deterministic and, with a token budget, keeps the summary fields and truncates `lines` first, then `warnings` and `fonts`; `omitted` then has the number of entries that were left out of each.

### 6.17 Colour and variable fonts in the display list

- `COLR` v0 layers become filled outlines of the layer glyphs with solid paints, in layer order.
- `COLR` v1 paint graphs become display-list sub-lists: `PaintGlyph` clips by the glyph outline (`PushClip`), solid and linear paints map to `SolidPaint` and `LinearGradientPaint`, two-circle radial gradients to `RadialGradientPaint`, transforms to `PushTransform`, and the W3C blend modes to layers with `BlendMode`. Sweep gradients map to `SweepGradientPaint` and the composite modes to layers with the operators of FR-DLS-047 and FR-DLS-048, except `SRC_IN` and `DEST_IN` with a side of one alpha (group opacity, a solid glyph), which are a clip and a layer opacity; a backend without them draws raster islands. A paint that is cyclic, too deep or damaged is left out (PS1202). A glyph without a clip box whose paint has no bounds is not used, and the next format of FR-LYT-338 is.
- Every colour glyph is one sub-list per page, drawn once per occurrence. An invisible glyph run (no fill, no stroke) with the characters of the run follows, so the text stays searchable in every output. A run with colour and ordinary glyphs is cut between clusters.
- When colour is used (`ColorGlyphMode.PowerPoint`; measured in PowerPoint 16.0 build 20625 on 2026-12-22): text with a solid fill and no outline has colour glyphs, whatever the colour and transparency of the fill, and they stay opaque, also with shadow, glow, reflection, rotation, vertical text, bold and italic. Text with no fill, a gradient, pattern, texture or picture fill, an outline or a warp, and every keycap sequence, shows the monochrome outlines with the paint of the text. Difference from PowerPoint: a glyph that has no monochrome outline, as all of Noto Color Emoji, keeps its colours there instead of leaving a gap, except for text without a fill and warped text.
- Variation instances are resolved before shaping; the glyph run references the face and instance coordinates so exporters can instantiate the font (FR-LYT-364).

### 6.18 Embedding formats and subsetting

#### 6.18.1 WOFF 2.0 decoding

1. Validate the header (signature `wOF2`, flavor, lengths) and read the table directory (flags byte, known-tag table, transform version, UIntBase128 lengths).
2. Decompress the single Brotli stream into a buffer of the declared total size (rejecting larger output).
3. Reconstruct transformed `glyf` and `loca` from the seven substreams (contour counts, point counts, flags, glyph triplets, composites, bounding-box bitmap and values, instructions), and transformed `hmtx` (left side bearings from glyph bounds).
4. Rebuild a standard sfnt (or collection), recomputing checksums.

#### 6.18.2 EOT and MicroType Express decoding

1. Read the EOT header, check `EOTSize` and `FontDataSize` against the data, read names and version-specific fields.
2. Take the font data block; if `TTEMBED_XORENCRYPTDATA`, XOR every byte with 0x50.
3. If `TTEMBED_TTCOMPRESSED`, decode MicroType Express: read the three block offsets, LZCOMP-decompress each block, rebuild the compact tables (glyph data from the triplet and push/code streams, `loca`, `cvt `) into a standard sfnt.
4. Parse the result as an sfnt; `TTEMBED_SUBSET` marks a subset (the face may lack glyphs).

#### 6.18.3 Subsetting

1. Collect glyphs: `.notdef`, `cmap` glyphs of the requested code points (including variation sequences), extra glyph IDs, composite components (transitively), and with `LayoutClosure` the GSUB closure (section 6.18.4).
2. Map old to new glyph IDs (identity with `RetainGlyphIds`).
3. Rebuild tables: outlines, metrics (`hmtx` with the shortest `numberOfHMetrics`), `cmap` (format 4 for the BMP, format 12 when needed, format 14 for kept variation sequences, (3,0) for symbol fonts), `post` (format 3, or 2 when glyph names are needed by PDF), `name` (keep or minimal), `OS/2` (update first and last character index), `head`, `maxp`, `vhea`/`vmtx`, and kept layout tables subset to the glyph set.
4. Write tables in tag order with 4-byte padding, recompute table checksums and `checkSumAdjustment`, and re-parse the result.

#### 6.18.4 Layout closure

Starting from the collected glyph set *G*, repeat until *G* stops growing: for every lookup reachable from a feature of the scripts and languages in use (or every feature when unknown), add the outputs of single, multiple, alternate and ligature substitutions whose inputs are all in *G*, and recurse through context lookups whose input sequences are in *G*.

#### 6.18.5 `fsType` policy

The least restrictive of legacy multiple bits applies (OpenType rule). Bitmap-only and no-subsetting bits combine with the usage bits.

| Permission | PPTX embedding | PDF, XPS | SVG, HTML |
|---|---|---|---|
| Installable (0) | Embed | Embed | Embed |
| Editable (8) | Embed | Embed | Embed |
| Preview and print (4) | Embed (viewers open it read-only) | Embed | Embed |
| Restricted (2) only | Do not embed, PS1205 | Do not embed, PS1205; the text keeps its glyphs through outlines only when the exporter's policy allows | Do not embed, PS1205 |
| No subsetting (0x100) | Embed the full font | Embed the full font | Embed the full font |
| Bitmap only (0x200) | Do not embed outlines, PS1205 | Exporter decides (raster text or substitute) | Do not embed, PS1205 |

#### 6.18.6 PPTX embedding procedure

At save with `IFontEmbeddingService` (`RenderingLayoutServices.Default`): for each embedded-font entry added or marked for re-subset, collect the characters used in that typeface across the deck (section 6.4 classification decides which slot uses the typeface), subset the original face for each available style (FR-LYT-394), encode EOT, write the parts (SR-LYT-006) and the entry. Without the service, existing entries are written verbatim and new entries are rejected with `FeatureNotSupportedException` naming `PowerSharp.Rendering`.

### 6.19 Caches and invalidation

| Cache | Key | Invalidated by |
|---|---|---|
| Face data | `FontFaceId` | `ClearCaches`, LRU |
| Hash of a font file | font file | a later write time of the file. It is kept with the index, because a face larger than the face cache is opened again and again |
| Glyph outlines | face, instance, glyph | `ClearCaches`, LRU |
| Shaping | text span, face, instance, script, language, direction, features | `ClearCaches`, LRU |
| Font resolution | typeface, style, slot, script, language, provider version | provider version change |
| Text layout | body version, effective-style hash, rectangle size, provider version, options hash | any of the key parts changing |

### 6.20 PowerPoint compatibility profile

`LayoutCompatibility.PowerPoint` is the default profile; `LayoutCompatibility.Typographic` relaxes PowerPoint emulation for outputs that will not be reopened in PowerPoint (P2).

### 6.21 Calibration constants

Each constant is measured in S12.25 on team-authored reference decks rendered by PowerPoint (D-010) and recorded in `src/PowerSharp.Text/Layout/Compatibility/PowerPoint.json` with the measurement report. Until measured, layout uses the proposed values.

| Constant | Proposed value | Measured by |
|---|---|---|
| `LineMetrics` | `NormalizedFontHeight`: section 6.11.2 (measured); in the profile `PowerPointCharts`, which only chart text uses, `FontAscentAndDescent`: ascent plus descent of the font (measured: 1.2207 em for Calibri); in the profile `PowerPointChartTitles`, which the titles of charts and axes use, `FontHeightAndLeading`: the same with the external leading of the font above each line (measured with Arial, whose leading is 0.033 em) | Line boxes and baselines of 32 fonts; heights of titles, legends and axis bands of charts |
| `SingleLineHeight` | 1.2 of the largest font size (measured) | Line boxes of 32 fonts |
| `BaselineFraction` | 0.75 of the line box (measured) | Percentage and exact line spacing |
| `LineEndMarkHasMetrics` | true (measured) | Breaks and paragraph marks in other fonts and sizes |
| `UseBaseTable` | false (measured) | Han text of Yu Gothic, MS Gothic and SimSun beside Latin text |
| `SpacePercentBase` | Single line height of the first or last line (measured; a rule, not a key of the file) | Space before and after in percent |
| `HonorSpaceFirstLastParagraph` | true (measured) | First-paragraph space before, last-paragraph space after |
| `LineBreakBehavior` | `PowerPoint`: section 6.9 (measured) | Text boxes of different widths |
| `Rules` | `PowerPoint`: tabs, indents, bullets and equal character heights as sections 6.11.5 to 6.11.7 say (measured) | T12.05.04, T12.05.05, T12.12.05 |
| `JustifyLinesBeforeBreaks` | true (measured) | Justified lines before a break |
| `JustifyLastLineWithHangingPunctuation` | true (measured) | Justified last lines |
| `JustifyLowLikeJustify` | false (measured) | `justLow` with ideographs |
| `JustifySpaceFill` | 0.5 em (measured) | Justified ideographs with spaces |
| `DistributeComplexScripts` | false (measured) | `dist` with Thai, Arabic and Hebrew |
| `TateChuYokoDigits` | 2 (measured) | `kumimoji` runs |
| `TateChuYokoCell` | `TypographicLineHeight` (measured with one font) | `kumimoji` runs |
| `SuperSubScale` | 2/3 | Superscript and subscript at ±30 % and ±50 % |
| `SmallCapsScale` | 0.8 | Small caps in fonts without `smcp` |
| `SyntheticBoldStrength` | 1/24 em | Bold of a family without a bold face |
| `SyntheticObliqueAngle` | 12° | Italic of a family without an italic face |
| `AutofitSteps` | Section 6.13.1 (proposed, not measured) | Stored `normAutofit` values of corpus files and team decks |
| `AutofitSizeRounding` | Whole points, half up, at least 1 pt (measured; a rule, not a key of the file) | Rendered sizes of shrunk text |
| `AutofitScalesSpacing` | Nothing given in points scales (measured; a rule) | Shrunk bodies with point spacing |
| `ShapeAutofitFixedEdge` | The anchor edge; the centre of rotated shapes (measured; a rule) | Growing text boxes with each anchor |
| `AnchorJustDist` | `Bottom` (measured) | Horizontal bodies with `just` and `dist` anchors |
| `ClipRectangle` | Text rectangle before insets (measured; a rule) | `vertOverflow="clip"` bodies |
| `ColumnAnchoring` | Tallest column (measured; a rule) | Two- and three-column bodies with each anchor |
| `StackedCellHeight` | 7/6 of ascent plus descent (measured) | `wordArtVert` bodies |
| `SimpleScriptLigatures` | Off (measured) | "ti", "fi" and "office" in several fonts |
| `TabBeyondLine` | Break before the tab's text | Tabs past the right margin |
| `BulletOverlapRule` | Text starts at the end of the bullet (measured, T12.05.05) | Bullets wider than the hanging indent |
| `PictureBulletAlignment` | Bottom on the baseline | Picture bullets at several sizes |
| `WarpParameterization` | Normalized arc length | All 41 warp presets |
| Underline and strike geometry | Section 6.15 | All 18 underline styles and both strike styles |

## 7. Rendering rules

The layout engine produces positioned content; [24] turns it into display-list commands with paints.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-LYT-001 | Each line segment with one face, instance, size, style key, bidi level and orientation MUST become one glyph run carrying the content of 03 §4.7 (face reference, em size, glyph IDs, advances and offsets in points, baseline origin, bidi level, orientation, synthetic flags, language, source text and cluster map). | P0 | M2 | U, V |
| RR-LYT-002 | Pen positions MUST accumulate in `double` and be rounded to `float` once per glyph, so output is identical on every RID. | P0 | M2 | U |
| RR-LYT-003 | Glyph positions MUST NOT be snapped to a pixel grid and outlines MUST NOT be hinted in any backend. | P0 | M2 | V |
| RR-LYT-004 | `vertOverflow="clip"` and `horzOverflow="clip"` MUST clip glyphs, decorations and bullets to the clip rectangle of section 6.12.2. | P0 | M2 | V |
| RR-LYT-005 | Warped text MUST be emitted as filled outline paths with the source text attached for `ActualText` and structure tags, because glyph runs cannot carry non-affine distortion. | P0 | M2 | V |
| RR-LYT-006 | Vertical text MUST be emitted as glyph runs with vertical orientation or per-glyph rotation, positioned in the frame transform of section 6.12.4. | P0 | M2 | V |
| RR-LYT-007 | Decorations MUST be emitted as separate geometry (03 §4.7) and drawn in this order per line: highlight, glyph fill, glyph outline, underline and strikethrough (calibrated in S12.25). | P0 | M2 | V |
| RR-LYT-008 | Synthetic bold MUST be represented by the glyph run's synthetic-bold stroke width so the rasterizer strokes and fills the outline and PDF uses fill-then-stroke text rendering with that width. | P0 | M2 | V |
| RR-LYT-009 | Colour glyphs MUST render their layers in paint order, substituting the run's text colour for the foreground palette index. | P1 | M3 | V |
| RR-LYT-010 | Bitmap glyphs MUST be drawn as images scaled to the em size with high-quality interpolation. | P1 | M3 | V |
| RR-LYT-011 | A cluster no face can render MUST draw the primary face's `.notdef` glyph and report PS1204 once per code point per render, never disappear silently. | P0 | M2 | V |
| RR-LYT-012 | Bullets MUST render as glyph runs or images at the positions of section 6.11.7 with the bullet's colour key. | P0 | M2 | V |
| RR-LYT-013 | Inline objects MUST be drawn by their provider ([19] for math) at the position the layout reports. | P0 | M4 | V |
| RR-LYT-014 | Text placement MUST be identical across raster, PDF, XPS and SVG outputs because every backend consumes the same layout. | P0 | M3 | V |
| RR-LYT-015 | Ellipsis truncation MUST render U+2026 in the last visible line's style and draw no glyph of the hidden lines. | P1 | M2 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | Meaning |
|---|---|---|
| PS1201 | warning | Font file or face unusable (corrupt, unsupported format, limit exceeded); skipped |
| PS1202 | warning | Font table fault repaired, or a broken table ignored |
| PS1203 | info | Font substituted (requested, used, reason) |
| PS1204 | warning | Glyph missing in every available face; `.notdef` drawn |
| PS1205 | warning | Font not embedded because of its `fsType` |
| PS1206 | warning | Embedded font data undecodable or missing; preserved, not used |
| PS1207 | info | Synthetic bold or italic used |
| PS1208 | info | Text of a script without a dedicated shaper shaped by the default shaper |
| PS1209 | info | Font discovery stopped at `Font.MaxFilesScanned` |
| PS1210 | info | Named instance of a variable font not found; default instance used |
| PS1211 | info | Colour glyph format not supported by the target; monochrome outline used |
| PS1212 | warning | Bidi embedding depth above 125; overflow handled per UAX #9 |
| PS1213 | info | Emergency line break inside a word |
| PS1214 | warning | Normal autofit reached its minimum scale and the text still overflows |
| PS1215 | warning | Invalid kinsoku entry ignored |
| PS1216 | info | No system fonts can be read on this platform |
| PS1217 | warning | Embedded font subset not refreshed because the original font data is unavailable |
| PS1218 | warning | Unknown text-warp preset; text laid out unwarped |
| PS1219 | info | Fallback face used for a cluster (face and script in the diagnostic) |
| PS1220 | warning | Shaping operation limit exceeded; text shaped without layout features |

### 8.2 Limits

Registered with [05](05-diagnostics-limits-resources.md):

| Limit | Default |
|---|---|
| `Font.MaxFileSize` | 512 MiB |
| `Font.MaxFilesScanned` | 20,000 |
| `Font.MaxDirectoryDepth` | 32 (with cycle detection on links) |
| `Font.MaxTables` | 512 |
| `Font.MaxCompositeDepth` | 16 |
| `Font.MaxCompositeComponents` | 1,024 per glyph |
| `Font.MaxCharstringOperations` | 65,536 per glyph |
| `Font.MaxDecompressedSize` | 256 MiB and at most 100 times the compressed size |
| `Shaping.MaxNestingLevel` | 64 nested contextual lookups |
| `Shaping.MaxOperationsFactor` | 1,024 operations per input character (at least 16,384) |
| `Shaping.MaxBufferFactor` | 32 glyphs per input character |
| `Layout.MaxLinesPerBody` | 100,000 |
| `Layout.MaxColorGlyphDepth` | 32 nested paints |
| `Layout.MaxColorGlyphPaints` | 16,384 paints per glyph, each counted as often as the graph reaches it |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-430 | Font parsers and decoders MUST enforce the limits of section 8.2; a violation MUST make only that face unusable (PS1201), never fail the presentation. | P0 | M2 | U, F |
| FR-LYT-431 | `COLR` v1 paint graphs MUST be checked for cycles and limited to `Layout.MaxColorGlyphDepth` and `Layout.MaxColorGlyphPaints`. | P0 | M3 | U, F |
| FR-LYT-432 | `SVG ` glyph documents MUST be interpreted with the secure settings of [14] (no external references, no scripts, no animation). | P0 | M3 | U |
| FR-LYT-433 | Fonts MUST never execute code: no hinting interpreter, no installation into the operating system, no loading through platform font APIs. The text library writes no file but the font index of FR-LYT-045, into the folder that the caller names. | P0 | M2 | A |
| FR-LYT-434 | Font discovery MUST identify a directory by its real path, with every link on the path resolved, enter each directory once, and stop at `Font.MaxDirectoryDepth`. The size and the time of a font that is a link to a file are those of its target. | P0 | M2 | U |
| FR-LYT-435 | Every font parser and decoder MUST survive the fuzzing campaign of TR-LYT-002. | P0 | M2 | F |

## 9. Non-functional requirements

Measured on the reference machine of [35](35-nfr-performance.md), single thread unless stated.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-LYT-001 | Opening a face MUST take under 0.5 ms for a typical TrueType font and under 3 ms for a 20 MB CJK font. | P1 | M2 | B |
| NFR-LYT-002 | A warm `cmap` lookup MUST take under 20 ns. | P1 | M2 | B |
| NFR-LYT-003 | Extracting an uncached outline MUST take under 2 µs for a simple TrueType glyph and under 5 µs for a CFF glyph. | P1 | M2 | B |
| NFR-LYT-004 | Shaping without caches MUST sustain at least 3 million characters per second for Latin, 1 million for Arabic and 0.5 million for Devanagari. | P1 | M2 | B |
| NFR-LYT-005 | Laying out a typical slide (6 text bodies, 500 glyphs) MUST take under 1 ms warm and allocate under 64 KB. | P0 | M2 | B |
| NFR-LYT-006 | Cold discovery of 500 system font files MUST take under 400 ms (under 50 ms with the persistent index); a warm family lookup under 1 µs. | P1 | M2 | B |
| NFR-LYT-007 | Recomputing normal autofit for a typical placeholder MUST take under 3 ms. | P1 | M2 | B |
| NFR-LYT-008 | Subsetting 300 glyphs from a 10 MB font MUST take under 40 ms; decoding 1 MB of WOFF2 under 20 ms and of EOT with MicroType Express under 30 ms. | P1 | M3 | B |
| NFR-LYT-009 | Rendering 10,000 slides in one process MUST keep font, outline, shaping and layout cache memory within their configured bounds (soak test). | P0 | M3 | B |
| NFR-LYT-010 | Laying out different text bodies concurrently MUST scale to at least 0.8 × N on N ≤ 8 threads. | P1 | M2 | B |
| NFR-LYT-011 | Generated Unicode tables MUST stay under 600 KB in `PowerSharp.Text` and under 80 KB in `PowerSharp.Primitives`. | P1 | M2 | C |
| NFR-LYT-012 | Layout output MUST hash identically across all Tier 1 RIDs for the determinism suite. | P0 | M2 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-LYT-001 | Parser tests MUST use openly licensed fonts in the corpus (S36.02) covering TrueType, CFF, CFF2, collections, variable fonts, `COLR` v0 and v1, `SVG `, `sbix` and `CBDT` fonts and at least one script of every shaper, with licences recorded. `corpus/fonts/manifest.json` lists them with their formats and scripts. | P0 | M2 | U |
| TR-LYT-002 | Fuzzing (S36.06) MUST cover the sfnt, CFF, CFF2, `GSUB`/`GPOS`, `COLR`, WOFF, WOFF2, EOT and MicroType Express parsers for at least 4 CPU-hours per release with no crash, hang or unbounded allocation. | P0 | M2 | F |
| TR-LYT-003 | The Unicode conformance files of section 2 MUST pass 100 % for the UCD version used. | P0 | M2 | U |
| TR-LYT-004 | A shaping expectation suite of at least 2,000 cases (text, font, script, language, features → glyph IDs and positions) MUST pass, covering every shaper with openly licensed fonts. | P0 | M2 | U |
| TR-LYT-005 | Layout snapshot tests MUST compare `TextLayout` JSON for at least 300 `TextLayoutInput` fixtures (line breaks, positions, bullets, tabs, columns, vertical modes, overflow modes). | P0 | M2 | U |
| TR-LYT-006 | On the PowerPoint calibration corpus (S12.25), line breaks MUST be identical for at least 98 % of paragraphs and baselines within 0.5 pt for at least 95 % of lines. | P0 | M2 | V |
| TR-LYT-007 | For corpus bodies with stored `normAutofit` values, recomputing without edits MUST reproduce the stored values for at least 95 % of bodies. | P0 | M2 | U |
| TR-LYT-008 | Visual regression (S36.04) MUST cover vertical text, all 41 warps, all underline styles, bullets and numbering, columns, overflow modes, colour fonts, variable fonts and every shaper against PowerPoint reference renders. | P0 | M2 | V |
| TR-LYT-009 | PPTX files with embedded fonts MUST round-trip their font parts byte for byte, and fonts embedded by PowerSharp MUST open in PowerPoint without repair and render with the embedded font (TrueType outlines; manual check per release, D-010; made through the PDF export, because `Slide.Export` without a window draws a fallback font). | P0 | M3 | R, M |
| TR-LYT-010 | Subset tests MUST show that subsets re-parse, keep identical outlines for every kept glyph and shape the used text identically; WOFF, WOFF2 and EOT encode-then-decode MUST return the input sfnt. | P0 | M3 | U |
| TR-LYT-011 | Discovery tests MUST run on every Tier 1 OS with temporary font folders, including links and cycles. | P0 | M2 | U |
| TR-LYT-012 | Determinism tests MUST compare layout hashes across Tier 1 RIDs (NFR-LYT-012). | P0 | M2 | U |
| TR-LYT-013 | Benchmarks MUST cover NFR-LYT-001 to NFR-LYT-011 nightly with trend storage. | P1 | M2 | B |
| TR-LYT-014 | Stress tests MUST run concurrent layout on 8 threads over a shared provider for 10 minutes without failures or result differences. | P0 | M2 | U |
| TR-LYT-015 | Every font operation, DeckView field and lint rule of section 12 MUST have the tests required by TR-AIX-002 and TR-AIX-004. | P0 | M2 | U |

Exit criteria for E12:

1. All P0 and P1 requirements are implemented and tested on Tier 1 RIDs, including variable and colour fonts.
2. Unicode conformance is 100 %, the shaping suite passes, and fuzzing is clean.
3. The calibration targets of TR-LYT-006 and TR-LYT-007 are met and every constant of section 6.21 is measured.
4. PPTX font embedding round-trips and new embeddings open in PowerPoint; PDF, XPS, SVG and HTML exporters use the shared subsetter.
5. Performance budgets of section 9 are met.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `EmbeddingLevel` | `FontEmbeddingPermissions` (OS/2 `fsType` flags) | FR-LYT-362, FR-LYT-399 | P0 | Values map one to one; policy in section 6.18.5 |
| `Export.EmbedFontCharacters` | `FontEmbeddingScope` (`UsedCharacters`, `AllCharacters`) | FR-LYT-393..394, SR-LYT-009 | P0 | Maps to `p:presentation@saveSubsetFonts` |
| `FontData`, `IFontData`, `FontDataFactory`, `IFontDataFactory` | `TextFont` of [11] and its theme resolution (`ResolvedTextFont`) | FR-TXT-085, FR-LYT-061 | P0 | The theme-dependent name is the effective typeface; no factory types |
| `FontFallBackRule`, `IFontFallBackRule` | `FontFallbackRule` (code-point range and family list) | FR-LYT-067 | P0 | Immutable record; edit with `with` |
| `FontFallBackRulesCollection`, `IFontFallBackRulesCollection` | `FontOptions.FallbackRules` | FR-LYT-067, FR-LYT-401 | P0 | Ordered list |
| `FontSources`, `IFontSources` | `FontSources` | FR-LYT-040..052 | P0 | Folders and memory fonts, plus files, system and document fonts |
| `FontStyleType` | `FontFaceStyle` (Regular, Bold, Italic, BoldItalic) | FR-LYT-398 | P1 | Underline and strikeout have no meaning in a font file; layout draws them |
| `FontSubstCondition` | `FontSubstitutionCondition` (`WhenMissing`, `Always`) | FR-LYT-065 | P0 | |
| `FontSubstRule`, `IFontSubstRule` | `FontSubstitutionRule` | FR-LYT-065, FR-LYT-396 | P0 | |
| `FontSubstRuleCollection`, `IFontSubstRuleCollection` | `FontOptions.SubstitutionRules` and `PresentationFonts.ReplaceFonts(rules)` | FR-LYT-065, FR-LYT-396 | P0 | |
| `FontSubstitutionInfo` | `FontSubstitutionInfo` (adds slot, reason and element refs) | FR-LYT-073, FR-LYT-397 | P0 | |
| `Fonts`, `IFonts`, `IFontsEffectiveData` | The major and minor theme font collections of [08] with their script map, resolved by section 6.4.3 | FR-LYT-061..062, SR-LYT-013 | P0 | Script-font get, set and remove live on the [08] model |
| `FontsLoader`, `IFontsLoader` | `FontProvider.Create(FontOptions)`, `FontProvider.GetDefaultSystemFolders()`, `ClearCaches()` | FR-LYT-040..052 | P0 | No process-wide mutable font state (01 §7); providers travel through options |
| `FontsManager`, `IFontsManager` | `Presentation.Fonts` (`PresentationFonts`) and `PresentationFontExtensions` | FR-LYT-390..401 | P0 | Used fonts, embedded fonts (add, remove, compress), font replacement, substitution report, font bytes, embedding permissions; prefer-registered-over-embedded is `PreferInstalledOverDocument` |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields |
|---|---|
| `Layout` | Per text body, with the contributors of `RenderingDeckView.CreateContributors(fonts)`: `overflow` {`fits`, `overflowPt`, `overflowWidthPt` when a line is too wide, `lines`, `visibleLines`, `firstHidden` {`paragraph`, `offset`} when lines are hidden} and, for layout-dirty bodies with normal autofit, `autofitComputed` {`fontScale`, `lineSpacingReduction`} in percent, which the engine would choose now |
| `Style` | Per text body `fontChanges`: one entry for each requested font that is not drawn as asked for {`font`, `fontUsed`, `substituted: true` when the family differs, `synthetic` (`bold`, `italic`, `boldItalic`), `refs` of the runs}; deck-level `fonts` summary {`used` {`font`, `slots`, `characters`}, `embedded` {`font`, `styles`, `scope`}, `missing`} |
| `Full` | Per text body `textLines` {`paragraph`, `lines`, `ranges`}, `fallbackFonts` {`script`, `font`, `characters`} and `missingGlyphs` {`character`, `count`} |

### 12.2 Read-only calls

`ExplainTextLayout` (FR-LYT-314), `MeasureText`, `GetSubstitutions` and `AnalyzeGlyphCoverage` are read-only calls for agents; [39] exposes them as tools. They never change the deck. In code they are the static methods of `TextLayoutReads`, which take a presentation, refs and a font provider and return JSON; a ref that leads nowhere or has no text is an `ArgumentException`.

### 12.3 Operations

| Operation | Targets | Parameters | Errors |
|---|---|---|---|
| `replaceFont` | `deck` or scope refs | `from` and `to` (typefaces), `slots` (`latin`, `eastAsian`, `complexScript`, `symbol`; default all), `includeTheme` (default false), `includeMath` (default true), `overrideLocks` (default false) | PSA1204 (warning) |
| `embedFont` | `deck` | One of `typeface` (an installed family) or `data` (data URI of TTF, OTF, WOFF or WOFF2; all fonts of one request together at most 64 MiB); `scope` (`usedCharacters` default, `allCharacters`) | PSA1201, PSA1202, PSA1203, PSA1205 |
| `removeEmbeddedFont` | `deck` | `typeface` | PSA1206 |
| `setFontEmbedding` | `deck` | `embedTrueTypeFonts` (bool), `scope` | none |
| `compressEmbeddedFonts` | `deck` | none | none |
| `fitText` | Text body refs of shapes | `mode` (`autofit`: normal autofit with recompute; `shrinkFont`: set every size to the `FindMaxFontSize` result), with `shrinkFont` only `minSize` (pt, default 10) and `maxSize` (pt, default the largest size of the text; text that fits then stays as it is), `overrideLocks` (default false) | PSA1207 (warning) |

Operation error codes:

| Code | Meaning | Hint |
|---|---|---|
| PSA1201 | Font data cannot be parsed | Supported formats: TTF, OTF, TTC face, WOFF, WOFF2 |
| PSA1202 | Font may not be embedded (`fsType`) | The permission found; choose another font |
| PSA1203 | Typeface not found in the available fonts | Close family names found by the provider |
| PSA1204 | `from` typeface is not used in the scope (warning) | The typefaces in use |
| PSA1205 | Font data exceeds `Font.MaxFileSize` | The limit |
| PSA1206 | Typeface is not embedded | The embedded typefaces |
| PSA1207 | Text does not fit at `minSize` (warning) | Overflow in points at `minSize`; split the slide or shorten the text |
| PSA1208 | The operation needs the layout services of `PowerSharp.Rendering` (embedding and `fitText`) | Set `ApplyOptions.Layout` to `RenderingLayoutServices.Default` |

### 12.4 Lint rules

| Rule | Severity | Package | Checks | Suggested operations |
|---|---|---|---|---|
| PSL1201 | warning | rendering | A requested typeface is missing and the substitute is not metric-compatible (a row of section 6.6, except Carlito for Calibri Light, whose widths differ), so line breaks may differ from PowerPoint | `embedFont` (when the font is available to the caller), `replaceFont` |
| PSL1202 | error | rendering | Text contains characters no available font can render | none: every available font was tried, so only the caller can supply one (then `embedFont` or `replaceFont`) |
| PSL1203 | warning | core | An embedded font has restricted or bitmap-only embedding permissions (from the EOT header or font data) | `removeEmbeddedFont` |
| PSL1204 | info | core | More than `maxFontFamilies` (default 3) distinct typefaces are used on slides, symbol fonts excluded | `replaceFont` |
| PSL1205 | info | rendering | Bold or italic is synthesized because the family lacks that face | `replaceFont` |
| PSL1206 | warning | rendering | Normal autofit cannot fit the text even at the minimum scale | `fitText`, split the slide |
| PSL1207 | info | core | `embedTrueTypeFonts` is set but some used typefaces are not embedded | `embedFont` |
| PSL1208 | info | rendering | A word is broken inside because it is wider than its line; `minFontSize` (default 10 pt) is the smallest size that suggestions of PSL1206 and PSL1208 use | `fitText`, `setTextBodyFormat` |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-LYT-450 | DeckView MUST include the font and layout fields of section 12.1 at the listed detail levels, deterministically. | P0 | M2 | U |
| FR-LYT-451 | `ExplainTextLayout`, `MeasureText`, `GetSubstitutions` and `AnalyzeGlyphCoverage` MUST be available as read-only calls that never change the deck version. | P1 | M2 | U |
| FR-LYT-452 | `replaceFont` MUST implement FR-LYT-395 through the operations engine. | P0 | M1 | U |
| FR-LYT-453 | `embedFont`, `removeEmbeddedFont`, `setFontEmbedding` and `compressEmbeddedFonts` MUST implement FR-LYT-392 to FR-LYT-394 and FR-LYT-400. | P0 | M3 | U |
| FR-LYT-454 | Enhancement: `fitText` MUST make text fit deterministically by normal autofit or by uniform font-size reduction within `minSize` and `maxSize`, reporting the size chosen. | P1 | M2 | U |
| FR-LYT-455 | Font operations MUST report the error codes of section 12.3 with their hints. | P0 | M2 | U |
| FR-LYT-456 | `DeckLinter` MUST implement PSL1201 to PSL1208 with configurable thresholds, and findings MUST carry the suggested operations listed. | P1 | M2 | U |

## 13. Open questions

1. Default fonts used when nothing declares a typeface (`Calibri`, `Yu Gothic`, `Segoe UI Symbol` proposed). Decides: owner. Tracked as D-031.
2. Bundled metric-compatible and fallback fonts (Carlito, Caladea, Liberation, Selawik, Noto, STIX Two Math) as an optional package. Proposed default: separate optional package. Decides: owner (D-009).
3. Values of the calibration constants of section 6.21. Proposed defaults: the table. Decides: E12 (S12.25) with PowerPoint reference renders (D-010).
4. Does PowerPoint apply `liga` and `clig` by default? Resolved (T24.02.08, 2026-12-22): not in scripts without a shaper of their own, with every font measured; it applies `calt` there, and Arabic and Devanagari keep their ligatures. `LayoutCompatibility.Typographic` applies them everywhere.
5. Kerning when no level declares `kern` ([11] register row 1). Proposed default: no kerning. Decides: E11/E12 with reference renders.
6. Japanese line breaking without `p:kinsoku`: CJ as ID ("normal") or NS ("strict")? Resolved (T12.05.03, 2026-12-21): NS, as PowerPoint 16.0 breaks lines; `LayoutCompatibility.Typographic` keeps ID.
7. May callers override `fsType` restrictions? Proposed default: no override API. Decides: owner with counsel (D-011).
8. Sweep gradients and Porter-Duff composite modes needed by `COLR` v1. Resolved (lead, 2026-11-07): chapter 03 defines `SweepGradientPaint` (FR-DLS-038) and `LayerParams.Composite` with the `COLR` v1 mode mapping (FR-DLS-047, FR-DLS-048); backends without them use raster islands (FR-DLS-079). Backlog: S03.14.
9. Word lists for SA-script segmentation (FR-LYT-116): ship in `PowerSharp.Text` or in an optional data package. Proposed default: Thai in `PowerSharp.Text`, Lao, Khmer and Myanmar in optional `PowerSharp.Text.Dictionaries`. Decides: owner (new decision for `docs/decisions.md`). Tracked as D-032.
10. Default of `FontOptions.DefaultHanScript` (`Hans`) versus a caller-supplied UI language. Decides: API review.
11. Whether `LayoutCompatibility.Typographic`, `LineBreakingMode.Optimal` and `JustificationQuality.High` ship in 1.0 or stay `[Experimental]`. Decides: API review.
12. TrueType hinting, AAT `morx`/`kerx`, Graphite and Type 1 support stay out of 1.0 (P3). Decides: owner. Tracked as D-033.
13. `FontSubstitutionInfo` (section 3.3, `PowerSharp.Text.Fonts`) carries `IReadOnlyList<ElementRef> Where`, and `ElementRef` lives in the document core (`PowerSharp.AgentInterface`), which `PowerSharp.Text` must not reference (IR-LYT-001). Proposed: move `FontSubstitutionInfo` to `PowerSharp.Rendering.Text`, the namespace of `GetSubstitutions` that returns it, and update docs/api/namespaces.md. Decides: E12.
14. Fonts of a presentation, found by T12.18.01. TextSettings.Kinsoku forwards to Presentation.Kinsoku and is one value, since p:kinsoku occurs once. EmbeddedFont has the data of its four styles as properties, because FontFaceStyle is in an assembly the core does not reference. The list stays empty for loaded decks until T12.18.02.
15. Not measured in PowerPoint: the steps of the normal autofit, which PowerPoint computes only with a window, the rounding of percentage bullets, the ellipsis style of an empty hidden paragraph, character spacing in stacked text, and that a shape changes its width before its height. The calibration deck covers neither autofit, columns, bullets, East Asian nor right-to-left text.

