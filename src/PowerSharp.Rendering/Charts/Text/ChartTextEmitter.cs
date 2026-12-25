// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the text of a chart as glyph runs with their source text (T17.02.01, RR-CHR-005, RR-CHR-006).</summary>
/// <param name="element">The frame of the chart.</param>
/// <param name="toPage">The matrix from the space of the chart to the page.</param>
internal sealed class ChartTextEmitter(ElementContext element, Matrix3x2 toPage)
{
    /// <summary>Draws a text in the middle of a box, turned around that point.</summary>
    /// <remarks>The current space must be that of the page: the place of a text is also kept for the metrics of the page, which count from there.</remarks>
    internal void Emit(ChartTextBlock block, ChartRect box)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (block.Layout.GlyphRuns.Count == 0)
        {
            return;
        }

        Matrix3x2 place = block.Layout.FrameTransform * GetPlace(block, box) * toPage;
        var text = new SceneText(element.Ref, block.GetBody, block.Layout, place, TextMetricsBuilder.GetAvailable(new(block.Lines.Width, block.Lines.Height), block.Source.Box), block.Input.IsRich ? TextBodyEmitter.GetLinks(block.Body, block.Layout) : []);
        TextBodyEmitter.Emit(element, text, TextBodyEmitter.IsStacked(block.Source.Box.VerticalType), clip: null);
    }

    /// <summary>Gets the matrix from the box of the layout to the chart.</summary>
    internal static Matrix3x2 GetPlace(ChartTextBlock block, ChartRect box)
    {
        var middle = new Vector2(block.Lines.X + (block.Lines.Width / 2), block.Lines.Y + (block.Lines.Height / 2));
        var target = new Vector2((float)box.CenterX, (float)box.CenterY);
        if (block.RotationDegrees == 0)
        {
            return Matrix3x2.CreateTranslation(target - middle);
        }

        (double sine, double cosine) = DeterministicMath.SinCosDegrees(block.RotationDegrees);
        var turn = new Matrix3x2((float)cosine, (float)sine, (float)-sine, (float)cosine, 0, 0);
        return Matrix3x2.CreateTranslation(-middle) * turn * Matrix3x2.CreateTranslation(target);
    }
}
