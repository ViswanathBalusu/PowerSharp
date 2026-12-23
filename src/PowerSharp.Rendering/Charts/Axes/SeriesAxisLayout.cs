// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Numerics;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>Places the names of the series along the depth axis of a 3D chart (T17.08.07, FR-CHR-066). The scene of the chart gives the axis as it is projected.</summary>
internal static class SeriesAxisLayout
{
    /// <summary>Places the names, each in the middle of the slot of its series.</summary>
    /// <param name="names">The names of all series, the front one first.</param>
    /// <param name="skip">Every how many series have a label (<c>c:tickLblSkip</c>), or <see langword="null"/> when the space decides.</param>
    /// <param name="front">The front end of the projected axis.</param>
    /// <param name="back">Its back end.</param>
    /// <param name="style">The formatting.</param>
    /// <param name="text">Measures the names.</param>
    /// <param name="parameters">The parameters.</param>
    internal static ImmutableArray<ChartPlacedText> Place(IReadOnlyList<string> names, int? skip, Vector2 front, Vector2 back, ChartTextStyle style, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        if (names.Count == 0)
        {
            return [];
        }

        Vector2 slot = (back - front) / names.Count;
        double line = text.MeasureLabel("0", style).TextHeight;

        // The names stand one above the other as far as the axis rises.
        int step = skip is > 0 ? skip.Value : (int)Math.Clamp(Math.Ceiling((line / Math.Max(Math.Abs(slot.Y), 1e-3)) - 1e-6), 1, names.Count);
        double gap = parameters.VerticalAxisLabelGapEm * style.Size;
        ImmutableArray<ChartPlacedText>.Builder labels = ImmutableArray.CreateBuilder<ChartPlacedText>();
        for (int i = 0; i < names.Count; i += step)
        {
            ChartTextBlock block = text.MeasureLabel(names[i], style);
            Vector2 middle = front + (slot * (i + 0.5f));
            labels.Add(new ChartPlacedText(block, new ChartRect(middle.X + gap, middle.Y - (block.Height / 2), block.Width, block.Height), ChartElementStyle.None));
        }

        return labels.ToImmutable();
    }
}
