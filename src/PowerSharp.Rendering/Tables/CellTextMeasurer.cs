// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Threading;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tables;

/// <summary>The text of a cell after layout.</summary>
/// <param name="Body">The text.</param>
/// <param name="Box">The settings of the cell.</param>
/// <param name="Layout">The layout in the box of the cell.</param>
internal sealed record CellText(TextBody Body, CellBox Box, TextLayout Layout)
{
    /// <summary>Gets whether the lines run from left to right on the page.</summary>
    internal bool IsHorizontal => Box.VerticalType == LayoutVerticalType.Horizontal;

    /// <summary>Gets the size of the text across its lines, in points.</summary>
    internal float BlockHeight => Layout.ContentBounds.Height;

    /// <summary>Gets the box around the lines in the space of the cell, in points.</summary>
    internal RectangleF GetBounds()
    {
        if (Layout.Lines.Count == 0)
        {
            return new RectangleF(Box.LeftPt, Box.TopPt, 0, 0);
        }

        var min = new Vector2(float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity);
        foreach (LayoutLine line in Layout.Lines)
        {
            RectangleF bounds = line.Bounds;
            var a = Vector2.Transform(new Vector2(bounds.X, bounds.Y), Layout.FrameTransform);
            var b = Vector2.Transform(new Vector2(bounds.X + bounds.Width, bounds.Y + bounds.Height), Layout.FrameTransform);
            min = Vector2.Min(min, Vector2.Min(a, b));
            max = Vector2.Max(max, Vector2.Max(a, b));
        }

        return new RectangleF(min.X, min.Y, max.X - min.X, max.Y - min.Y);
    }
}

/// <summary>
/// Lays out the text of cells with the paragraph engine of chapter 12 (FR-TBL-132): in the width of the cell or its merged area less the margins. An empty
/// cell has one line with the size of its paragraph mark.
/// </summary>
internal sealed class CellTextMeasurer
{
    private readonly TextLayoutInputBuilder _inputs;
    private readonly Func<TextLayoutInput, TextLayout> _layOut;

    /// <summary>Creates a measurer.</summary>
    /// <param name="inputs">Makes the input of the layout.</param>
    /// <param name="layOut">Lays the text out, for example through a cache.</param>
    internal CellTextMeasurer(TextLayoutInputBuilder inputs, Func<TextLayoutInput, TextLayout> layOut)
    {
        _inputs = inputs;
        _layOut = layOut;
    }

    /// <summary>Creates a measurer for a table outside of a page.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="options">The options of the text layout, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal static CellTextMeasurer Create(IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        // Cells with the same text, format and size, such as the empty ones, are laid out once.
        var cache = new TextLayoutCache();
        return new CellTextMeasurer(
            new TextLayoutInputBuilder(measurer: new MathInlineObjectProvider(fonts)),
            input => cache.GetOrLayout(input, fonts, options, cancellationToken));
    }

    /// <summary>Lays out the text of a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="box">The settings of the cell.</param>
    /// <param name="size">The size of the cell or its merged area in points.</param>
    internal CellText Measure(TableCell cell, CellBox box, SizeF size)
    {
        return Measure(cell, box, size, static settings => settings);
    }

    /// <summary>Lays out the text of a cell with other settings of the text box.</summary>
    /// <param name="cell">The cell.</param>
    /// <param name="box">The settings of the cell.</param>
    /// <param name="size">The size of the cell or its merged area in points.</param>
    /// <param name="change">Changes the settings.</param>
    internal CellText Measure(TableCell cell, CellBox box, SizeF size, Func<TextBoxSettings, TextBoxSettings> change)
    {
        // A cell without a body is written with an empty one, and shown so.
        TextBody body = cell.TextBody ?? new TextBody();
        TextLayoutInput input = _inputs.Build(body, size);
        return new CellText(body, box, _layOut(input with { Box = change(box.ApplyTo(input.Box)) }));
    }
}
