# Math

An equation is an inline item of a paragraph (`MathItem`). In a PPTX file it is OMML, the equation format of PowerPoint, so it stays editable there. Make it from LaTeX, MathML or UnicodeMath, or build it with `MathBuilder`, and write it back in any of the three.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Fonts;
using PowerSharp.RichText;
static Presentation presentation = null!;
static TextBody body = null!;
static Stream output = null!;
-->

## The model

A `MathItem` holds either one zone (`MathZone`, one equation inside a line of text) or a paragraph of zones (display math, `IsDisplay`). A zone is a list of nodes: runs of math text and structures such as fractions, radicals, scripts, n-ary operators, matrices and delimiters. Each argument of a structure is again a zone.

## Insert an equation

```csharp
MathItem fraction = MathItem.FromLatex(@"\frac{a}{b}");
_ = body.InsertMathParagraph(0, fraction);
body.Paragraphs[0].InsertItem(1, MathItem.FromUnicodeMath("x^2"));
```

## Build one

`MathBuilder` has a factory for every structure. It returns nodes that belong to no document; a plain string where a node is expected becomes a run of math text.

```csharp
MathZone zone = MathBuilder.Zone(
    MathBuilder.Text("x="),
    MathBuilder.Fraction("1", MathBuilder.Sqrt("2")));
MathItem item = MathItem.FromLatex("x", display: true);
item.SetContent(zone);
```

The factories include `Fraction`, `Sqrt`, `Root`, `Sub`, `Sup`, `SubSup`, `PreSubSup`, `Nary`, `Integral`, `Delimited`, `Matrix`, `Equations`, `Function`, `Accent`, `Overbar`, `Underbar`, `Boxed`, `Box`, `Phantom`, `Above`, `Below`, `GroupAbove`, `GroupBelow` and `Display`.

## LaTeX, MathML and UnicodeMath

```csharp
MathItem source = MathItem.FromLatex(@"\sum_{k=1}^{n} k");
Console.WriteLine(source.ToLatex());
Console.WriteLine(source.ToMathML());
Console.WriteLine(source.ToUnicodeMath());
MathItem fromMathML = MathItem.FromMathML(source.ToMathML());
```

- The LaTeX reader reads math mode constructs, not a LaTeX document. Macro definitions (`\def`, `\newcommand`, `\renewcommand`, `\let`) are refused with `PSA1902`, an unknown command names similar ones, and a syntax error names the position (`PSA1901`).
- MathML is read without DTDs and external entities; invalid MathML fails with `PSA1903`.
- A conversion that cannot keep something reports it (`PS1909`). Formatting that LaTeX or UnicodeMath cannot express is not kept by a round trip through them.

## LaTeX in text

`ConvertLatexText` puts equations in the place of `$...$` and `$$...$$` in the text of a paragraph, a text body, a shape, a slide or the whole deck. Prices such as `$5` stay, and so does a span that cannot be read; the result lists both the equations and those spans.

```csharp
LatexTextResult result = presentation.ConvertLatexText();
Console.WriteLine($"{result.Converted.Count} converted, {result.Failed.Count} not read");
```

## Equations and agents

The `math` array of a paragraph in the deck view has the ref, the LaTeX and the kind of every equation; the UnicodeMath form comes on request (`DescribeOptions.UnicodeMath`, or `unicodeMath` of the describe tools).

| Operation | What it does |
|---|---|
| `insertMath` | Adds an equation from `latex`, `mathml`, `unicodeMath` or `omml`: in the line at `para:0@5..5`, or in a paragraph of its own in a text, shape or cell |
| `setMath` | Puts another equation in its place; `expectLatex` guards against a change that the agent has not seen |
| `deleteMath` | Removes equations and keeps their paragraphs |
| `setMathFormat` | Sets font, size, color, bold, italic and justification of equations, or of all in a paragraph, text, shape or slide |
| `convertLatexText` | Does what `ConvertLatexText` does |
| `convertMathToText` | Puts UnicodeMath or LaTeX text in the place of equations |

A formula that cannot be read is refused with its position and what was expected there; the [error codes](../agents/codes/PSA19xx.md) say what to do.

## Programs without equation support

When an equation is new or changed, a save writes a fallback beside its shape. `MathFallbackPolicy.Picture` draws a picture of the shape and needs a rendering service in the save options; without one, and for tables and notes pages, the text is written in the linear format. `LinearText` always writes that text, `None` writes nothing.

```csharp
var save = new SaveOptions { Pptx = new PptxSaveOptions { MathFallback = MathFallbackPolicy.LinearText } };
presentation.Save(output, DocumentFormat.Pptx, save);
```

Targets without equations get the linear format as text (`PS1908`).

## Fonts

An equation needs a font with an OpenType `MATH` table for exact layout, such as Cambria Math, which is part of Windows and Office and is not included in PowerSharp. When the font of a run has no such table, the first available font of `FontOptions.MathFallbackFonts` is used. With none at all the layout is approximate (`PS1906`). Measuring, rendering and export are affected; the saved PPTX is not.

```csharp
var fonts = new FontOptions { MathFallbackFonts = ["Cambria Math", "STIX Two Math", "Latin Modern Math"] };
```

## Limits

Very deep or very large equations in a file are kept as they are and are not modelled (`PS1904`); `ResourceLimits.MathMaxNestingDepth` and `MathMaxNodesPerItem` set the limits.

## Samples

[EquationsFromLatex](../../samples/Math/EquationsFromLatex/Program.cs) writes slides with equations from LaTeX, [BuilderApi](../../samples/Math/BuilderApi/Program.cs) builds one with `MathBuilder`. Both check that the saved file opens without repairs.
