# Fonts and text layout

PowerSharp lays out text with the fonts that you give it: fonts of the computer, folders, bytes in memory and the fonts embedded in the deck. For the same result on every computer, leave the system fonts out.

<!-- snippet-context
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.RichText;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Fonts;
static Presentation presentation = null!;
static TextBody body = null!;
static byte[] fontBytes = null!;
static FontProvider fonts = null!;
-->

## Choose the fonts

A `FontProvider` gives the fonts to the layout. Dispose it when you are done.

```csharp
using var fonts = FontProvider.Create(new FontOptions
{
    Sources = new FontSources { MemoryFonts = [fontBytes], IncludeSystemFonts = false },
    DefaultRegularFont = "Example Sans",
});
```

## Measure and fit

```csharp
TextMeasurement measurement = body.MeasureText(new MeasureOptions { Fonts = fonts });
Length size = body.FindMaxFontSize(new FitOptions { Fonts = fonts, MinFontSize = Length.FromPoints(8), MaxFontSize = Length.FromPoints(40) });
Console.WriteLine($"{measurement.Paragraphs[0].LineCount} lines, fits {measurement.Overflow.Fits}, largest size that fits {size.ToPoints()}");
```

## Embed a font

```csharp
EmbeddedFont font = presentation.Fonts.AddEmbeddedFont(fontBytes, FontEmbeddingScope.UsedCharacters);
```

See the samples [MeasureAndFit](../../samples/Fonts/MeasureAndFit/Program.cs), [EmbedFonts](../../samples/Fonts/EmbedFonts/Program.cs) and [DeterministicRendering](../../samples/Fonts/DeterministicRendering/Program.cs).
