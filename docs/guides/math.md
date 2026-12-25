# Math

An equation is an inline item of a paragraph. Make it from LaTeX, MathML or UnicodeMath, or build it with `MathBuilder`, and write it back in any of the three.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Equations;
using PowerSharp.RichText;
static TextBody body = null!;
-->

## Insert an equation

```csharp
MathItem fraction = MathItem.FromLatex(@"\frac{a}{b}");
_ = body.InsertMathParagraph(0, fraction);
body.Paragraphs[0].InsertItem(1, MathItem.FromUnicodeMath("x^2"));
```

## Build one and read it back

```csharp
MathZone zone = MathBuilder.Zone(MathBuilder.Fraction("1", MathBuilder.Sqrt("2")));
MathItem item = MathItem.FromLatex("x");
item.SetContent(zone);
Console.WriteLine(item.ToLatex());
Console.WriteLine(item.ToMathML());
Console.WriteLine(item.ToUnicodeMath());
```

The tests of the equation model are in [tests](../../tests/PowerSharp.Tests).
