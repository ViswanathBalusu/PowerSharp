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
