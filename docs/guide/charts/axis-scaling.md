# The range and the steps of an axis

An axis without fixed bounds chooses its own, from the data and from the space it has. This page explains the choice for the value axis; `tests/PowerSharp.Rendering.Tests/Docs/ChartRenderingGuideSnippets.cs` compiles and runs the code. The full rules, with those for logarithmic and date axes, are in [section 6.3 of chapter 17](../../spec/17-charts-rendering.md), and [rendering.md](rendering.md) explains how a chart is laid out.

## What was chosen

```csharp
AxisScale scale = chart.Frame.GetActualLayout().Axes.Single(static axis => axis.Role == AxisRole.PrimaryValue).Scale;
Console.WriteLine($"{scale.Minimum} to {scale.Maximum} in steps of {scale.MajorUnit}");
Console.WriteLine(scale.MaximumIsAuto);
```

For the values 12, 47 and 31 that is 0 to 50 in steps of 5.

## How it is chosen

1. **Zero or not.** The axis starts at zero, unless the values are close together: when their range is at most a sixth of the largest value, it starts below the smallest one, by half of the range.
2. **Room above.** The target is 5 % beyond the largest value, here 49.35.
3. **How many steps.** A vertical axis has as many steps as lines of its labels fit, less two, but at most 10. A horizontal one counts the width of its numbers. A smaller chart therefore has larger steps.
4. **A round step.** The step is the next number of the form 1, 2 or 5 times a power of ten: 49.35 / 10 gives 5.
5. **Whole steps.** Both ends go outwards to a multiple of the step: 50.

```text
data              12         31              47
axis   0 ---|---|---|---|---|---|---|---|---|--- 50
       ^ zero, because 47 - 12 > 47 / 6      ^ 47 + 5 %, up to a whole step
```

Negative values mirror the rules, and data on both sides of zero gets room at both ends. For stacked charts the sums count, not the single values. Percent-stacked charts have no room above 100 %.

## Fix a part of it

A fixed bound or unit wins, and the others are chosen to fit it.

```csharp
ChartAxis axis = chart.PlotArea.GetAxis(AxisRole.PrimaryValue)!;
axis.Scaling = axis.Scaling with { Minimum = 10 };
axis.MajorUnit = 20;
```

The automatic end is then a whole number of steps away from the fixed one: 10 to 50 in steps of 20. Values outside of fixed bounds are cut at the edge of the plot area, and a line leaves the plot area where it crosses the bound.

## Constants

The sixth, the half, the 5 % and the limits of the steps are the `AxisScaling` constants of [section 6.1](../../spec/17-charts-rendering.md). They come from about 8,000 charts that were opened in PowerPoint. They describe that version of PowerPoint, so a later comparison can change them.
