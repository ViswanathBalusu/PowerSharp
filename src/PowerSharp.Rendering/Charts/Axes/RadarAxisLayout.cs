// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Places the labels of a radar chart (T17.08.07, FR-CHR-065): those of the categories around the web, those of the values beside the first spoke. The web belongs to the kind.</summary>
internal static class RadarAxisLayout
{
    /// <summary>Gets the end of a spoke. The first one goes up, and the others follow clockwise.</summary>
    internal static (double X, double Y) GetPoint(ChartRect web, int index, int count, double fraction = 1)
    {
        (double sine, double cosine) = DeterministicMath.SinCos(2 * Math.PI * index / Math.Max(count, 1));
        double radius = web.Width / 2 * fraction;
        return (web.CenterX + (radius * sine), web.CenterY - (radius * cosine));
    }

    /// <summary>Lays out the label of a category, whose lines break when they are too long.</summary>
    internal static ChartTextBlock MeasureCategory(ChartTextInput label, ChartTextMeasurer text, double maxWidth)
    {
        ArgumentNullException.ThrowIfNull(text);
        ChartTextBlock block = text.Measure(label, rotationDegrees: 0);
        return block.TextWidth > maxWidth ? text.Measure(label, maxWidth, rotationDegrees: 0) : block;
    }

    /// <summary>Places the labels of the categories: a label at the top or the bottom in the middle of its spoke, another one with the middle of its side at it.</summary>
    internal static ImmutableArray<ChartPlacedText> PlaceCategories(IReadOnlyList<string> categories, ChartTextStyle style, ChartRect web, ChartTextMeasurer text, ChartLayoutParameters parameters, double maxWidth = double.PositiveInfinity)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        ImmutableArray<ChartPlacedText>.Builder labels = ImmutableArray.CreateBuilder<ChartPlacedText>();
        double radius = web.Width / 2;
        double reach = 1 + parameters.RadarLabelGapFraction;
        for (int i = 0; i < categories.Count; i++)
        {
            ChartTextBlock block = MeasureCategory(text.MeasureLabel(categories[i], style).Input, text, maxWidth);
            (double x, double y) = GetPoint(web, i, categories.Count, reach);
            double side = x - web.CenterX;
            bool isInMiddle = Math.Abs(side) < 1e-6 * Math.Max(radius, 1);
            double left = isInMiddle ? x - (block.Width / 2) : side > 0 ? x : x - block.Width;
            double top = !isInMiddle ? y - (block.Height / 2) : y < web.CenterY ? y - block.Height : y;
            labels.Add(new ChartPlacedText(block, new ChartRect(left, top, block.Width, block.Height), ChartElementStyle.None) { Tick = new ChartTick(AxisRole.PrimaryCategory, i, i + 1) });
        }

        return labels.ToImmutable();
    }

    /// <summary>Places the labels of the values at the left of the first spoke.</summary>
    /// <param name="labels">The texts, their places from the middle to the end of the spoke, between 0 and 1, and their values.</param>
    /// <param name="style">The formatting.</param>
    /// <param name="web">The square around the web.</param>
    /// <param name="text">Measures the labels.</param>
    /// <param name="parameters">The parameters.</param>
    internal static ImmutableArray<ChartPlacedText> PlaceValues(IReadOnlyList<(string Text, double Fraction, double Value)> labels, ChartTextStyle style, ChartRect web, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(labels);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        (double ascent, double descent) = text.GetFont(style);
        double gap = (parameters.VerticalAxisLabelGapAscents * ascent) + (parameters.VerticalAxisLabelGapDescents * descent);
        ImmutableArray<ChartPlacedText>.Builder placed = ImmutableArray.CreateBuilder<ChartPlacedText>(labels.Count);
        foreach ((string label, double fraction, double value) in labels)
        {
            ChartTextBlock block = text.MeasureLabel(label, style);
            (double x, double y) = GetPoint(web, 0, 1, fraction);
            placed.Add(new ChartPlacedText(block, new ChartRect(x - gap - block.Width, y - (block.Height / 2), block.Width, block.Height), ChartElementStyle.None) { Tick = new ChartTick(AxisRole.PrimaryValue, placed.Count, value) });
        }

        return placed.ToImmutable();
    }
}
