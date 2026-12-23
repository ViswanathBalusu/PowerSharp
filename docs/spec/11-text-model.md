# 11. Text model

Status: Draft 0.1 · Area code: TXT · Epic: [E11](../backlog/E11-text-model.md) · Depends on: [01](01-architecture.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [21](21-pptx-io.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **Text body model** (document core, `PowerSharp`): the text container shared by shapes, placeholders, text boxes, table cells and notes: body properties (`a:bodyPr`), list styles (`a:lstStyle`), paragraphs (`a:p`), inline items (runs `a:r`, line breaks `a:br`, fields `a:fld`, math anchors `a14:m`, preserved unknown inline content), run properties (`a:rPr`, `a:defRPr`, `a:endParaRPr`), paragraph properties (`a:pPr`), bullets and automatic numbering, tab stops.
- **Text styles**: shape list styles, placeholder list styles on layouts and masters, master text styles (`p:txStyles` with `p:titleStyle`, `p:bodyStyle`, `p:otherStyle`), notes master `p:notesStyle`, presentation `p:defaultTextStyle`.
- **Effective values**: the inheritance chain for run, paragraph, bullet and body properties, with source explanations and the PowerPoint behaviours that [MS-OI29500] documents.
- **PPTX mapping** of every DrawingML text element and attribute in scope (ECMA-376-1:2016 §21.1.2), with defaults, value ranges, Transitional and Strict value forms, and preservation of unknown content.
- **Fields**: slide number, date and time (`datetime`, `datetime1`–`datetime13`) formatted by language, header and footer fields, unknown field types, cache refresh rules.
- **Hyperlinks in runs** (`a:hlinkClick`, `a:hlinkMouseOver`) and how they affect text. The hyperlink model (targets, actions, sounds, colour source) is in [07](07-document-model.md).
- **Language and proofing tags** (`lang`, `altLang`, `noProof`, `dirty`, `err`, `smtClean`, `smtId`, `bmk`).
- **Editing**: formatting-preserving text editing (set, insert, delete, replace, range formatting, paragraph split and merge, levels, bulk formatting), run normalization (joining runs with equal formatting), search, replace and highlight (literal and regular expression, whole words, match case), and the plain-text and agent-text projections with stable offsets.
- **Automatic numbering**: the numbering sequence algorithm and the label formatter for every `ST_TextAutonumberScheme` value. The layout of bullets and labels is in [12](12-fonts-text-layout.md).
- **AI surface**: DeckView text fields, the semantics of the `text`, `para:` and `run:` ref steps and text ranges, text operations, operation errors and text lint rules ([38](38-ai-agent-interface.md)).

Out of scope (and where it lives):

- Fonts, font resolution per script, shaping, line breaking, line metrics, autofit computation (`fontScale`, `lnSpcReduction`, shape resize), text-warp geometry, decoration geometry and text measurement: [12](12-fonts-text-layout.md).
- Turning laid-out text into display-list commands: [24](24-scene-construction.md).
- Fill, outline and effect models used inside run properties (`EG_FillProperties`, `a:ln`, `EG_EffectProperties`) and 3D text (`a:scene3d`, `a:sp3d`): [10](10-fill-line-effects-3d.md). Theme fonts, colours and the style matrix (`p:style/a:fontRef`): [08](08-themes-styles.md).
- Shape kinds that can hold text, text rectangles of preset geometries and placeholder matching: [09](09-shapes-geometry.md), [07](07-document-model.md).
- Table-cell margins and table-style text levels: [13](13-tables.md). Chart text (`c:rich`, `c:txPr`) and its inheritance: [16](16-charts-model-data.md). SmartArt text: [18](18-smartart.md). Math content inside `a14:m`: [19](19-math.md). Build-by-paragraph text animation: [20](20-animation-transitions.md).
- Header and footer visibility settings and the header/footer placeholders themselves: [07](07-document-model.md).
- Whole-deck text extraction convenience APIs: [34](34-convenience-apis.md). HTML import into paragraphs: [31](31-import.md). HTML export of paragraphs: [30](30-web-exports.md). PPT and ODP text mappings: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- Cross-cutting enhancements that build on the primitives of this chapter (template data binding with `{{path}}` tokens, XLIFF export and import, the pseudo-localization workflow, PII redaction, deck diff at word granularity): chapter 40 ([40](40-enhancements.md)).

## 2. Normative references

The newest published edition is normative ([ADR-0008](adr/0008-latest-standards-policy.md)).

- ECMA-376-1:2016 (5th edition) / ISO/IEC 29500-1:2016, §21.1.2 (DrawingML text): elements `a:bodyPr`, `a:lstStyle`, `a:defPPr`, `a:lvl1pPr` … `a:lvl9pPr`, `a:p`, `a:pPr`, `a:r`, `a:br`, `a:fld`, `a:t`, `a:rPr`, `a:defRPr`, `a:endParaRPr`, `a:lnSpc`, `a:spcBef`, `a:spcAft`, `a:spcPct`, `a:spcPts`, `a:buClrTx`, `a:buClr`, `a:buSzTx`, `a:buSzPct`, `a:buSzPts`, `a:buFontTx`, `a:buFont`, `a:buNone`, `a:buAutoNum`, `a:buChar`, `a:buBlip`, `a:tabLst`, `a:tab`, `a:latin`, `a:ea`, `a:cs`, `a:sym`, `a:highlight`, `a:uLnTx`, `a:uLn`, `a:uFillTx`, `a:uFill`, `a:rtl`, `a:hlinkClick`, `a:hlinkMouseOver`, `a:noAutofit`, `a:normAutofit`, `a:spAutoFit`, `a:prstTxWarp`, `a:flatTx`.
- ECMA-376-1:2016, DrawingML simple types: `ST_TextAlignType`, `ST_TextAnchoringType`, `ST_TextVerticalType`, `ST_TextVertOverflowType`, `ST_TextHorzOverflowType`, `ST_TextWrappingType`, `ST_TextFontAlignType`, `ST_TextTabAlignType`, `ST_TextUnderlineType`, `ST_TextStrikeType`, `ST_TextCapsType`, `ST_TextAutonumberScheme`, `ST_TextShapeType`, `ST_TextFontSize`, `ST_TextPoint`, `ST_TextNonNegativePoint`, `ST_TextSpacingPoint`, `ST_TextSpacingPercentOrPercentString`, `ST_TextFontScalePercentOrPercentString`, `ST_TextBulletSizePercent`, `ST_TextBulletStartAtNum`, `ST_TextMargin`, `ST_TextIndent`, `ST_TextIndentLevelType`, `ST_TextColumnCount`, `ST_TextLanguageID`, `ST_TextTypeface`, `ST_Panose`, `ST_PitchFamily`, `ST_Guid`, `ST_Coordinate32`, `ST_PositiveCoordinate32`, `ST_Angle`, `ST_Percentage`.
- ECMA-376-1:2016, supplementary file `presetTextWarpDefinitions.xml` (the 41 text-warp presets; geometry is applied in [12](12-fonts-text-layout.md)).
- ECMA-376-1:2016 §19 (PresentationML): `p:txBody`, `p:txStyles`, `p:titleStyle`, `p:bodyStyle`, `p:otherStyle`, `p:notesStyle`, `p:defaultTextStyle`, `p:ph`, `p:style` (`a:fontRef`), `p:presentation@firstSlideNum`.
- ISO/IEC 29500-1:2016 Strict: percentage string forms (`"92.5%"`) and the Strict DrawingML namespace.
- ECMA-376-3 (Markup Compatibility and Extensibility): `mc:AlternateContent` and `mc:Ignorable` around text extensions.
- [MS-OI29500] (latest revision): Office implementation notes for every element listed above. Section 6.9 records how each note is applied.
- [MS-ODRAWXML] (latest revision): `a14:m` (math anchor in a paragraph) and the hyperlink colour extension (`ahyp:hlinkClr`).
- RFC 5646 (BCP 47) language tags. `ST_TextLanguageID` refers to RFC 3066; tags valid under either are accepted.
- W3C CSS Counter Styles Level 3 and the W3C Group Note "Ready-made Counter Styles": counting algorithms for the alphabetic, additive, East Asian, Thai, Devanagari, Hebrew and Arabic numbering schemes (section 6.3).
- Unicode CLDR (latest release): month and day names used by date fields (section 6.4), compiled into generated tables at build time.
- Unicode Standard 17.0 or later: General_Category for whole-word boundaries and Script for language lint, from the UCD subset tables generated into `PowerSharp.Primitives` ([12](12-fonts-text-layout.md) section 6.3).
- WCAG 2.2 §3.1.1 and §3.1.2 (language of page and of parts), used by lint.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Text body | The `TextBody` model node: body properties, a list style and one or more paragraphs. Maps to `p:txBody` (shapes) and `a:txBody` (table cells). |
| Paragraph | A `Paragraph`: paragraph properties, inline items and end-of-paragraph run properties (`a:endParaRPr`). |
| Inline item | One element in a paragraph's content: `Run` (`a:r`), `LineBreak` (`a:br`), `TextField` (`a:fld`), `MathItem` (`a14:m`, content in [19](19-math.md)) or `PreservedInline` (unknown inline content kept verbatim). |
| Level | Paragraph outline level 0–8 (`a:pPr@lvl`). Level *n* selects `a:lvl{n+1}pPr` in every list style of the chain. |
| List style | `ListStyle`: an optional default level (`a:defPPr`) and nine level property sets. Used for shape `a:lstStyle`, `p:titleStyle`, `p:bodyStyle`, `p:otherStyle`, `p:notesStyle` and `p:defaultTextStyle`. |
| Declared value | A property written on the element itself; `null` in the model means "inherit" (01 §6.2). |
| Effective value | The value after resolving the chain in section 6.1; never null. |
| Agent text | The string projection of a paragraph used for ref ranges, search and DeckView (section 6.5). |
| Text range | A (text body, start, length) span over agent-text offsets, bound to the model version it was created from. |
| Autonumber label | The text an automatic-numbering bullet displays, such as `3.` or `(iv)`. |

### 3.2 Invariants

1. A text body always has at least one paragraph. Removing the last paragraph leaves one empty paragraph that keeps the removed paragraph's end-of-paragraph run properties.
2. Run text never contains U+000A, U+000D, U+000B, U+2028 or U+2029. Paragraph breaks are paragraphs; line breaks are `LineBreak` items.
3. Run, field cache and break text contain only characters allowed in XML 1.0 and no unpaired surrogates. U+0009 (tab) is allowed and is laid out as a tab.
4. Paragraph levels are 0–8. List styles have exactly nine addressable levels plus the default level.
5. Fields and math items are atomic: ranges may enclose them but never split them.
6. Declared values keep the source precision: sizes and spacing in 1/100 pt, margins, indents, insets and tab positions in EMU, percentages in 1/1000 % (`100000` = 100 %).
7. Every model node has one parent (01 §6.1). Paragraphs, runs and property sets are cloned, never shared.
8. Effective values come only from the resolver of section 6.1 (FR-ARC-030); nothing copies inherited values into declared properties unless an API is explicitly asked to (for example `Materialize`).

### 3.3 Document-core model (`PowerSharp`)

Proposed namespace `PowerSharp.RichText` (the `PowerSharp.Text` prefix is owned by the `PowerSharp.Text` assembly, 01 §3); the final name is decided with D-006. All types are sealed; collections follow API4.

```csharp
namespace PowerSharp.RichText;

// ---- Containers -------------------------------------------------------------------------
public sealed class TextBody : ModelNode
{
    public ModelNode Owner { get; }                           // Shape, TableCell or another text container
    public TextBodyProperties Properties { get; }             // a:bodyPr (declared)
    public ListStyle ListStyle { get; }                       // a:lstStyle (declared; may declare nothing)
    public IReadOnlyList<Paragraph> Paragraphs { get; }       // Count >= 1 (invariant 1)

    public Paragraph AddParagraph(string? text = null);
    public Paragraph InsertParagraph(int index, string? text = null, FormatSource formatFrom = FormatSource.Neighbor);
    public void RemoveParagraphAt(int index);
    public void MoveParagraph(int fromIndex, int toIndex);
    public void SetText(string text, TextSetMode mode = TextSetMode.KeepFormatting);  // "\n" = paragraph, "\v" = line break
    public void SetMarkdown(string markdown, MarkdownTextOptions? options = null);    // Enhancement (FR-TXT-251)
    public string ToMarkdown(MarkdownTextOptions? options = null);                      // Enhancement (FR-TXT-252)
    public IReadOnlyList<Paragraph> PasteParagraphs(int index, IEnumerable<Paragraph> source, PasteMode mode);  // FR-TXT-247
    public void Materialize();                               // FR-TXT-246; also Paragraph.Materialize(), Shape/SlideBase.MaterializeText()
    public string GetPlainText(PlainTextOptions? options = null);
    public string GetAgentText();                             // paragraphs joined by "\n" (section 6.5)
    public TextRange GetRange(int start, int length);         // agent-text offsets over the whole body
    public void ApplyRunFormat(RunFormatPatch patch);         // runs, breaks, fields and end-of-paragraph properties
    public void ApplyParagraphFormat(ParagraphFormatPatch patch);
    public RunNormalizationResult NormalizeRuns(RunNormalizationOptions? options = null);
    public EffectiveTextBodyProperties GetEffective();
    public bool IsLayoutDirty { get; }                        // text or formatting changed since load or the last fit
    public TextBody Clone();
}

public sealed class Paragraph : ModelNode
{
    public ParagraphProperties Properties { get; }            // a:pPr
    public IReadOnlyList<InlineItem> Items { get; }           // runs, breaks, fields, math, preserved inline items
    public RunProperties EndProperties { get; }               // a:endParaRPr
    public int Level { get; set; }                            // Properties.Level ?? 0; setter validates 0..8
    public string Text { get; set; }                          // agent text; setter keeps first-run formatting
    public IEnumerable<Run> Runs { get; }                     // convenience view over Items

    public Run AppendRun(string text, RunProperties? properties = null);
    public LineBreak AppendLineBreak(RunProperties? properties = null);
    public TextField AppendField(FieldType type, RunProperties? properties = null);
    public void InsertItem(int index, InlineItem item);
    public void RemoveItemAt(int index);
    public TextRange GetRange(int start, int length);         // agent-text offsets within the paragraph
    public Paragraph SplitAt(int offset);                     // returns the new paragraph inserted after this one
    public void MergeWithNext();
    public EffectiveParagraphProperties GetEffective();
    public EffectiveBullet GetEffectiveBullet();              // includes the autonumber label (section 6.2)
    public Paragraph Clone();
}

public abstract class InlineItem : ModelNode                  // closed hierarchy: the five kinds below
{
    public abstract int AgentLength { get; }                  // UTF-16 length in agent text (section 6.5)
}
public sealed class Run : InlineItem
{
    public string Text { get; set; }                          // invariants 2 and 3 enforced
    public RunProperties Properties { get; }                  // a:rPr
    public EffectiveRunProperties GetEffective();
}
public sealed class LineBreak : InlineItem { public RunProperties Properties { get; } }      // a:br, AgentLength 1
public sealed class TextField : InlineItem                                                   // a:fld
{
    public Guid Id { get; }                                   // a:fld@id, kept from the file
    public FieldType Type { get; set; }
    public string CachedText { get; set; }                    // a:t: last computed value
    public RunProperties Properties { get; }                  // a:rPr
    public ParagraphProperties? ParagraphProperties { get; }  // a:fld/a:pPr (rare; preserved and exposed)
    public string Evaluate(FieldContext context);             // section 6.4
}
// MathItem : InlineItem (a14:m) is declared once, in PowerSharp.Equations (chapter 19, docs/api/namespaces.md C5); InlineItem stays here in PowerSharp.RichText.
public sealed class PreservedInline : InlineItem { /* unknown inline XML kept verbatim; AgentLength 1 (U+FFFC) */ }

// ---- Properties ------------------------------------------------------------------------
public sealed class TextBodyProperties : ModelNode            // a:bodyPr; every member null = inherit
{
    public Angle? Rotation { get; set; }                      // rot
    public bool? SpaceFirstLastParagraph { get; set; }        // spcFirstLastPara
    public TextVerticalOverflow? VerticalOverflow { get; set; }      // vertOverflow
    public TextHorizontalOverflow? HorizontalOverflow { get; set; }  // horzOverflow
    public VerticalTextKind? VerticalType { get; set; }       // vert
    public TextWrapping? Wrap { get; set; }                   // wrap
    public Length? InsetLeft { get; set; }                    // lIns
    public Length? InsetTop { get; set; }                     // tIns
    public Length? InsetRight { get; set; }                   // rIns
    public Length? InsetBottom { get; set; }                  // bIns
    public int? ColumnCount { get; set; }                     // numCol, 1..16
    public Length? ColumnSpacing { get; set; }                // spcCol, >= 0
    public bool? RightToLeftColumns { get; set; }             // rtlCol
    public bool? FromWordArt { get; set; }                    // fromWordArt
    public TextAnchor? Anchor { get; set; }                   // anchor
    public bool? AnchorCenter { get; set; }                   // anchorCtr
    public bool? ForceAntialias { get; set; }                 // forceAA
    public bool? Upright { get; set; }                        // upright
    public bool? CompatibleLineSpacing { get; set; }          // compatLnSpc
    public TextWarp? Warp { get; set; }                       // a:prstTxWarp
    public Autofit? Autofit { get; set; }                     // a:noAutofit | a:normAutofit | a:spAutoFit
    public Scene3DSpec? Scene3D { get; set; }                 // a:scene3d ([10])
    public Text3DSpec? Text3D { get; set; }                   // a:sp3d | a:flatTx ([10])
}

public sealed class ParagraphProperties : ModelNode           // a:pPr, a:defPPr, a:lvlNpPr
{
    public int? Level { get; set; }                           // lvl 0..8 (ignored inside list styles)
    public Length? MarginLeft { get; set; }                   // marL 0..51206400 EMU
    public Length? MarginRight { get; set; }                  // marR
    public Length? Indent { get; set; }                       // indent -51206400..51206400 EMU
    public TextAlignment? Alignment { get; set; }             // algn
    public Length? DefaultTabSize { get; set; }               // defTabSz
    public bool? RightToLeft { get; set; }                    // rtl
    public bool? EastAsianLineBreak { get; set; }             // eaLnBrk
    public bool? LatinLineBreak { get; set; }                 // latinLnBrk
    public bool? HangingPunctuation { get; set; }             // hangingPunct
    public FontAlignment? FontAlignment { get; set; }         // fontAlgn
    public TextSpacing? LineSpacing { get; set; }             // a:lnSpc
    public TextSpacing? SpaceBefore { get; set; }             // a:spcBef
    public TextSpacing? SpaceAfter { get; set; }              // a:spcAft
    public BulletColor? BulletColor { get; set; }             // a:buClrTx | a:buClr
    public BulletSize? BulletSize { get; set; }               // a:buSzTx | a:buSzPct | a:buSzPts
    public BulletTypeface? BulletFont { get; set; }           // a:buFontTx | a:buFont
    public Bullet? Bullet { get; set; }                       // a:buNone | a:buAutoNum | a:buChar | a:buBlip
    public IReadOnlyList<TabStop>? TabStops { get; }          // a:tabLst; null = not declared, empty = declared empty
    public void SetTabStops(IEnumerable<TabStop>? tabStops);
    public void AddTabStop(TabStop tabStop);
    public bool RemoveTabStop(Length position);
    public RunProperties DefaultRunProperties { get; }        // a:defRPr
}

public sealed class RunProperties : ModelNode                 // a:rPr, a:defRPr, a:endParaRPr
{
    public Length? Size { get; set; }                         // sz: 1..4000 pt in 0.01 pt steps
    public bool? Bold { get; set; }                           // b
    public bool? Italic { get; set; }                         // i
    public TextUnderline? Underline { get; set; }             // u
    public TextStrike? Strike { get; set; }                   // strike
    public TextCaps? Caps { get; set; }                       // cap
    public Length? Spacing { get; set; }                      // spc: -4000..4000 pt
    public Length? KerningMinSize { get; set; }               // kern: 0..4000 pt; 0 = kerning off (section 6.9)
    public Ratio? Baseline { get; set; }                      // baseline: superscript > 0, subscript < 0
    public string? Language { get; set; }                     // lang (BCP 47)
    public string? AlternateLanguage { get; set; }            // altLang
    public bool? Kumimoji { get; set; }                       // kumimoji
    public bool? NormalizeHeight { get; set; }                // normalizeH
    public bool? NoProof { get; set; }                        // noProof
    public bool? Dirty { get; set; }                          // dirty (schema default true)
    public bool? SpellingError { get; set; }                  // err (schema default false)
    public bool? SmartTagClean { get; set; }                  // smtClean (schema default true)
    public uint? SmartTagId { get; set; }                     // smtId (schema default 0)
    public string? Bookmark { get; set; }                     // bmk
    public TextFont? Latin { get; set; }                      // a:latin
    public TextFont? EastAsian { get; set; }                  // a:ea
    public TextFont? ComplexScript { get; set; }              // a:cs
    public TextFont? Symbol { get; set; }                     // a:sym
    public FillSpec? Fill { get; set; }                       // EG_FillProperties ([10])
    public LineSpec? Outline { get; set; }                    // a:ln ([10])
    public EffectSpec? Effects { get; set; }                  // a:effectLst | a:effectDag ([10])
    public ColorSpec? Highlight { get; set; }                 // a:highlight
    public UnderlineLine? UnderlineLine { get; set; }         // a:uLnTx | a:uLn
    public UnderlineFill? UnderlineFill { get; set; }         // a:uFillTx | a:uFill
    public Hyperlink? ClickHyperlink { get; set; }            // a:hlinkClick ([07] model)
    public Hyperlink? HoverHyperlink { get; set; }            // a:hlinkMouseOver ([07] model)
    public bool? RightToLeft { get; set; }                    // a:rtl
    public void ClearAll();                                   // remove every declared value
}

public sealed class ListStyle : ModelNode                     // a:lstStyle and the PresentationML text styles
{
    public ParagraphProperties? DefaultLevel { get; }         // a:defPPr
    public ParagraphProperties? GetLevel(int level);          // 0..8 -> a:lvl1pPr .. a:lvl9pPr
    public ParagraphProperties GetOrCreateLevel(int level);
    public ParagraphProperties GetOrCreateDefaultLevel();
    public void ClearLevel(int level);
    public bool IsEmpty { get; }
}

public sealed class MasterTextStyles : ModelNode              // p:txStyles on a slide master
{
    public ListStyle Title { get; }                           // p:titleStyle
    public ListStyle Body { get; }                            // p:bodyStyle
    public ListStyle Other { get; }                           // p:otherStyle
}
// NotesMaster.NotesTextStyle (p:notesStyle) and Presentation.DefaultTextStyle (p:defaultTextStyle) are ListStyle.

// ---- Small values ------------------------------------------------------------------------
public sealed record TextFont(string Typeface, string? Panose = null, byte? PitchFamily = null, byte? Charset = null)
{
    public ThemeFontRef? ThemeReference { get; }              // +mj-lt, +mn-lt, +mj-ea, +mn-ea, +mj-cs, +mn-cs
}
public readonly record struct TabStop(Length Position, TabAlignment Alignment);
public readonly record struct TextSpacing(TextSpacingUnit Unit, Ratio Percent, Length Points)   // spcPct | spcPts
{
    public static TextSpacing FromPercent(Ratio percent);     // 0 .. 13200 %
    public static TextSpacing FromPoints(Length points);      // 0 .. 1584 pt
}
public abstract record Bullet                                 // closed hierarchy
{
    public sealed record None : Bullet;
    public sealed record Character(string Char) : Bullet;     // one grapheme cluster recommended
    public sealed record AutoNumber(AutoNumberScheme Scheme, int StartAt = 1) : Bullet;   // 1..32767
    public sealed record Picture(ImageReference Image) : Bullet;                         // [14]
}
public abstract record BulletColor { public sealed record FollowText : BulletColor; public sealed record Explicit(ColorSpec Color) : BulletColor; }
public abstract record BulletSize
{
    public sealed record FollowText : BulletSize;
    public sealed record Percent(Ratio Value) : BulletSize;   // 25 % .. 400 %
    public sealed record Points(Length Value) : BulletSize;   // 1 .. 4000 pt
}
public abstract record BulletTypeface { public sealed record FollowText : BulletTypeface; public sealed record Explicit(TextFont Font) : BulletTypeface; }
public abstract record UnderlineLine { public sealed record FollowText : UnderlineLine; public sealed record Explicit(LineSpec Line) : UnderlineLine; }
public abstract record UnderlineFill { public sealed record FollowText : UnderlineFill; public sealed record Explicit(FillSpec Fill) : UnderlineFill; }
public abstract record Autofit
{
    public sealed record None : Autofit;
    public sealed record Normal(Ratio? FontScale = null, Ratio? LineSpacingReduction = null) : Autofit;  // 1..100 %, 0..100 %
    public sealed record Shape : Autofit;
}
public sealed record TextWarp(TextWarpPreset Preset, IReadOnlyList<GeometryGuide> Adjustments);       // [09] guides
public readonly record struct FieldType(string Token)          // a:fld@type; open set
{
    public static FieldType SlideNumber { get; }              // "slidenum"
    public static FieldType DateTime { get; }                 // "datetime"
    public static FieldType DateTimeFormat(int n);            // "datetime1" .. "datetime13"
    public static FieldType DateTimeFigureOut { get; }        // "datetimeFigureOut"
    public static FieldType Header { get; }                   // "header"
    public static FieldType Footer { get; }                   // "footer"
    public FieldKind Kind { get; }                            // SlideNumber, DateTime, Header, Footer, Unknown
    public int? DateTimeFormatNumber { get; }                 // 0 for "datetime", 1..13, null otherwise
}

// Enumerations (each with Unknown keeping the raw token; values in section 5):
// TextAlignment { Left, Center, Right, Justify, JustifyLow, Distributed, ThaiDistributed, Unknown }
// TextAnchor { Top, Center, Bottom, Justified, Distributed, Unknown }
// VerticalTextKind { Horizontal, Vertical, Vertical270, WordArtVertical, EastAsianVertical, MongolianVertical, WordArtVerticalRtl, Unknown }
// TextVerticalOverflow { Overflow, Ellipsis, Clip, Unknown }      TextHorizontalOverflow { Overflow, Clip, Unknown }
// TextWrapping { None, Square, Unknown }                         FontAlignment { Auto, Top, Center, Baseline, Bottom, Unknown }
// TabAlignment { Left, Center, Right, Decimal, Unknown }          TextStrike { None, Single, Double, Unknown }
// TextCaps { None, Small, All, Unknown }                          TextSpacingUnit { Percent, Points }
// TextUnderline (18 values + Unknown), AutoNumberScheme (41 values + Unknown), TextWarpPreset (41 values + Unknown)
```

### 3.4 Effective values, ranges and search

```csharp
public sealed record EffectiveRunProperties(
    Length Size, bool Bold, bool Italic, TextUnderline Underline, TextStrike Strike, TextCaps Caps,
    Length Spacing, Length KerningMinSize, Ratio Baseline, string Language, string? AlternateLanguage,
    ResolvedTextFont Latin, ResolvedTextFont EastAsian, ResolvedTextFont ComplexScript, ResolvedTextFont? Symbol,
    FillSpec Fill, LineSpec? Outline, EffectSpec? Effects, ColorSpec? Highlight,
    UnderlineLine UnderlineLine, UnderlineFill UnderlineFill, Hyperlink? ClickHyperlink, Hyperlink? HoverHyperlink,
    bool RightToLeft, bool Kumimoji, bool NormalizeHeight, bool NoProof)
{
    public EffectiveExplanation Explain(RunProperty property);   // chain with SourceLevel and contributing node per level
}
public sealed record ResolvedTextFont(string Typeface, TextFont Declared, ThemeFontRef? ThemeReference, SourceLevel Source);
public sealed record EffectiveParagraphProperties(
    int Level, Length MarginLeft, Length MarginRight, Length Indent, TextAlignment Alignment, Length DefaultTabSize,
    bool RightToLeft, bool EastAsianLineBreak, bool LatinLineBreak, bool HangingPunctuation, FontAlignment FontAlignment,
    TextSpacing LineSpacing, TextSpacing SpaceBefore, TextSpacing SpaceAfter, IReadOnlyList<TabStop> TabStops,
    EffectiveBullet Bullet, EffectiveRunProperties DefaultRun);
public sealed record EffectiveBullet(
    BulletKind Kind, bool IsVisible, string? Character, AutoNumberScheme? Scheme, int StartAt, int? Number, string? Label,
    ImageReference? Picture, ColorSpec? Color, bool ColorFollowsText, BulletSize Size, ResolvedTextFont? Font, bool FontFollowsText);
public sealed record EffectiveTextBodyProperties(
    Angle Rotation, bool SpaceFirstLastParagraph, TextVerticalOverflow VerticalOverflow, TextHorizontalOverflow HorizontalOverflow,
    VerticalTextKind VerticalType, TextWrapping Wrap, Length InsetLeft, Length InsetTop, Length InsetRight, Length InsetBottom,
    int ColumnCount, Length ColumnSpacing, bool RightToLeftColumns, bool FromWordArt, TextAnchor Anchor, bool AnchorCenter,
    bool ForceAntialias, bool Upright, bool CompatibleLineSpacing, TextWarp? Warp, Autofit Autofit);

public readonly struct TextRange                              // not a model node; bound to the version it was made from
{
    public TextBody Body { get; }
    public int Start { get; }                                 // body-level agent-text offset
    public int Length { get; }
    public string Text { get; }
    public ElementRef ToRef();                                // slide:257/shape:4/text@10..25 or .../para:1@3..8
    public void SetText(string text);                         // keeps the formatting of the run at Start
    public void CopyFormatFrom(TextRange source, bool includeParagraph = false);   // FR-TXT-243; hyperlinks, bookmarks and proofing stay
    public void Paste(TextRange source, PasteMode mode);      // FR-TXT-247; PasteMode { KeepSourceFormatting, UseDestinationStyles }
    public void Delete();
    public void ApplyRunFormat(RunFormatPatch patch);
    public void ClearRunFormat(IReadOnlySet<RunProperty> properties);
    public void SetHyperlink(Hyperlink? click, Hyperlink? hover = null);
    public void SetLanguage(string languageTag, string? alternate = null);
    public void SetHighlight(ColorSpec? color);
}
public sealed record RunFormatPatch                           // null = leave unchanged; Clear = reset to inherit
{
    public Length? Size { get; init; } public bool? Bold { get; init; } public bool? Italic { get; init; }
    public TextUnderline? Underline { get; init; } public TextStrike? Strike { get; init; } public TextCaps? Caps { get; init; }
    public Length? Spacing { get; init; } public Length? KerningMinSize { get; init; } public Ratio? Baseline { get; init; }
    public TextFont? Latin { get; init; } public TextFont? EastAsian { get; init; } public TextFont? ComplexScript { get; init; }
    public TextFont? Symbol { get; init; } public FillSpec? Fill { get; init; } public LineSpec? Outline { get; init; }
    public ColorSpec? Highlight { get; init; } public string? Language { get; init; }
    public IReadOnlySet<RunProperty> Clear { get; init; } = ImmutableHashSet<RunProperty>.Empty;
}
public sealed record ParagraphFormatPatch { /* same pattern over ParagraphProperties members, plus Bullet* and TabStops */ }

public sealed record TextSearchOptions
{
    public bool MatchCase { get; init; }                      // default false: ordinal ignore-case
    public bool WholeWords { get; init; }                     // section 6.8.2
    public bool UseRegex { get; init; }                       // .NET regular expressions, culture-invariant
    public TimeSpan RegexTimeout { get; init; } = TimeSpan.FromSeconds(1);
    public TextSearchScopes Scopes { get; init; } = TextSearchScopes.Slides;  // [Flags] Slides, Notes, Layouts, Masters, NotesMaster, HandoutMaster
    public bool IncludeTables { get; init; } = true;
    public bool IncludeSmartArt { get; init; } = true;
    public bool IncludeCharts { get; init; }                  // chart titles and labels ([16]); default false
    public bool IncludeFields { get; init; }                  // field cached text; default false
    public bool IncludeHiddenSlides { get; init; } = true;
    public IReadOnlyList<ElementRef>? Within { get; init; }   // restrict to subtrees
    public int MaxMatches { get; init; } = 100_000;
}
public sealed record TextMatch(ElementRef Range, ElementRef Container, string Value, string Context, int ParagraphIndex, int Start, int Length);
public sealed record TextReplaceResult(int Replaced, IReadOnlyList<TextMatch> Matches, IReadOnlyList<SkippedMatch> Skipped);
public sealed record SkippedMatch(TextMatch Match, SkipReason Reason);   // SpansField, SpansMath, SpansPreserved, LimitReached

// Extension methods (document core), mirrored by agent operations (FR-ARC-090):
// TextSearchResult is an IReadOnlyList<TextMatch> with IReadOnlyList<SkippedMatch> Skipped.
public static TextSearchResult FindText(this Presentation p, string pattern, TextSearchOptions? options = null);
public static TextReplaceResult ReplaceText(this Presentation p, string pattern, string replacement, TextSearchOptions? options = null);
public static int HighlightText(this Presentation p, string pattern, ColorSpec? color, TextSearchOptions? options = null);
// Same three methods exist on Slide, Shape and TextBody with the scope fixed to that node.

public sealed record PlainTextOptions(
    string ParagraphSeparator = "\n", string LineBreak = "\n", bool IncludeBullets = false,
    FieldTextMode Fields = FieldTextMode.Cached, MathTextMode Math = MathTextMode.Linear);
public sealed record TextOptions                               // on LoadOptions/CreateOptions and SaveOptions
{
    public string DefaultLanguage { get; init; } = "en-US";   // built-in default for lang
    public FieldCacheUpdate FieldCache { get; init; } = FieldCacheUpdate.SlideNumbers;  // None, SlideNumbers, All
}
```

## 4. Functional requirements

### 4.1 Model structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-001 | `TextBody` MUST hold body properties, a list style and an ordered list of paragraphs with at least one paragraph at all times; `RemoveParagraphAt` on the last remaining paragraph MUST replace it with an empty paragraph that keeps the removed paragraph's paragraph properties and end-of-paragraph run properties. | P0 | M1 | U |
| FR-TXT-002 | `Paragraph` MUST hold paragraph properties, an ordered list of inline items and end-of-paragraph run properties; the inline item kinds MUST be exactly `Run`, `LineBreak`, `TextField`, `MathItem` and `PreservedInline`. | P0 | M1 | U |
| FR-TXT-003 | Setting run text MUST throw `ArgumentException` naming the code point and its index when the text contains U+000A, U+000D, U+000B, U+2028 or U+2029; paragraph-level and body-level setters MUST instead convert them as defined in section 6.6.1. | P0 | M1 | U |
| FR-TXT-004 | Text setters MUST reject characters outside the XML 1.0 `Char` production (U+0000–U+0008, U+000C, U+000E–U+001F, U+FFFE, U+FFFF) and unpaired surrogates with `ArgumentException`; U+0009 MUST be accepted as a tab. | P0 | M1 | U |
| FR-TXT-005 | Every declared text property MUST be nullable when the schema allows it to be absent, with `null` meaning "inherit"; reading a declared property MUST never return an inherited value. | P0 | M1 | U |
| FR-TXT-006 | Text enumerations MUST mirror their `ST_` types value for value (section 5) and MUST have an `Unknown` member that keeps the raw token for round-trip. | P0 | M1 | U, R |
| FR-TXT-007 | Declared lengths MUST keep the precision of their XML unit: EMU for margins, indents, insets, column spacing, tab positions and default tab size; 1/100 pt for font size, character spacing, kerning threshold, bullet point size and point-based spacing. | P0 | M1 | U |
| FR-TXT-008 | Declared percentages MUST be stored as `Ratio` in thousandths of a percent (100000 = 100 %) and MUST be read from both the integer form and the percent-string form. | P0 | M1 | U |
| FR-TXT-009 | Shape kinds that can hold text ([09]) and table cells ([13]) MUST expose `TextBody`; `EnsureTextBody()` MUST create an empty body with one paragraph when none exists; shape kinds that cannot hold text MUST NOT expose a text body. | P0 | M1 | U |
| FR-TXT-010 | Paragraphs, inline items and property sets MUST follow single ownership (01 §6.1): inserting a node that already has a parent MUST throw, and `Clone()` MUST deep-copy declared values and preserved content. | P0 | M1 | U |
| FR-TXT-011 | `TextField.Id` MUST keep the `a:fld@id` GUID read from the file; new fields MUST get GUIDs derived deterministically from the presentation's ID seed and a per-presentation counter (constraint C8). | P0 | M1 | U |
| FR-TXT-012 | `MathItem` MUST anchor an `a14:m` element at its position in the paragraph; until the math model of [19] is available the item MUST keep its XML verbatim and contribute U+FFFC to agent text. | P0 | M1 | R |
| FR-TXT-013 | Unknown inline content inside `a:p` (unknown elements, extension elements, `mc:AlternateContent` whose chosen branch is not understood) MUST be kept as `PreservedInline` at its position and re-emitted verbatim. | P0 | M1 | R |
| FR-TXT-014 | Every public mutation of a text node MUST increment `Presentation.Version` exactly once per call and MUST set `TextBody.IsLayoutDirty`. | P0 | M1 | U |

### 4.2 Body properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-020 | `TextBodyProperties` MUST expose every `a:bodyPr` attribute of section 5.1 as a nullable declared value with the ranges given there. | P0 | M1 | U |
| FR-TXT-021 | Insets MUST be `Length` values; negative insets read from a file MUST be kept and passed to layout unchanged, while API setters MUST reject negative values. | P1 | M1 | U |
| FR-TXT-022 | `ColumnCount` MUST accept 1–16 and `ColumnSpacing` MUST accept values ≥ 0; other values MUST throw `ArgumentOutOfRangeException`. | P0 | M1 | U |
| FR-TXT-023 | `VerticalType` MUST support all seven `ST_TextVerticalType` values. | P0 | M1 | U |
| FR-TXT-024 | `Anchor` MUST support top, center, bottom, justified and distributed, and `AnchorCenter` MUST be independent of `Anchor`. | P0 | M1 | U |
| FR-TXT-025 | `Autofit` MUST model the three exclusive choices `None`, `Normal(fontScale, lineSpacingReduction)` and `Shape`; `null` MUST mean that the body declares none of them and inherits the choice as a whole (section 6.1.5). | P0 | M1 | U |
| FR-TXT-026 | `Autofit.Normal` MUST keep `fontScale` (1 %–100 %) and `lnSpcReduction` (0 %–13200 %, PowerPoint writes 0, 10 % or 20 %) exactly as declared; recomputing them is a layout service ([12]) and MUST happen only through `ITextFitService` at save or an explicit `RecomputeAutofit` call. | P0 | M1 | U |
| FR-TXT-027 | `TextWarp` MUST hold any of the 41 `ST_TextShapeType` presets with its adjustment guides (`a:avLst/a:gd`); `textNoShape` MUST be distinguishable from an absent warp. | P0 | M1 | U |
| FR-TXT-028 | `Rotation` MUST hold the additional text rotation (`rot`) in 60000ths of a degree without normalization, and `Upright` MUST be kept independently of the shape rotation. | P1 | M1 | U |
| FR-TXT-029 | `Scene3D` and `Text3D` MUST use the 3D models of [10]; a text body MUST round-trip `a:scene3d`, `a:sp3d` and `a:flatTx` without loss. | P1 | M1 | R |
| FR-TXT-030 | `FromWordArt`, `ForceAntialias`, `CompatibleLineSpacing` and `SpaceFirstLastParagraph` MUST be modelled and round-tripped; their layout meaning is specified in [12]. | P1 | M1 | R |

### 4.3 Paragraph properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-040 | `ParagraphProperties` MUST expose every `a:pPr` attribute and child of section 5.2 as nullable declared values. | P0 | M1 | U |
| FR-TXT-041 | `Level` MUST accept 0–8; `Paragraph.Level` MUST return `Properties.Level ?? 0`, and its setter MUST throw `ArgumentOutOfRangeException` outside 0–8. | P0 | M1 | U |
| FR-TXT-042 | `MarginLeft` and `MarginRight` MUST accept 0–51206400 EMU and `Indent` MUST accept −51206400 to 51206400 EMU through the API. | P0 | M1 | U |
| FR-TXT-043 | `Alignment` MUST support all seven `ST_TextAlignType` values, including `thaiDist`. | P0 | M1 | U |
| FR-TXT-044 | `LineSpacing`, `SpaceBefore` and `SpaceAfter` MUST each hold either a percentage (0 %–13200 %) or a point value (0–1584 pt) and MUST preserve which form was declared. | P0 | M1 | U |
| FR-TXT-045 | Tab stops read from a file MUST keep their declared order; `SetTabStops` and `AddTabStop` MUST keep the list sorted by position with duplicate positions removed (last wins) and MUST reject a 33rd tab stop with `ArgumentException`. | P0 | M1 | U |
| FR-TXT-046 | `TabStops == null` (not declared) MUST be distinguishable from an empty declared list (`<a:tabLst/>`). | P1 | M1 | R |
| FR-TXT-047 | `DefaultTabSize` setters MUST reject negative values; readers MUST keep any `ST_Coordinate32` value and warn PS1103 for negative ones. | P1 | M1 | U |
| FR-TXT-048 | `RightToLeft`, `EastAsianLineBreak`, `LatinLineBreak`, `HangingPunctuation` and `FontAlignment` MUST be modelled as declared values and passed to layout ([12]) as effective values. | P0 | M1 | U |
| FR-TXT-049 | `DefaultRunProperties` (`a:defRPr`) MUST exist on every paragraph property set and MUST take part in run inheritance as in section 6.1.2. | P1 | M1 | U |

### 4.4 Bullets and automatic numbering

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-060 | Bullets MUST be modelled as four independent groups (colour, size, typeface, kind), each nullable and each inheriting independently (section 6.1.3). | P0 | M1 | U |
| FR-TXT-061 | `Bullet.Character` MUST hold any non-empty string and MUST round-trip it unchanged. | P0 | M1 | U, R |
| FR-TXT-062 | `Bullet.AutoNumber` MUST accept every `ST_TextAutonumberScheme` value (41 in ECMA-376-1:2016) and a `StartAt` of 1–32767. | P0 | M1 | U |
| FR-TXT-063 | `Bullet.Picture` MUST reference its image through `ImageReference` ([14]) so the image is deduplicated and its relationship is managed by the image collection. | P1 | M1 | R |
| FR-TXT-064 | `BulletSize.Percent` MUST accept 25 %–400 % and `BulletSize.Points` 1–4000 pt. | P0 | M1 | U |
| FR-TXT-065 | `GetEffectiveBullet()` MUST return the effective kind, character or scheme, start value, colour or follows-text flag, size, typeface or follows-text flag, the computed number and label for automatic numbering, and `IsVisible`. | P0 | M1 | U |
| FR-TXT-066 | `IsVisible` MUST be false for a paragraph whose agent text is empty (no run text, no field, no math), because PowerPoint draws no bullet on an empty paragraph. | P0 | M1 | U, V |
| FR-TXT-067 | Automatic numbers MUST follow the sequence algorithm of section 6.2 (per text body, per level, with its restart rules). | P0 | M1 | U |
| FR-TXT-068 | The label formatter MUST produce the label of section 6.3 for every scheme and every value 1–32767, deterministically and without host culture data. | P0 | M1 | U |
| FR-TXT-069 | Values outside the range of a scheme's counting system (for example circled numbers above 20) MUST fall back as defined in section 6.3. | P1 | M1 | U |
| FR-TXT-070 | `AutoNumberScheme.Unknown` MUST round-trip its token and MUST number like `arabicPeriod`, reporting PS1109 once per token. | P1 | M1 | U |
| FR-TXT-071 | `ApplyDefaultIndents()` SHOULD set `MarginLeft` = 228600 + 457200 × level EMU and `Indent` = −228600 EMU on a bulleted paragraph (the default hanging indent of the built-in PowerSharp template), leaving declared values elsewhere in the chain untouched. | P2 | M1 | U |

### 4.5 Run properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-080 | `RunProperties` MUST expose every `a:rPr` attribute and child of section 5.3 as nullable declared values; the same type MUST be used for `a:rPr`, `a:defRPr` and `a:endParaRPr`. | P0 | M1 | U |
| FR-TXT-081 | `Size` MUST accept 1–4000 pt; values with finer precision than 0.01 pt MUST be rounded half away from zero to 0.01 pt. | P0 | M1 | U |
| FR-TXT-082 | `Underline` MUST support all 18 `ST_TextUnderlineType` values; `Strike` and `Caps` MUST support their three values each. | P0 | M1 | U |
| FR-TXT-083 | `Spacing` MUST accept −4000 to 4000 pt and `KerningMinSize` 0–4000 pt, both in 0.01 pt steps. | P0 | M1 | U |
| FR-TXT-084 | `Baseline` setters MUST accept −100 % to 100 % (superscript positive, subscript negative); readers MUST keep any `ST_Percentage` value. | P1 | M1 | U |
| FR-TXT-085 | Each of the four font slots MUST hold a `TextFont` with typeface, PANOSE, pitch family and character set; typefaces `+mj-lt`, `+mn-lt`, `+mj-ea`, `+mn-ea`, `+mj-cs` and `+mn-cs` MUST be recognized as theme references. | P0 | M1 | U |
| FR-TXT-086 | `Fill`, `Outline` and `Effects` MUST use the models of [10] and MUST round-trip every fill choice (`a:noFill`, `a:solidFill`, `a:gradFill`, `a:blipFill`, `a:pattFill`, `a:grpFill`), `a:ln`, `a:effectLst` and `a:effectDag`. | P0 | M1 | R |
| FR-TXT-087 | `Highlight` MUST hold a `ColorSpec` ([04], [08]) including its colour transforms. | P1 | M1 | U |
| FR-TXT-088 | `UnderlineLine` and `UnderlineFill` MUST distinguish "follows text" (`a:uLnTx`, `a:uFillTx`), an explicit line or fill, and not declared. | P1 | M1 | U |
| FR-TXT-089 | `ClickHyperlink` and `HoverHyperlink` MUST use the hyperlink model of [07]; range behaviour is in section 4.9. | P0 | M1 | U |
| FR-TXT-090 | `RightToLeft` (`a:rtl`) MUST be modelled as a declared value and passed to bidi processing ([12]). | P1 | M1 | U |
| FR-TXT-091 | Proofing and tagging attributes (`kumimoji`, `normalizeH`, `noProof`, `dirty`, `err`, `smtClean`, `smtId`, `bmk`) MUST round-trip; `dirty`, `err`, `smtClean` and `smtId` MUST report their schema defaults (true, false, true, 0) as effective values when absent. | P0 | M1 | R |
| FR-TXT-092 | `RunProperties.ClearAll()` and `RunFormatPatch.Clear` MUST remove declared values so the properties inherit again, without touching preserved extension content. | P0 | M1 | U |

### 4.6 Text styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-110 | `ListStyle` MUST hold an optional default level and nine optional levels and MUST be used for shape list styles, master text styles, the notes text style and the presentation default text style. | P0 | M1 | U |
| FR-TXT-111 | Slide masters MUST expose `MasterTextStyles` with `Title`, `Body` and `Other` list styles mapped to `p:txStyles`. | P0 | M1 | U, R |
| FR-TXT-112 | Notes masters MUST expose `NotesTextStyle` mapped to `p:notesStyle`, and the presentation MUST expose `DefaultTextStyle` mapped to `p:defaultTextStyle`. | P0 | M1 | U, R |
| FR-TXT-113 | `GetOrCreateLevel` MUST create an empty level property set without changing any effective value; `ClearLevel` MUST remove the level. | P0 | M1 | U |
| FR-TXT-114 | A `lvl` attribute found inside a list-style level MUST be preserved but MUST NOT change which level the property set describes. | P2 | M1 | R |
| FR-TXT-115 | Placeholder shapes on layouts and masters MUST expose their `a:lstStyle` as editable `ListStyle` objects, so templates can change inherited text formatting at every level. | P0 | M1 | U |
| FR-TXT-116 | `ListStyle.Materialize(level, context)` MUST return the `EffectiveParagraphProperties` a paragraph at that level would get in that context (master, layout or shape), so template editors can preview a level without a paragraph. | P1 | M1 | U |

### 4.7 Effective values

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-130 | `Run.GetEffective()`, `Paragraph.GetEffective()`, `GetEffectiveBullet()` and `TextBody.GetEffective()` MUST resolve every property through the chains of section 6.1 and MUST return immutable snapshots without null members except those typed as optional. | P0 | M1 | U |
| FR-TXT-131 | Run properties MUST resolve in this order: run, paragraph `a:pPr/a:defRPr`, shape list style, layout placeholder list style, master placeholder list style, shape-style font reference, master text style chosen by placeholder type, presentation default text style, theme font resolution, built-in default (section 6.1.2). | P0 | M1 | U |
| FR-TXT-132 | Paragraph properties MUST resolve in this order: paragraph, shape list style, layout placeholder list style, master placeholder list style, master text style, presentation default text style, built-in default (section 6.1.3). | P0 | M1 | U |
| FR-TXT-133 | At each list style of a chain the resolver MUST consult only the paragraph's level (`a:lvl{n+1}pPr`). `a:defPPr` MUST be kept and written back but MUST NOT contribute to effective values; `Explain` MUST report it as ignored. | P0 | M1 | U |
| FR-TXT-134 | Exactly one presentation-wide text style MUST apply, chosen as in section 6.1.6: title style for `title` and `ctrTitle`; body style for `body`, `subTitle`, `obj` and the content placeholder types; other style for table cells only; notes style for title and content placeholders on notes slides and the notes master; the presentation default text style for `dt`, `ftr`, `sldNum`, `hdr` and shapes that are not placeholders. | P0 | M1 | U |
| FR-TXT-135 | Placeholder levels MUST follow the placeholder chain of [07] (slide placeholder, matching layout placeholder, matching master placeholder); a missing link MUST skip that level without error. | P0 | M1 | U |
| FR-TXT-136 | A shape with `p:style` MUST contribute the font collection (major or minor) and colour of its `a:fontRef` at the shape-style level of the run chain ([08]). | P0 | M1 | U, V |
| FR-TXT-137 | Table-cell text bodies MUST insert the table-style text level supplied by [13] between the cell's own list style and the master text style. | P0 | M1 | U |
| FR-TXT-138 | Theme typeface references MUST resolve to the theme's major or minor Latin, East Asian or complex-script typeface ([08]); an empty theme typeface MUST resolve to an empty `Typeface` with `ThemeReference` kept, leaving script-specific resolution to [12]. | P0 | M1 | U |
| FR-TXT-139 | Body properties MUST resolve through the placeholder chain for placeholders and to the built-in defaults otherwise, and the autofit choice MUST inherit as a whole (section 6.1.5). | P0 | M1 | U |
| FR-TXT-140 | Built-in defaults MUST be those of section 6.1.7; the default language MUST come from `TextOptions.DefaultLanguage`. | P0 | M1 | U |
| FR-TXT-141 | Every effective value MUST explain itself: `Explain(property)` MUST return each chain level visited with its `SourceLevel`, the contributing node's ref and the value found there (FR-ARC-030). | P0 | M1 | U |
| FR-TXT-142 | Effective text values MUST be cached per (node, property group) with the presentation version (FR-ARC-031) and MUST be safe to compute concurrently on an unmodified presentation. | P0 | M1 | U |
| FR-TXT-143 | End-of-paragraph run properties, fields and line breaks MUST resolve with the same chain as a run at the paragraph's level. | P0 | M1 | U |
| FR-TXT-144 | Text on slide layouts and masters MUST resolve with the chain starting at that layout or master shape. | P0 | M1 | U |
| FR-TXT-145 | The resolver MUST apply every entry of the deviation register (section 6.9) marked "follow Office". | P0 | M1 | U, V |
| FR-TXT-146 | Enhancement: `Explain` results MUST serialize to JSON (`property`, `value`, chain of `{level, ref, value}`), so an agent can answer "why is this text 18 pt and red" without reading XML. | P1 | M1 | U |
| FR-TXT-147 | Enhancement: `RemoveRedundantFormatting(scope)` MUST remove declared run and paragraph values that equal the value the element would inherit without them, leaving effective values and rendering unchanged, and MUST report the number of removed declarations. | P2 | M1 | U |

### 4.8 Fields

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-160 | `TextField` MUST model `a:fld` with its id, type token, cached text, run properties and optional paragraph properties. | P0 | M1 | U, R |
| FR-TXT-161 | `FieldType` MUST recognize `slidenum`, `datetime`, `datetime1`–`datetime13`, `datetimeFigureOut`, `header` and `footer`, and MUST keep any other token as `FieldKind.Unknown`. | P0 | M1 | U |
| FR-TXT-162 | `slidenum` MUST evaluate to the slide's 1-based position plus `firstSlideNum − 1` with hidden slides counted (section 6.4.1); on a notes slide to the number of its slide; on masters and layouts to `‹#›`. | P0 | M1 | U |
| FR-TXT-163 | Date-time fields MUST take the current time from the options' `TimeProvider` (01 §7) in its local time zone and format it with the pattern for the field number and the run's effective language (section 6.4.2). | P0 | M1 | U |
| FR-TXT-164 | The date-time pattern table MUST cover at least the languages of section 6.4.3 and MUST fall back from the full tag to its language subtag, then to `en-US`. | P1 | M1 | U |
| FR-TXT-165 | `datetime` and `datetimeFigureOut` MUST format like `datetime1` for the language. | P1 | M1 | U |
| FR-TXT-166 | `header` and `footer` fields MUST evaluate to the header or footer text of the containing slide's header/footer settings ([07]), or to the cached text when none is set. | P2 | M1 | U |
| FR-TXT-167 | Unknown field types MUST evaluate to their cached text and MUST round-trip unchanged. | P0 | M1 | R |
| FR-TXT-168 | On save, cached field text MUST be refreshed according to `TextOptions.FieldCache`: `SlideNumbers` (default) refreshes `slidenum` fields only, `All` also refreshes date-time, header and footer fields, `None` writes cached text unchanged. | P0 | M1 | U, R |
| FR-TXT-169 | Rendering and DeckView MUST use evaluated values for known field types and cached values for unknown types (RR-TXT-010). | P0 | M2 | U, V |
| FR-TXT-170 | `Paragraph.AppendField` and `TextRange.InsertField` MUST create a field with a deterministic id, the given type, run properties copied from the run at the insertion point and cached text evaluated at creation. | P0 | M1 | U |
| FR-TXT-171 | Field text MUST change only through `CachedText`; text-editing APIs MUST treat a field as one atomic item. | P0 | M1 | U |
| FR-TXT-172 | `FieldContext` MUST carry the slide number, slide count, `TimeProvider`, header and footer texts and the effective language, so callers can evaluate fields outside rendering. | P1 | M1 | U |

### 4.9 Hyperlinks in runs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-190 | `TextRange.SetHyperlink(click, hover)` MUST split runs at the range boundaries and set the hyperlinks on every run and field in the range; `null` MUST remove them. | P0 | M1 | U |
| FR-TXT-191 | Range operations MUST NOT set hyperlinks on line breaks or end-of-paragraph properties; hyperlinks read there MUST be preserved. | P1 | M1 | R |
| FR-TXT-192 | `GetHyperlinkRanges()` MUST treat adjacent runs with equal hyperlinks as one link and MUST return each link's agent-text range, target and display text. | P1 | M1 | U |
| FR-TXT-193 | Hyperlink equality for normalization and link ranges MUST compare resolved targets and action properties, never relationship IDs. | P0 | M1 | U |
| FR-TXT-194 | Effective colour and underline of hyperlinked text MUST follow section 6.10. | P0 | M2 | V |
| FR-TXT-195 | Cloning or moving runs between slides or presentations MUST carry hyperlinks through the importer of 01 §6.1 so their relationships are recreated in the target part. | P0 | M1 | R |

### 4.10 Language and proofing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-210 | `Language` and `AlternateLanguage` MUST round-trip any string read from a file; API setters MUST accept only well-formed RFC 5646 tags (`ArgumentException`; PSA1106 in operations). | P0 | M1 | U |
| FR-TXT-211 | `TextRange.SetLanguage(tag, alternate)` MUST set `lang` (and `altLang` when given) on every run, break and field in the range, and on the end-of-paragraph properties when the range reaches a paragraph end. | P0 | M1 | U |
| FR-TXT-212 | When run text changes through an editing API, `err` and `dirty` MUST be removed from that run so proofing tools re-check it (absent `dirty` means true). | P1 | M1 | U |
| FR-TXT-213 | `NoProof` MUST be settable per range and MUST round-trip. | P1 | M1 | U |
| FR-TXT-214 | Splitting a run MUST copy every declared property and preserved extension to both halves except `bmk`, which stays on the first half. | P1 | M1 | U |
| FR-TXT-215 | Enhancement: `TagLanguages(scope, options)` MUST set `lang` on runs whose effective language is only the built-in default, using the dominant Unicode script of the run and a script-to-language map (default in section 6.11), and MUST NOT change runs that declare or inherit a language from the document. | P2 | M1 | U |

### 4.11 Editing operations

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-230 | `TextBody.SetText` MUST split its input into paragraphs at `\r\n`, `\n`, `\r` and U+2029 and into line breaks at U+000B and U+2028, and MUST apply the formatting-reuse rules of section 6.6.1. | P0 | M1 | U |
| FR-TXT-231 | The `Paragraph.Text` setter MUST replace the paragraph's items with runs and line breaks formatted like its first run (or like its end-of-paragraph properties when it has no run) and MUST throw if the value contains a paragraph separator. | P0 | M1 | U |
| FR-TXT-232 | `TextRange.SetText` MUST replace the range contents with text formatted like the run containing the range start; for an empty range at a paragraph start, like the first run; in an empty paragraph, like the end-of-paragraph properties. | P0 | M1 | U |
| FR-TXT-233 | Inserting text at an offset MUST take the formatting of the character before the offset, or of the character after it at a paragraph start (section 6.6.2). | P0 | M1 | U |
| FR-TXT-234 | `TextRange.Delete` across paragraph boundaries MUST merge the first and last affected paragraphs, keeping the first paragraph's properties and the last paragraph's end-of-paragraph properties (section 6.6.3). | P0 | M1 | U |
| FR-TXT-235 | `TextRange.ApplyRunFormat` MUST split runs at the range boundaries, apply the patch to every run, break and field in the range, and MUST NOT change anything outside the range. | P0 | M1 | U |
| FR-TXT-236 | `TextRange.ClearRunFormat` MUST remove the listed declared properties within the range so they inherit again. | P0 | M1 | U |
| FR-TXT-237 | Range APIs MUST reject a range that splits a field, a math item, a preserved inline item or a surrogate pair with `ArgumentException` (PSA1103 in operations). | P0 | M1 | U |
| FR-TXT-238 | `Paragraph.SplitAt(offset)` MUST insert a paragraph after the current one with copies of the paragraph properties and end-of-paragraph properties, move the items after the offset into it, and keep the current paragraph's end-of-paragraph properties. | P0 | M1 | U |
| FR-TXT-239 | `Paragraph.MergeWithNext()` MUST append the next paragraph's items, adopt the next paragraph's end-of-paragraph properties and keep the current paragraph's properties. | P0 | M1 | U |
| FR-TXT-240 | `InsertParagraph(index, text, formatFrom)` MUST copy paragraph and end-of-paragraph properties from the neighbour selected by `FormatSource` (`Neighbor`: the previous paragraph, or the next one at index 0; `None`: nothing declared). | P0 | M1 | U |
| FR-TXT-241 | `IncreaseLevel()` and `DecreaseLevel()` MUST change `Level` by one within 0–8 and MUST leave indentation to the list styles unless the paragraph declares margins, as PowerPoint's indent commands do. | P1 | M1 | U |
| FR-TXT-242 | `TextBody.ApplyRunFormat` and `ApplyParagraphFormat` MUST apply a patch to every paragraph, run, break, field and end-of-paragraph property set of the body; the same methods on shapes, slides and table ranges MUST apply it to every text body they contain (bulk formatting). | P0 | M1 | U |
| FR-TXT-243 | `TextRange.CopyFormatFrom(source, includeParagraph)` MUST copy the declared run properties of the source range's first run onto the target range, and with `includeParagraph` also the paragraph properties (format painter). | P1 | M1 | U |
| FR-TXT-244 | Editing APIs MUST keep preserved extension content of untouched runs and MUST copy it to both halves of a split run. | P0 | M1 | R |
| FR-TXT-245 | Editing APIs MUST mark the body layout-dirty, so a save with `ITextFitService` recomputes autofit, and MUST NOT change `normAutofit` values themselves. | P0 | M1 | U |
| FR-TXT-246 | `Materialize(scope)` MUST copy effective run and paragraph values into declared values on the selected elements so they stop depending on their masters and layouts. | P1 | M1 | U |
| FR-TXT-247 | Copying paragraphs or ranges between text bodies MUST offer `PasteMode.KeepSourceFormatting` (materialize first) and `PasteMode.UseDestinationStyles` (copy declared values only). | P1 | M1 | U |
| FR-TXT-248 | Enhancement: `ReplaceOptions.PreserveCase` MUST adapt a literal replacement's case to the match (all upper, all lower, title case). | P2 | M1 | U |
| FR-TXT-249 | Enhancement: `ApplyTypography(scope, options)` MUST, when requested, convert straight quotes, apostrophes, `--`, `...` and the spacing before `:;!?` in French to typographic forms for each run's language, reporting every change. Quotation marks are the delimiters of Unicode CLDR 49; the apostrophe is U+2019; `--` becomes an en dash; the French space is U+202F, also inside guillemets that the same call writes. Left as they are: marks of inches and feet after a digit, longer rows of hyphens or full stops, `-->`, `<--`, command line options such as `--help`, and signs inside a word such as `10:30` or a URL. | P2 | M6 | U |
| FR-TXT-250 | Every text editing API that an operation of section 12 mirrors MUST call the shared operations engine (FR-ARC-090). | P0 | M1 | U |
| FR-TXT-251 | Enhancement: `TextBody.SetMarkdown` MUST accept the Markdown subset of [38] section 9 (paragraphs, strong and emphasis, inline code spans, strikethrough, links, nested bullet and ordered lists mapped to levels and bullets) and map it onto paragraphs and runs over the existing formatting (section 6.6.5). | P1 | M1 | U |
| FR-TXT-252 | Enhancement: `TextBody.ToMarkdown` MUST produce the same subset, such that `SetMarkdown(ToMarkdown())` leaves agent text, levels, bullets, bold, italic, strikethrough, code font and links unchanged. | P1 | M1 | U |

### 4.12 Run normalization

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-270 | `NormalizeRuns` MUST merge adjacent runs whose declared run properties are equal under section 6.7 and MUST remove runs with empty text, never merging across line breaks, fields, math items or preserved inline items. | P0 | M1 | U |
| FR-TXT-271 | By default normalization MUST ignore `dirty`, `err`, `smtClean` and `smtId` when comparing and MUST treat `lang`, `altLang`, `noProof`, `bmk` and all formatting as significant; `RunNormalizationOptions.IgnoredProperties` MUST let callers change that set. | P0 | M1 | U |
| FR-TXT-272 | Normalization MUST NOT change agent text, the effective formatting of any character, fields or math items, and MUST report the numbers of merged and removed runs. | P0 | M1 | U |
| FR-TXT-273 | Runs with different preserved extension content MUST NOT be merged. | P0 | M1 | U |
| FR-TXT-274 | Normalization MUST be available on paragraphs, text bodies, shapes, slides and presentations, and as the `normalizeRuns` operation. | P0 | M1 | U |
| FR-TXT-275 | Enhancement: with `MergeEquivalentEffective`, runs whose declared values differ but whose effective values are identical MUST be merged, keeping the first run's declarations. | P2 | M1 | U |

### 4.13 Search, replace and highlight

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-290 | `FindText` MUST search the agent text of every paragraph in the selected scopes (section 6.8.1) and MUST return matches in document order with refs usable as operation targets. | P0 | M1 | U |
| FR-TXT-291 | Literal search MUST use ordinal comparison, or ordinal ignore-case comparison when `MatchCase` is false, independent of the host culture. | P0 | M1 | U |
| FR-TXT-292 | `WholeWords` MUST accept a match only when the characters before and after it are not word characters (General_Category L, M, N or Pc from the generated Unicode tables). | P0 | M1 | U |
| FR-TXT-293 | Regex search MUST use `System.Text.RegularExpressions` with `RegexOptions.CultureInvariant`, `IgnoreCase` when `MatchCase` is false and the configured timeout, and MUST NOT use `RegexOptions.Compiled`. | P0 | M1 | U |
| FR-TXT-294 | Matches MUST be found across run boundaries within a paragraph and MUST NOT span paragraphs; `\n` in a pattern MUST match a line break. | P0 | M1 | U |
| FR-TXT-295 | Field cached text MUST be searched only with `IncludeFields`; math items MUST never match and MUST break matches. | P1 | M1 | U |
| FR-TXT-296 | Scopes MUST cover slides, notes slides, layouts, masters, the notes master and the handout master, and within them grouped shapes, table cells, SmartArt text ([18]) and, with `IncludeCharts`, chart titles and data-label text ([16]). | P0 | M1 | U |
| FR-TXT-297 | `ReplaceText` MUST apply non-overlapping matches per paragraph from last to first, format each replacement like the run containing its match start, and treat `\n` in a replacement as a paragraph break and `\v` as a line break (section 6.8.3). | P0 | M1 | U |
| FR-TXT-298 | Regex replacements MUST support `$n`, `${name}`, `$0` and `$$` substitutions. | P0 | M1 | U |
| FR-TXT-299 | Matches that would split or partly cover a field, math item or preserved inline item MUST be skipped and reported in `Skipped` with the reason. | P0 | M1 | U |
| FR-TXT-300 | `HighlightText` MUST set, or with a `null` colour remove, `a:highlight` on exactly the matched characters by splitting runs, and MUST return the number of highlighted matches. | P0 | M1 | U |
| FR-TXT-301 | Replace and highlight MUST be atomic per call: on a timeout or limit no paragraph is changed, and `RegexMatchTimeoutException` MUST surface as `PowerSharpException` (PSA1105 in operations). | P0 | M1 | U |
| FR-TXT-302 | `MaxMatches` MUST bound search and replace work; reaching it MUST stop the search and add a `LimitReached` entry, which `FindText` reports in `TextSearchResult.Skipped`. | P0 | M1 | U |
| FR-TXT-303 | Each match MUST carry a context snippet of up to 40 UTF-16 units on each side, never cut inside a surrogate pair. | P1 | M1 | U |
| FR-TXT-304 | Enhancement: `FindText(IReadOnlyList<string> patterns, options)` MUST search several patterns in one pass and return per-pattern results, for glossary checks and redaction (chapter 40). `MaxMatches` MUST count the matches of all patterns together. | P2 | M1 | U |

### 4.14 Text projections

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-320 | `GetAgentText()` MUST produce the agent text of section 6.5 deterministically, and every offset-based API and ref range MUST use it. | P0 | M1 | U |
| FR-TXT-321 | `GetPlainText(options)` MUST join paragraphs with `ParagraphSeparator`, render line breaks as `LineBreak`, render fields as cached or evaluated text, render math as UnicodeMath linear format, as LaTeX ([19]) or not at all, and prefix bullet labels when `IncludeBullets` is set. | P0 | M1 | U |
| FR-TXT-322 | With `IncludeBullets`, plain text MUST render character bullets as the bullet string plus U+0020, automatic numbers as their label plus U+0020, picture bullets as U+2022 plus U+0020, and indent each paragraph by two spaces per level. | P1 | M1 | U |
| FR-TXT-323 | Agent text and plain text MUST NOT depend on the host culture, time zone or platform. | P0 | M1 | U |
| FR-TXT-324 | `TextRange.ToRef()` MUST return the canonical ref with a paragraph-level range when the range lies in one paragraph and a body-level range otherwise. | P0 | M1 | U |

### 4.15 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-TXT-001 | Public text model types MUST follow API1–API12 (01 §12): sealed classes, `IReadOnlyList<T>` plus mutation methods, `Length`/`Angle`/`Ratio` units and nullable declared values. | P0 | M1 | A |
| IR-TXT-002 | The inline item hierarchy and the `Bullet`, `BulletColor`, `BulletSize`, `BulletTypeface`, `UnderlineLine`, `UnderlineFill` and `Autofit` hierarchies MUST be closed (internal base constructors) so switch expressions over them are exhaustive. | P0 | M1 | A |
| IR-TXT-003 | Text APIs in the document core MUST NOT require `PowerSharp.Text` or `PowerSharp.Rendering`; layout-dependent members (measurement, autofit recompute, column split, paragraph images) MUST be extension members in `PowerSharp.Rendering` ([12]). | P0 | M1 | A |
| IR-TXT-004 | Effective-value records MUST be immutable and MUST NOT expose model nodes through which callers could write into an inherited level. | P0 | M1 | A |
| IR-TXT-005 | `TextRange` MUST detect use after a mutation of its text body (version mismatch) and throw `InvalidOperationException`. | P0 | M1 | U |
| IR-TXT-006 | `TextSearchOptions`, `PlainTextOptions`, `RunNormalizationOptions`, `TextOptions` and `MarkdownTextOptions` MUST be sealed records validated on construction (IR-ARC-005). | P0 | M1 | U |

## 5. Serialization mapping

PPTX mapping only; PPT and ODP mappings of the same model members are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). "Default" is the value used when the attribute is absent at every level of the chain; an absent attribute itself always means "inherit" (section 6.1). Element and attribute names are those of ECMA-376-1:2016 §21.1.2 unless prefixed otherwise.

### 5.1 Body properties (`a:bodyPr`, `CT_TextBodyProperties`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-001 | `a:bodyPr` MUST be read as the first child of `p:txBody`/`a:txBody`; a missing `a:bodyPr` MUST be repaired with empty properties and PS1101; writers MUST always write `a:bodyPr`, as `<a:bodyPr/>` when nothing is declared. | P0 | M1 | R, C |
| SR-TXT-002 | `@rot` (`ST_Angle`) MUST map to `Rotation`; default 0. | P0 | M1 | R |
| SR-TXT-003 | `@spcFirstLastPara` MUST map to `SpaceFirstLastParagraph`; default false. | P1 | M1 | R |
| SR-TXT-004 | `@vertOverflow` tokens `overflow`, `ellipsis`, `clip` MUST map to `TextVerticalOverflow`; default `overflow`. | P0 | M1 | R |
| SR-TXT-005 | `@horzOverflow` tokens `overflow`, `clip` MUST map to `TextHorizontalOverflow`; default `overflow`. | P1 | M1 | R |
| SR-TXT-006 | `@vert` tokens `horz`, `vert`, `vert270`, `wordArtVert`, `eaVert`, `mongolianVert`, `wordArtVertRtl` MUST map to `VerticalTextKind`; default `horz`. | P0 | M1 | R |
| SR-TXT-007 | `@wrap` tokens `none`, `square` MUST map to `TextWrapping`; default `square`. | P0 | M1 | R |
| SR-TXT-008 | `@lIns`, `@tIns`, `@rIns`, `@bIns` (`ST_Coordinate32`, EMU) MUST map to the four insets; defaults 91440, 45720, 91440 and 45720 EMU. | P0 | M1 | R |
| SR-TXT-009 | `@numCol` (`ST_TextColumnCount`) MUST map to `ColumnCount`; default 1; values outside 1–16 MUST be clamped with PS1103. | P0 | M1 | R |
| SR-TXT-010 | `@spcCol` (`ST_PositiveCoordinate32`) MUST map to `ColumnSpacing`; default 0. | P0 | M1 | R |
| SR-TXT-011 | `@rtlCol` MUST map to `RightToLeftColumns`; default false. | P1 | M1 | R |
| SR-TXT-012 | `@fromWordArt` MUST map to `FromWordArt`; default false. | P1 | M1 | R |
| SR-TXT-013 | `@anchor` tokens `t`, `ctr`, `b`, `just`, `dist` MUST map to `TextAnchor`; default `t`. | P0 | M1 | R |
| SR-TXT-014 | `@anchorCtr` MUST map to `AnchorCenter`; default false. | P0 | M1 | R |
| SR-TXT-015 | `@forceAA` MUST map to `ForceAntialias`; default false. | P2 | M1 | R |
| SR-TXT-016 | `@upright` MUST map to `Upright`; default false. | P1 | M1 | R |
| SR-TXT-017 | `@compatLnSpc` MUST map to `CompatibleLineSpacing`; default false. | P1 | M1 | R |
| SR-TXT-018 | Boolean attributes of text elements MUST be read as `xsd:boolean` (`true`, `false`, `1`, `0`) and written as `1` or `0`, as PowerPoint writes them. | P0 | M1 | R |
| SR-TXT-019 | Writers MUST write only declared attributes, in schema declaration order. | P0 | M1 | R |
| SR-TXT-020 | Writers MUST order `a:bodyPr` children as `a:prstTxWarp`, autofit choice, `a:scene3d`, `a:sp3d` or `a:flatTx`, `a:extLst`. | P0 | M1 | C |
| SR-TXT-021 | `a:noAutofit` MUST map to `Autofit.None`. | P0 | M1 | R |
| SR-TXT-022 | `a:normAutofit` MUST map to `Autofit.Normal`; `@fontScale` (`ST_TextFontScalePercentOrPercentString`, 1000–100000 or `1%`–`100%`, default 100 %) and `@lnSpcReduction` (`ST_TextSpacingPercentOrPercentString`, default 0) MUST be read and written only when declared. | P0 | M1 | R |
| SR-TXT-023 | `a:spAutoFit` MUST map to `Autofit.Shape`. | P0 | M1 | R |
| SR-TXT-024 | When more than one autofit choice element is present, the reader MUST keep the first, drop the others and report PS1103. | P2 | M1 | U |
| SR-TXT-025 | `a:prstTxWarp@prst` (`ST_TextShapeType`, 41 tokens from `textNoShape` to `textCascadeDown`) MUST map to `TextWarp.Preset`; an unknown token MUST map to `Unknown` and be written back unchanged. | P0 | M1 | R |
| SR-TXT-026 | `a:prstTxWarp/a:avLst/a:gd` (`@name`, `@fmla`) MUST map to `TextWarp.Adjustments` using the guide model of [09] and MUST be written in read order. | P0 | M1 | R |
| SR-TXT-027 | `a:scene3d` and `a:sp3d` MUST map to the 3D models of [10]; `a:flatTx@z` (`ST_Coordinate`, default 0) MUST map to `Text3DSpec.Flat`. | P1 | M1 | R |
| SR-TXT-028 | `a:bodyPr/a:extLst` MUST be preserved at the extension-list anchor and re-emitted last. | P0 | M1 | R |

### 5.2 Paragraph properties (`a:pPr`, `a:defPPr`, `a:lvl1pPr`–`a:lvl9pPr`, `CT_TextParagraphProperties`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-040 | `@marL` and `@marR` (`ST_TextMargin`, 0–51206400 EMU) MUST map to `MarginLeft` and `MarginRight`; default 0. | P0 | M1 | R |
| SR-TXT-041 | `@lvl` (`ST_TextIndentLevelType`, 0–8) MUST map to `Level` on paragraph `a:pPr`; values above 8 MUST be clamped to 8 with PS1102; inside list styles the attribute MUST be preserved without effect. | P0 | M1 | R |
| SR-TXT-042 | `@indent` (`ST_TextIndent`, −51206400 to 51206400 EMU) MUST map to `Indent`; default 0. | P0 | M1 | R |
| SR-TXT-043 | `@algn` tokens `l`, `ctr`, `r`, `just`, `justLow`, `dist`, `thaiDist` MUST map to `TextAlignment`; default `l`. | P0 | M1 | R |
| SR-TXT-044 | `@defTabSz` (`ST_Coordinate32`) MUST map to `DefaultTabSize`; default 914400 EMU. | P0 | M1 | R |
| SR-TXT-045 | `@rtl` MUST map to `RightToLeft`; default false. | P0 | M1 | R |
| SR-TXT-046 | `@eaLnBrk` MUST map to `EastAsianLineBreak`; default true. | P0 | M1 | R |
| SR-TXT-047 | `@fontAlgn` tokens `auto`, `t`, `ctr`, `base`, `b` MUST map to `FontAlignment`; default `auto`. | P1 | M1 | R |
| SR-TXT-048 | `@latinLnBrk` MUST map to `LatinLineBreak`; default false. | P0 | M1 | R |
| SR-TXT-049 | `@hangingPunct` MUST map to `HangingPunctuation`; default true, as in Office ([MS-OI29500] 2.1.1406(d)). | P1 | M1 | R |
| SR-TXT-050 | `a:lnSpc`, `a:spcBef` and `a:spcAft` (`CT_TextSpacing`) MUST map to `LineSpacing`, `SpaceBefore` and `SpaceAfter`, with `a:spcPct@val` (`ST_TextSpacingPercentOrPercentString`) as a percentage and `a:spcPts@val` (`ST_TextSpacingPoint`, 0–158400) as points; defaults 100 %, 0 pt and 0 pt. | P0 | M1 | R |
| SR-TXT-051 | Writers MUST order paragraph-property children as `a:lnSpc`, `a:spcBef`, `a:spcAft`, bullet colour, bullet size, bullet typeface, bullet kind, `a:tabLst`, `a:defRPr`, `a:extLst`. | P0 | M1 | C |
| SR-TXT-052 | `a:tabLst/a:tab` (`@pos` `ST_Coordinate32`, `@algn` `l`, `ctr`, `r`, `dec`) MUST map to `TabStops`; an absent `@pos` MUST read as 0 and an absent `@algn` as `l`; writers MUST write both attributes. | P0 | M1 | R |
| SR-TXT-053 | `<a:tabLst/>` MUST map to an empty declared list and an absent `a:tabLst` to `null`. | P1 | M1 | R |
| SR-TXT-054 | More than 32 `a:tab` elements MUST be kept in the model with PS1104; writers MUST write the first 32 and report PS1104 again. | P2 | M1 | U |
| SR-TXT-055 | `a:defRPr` MUST map to `DefaultRunProperties` with the run mapping of section 5.3. | P0 | M1 | R |
| SR-TXT-056 | `a:pPr/a:extLst` MUST be preserved and re-emitted last. | P0 | M1 | R |
| SR-TXT-057 | `a:buClrTx` MUST map to `BulletColor.FollowText` and `a:buClr` (one `EG_ColorChoice`) to `BulletColor.Explicit`. | P0 | M1 | R |
| SR-TXT-058 | `a:buSzTx` MUST map to `BulletSize.FollowText`, `a:buSzPct@val` (`ST_TextBulletSizePercent`, 25000–400000 or `25%`–`400%`) to `BulletSize.Percent`, and `a:buSzPts@val` (`ST_TextFontSize`) to `BulletSize.Points`. | P0 | M1 | R |
| SR-TXT-059 | `a:buFontTx` MUST map to `BulletTypeface.FollowText` and `a:buFont` (`CT_TextFont`) to `BulletTypeface.Explicit`. | P0 | M1 | R |
| SR-TXT-060 | `a:buNone` MUST map to `Bullet.None`. | P0 | M1 | R |
| SR-TXT-061 | `a:buAutoNum` MUST map to `Bullet.AutoNumber` with `@type` (`ST_TextAutonumberScheme`, 41 tokens) and `@startAt` (`ST_TextBulletStartAtNum`, 1–32767, default 1); an absent `@startAt` MUST not be written back. | P0 | M1 | R |
| SR-TXT-062 | `a:buChar@char` MUST map to `Bullet.Character`. | P0 | M1 | R |
| SR-TXT-063 | `a:buBlip/a:blip` MUST map to `Bullet.Picture` through the image collection ([14]), with blip children mapped by [10]. | P1 | M1 | R |
| SR-TXT-064 | When two choices of one bullet group are present, the reader MUST keep the first and report PS1103. | P2 | M1 | U |

### 5.3 Run properties (`a:rPr`, `a:defRPr`, `a:endParaRPr`, `CT_TextCharacterProperties`)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-080 | `@kumimoji` MUST map to `Kumimoji`; default false. | P1 | M1 | R |
| SR-TXT-081 | `@lang` and `@altLang` (`ST_TextLanguageID`) MUST map to `Language` and `AlternateLanguage`, read and written verbatim without case normalization. | P0 | M1 | R |
| SR-TXT-082 | `@sz` (`ST_TextFontSize`, 100–400000 in 1/100 pt) MUST map to `Size`; default 1800. | P0 | M1 | R |
| SR-TXT-083 | `@b` and `@i` MUST map to `Bold` and `Italic`; default false. | P0 | M1 | R |
| SR-TXT-084 | `@u` tokens `none`, `words`, `sng`, `dbl`, `heavy`, `dotted`, `dottedHeavy`, `dash`, `dashHeavy`, `dashLong`, `dashLongHeavy`, `dotDash`, `dotDashHeavy`, `dotDotDash`, `dotDotDashHeavy`, `wavy`, `wavyHeavy`, `wavyDbl` MUST map to `TextUnderline`; default `none`. | P0 | M1 | R |
| SR-TXT-085 | `@strike` tokens `noStrike`, `sngStrike`, `dblStrike` MUST map to `TextStrike`; default `noStrike`. | P0 | M1 | R |
| SR-TXT-086 | `@kern` (`ST_TextNonNegativePoint`, 0–400000) MUST map to `KerningMinSize`; default: no kerning (section 6.9). | P0 | M1 | R |
| SR-TXT-087 | `@cap` tokens `none`, `small`, `all` MUST map to `TextCaps`; default `none`. | P0 | M1 | R |
| SR-TXT-088 | `@spc` (`ST_TextPoint`, −400000 to 400000) MUST map to `Spacing`; default 0. | P0 | M1 | R |
| SR-TXT-089 | `@normalizeH` MUST map to `NormalizeHeight`; default false. | P2 | M1 | R |
| SR-TXT-090 | `@baseline` (`ST_Percentage`, integer thousandths or percent string) MUST map to `Baseline`; default 0. | P0 | M1 | R |
| SR-TXT-091 | `@noProof` MUST map to `NoProof`; default false. | P1 | M1 | R |
| SR-TXT-092 | `@dirty` (default true), `@err` (default false), `@smtClean` (default true) and `@smtId` (`xsd:unsignedInt`, default 0) MUST map to `Dirty`, `SpellingError`, `SmartTagClean` and `SmartTagId` and MUST be written only when declared. | P0 | M1 | R |
| SR-TXT-093 | `@bmk` MUST map to `Bookmark`. | P2 | M1 | R |
| SR-TXT-094 | Writers MUST order run-property children as `a:ln`, fill choice, effect choice, `a:highlight`, `a:uLnTx` or `a:uLn`, `a:uFillTx` or `a:uFill`, `a:latin`, `a:ea`, `a:cs`, `a:sym`, `a:hlinkClick`, `a:hlinkMouseOver`, `a:rtl`, `a:extLst`. | P0 | M1 | C |
| SR-TXT-095 | `a:ln` MUST map to `Outline`, `EG_FillProperties` to `Fill` and `EG_EffectProperties` to `Effects` with the mappings of [10]. | P0 | M1 | R |
| SR-TXT-096 | `a:highlight` (`CT_Color`) MUST map to `Highlight`. | P1 | M1 | R |
| SR-TXT-097 | `a:uLnTx` MUST map to `UnderlineLine.FollowText`, `a:uLn` (`CT_LineProperties`) to `UnderlineLine.Explicit`, `a:uFillTx` to `UnderlineFill.FollowText` and `a:uFill` (one `EG_FillProperties`) to `UnderlineFill.Explicit`. | P1 | M1 | R |
| SR-TXT-098 | `a:latin`, `a:ea`, `a:cs` and `a:sym` (`CT_TextFont`) MUST map to the four font slots with `@typeface` (required), `@panose` (20 hexadecimal digits), `@pitchFamily` (default 0) and `@charset` (default 1). | P0 | M1 | R |
| SR-TXT-099 | `@charset` and `@pitchFamily` are `xsd:byte`: readers MUST convert negative values by adding 256 (PowerPoint writes charset 134 as `-122`), and writers MUST write values above 127 as the value minus 256. | P0 | M1 | R |
| SR-TXT-100 | A `CT_TextFont` without `@typeface` MUST read as an empty typeface with PS1103. | P2 | M1 | U |
| SR-TXT-101 | `a:hlinkClick` and `a:hlinkMouseOver` (`CT_Hyperlink`) MUST map to `ClickHyperlink` and `HoverHyperlink`; their attributes, `a:snd` and extensions MUST use the hyperlink mapping of [07]. | P0 | M1 | R |
| SR-TXT-102 | `a:rtl` (`CT_Boolean`, `@val` default true) MUST map to `RightToLeft`, so `<a:rtl/>` reads as true. | P1 | M1 | R |
| SR-TXT-103 | `a:rPr/a:extLst` MUST be preserved and re-emitted last. | P0 | M1 | R |

### 5.4 Text body, paragraphs and inline items

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-120 | `p:txBody` and `a:txBody` (`CT_TextBody`: `a:bodyPr`, `a:lstStyle`?, `a:p`+) MUST map to `TextBody`; writers MUST write `<a:lstStyle/>` when the list style declares nothing, as PowerPoint does. | P0 | M1 | R |
| SR-TXT-121 | A text body without `a:p` MUST be repaired with one empty paragraph and PS1101; writers MUST always write at least one `a:p`. | P0 | M1 | R |
| SR-TXT-122 | `a:p` (`CT_TextParagraph`: `a:pPr`?, `EG_TextRun`*, `a:endParaRPr`?) MUST map to `Paragraph`; writers MUST write `a:pPr` and `a:endParaRPr` when they declare anything or were present in the source. | P0 | M1 | R |
| SR-TXT-123 | `a:r` (`CT_RegularTextRun`: `a:rPr`?, `a:t`) MUST map to `Run`; a missing `a:t` MUST read as empty text with PS1103. | P0 | M1 | R |
| SR-TXT-124 | `a:t` content MUST be read with every whitespace character preserved (no trimming or normalization, whatever `xml:space` says) and written with XML escaping of `&`, `<` and `>` only, without `xml:space`. | P0 | M1 | R |
| SR-TXT-125 | CR, LF, CRLF, U+2028 and U+2029 found inside `a:t` MUST be converted to `LineBreak` items with PS1105. | P1 | M1 | U |
| SR-TXT-126 | `a:br` (`CT_TextLineBreak`: `a:rPr`?) MUST map to `LineBreak`. | P0 | M1 | R |
| SR-TXT-127 | `a:fld` (`CT_TextField`: `@id` `ST_Guid` required, `@type` optional, `a:rPr`?, `a:pPr`?, `a:t`?) MUST map to `TextField`; writers MUST write the id as an upper-case braced GUID. | P0 | M1 | R |
| SR-TXT-128 | A field with a missing or malformed `@id` MUST get a new deterministic id with PS1107; a missing `@type` MUST read as an unknown type with an empty token and MUST be written back without `@type`. | P1 | M1 | U |
| SR-TXT-129 | `a:endParaRPr` MUST map to `Paragraph.EndProperties`. | P0 | M1 | R |
| SR-TXT-130 | `a14:m` (namespace `http://schemas.microsoft.com/office/drawing/2010/main`) as a child of `a:p` MUST map to `MathItem`; the shape-level `mc:AlternateContent` that PowerPoint writes around shapes containing math is handled by [19] and [06]. | P0 | M1 | R |
| SR-TXT-131 | Inline items MUST be read and written in document order. | P0 | M1 | R |

### 5.5 List styles and PresentationML text styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-140 | `a:lstStyle` (`CT_TextListStyle`: `a:defPPr`?, `a:lvl1pPr`? … `a:lvl9pPr`?, `a:extLst`?) MUST map to `ListStyle`, each level with the paragraph mapping of section 5.2, written in that order. | P0 | M1 | R |
| SR-TXT-141 | `p:txStyles` (`CT_SlideMasterTextStyles`: `p:titleStyle`?, `p:bodyStyle`?, `p:otherStyle`?, `p:extLst`?) on `p:sldMaster` MUST map to `MasterTextStyles`; missing children MUST read as empty list styles and MUST not be written back unless they declare something. | P0 | M1 | R |
| SR-TXT-142 | `p:notesStyle` on `p:notesMaster` MUST map to `NotesTextStyle`. | P0 | M1 | R |
| SR-TXT-143 | `p:defaultTextStyle` on `p:presentation` MUST map to `Presentation.DefaultTextStyle`, written by the presentation-part writer of [21] with this mapping. | P0 | M1 | R |
| SR-TXT-144 | `Presentation.Create()` MUST populate `p:defaultTextStyle` and the built-in master's `p:txStyles` with the PowerSharp-authored styles of section 6.1.8. | P0 | M1 | U |

### 5.6 Value forms, conformance and preservation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TXT-160 | Percentage attributes (`ST_TextSpacingPercentOrPercentString`, `ST_TextFontScalePercentOrPercentString`, `ST_TextBulletSizePercent`, `ST_Percentage`) MUST accept integer thousandths and percent strings (`"92.5%"`, invariant culture) in both conformance classes; writers MUST write integers for Transitional and percent strings for Strict output ([21] chooses the class). | P0 | M1 | R |
| SR-TXT-161 | The Strict DrawingML namespace (`http://purl.oclc.org/ooxml/drawingml/main`) MUST be read with the same mapping and written when Strict conformance is requested. | P1 | M1 | R |
| SR-TXT-162 | Out-of-range numeric values MUST be clamped into the schema range in the model with PS1103, and the original lexical value MUST be written back while the property is not edited. | P1 | M1 | R |
| SR-TXT-163 | Unknown attributes on text elements, including attributes in other namespaces, MUST be preserved as attribute payloads and re-emitted on the same element. | P0 | M1 | R |
| SR-TXT-164 | Unknown child elements of text elements MUST be preserved at their anchors (01 §6.4) and re-emitted in place. | P0 | M1 | R |
| SR-TXT-165 | `mc:Ignorable` declarations and `mc:AlternateContent` blocks inside text elements MUST go through MCE processing ([06]) before mapping and MUST be re-emitted with the chosen and fallback branches intact. | P0 | M1 | R |
| SR-TXT-166 | Rewritten text parts MUST use the prefixes `a`, `p`, `r`, `a14` and `mc` as PowerPoint does and MUST be byte-identical for identical models (C8). | P0 | M1 | R |
| SR-TXT-167 | Enumeration values held as `Unknown` MUST be written back with their raw token. | P0 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 Effective-value resolution

#### 6.1.1 Chain levels

The resolver (01 §6.3, S01.06) walks these levels, strongest first. A level that does not exist for the element is skipped. `SourceLevel` names are those of 01 T01.06.01; the shape-style level reports `Theme` with the detail `fontRef` until E01 adds a dedicated member.

| # | Level | `SourceLevel` | Exists for |
|---|---|---|---|
| 1 | Run, break or field `a:rPr`; end-of-paragraph `a:endParaRPr` | `Declared` | Run properties |
| 2 | Paragraph `a:pPr` (paragraph properties) and `a:pPr/a:defRPr` (run properties) | `Declared` | All paragraphs |
| 3 | Shape's own `a:lstStyle`: `a:lvl{n+1}pPr` (`a:defPPr` is kept but does not count, FR-TXT-133) | `ListStyle` | All text bodies |
| 4 | Table-style text level ([13]) | `ListStyle` | Table cells |
| 5 | Layout placeholder `a:lstStyle` (same level rule) | `Layout` | Slide placeholders with a matching layout placeholder |
| 6 | Master placeholder `a:lstStyle` (same level rule) | `Master` | Slide and layout placeholders with a matching master placeholder |
| 7 | Shape style `p:style/a:fontRef` (font collection and colour) | `Theme` (detail `fontRef`) | Shapes with `p:style`; run properties only |
| 8 | Master text style chosen by section 6.1.6 (same level rule) | `MasterTextStyle` | Text for which section 6.1.6 chooses one |
| 9 | Presentation `p:defaultTextStyle` (same level rule) | `PresentationDefault` | Text for which section 6.1.6 chooses the default text style |
| 10 | Theme font resolution of `+mj-*`/`+mn-*` typefaces ([08]) | `Theme` | Typeface properties |
| 11 | Built-in defaults (section 6.1.7) | `BuiltInDefault` | All properties |

The paragraph level *n* is the paragraph's own `lvl` (default 0); list-style levels never change it (FR-TXT-114).

#### 6.1.2 Run properties

For each run property *p* (size, bold, italic, underline, strike, caps, spacing, kerning threshold, baseline, language, alternate language, each font slot, fill, outline, effects, highlight, underline line, underline fill, right-to-left flag, kumimoji, normalize-height, no-proof):

1. Return the run's declared value if present.
2. Else the paragraph's `a:pPr/a:defRPr` value.
3. Else walk levels 3–9; at each list style take `a:lvl{n+1}pPr/a:defRPr`. At level 7 only the font slots (Latin, East Asian, complex script take `+mj-*` or `+mn-*` from `a:fontRef@idx`) and the fill (solid colour of the `a:fontRef` colour child) apply.
4. Else the built-in default.
5. If the result is a typeface reference (`+mj-lt` and so on), resolve it at level 10 against the theme of the element's master ([08]) and keep both the declared reference and the resolved typeface in `ResolvedTextFont`.

Fill, outline and effects are resolved as whole groups: a level that declares any fill choice supplies the complete fill. Colours stay unresolved (`ColorSpec`); scheme colours are mapped through the slide's colour map at render time ([08]). Hyperlinks are not inherited: only level 1 can supply them.

#### 6.1.3 Paragraph and bullet properties

Each paragraph property (margins, indent, alignment, default tab size, the four flags, font alignment, line spacing, space before, space after, tab stops) walks levels 2, 3, 4, 5, 6, 8, 9, 11 with the level rule of section 6.1.1. Tab stops resolve as a whole list (the first level that declares `a:tabLst` wins). The bullet colour, size, typeface and kind are four independent properties walked the same way. Then:

- `FollowText` colour, size and typeface take the effective values of the paragraph's first run with text, or of the end-of-paragraph properties when the paragraph has no run; a gradient fill contributes its first stop colour.
- `IsVisible` is false when the effective kind is `None` or the paragraph's agent text is empty (FR-TXT-066).
- For automatic numbering, `Number` and `Label` come from sections 6.2 and 6.3.

#### 6.1.4 Body properties

Body properties walk: the shape's `a:bodyPr` (level 1), the layout placeholder's `a:bodyPr` (level 5), the master placeholder's `a:bodyPr` (level 6), built-in defaults (level 11). Shapes that are not placeholders go straight from their own `a:bodyPr` to the defaults. Table cells use their own `a:bodyPr` for warp and vertical type only; cell margins and anchoring come from `a:tcPr` ([13]).

#### 6.1.5 Autofit

The autofit choice is one property: the first level of section 6.1.4 that contains any of `a:noAutofit`, `a:normAutofit`, `a:spAutoFit` supplies the whole choice, including `fontScale` and `lnSpcReduction`. If no level declares one, the effective value is `Autofit.None`.

#### 6.1.6 Master text style selection

| Element | Master-level style |
|---|---|
| Placeholder `title`, `ctrTitle` | `p:titleStyle` |
| Placeholder `body`, `subTitle`, `obj`, `chart`, `tbl`, `clipArt`, `dgm`, `media`, `pic`, and `p:ph` without `type` (which means `obj`) | `p:bodyStyle` |
| Placeholder `dt`, `ftr`, `sldNum`, `hdr` | none: `p:defaultTextStyle` (level 9) |
| Shapes that are not placeholders, on slides, layouts and masters | none: `p:defaultTextStyle` (level 9) |
| Table cells | `p:otherStyle` |
| Title and content placeholders on a notes slide or the notes master | `p:notesStyle` |
| Text on the handout master | none (go to level 9) |

The master is the one the slide's layout uses; for layouts and masters it is the master itself. Exactly one presentation-wide style applies: a value that the chosen style does not declare comes from the built-in defaults, not from `p:defaultTextStyle` (measured in PowerPoint 2019, D-160).

#### 6.1.7 Built-in defaults

| Property | Default |
|---|---|
| Size | 18 pt |
| Bold, italic, kumimoji, normalize height, no proof, right-to-left | false |
| Underline, strike, caps | none |
| Character spacing, baseline | 0 |
| Kerning | off |
| Language | `TextOptions.DefaultLanguage` (default `en-US`) |
| Latin, East Asian, complex-script typeface | `+mn-lt`, `+mn-ea`, `+mn-cs`; symbol: none |
| Fill | solid scheme colour `tx1` |
| Outline, effects, highlight, hyperlinks | none |
| Underline line and fill | follow text |
| Level | 0 |
| Margins, indent | 0 |
| Alignment | left, or right when the paragraph runs right to left |
| Default tab size | 914400 EMU (1 inch) |
| East Asian line break, hanging punctuation | true |
| Latin line break, right-to-left | false |
| Font alignment | auto |
| Line spacing | 100 % |
| Space before, space after | 0 pt |
| Bullet | none; colour, size and typeface follow text |
| Tab stops | none |
| Body properties | the defaults of section 5.1 |

#### 6.1.8 Default text styles for new presentations

`Presentation.Create()` uses PowerSharp-authored styles (clean-room rule 5): a default text style and master text styles with a 44 pt major-font title, body levels in the minor font at 28, 24, 20, 18, 18, 18, 18, 18 and 18 pt with character bullets and 0.25-inch hanging indents stepping by 0.5 inch, and an other style at 18 pt. The authored values live in `src/PowerSharp/Resources/Defaults/TextStyles.xml` and are reviewed in E11.

### 6.2 Automatic numbering sequence

Numbering is computed per text body (never across shapes or table cells) over paragraphs in order. State per level *l* in 0–8: `counter[l]` (empty or an integer), `scheme[l]`, `start[l]`.

1. For each paragraph *i* with effective level *l*, effective bullet *B* and visibility *V* (section 6.1.3):
2. If *B* is `AutoNumber(S, A)`, the paragraph *continues* when `counter[l]` is set, `scheme[l] = S` and `start[l] = A`.
   - If *V* is false (an empty paragraph): no number; clear `counter[d]` for every *d* > *l*, and `counter[l]` too unless the paragraph continues.
   - Else, if it continues, `counter[l] += 1`; otherwise `counter[l] = A`, `scheme[l] = S`, `start[l] = A`. The number is `counter[l]`; clear `counter[d]` for every *d* > *l*.
3. Else clear `counter[d]` for every *d* ≥ *l*, whether the paragraph is empty or not.

So a deeper-level paragraph never resets its parent level, a shallower paragraph restarts every deeper level, and changing the scheme or start value starts a new sequence. These rules follow PowerPoint (D-161) and are checked by TR-TXT-006.

### 6.3 Autonumber labels

The label is the number in the scheme's counting system plus its punctuation. Punctuation forms: `ParenBoth` = `(x)`, `ParenR` = `x)`, `Period` = `x.`, `Plain` = `x`, `Minus` = `x-`; `Db` (double-byte) forms use full-width digits and U+FF0E for the period. Alphabetic systems use the repeated-letter form above their alphabet size (alphabet *a* of size *k*: value *n* gives letter `a[(n−1) mod k]` repeated `(n−1) div k + 1` times, so 27 is `aa`). The number of an alphabetic system is first reduced to `((n−1) mod P)+1`, where the period *P* is 780 for Latin, Thai and Devanagari letters, 392 for Arabic and Hebrew letters, and 32767 otherwise; "1–32767" in the rows means after that reduction. The rows follow PowerPoint (D-161).

| `ST_TextAutonumberScheme` | Counting system | 1, 2, 3 | Range, then fallback |
|---|---|---|---|
| `alphaLcParenBoth`, `alphaLcParenR`, `alphaLcPeriod` | Latin a–z, repeated letters | (a) b) c. | 1–32767 |
| `alphaUcParenBoth`, `alphaUcParenR`, `alphaUcPeriod` | Latin A–Z, repeated letters | (A) B) C. | 1–32767 |
| `arabicParenBoth`, `arabicParenR`, `arabicPeriod`, `arabicPlain` | Decimal | (1) 2) 3. 4 | 1–32767 |
| `romanLcParenBoth`, `romanLcParenR`, `romanLcPeriod` | Lower-case Roman, subtractive; values ≥ 4000 prefix one `m` per thousand | (i) ii) iii. | 1–32767 |
| `romanUcParenBoth`, `romanUcParenR`, `romanUcPeriod` | Upper-case Roman, as above | (I) II) III. | 1–32767 |
| `circleNumDbPlain` | Circled digits U+2460–U+2473 | ① ② ③ | 1–20, then decimal |
| `circleNumWdBlackPlain` | Negative circled digits U+2776–U+277F (drawn by PowerPoint in Wingdings) | ❶ ❷ ❸ | repeats every 10 |
| `circleNumWdWhitePlain` | Circled sans-serif digits U+2780–U+2789 (drawn by PowerPoint in Wingdings) | ➀ ➁ ➂ | repeats every 10 |
| `arabicDbPeriod`, `arabicDbPlain` | Full-width decimal U+FF10–U+FF19 | １． ２ | 1–32767 |
| `ea1ChsPeriod`, `ea1ChsPlain` | CSS `simp-chinese-informal` to 99, then digit by digit with U+25CB as zero; the period is U+002E | 一. 二 | 1–32767 |
| `ea1ChtPeriod`, `ea1ChtPlain` | CSS `trad-chinese-informal` to 19, then digit by digit with U+25CB as zero; the period is U+002E | 一. 二 | 1–32767 |
| `ea1JpnChsDbPeriod` | 1–9, then digit by digit with U+25CB as zero; the period is U+FF0E | 一． | 1–32767 |
| `ea1JpnKorPeriod`, `ea1JpnKorPlain` | 1–9, then digit by digit with U+25CB as zero; the period is U+002E | 一. 二 | 1–32767 |
| `arabic1Minus` | 28 Arabic letters in hijāʾī order from U+0623, repeated letters | أ- ب- ت- | *P* = 392 |
| `arabic2Minus` | Arabic letters in abjad order, ending ض غ ظ, repeated letters | أ- ب- ج- | *P* = 392 |
| `hebrew2Minus` | Hebrew letters א–ת; above 22, one ת per full 22 and then the letter for the rest (23 is תא) | א- ב- ג- | *P* = 392 |
| `thaiAlphaParenBoth`, `thaiAlphaParenR`, `thaiAlphaPeriod` | Ready-made `thai-alphabetic` letters, repeated letters | (ก) ข) ค. | 1–32767 |
| `thaiNumParenBoth`, `thaiNumParenR`, `thaiNumPeriod` | Thai digits U+0E50–U+0E59 | (๑) ๒) ๓. | 1–32767 |
| `hindiAlphaPeriod` | 16 Devanagari vowels U+0905–U+0914, repeated letters | अ. आ. इ. | *P* = 780 |
| `hindiAlpha1Period` | 34 Devanagari consonants U+0915–U+0939 without U+0929, U+0931 and U+0934, repeated letters | क. ख. ग. | *P* = 780 |
| `hindiNumPeriod`, `hindiNumParenR` | Devanagari digits U+0966–U+096F | १. २) | 1–32767 |

The label is a logical string; right-to-left schemes are reordered by the bidi algorithm at layout ([12]).

### 6.4 Fields

#### 6.4.1 Slide number

`slidenum` = `firstSlideNum` (from `p:presentation@firstSlideNum`, default 1) + the zero-based index of the slide in presentation order, counting hidden slides. On a notes slide it is the number of the slide the notes belong to. On masters, layouts, the notes master and the handout master it is `‹#›` (U+2039, `#`, U+203A). The number is written in ASCII digits.

#### 6.4.2 Date and time patterns

Patterns use .NET custom date and time format syntax with invariant digits; month and day names come from the generated CLDR tables, never from `CultureInfo` (constraint C7). `en-US` patterns (the examples of ECMA-376-1:2016 for `a:fld`):

| Field | Pattern | Example |
|---|---|---|
| `datetime`, `datetimeFigureOut`, `datetime1` | `M/d/yyyy` | 10/12/2006 |
| `datetime2` | `dddd, MMMM d, yyyy` | Thursday, October 12, 2006 |
| `datetime3` | `d MMMM yyyy` | 12 October 2006 |
| `datetime4` | `MMMM d, yyyy` | October 12, 2006 |
| `datetime5` | `d-MMM-yy` | 12-Oct-06 |
| `datetime6` | `MMMM yy` | October 06 |
| `datetime7` | `MMM-yy` | Oct-06 |
| `datetime8` | `M/d/yyyy h:mm tt` | 10/12/2006 4:28 PM |
| `datetime9` | `M/d/yyyy h:mm:ss tt` | 10/12/2006 4:28:34 PM |
| `datetime10` | `HH:mm` | 16:28 |
| `datetime11` | `HH:mm:ss` | 16:28:34 |
| `datetime12` | `h:mm tt` | 4:28 PM |
| `datetime13` | `h:mm:ss tt` | 4:28:34 PM |

#### 6.4.3 Languages

The generated table `FieldDateTimePatterns` holds 13 patterns per language for at least: `en-US`, `en-GB`, `en-AU`, `en-CA`, `de-DE`, `de-CH`, `fr-FR`, `fr-CA`, `es-ES`, `es-MX`, `it-IT`, `pt-BR`, `pt-PT`, `nl-NL`, `sv-SE`, `da-DK`, `nb-NO`, `fi-FI`, `pl-PL`, `cs-CZ`, `sk-SK`, `hu-HU`, `ro-RO`, `bg-BG`, `el-GR`, `tr-TR`, `ru-RU`, `uk-UA`, `he-IL`, `ar-SA`, `hi-IN`, `th-TH`, `vi-VN`, `id-ID`, `ja-JP`, `zh-CN`, `zh-TW`, `ko-KR`, `hr-HR`, `sl-SI`, `et-EE`, `lv-LV`, `lt-LT`, `ca-ES`. Patterns are authored by the team from PowerPoint output observed on team-created files (clean-room rule 5) and stored in `src/PowerSharp/Resources/Fields/DateTimePatterns.json`; names come from CLDR. Lookup: exact tag, then language subtag (`de-AT` → `de-DE` entry for `de`), then `en-US`. The observations are recorded in `docs/research/field-patterns`; PowerPoint 2019 writes 03:06 as `03:06` for `datetime10` and `datetime11`, so both pad the hour. The table also uses `L` for a month name that stands alone and `TT` for the English AM or PM, and lists the formats that PowerPoint writes with English names. The padding of the day and the month and the PM designators come from CLDR, and where PowerPoint's names differ from CLDR's the CLDR name is written. Era, calendar and digit systems other than Gregorian with ASCII digits are P2 (open question 4).

#### 6.4.4 Cache refresh

At save, the writer evaluates fields with a `FieldContext` built from the deck and `SaveOptions.Time` (`TimeProvider`) and writes the result into `a:t` for the field kinds selected by `TextOptions.FieldCache` (FR-TXT-168). The default refreshes only slide numbers, which are a pure function of the deck structure, so output stays deterministic without a fixed clock.

### 6.5 Agent text and offsets

Agent text is the string an agent sees in DeckView `text` fields and the coordinate space of every range.

| Item | Agent text |
|---|---|
| `Run` | Its text |
| `LineBreak` | `\n` (U+000A) |
| `TextField` | Its cached text (stable between reads and writes; evaluated values appear separately in DeckView) |
| `MathItem` | `$` + LaTeX + `$` for inline math, `$$` + LaTeX + `$$` for display math ([19]); U+FFFC before [19] is available |
| `PreservedInline` | U+FFFC |

A paragraph's agent text is the concatenation of its items. A body's agent text joins paragraphs with `\n`, so the body offset of paragraph *k* is the sum of the lengths of paragraphs 0…*k*−1 plus *k*. Offsets are UTF-16 code units. A range boundary that falls strictly inside a field, a math token or a surrogate pair is rejected (PSA1103). DeckView lists fields and math with their exact agent-text ranges, so a `$` typed in normal text is never confused with math.

### 6.6 Editing semantics

#### 6.6.1 Setting text

`TextBody.SetText(text, KeepFormatting)`:

1. Split `text` into paragraph texts T₀…Tₘ₋₁ at `\r\n`, `\n`, `\r`, U+2029; split each Tⱼ into segments at U+000B and U+2028.
2. Let O₀…Oₙ₋₁ be the existing paragraphs. Paragraph *j* uses template Oₘᵢₙ₍ⱼ,ₙ₋₁₎: clone its paragraph properties and end-of-paragraph properties; the run properties are a clone of the template's first run with text, else of its end-of-paragraph properties.
3. Each segment becomes a run with the template run properties; segment boundaries become `LineBreak` items with the same properties.
4. Fields, math and preserved inline items of the old paragraphs are removed.
5. With `ClearFormatting`, steps 2–3 copy nothing (pure inheritance). An empty string yields one empty paragraph that uses O₀.

#### 6.6.2 Inserting text

Text inserted at offset *o* in a paragraph takes the run properties of the item that ends at *o* (a run, field or line break); at *o* = 0 it takes those of the first item, and in an empty paragraph those of the end-of-paragraph properties. Inserted text is merged into an adjacent run when that run has equal properties; otherwise it becomes a new run. A hyperlink on the source properties is kept only when both neighbours of *o* carry the same hyperlink, so typing after a link does not extend it.

#### 6.6.3 Deleting

Deleting a range removes the covered characters and items. Runs left empty are removed. If the range crosses one or more paragraph separators, the first and last affected paragraphs are merged (first paragraph's properties, last paragraph's end-of-paragraph properties) and fully covered paragraphs in between are removed. Invariant 1 then applies.

#### 6.6.4 Range formatting

`ApplyRunFormat(range, patch)` splits the run at each range boundary (FR-TXT-214 copy rules), then applies the patch to every run, field and line break fully inside the range. The end-of-paragraph properties of a paragraph are patched when the range covers that paragraph's separator or ends at the end of the last paragraph. The operation never merges runs; callers may call `NormalizeRuns` afterwards (the `formatText` operation does so by default).

#### 6.6.5 Markdown subset

| Markdown | Model |
|---|---|
| Paragraph (blank-line separated) | Paragraph |
| Hard line break (two trailing spaces or backslash before newline) | `LineBreak` |
| `-`, `*` or `+` list item; nesting by indentation | Paragraph at level = depth; bullet from the list styles, or `Character("•")` when they give none |
| `1.` ordered item | Level = depth; `AutoNumber(arabicPeriod, first number)` |
| `**text**` or `__text__` | Bold |
| `*text*` or `_text_` | Italic |
| `~~text~~` | Strike single |
| Code span | Latin and complex-script font = `MarkdownTextOptions.CodeFont` (default `Consolas`) |
| `[text](url "title")` | Click hyperlink with tooltip |
| Backslash escapes, entity references | Literal characters (CommonMark 0.31.2 rules) |
| Anything else (headings, tables, images, HTML) | Literal text, with a `MarkdownIgnored` warning in the result |

`ToMarkdown` writes the inverse, escaping Markdown metacharacters in run text. A list level that no item of the level above precedes cannot be expressed in Markdown and is written as deep as the open lists allow.

### 6.7 Run normalization

Two adjacent runs merge when their declared run properties are equal after removing the ignored set (FR-TXT-271). Equality is structural: scalar members by value; `TextFont` by all four members; `FillSpec`, `LineSpec`, `EffectSpec` and `ColorSpec` by the structural equality of [10] and [04]; hyperlinks by resolved target and action properties (FR-TXT-193); preserved extension payloads by canonical XML text. The merged run keeps the first run's properties and appends the second run's text. Runs whose text is empty are removed. Normalization runs per paragraph in one pass and is idempotent.

### 6.8 Search, replace and highlight

#### 6.8.1 Searchable text

Per paragraph: agent text in which each field is replaced by its cached text when `IncludeFields` is set and by U+FFFC otherwise, and each math item and preserved inline item by U+FFFC. Literal patterns containing U+FFFC are rejected. A match that includes a U+FFFC position, or whose replacement would split a field, is skipped with the item kind as reason. Paragraphs are visited in document order: slides in presentation order (each followed by its notes slide when `Notes` is selected), then layouts, masters, notes master and handout master; within a slide, shapes in z-order depth-first through groups, table cells row by row, SmartArt nodes in data-model order, chart text last.

#### 6.8.2 Whole words

A match at [s, e) is accepted when the code point before *s* (if any) and the code point at *e* (if any) are not word characters. Word characters are General_Category L*, M*, N* and Pc, read from the UCD subset tables in `PowerSharp.Primitives`. This is a property of the boundary, so patterns that begin or end with punctuation (`C++`) still match whole.

#### 6.8.3 Applying replacements

1. Compute all matches for the whole scope first (non-overlapping, left to right; an empty match advances by one code point). Timeouts or `MaxMatches` stop here, before any change.
2. For each paragraph, apply its matches from last to first:
   a. Take the run properties of the item containing the match start.
   b. Delete the matched range (section 6.6.3 without paragraph merging, since matches never span paragraphs).
   c. Insert the replacement at the start with a clone of those properties; `\n` splits the paragraph at that point (the new paragraph copies paragraph and end-of-paragraph properties) and `\v` inserts a `LineBreak`.
3. Report replaced and skipped matches with refs computed against the text after the change.

Highlighting computes matches the same way and applies `ApplyRunFormat` with `Highlight` to each match range.

### 6.9 PowerPoint deviation register

The register lists where PowerPoint behaviour and ECMA-376 text differ or ECMA-376 is silent. T11.03.05 reads the [MS-OI29500] entry of every element in section 5, adds a row for each documented deviation, and records the evidence (an [MS-OI29500] entry or a team-created reference file rendered by PowerPoint). Rows marked "to verify" are working assumptions until that task closes.

| # | Element or behaviour | ECMA-376 | PowerPoint | PowerSharp | Status |
|---|---|---|---|---|---|
| 1 | `a:rPr@kern` | Absent means kerning at all sizes | `kern="0"` turns kerning off; text without `kern` at any level is not kerned | Follow Office | verified, PowerPoint 2019 |
| 2 | Bullets on empty paragraphs | Silent | No bullet drawn | Follow Office (FR-TXT-066) | verified, PowerPoint 2019 |
| 3 | Hyperlinked run colour and underline | Silent | Theme `hlink` colour unless the colour source is `tx`; always a single underline, whatever `u` declares; a hover hyperlink alone does the same | Follow Office (section 6.10) | verified, PowerPoint 2019 |
| 4 | `a:pPr/a:defRPr` on slide paragraphs | Defines paragraph defaults | Honoured, between the run and the shape's list style | Apply (level 2) | verified, PowerPoint 2019 |
| 5 | `a:defPPr` inside list styles | Defines defaults | Ignored in every list style and text style ([MS-OI29500] 2.1.1383(a), 2.1.1387(a)) | Follow Office: keep, do not apply (FR-TXT-133) | verified, PowerPoint 2019 |
| 6 | `p:style/a:fontRef` position in the chain | Silent | Overrides master text styles, overridden by list styles | Level 7 | verified, PowerPoint 2019 |
| 7 | `algn` in right-to-left paragraphs | "Left margin" | A declared value is absolute (`l` is the left edge); without one at any level the text aligns right | Follow Office | verified, PowerPoint 2019 |
| 8 | `datetime` and `datetimeFigureOut` | Rendering application default | Formats like `datetime1` | Follow Office | verified, PowerPoint 2019 |
| 9 | Unknown field types | Silent | Show cached text | Follow Office | verified, PowerPoint 2019 |
| 10 | `bodyPr@spcFirstLastPara` | Space before the first and after the last paragraph ignored when absent | Absent or 0 drops the space before the first paragraph, 1 draws it; the space after the last was not measured | Follow Office; drawing in [12] | verified, PowerPoint 2019 (first paragraph) |
| 11 | More than 32 tab stops | Schema allows 32 | Refuses the file | Keep, write 32 (SR-TXT-054) | verified, PowerPoint 2019 |
| 12 | Text colour where no level declares a fill | Scheme colour `tx1` (section 6.1.7) | A paragraph of level 9 for which no style has `a:lvl9pPr` is drawn black (000000), although `tx1` maps to a dark colour that is not black, and the object model reports no font name | Keep `tx1`; open | measured, PowerPoint 2019 (inheritance matrix, T11.23.03) |

### 6.10 Hyperlink text appearance

When a run (or field) has an effective click hyperlink:

- Fill: the theme `hlink` scheme colour, unless the hyperlink colour source ([07], `ahyp:hlinkClr@val="tx"`) says "use text colour", in which case the run's own effective fill applies. Visited state is not tracked; static outputs use `hlink`.
- Underline: always single, whatever `u` declares (register row 3).
- A run with only a hover hyperlink looks the same, as PowerPoint 2019 draws it (`OfficeDeviations.HoverHyperlinkChangesAppearance` switches it off).
- A link without a target (an empty `r:id`, or `ppaction://noaction`) counts too. A bullet that follows the text keeps the fill of the run.

### 6.11 Script-to-language map (Enhancement)

Default map for `TagLanguages` (FR-TXT-215), keyed by the dominant ISO 15924 script of the run: `Cyrl` → `ru-RU`, `Grek` → `el-GR`, `Hebr` → `he-IL`, `Arab` → `ar-SA`, `Thai` → `th-TH`, `Hang` → `ko-KR`, `Hira` and `Kana` → `ja-JP`, `Deva` → `hi-IN`, `Beng` → `bn-IN`, `Taml` → `ta-IN`, `Telu` → `te-IN`, `Knda` → `kn-IN`, `Mlym` → `ml-IN`, `Gujr` → `gu-IN`, `Guru` → `pa-IN`, `Geor` → `ka-GE`, `Armn` → `hy-AM`, `Ethi` → `am-ET`, `Khmr` → `km-KH`, `Laoo` → `lo-LA`, `Mymr` → `my-MM`, `Sinh` → `si-LK`, `Tibt` → `bo-CN`. `Latn` and `Hani` alone are ambiguous and are not tagged unless the caller's map says so. The entries of the caller's map go before the default ones and leave the others in force. The dominant script is that of most characters, the first one of equals; common and inherited characters do not count. Where Han is dominant and kana or Hangul stands in the same run, that script decides, because it tells the language whatever the counts are.

## 7. Rendering rules

These rules state what rendered text must show; layout geometry is in [12](12-fonts-text-layout.md) and display-list construction in [24](24-scene-construction.md).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-TXT-001 | Renderers MUST use effective values (section 6.1) for every text property and MUST NOT read declared values directly. | P0 | M2 | V |
| RR-TXT-002 | An empty paragraph MUST render no bullet and MUST occupy one line whose height comes from its end-of-paragraph run properties. | P0 | M2 | V |
| RR-TXT-003 | Character bullets MUST render with the effective bullet typeface, size and colour; picture bullets MUST render their image at the effective bullet size ([12]). | P0 | M2 | V |
| RR-TXT-004 | Automatic numbers MUST render the label of section 6.3 for the number of section 6.2. | P0 | M2 | V |
| RR-TXT-005 | Runs whose effective fill is `noFill` MUST be laid out and take space but MUST draw no glyph fill; their outline, if any, MUST still draw. | P0 | M2 | V |
| RR-TXT-006 | A run outline (`a:ln`) MUST stroke the glyph outlines with the line properties of [10] above the glyph fill. | P1 | M2 | V |
| RR-TXT-007 | Underlines MUST use the effective underline line and fill, falling back to the run's fill when they follow text; strikethrough MUST use the run's fill. | P0 | M2 | V |
| RR-TXT-008 | Highlight MUST paint the highlight colour behind the run's glyphs over the line band computed in [12], below all glyphs of that line. | P1 | M2 | V |
| RR-TXT-009 | Hyperlinked text MUST render with the colour and underline of section 6.10. | P0 | M2 | V |
| RR-TXT-010 | Fields MUST render evaluated values for known types (slide number at render time, date and time from the render options' `TimeProvider`) and cached text for unknown types; `RenderOptions.Fields = Cached` MUST render cached text for every field. | P0 | M2 | V |
| RR-TXT-011 | Run effects (`a:effectLst`, `a:effectDag`) MUST apply to the run's glyph layer as specified in [10] and [03] §4.5. | P1 | M2 | V |
| RR-TXT-012 | Gradient, pattern and picture fills of runs MUST be mapped over the box of each laid-out line, not per glyph, per run or per text body: from the bullet to the last character that is not white space, and from the ascent to the descent. All runs of a line share the box. Measured in PowerPoint 16.0 build 20625 for gradient fills (left to right and top to bottom, wrapped lines, two run sizes); pattern and picture fills use the same box. | P1 | M2 | V |
| RR-TXT-013 | Digits in runs with `kumimoji` set MUST render horizontally inside vertical text (tate-chu-yoko), as laid out by [12]. | P2 | M2 | V |
| RR-TXT-014 | Caps `all` MUST render upper-case letters from full Unicode case mapping in the run's language and caps `small` MUST render small capitals, both without changing the model text ([12]). | P0 | M2 | V |
| RR-TXT-015 | Slide placeholders with no text of their own MUST render no text; layout and master prompt text MUST never render on slides. | P0 | M2 | V |
| RR-TXT-016 | Spelling-error marks (`err`), smart tags and proofing state MUST NOT render. | P0 | M2 | V |
| RR-TXT-017 | Math items MUST render through the math layout of [19]; before it is available they MUST render their `mc:Fallback` picture when one exists. | P1 | M2 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | Meaning |
|---|---|---|
| PS1101 | warning | Text body without `a:bodyPr` or without `a:p`; repaired |
| PS1102 | warning | Paragraph level above 8; clamped to 8 |
| PS1103 | warning | Invalid, duplicate-choice or out-of-range text value; clamped or ignored, original token kept for round-trip |
| PS1104 | warning | More than 32 tab stops in one `a:tabLst` |
| PS1105 | warning | Line-break characters inside `a:t`; converted to line breaks |
| PS1106 | info | Unknown field type; cached text used |
| PS1107 | warning | Missing or malformed field id; regenerated |
| PS1108 | info | Language tag not well-formed; preserved |
| PS1109 | info | Unknown enumeration token kept as `Unknown` (once per token per load) |
| PS1110 | info | Autofit values left stale at save because no text-fit service was available |
| PS1111 | error | Text limit exceeded (limit name and value in the diagnostic) |
| PS1112 | info | Markdown construct not supported by `SetMarkdown`; written as literal text |

### 8.2 Limits

Limits are registered with [05](05-diagnostics-limits-resources.md) under these names and defaults.

| Limit | Default | Applies to |
|---|---|---|
| `Text.MaxParagraphsPerBody` | 100,000 | Readers and editing APIs |
| `Text.MaxItemsPerParagraph` | 100,000 | Readers and editing APIs |
| `Text.MaxRunLength` | 1,048,576 UTF-16 units | One `a:t`, one run |
| `Text.MaxTotalLength` | 268,435,456 UTF-16 units per presentation | Readers, replace, `SetText` |
| `Text.RegexTimeoutCap` | 10 s | Upper bound for `TextSearchOptions.RegexTimeout` |
| `Text.MaxMatches` | 100,000 | Default for `TextSearchOptions.MaxMatches` |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-340 | Readers and editing APIs MUST enforce the limits of section 8.2 and fail with `ResourceLimitExceededException` (PS1111) naming the limit, without leaving a partial model. | P0 | M1 | U, F |
| FR-TXT-341 | `TextSearchOptions` MUST reject an infinite or non-positive regex timeout and any timeout above `Text.RegexTimeoutCap`. | P0 | M1 | U |
| FR-TXT-342 | A replacement whose result would exceed `Text.MaxTotalLength` MUST fail atomically before changing the deck. | P0 | M1 | U |
| FR-TXT-343 | Text read from documents MUST be treated as data (AI8): no field type, hyperlink or text content MAY trigger evaluation of URLs, file access or operations. | P0 | M1 | U |
| FR-TXT-344 | Invalid character references in text XML MUST be handled by the XML reader policy of [06]; in tolerant mode they MUST become U+FFFD with PS1103. | P1 | M1 | F |
| FR-TXT-345 | The text readers MUST survive the fuzzing campaign of TR-TXT-012 with no crash, hang or unbounded allocation. | P0 | M1 | F |

## 9. Non-functional requirements

Benchmarks run on the reference machine of [35](35-nfr-performance.md).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-TXT-001 | Resolving effective run properties for every run of a 50-slide deck with 20,000 runs MUST take under 25 ms after warm-up and allocate under 8 MB. | P1 | M1 | B |
| NFR-TXT-002 | A cached effective-property lookup MUST take under 100 ns after warm-up. | P1 | M1 | B |
| NFR-TXT-003 | A run MUST cost under 160 bytes plus its UTF-16 text, and a run-properties object with up to four declared values under 120 bytes. | P1 | M1 | B |
| NFR-TXT-004 | Literal search over 100,000 paragraphs MUST complete under 50 ms, and a simple regular expression search under 200 ms. | P1 | M1 | B |
| NFR-TXT-005 | Reading DrawingML text markup MUST sustain at least 50 MB/s with the streaming reader. | P1 | M1 | B |
| NFR-TXT-006 | `NormalizeRuns`, agent-text production and range splitting MUST be linear in the number of inline items. | P0 | M1 | B |
| NFR-TXT-007 | Agent text for every text body of a 50-slide deck MUST be produced under 10 ms after warm-up. | P1 | M1 | B |
| NFR-TXT-008 | All text APIs MUST be NativeAOT and trimming safe, with no reflection and no runtime code generation. | P0 | M1 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-TXT-001 | Unit tests MUST cover every model type, invariant and validation rule of sections 3 and 4. | P0 | M1 | U |
| TR-TXT-002 | Every corpus PPTX MUST round-trip its text elements with zero semantic XML differences outside documented normalizations (S36.03). | P0 | M1 | R |
| TR-TXT-003 | Written text XML MUST validate against the ECMA-376 Transitional and Strict schemas (S36.05). | P0 | M1 | C |
| TR-TXT-004 | A team-authored inheritance-matrix deck MUST cover every chain level of section 6.1.1 for every property group (at least 120 cases) with expected effective values, confirmed against PowerPoint renders. | P0 | M1 | U, V |
| TR-TXT-005 | Golden label tests MUST cover all 41 schemes for the values 1, 2, 9, 10, 20, 21, 26, 27, 49, 50, 51, 99, 100, 3999, 4000 and 32767. | P0 | M1 | U |
| TR-TXT-006 | A numbering-sequence fixture with nested levels, scheme and start changes, interruptions and empty paragraphs MUST match PowerPoint reference renders. | P0 | M1 | V |
| TR-TXT-007 | Field tests MUST cover slide numbers after reordering, hiding and `firstSlideNum`, and all 13 date-time formats for every language of section 6.4.3 with a fixed `TimeProvider`. | P0 | M1 | U |
| TR-TXT-008 | Editing tests MUST assert the formatting-reuse rules of section 6.6 with golden XML for set, insert, delete, format, split, merge, Markdown and paste. | P0 | M1 | U |
| TR-TXT-009 | Search tests MUST cover literal, regex, case and whole-word matching, matches across runs, skipped spans, atomicity, limits and catastrophic-backtracking patterns that must time out. | P0 | M1 | U |
| TR-TXT-010 | Property-based tests MUST show that normalization is idempotent and leaves agent text and per-character effective formatting unchanged. | P0 | M1 | U |
| TR-TXT-011 | Agent-text tests MUST cover breaks, fields, math, preserved items and surrogate pairs, and `ToRef`/`ElementRef.Resolve` round-trips. | P0 | M1 | U |
| TR-TXT-012 | The text reader MUST be fuzzed with mutated DrawingML text parts (S36.06) for at least 1 CPU-hour per release with no crash. | P0 | M1 | F |
| TR-TXT-013 | DeckView text fields MUST have golden snapshot tests per detail level (TR-AIX-001). | P0 | M1 | U |
| TR-TXT-014 | Every text operation MUST have tests for valid apply, each validation error, dry run and rollback (TR-AIX-002). | P0 | M1 | U |
| TR-TXT-015 | Every text lint rule MUST have positive and negative fixtures, and its suggested operations MUST clear the finding (TR-AIX-004). | P0 | M1 | U |
| TR-TXT-016 | Visual tests with [24] MUST compare hyperlinks, highlight, empty-paragraph bullets, fields, gradient text and placeholder prompt suppression with PowerPoint reference renders (S36.04). | P0 | M2 | V |
| TR-TXT-017 | Benchmarks MUST cover NFR-TXT-001 to NFR-TXT-007 and run nightly with trend storage. | P1 | M1 | B |

Exit criteria for E11:

1. All P0 and P1 requirements of this chapter are implemented with their tests green on Tier 1 RIDs.
2. The corpus round-trips text with zero semantic diffs; written text validates against both schemas.
3. The inheritance matrix and numbering fixtures match PowerPoint reference renders, and the deviation register has no row left "to verify" for P0 behaviour.
4. Every text operation, DeckView field and lint rule of section 12 exists and passes its tests.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `BasePortionFormat`, `IBasePortionFormat`, `PortionFormat`, `IPortionFormat` | `RunProperties` (used for `a:rPr`, `a:defRPr`, `a:endParaRPr`) | FR-TXT-080..092, SR-TXT-080..103 | P0 | Line, fill and effect formats map to `Outline`, `Fill`, `Effects` ([10]); highlight colour to `Highlight`; underline line and fill formats with their "hard" flags to `UnderlineLine` and `UnderlineFill` (explicit or follows text); font height to `Size`; escapement to `Baseline`; minimal kerning size to `KerningMinSize`; language IDs to `Language` and `AlternateLanguage`; proofing, smart-tag and bookmark members to `NoProof`, `SmartTagClean`, `Bookmark`; hyperlinks to `ClickHyperlink` and `HoverHyperlink` |
| `IBasePortionFormatEffectiveData`, `IPortionFormatEffectiveData` | `EffectiveRunProperties` from `Run.GetEffective()` | FR-TXT-130..147 | P0 | Every value explains its source (`Explain`) |
| `BulletFormat`, `IBulletFormat` | `ParagraphProperties.Bullet`, `BulletColor`, `BulletSize`, `BulletFont` | FR-TXT-060..071, SR-TXT-057..064 | P0 | Hard colour and hard font flags map to explicit versus `FollowText`; numbered start to `AutoNumber.StartAt`; picture to `Bullet.Picture`; default indent shifts to `ApplyDefaultIndents` |
| `IBulletFormatEffectiveData` | `EffectiveBullet` from `Paragraph.GetEffectiveBullet()` | FR-TXT-065..069 | P0 | The actual bullet value is `Label` |
| `BulletType` | `Bullet` kinds `None`, `Character`, `AutoNumber`, `Picture` (`null` = not declared) | FR-TXT-060..063 | P0 | |
| `NumberedBulletStyle` | `AutoNumberScheme` (41 `ST_TextAutonumberScheme` values plus `Unknown`) | FR-TXT-062, FR-TXT-068..070 | P0 | Labels in section 6.3 |
| `Field`, `IField` | `TextField` | FR-TXT-160..172 | P0 | |
| `FieldType`, `IFieldType` | `FieldType` (open token set with well-known values) | FR-TXT-161..167 | P0 | Internal string is `Token`; date-time formats 1–13 are `DateTimeFormat(n)` |
| `FontAlignment` | `FontAlignment` | FR-TXT-048, SR-TXT-047 | P1 | |
| `IBulkTextFormattable` | `ApplyRunFormat` and `ApplyParagraphFormat` on text bodies, shapes, slides and table ranges | FR-TXT-242 | P0 | Body-format patches through `setTextBodyFormat` |
| `IFindResultCallback` | `TextMatch` results of `FindText`, `ReplaceText`, `HighlightText` | FR-TXT-290..304 | P0 | Results are returned instead of callbacks |
| `IParagraph`, `Paragraph` | `Paragraph` | FR-TXT-002, FR-TXT-230..241 | P0 | Joining runs is `NormalizeRuns`; rectangle, line count and paragraph image are measurement extensions of [12] |
| `IParagraphCollection`, `ParagraphCollection` | `TextBody.Paragraphs` with `AddParagraph`, `InsertParagraph`, `RemoveParagraphAt`, `MoveParagraph` | FR-TXT-001, FR-TXT-240 | P0 | HTML import into paragraphs is in [31]; HTML export in [30] |
| `IParagraphFactory`, `ParagraphFactory` | Constructors and `Paragraph.Clone()` | FR-TXT-010 | P0 | No factory types |
| `IParagraphFormat`, `ParagraphFormat` | `ParagraphProperties` | FR-TXT-040..049, SR-TXT-040..056 | P0 | Depth is `Level`; space within is `LineSpacing`; default portion format is `DefaultRunProperties` |
| `IParagraphFormatEffectiveData` | `EffectiveParagraphProperties` | FR-TXT-130..145 | P0 | |
| `IPortion`, `Portion` | `Run`, with `TextField` and `LineBreak` as sibling inline items | FR-TXT-002..004, FR-TXT-080 | P0 | Adding and removing fields is `AppendField`, `InsertField`, `RemoveItemAt`; run rectangles and coordinates are measurement extensions of [12] |
| `IPortionCollection`, `PortionCollection` | `Paragraph.Items` with `InsertItem`, `RemoveItemAt`, `AppendRun` | FR-TXT-002 | P0 | |
| `IPortionFactory`, `PortionFactory` | Constructors and `Clone()` | FR-TXT-010 | P0 | |
| `ITab`, `Tab` | `TabStop` | FR-TXT-045..046, SR-TXT-052..054 | P0 | |
| `ITabCollection`, `TabCollection` | `ParagraphProperties.TabStops` with `SetTabStops`, `AddTabStop`, `RemoveTabStop` | FR-TXT-045 | P0 | |
| `ITabEffectiveData` | `EffectiveParagraphProperties.TabStops` | FR-TXT-132 | P0 | |
| `ITabFactory`, `TabFactory` | `TabStop` constructor | FR-TXT-045 | P0 | |
| `TabAlignment` | `TabAlignment` | SR-TXT-052 | P0 | |
| `ITextFrame`, `TextFrame` | `TextBody` | FR-TXT-001, FR-TXT-009, FR-TXT-290..300 | P0 | Highlight and replace methods (text and regex) map to the search APIs; column split and text rectangle are measurement extensions of [12]; hyperlink queries to `GetHyperlinkRanges` and [07]; parent shape and cell to `Owner` |
| `ITextFrameFormat`, `TextFrameFormat` | `TextBodyProperties` | FR-TXT-020..030, SR-TXT-001..028 | P0 | Text style is `TextBody.ListStyle`; 3D format and keep-flat map to `Scene3D` and `Text3D` ([10]); transform is `Warp`; rotation angle is `Rotation` |
| `ITextFrameFormatEffectiveData` | `EffectiveTextBodyProperties` | FR-TXT-139 | P0 | |
| `ITextHighlightingOptions`, `TextHighlightingOptions` | `TextSearchOptions` | FR-TXT-290..303 | P1 | Obsolete in the inventory; folded into one options type |
| `ITextSearchOptions`, `TextSearchOptions` | `TextSearchOptions` | FR-TXT-290..303 | P0 | Include-notes is `Scopes.Notes` |
| `ITextStyle`, `TextStyle` | `ListStyle` | FR-TXT-110..116, SR-TXT-140..143 | P0 | Levels through `GetLevel` and `GetOrCreateLevel`; default paragraph format is `DefaultLevel` |
| `ITextStyleEffectiveData` | `ListStyle.Materialize(level, context)` | FR-TXT-116 | P1 | |
| `TextAlignment` | `TextAlignment` (adds `ThaiDistributed`) | FR-TXT-043, SR-TXT-043 | P0 | |
| `TextAnchorType` | `TextAnchor` | FR-TXT-024, SR-TXT-013 | P0 | |
| `TextAutofitType` | `Autofit` (`None`, `Normal`, `Shape`) | FR-TXT-025..026, SR-TXT-021..024 | P0 | Scale and spacing reduction are computed by [12] |
| `TextCapType` | `TextCaps` | FR-TXT-082, SR-TXT-087 | P0 | |
| `TextShapeType` | `TextWarpPreset` (41 values plus `Unknown`) | FR-TXT-027, SR-TXT-025..026 | P0 | Warp geometry in [12] |
| `TextStrikethroughType` | `TextStrike` | FR-TXT-082, SR-TXT-085 | P0 | |
| `TextUnderlineType` | `TextUnderline` (18 values plus `Unknown`) | FR-TXT-082, SR-TXT-084 | P0 | |
| `TextVerticalOverflowType` | `TextVerticalOverflow` | FR-TXT-020, SR-TXT-004 | P1 | |
| `TextVerticalType` | `VerticalTextKind` | FR-TXT-023, SR-TXT-006 | P0 | |

## 12. AI surface

### 12.1 DeckView fields

Text contributes these fields to DeckView ([38] §5.1). All document text appears only in `text` fields (AI8). Example at `Content` level:

```json
{ "ref": "slide:257/shape:4/text", "role": "body",
  "paragraphs": [
    { "ref": "slide:257/shape:4/text/para:0", "level": 0, "bullet": "1.", "text": "Revenue grew $E=mc^{2}$ fast",
      "math": [ { "ref": "slide:257/shape:4/text/para:0/math:0", "range": [13, 23], "latex": "E=mc^{2}", "display": false } ] },
    { "ref": "slide:257/shape:4/text/para:1", "level": 1, "bullet": "•", "text": "See the report",
      "links": [ { "range": [8, 14], "target": "https://example.com/report" } ] } ] }
```

| Detail level | Fields |
|---|---|
| `Outline` | Slide `title`: plain text of the `title` or `ctrTitle` placeholder, paragraphs and line breaks joined by one space, truncated at 200 characters |
| `Content` | Per text body: `ref`, `role` (placeholder type, `textbox` or `shape`), `paragraphs` with `ref`, `level`, `text` (agent text), `bullet` (character or label, `picture` for a picture bullet, left out without one), `links` (range, action, target, tooltip), `fields` (range, type, evaluated value: the cached text of an unknown type, and a date by the clock of the presentation, so a view with date fields depends on that clock), `math` (ref, range, LaTeX, display flag; [19]); notes text the same way |
| `Layout` | Per text body: `bodyFormat` (insets as lengths in pt such as `"7.2pt"`, anchor, wrap, and when they are not the usual ones anchor-center, vertical type, columns and spacing, rotation, upright, warp preset; names and tokens of `setTextBodyFormat`), `autofit` (mode, font scale, line-spacing reduction), and when `PowerSharp.Rendering` is present `overflow` (fits, overflow in pt, line count, visible line count) from [12] |
| `Style` | Per paragraph: `format` (alignment, line spacing, space before and after, margins and indent, direction; zero and off values are left out except alignment and line spacing), `bulletFormat` (kind, character or scheme and start, font, colour, size; what follows the text is left out), both in the names and tokens of `setParagraphFormat` and `setBullets`; `style`, the dominant run style by character count, the first of equal counts (resolved typeface per script slot that the paragraph uses, size in pt, bold, italic, underline, colour as theme slot and hex, highlight, language; what is off is left out) plus `runs` listing only the ranges whose style differs from it, with only the differing members |
| `Full` | `runFormats`: every run and field with its full effective formatting (spacing, kerning, baseline, caps, strike, fill kind, outline and effects summary); `listStyle` (`default`, `levels`: the levels that the body itself declares, from 0); preserved-content markers on the shape |

### 12.2 Ref steps

- `…/shape:N/text` is the shape's text body; `…/cell:rXcY/text` a table cell's; notes text is under `notes:N/shape:M/text`.
- `para:i` is the zero-based paragraph index; `run:j` the zero-based index in `Paragraph.Items` (runs, breaks, fields, math and preserved items all count).
- A range on `text` uses body-level agent-text offsets; a range on `para:i` uses paragraph offsets (section 6.5). Output refs use the paragraph form whenever a range lies in one paragraph.
- `math:k` (zero-based among the paragraph's math items) is added by [19].

### 12.3 Operations

Lengths accept EMU integers or strings with units (`"12pt"`, `"0.5in"`, `"1cm"`, `"10mm"`, `"96px"` at 96 DPI). Colours use the `ColorSpec` JSON of [08] (theme slot name or `#RRGGBB` with optional transforms). `RunFormat` and `ParagraphFormat` JSON objects carry the members of `RunFormatPatch` and `ParagraphFormatPatch` with the ranges of section 4 and a `clear` array of property names. The members of `RunFormat` are `size`, `bold`, `italic`, `underline`, `strike`, `caps`, `spacing`, `kerning` (0 is off), `baseline`, `font`, `eastAsianFont`, `complexScriptFont`, `symbolFont`, `color`, `highlight`, `language` and `clear`; `clear` also takes `outline`, `effects` and `link`. An operation that takes several targets has `targets`; an operation that changes locked text has `overrideLocks` ([38]). In JSON a line break is written `\u000b`, because JSON has no `\v`. The shared shapes of runs, paragraphs and bullets are the same in `setText`, `insertParagraph`, `setBullets`, `addShape` and table cells. Every operation accepts `expectText` on positional targets ([38] §6.4).

| Operation | Targets | Parameters | Errors |
|---|---|---|---|
| `setText` | Shape, `text`, cell, or `para:i` | Exactly one of `text` (string; `\n` paragraph, `\v` line break), `paragraphs` (1–10,000 items of `text` or `runs`, `level` 0–8, `bullet`, `alignment`), `markdown` (section 6.6.5); `keepFormatting` (default true). `runs` items: `text`, `bold`, `italic`, `underline`, `strike`, `size` (1–4000 pt), `color`, `font`, `link` | PSA3804, PSA1101, PSA3806 |
| `insertText` | Paragraph or body ref with an empty range `@o..o` | `text`; optional `format` (`RunFormat`) | PSA1101, PSA1102, PSA1103 |
| `deleteText` | Range ref | none | PSA1102, PSA1103, PSA3802 |
| `replaceText` | Scope refs (default `deck`) | `find` (1–10,000 characters), `replace` (≤ 100,000), `regex`, `matchCase`, `wholeWords`, `scopes` (slides, notes, layouts, masters, notesMaster, handoutMaster), `includeTables`, `includeSmartArt`, `includeCharts`, `includeFields`, `preserveCase`, `maxReplacements` (1–100,000, default 10,000) | PSA1101, PSA1104, PSA1105, PSA1111 |
| `formatText` | 1–1,000 text, paragraph, run or range refs | `format` (`RunFormat`: size, bold, italic, underline token, strike, caps, spacing, kerning or `off`, baseline −100 to 100 %, `superscript`/`subscript` shortcuts, font or per-slot fonts, color, fill, highlight or null, outline, language, clear); `normalize` (default true) | PSA3806, PSA1103, PSA1106 |
| `setParagraphFormat` | Paragraph refs or `text` (all paragraphs) | `ParagraphFormat`: alignment, level, marginLeft, marginRight, indent, lineSpacing (`{percent}` or `{points}`), spaceBefore, spaceAfter, rtl, eastAsianLineBreak, latinLineBreak, hangingPunctuation, fontAlignment, defaultTabSize, tabStops (≤ 32 of position and alignment) | PSA3806, PSA1108 |
| `insertParagraph` | `text` ref | `index` (0..count, default append), one of `text`, `runs`, `markdown`; `level`; `bullet`; `copyFormatFrom` (`previous`, `next`, `none` or an index) | PSA1101, PSA3806 |
| `deleteParagraph` | One or more paragraph refs | none (deleting every paragraph leaves one empty paragraph and a warning) | PSA3802, PSA3803 |
| `moveParagraph` | Paragraph ref | `toIndex` | PSA3806 |
| `splitParagraph` | Paragraph ref with an empty range | none | PSA1102, PSA1103 |
| `mergeParagraphs` | Paragraph ref (merged with the next) | none | PSA3806 |
| `setBullets` | Paragraph refs or `text` | `bullet`: `kind` (`none`, `character`, `number`, `picture`), `char` (1–8 UTF-16 units), `font` or `followText`, `color` or `followText`, `size` (`{percent: 25–400}`, `{points: 1–4000}` or `followText`), `scheme` (an `ST_TextAutonumberScheme` token, default `arabicPeriod`), `startAt` (1–32,767), `image` (image reference of [14]) | PSA1107, PSA3806 |
| `setAutofit` | Shape or `text` | `mode` (`none`, `normal`, `shape`), `fontScale` (1–100 %), `lineSpacingReduction` (0–100 %), `recompute` (default true) | PSA1110 (warning), PSA3806 |
| `setTextBodyFormat` | Shape or `text` | insets, anchor, anchorCenter, wrap, verticalType, columns (1–16), columnSpacing, rtlColumns, rotation (degrees), upright, warp (`{preset, adjustments}` or null; `adjustments` maps `adj`, `adj1`, … to whole numbers), verticalOverflow, horizontalOverflow; `insets` is `{left, top, right, bottom}`. The text of a table cell is refused | PSA3806 |
| `insertField` | Paragraph ref with an empty range | `type` (`slideNumber`, `dateTime` with `format` 1–13, `header`, `footer`, or a raw token), `language` | PSA1112, PSA1103 |
| `highlightText` | Scope refs | Search parameters of `replaceText` without `replace`; `color` (or null to remove) | PSA1104, PSA1105 |
| `normalizeRuns` | Scope refs | `ignore` (property names) | none |
| `setLanguage` | Range, paragraph, text, shape, slide refs or `deck` | `language` (BCP 47), `alternateLanguage`, `noProof` | PSA1106 |
| `setTextStyle` | `master:N` with `style` (`title`, `body`, `other`), `notesMaster` with `notes`, `deck` with `default`, or a shape ref (its list style) | `level` (1–9 or `default`), `paragraph` (`ParagraphFormat`), `run` (`RunFormat`) | PSA1109, PSA3806 |
| `copyFormat` | Target range refs | `source` (range ref), `includeParagraph` | PSA1102 |
| `materializeFormatting` | Scope refs | none | none |
| `removeRedundantFormatting` | Scope refs | none | none |
| `tagLanguages` | Scope refs | `map` (script code to BCP 47 tag) | PSA1106 |
| `applyTypography` | Scope refs | `quotes`, `dashes`, `ellipsis`, `frenchSpacing` (booleans) | none |

`setHyperlink` ([38], parameters in [07]) accepts text, paragraph, run and range targets with the run-splitting rules of FR-TXT-190.

Operation error codes:

| Code | Meaning | Hint given to the agent |
|---|---|---|
| PSA1101 | Text contains a character that is not allowed | Index and code point; remove the control character, use `\n` for a paragraph and `\u000b` for a line break |
| PSA1102 | Range or offset outside the target's agent text | The valid range `0..length` and the current text; an insertion point is an empty range such as `@5..5` |
| PSA1103 | Range splits a field, math item, preserved item or surrogate pair | The nearest valid boundaries |
| PSA1104 | Invalid regular expression | Parser message and position; correct the pattern there, or set `regex` to false |
| PSA1105 | Regular expression timed out | Simplify the pattern or narrow the scope |
| PSA1106 | Language tag is not well-formed BCP 47 | Example tags (`en-US`, `de-DE`, `zh-Hans-CN`) |
| PSA1107 | Bullet specification is inconsistent | Which member is missing or not allowed for the kind, and the members that each kind takes |
| PSA1108 | More than 32 tab stops | The count found; give at most 32, or use a table |
| PSA1109 | Text-style target and style name do not match | The styles valid for that target; a shape takes no `style` |
| PSA1110 | Autofit cannot be recomputed without `PowerSharp.Rendering` (warning) | Values were written as given and will be recomputed by PowerPoint; register `PowerSharp.Rendering`, or set `recompute` to false |
| PSA1111 | Replacement limit reached | The number of matches; raise `maxReplacements` or narrow the scope |
| PSA1112 | Field type cannot be inserted | The insertable types; insert any other text with `insertText` |
| PSA1113 | Every paragraph was deleted, and one empty paragraph is left (warning) | A text always has a paragraph. Write new text with `setText`, or remove the shape with `deleteElement` |

### 12.4 Lint rules

| Rule | Severity | Package | Checks | Suggested operations |
|---|---|---|---|---|
| PSL1101 | info | core | A text body has more than `MaxWordsPerTextBody` words (default 60) or more than 8 level-0 paragraphs | `setAutofit` normal, which shrinks but does not clear the finding; split with `duplicateSlide` and `deleteParagraph` |
| PSL1102 | info | core | A bulleted paragraph has more than `MaxWordsPerBullet` words (default 30) | `splitParagraph` and `setParagraphFormat` level + 1 |
| PSL1103 | info | core | Bullet nesting deeper than `MaxBulletDepth` (default level 3) | `setParagraphFormat` with a smaller level |
| PSL1104 | warning | core | Two or more consecutive paragraphs start with typed numbering or bullet characters (`1.`, `a)`, `•`, `-`, `*` and a space) while their effective bullet is none | `setBullets` and `deleteText` of the typed prefixes |
| PSL1105 | info | core | Four or more adjacent runs with formatting equal under section 6.7 | `normalizeRuns` |
| PSL1106 | warning | core | A bulleted paragraph contains two or more line breaks used as separate items | `splitParagraph` at each break and `deleteText` of the break, which keep the formatting |
| PSL1107 | info | core | Declared `normAutofit@fontScale` below `MinAutofitScale` (default 70 %): the text is too dense | Split the slide; shorten the text |
| PSL1108 | warning | core | A run's language disagrees with the dominant script of its text (for example `en-US` on Cyrillic) | `setLanguage` |
| PSL1109 | info | core | Title placeholders override layout formatting (size, typeface or colour) on some slides but not on others | `formatText` with `clear` of the overriding properties |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TXT-400 | DeckView `Outline` MUST give each slide's title text by the rule of section 12.1. | P0 | M1 | U |
| FR-TXT-401 | DeckView `Content` MUST list every text body with its role and paragraphs (ref, level, agent text, bullet or label, links, fields with evaluated values, math). | P0 | M1 | U |
| FR-TXT-402 | DeckView `Layout` MUST add body format and autofit state, and the overflow fields when `PowerSharp.Rendering` is present. | P0 | M2 | U |
| FR-TXT-403 | DeckView `Style` MUST add paragraph formatting and the dominant run style with per-range differences only. | P0 | M1 | U |
| FR-TXT-404 | DeckView `Full` MUST add full effective run formatting, list-style presence and preserved-content markers. | P1 | M1 | U |
| FR-TXT-405 | Text fields of DeckView MUST be deterministic and MUST truncate at paragraph boundaries under a token budget ([38] §5.3). | P0 | M1 | U |
| FR-TXT-410 | The `text`, `para:` and `run:` ref steps and text ranges MUST resolve as in section 12.2 and MUST round-trip through `ElementRef`. | P0 | M1 | U |
| FR-TXT-411 | Range refs and `expectText` guards MUST be evaluated on agent text (section 6.5). | P0 | M1 | U |
| FR-TXT-420 | `setText` MUST implement section 12.3 with the semantics of FR-TXT-230 and FR-TXT-251. | P0 | M1 | U |
| FR-TXT-421 | `insertText` and `deleteText` MUST implement FR-TXT-233 and FR-TXT-234. | P0 | M1 | U |
| FR-TXT-422 | `replaceText` MUST implement FR-TXT-290 to FR-TXT-302 and report the replaced and skipped refs. | P0 | M1 | U |
| FR-TXT-423 | `formatText` MUST implement FR-TXT-235 and FR-TXT-236 and normalize runs by default. | P0 | M1 | U |
| FR-TXT-424 | `setParagraphFormat` MUST apply a paragraph patch to every target paragraph. | P0 | M1 | U |
| FR-TXT-425 | `insertParagraph`, `deleteParagraph`, `moveParagraph`, `splitParagraph` and `mergeParagraphs` MUST implement FR-TXT-001, FR-TXT-238, FR-TXT-239 and FR-TXT-240. | P0 | M1 | U |
| FR-TXT-426 | `setBullets` MUST set the four bullet groups and validate them as in section 12.3. | P0 | M1 | U |
| FR-TXT-427 | `setAutofit` MUST set the autofit choice and, with `recompute` and `PowerSharp.Rendering` present, run the text-fit service of [12]; otherwise it MUST warn PSA1110. | P0 | M1 | U |
| FR-TXT-428 | `setTextBodyFormat` MUST set the body properties of section 4.2. | P0 | M1 | U |
| FR-TXT-429 | `insertField` MUST implement FR-TXT-170. | P0 | M1 | U |
| FR-TXT-430 | `highlightText` MUST implement FR-TXT-300. | P1 | M1 | U |
| FR-TXT-431 | `normalizeRuns` MUST implement section 4.12. | P0 | M1 | U |
| FR-TXT-432 | `setLanguage` MUST implement FR-TXT-210 and FR-TXT-211. | P0 | M1 | U |
| FR-TXT-433 | `setTextStyle` MUST patch one level of a master text style, the notes style, the default text style or a shape list style. | P0 | M1 | U |
| FR-TXT-434 | `copyFormat`, `materializeFormatting` and `removeRedundantFormatting` MUST implement FR-TXT-243, FR-TXT-246 and FR-TXT-147. | P1 | M1 | U |
| FR-TXT-435 | Enhancement: `tagLanguages` and `applyTypography` MUST implement FR-TXT-215 and FR-TXT-249. | P2 | M6 | U |
| FR-TXT-436 | `setHyperlink` with text targets MUST follow FR-TXT-190. | P0 | M1 | U |
| FR-TXT-440 | Text operations MUST report the error codes of section 12.3 with the hints listed there. | P0 | M1 | U |
| FR-TXT-450 | `DeckLinter` MUST implement PSL1101 to PSL1109 with the thresholds of section 12.4 configurable through `LintOptions`. | P1 | M1 | U |
| FR-TXT-451 | PSL1104, PSL1105, PSL1106, PSL1108 and PSL1109 findings MUST carry `suggestedOps` that clear the finding when applied. | P1 | M1 | U |
| FR-TXT-460 | Enhancement: `ExplainFormatting(ref)` MUST return the JSON explanation of FR-TXT-146 for a run, paragraph or text body, as a read-only call for agents and tools ([39]). | P1 | M1 | U |

## 13. Open questions

1. Namespace for the text model: `PowerSharp.RichText` is proposed because `PowerSharp.Text` belongs to the `PowerSharp.Text` assembly. Decides: E01 API review with D-006.
2. Answered by T11.03.05 in PowerPoint 2019: it applies `a:pPr/a:defRPr` and ignores `a:defPPr` (register rows 4 and 5, D-160).
3. Closed by T11.06.03: an empty numbered paragraph takes no number, but ends the deeper sequences, and that of its own level if its scheme or start differs (section 6.2). Tracked as D-161.
4. Non-Gregorian calendars and native digits in date fields (`th-TH`, `ar-SA`, `fa-IR`, `he-IL`). Proposed default: Gregorian with ASCII digits until reference files show otherwise. PowerPoint 2019 does write other calendars or native digits for `he-IL`, `ar-SA`, `hi-IN`, `th-TH`, `ko-KR`, `ja-JP` and `zh-TW` (`docs/research/field-patterns/asian-rtl.md`); the default is kept until this P2 is taken up. Decides: E11.
5. Answered by T11.03.05 in PowerPoint 2019: linked text always has a single underline (register row 3).
6. Default of `TextOptions.FieldCache`: `SlideNumbers` keeps output deterministic; `All` keeps caches fresh for other readers. Proposed default: `SlideNumbers`. Decides: owner (new decision for `docs/decisions.md`). Tracked as D-030.
7. Should the Markdown subset map headings to larger sizes instead of literal text? Proposed default: literal text with PS1112. Decides: API review.
8. Agent text for math switches from U+FFFC to `$…$` when E19 lands, shifting offsets in paragraphs with math. Proposed default: accept it as a documented DeckView schema version change. Decides: E38.
9. Closed by T11.06.04: section 6.3 records what PowerPoint does. Tracked as D-161.
10. Should the shape-style level get its own `SourceLevel` member (`ShapeStyle`) instead of `Theme` with a detail? Proposed default: yes. Decides: E01.
11. Box over which gradient text fills are mapped (RR-TXT-012). Closed by T11.24.02: the box of each laid-out line, measured in PowerPoint.
12. Body and paragraph readers, found by T11.02.01 and T11.02.03. Warp guides and picture bullets are resolved by T11.29.01: TextBodyProperties.Warp holds the preset with its guides, and a:buBlip maps to Bullet.Picture when the caller gives an image host; without one it is kept raw. Unknown content on autofit and warp elements is dropped, having no node. Bullet.AutoNumber.StartAt cannot tell absent from 1, so writers treat 1 as undeclared. An unknown autonumber token is reported with PS1109 (FR-TXT-070); other unknown enum tokens in these readers are reported with PS1103, which SR-TXT-167 does not name. Empty bullet colour, spacing, buChar without char and buAutoNum without type declare nothing with PS1103.
13. Run properties reader, found by T11.02.05. RunProperties has no slot for the hyperlink extensions HyperlinkMapper returns raw, so the reader returns them for the run reader (T11.02.07) to keep; through the a:defRPr delegate they are dropped. Lines, fills, effects and underline line and fill are preserved raw until T11.28.01. TextReadSupport.TryReadClampedInteger reads through the int range, so smtId above 2^31 would clamp wrongly; the run reader reads smtId itself. A clamped spc given as a universal measure reports PS0411 from the value reader rather than PS1103. An empty or unparsable rtl val declares nothing.
14. Body and paragraph writers, found by T11.02.02 and T11.02.04. SR-TXT-162 asks for the original lexical value of an out-of-range input to be written back; resolved by T11.02.08, whose readers keep the original token while the value stays clamped. S11.02's Transitional and Strict schema validation is untested for want of a schema harness. A newly set bullet replaces a kept a:buBlip since T11.29.01. The readers discard the extension list layout, so nothing supplies it to the writers yet. a:prstTxWarp always gets an a:avLst.
15. Text bodies, found by T11.02.07. a14 is understood only for chapters 10 and 14 from M2, so a14:m also reports PS0653 and PS2110 although SR-TXT-130 maps it; chapter 11 should own it. Field ids read are not reserved with the presentation's generator, and a repaired field outside a presentation is written with the empty GUID. Unbraced GUIDs count as malformed under SR-TXT-127. Unknown a:p children before pPr or after endParaRPr move between them. mc:AlternateContent inside a:p is no longer written twice (T11.02.08), but a block directly inside a:txBody, a:r, a:fld or a:br still is. MathItems built in code are not written until chapter 19's OMML writer. No shape yet owns a text body, so the shape tree does not call these yet.
16. Text limits and untrusted text, found by T11.25.01 and T11.25.02. ResourceLimitExceededException always carries PS0511, so FR-TXT-340's PS1111 is the diagnostic delivered just before it. The limits are not in limits.json, whose names cannot be dotted. PS1111 has no placeholders, so its arguments live in a hand-built message. Text.MaxTotalLength is enforced only by the reader, since the model has no deck-wide text walker. RegexTimeoutCap and MaxMatches are registered only. In a normal load the packaging layer replaces forbidden characters first, so FR-TXT-344's PS1103 is observed as PS0692. The ODF and PPT readers do not check the Text limits.
17. Value forms and preservation, found by T11.02.08. With no edit tracking, unedited means still holding the clamped value, so a value set to exactly its clamp keeps the original token. AlternateContent edits are detected by fingerprint, so a hyperlink resolved after reading rewrites an unedited block. Writing a whole part in Strict waits for T21.07.02; Strict output here depends on the caller binding a to the Strict namespace. spc written with a unit such as 2pt is written back in hundredths of a point.
18. Text body fuzzing, found by T11.25.03. mc:AlternateContent outside the items of a paragraph, in body or run properties, a dropped duplicate a:pPr, another block's branch or a branch without elements, grows on every write and re-read, so the target does not judge it; fixing it needs a redesign of text preservation under SR-TXT-165. Spec 06 §8.2 has no code for XML that cannot be written back, so PS0610 is used. The framework exception may still escape where XML is read without PptxPartReader, as in the custom-properties and shared-strings readers.
19. Picture bullets, found by T11.29.01. The blip of a bullet is kept as XML beside its image, so its effects and extensions are written back but are not in the model. List styles get picture bullets only when their mapper passes the image host (T11.04.01 and the master text styles). ImageUsageTracker does not count bullet images yet; BulletImages finds and replaces them. TextWarpPreset and PresetTextWarp of chapter 09 list the same 41 presets and nothing maps one to the other.
20. Effective text, found by T11.03.05. When no level declares a color or a font, PowerPoint 2019 draws black and reports an empty font name; the code gives tx1 and +mn-lt (section 6.1.7). Assumed and not measured: the style of hdr, of title placeholders and table cells on notes, of the handout master, and of shapes on layouts and masters. Only [MS-OI29500] supports the defaults of line breaks, noProof, cap, anchorCtr, forceAA, fromWordArt and rtlCol. The renderer has to apply the look of linked text and the rule for kerning from OfficeDeviations.
21. Fields, found by T11.05.01 to T11.05.03. PS1106 is reported when an unknown field is evaluated and not when it is loaded. An empty footer or header text counts as unset, so the field shows its cached text. The date patterns of the 44 languages came with S11.07.
22. Numbering, found by T11.06.04: PowerPoint draws the two Wd circle schemes with Wingdings, while the labels here are the Unicode characters U+2776 and U+2780 onward, so layout and rendering must choose that font.
23. Text editing, found by T11.10.01 to T11.12.01. TextRange exists in PowerSharp.RichText and in PowerSharp.AgentInterface, so code that uses both needs an alias. A declared left margin moves by 457,200 EMU for each level, as measured in PowerPoint. SetText turns a line feed into a new paragraph, and SetHyperlink with a click link and no hover link removes the hover link. The presentation-wide Text.MaxTotalLength is not enforced, only that of each body.
24. Chapter 11 says NotesTextStyle and chapter 07 NotesStyle; the code uses NotesStyle. Links and picture bullets that a caller sets in DefaultTextStyle are not written, those of a file are kept.
23. The done line of T11.08.03 lets a declared underline win, while section 6.10 and the measurements say always single; the code follows section 6.10.

