// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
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
    /// <summary>Gets what the text was laid out from.</summary>
    internal required TextLayoutInput Input { get; init; }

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

    // The light layouts of the cells that differ only in the characters of one short text, or null where a formatting needs the full layout (NFR-TBL-003).
    private readonly Func<TextLayoutInput, LineLayouts?>? _getLines;
    private readonly Dictionary<LineFormat, LineLayouts?> _lines = [];
    private readonly CancellationToken _cancellationToken;

    /// <summary>Creates a measurer.</summary>
    /// <param name="inputs">Makes the input of the layout.</param>
    /// <param name="layOut">Lays the text out, for example through a cache.</param>
    /// <param name="getLines">Gets the light layouts of texts with the formatting of an input, or <see langword="null"/> to lay out every text in full.</param>
    /// <param name="cancellationToken">Cancels a light layout.</param>
    internal CellTextMeasurer(TextLayoutInputBuilder inputs, Func<TextLayoutInput, TextLayout> layOut, Func<TextLayoutInput, LineLayouts?>? getLines = null, CancellationToken cancellationToken = default)
    {
        _inputs = inputs;
        _layOut = layOut;
        _getLines = getLines;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Creates a measurer for a table outside of a page.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="options">The options of the text layout, or <see langword="null"/> for the default ones.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal static CellTextMeasurer Create(IFontProvider fonts, TextLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        // Cells with the same text, format and size, such as the empty ones, are laid out once.
        var cache = new TextLayoutCache();
        options ??= TextLayoutOptions.Default;
        return new CellTextMeasurer(
            new TextLayoutInputBuilder(measurer: new MathInlineObjectProvider(fonts)),
            input => cache.GetOrLayout(input, fonts, options, cancellationToken),
            input => cache.GetLines(input, fonts, options),
            cancellationToken);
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
        input = input with { Box = change(box.ApplyTo(input.Box)) };
        return new CellText(body, box, LayOut(input)) { Input = input };
    }

    /// <summary>Lays out horizontal text again in a cell of another height.</summary>
    /// <param name="text">The text.</param>
    /// <param name="height">The height of the cell or its merged area in points.</param>
    internal CellText Resize(CellText text, float height)
    {
        // The formatting and the inline objects depend only on the width.
        TextLayoutInput input = text.Input with { TextRectangle = new SizeF(text.Input.TextRectangle.Width, height) };
        return text with { Layout = text.Layout.TryResize(input) ?? LayOut(input), Input = input };
    }

    private TextLayout LayOut(TextLayoutInput input)
    {
        if (_getLines is null || input is not { Transform: null, Paragraphs: [{ Bullet: null, Inlines: [LayoutInline.Text { IsField: false, Value: { Length: > 0 } text } inline] } line] } || text.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            return _layOut(input);
        }

        var format = new LineFormat(input.TextRectangle, input.Box, line.Style, inline.Style, line.EndStyle, line.HasEndStyle);
        if (!_lines.TryGetValue(format, out LineLayouts? lines))
        {
            lines = _getLines(input);
            _lines.Add(format, lines);
        }

        return lines?.GetOrLayout(text, _cancellationToken) ?? _layOut(input);
    }

    // All that places the text of a cell, but for its characters. The line breaking rules are those of the presentation.
    private readonly record struct LineFormat(SizeF Size, TextBoxSettings Box, LayoutParagraphStyle Paragraph, LayoutRunStyle Run, LayoutRunStyle End, bool HasEnd)
    {
        public bool Equals(LineFormat other)
        {
            return Size == other.Size && HasEnd == other.HasEnd && Run == other.Run && End == other.End && Box == other.Box && Paragraph == other.Paragraph;
        }

        // The sizes and the formatting of the text tell most cells apart.
        public override int GetHashCode()
        {
            return HashCode.Combine(Size, Run.StyleKey, Run.SizePt, Run.Bold, Paragraph.Alignment);
        }
    }
}
