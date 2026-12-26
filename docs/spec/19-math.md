# 19. Math (OMML)

Status: Draft 0.1 · Area code: MTH · Epic: [E19](../backlog/E19-math.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [14](14-pictures-imaging.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- **Math model** (document core, `PowerSharp`): math items in paragraphs (the `MathItem` inline item of [11]), display math paragraphs (`m:oMathPara`), math zones (`m:oMath`), every Office Math structure (accent, bar, border box, box, delimiter, equation array, fraction, function, group character, lower and upper limit, matrix, n-ary operator, phantom, radical, pre-sub-superscript, subscript, superscript, sub-superscript), arguments with argument size, math runs with math run properties and DrawingML run properties, control properties.
- **OMML mapping** (ECMA-376-1:2016 §22.1) inside PresentationML: the `a14:m` element, the shape-level `mc:AlternateContent` PowerPoint writes around shapes with math, the fallback picture, and OMML pasted from WordprocessingML (`w:rPr`).
- **Builder API**: a fluent, typed way to construct equations in C#.
- **Conversions**: LaTeX to OMML and OMML to LaTeX (P1), OMML to MathML Core and MathML 4 (P1), MathML to OMML (P2), OMML to UnicodeMath linear format (P1), UnicodeMath to OMML (P2), and plain-text projections.
- **Layout**: a TeX-style math layout engine driven by the OpenType `MATH` table (constants, glyph variants and assemblies, italic correction, accent attachment, math kerning), math font selection with fallback math fonts, and a degraded layout when no font with a `MATH` table is available.
- **Rendering contribution**: glyph runs, rules and synthesized paths for scene construction, structure tags with accessible text, and the save-time fallback image.
- **AI surface**: DeckView math fields (LaTeX), the `math:` ref step, math operations, operation errors and math lint rules.

Out of scope (and where it lives):

- Paragraph and run model around math, agent-text offsets: [11](11-text-model.md). Fonts, shaping and the inline-object protocol of paragraph layout: [12](12-fonts-text-layout.md). Drawing into the display list: [24](24-scene-construction.md).
- Equation Editor 3.0 and MathType OLE objects: [15](15-media-ole-ink-zoom.md) (rendered from their preview images).
- Math in PPT binary files (stored as pictures by PowerPoint 97–2003): [22](22-ppt-binary-io.md). ODP formula objects (MathML): [23](23-odp-io.md), using this chapter's MathML conversion.
- MathML placement in HTML exports: [30](30-web-exports.md); math structure in tagged PDF: [27](27-pdf-export.md). Both use this chapter's MathML output.
- WordprocessingML document math settings (`m:mathPr` in `settings.xml`): not used by PresentationML; section 6.1 fixes the equivalent defaults.
- AsciiMath input: P3.

## 2. Normative references

The newest published edition is normative ([ADR-0008](adr/0008-latest-standards-policy.md)).

- ECMA-376-1:2016 §22.1 (Office Math Markup Language): the elements and simple types listed in section 5 (`ST_OnOff`, `ST_Char`, `ST_Integer2`, `ST_Integer255`, `ST_SpacingRule`, `ST_UnSignedInteger`, `ST_TwipsMeasure`, `ST_XAlign`, `ST_YAlign`, `ST_Shp`, `ST_FType`, `ST_LimLoc`, `ST_TopBot`, `ST_Script`, `ST_Style`, `ST_Jc`, `ST_BreakBin`, `ST_BreakBinSub`).
- [MS-ODRAWXML] (latest revision): `a14:m`, the math anchor in a DrawingML paragraph.
- [MS-OI29500] (latest revision): Office notes on §22.1 elements.
- ECMA-376-3 (Markup Compatibility and Extensibility): `mc:AlternateContent`, `mc:Choice@Requires`, `mc:Fallback`.
- OpenType Specification 1.9.1 or later: the `MATH` table (MathConstants, MathGlyphInfo, MathVariants).
- W3C MathML Core (latest published version): presentation elements, their layout algorithms using OpenType `MATH` parameters, and the operator dictionary; normative for HTML math output and the layout algorithms of section 6.6.
- W3C MathML 4 (when published as a Recommendation; MathML 3.0 Second Edition until then): elements outside MathML Core (`menclose`, `mfenced`, `maligngroup`) for the full-MathML profile and import.
- W3C "XML Entity Definitions for Characters" (latest edition): entity names in MathML import.
- Unicode Technical Note #28 "UnicodeMath, a Nearly Plain-Text Encoding of Mathematics" (version 3.2 or later).
- Unicode Technical Report #25 "Unicode Support for Mathematics" and the UCD file `MathClass.txt`; the Mathematical Alphanumeric Symbols block (U+1D400–U+1D7FF) and Letterlike Symbols exceptions.
- The LaTeX Project: LaTeX2ε and the `amsmath`, `amssymb` documentation (informative: command meanings).
- D. E. Knuth, *The TeXbook*, Appendix G (informative: formula layout rules and the default font parameters used by the fallback layout).
- ISO 80000-2:2019 (informative: upright and italic conventions).

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Math item | The [11] inline item for one `a14:m`; holds either a math paragraph (display math) or a math zone (inline math). |
| Math paragraph | `MathParagraph` (`m:oMathPara`): one or more zones laid out as display math, with a justification. |
| Math zone | `MathZone` (`m:oMath`): a sequence of math nodes. |
| Structure | A node with fixed arguments, such as a fraction (numerator, denominator) or a radical (degree, base). |
| Argument | `MathArgument` (`m:e`, `m:num`, `m:den`, `m:sub`, `m:sup`, `m:deg`, `m:lim`, `m:fName`): an ordered node list with an optional argument size (−2 to 2). |
| Math run | `MathRun` (`m:r`): text with math run properties (`m:rPr`) and DrawingML run properties (`a:rPr`). |
| Control properties | `m:ctrlPr`: formatting of a structure's own glyphs (delimiters, operators, radical sign). |
| Style | Display, text, script or script-script, possibly cramped (MathML Core `math-style` and `math-depth`). |
| Atom class | Ord, Op, Bin, Rel, Open, Close, Punct or Inner, from Unicode MathClass; drives spacing. |

### 3.2 Invariants

1. Each structure has exactly its defined arguments; arguments are never null and may be empty.
2. Matrices are rectangular: every row has the matrix's column count, and column properties (`m:mcs`) cover exactly that count.
3. Math run text contains no paragraph or line-break characters and only XML 1.0 characters (the [11] rules).
4. Nesting depth never exceeds `MathMaxNestingDepth`, and an equation never has more nodes than `MathMaxNodesPerItem` (section 8.2).
5. Every node has one parent (01 §6.1); builder results are detached until inserted, and inserting a node twice throws.
6. Declared values are nullable and inherit the OMML defaults of section 6.1; effective values never are.

### 3.3 Document-core model (`PowerSharp`)

Proposed namespace `PowerSharp.Equations` (a namespace named `Math` would shadow `System.Math` inside `PowerSharp` code); final name with D-006.

```csharp
namespace PowerSharp.Equations;

public sealed class MathItem : InlineItem                      // a14:m, an inline item of [11]
{
    public MathContent Content { get; }                        // MathParagraph (display) or MathZone (inline)
    public bool IsDisplay { get; }
    public void SetContent(MathContent content);
    public string ToLatex(LatexWriteOptions? options = null);
    public string ToMathML(MathMLWriteOptions? options = null);
    public string ToUnicodeMath();
    public static MathItem FromLatex(string latex, bool display = false, LatexReadOptions? options = null);
    public static MathItem FromMathML(string mathml, MathMLReadOptions? options = null);       // P2
    public static MathItem FromUnicodeMath(string text, bool display = false);                 // P2
}

public abstract class MathContent : ModelNode { }              // closed: MathParagraph, MathZone
public sealed class MathParagraph : MathContent                // m:oMathPara
{
    public MathJustification? Justification { get; set; }     // m:oMathParaPr/m:jc
    public IReadOnlyList<MathZone> Zones { get; }
    public void AddZone(MathZone zone); public void InsertZone(int index, MathZone zone); public void RemoveZoneAt(int index);
}
public sealed class MathZone : MathContent                     // m:oMath
{
    public IReadOnlyList<MathNode> Nodes { get; }
    public void Add(MathNode node); public void Insert(int index, MathNode node); public void RemoveAt(int index);
    public MathZone Join(MathZone other);                      // appends a detached zone's nodes
}

public abstract class MathNode : ModelNode                     // closed hierarchy of the 20 kinds below
{
    public RunProperties? ControlProperties { get; }           // m:ctrlPr (a:rPr); null for runs
    public MathNode Clone();
}
public sealed class MathArgument : ModelNode                   // m:e, m:num, m:den, m:sub, m:sup, m:deg, m:lim, m:fName
{
    public IReadOnlyList<MathNode> Nodes { get; }
    public int? ArgumentSize { get; set; }                     // m:argPr/m:argSz, -2..2
    public RunProperties? ControlProperties { get; }           // trailing m:ctrlPr of the argument
    public void Add(MathNode node); public void Insert(int index, MathNode node); public void RemoveAt(int index); public void Clear();
}

public sealed class MathRun : MathNode                         // m:r
{
    public string Text { get; set; }                           // m:t
    public MathRunProperties Properties { get; }               // m:rPr: Literal, NormalText, Script, Style, Break, Align
    public RunProperties? DrawingProperties { get; }           // a:rPr ([11]); w:rPr from pasted Word content is preserved
}
public sealed class MathRunProperties : ModelNode
{
    public bool? Literal { get; set; }                         // m:lit
    public bool? NormalText { get; set; }                      // m:nor
    public MathScript? Script { get; set; }                    // m:scr
    public MathStyle? Style { get; set; }                      // m:sty
    public MathBreak? Break { get; set; }                      // m:brk (@alnAt)
    public bool? AlignmentPoint { get; set; }                  // m:aln
}

public sealed class MathAccent : MathNode { public string? Character { get; set; } public MathArgument Base { get; } }               // m:acc
public sealed class MathBar : MathNode { public MathVerticalPosition? Position { get; set; } public MathArgument Base { get; } }      // m:bar
public sealed class MathBorderBox : MathNode                                                                                        // m:borderBox
{
    public bool? HideTop { get; set; } public bool? HideBottom { get; set; } public bool? HideLeft { get; set; } public bool? HideRight { get; set; }
    public bool? StrikeHorizontal { get; set; } public bool? StrikeVertical { get; set; }
    public bool? StrikeBottomLeftToTopRight { get; set; } public bool? StrikeTopLeftToBottomRight { get; set; }
    public MathArgument Base { get; }
}
public sealed class MathBox : MathNode                                                                                              // m:box
{
    public bool? OperatorEmulator { get; set; } public bool? NoBreak { get; set; } public bool? Differential { get; set; }
    public MathBreak? Break { get; set; } public bool? AlignmentPoint { get; set; } public MathArgument Base { get; }
}
public sealed class MathDelimiter : MathNode                                                                                        // m:d
{
    public string? BeginCharacter { get; set; } public string? SeparatorCharacter { get; set; } public string? EndCharacter { get; set; }  // "" = none
    public bool? Grow { get; set; } public MathDelimiterShape? Shape { get; set; }
    public IReadOnlyList<MathArgument> Arguments { get; }      // one m:e per separated part, at least one
    public MathArgument AddArgument(); public void RemoveArgumentAt(int index);
}
public sealed class MathEquationArray : MathNode                                                                                    // m:eqArr
{
    public MathVerticalAlignment? BaseJustification { get; set; } public bool? MaximumDistribution { get; set; } public bool? ObjectDistribution { get; set; }
    public MathSpacingRule? RowSpacingRule { get; set; } public int? RowSpacing { get; set; }
    public IReadOnlyList<MathArgument> Rows { get; }
    public MathArgument InsertRow(int index); public void RemoveRowAt(int index);
}
public sealed class MathFraction : MathNode { public MathFractionKind? Kind { get; set; } public MathArgument Numerator { get; } public MathArgument Denominator { get; } }   // m:f
public sealed class MathFunction : MathNode { public MathArgument Name { get; } public MathArgument Base { get; } }                // m:func
public sealed class MathGroupCharacter : MathNode                                                                                  // m:groupChr
{
    public string? Character { get; set; } public MathVerticalPosition? Position { get; set; } public MathVerticalPosition? VerticalJustification { get; set; }
    public MathArgument Base { get; }
}
public sealed class MathLowerLimit : MathNode { public MathArgument Base { get; } public MathArgument Limit { get; } }             // m:limLow
public sealed class MathUpperLimit : MathNode { public MathArgument Base { get; } public MathArgument Limit { get; } }             // m:limUpp
public sealed class MathMatrix : MathNode                                                                                          // m:m
{
    public int RowCount { get; } public int ColumnCount { get; }
    public MathArgument this[int row, int column] { get; }
    public MathVerticalAlignment? BaseJustification { get; set; } public bool? HidePlaceholders { get; set; }
    public MathSpacingRule? RowSpacingRule { get; set; } public int? RowSpacing { get; set; }
    public MathSpacingRule? ColumnGapRule { get; set; } public int? ColumnGap { get; set; } public int? MinColumnWidth { get; set; }   // cGpRule, cGp, cSp
    public MathHorizontalAlignment GetColumnAlignment(int column); public void SetColumnAlignment(int column, MathHorizontalAlignment? value, int count = 1);
    public void InsertRow(int index); public void RemoveRowAt(int index); public void InsertColumn(int index); public void RemoveColumnAt(int index);
}
public sealed class MathNary : MathNode                                                                                            // m:nary
{
    public string? Operator { get; set; } public MathLimitLocation? LimitLocation { get; set; } public bool? Grow { get; set; }
    public bool? HideSubscript { get; set; } public bool? HideSuperscript { get; set; }
    public MathArgument Subscript { get; } public MathArgument Superscript { get; } public MathArgument Base { get; }
}
public sealed class MathPhantom : MathNode                                                                                         // m:phant
{
    public bool? Show { get; set; } public bool? ZeroWidth { get; set; } public bool? ZeroAscent { get; set; } public bool? ZeroDescent { get; set; }
    public bool? Transparent { get; set; } public MathArgument Base { get; }
}
public sealed class MathRadical : MathNode { public bool? HideDegree { get; set; } public MathArgument Degree { get; } public MathArgument Base { get; } }   // m:rad
public sealed class MathPreSubSuperscript : MathNode { public MathArgument Subscript { get; } public MathArgument Superscript { get; } public MathArgument Base { get; } }   // m:sPre
public sealed class MathSubscript : MathNode { public MathArgument Base { get; } public MathArgument Subscript { get; } }          // m:sSub
public sealed class MathSuperscript : MathNode { public MathArgument Base { get; } public MathArgument Superscript { get; } }      // m:sSup
public sealed class MathSubSuperscript : MathNode                                                                                  // m:sSubSup
{
    public bool? AlignScripts { get; set; } public MathArgument Base { get; } public MathArgument Subscript { get; } public MathArgument Superscript { get; }
}
public sealed class PreservedMathNode : MathNode { /* unknown OMML kept verbatim */ }

// Enumerations, each with Unknown keeping the raw token:
// MathJustification { Left, Right, Center, CenterGroup }          MathFractionKind { Bar, Skewed, Linear, NoBar }
// MathDelimiterShape { Centered, Match }                          MathLimitLocation { UnderOver, SubSuperscript }
// MathVerticalPosition { Top, Bottom }                            MathVerticalAlignment { Top, Center, Bottom }
// MathHorizontalAlignment { Left, Center, Right }                 MathSpacingRule { Single, OneAndHalf, Double, Exactly, Multiple }
// MathScript { Roman, Script, Fraktur, DoubleStruck, SansSerif, Monospace }   MathStyle { Plain, Bold, Italic, BoldItalic }
public sealed record MathBreak(int? AlignAt);                  // m:brk/@m:alnAt (1..255)
```

### 3.4 Builder (`PowerSharp.Equations`)

```csharp
public static class MathBuilder                                // every method returns detached nodes
{
    public static MathZone Zone(params MathNode[] nodes);
    public static MathParagraph Display(params MathZone[] zones);
    public static MathRun Text(string text, MathStyle? style = null, MathScript? script = null);
    public static MathRun Normal(string text);                 // m:nor
    public static MathFraction Fraction(MathSpec numerator, MathSpec denominator, MathFractionKind kind = MathFractionKind.Bar);
    public static MathRadical Sqrt(MathSpec radicand);
    public static MathRadical Root(MathSpec degree, MathSpec radicand);
    public static MathSubscript Sub(MathSpec @base, MathSpec subscript);
    public static MathSuperscript Sup(MathSpec @base, MathSpec superscript);
    public static MathSubSuperscript SubSup(MathSpec @base, MathSpec subscript, MathSpec superscript);
    public static MathPreSubSuperscript PreSubSup(MathSpec @base, MathSpec subscript, MathSpec superscript);
    public static MathNary Nary(MathNaryOperator op, MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null);
    public static MathNary Integral(MathIntegralKind kind, MathSpec? lower, MathSpec? upper, MathSpec body, MathLimitLocation? limits = null);
    public static MathDelimiter Delimited(string open, string close, params MathSpec[] parts);   // separator "|" unless set
    public static MathFunction Function(MathFunctionName name, MathSpec argument);              // sin, cos, …, lim, log, min, max
    public static MathFunction Function(MathSpec name, MathSpec argument);
    public static MathAccent Accent(MathSpec @base, string accent);
    public static MathBar Overbar(MathSpec @base);  public static MathBar Underbar(MathSpec @base);
    public static MathGroupCharacter GroupBelow(MathSpec @base, string character = "⏟");
    public static MathGroupCharacter GroupAbove(MathSpec @base, string character = "⏞");
    public static MathLowerLimit Below(MathSpec @base, MathSpec limit);  public static MathUpperLimit Above(MathSpec @base, MathSpec limit);
    public static MathMatrix Matrix(int rows, int columns, Func<int, int, MathSpec>? cells = null);
    public static MathEquationArray Equations(params MathSpec[] rows);
    public static MathBox Box(MathSpec content);  public static MathBorderBox Boxed(MathSpec content);
    public static MathPhantom Phantom(MathSpec content, bool show = false);
}
public readonly struct MathSpec                                // implicit from string (a run) and from MathNode or MathZone
{
    public static implicit operator MathSpec(string text);
    public static implicit operator MathSpec(MathNode node);
}
// Fluent extensions mirroring the inventory: a.Then(b), a.Over(b), a.Sub(i), a.Sup(2), a.SubSup(i, 2), a.InParentheses(),
// a.InDelimiters("[", "]"), a.Sqrt(), a.Root(n), a.AsArgumentOf(MathFunctionName.Sin), a.WithLimitBelow(x), a.WithLimitAbove(x),
// a.Accent("̂"), a.Overbar(), a.Underbar(), a.GroupBelow(), a.Boxed(), a.Box(), a.ToEquationArray().
// MathNaryOperator: Sum, Product, Coproduct, Intersection, Union, LogicalAnd, LogicalOr (or any character).
// MathIntegralKind: Single, Double, Triple, Contour, Surface, Volume.
// MathFunctionName: the one-argument names (sin … arccoth, lg, ln, exp, det, …) and the limit-taking names (lim, log, min, max, sup, inf).
```

### 3.5 Conversions and layout

```csharp
public sealed record LatexReadOptions(bool AllowUnknownCommandsAsText = false, int MaxLength = 65536, NaryBodyRule NaryBody = NaryBodyRule.UntilRelationOrBinary);
public sealed record LatexWriteOptions(bool AlwaysBrace = true, bool UseUnicodeSymbols = false);
public sealed record MathMLWriteOptions(MathMLProfile Profile = MathMLProfile.Core, bool IncludeLatexAnnotation = true, bool Display = true);
public static class MathConverter                              // document core
{
    public static MathContent ParseLatex(string latex, bool display, LatexReadOptions? options = null);   // throws MathParseException with position
    public static string ToLatex(MathContent content, LatexWriteOptions? options = null);
    public static string ToMathML(MathContent content, MathMLWriteOptions? options = null);
    public static MathContent ParseMathML(string mathml, MathMLReadOptions? options = null);              // P2
    public static string ToUnicodeMath(MathContent content);
    public static MathContent ParseUnicodeMath(string text, bool display);                                 // P2
}

namespace PowerSharp.Rendering.Equations;                      // PowerSharp.Rendering
public sealed class MathLayoutEngine
{
    public MathLayoutBox Layout(MathContent content, MathLayoutContext context);   // positioned glyphs, rules and paths; ascent, descent, width
}
public sealed record MathLayoutContext(float FontSizePt, MathStyleLevel Style, IFontProvider Fonts, string? MathFont, FallbackMathMode Fallback);
// RenderingLayoutServices.Default implements IMathSnapshotService (save-time fallback pictures).
```

## 4. Functional requirements

### 4.1 Model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-001 | `MathItem` MUST hold either a `MathParagraph` (from `m:oMathPara`, display math) or a `MathZone` (from `m:oMath`, inline math) and report which through `IsDisplay`. | P0 | M4 | U |
| FR-MTH-002 | `MathParagraph` MUST hold one or more zones and an optional justification; removing its last zone MUST leave one empty zone. | P0 | M4 | U |
| FR-MTH-003 | The node hierarchy MUST be closed and contain exactly the 20 kinds of section 3.3 (19 structures, `MathRun`) plus `PreservedMathNode`. | P0 | M4 | A |
| FR-MTH-004 | Each structure MUST expose exactly its arguments (section 3.3) as non-null `MathArgument` objects, which may be empty. | P0 | M4 | U |
| FR-MTH-005 | `MathArgument.ArgumentSize` MUST accept −2 to 2 and null; other values MUST throw `ArgumentOutOfRangeException`. | P0 | M4 | U |
| FR-MTH-006 | Every structure MUST expose its control properties (`m:ctrlPr`) as DrawingML `RunProperties`, created on demand. | P0 | M4 | U |
| FR-MTH-007 | Matrices MUST stay rectangular: every row MUST have `ColumnCount` cells, and column properties MUST be kept consistent with the column count by every mutation. | P0 | M4 | U |
| FR-MTH-008 | Insertion that would exceed `MathMaxNestingDepth` or `MathMaxNodesPerItem` MUST throw `InvalidOperationException` naming the limit. | P0 | M4 | U |
| FR-MTH-009 | Math nodes MUST follow single ownership; `Clone()` MUST deep-copy declared values, control properties and preserved content. | P0 | M4 | U |
| FR-MTH-010 | Every mutation of math content MUST increment `Presentation.Version` once per call and mark the containing text body layout-dirty ([11] FR-TXT-014). | P0 | M4 | U |
| FR-MTH-011 | A math item's agent text MUST be `$` + canonical LaTeX + `$` for inline math and `$$` + LaTeX + `$$` for display math ([11] §6.5). | P0 | M4 | U |
| FR-MTH-012 | Unknown OMML elements and attributes inside math MUST be kept as `PreservedMathNode` or attribute payloads and re-emitted verbatim. | P0 | M4 | R |
| FR-MTH-013 | Effective math values MUST resolve declared properties to the defaults of section 6.1, and the effective run formatting of math runs MUST come from the [11] chain with the run's `a:rPr` as the declared level. | P0 | M4 | U |

### 4.2 Structures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-020 | `MathAccent` MUST hold any accent character (combining or spacing) with default U+0302. | P0 | M4 | U |
| FR-MTH-021 | `MathBar` MUST hold a position (top or bottom, default bottom). | P0 | M4 | U |
| FR-MTH-022 | `MathBorderBox` MUST hold the four hide flags and the four strike flags, all off by default. | P0 | M4 | U |
| FR-MTH-023 | `MathBox` MUST hold operator-emulator, no-break (default on), differential, manual break (with align-at 1–255) and alignment-point properties. | P1 | M4 | U |
| FR-MTH-024 | `MathDelimiter` MUST hold begin, separator and end characters (defaults `(`, U+007C and `)`; empty string means none), grow (default on), shape (centered or match, default centered) and one or more arguments. | P0 | M4 | U |
| FR-MTH-025 | `MathEquationArray` MUST hold base justification, maximum and object distribution, row-spacing rule and value, and one or more rows. | P0 | M4 | U |
| FR-MTH-026 | `MathFraction` MUST support the kinds bar (default), skewed, linear and no-bar. | P0 | M4 | U |
| FR-MTH-027 | `MathFunction` MUST hold a function-name argument and a base argument. | P0 | M4 | U |
| FR-MTH-028 | `MathGroupCharacter` MUST hold a character (default U+23DF), a position (default bottom) and a vertical justification (default top). | P0 | M4 | U |
| FR-MTH-029 | `MathLowerLimit` and `MathUpperLimit` MUST hold a base and a limit argument. | P0 | M4 | U |
| FR-MTH-030 | `MathMatrix` MUST hold base justification, placeholder hiding, row-spacing and column-gap rules and values, minimum column width, per-column alignment and count (`m:mcs`), and the cell grid. | P0 | M4 | U |
| FR-MTH-031 | `MathNary` MUST hold an operator character (default U+222B), a limit location (default by operator, section 6.1), grow (default off), hide-subscript and hide-superscript flags, and the subscript, superscript and base arguments. | P0 | M4 | U |
| FR-MTH-032 | `MathPhantom` MUST hold show (default on), zero width, zero ascent, zero descent and transparent flags. | P1 | M4 | U |
| FR-MTH-033 | `MathRadical` MUST hold a hide-degree flag (default off), a degree and a base argument. | P0 | M4 | U |
| FR-MTH-034 | `MathPreSubSuperscript`, `MathSubscript`, `MathSuperscript` and `MathSubSuperscript` MUST hold their arguments, and `MathSubSuperscript` an align-scripts flag (default off). | P0 | M4 | U |

### 4.3 Runs and properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-050 | `MathRun` MUST hold its text and math run properties: literal, normal text, script (six values, default roman), style (plain, bold, italic, bold italic), manual break with align-at, and alignment point. | P0 | M4 | U |
| FR-MTH-051 | Math runs and control properties MUST carry DrawingML run properties ([11] `RunProperties`) for font, size, colour, bold, italic and language. | P0 | M4 | U, R |
| FR-MTH-052 | WordprocessingML run properties (`w:rPr`) in pasted OMML MUST be preserved; editing such a run's format MUST add `a:rPr` and keep `w:rPr` untouched. | P1 | M4 | R |
| FR-MTH-053 | Mathematical alphanumeric characters (U+1D400–U+1D7FF and the Letterlike exceptions) stored in run text, as PowerPoint writes them, MUST be preserved verbatim and recognized by conversions and layout as styled letters. | P0 | M4 | U, R |
| FR-MTH-054 | The math font MUST be the math run's effective Latin typeface; runs created by PowerSharp MUST declare `Cambria Math` unless the caller chooses another font. | P0 | M4 | U |

### 4.4 Editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-070 | `MathMatrix.InsertRow`, `RemoveRowAt`, `InsertColumn` and `RemoveColumnAt` MUST keep the grid rectangular, keep column properties aligned with their columns, and reject removing the last row or column. | P0 | M4 | U |
| FR-MTH-071 | `SetColumnAlignment(column, value, count)` MUST set the alignment of `count` consecutive columns, splitting and merging `m:mc` groups as needed, and `GetColumnAlignment` MUST return the effective alignment (default center). | P0 | M4 | U |
| FR-MTH-072 | `MathZone.Delimit(separator, open, close)` MUST wrap the zone's nodes in a delimiter whose arguments are the node sequences between top-level runs equal to the separator. | P1 | M4 | U |
| FR-MTH-073 | `MathDelimiter.AddArgument`, `RemoveArgumentAt` and `MathEquationArray.InsertRow`, `RemoveRowAt` MUST keep at least one argument or row. | P0 | M4 | U |
| FR-MTH-074 | `MathZone.Join`, node insertion and removal, and `MathItem.SetContent` MUST be available for every structure's arguments. | P0 | M4 | U |
| FR-MTH-075 | `MathItem.ApplyFormat(RunFormatPatch)` MUST apply a run-format patch to every math run and every structure's control properties of the item. | P0 | M4 | U |
| FR-MTH-076 | `Paragraph.InsertMath(offset, item)` and `TextBody.InsertMathParagraph(index, item)` MUST insert inline math into a paragraph and display math as its own paragraph. | P0 | M4 | U |
| FR-MTH-077 | Enhancement: `ConvertLatexText(scope)` MUST replace `$…$` and `$$…$$` spans in run text that parse as LaTeX with inline or display math items, leave spans that fail to parse unchanged, and report both. | P1 | M4 | U |

### 4.5 Builder

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-090 | `MathBuilder` MUST provide a factory for every structure of section 3.3, producing detached, valid nodes. | P0 | M4 | U |
| FR-MTH-091 | `MathSpec` MUST convert implicitly from `string` (one run) and from nodes and zones, so builders read like the formula. | P0 | M4 | A |
| FR-MTH-092 | Fluent extensions MUST cover joining, dividing (fraction kinds), enclosing in delimiters, applying functions, sub- and superscripts on either side, radicals, upper and lower limits, n-ary operators, integrals with limit location, accents, overbar, underbar, group characters, border boxes, boxes and equation arrays. | P0 | M4 | U |
| FR-MTH-093 | `MathNaryOperator` MUST map to ∑ U+2211, ∏ U+220F, ∐ U+2210, ⋂ U+22C2, ⋃ U+22C3, ⋀ U+22C0 and ⋁ U+22C1, and `MathIntegralKind` to ∫ U+222B, ∬ U+222C, ∭ U+222D, ∮ U+222E, ∯ U+222F and ∰ U+2230. | P0 | M4 | U |
| FR-MTH-094 | `MathFunctionName` MUST cover sin, cos, tan, csc, sec, cot, their hyperbolic forms, their inverse and inverse hyperbolic forms (arcsin … arccoth, arsinh … arcoth), lg, ln, exp, det, dim, ker, arg, deg, gcd, hom, Pr, and the limit-taking names log (base as subscript), lim, min, max, sup, inf (limit below). | P0 | M4 | U |
| FR-MTH-095 | Builders MUST throw when given a node that already has a parent and MUST leave optional properties undeclared. | P0 | M4 | U |

### 4.6 LaTeX conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-110 | `ParseLatex` MUST accept the constructs of section 6.3 and produce OMML structures as mapped there. | P1 | M4 | U |
| FR-MTH-111 | The symbol table MUST map at least 600 LaTeX commands (Greek letters, relations, binary operators, arrows, large operators, delimiters, miscellaneous symbols, `amssymb` names) to Unicode, team-authored from W3C entity data and UTR #25. | P1 | M4 | U |
| FR-MTH-112 | An unknown command MUST raise `MathParseException` with its position and up to three suggestions within edit distance 2; with `AllowUnknownCommandsAsText` it MUST become a normal-text run instead. | P1 | M4 | U |
| FR-MTH-113 | Matrix and alignment environments (`matrix`, `pmatrix`, `bmatrix`, `Bmatrix`, `vmatrix`, `Vmatrix`, `smallmatrix`, `array`, `cases`, `dcases`, `aligned`, `align`, `align*`, `gathered`, `gather`, `split`, `equation`, `equation*`) MUST map as section 6.3 says. | P1 | M4 | U |
| FR-MTH-114 | `\left`, `\middle` and `\right` MUST map to a growing delimiter with separators; `.` MUST mean no delimiter. | P1 | M4 | U |
| FR-MTH-115 | Font commands (`\mathrm`, `\mathbf`, `\mathit`, `\boldsymbol`, `\bm`, `\mathsf`, `\mathtt`, `\mathcal`, `\mathscr`, `\mathfrak`, `\mathbb`) MUST map to math style and script properties; each command makes a run of its own. | P1 | M4 | U |
| FR-MTH-116 | `\text`, `\textrm`, `\textbf`, `\textit` and `\mbox` MUST map to normal-text runs with the matching style. | P1 | M4 | U |
| FR-MTH-117 | Spacing commands MUST map to Unicode spaces (`\,` U+2009, `\:` and `\>` U+205F, `\;` U+2004, `\quad` U+2003, `\qquad` two U+2003, `~` U+00A0); `\!` MUST be dropped with a conversion warning. | P1 | M4 | U |
| FR-MTH-118 | The body of a large operator without braces MUST extend to the next top-level relation or binary operator, or the end of the group (`NaryBodyRule.UntilRelationOrBinary`). | P1 | M4 | U |
| FR-MTH-119 | `\limits` and `\nolimits` MUST set the n-ary limit location. | P1 | M4 | U |
| FR-MTH-120 | `\color{…}{…}` and `\textcolor{…}{…}` with CSS colour names or `[HTML]{RRGGBB}` MUST set the solid fill of the runs inside. | P2 | M4 | U |
| FR-MTH-121 | Unicode characters MUST be accepted directly in LaTeX input. | P1 | M4 | U |
| FR-MTH-122 | `ToLatex` MUST serialize every structure by the canonical rules of section 6.4 deterministically. | P1 | M4 | U |
| FR-MTH-123 | For any content produced by `ParseLatex`, `ParseLatex(ToLatex(x))` MUST be structurally equal to `x` (but for letters of the mathematical alphanumeric block, which come back as the plain letter with its style, section 6.4), and `ToLatex` MUST be idempotent on its own output. | P1 | M4 | U |
| FR-MTH-124 | Constructs without an exact counterpart (partial border boxes, skewed fractions, equation-array distribution flags, style switches) MUST be reported as conversion warnings in a `ConversionReport`. | P1 | M4 | U |

### 4.7 MathML conversion

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-140 | `ToMathML` with `MathMLProfile.Core` MUST produce MathML Core following the mapping of section 6.5, valid for HTML embedding. | P1 | M4 | U, C |
| FR-MTH-141 | `MathMLProfile.Full` MUST additionally use `menclose`, `columnalign`, `mpadded` attributes and other MathML 4 features where they are more exact. | P2 | M4 | U |
| FR-MTH-142 | With `IncludeLatexAnnotation`, output MUST wrap content in `semantics` with an `annotation encoding="application/x-tex"` holding the LaTeX. | P1 | M4 | U |
| FR-MTH-143 | Output MUST use the MathML namespace, set `display` from the item kind and be deterministic. | P1 | M4 | U |
| FR-MTH-144 | `ParseMathML` MUST import presentation MathML (Core and MathML 4, including `mfenced` and the token attributes of `mstyle` that have OMML equivalents), resolve character entities from the W3C table and reject DTDs. | P2 | M6 | U |
| FR-MTH-145 | Content MathML MUST be ignored with a conversion warning. | P2 | M6 | U |

### 4.8 UnicodeMath and plain text

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-160 | `ToUnicodeMath` MUST produce UnicodeMath linear format per UTN #28 for every structure (section 6.5.3). | P1 | M4 | U |
| FR-MTH-161 | `ParseUnicodeMath` MUST build OMML from UnicodeMath linear format, including the build-up rules for fractions, scripts, n-ary operators, radicals, matrices and equation arrays. | P2 | M6 | U |
| FR-MTH-162 | Plain-text extraction ([11] FR-TXT-321) MUST render math as UnicodeMath by default and as LaTeX on request. | P0 | M4 | U |
| FR-MTH-163 | Accessible text for exports MUST default to the LaTeX form, without the colours of the runs because it is read aloud, with UnicodeMath available as an option. | P1 | M4 | U |

### 4.9 Layout

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-180 | `MathLayoutEngine` MUST lay out every structure with the MathML Core algorithm named for it in section 6.6, using the `MATH` constants of the math font. | P1 | M4 | U, V |
| FR-MTH-181 | The math font MUST be the run's effective typeface when it has a `MATH` table; otherwise the first available font of `FontOptions.MathFallbackFonts` (default list in section 6.7); otherwise the degraded layout of section 6.7 with PS1906. | P1 | M4 | U, V |
| FR-MTH-182 | Display math MUST start in display style and inline math in text style; arguments MUST change style and script level as section 6.6.1 says, with `argSz` adjusting the script level. | P1 | M4 | U |
| FR-MTH-183 | Spacing between atoms MUST follow the class table of section 6.6.2, with atom classes from Unicode MathClass. | P1 | M4 | U, V |
| FR-MTH-184 | Letters without an explicit style MUST be rendered with the math alphanumeric forms of section 6.6.3; text already in math alphanumeric forms MUST render as stored. | P1 | M4 | U, V |
| FR-MTH-185 | Stretchy operators, delimiters, radicals, accents and group characters MUST use the `MATH` glyph variants, then glyph assemblies with `MinConnectorOverlap`, to reach their target size. | P1 | M4 | U, V |
| FR-MTH-186 | Script placement MUST apply italic correction and, when present, math kerning (`MathKernInfo`) at the attachment corners. | P1 | M4 | V |
| FR-MTH-187 | Accents MUST attach at the top-accent attachment points, rise above bases taller than `AccentBaseHeight`, and use flattened forms (`flac`) above `FlattenedAccentBaseHeight`. | P1 | M4 | V |
| FR-MTH-188 | Inline math MUST be measured as an inline object of [12] (FR-LYT-207) at the run's effective size, with its baseline on the text baseline. | P1 | M4 | U, V |
| FR-MTH-189 | Display math MUST occupy its paragraph and be positioned by its justification (`left`, `right`, `center`, `centerGroup`, default `centerGroup`). | P1 | M4 | V |
| FR-MTH-190 | Long display equations SHOULD break at top-level binary and relation operators (before them by default) when wider than the available width, honouring no-break boxes and manual breaks with align-at. | P2 | M4 | V |
| FR-MTH-191 | Equation arrays MUST align rows at their alignment points (runs with `m:aln`) and apply the row-spacing rule; matrices MUST apply column alignment, minimum column width and the spacing rules of section 6.6.4. | P1 | M4 | V |
| FR-MTH-192 | Phantoms, boxes and border boxes MUST follow section 6.6.5. | P1 | M4 | V |
| FR-MTH-193 | Math layout MUST be deterministic and cached per (math item version, size, provider version). | P1 | M4 | U, B |

### 4.10 Rendering and fallback pictures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-210 | Laid-out math MUST be emitted as glyph runs in the math font, filled rectangles for rules and filled paths for synthesized constructions, with fills from the effective run formatting. | P1 | M4 | V |
| FR-MTH-211 | Each math item MUST be wrapped in a `Formula` structure tag whose alternate text is the accessible text of FR-MTH-163 and whose MathML is available to [27]. | P1 | M4 | U |
| FR-MTH-212 | `IMathSnapshotService` MUST render the fallback picture of a changed shape with math as a PNG of the shape's bounds at 192 DPI with a transparent background. | P1 | M4 | U, V |
| FR-MTH-213 | `PptxSaveOptions.MathFallback` MUST choose `Picture` (default when the service is present), `LinearText` (default without it: the fallback shape carries the UnicodeMath text) or `None` (no `mc:Fallback`), and MUST never write a fallback picture that no longer matches the math. | P1 | M4 | R |

### 4.11 Interface rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-MTH-001 | Math types MUST follow API1–API12, with sealed classes, closed hierarchies and `IReadOnlyList<T>` plus mutation methods. | P0 | M4 | A |
| IR-MTH-002 | The model, builder and conversions MUST live in the document core without referencing `PowerSharp.Text` or `PowerSharp.Rendering`; layout and snapshots MUST live in `PowerSharp.Rendering`. | P0 | M4 | A |
| IR-MTH-003 | Conversion and layout options MUST be sealed records validated on construction. | P0 | M4 | U |

## 5. Serialization mapping

Namespaces: `m` = `http://schemas.openxmlformats.org/officeDocument/2006/math` (Strict: `http://purl.oclc.org/ooxml/officeDocument/math`), `a14` = `http://schemas.microsoft.com/office/drawing/2010/main`. Element names are those of ECMA-376-1:2016 §22.1.2. PPT and ODP mappings are in [22] and [23].

### 5.1 Containers and PresentationML embedding

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MTH-001 | `a14:m` as a child of `a:p` MUST map to `MathItem`, whose content is its single `m:oMathPara` (display) or `m:oMath` (inline) child; any other content of `a14:m` MUST be kept as `PreservedInline` ([11]). | P0 | M4 | R |
| SR-MTH-002 | `m:oMathPara` MUST map to `MathParagraph`, `m:oMathParaPr/m:jc@m:val` (`left`, `right`, `center`, `centerGroup`) to `Justification`, and each `m:oMath` child to a zone. | P0 | M4 | R |
| SR-MTH-003 | `m:oMath` MUST map to `MathZone`, its children to nodes in document order. | P0 | M4 | R |
| SR-MTH-004 | A shape-level `mc:AlternateContent` whose `mc:Choice Requires="a14"` holds a shape (`p:sp`, or `p:graphicFrame` for tables) with math MUST be read from the Choice, and its `mc:Fallback` MUST be preserved with its relationships, tied to the shape. | P0 | M4 | R |
| SR-MTH-005 | Writers MUST wrap every shape or graphic frame that contains a math item in `mc:AlternateContent` with `mc:Choice Requires="a14"` (declaring `xmlns:a14`) and the fallback chosen by FR-MTH-213; a shape read without the wrapper MUST be written with it (a documented normalization). | P0 | M4 | R, C |
| SR-MTH-006 | A `Picture` fallback MUST repeat the shape's non-visual and shape properties with `a:blipFill` (`a:blip r:embed` to the PNG, `a:stretch/a:fillRect`) and a text body of one paragraph holding a single space run with `a:noFill`, as PowerPoint writes it: with every lock of `a:spLocks` set except `noGrp` and `noSelect`, and without `p:style` and `useBgFill`. | P1 | M4 | R |
| SR-MTH-007 | A `LinearText` fallback MUST repeat the shape with its own fill and a text body in which each math item is replaced by its UnicodeMath text formatted with the properties of its first math run that has any. Tables, and shapes of notes pages, always get this fallback instead of a picture; PowerPoint does the same for notes. | P1 | M4 | R |
| SR-MTH-008 | When the math of a shape is unchanged since load, its preserved fallback MUST be written back verbatim with relationship IDs remapped (01 §6.4). | P0 | M4 | R |
| SR-MTH-009 | `ST_OnOff` values `on`, `off`, `true`, `false`, `1` and `0` MUST be read, an element without `m:val` MUST read as on, and writers MUST write `1` or `0`. | P0 | M4 | R |
| SR-MTH-010 | Writers MUST emit each structure as its property element first and its arguments in schema order, writing only declared properties. | P0 | M4 | C |
| SR-MTH-011 | Unknown elements and attributes inside math MUST be preserved at their positions (FR-MTH-012). | P0 | M4 | R |

### 5.2 Structures

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MTH-020 | `m:acc` (`m:accPr`: `m:chr`, `m:ctrlPr`; `m:e`) MUST map to `MathAccent`; `m:chr` default U+0302. | P0 | M4 | R |
| SR-MTH-021 | `m:bar` (`m:barPr`: `m:pos` `top` or `bot`, `m:ctrlPr`; `m:e`) MUST map to `MathBar`; default `bot`. | P0 | M4 | R |
| SR-MTH-022 | `m:borderBox` (`m:borderBoxPr`: `m:hideTop`, `m:hideBot`, `m:hideLeft`, `m:hideRight`, `m:strikeH`, `m:strikeV`, `m:strikeBLTR`, `m:strikeTLBR`, `m:ctrlPr`; `m:e`) MUST map to `MathBorderBox`; all flags default off. | P0 | M4 | R |
| SR-MTH-023 | `m:box` (`m:boxPr`: `m:opEmu`, `m:noBreak`, `m:diff`, `m:brk@m:alnAt` 1–255, `m:aln`, `m:ctrlPr`; `m:e`) MUST map to `MathBox`; `m:noBreak` default on, the others off. | P1 | M4 | R |
| SR-MTH-024 | `m:d` (`m:dPr`: `m:begChr`, `m:sepChr`, `m:endChr`, `m:grow`, `m:shp` `centered` or `match`, `m:ctrlPr`; `m:e`+) MUST map to `MathDelimiter`; defaults `(`, U+007C, `)`, grow on, `centered`; `m:val=""` MUST mean no character. | P0 | M4 | R |
| SR-MTH-025 | `m:eqArr` (`m:eqArrPr`: `m:baseJc` `top`, `center`, `bot`, `m:maxDist`, `m:objDist`, `m:rSpRule` 0–4, `m:rSp`, `m:ctrlPr`; `m:e`+) MUST map to `MathEquationArray`; defaults `center`, off, off, 0, 0. | P0 | M4 | R |
| SR-MTH-026 | `m:f` (`m:fPr`: `m:type` `bar`, `skw`, `lin`, `noBar`, `m:ctrlPr`; `m:num`, `m:den`) MUST map to `MathFraction`; default `bar`. | P0 | M4 | R |
| SR-MTH-027 | `m:func` (`m:funcPr`: `m:ctrlPr`; `m:fName`, `m:e`) MUST map to `MathFunction`. | P0 | M4 | R |
| SR-MTH-028 | `m:groupChr` (`m:groupChrPr`: `m:chr`, `m:pos`, `m:vertJc`, `m:ctrlPr`; `m:e`) MUST map to `MathGroupCharacter`; defaults U+23DF, `bot`, `top`. | P0 | M4 | R |
| SR-MTH-029 | `m:limLow` and `m:limUpp` (`m:limLowPr` or `m:limUppPr`: `m:ctrlPr`; `m:e`, `m:lim`) MUST map to `MathLowerLimit` and `MathUpperLimit`. | P0 | M4 | R |
| SR-MTH-030 | `m:m` (`m:mPr`: `m:baseJc`, `m:plcHide`, `m:rSpRule`, `m:cGpRule`, `m:rSp`, `m:cSp`, `m:cGp`, `m:mcs` with `m:mc`/`m:mcPr`/`m:count` and `m:mcJc` `left`, `center`, `right`, `m:ctrlPr`; `m:mr`+ of `m:e`+) MUST map to `MathMatrix`; defaults `center`, off, 0, 0, 0, 0, 0, column alignment `center`. | P0 | M4 | R |
| SR-MTH-031 | Matrix rows with different cell counts MUST be padded with empty cells and `m:mcs` counts that do not sum to the column count MUST be normalized on write, both with PS1907. | P1 | M4 | U |
| SR-MTH-032 | `m:nary` (`m:naryPr`: `m:chr`, `m:limLoc` `undOvr` or `subSup`, `m:grow`, `m:subHide`, `m:supHide`, `m:ctrlPr`; `m:sub`, `m:sup`, `m:e`) MUST map to `MathNary`; defaults U+222B, the limit location of section 6.1, off, off, off. | P0 | M4 | R |
| SR-MTH-033 | `m:phant` (`m:phantPr`: `m:show`, `m:zeroWid`, `m:zeroAsc`, `m:zeroDesc`, `m:transp`, `m:ctrlPr`; `m:e`) MUST map to `MathPhantom`; `m:show` default on, the others off. | P1 | M4 | R |
| SR-MTH-034 | `m:rad` (`m:radPr`: `m:degHide`, `m:ctrlPr`; `m:deg`, `m:e`) MUST map to `MathRadical`; default off. | P0 | M4 | R |
| SR-MTH-035 | `m:sPre` (`m:sPrePr`: `m:ctrlPr`; `m:sub`, `m:sup`, `m:e`) MUST map to `MathPreSubSuperscript`. | P0 | M4 | R |
| SR-MTH-036 | `m:sSub` (`m:e`, `m:sub`), `m:sSup` (`m:e`, `m:sup`) and `m:sSubSup` (`m:sSubSupPr`: `m:alnScr`, `m:ctrlPr`; `m:e`, `m:sub`, `m:sup`) MUST map to `MathSubscript`, `MathSuperscript` and `MathSubSuperscript`; `m:alnScr` default off. | P0 | M4 | R |
| SR-MTH-037 | Argument elements `m:e`, `m:num`, `m:den`, `m:fName`, `m:lim`, `m:sub`, `m:sup` and `m:deg` (`m:argPr/m:argSz` −2 to 2, content, trailing `m:ctrlPr`) MUST map to `MathArgument` with its size and control properties. Writers MUST leave out `m:argSz` when the argument has no node or only runs without text, because PowerPoint 16.0 (build 20625) does not open a file that has it there. | P0 | M4 | R |
| SR-MTH-038 | A structure missing a required argument element MUST be repaired with an empty argument and PS1907. | P1 | M4 | U |

### 5.3 Runs and values

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-MTH-050 | `m:r` (`m:rPr`?, `a:rPr` or `w:rPr`?, run content) MUST map to `MathRun`; writers MUST order `m:rPr`, `a:rPr`, `m:t`. | P0 | M4 | R |
| SR-MTH-051 | `m:rPr` children `m:lit`, `m:nor`, `m:scr` (`roman`, `script`, `fraktur`, `double-struck`, `sans-serif`, `monospace`), `m:sty` (`p`, `b`, `i`, `bi`), `m:brk@m:alnAt` and `m:aln` MUST map to `MathRunProperties`. | P0 | M4 | R |
| SR-MTH-052 | `m:t` MUST be read with whitespace preserved, consecutive `m:t` elements of one run MUST be concatenated, and writers MUST add `xml:space="preserve"` when the text has leading, trailing or repeated spaces. | P0 | M4 | R |
| SR-MTH-053 | WordprocessingML run content other than `w:t` inside `m:r` (`w:br`, `w:sym`, `w:tab`) MUST be preserved. | P2 | M4 | R |
| SR-MTH-054 | `m:ctrlPr` MUST map its `a:rPr` to `ControlProperties` and preserve `w:rPr`, `w:ins` and `w:del` from WordprocessingML. | P0 | M4 | R |
| SR-MTH-055 | `ST_Char` values MUST hold one Unicode code point or the empty string; longer values MUST keep their first code point with PS1907. | P1 | M4 | U |
| SR-MTH-056 | `m:argSz` and `m:alnAt` values outside their ranges MUST be clamped with PS1907, keeping the original token for unedited round-trip. | P1 | M4 | U |
| SR-MTH-057 | Math in Strict documents MUST be read and written with the Strict math namespace. | P1 | M4 | R |
| SR-MTH-058 | Rewritten math MUST use the prefixes `m`, `a14`, `a` and `mc` and be byte-identical for identical models (C8). | P0 | M4 | R |

## 6. Behaviour and algorithms

### 6.1 Defaults

PresentationML has no `m:mathPr`, so PowerSharp fixes the document-level values Word would take from it:

| Setting | Value |
|---|---|
| Math font | `Cambria Math` for runs PowerSharp creates; otherwise the run's effective typeface |
| Break on binary operators | before the operator |
| Small fractions, left and right margins, pre/post/inter/intra spacing | off, 0 |
| Display default | on (an `m:oMathPara` is display math) |
| Default justification | `centerGroup` |
| Wrap indent | 1440 twips (1 inch) |
| N-ary limit location when `m:limLoc` is absent | `subSup` for integral operators (U+222B–U+2233, U+2A0B–U+2A1C), `undOvr` for all others |

Structure defaults are those of section 5.2. Math run style when `m:sty` is absent follows section 6.6.3.

### 6.2 How PowerPoint stores math

- An equation shape is a `p:sp` whose paragraphs contain `a14:m`; PowerPoint wraps the whole shape in `mc:AlternateContent` with `mc:Choice Requires="a14"` and a `mc:Fallback` copy of the shape filled with a picture of the rendered equation and carrying an invisible space as text. Table cells with math wrap the `p:graphicFrame` the same way.
- Display math is `a14:m` holding `m:oMathPara`, usually alone in its paragraph; inline math is `a14:m` holding `m:oMath` among runs.
- Math runs carry DrawingML run properties (`a:rPr` with `a:latin typeface="Cambria Math"`, often `i="1"`), and their text usually holds mathematical alphanumeric characters (𝑥 U+1D465) rather than plain letters.
- Control properties hold `a:rPr` as well.

Readers accept all of this and also plain letters, `w:rPr`, and `a14:m` without the wrapper.

### 6.3 LaTeX input

Grammar (math mode only; `%` starts a comment to the end of the line; white space separates tokens and is otherwise ignored):

```
formula     = { term } ;
term        = atom [ scripts ] ;
scripts     = "^" arg [ "_" arg ] | "_" arg [ "^" arg ] | primes [ scripts ] ;
primes      = "'" { "'" } ;
arg         = "{" formula "}" | token ;
atom        = "{" formula "}" | command | environment | character ;
command     = "\" letters [ "*" ] { "[" formula "]" | "{" formula "}" } | "\" non-letter ;
environment = "\begin{" name "}" [ "{" column-spec "}" ] row { "\\" row } "\end{" name "}" ;
row         = formula { "&" formula } ;
```

| LaTeX | OMML |
|---|---|
| `x^a`, `x_a`, `x_a^b` | `m:sSup`, `m:sSub`, `m:sSubSup` |
| `{}_a^b x`, `\prescript{a}{b}{x}` | `m:sPre` |
| `x'`, `x''`, `x'''` | `m:sSup` with U+2032, U+2033, U+2034 |
| `\frac`, `\dfrac`, `\tfrac`, `\cfrac` | `m:f` (`bar`) |
| `\binom`, `\dbinom`, `\tbinom` | `m:d` (`(`, `)`) holding `m:f` (`noBar`) |
| `\sqrt{a}`, `\sqrt[n]{a}` | `m:rad` with `m:degHide`, or with `m:deg` |
| `\sum`, `\prod`, `\coprod`, `\bigcap`, `\bigcup`, `\bigwedge`, `\bigvee`, `\bigodot`, `\bigoplus`, `\bigotimes`, `\biguplus`, `\bigsqcup`, `\int`, `\iint`, `\iiint`, `\oint`, `\oiint`, `\oiiint`, with `\limits`/`\nolimits` and scripts | `m:nary` with `m:chr`, `m:limLoc`, `m:sub`, `m:sup`, hide flags for absent limits, and the body (FR-MTH-118) as `m:e` |
| `\sin` … (the names of FR-MTH-094), `\operatorname{f}` | `m:func`; with `_` on `\lim`, `\limsup`, `\liminf`, `\max`, `\min`, `\sup`, `\inf`, `\operatorname*` the name becomes `m:limLow`; on others `m:sSub` |
| `\left( … \middle\| … \right)` (any delimiter, `.` for none) | `m:d` with `m:begChr`, `m:sepChr`, `m:endChr`, one `m:e` per part |
| `\overline`, `\underline` | `m:bar` (`top`, `bot`) |
| `\hat`, `\widehat` U+0302; `\check`, `\widecheck` U+030C; `\tilde`, `\widetilde` U+0303; `\acute` U+0301; `\grave` U+0300; `\dot` U+0307; `\ddot` U+0308; `\dddot` U+20DB; `\ddddot` U+20DC; `\breve` U+0306; `\bar` U+0305; `\vec` U+20D7; `\mathring` U+030A; `\overleftarrow` U+20D6; `\overrightarrow` U+20D7; `\overleftrightarrow` U+20E1 | `m:acc` with that `m:chr` |
| `\overbrace{a}^{t}`, `\underbrace{a}_{t}` (also `\overbracket`, `\underbracket`, `\overparen`, `\underparen`) | `m:limUpp` or `m:limLow` around `m:groupChr` (U+23DE top, U+23DF bottom; U+23B4, U+23B5; U+23DC, U+23DD) |
| `\overset{t}{a}`, `\stackrel{t}{a}`, `\underset{t}{a}` | `m:limUpp`, `m:limLow` |
| `\xrightarrow[b]{t}`, `\xleftarrow[b]{t}` | `m:groupChr` (U+2192 or U+2190, `top`) with `t` above and `b` below |
| `\boxed`, `\fbox` | `m:borderBox` |
| `\cancel`, `\bcancel`, `\xcancel` | `m:borderBox` with all sides hidden and `strikeBLTR`, `strikeTLBR`, or both |
| `\phantom`, `\hphantom`, `\vphantom`, `\smash` | `m:phant` (show off; show off with zero ascent and descent; show off with zero width; show on with zero ascent and descent) |
| `\text`, `\textrm`, `\textbf`, `\textit`, `\mbox` | runs with `m:nor`; bold and italic are `b` and `i` of the `a:rPr` of the run, because `CT_RPR` has no `m:sty` beside `m:nor` |
| Font commands (FR-MTH-115) | `m:sty` and `m:scr` on the runs inside |
| `matrix`; `pmatrix`, `bmatrix`, `Bmatrix`, `vmatrix`, `Vmatrix` | `m:m`; the same inside `m:d` with `( )`, `[ ]`, `{ }`, `\| \|`, `‖ ‖` |
| `smallmatrix` | `m:m` with `m:argSz` −1 in every cell |
| `array{lcr…}` | `m:m` with `m:mcs` column alignments |
| `cases`, `dcases` | `m:d` (`{`, no end character) holding `m:eqArr` with `m:aln` at each `&` |
| `aligned`, `align`, `align*`, `split` | `m:eqArr` with `m:aln` at each `&` |
| `gathered`, `gather`, `equation`, `equation*` | `m:eqArr` without alignment points, or the bare contents for `equation` |
| `\color`, `\textcolor` (P2) | solid fill in the runs' `a:rPr` |
| `\displaystyle` (P2) | `undOvr` on following n-ary operators; other style switches dropped with a warning |
| `\label`, `\tag`, `\nonumber`, `\notag`, `\big`-family sizes | dropped (sizes keep the plain delimiter character) with a warning |
| `\not` before a relation | the precomposed negated relation when one exists (`\not\in` → ∉), else U+0338 |
| Symbol commands and Unicode characters | runs with the mapped characters |

### 6.4 LaTeX output

`ToLatex` writes canonical LaTeX that `ParseLatex` reads back to the same structure:

1. Every argument is braced (`x^{2}`, `\frac{a}{b}`) when `AlwaysBrace` is set (default).
2. Letters whose style is the default math italic are written plainly; mathematical alphanumeric characters become their base letter inside the matching font command (`𝐚` → `\mathbf{a}`); runs with `m:sty p` become `\mathrm{…}`; normal-text runs become `\text{…}` with `\`, `{`, `}`, `$`, `&`, `#`, `^`, `_`, `~`, `%` escaped.
3. Characters with a command in the symbol table are written as the command (unless `UseUnicodeSymbols`); others stay as Unicode.
4. Structures follow the table of section 6.3 in reverse: growing delimiters become `\left … \middle … \right` (empty character as `.`), non-growing ones plain characters; `m:d` holding a lone no-bar fraction with `( )` becomes `\binom`; other no-bar fractions `\genfrac{}{}{0pt}{}{a}{b}`; skewed fractions `\sfrac{a}{b}`; linear fractions `a/b`; n-ary operators their command with `\limits` or `\nolimits` only when they differ from the operator's default; functions their command when known, else `\operatorname{…}`; matrices `matrix`, or `array` when columns are not all centred; equation arrays `aligned` (with alignment points) or `gathered`; border boxes `\boxed`, `\cancel`, `\bcancel`, `\xcancel`, partial borders as `\boxed` with a conversion warning; boxes as their content; phantoms the matching phantom command.
5. Spaces: U+2009 `\,`, U+205F `\:`, U+2004 `\;`, U+2003 `\quad`.
6. Output is single-line, with one space between tokens only where LaTeX needs it.

### 6.5 MathML and UnicodeMath

#### 6.5.1 MathML structure mapping

| OMML | MathML Core | Full profile additions |
|---|---|---|
| `m:oMathPara` zone, `m:oMath` | `<math display="block">`, `<math display="inline">` | |
| `m:f` `bar`, `noBar` | `<mfrac>`, `<mfrac linethickness="0">` | |
| `m:f` `skw`, `lin` | `<mrow>` num `<mo>/</mo>` den | `bevelled` |
| `m:rad` | `<msqrt>`, `<mroot>` | |
| `m:sSub`, `m:sSup`, `m:sSubSup`, `m:sPre` | `<msub>`, `<msup>`, `<msubsup>`, `<mmultiscripts>` with `<mprescripts/>` | |
| `m:nary` | `<munderover>`, `<munder>`, `<mover>`, `<msubsup>`, `<msub>`, `<msup>` or a bare `<mo>` by limit location and hidden limits, with `<mo largeop="true" movablelimits="false">` and the body in `<mrow>` | |
| `m:d` | `<mrow>` with `<mo fence="true">` begin and end, `<mo separator="true">` separators, `stretchy` from `m:grow`, `symmetric` from `m:shp` | |
| `m:acc` | `<mover accent="true">` with the accent's spacing form in `<mo>` | |
| `m:bar` | `<mover>` with `<mo>‾</mo>` (U+203E), `<munder>` with `<mo>_</mo>` | |
| `m:groupChr` | `<munder>` or `<mover>` with a stretchy `<mo>` | |
| `m:limLow`, `m:limUpp` | `<munder>`, `<mover>` | |
| `m:m` | `<mtable>` of `<mtr>`/`<mtd>`; non-centred columns get `style="text-align:…"` | `columnalign` |
| `m:eqArr` | `<mtable>` whose rows are split at the alignment point into a right-aligned and a left-aligned `<mtd>` | `maligngroup` |
| `m:func` | `<mrow>` name `<mo>&#x2061;</mo>` argument | |
| `m:box` | `<mrow>` | |
| `m:borderBox` | `<mrow style="border:…">` | `<menclose notation="…">` |
| `m:phant` | `<mphantom>`, or `<mpadded>` with zero `width`, `height` or `depth` | |

#### 6.5.2 Tokens

Run text splits into tokens: maximal digit sequences with an inner decimal point become `<mn>`; each letter (plain or mathematical alphanumeric) becomes `<mi>`, except multi-letter function names and upright runs, which become one `<mi>`; characters whose MathClass is B, R, L, O, C, F, P, V or U become `<mo>`; normal-text runs become `<mtext>`; spaces become `<mspace width="…">`. Styled letters are written as mathematical alphanumeric characters (MathML Core has no `mathvariant` except `normal`).

#### 6.5.3 UnicodeMath

UnicodeMath follows UTN #28: fractions `a/b` (parenthesized operands when not single tokens), no-bar fractions with U+00A6, skewed with U+2044 and linear with U+2215; scripts with `_` and `^`; radicals with U+221A, U+221B, U+221C and `√(n&a)`; n-ary operators with their character, limits and U+2592 before the body; delimiters as their characters with U+2502 separators; matrices `■(a&b@c&d)`; equation arrays `█(…@…)`; accents as combining marks after the base; over and under bars and group characters as their operators applied to a parenthesized argument; limits with U+252C (below) and U+2534 (above); boxes with U+25A1, border boxes with U+25AD, phantoms with U+27E1; function application with U+2061. Round-trip examples from UTN #28 form the test set (TR-MTH-006).

### 6.6 Layout

#### 6.6.1 Styles and script levels

| Context | Child style |
|---|---|
| Display zone / inline zone | display / text |
| Fraction (`bar`, `noBar`) numerator and denominator | one step smaller (display → text → script → script-script); denominator cramped. PowerPoint keeps the parts of a `bar` fraction that is itself part of a display fraction at full size (`DisplayFractionsKeepSize`) |
| Linear and skewed fraction parts | same style (skewed: script, calibration `SkewedFractionStyle`) |
| Radical base / degree | same style cramped / script-script |
| Subscripts, superscripts, pre-scripts, n-ary limits, lower and upper limits | script level + 1 (script, then script-script); PowerPoint does not cramp subscripts (`SubscriptsAreCramped`) |
| Accent and bar bases | same style, cramped |
| Matrix and equation-array cells | same style: PowerPoint keeps display style |
| Arguments of a delimiter with separators | text style when the parent is display, else the same (`SeparatedArgumentsAreInline`) |
| Delimiter with one argument, function, box, phantom and border-box arguments, n-ary bodies | same style |

`m:argSz` *k* changes the script level by −*k* (clamped to −2…2); in PowerPoint a positive *k* undoes script levels and never makes an argument larger than the text. Size at level *L*: base × (`ScriptPercentScaleDown` / 100) for *L* = 1, × (`ScriptScriptPercentScaleDown` / 100) for *L* = 2, × (100 / `ScriptPercentScaleDown`)^|*L*| for negative *L*.

#### 6.6.2 Atom classes and spacing

Classes come from Unicode MathClass: N and A → Ord; B → Bin; R → Rel; O → Open; C → Close; P → Punct; L → Op; V → Bin; U, D, S, G, X → Ord; F → Open or Close by position. Fractions are Inner; so are delimiters and matrices in the `Standard` calibration, while in PowerPoint a delimiter opens on its left and closes on its right, and a matrix or equation array is Ord; n-ary operators and function names are Op, and the whole n-ary or function structure ends as Inner; scripted nodes take their base's class. The gap between an n-ary operator and its body is thin, but 0 before an opening delimiter, and before a letter when the limits stand beside a display operator. The hyphen-minus is drawn as U+2212 and is a Bin. A Bin is re-classed as Ord when it starts a zone or follows Bin, Op, Rel, Open or Punct, or precedes Rel, Close or Punct.

Space inserted between adjacent atoms (rows: left atom; columns: right atom), in mu = em / 18: thin = 3, medium = 4, thick = 5; values in parentheses only in display and text styles; `—` cannot occur after re-classing.

| | Ord | Op | Bin | Rel | Open | Close | Punct | Inner |
|---|---|---|---|---|---|---|---|---|
| Ord | 0 | thin | (medium) | (thick) | 0 | 0 | 0 | (thin) |
| Op | thin | thin | — | (thick) | 0 | 0 | 0 | (thin) |
| Bin | (medium) | (medium) | — | — | (medium) | — | — | (medium) |
| Rel | (thick) | (thick) | — | 0 | (thick) | 0 | 0 | (thick) |
| Open | 0 | 0 | — | 0 | 0 | 0 | 0 | 0 |
| Close | 0 | thin | (medium) | (thick) | 0 | 0 | 0 | (thin) |
| Punct | (thin) | (thin) | — | (thin) | (thin) | (thin) | (thin) | (thin) |
| Inner | (thin) | thin | (medium) | (thick) | (thin) | 0 | (thin) | (thin) |

The table is calibrated against PowerPoint renders in S19.21 (constant `MathSpacing`).

#### 6.6.3 Letter styles

When `m:sty` is absent, Latin letters and lower-case Greek letters render in math italic, and so does upper-case Greek, as in PowerPoint (`MathItalicConvention.Iso`, the convention of the `PowerPoint` calibration; `TeX` keeps upper-case Greek upright); digits, operators and multi-letter runs in `m:fName` render upright. `m:sty` and `m:scr` select the Mathematical Alphanumeric Symbols forms (bold, italic, bold italic, script, bold script, fraktur, bold fraktur, double-struck, sans-serif and its bold, italic and bold italic forms, monospace), using the Letterlike Symbols code points where the block has holes (for example italic h → U+210E, script B → U+212C, fraktur C → U+212D, double-struck R → U+211D). Text already in these forms renders unchanged. `m:nor` runs render in the run's font with ordinary text rules.

#### 6.6.4 Structures

The rules below and in sections 6.6.5 to 6.6.7 were compared with PowerPoint 16.0 build 20625 on 226 equations and 162 delimiters in Cambria Math at 24 pt. `MathLayoutCalibration` has a switch for each difference and two presets: `PowerPoint`, the default, and `Standard`, which follows MathML Core and the `MATH` table.

| Structure | Algorithm | `MATH` constants |
|---|---|---|
| Fraction `bar` | MathML Core `mfrac`. PowerPoint widens the rule over or under a part that is only another `bar` fraction by 0.05 em at each side and lets it start 0.1 em further left | FractionNumerator(DisplayStyle)ShiftUp, FractionDenominator(DisplayStyle)ShiftDown, FractionNum(DisplayStyle)GapMin, FractionDenom(DisplayStyle)GapMin, FractionRuleThickness, AxisHeight |
| Fraction `noBar` | `mfrac` with zero line thickness | StackTopShiftUp, StackTopDisplayStyleShiftUp, StackBottomShiftDown, StackBottomDisplayStyleShiftDown, StackGapMin, StackDisplayStyleGapMin |
| Fraction `skw` | OpenType skewed fraction: numerator raised, denominator lowered, separated by the slash | SkewedFractionHorizontalGap, SkewedFractionVerticalGap |
| Fraction `lin` | Inline numerator, slash, denominator; the slash is the first of U+2044, U+2215 and `/` in the font whose ink stays within its advance | none |
| Radical | `msqrt` and `mroot` with a stretched U+221A and an overbar rule | Radical(DisplayStyle)VerticalGap, RadicalRuleThickness, RadicalExtraAscender, RadicalKernBeforeDegree, RadicalKernAfterDegree, RadicalDegreeBottomRaisePercent |
| Sub-, super-, sub-super- and pre-scripts | `msub`, `msup`, `msubsup`, `mmultiscripts` | SubscriptShiftDown, SubscriptTopMax, SubscriptBaselineDropMin, SuperscriptShiftUp, SuperscriptShiftUpCramped, SuperscriptBottomMin, SuperscriptBaselineDropMax, SubSuperscriptGapMin, SuperscriptBottomMaxWithSubscript, SpaceAfterScript; italic correction and math kerning. When the gap is too small, PowerPoint moves the subscript down by half of what is missing and the superscript up by the rest, which is at most what SuperscriptBottomMaxWithSubscript allows |
| N-ary, `undOvr` | `munderover` on a large operator (display size per DisplayOperatorMinHeight, and at least 1.3 times the text form; with grow, stretched to the body height). In an inline zone the limits always stand beside the operator | UpperLimitGapMin, UpperLimitBaselineRiseMin, LowerLimitGapMin, LowerLimitBaselineDropMin |
| N-ary, `subSup` | `msubsup` on a large operator, superscript shifted by the italic correction | Script constants |
| Delimiter | `mrow` with stretchy fences and separators (section 6.6.6) | AxisHeight, DelimitedSubFormulaMinHeight |
| Accent | `mover` with `accent="true"` | AccentBaseHeight, FlattenedAccentBaseHeight, top-accent attachments |
| Bar | Over or under rule | OverbarVerticalGap, OverbarRuleThickness, OverbarExtraAscender, UnderbarVerticalGap, UnderbarRuleThickness, UnderbarExtraDescender |
| Group character | `munder`/`mover` with a horizontally stretched operator; `vertJc` selects whether the base or the character keeps the baseline; when it is the character, the base has script size | StretchStackTopShiftUp, StretchStackBottomShiftDown, StretchStackGapAboveMin, StretchStackGapBelowMin |
| Lower and upper limit | `munder`/`mover` (StretchStack constants when the base is a stretched construction) | LowerLimit and UpperLimit constants |
| Matrix, equation array | Table layout (section 6.6.5) | MathLeading |
| Function | Name, function application (thin space unless the argument starts with Open), argument | Spacing table |
| Box, phantom, border box | Section 6.6.5 | OverbarRuleThickness |

#### 6.6.5 Tables, boxes, phantoms and borders

- PowerPoint ignores the spacing rules (`rSpRule`, `rSp`, `cGpRule`, `cGp`, `cSp`) and `mcJc`: columns are centred, the column gap is 1 em, and rows have the line height of the font as baseline distance with a gap of at least StackDisplayStyleGapMin. The `PowerPoint` calibration does the same; the next two items describe the `Standard` calibration.
- Rows: a math line is MathLeading + ascent + descent at the current size. Row-spacing rules give a baseline distance of at least 1, 1.5 or 2 lines (rules 0–2), exactly `rSp` twips (rule 3), or `rSp` half-lines (rule 4); rows never overlap (gap at least MathLeading).
- Columns: the column gap is 1, 1.5 or 2 em (`cGpRule` 0–2), exactly `cGp` twips (3) or `cGp` half-ems (4); every column is at least `cSp` twips wide; cells align by their column's `mcJc`. Equation-array rows align their alignment points (`&` in the text) on one x position; PowerPoint ignores `m:aln` there. `baseJc` puts the array's baseline at the first row, the axis-centred middle, or the last row.
- Boxes draw nothing; `opEmu` makes the box an Op atom for spacing; `noBreak` forbids breaks inside; `diff` inserts a thin space before the box when it follows an Ord; `brk` forces a break before the box (P2); `aln` is an alignment point.
- Phantoms with `show` off draw nothing but keep their metrics; `zeroWid`, `zeroAsc` and `zeroDesc` set the corresponding metric to zero; `transp` makes the phantom transparent for spacing (P2).
- Border boxes draw rules of OverbarRuleThickness on the unhidden sides with 3 mu padding; horizontal and vertical strikes pass through the centre, diagonal strikes join the corners.

#### 6.6.6 Stretching

1. Compute the target: vertical size = height + depth of the content, symmetric around the axis for `centered` delimiters (2 × max(height − axis, depth + axis)), exact for `match`; horizontal size = the base width.
2. Use the base glyph or the first `MathGlyphVariantRecord` whose advance reaches the target.
3. Otherwise build the `GlyphAssembly`: choose the smallest number of extender repetitions whose assembled size, with connector overlaps between `MinConnectorOverlap` and the parts' connector lengths, reaches the target, and spread the overlap evenly. There are at most 1,000 repetitions; a larger target gets the largest assembly within that limit.
4. Otherwise use the largest variant; in the degraded layout, synthesize the shape (section 6.7).

PowerPoint chooses delimiters differently; the `PowerPoint` calibration follows what was measured with letters of 24 to 90 pt in delimiters of 24 pt (em is that of the delimiter):

- When the height symmetric around the axis is at most 1.85 em (measured between 1.76 and 1.90), a glyph must reach that height less 0.155 em, and stands symmetric around the axis.
- Higher content only needs its own height + depth less 0.155 em, and the axis divides the glyph in the proportion in which it divides the content.
- A delimiter without a partner, such as the brace of cases, around more than plain letters needs 0.1 em more than the height + depth of the content.
- An assembly is 0.1 em lower than the content and symmetric around the axis.

#### 6.6.7 Display math and breaking

A display zone is laid out at the available width of its paragraph and placed by its justification; `centerGroup` aligns the zones of one math paragraph at their left edges and centres the group. Inline zones are inline objects of [12]. Long display equations (P2) break before top-level Bin and Rel atoms with a greedy fit that prefers the last Rel on the line; as in PowerPoint, continuation lines start with the operator at the left edge and have the line spacing of text; manual breaks come from boxes with `brk` and from runs with `m:brk`, whose `alnAt` selects the alignment.

### 6.7 Fallback math fonts and degraded layout

`FontOptions.MathFallbackFonts` defaults to: Cambria Math, STIX Two Math, Latin Modern Math, XITS Math, Libertinus Math, TeX Gyre Termes Math, TeX Gyre Pagella Math, Fira Math, Noto Sans Math, Asana Math. When none is available, the degraded layout uses the run's text font, or a fallback font for text when that is missing too, and these constants (em fractions, from the default TeX font parameters; θ is the font's underline thickness or 0.04 em; x is the x-height):

| Constant | Value |
|---|---|
| AxisHeight | 0.25 |
| Rule thicknesses (fraction, radical, overbar, underbar) | θ |
| FractionNumeratorDisplayStyleShiftUp, FractionNumeratorShiftUp | 0.677, 0.394 |
| FractionDenominatorDisplayStyleShiftDown, FractionDenominatorShiftDown | 0.686, 0.345 |
| StackTopShiftUp, StackBottomShiftDown | 0.444, 0.345 |
| Fraction gaps (display, text) | 3θ, θ |
| SuperscriptShiftUp, SuperscriptShiftUpCramped, SubscriptShiftDown | 0.413, 0.289, 0.15 |
| SuperscriptBaselineDropMax, SubscriptBaselineDropMin | 0.386, 0.05 |
| SubSuperscriptGapMin, SuperscriptBottomMin, SubscriptTopMax | 4θ, x / 4, 0.8 x |
| RadicalVerticalGap, RadicalDisplayStyleVerticalGap | 1.25θ, θ + x / 4 |
| UpperLimitGapMin, LowerLimitGapMin, UpperLimitBaselineRiseMin, LowerLimitBaselineDropMin | 0.111, 0.167, 0.2, 0.6 |
| DelimitedSubFormulaMinHeight, DisplayOperatorMinHeight | 1.01, 1.4 |
| ScriptPercentScaleDown, ScriptScriptPercentScaleDown | 70, 50 |
| SpaceAfterScript, AccentBaseHeight | 0.056, x |

Large operators without variants are scaled uniformly to DisplayOperatorMinHeight in display style. Stretchy delimiters, radical signs, braces and arrows without variants are synthesized as filled paths (parentheses as tapered arcs, brackets and bars as rectangles, braces as cubic curves, radicals as a tick and two diagonals joined to the overbar). Accents use the text font's spacing accent centred over the base's ink. PS1906 is reported once per render.

### 6.8 Fallback pictures

At save, for each shape whose math changed since load or is new: with `MathFallback = Picture` and `IMathSnapshotService` present, render the shape alone (geometry, fill, outline and text) at 192 DPI with a transparent background, add the PNG to the image collection (deduplicated by hash) and write the fallback of SR-MTH-006; with `LinearText`, write SR-MTH-007; with `None`, write the shape without `mc:AlternateContent` fallback. Shapes whose math did not change keep their preserved fallback (SR-MTH-008).

### 6.9 PowerPoint deviation register

The rows come from the [MS-OI29500] entries of §22.1, which mostly describe Word, and from files made in PowerPoint 16.0 build 20625. The evidence and the list of entries are in [docs/research/math/powerpoint-math-storage.md](../research/math/powerpoint-math-storage.md). `MathDeviationTests` has one test per row.

| # | Behaviour | PowerSharp | Status |
|---|---|---|---|
| 1 | PowerPoint stores mathematical alphanumeric characters in `m:t` | Preserve; recognize as styled letters (FR-MTH-053) | confirmed (PowerPoint) |
| 2 | PowerPoint uses `a:rPr` in runs and control properties, and writes `w:rPr` input back as `a:rPr` | Read and write `a:rPr`; preserve `w:rPr` | confirmed (PowerPoint) |
| 3 | Shapes with math are wrapped in `mc:AlternateContent`; an edited shape gets a picture fallback | SR-MTH-004 to SR-MTH-008 | confirmed (PowerPoint) |
| 4 | Without `m:limLoc`, display math puts integral limits beside the operator and other n-ary limits under and over it; the element is not added on save ([MS-OI29500] `naryLim`, `intLim`) | Section 6.1 | confirmed (PowerPoint) |
| 5 | Long display equations wrap inside the text box, before a binary operator, and continue at the left edge | FR-MTH-190 (P2); the model gets no break | confirmed (PowerPoint) |
| 6 | Upper-case Greek letters are italic, not upright as first assumed | Kept as stored; drawn italic (section 6.6.3) | corrected (PowerPoint) |
| 7 | Inline math puts n-ary limits beside the operator even with `m:limLoc` `undOvr` | Keep the declared value; layout follows PowerPoint | observed (PowerPoint) |
| 8 | Without `m:pos`, bars and group characters are at the bottom (the standard says top for bars) | Default `bot` | confirmed (PowerPoint, `barPr`, `pos`) |
| 9 | `m:noBreak` is on when absent; an operator emulator is a binary operator and never breaks | Default on | [MS-OI29500] `noBreak`, `opEmu` |
| 10 | Without justification the zones are centred as a group, left-aligned with each other, inside the margins | `centerGroup` | confirmed (PowerPoint, `ST_Jc`) |
| 11 | Office follows the schema where the prose is narrower or wrong: `sSup` is a superscript; `sub`, `sup`, `lim`, `baseJc`, `rSp`, `rSpRule` and `mc` serve every parent the schema allows; an omitted `supHide` shows the upper limit | Follow the schema | [MS-OI29500] |
| 12 | Omitted values: `count` 1, `scr` roman, `sty` italic, `rSpRule` single. Word requires the `val` of `scr`, `sty`, `defJc` and `mathFont` | Same defaults; an absent `val` is tolerated | [MS-OI29500] |
| 13 | Word limits counts and values (64 matrix columns, `cSp` 31680, `alnAt` below the operator index, `unsignedShort` for unsigned values); PowerPoint keeps a 65-column matrix | Not enforced; the limits of spec 04 apply | confirmed (PowerPoint, columns) |
| 14 | Word merges adjacent zones, refuses nesting and `br`, ignores `tab`, allows hyperlinks, smart tags and revision marks, and always keeps spaces in `m:t` | Preserve what is read; keep spaces | [MS-OI29500] `oMath`, `oMathPara`, `r`, `t` |
| 15 | Document math settings (`defJc`, margins, `dispDef`, `mathFont`, spacing) are Word features | A presentation has none; nothing is applied | [MS-OI29500] |
| 16 | Layout behaviours: `aln`, `alnAt` and `brk`, `grow` and `shp`, hidden non-empty arguments, `smallFrac`, `maxDist`, `objDist`, `transp`, `ST_BreakBin`, `baseJc` alignment | Keep the declared values; the layout tasks of S19.14 to S19.21 confirm each in PowerPoint | [MS-OI29500], not observed |

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-MTH-001 | Math MUST render only through scene construction from the layout of section 6.6, identically in every backend. | P1 | M4 | V |
| RR-MTH-002 | Fraction bars, radical overbars, bars and border-box sides MUST render as filled rectangles at the layout positions, without pixel snapping. | P1 | M4 | V |
| RR-MTH-003 | Structure glyphs (delimiters, n-ary operators, radical signs, accents, group characters) MUST use the structure's control-property formatting, falling back to the formatting of the structure's first run. | P1 | M4 | V |
| RR-MTH-004 | Math runs MUST render with their effective text fill, outline and effects as text runs do ([11] section 7). | P1 | M4 | V |
| RR-MTH-005 | Empty arguments MUST render nothing (placeholder boxes are an editor feature), whatever `m:plcHide` says. | P1 | M4 | V |
| RR-MTH-006 | Phantoms with `show` off MUST draw nothing while keeping their space. | P1 | M4 | V |
| RR-MTH-007 | Inline math MUST sit on the text baseline and its ascent and descent MUST enlarge the line as an inline object does ([12]). | P1 | M4 | V |
| RR-MTH-008 | Display math MUST be positioned by its justification within the paragraph's available width. | P1 | M4 | V |
| RR-MTH-009 | The degraded layout MUST draw synthesized delimiters and radicals as filled paths in the run's fill. | P1 | M4 | V |
| RR-MTH-010 | Each math item MUST be enclosed in a `Formula` structure tag with its accessible text (FR-MTH-211). | P1 | M4 | U |
| RR-MTH-011 | A fallback picture MUST look the same as the normal rendering of its shape. | P1 | M4 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | Meaning |
|---|---|---|
| PS1901 | warning | Unknown OMML element or attribute preserved |
| PS1902 | info | `a14:m` read without the shape-level `mc:AlternateContent`; the wrapper is added on save |
| PS1903 | info | Fallback picture regenerated because the math changed |
| PS1904 | error | Math nesting or size limit exceeded; the `a14:m` content is preserved verbatim and not modelled |
| PS1905 | warning | Requested math font not found; a fallback math font was used |
| PS1906 | warning | No font with a `MATH` table available; degraded layout used |
| PS1907 | warning | Invalid OMML value or structure repaired (clamped, padded, defaulted) |
| PS1908 | info | Math converted to linear text for a target without math support |
| PS1909 | warning | Conversion was lossy; details in the `ConversionReport` |

### 8.2 Limits

| Limit | Default |
|---|---|
| `MathMaxNestingDepth` | 64 |
| `MathMaxNodesPerItem` | 100,000 |
| `MathMaxMatrixCells` | 10,000 |
| `MathMaxLatexLength` | 65,536 characters |
| `MathMaxMathMLLength` | 1,048,576 characters |
| `MathMaxAssemblyRepetitions` | 1,000 extender repetitions |

The limits are in the catalog of chapter 05. A model holds at most these values, whoever builds it; a reader applies the limits of its operation where they are lower. `LatexReadOptions` and `MathMLReadOptions` set the lengths per call.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-230 | Readers MUST enforce the limits of section 8.2; content that exceeds them MUST be preserved as `PreservedInline` with PS1904 without failing the presentation. | P0 | M4 | U, F |
| FR-MTH-231 | The LaTeX parser MUST run in time linear in the input with recursion bounded by `MathMaxNestingDepth`, and MUST reject macro definitions (`\def`, `\newcommand`, `\renewcommand`, `\let`) with PSA1902. | P0 | M4 | U, F |
| FR-MTH-232 | MathML import MUST prohibit DTDs and external entities and resolve named entities only from the built-in W3C table. | P0 | M6 | U |
| FR-MTH-233 | The OMML reader, LaTeX parser and MathML importer MUST survive the fuzzing campaign of TR-MTH-009. | P0 | M4 | F |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-MTH-001 | Parsing a typical 200-character LaTeX formula MUST take under 50 µs and a 64 KB formula under 20 ms. | P1 | M4 | B |
| NFR-MTH-002 | Laying out a typical equation of 50 atoms MUST take under 0.5 ms after warm-up. | P1 | M4 | B |
| NFR-MTH-003 | Reading and writing 1,000 equations of OMML MUST take under 50 ms each way. | P1 | M4 | B |
| NFR-MTH-004 | Exporting a typical equation to MathML or LaTeX MUST take under 50 µs. | P2 | M4 | B |
| NFR-MTH-005 | A math run MUST cost under 120 bytes plus its text, and the nodes of an equation MUST cost under 240 bytes each on average (a structure is a node with argument nodes, each of which has a list). | P2 | M4 | B |
| NFR-MTH-006 | Rendering a fallback picture MUST take under 30 ms per equation shape. | P2 | M4 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-MTH-001 | Unit tests MUST cover every structure, property, default and invariant of sections 3 and 4. | P0 | M4 | U |
| TR-MTH-002 | A team-authored equation deck covering every structure and property, and every corpus file with math, MUST round-trip with zero semantic XML differences outside documented normalizations. | P0 | M4 | R |
| TR-MTH-003 | Written math MUST validate against the ECMA-376 math schema (S36.05). | P0 | M4 | C |
| TR-MTH-004 | A LaTeX corpus of at least 1,000 formulas with golden OMML MUST pass, together with the round-trip property of FR-MTH-123 on generated formulas. | P1 | M4 | U |
| TR-MTH-005 | MathML output MUST match golden files and pass MathML schema and MathML Core conformance checks. | P1 | M4 | U, C |
| TR-MTH-006 | The UTN #28 examples MUST export to their UnicodeMath text (and import back once FR-MTH-161 is implemented). | P1 | M4 | U |
| TR-MTH-007 | Layout snapshot tests MUST cover every structure in display and text style with at least three openly licensed math fonts and in the degraded mode. | P1 | M4 | U |
| TR-MTH-008 | Visual tests MUST compare the equation deck rendered with Cambria Math against PowerPoint reference renders (D-010) with SSIM ≥ 0.95 per equation crop. | P1 | M4 | V |
| TR-MTH-009 | Fuzzing (S36.06) MUST cover the OMML reader, the LaTeX parser and the MathML importer for at least 1 CPU-hour each per release. | P0 | M4 | F |
| TR-MTH-010 | Every math operation, DeckView field and lint rule MUST have the tests required by TR-AIX-002 and TR-AIX-004. | P0 | M4 | U |
| TR-MTH-011 | Benchmarks MUST cover NFR-MTH-001 to NFR-MTH-006. | P1 | M4 | B |
| TR-MTH-012 | Tagged PDF output of the equation deck MUST pass PDF/UA validation for formulas together with [27]. | P1 | M4 | C |

Exit criteria for E19:

1. All P0 and P1 requirements are implemented with tests green on Tier 1 RIDs.
2. The equation deck and the corpus round-trip without semantic differences; written math validates.
3. LaTeX, MathML and UnicodeMath conversions pass their suites; DeckView shows LaTeX for every equation.
4. Visual tests meet TR-MTH-008, and decks saved by PowerSharp with new math open in PowerPoint with editable equations.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `MathText.BaseScript` | `MathSubscript`, `MathSuperscript`, `MathSubSuperscript`, `MathPreSubSuperscript` (each with `Base`) | FR-MTH-034 | P0 | No public common base type |
| `MathText.MathElementBase`, `MathText.IMathElement` | `MathNode` (closed hierarchy) and the fluent extensions | FR-MTH-003, FR-MTH-092 | P0 | Joining, dividing, enclosing, functions, scripts, radicals, limits, n-ary, integrals, accents, bars, grouping, border boxes, boxes and arrays are fluent extensions; children are the typed arguments |
| `MathText.IMathElementCollection` | `MathArgument.Nodes` and `MathZone.Nodes` with `Add`, `Insert`, `RemoveAt`, `Clear` | FR-MTH-004, FR-MTH-074 | P0 | |
| `MathText.IMathAccent`, `MathText.MathAccent` | `MathAccent` | FR-MTH-020, SR-MTH-020 | P0 | |
| `MathText.IMathAccentFactory`, `MathText.MathAccentFactory` | `MathBuilder.Accent`, `.Accent(…)` | FR-MTH-090, FR-MTH-092 | P0 | No factory types |
| `MathText.IMathArray`, `MathText.MathArray` | `MathEquationArray` | FR-MTH-025, SR-MTH-025 | P0 | Base justification, maximum and object distribution, row-spacing rule and value |
| `MathText.IMathArrayFactory`, `MathText.MathArrayFactory` | `MathBuilder.Equations`, `.ToEquationArray()` | FR-MTH-090 | P0 | |
| `MathText.IMathBar`, `MathText.MathBar` | `MathBar` | FR-MTH-021, SR-MTH-021 | P0 | |
| `MathText.IMathBarFactory`, `MathText.MathBarFactory` | `MathBuilder.Overbar`, `MathBuilder.Underbar` | FR-MTH-090 | P0 | |
| `MathText.IMathBlock`, `MathText.MathBlock` | `MathZone` | FR-MTH-001, FR-MTH-072, FR-MTH-074 | P0 | Delimit, enclose and join are `Delimit`, `InDelimiters`, `Join`; MathML output is `MathConverter.ToMathML` |
| `MathText.IMathBlockCollection` | `MathParagraph.Zones` with `AddZone`, `InsertZone`, `RemoveZoneAt` | FR-MTH-002 | P0 | |
| `MathText.IMathBlockFactory`, `MathText.MathBlockFactory` | `MathBuilder.Zone` | FR-MTH-090 | P0 | |
| `MathText.IMathBorderBox`, `MathText.MathBorderBox` | `MathBorderBox` | FR-MTH-022, SR-MTH-022 | P0 | |
| `MathText.IMathBorderBoxFactory`, `MathText.MathBorderBoxFactory` | `MathBuilder.Boxed` | FR-MTH-090 | P0 | Flags set on the result |
| `MathText.IMathBox`, `MathText.MathBox` | `MathBox` | FR-MTH-023, SR-MTH-023 | P1 | The explicit break is `Break` |
| `MathText.IMathBoxFactory`, `MathText.MathBoxFactory` | `MathBuilder.Box` | FR-MTH-090 | P1 | |
| `MathText.IMathDelimiter`, `MathText.MathDelimiter` | `MathDelimiter` | FR-MTH-024, SR-MTH-024 | P0 | |
| `MathText.IMathDelimiterFactory`, `MathText.MathDelimiterFactory` | `MathBuilder.Delimited`, `.InDelimiters(…)` | FR-MTH-090 | P0 | |
| `MathText.MathDelimiterShape` | `MathDelimiterShape` | SR-MTH-024 | P0 | |
| `MathText.IMathFraction`, `MathText.MathFraction` | `MathFraction` | FR-MTH-026, SR-MTH-026 | P0 | |
| `MathText.IMathFractionFactory`, `MathText.MathFractionFactory` | `MathBuilder.Fraction`, `.Over(…)` | FR-MTH-090 | P0 | |
| `MathText.MathFractionTypes` | `MathFractionKind` | SR-MTH-026 | P0 | |
| `MathText.IMathFunction`, `MathText.MathFunction` | `MathFunction` | FR-MTH-027, SR-MTH-027 | P0 | |
| `MathText.IMathFunctionFactory`, `MathText.MathFunctionFactory` | `MathBuilder.Function`, `.AsArgumentOf(…)` | FR-MTH-090 | P0 | |
| `MathText.MathFunctionsOfOneArgument`, `MathText.MathFunctionsOfTwoArguments` | `MathFunctionName` | FR-MTH-094 | P0 | Two-argument names take their limit or base as a script |
| `MathText.IMathGroupingCharacter`, `MathText.MathGroupingCharacter` | `MathGroupCharacter` | FR-MTH-028, SR-MTH-028 | P0 | |
| `MathText.IMathGroupingCharacterFactory`, `MathText.MathGroupingCharacterFactory` | `MathBuilder.GroupBelow`, `MathBuilder.GroupAbove` | FR-MTH-090 | P0 | |
| `MathText.IMathLeftSubSuperscriptElement`, `MathText.MathLeftSubSuperscriptElement` | `MathPreSubSuperscript` | FR-MTH-034, SR-MTH-035 | P0 | |
| `MathText.IMathLimit`, `MathText.MathLimit` | `MathLowerLimit`, `MathUpperLimit` | FR-MTH-029, SR-MTH-029 | P0 | The upper-limit flag is the choice of type |
| `MathText.IMathLimitFactory`, `MathText.MathLimitFactory` | `MathBuilder.Below`, `MathBuilder.Above` | FR-MTH-090 | P0 | |
| `MathText.MathLimitLocations` | `MathLimitLocation` | FR-MTH-031, SR-MTH-032 | P0 | |
| `MathText.IMathMatrix`, `MathText.MathMatrix` | `MathMatrix` | FR-MTH-030, FR-MTH-070..071 | P0 | Row and column insertion and deletion, column alignment for one or several columns |
| `MathText.IMathMatrixFactory`, `MathText.MathMatrixFactory` | `MathBuilder.Matrix` | FR-MTH-090 | P0 | |
| `MathText.MathSpacingRules`, `MathText.MathRowSpacingRule` | `MathSpacingRule` | SR-MTH-025, SR-MTH-030 | P0 | One enumeration for row and column rules |
| `MathText.MathHorizontalAlignment` | `MathHorizontalAlignment` | FR-MTH-071 | P0 | |
| `MathText.MathVerticalAlignment` | `MathVerticalAlignment` | FR-MTH-025, FR-MTH-030 | P0 | |
| `MathText.IMathNaryOperator`, `MathText.MathNaryOperator`, `MathText.IMathNaryOperatorProperties` | `MathNary` | FR-MTH-031, SR-MTH-032 | P0 | |
| `MathText.IMathNaryOperatorFactory`, `MathText.MathNaryOperatorFactory` | `MathBuilder.Nary`, `MathBuilder.Integral` | FR-MTH-090 | P0 | |
| `MathText.MathNaryOperatorTypes` | `MathNaryOperator` | FR-MTH-093 | P0 | |
| `MathText.MathIntegralTypes` | `MathIntegralKind` | FR-MTH-093 | P0 | |
| `MathText.IMathParagraph`, `MathText.MathParagraph` | `MathParagraph` | FR-MTH-002, SR-MTH-002 | P0 | MathML and LaTeX output through `MathConverter` |
| `MathText.IMathParagraphFactory`, `MathText.MathParagraphFactory` | `MathBuilder.Display` | FR-MTH-090 | P0 | |
| `MathText.MathJustification` | `MathJustification` | SR-MTH-002 | P0 | |
| `MathText.IMathPhantom`, `MathText.MathPhantom` | `MathPhantom` | FR-MTH-032, SR-MTH-033 | P1 | |
| `MathText.IMathPortion`, `MathText.MathPortion` | `MathItem` (inline item of [11]) | FR-MTH-001, SR-MTH-001 | P0 | The math paragraph is `Content` |
| `MathText.IMathRadical`, `MathText.MathRadical` | `MathRadical` | FR-MTH-033, SR-MTH-034 | P0 | |
| `MathText.IMathRadicalFactory`, `MathText.MathRadicalFactory` | `MathBuilder.Sqrt`, `MathBuilder.Root` | FR-MTH-090 | P0 | |
| `MathText.IMathRightSubSuperscriptElement`, `MathText.MathRightSubSuperscriptElement` | `MathSubSuperscript` | FR-MTH-034, SR-MTH-036 | P0 | |
| `MathText.IMathRightSubSuperscriptElementFactory`, `MathText.MathRightSubSuperscriptElementFactory` | `MathBuilder.SubSup` | FR-MTH-090 | P0 | |
| `MathText.IMathSubscriptElement`, `MathText.MathSubscriptElement` | `MathSubscript` | FR-MTH-034, SR-MTH-036 | P0 | |
| `MathText.IMathSubscriptElementFactory`, `MathText.MathSubscriptElementFactory` | `MathBuilder.Sub` | FR-MTH-090 | P0 | |
| `MathText.IMathSuperscriptElement`, `MathText.MathSuperscriptElement` | `MathSuperscript` | FR-MTH-034, SR-MTH-036 | P0 | |
| `MathText.IMathSuperscriptElementFactory`, `MathText.MathSuperscriptElementFactory` | `MathBuilder.Sup` | FR-MTH-090 | P0 | |
| `MathText.MathTopBotPositions` | `MathVerticalPosition` | FR-MTH-021, FR-MTH-028 | P0 | |
| `MathText.IMathematicalText`, `MathText.MathematicalText` | `MathRun` | FR-MTH-050..054 | P0 | Value is `Text`; format is `DrawingProperties` |
| `MathText.IMathematicalTextFactory`, `MathText.MathematicalTextFactory` | `MathBuilder.Text` | FR-MTH-090 | P0 | |

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields |
|---|---|
| `Content` | Paragraph `text` contains each math item as `$latex$` or `$$latex$$` ([11] §6.5); the paragraph's `math` array lists for each item its ref, agent-text range, `latex`, `display` flag and, when requested, `unicodeMath` |
| `Style` | Per math item: math font, size, colour (theme slot and hex), justification for display math |
| `Layout` | With `PowerSharp.Rendering`: width, ascent and descent in pt, and whether the item overflows its text area |
| `Full` | Structure counts by kind and preserved-content markers |

### 12.2 Ref step

`math:k` addresses the *k*-th (zero-based) math item of a paragraph, for example `slide:257/shape:4/text/para:0/math:0`. Sub-structures are not addressable; operations replace whole items. [38] adds the step to its grammar.

### 12.3 Operations

| Operation | Targets | Parameters | Errors |
|---|---|---|---|
| `insertMath` | A paragraph ref with an empty range (inline), or a `text` ref with `paragraphIndex` (display math as a new paragraph) | Exactly one of `latex` (≤ 65,536 characters), `mathml`, `unicodeMath` (P2), `omml` (validated against the schema); `display` (default true when the target paragraph is empty or new); `justification` (`left`, `right`, `center`, `centerGroup`); `font` (default `Cambria Math`); `size` (1–4000 pt); `color` | PSA1901, PSA1902, PSA1903, PSA1904, PSA1906, PSA1907 |
| `setMath` | A `math:` ref | The content parameters of `insertMath`; `expectLatex` guard | PSA1901–PSA1906, PSA3802 |
| `deleteMath` | `math:` refs | none | PSA1905 |
| `setMathFormat` | `math:` refs, paragraphs, text bodies or slides | `font`, `size`, `color`, `bold`, `italic`, `justification` (display math only) | PSA1905, PSA3806 |
| `convertLatexText` | Scope refs | `inline` and `display` (booleans, default true): which `$…$` and `$$…$$` spans to convert | none (unparsable spans are reported) |
| `convertMathToText` | `math:` refs or scope refs | `format` (`unicodeMath` default, `latex`) | PSA1905 |

- `insertMath`: without `size` the equation declares no size and takes that of the text around it.
- `setMathFormat`: `justification` with a ref to an equation in a line of text is PSA3806; with a wider ref such equations are left as they are.
- `convertLatexText`: a single `$` opens a span when no space follows and closes one when no space precedes and no digit follows; `\$` is never a delimiter. Text of charts and SmartArt graphics is left as it is.

Operation error codes:

| Code | Meaning | Hint |
|---|---|---|
| PSA1901 | LaTeX syntax error | Position, the token found and what was expected |
| PSA1902 | Unsupported LaTeX command or macro definition | Up to three similar supported commands |
| PSA1903 | Invalid MathML | Parser message and position |
| PSA1904 | OMML does not validate | The first schema error |
| PSA1905 | Target is not a math item | The refs of math items in the target paragraph |
| PSA1906 | Equation exceeds `MathMaxNestingDepth` or `MathMaxNodesPerItem` | The limit |
| PSA1907 | The target cannot contain math (for example chart or SmartArt text) | Text bodies that can |

### 12.4 Lint rules

| Rule | Severity | Package | Checks | Suggested operations |
|---|---|---|---|---|
| PSL1901 | warning | rendering | An equation was laid out without a `MATH`-table font (degraded layout) | `setMathFormat` with an available math font |
| PSL1902 | info | core | Math runs use a typeface that is not a known math font | `setMathFormat` with `Cambria Math` |
| PSL1903 | info | core | A picture whose alt text or name parses as LaTeX looks like an equation image | `addShape` with a text box in the place of the picture, `insertMath` with that LaTeX, then `deleteElement` of the picture |
| PSL1904 | warning | rendering | An equation is wider than its text area | `setMathFormat` with a smaller size |
| PSL1905 | info | core | Run text contains `$…$` or `$$…$$` spans that parse as LaTeX | `convertLatexText` |

How the rules decide:

- PSL1901: an equation that a font of `FontOptions.MathFallbackFonts` draws is no finding. When no font with a `MATH` table is available, the finding has no suggestion.
- PSL1902: a typeface counts as a math font when its name has the word Math. Runs of ordinary text (`m:nor`), runs without a typeface and references to theme fonts are left out.
- PSL1903: the alternative text is read before the name, with or without `$`, `$$`, `\(` or `\[` around it. Nearly every text parses as LaTeX, so it counts only with such delimiters, a command, a superscript or a subscript in an equation, and not with words outside `\text{…}`.
- PSL1904: `minFontSize` (default 10 pt) is the smallest size that is suggested; an equation without room at that size has no suggestion. Text that does not wrap is left out.
- PSL1905: one finding for each text, because display math splits paragraphs and moves the refs behind it.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-MTH-400 | DeckView MUST include the math fields of section 12.1 at the listed detail levels, with the LaTeX of FR-MTH-122. | P0 | M4 | U |
| FR-MTH-401 | The `math:` ref step MUST resolve as in section 12.2 and round-trip through `ElementRef`. | P0 | M4 | U |
| FR-MTH-402 | `insertMath` MUST create inline or display math from LaTeX, MathML or OMML (UnicodeMath P2) with the given formatting. | P0 | M4 | U |
| FR-MTH-403 | `setMath` and `deleteMath` MUST replace or remove a math item, honouring the `expectLatex` guard. | P0 | M4 | U |
| FR-MTH-404 | `setMathFormat` MUST apply FR-MTH-075 to the targets. | P1 | M4 | U |
| FR-MTH-405 | Enhancement: `convertLatexText` MUST implement FR-MTH-077 and `convertMathToText` MUST replace math items with their linear text formatted like the math runs. | P1 | M4 | U |
| FR-MTH-406 | Math operations MUST report the error codes of section 12.3 with their hints. | P0 | M4 | U |
| FR-MTH-407 | `DeckLinter` MUST implement PSL1901 to PSL1905, and their findings MUST carry the suggested operations listed. | P1 | M4 | U |

## 13. Open questions

1. Namespace `PowerSharp.Equations` for the math model. Decides: E01 API review with D-006.
2. Should new equations store mathematical alphanumeric characters in `m:t`, as PowerPoint does, or plain letters? Proposed default: alphanumeric characters, with an option for plain letters. Decides: E19 after checking how PowerPoint edits both.
3. Default fallback without `IMathSnapshotService`: `LinearText` (old readers see readable text) or `None` (smaller files). Proposed default: `LinearText`. Decides: owner. Tracked as D-046.
4. Italic convention for upper-case Greek letters. Proposed default: upright (TeX), calibrated against PowerPoint. Decides: E19 (S19.21).
5. Inter-atom spacing calibration against PowerPoint (section 6.6.2). Decides: E19 (S19.21) with D-010 reference renders.
6. MathML 4 is cited only once it is a W3C Recommendation; until then the full profile follows MathML 3.0 Second Edition. Decides: E19 per ADR-0008.
7. Line breaking of long display equations (FR-MTH-190) in 1.0. Proposed default: P2, after 1.0 unless PowerPoint is shown to wrap. Decides: owner. Tracked as D-047.
8. LaTeX macro definitions stay unsupported for safety and determinism. Decides: API review.
9. Fallback picture resolution (192 DPI) and bounds (shape bounds). Decides: E19 with PowerPoint files.
10. Math containers, found by T19.02.01. Since T19.04.01 TextBodyReader reads math into the model, and a14 and the math namespaces are understood, so PowerPoint's AlternateContent blocks requiring a14 select the choice. Other content under SR-MTH-001 is read as anything but exactly one math child, an empty a14:m included. SR-MTH-009 does not say what an invalid ST_OnOff means; it reads as on with PS1907. A MathItem holds read content and its XML; an edit of the content drops the XML, and the S19.03 writer then writes the model. The namespace is PowerSharp.Formats.Pptx.Omml, since one ending in Math would hide System.Math.
11. Math structures, found by T19.02.02 to T19.02.04. Runs no longer count as nesting levels, structures still do. The spec is silent on a missing m:val for a required character (left unset with PS1907) and on line breaks inside m:t (spaces with PS1907). Repeated property elements keep the first with PS1907, unknown children are kept with PS1901, unknown tokens stay raw, and rSp, cSp and cGp are clamped to the int range. PS1907 is reported once per element name, so duplicate m:rPr, a:rPr and w:rPr give one report.
12. Math runs, found by T19.02.04. SR-MTH-053 keeps Word run content other than w:t, so w:t is read as run text. The model has no position inside joined text, so Word content before the first text goes before child 2 and the rest after it, and a run's w:rPr is kept before child 1, which the S19.03 writer must follow. Unknown children of property elements and runs, and the original tokens of clamped alnAt and argSz, are kept by T19.02.05 (question 13).
13. Math preservation, found by T19.02.05. Unknown attributes of property elements and of their val children are reported with PS1901 but not kept, since those elements have no node; a decision is needed. Unknown children of property elements other than rPr keep their order but not their place among the known ones. Content that mc:Ignorable marks is dropped before the math reader sees it. An element between two matrix rows and one at the start of the next row share an anchor. Assigning an equal break over a clamped alnAt keeps the token.

