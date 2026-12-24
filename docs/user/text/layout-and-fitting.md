# Text layout and fitting

The methods on this page are extensions of `TextBody` in `PowerSharp.Rendering.Text` (package `PowerSharp.Rendering`). They lay the text out as it is rendered, so they need fonts: pass a provider in `Fonts`, see [Configuring fonts](../fonts/configuring-fonts.md). Each throws `InvalidOperationException` for a body that no shape with a size and no table cell shows. The code runs in a test; `body` is the text of a shape and `fonts` a font provider.

## Measure

```csharp
var options = new MeasureOptions { Fonts = fonts };
TextMeasurement measured = body.MeasureText(options);
int lines = measured.Paragraphs[0].LineCount;
bool fits = measured.Overflow.Fits;
float missing = measured.Overflow.ExcessHeightPt;
IReadOnlyList<string> columns = body.SplitByColumns(options);
```

`MeasureText` changes nothing. It gives, for each paragraph, the line count and box and the place and baseline of each run; `Bounds` for the whole text; `Overflow` with the excess height and width and the first hidden paragraph; and the autofit result. `SplitByColumns` gives the text of each column.

## Autofit

`TextBodyProperties.Autofit` is one of:

- `Autofit.None`: the text keeps its size and may overflow.
- `Autofit.Normal`: the text shrinks, by a font scale and a line spacing reduction, to fit the shape.
- `Autofit.Shape`: the shape grows or shrinks to fit the text.

The file stores the computed values, so after an edit they can be out of date (`IsLayoutDirty`). `RecomputeAutofit` computes them and writes them into the model as one edit; it does nothing for a body without autofit, in a table cell or SmartArt, or in a shape without a size.

```csharp
body.Properties.Autofit = new Autofit.Normal();
bool stale = body.IsLayoutDirty;
body.RecomputeAutofit(new MeasureOptions { Fonts = fonts });
Autofit? written = body.Properties.Autofit;
```

## Explain

```csharp
LayoutExplanation explanation = body.ExplainTextLayout(new MeasureOptions { Fonts = fonts });
bool fits = explanation.Fits;
int? firstOverflow = explanation.FirstOverflowParagraph;
```

`ExplainTextLayout` returns a `LayoutExplanation` that says why the text looks as it does: the requested and used fonts and the reason of each substitution, each line break with its position and reason, whether the text fits and the first paragraph that does not, the autofit steps tried, and warnings such as missing glyphs. The same input gives the same explanation. `maxTokens` limits its size; `Omitted` then says what was left out.

## Fit helpers

```csharp
Length size = body.FindMaxFontSize(new FitOptions { Fonts = fonts, MinFontSize = Length.FromPoints(8), MaxFontSize = Length.FromPoints(40) });
TextCapacity capacity = body.EstimateCapacity("The quick brown fox. ", new MeasureOptions { Fonts = fonts });
```

`FindMaxFontSize` returns the largest size, in steps of half a point, at which all the text fits at that size, or zero when it does not fit at `MinFontSize`. `EstimateCapacity` says how many characters and lines of text like the sample fit, in the formatting of the first paragraph. Neither changes the model.
