// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Text;

/// <summary>Where a text body is laid out: the text rectangle of its shape or table cell, and what the owner adds to the settings of the body.</summary>
/// <param name="Body">The body.</param>
/// <param name="TextRectangle">The size of the text rectangle, before the insets, in points.</param>
/// <param name="ShapeRotationDegrees">How far the slide shows the shape turned, clockwise.</param>
/// <param name="Shape">The shape, or <see langword="null"/> for a table cell.</param>
/// <param name="LocalSize">The size of the shape after the scale of the groups around it.</param>
/// <param name="Cell">The formatting of the table cell, or <see langword="null"/> for a shape.</param>
internal sealed record TextFrame(TextBody Body, SizeF TextRectangle, float ShapeRotationDegrees, AutoShape? Shape, Size2D LocalSize, CellBox? Cell)
{
    /// <summary>Gets the corner of the text rectangle in the local box of the shape, in points; for a table cell the caller sets it.</summary>
    internal PointF Corner { get; init; }

    /// <summary>Finds the frame of a body.</summary>
    /// <param name="body">The body.</param>
    /// <param name="cancellationToken">Cancels the evaluation of the geometry.</param>
    /// <returns>The frame, or <see langword="null"/> when no shape or cell shows the body, or its shape has no size.</returns>
    internal static TextFrame? Of(TextBody body, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);
        return body.Owner switch
        {
            AutoShape shape => Of(body, shape, cancellationToken),
            TableCell { Row.Parent: Table table } cell => Of(body, table, cell),
            _ => null,
        };
    }

    /// <summary>Gets the geometry of the shape.</summary>
    internal ShapeGeometry? Geometry => Shape is null ? null : EffectiveGeometryResolver.Default.Get(Shape).Value;

    /// <summary>Lays the body out.</summary>
    /// <param name="fonts">The fonts.</param>
    /// <param name="autofit">The autofit to use instead of that of the body.</param>
    /// <param name="cancellationToken">Cancels the layout.</param>
    internal TextLayout LayOut(IFontProvider fonts, LayoutAutofit autofit, CancellationToken cancellationToken = default)
    {
        TextLayoutInput input = BuildInput(new MathInlineObjectProvider(fonts));
        return TextLayoutEngine.Layout(input with { Box = input.Box with { Autofit = autofit } }, fonts, cancellationToken: cancellationToken);
    }

    /// <summary>Builds the input of the layout.</summary>
    /// <param name="measurer">Measures inline objects, or <see langword="null"/> for the sizes of a caller without fonts.</param>
    internal TextLayoutInput BuildInput(IInlineObjectMeasurer? measurer = null)
    {
        TextLayoutInput input = new TextLayoutInputBuilder(measurer: measurer).Build(Body, TextRectangle, ShapeRotationDegrees);
        return Cell is { } cell ? input with { Box = cell.ApplyTo(input.Box) } : input;
    }

    private static TextFrame? Of(TextBody body, AutoShape shape, CancellationToken cancellationToken)
    {
        ShapeTransform transform = shape.GetLocalToSlideTransform();
        Size2D size = transform.LocalSize;
        if (size.Width == Length.Zero && size.Height == Length.Zero)
        {
            return null;
        }

        ShapeGeometry geometry = EffectiveGeometryResolver.Default.Get(shape).Value;
        RectangleF rectangle = TextRectangleProvider.Get(geometry, size.Width, size.Height, cancellationToken: cancellationToken);

        // Text is not mirrored: it runs down along the y axis of the shape, as in the scene.
        double turn = DeterministicMath.Atan2(-transform.M21, transform.M22) * 180 / Math.PI;
        return new TextFrame(body, new SizeF(rectangle.Width, rectangle.Height), (float)turn, shape, size, null) { Corner = new PointF(rectangle.X, rectangle.Y) };
    }

    private static TextFrame Of(TextBody body, Table table, TableCell cell)
    {
        int row = cell.RowIndex;
        int column = cell.ColumnIndex;
        Length width = Length.Zero;
        for (int i = 0; i < cell.ColumnSpan && column + i < table.Columns.Count; i++)
        {
            width += table.Columns[column + i].Width;
        }

        Length height = Length.Zero;
        for (int i = 0; i < cell.RowSpan && row + i < table.Rows.Count; i++)
        {
            height += table.Rows[row + i].Height;
        }

        return new TextFrame(body, new SizeF(Points(width), Points(height)), 0, null, new Size2D(width, height), CellBox.Of(table.GetEffectiveCellFormat(row, column)));
    }

    private static float Points(Length length)
    {
        return (float)length.ToPoints();
    }
}

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>The settings of a text box that a table cell keeps in its own properties (<c>a:tcPr</c>) and not in its text body.</summary>
internal sealed record CellBox(float LeftPt, float TopPt, float RightPt, float BottomPt, LayoutAnchor Anchor, bool AnchorCenter, LayoutVerticalType VerticalType)
{
    /// <summary>Gets the settings of a cell.</summary>
    /// <param name="format">The effective formatting of the cell.</param>
    internal static CellBox Of(EffectiveCellFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        return new CellBox(
            Points(format.MarginLeft.Value),
            Points(format.MarginTop.Value),
            Points(format.MarginRight.Value),
            Points(format.MarginBottom.Value),
            format.Anchor.Value == TextAnchor.Unknown ? default : (LayoutAnchor)format.Anchor.Value,
            format.AnchorCenter.Value,
            format.Vertical.Value == VerticalTextKind.Unknown ? default : (LayoutVerticalType)format.Vertical.Value);

        static float Points(Length length)
        {
            return (float)length.ToPoints();
        }
    }

    /// <summary>
    /// Puts the settings into those of the body. PowerPoint ignores what the body properties of a cell say about wrapping, columns, rotation and autofit
    /// (measured in 16.0 build 20625), and cells never hide lines.
    /// </summary>
    /// <param name="box">The settings of the body.</param>
    internal TextBoxSettings ApplyTo(TextBoxSettings box)
    {
        ArgumentNullException.ThrowIfNull(box);
        return box with
        {
            InsetLeftPt = LeftPt,
            InsetTopPt = TopPt,
            InsetRightPt = RightPt,
            InsetBottomPt = BottomPt,
            Anchor = Anchor,
            AnchorCenter = AnchorCenter,
            VerticalType = VerticalType,
            Wrap = true,
            ColumnCount = 1,
            RotationDegrees = 0,
            Upright = false,
            HorizontalOverflow = LayoutHorizontalOverflow.Overflow,
            VerticalOverflow = LayoutVerticalOverflow.Overflow,
            Autofit = LayoutAutofit.None,
        };
    }
}
