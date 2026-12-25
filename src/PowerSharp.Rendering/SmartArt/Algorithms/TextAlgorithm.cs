// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>Where a shape shows its text and how (<c>dsp:txXfrm</c> and the text body of the drawing).</summary>
/// <param name="Bounds">The box of the text before its rotation, in EMU from the corner of the frame.</param>
/// <param name="Rotation">The rotation that the text has in addition to its shape.</param>
/// <param name="IsVertical">Whether the lines run from top to bottom.</param>
/// <param name="Anchor">Where the text stands in the box.</param>
/// <param name="CentersAnchor">Whether the text as a whole is centered across the box.</param>
/// <param name="Margins">The margins in points.</param>
internal sealed record ShownTextFrame(Rect2D Bounds, Angle Rotation, bool IsVertical, TextAnchor Anchor, bool CentersAnchor, TextMargins Margins);

/// <summary>The margins of a text in points.</summary>
internal readonly record struct TextMargins(float Left, float Top, float Right, float Bottom);

/// <summary>
/// The algorithm <c>tx</c> (FR-SMA-179, FR-SMA-196): what its parameters say about the text of a shape. Measured in PowerPoint 16.0 build 20625
/// (docs/smartart/engine-notes.md). A shape with bullets follows the parameters for children in all of its paragraphs, another one those for parents.
/// </summary>
internal static class TextAlgorithm
{
    private const double DefaultLineSpacing = 90;

    /// <summary>Whether lines run from top to bottom (<c>txBlDir</c>).</summary>
    internal static bool IsVertical(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.TextBlockDirection, DiagramTextBlockDirection.Horizontal) == DiagramTextBlockDirection.Vertical;
    }

    /// <summary>Gets where the text stands in its box: in the middle, or at the top with bullets.</summary>
    internal static TextAnchor GetAnchor(LayoutItem item, bool hasBullets)
    {
        DiagramTextAnchorVertical anchor = hasBullets
            ? item.Parameters.GetEnum(ParameterId.TextAnchorVerticalChildren, DiagramTextAnchorVertical.Top)
            : item.Parameters.GetEnum(ParameterId.TextAnchorVertical, DiagramTextAnchorVertical.Middle);
        return anchor switch
        {
            DiagramTextAnchorVertical.Top => TextAnchor.Top,
            DiagramTextAnchorVertical.Middle => TextAnchor.Center,
            DiagramTextAnchorVertical.Bottom => TextAnchor.Bottom,
            _ => hasBullets ? TextAnchor.Top : TextAnchor.Center,
        };
    }

    /// <summary>Whether the text as a whole is centered across its box.</summary>
    internal static bool CentersAnchor(LayoutItem item, bool hasBullets)
    {
        ParameterId id = hasBullets ? ParameterId.TextAnchorHorizontalChildren : ParameterId.TextAnchorHorizontal;
        return item.Parameters.GetEnum(id, DiagramTextAnchorHorizontal.None) == DiagramTextAnchorHorizontal.Center;
    }

    /// <summary>Gets the alignment of a paragraph: centered, or with bullets at the side where its lines begin.</summary>
    internal static LayoutAlignment GetAlignment(LayoutItem item, bool hasBullets, bool isRightToLeft)
    {
        (ParameterId id, DiagramTextAlignment otherwise) = (hasBullets, isRightToLeft) switch
        {
            (false, false) => (ParameterId.ParentTextLeftToRightAlignment, DiagramTextAlignment.Center),
            (false, true) => (ParameterId.ParentTextRightToLeftAlignment, DiagramTextAlignment.Center),
            (true, false) => (ParameterId.ShapeTextLeftToRightAlignmentChildren, DiagramTextAlignment.Left),
            (true, true) => (ParameterId.ShapeTextRightToLeftAlignmentChildren, DiagramTextAlignment.Right),
        };
        DiagramTextAlignment alignment = item.Parameters.GetEnum(id, otherwise);
        return (alignment == DiagramTextAlignment.Unknown ? otherwise : alignment) switch
        {
            DiagramTextAlignment.Left => LayoutAlignment.Left,
            DiagramTextAlignment.Right => LayoutAlignment.Right,
            _ => LayoutAlignment.Center,
        };
    }

    /// <summary>Gets the line spacing of a paragraph as a fraction of the height of a line.</summary>
    internal static double GetLineSpacing(LayoutItem item, bool hasBullet)
    {
        return Fraction(item, hasBullet ? ParameterId.LineSpacingChildren : ParameterId.LineSpacingParent, DefaultLineSpacing);
    }

    /// <summary>Gets the space after a paragraph as a fraction of the height of a line.</summary>
    internal static double GetSpaceAfter(LayoutItem item, bool hasBullet)
    {
        return hasBullet ? Fraction(item, ParameterId.LineSpacingAfterChildParagraph, 15) : Fraction(item, ParameterId.LineSpacingAfterParentParagraph, 35);
    }

    /// <summary>Gets the style of a paragraph at a font size.</summary>
    /// <param name="item">The item.</param>
    /// <param name="paragraph">The paragraph.</param>
    /// <param name="hasBullets">Whether the item shows any paragraph with a bullet.</param>
    /// <param name="sizePt">The font size.</param>
    internal static LayoutParagraphStyle GetStyle(LayoutItem item, ShownParagraph paragraph, bool hasBullets, float sizePt)
    {
        float indent = paragraph.HasBullet ? ChildTextComposer.GetIndent(sizePt) : 0;
        bool isRightToLeft = paragraph.Source.Style.RightToLeft;
        return new LayoutParagraphStyle
        {
            Level = paragraph.Level,
            MarginLeftPt = indent * paragraph.Level,
            IndentPt = -indent,
            Alignment = paragraph.IsAligned ? paragraph.Source.Style.Alignment : GetAlignment(item, hasBullets, isRightToLeft),
            RightToLeft = isRightToLeft,
            LineSpacing = new LayoutSpacing(IsPoints: false, (float)GetLineSpacing(item, paragraph.HasBullet)),
            SpaceAfter = new LayoutSpacing(IsPoints: false, (float)GetSpaceAfter(item, paragraph.HasBullet)),
        };
    }

    /// <summary>
    /// Gets how the text is turned against its shape (<c>autoTxRot</c>), in degrees: 0, 180, or 90 to either side. <c>upr</c>, the default, cancels the rotation
    /// of the shape in quarter turns, and <c>grav</c> turns the text around when it would stand on its head. Halfway between two quarter turns the text stays along the
    /// width of the shape.
    /// </summary>
    internal static int GetTurn(LayoutItem item, double shapeRotation)
    {
        double degrees = ((shapeRotation % 360) + 360) % 360;
        return item.Parameters.GetEnum(ParameterId.AutoTextRotation, DiagramAutoTextRotation.Upright) switch
        {
            DiagramAutoTextRotation.None => 0,
            DiagramAutoTextRotation.Gravity => degrees is > 90 and < 270 ? 180 : 0,
            _ => degrees switch
            {
                <= 45 or >= 315 => 0,
                < 135 => -90,
                <= 225 => 180,
                _ => 90,
            },
        };
    }

    /// <summary>Places the text of a shape.</summary>
    /// <param name="item">The item.</param>
    /// <param name="shape">The box of the shape before its rotation.</param>
    /// <param name="shapeRotation">The rotation of the shape in degrees.</param>
    /// <param name="rectangle">The text rectangle of its geometry in points from the corner of the box.</param>
    /// <param name="hasBullets">Whether the item shows any paragraph with a bullet.</param>
    /// <param name="margins">The margins.</param>
    internal static ShownTextFrame Place(LayoutItem item, Rect2D shape, double shapeRotation, RectangleF rectangle, bool hasBullets, TextMargins margins)
    {
        const double EmuPerPoint = 12700;
        double x = (rectangle.X + (rectangle.Width / 2)) * EmuPerPoint - (shape.Width.Emu / 2.0);
        double y = (rectangle.Y + (rectangle.Height / 2)) * EmuPerPoint - (shape.Height.Emu / 2.0);
        (double sine, double cosine) = DeterministicMath.SinCos(shapeRotation * Math.PI / 180);

        // The text goes around the center of the shape with it, and then turns around its own center.
        double centerX = shape.X.Emu + (shape.Width.Emu / 2.0) + (x * cosine) - (y * sine);
        double centerY = shape.Y.Emu + (shape.Height.Emu / 2.0) + (x * sine) + (y * cosine);
        int turn = GetTurn(item, shapeRotation);
        (double width, double height) = (rectangle.Width * EmuPerPoint, rectangle.Height * EmuPerPoint);
        if (Math.Abs(turn) == 90)
        {
            (width, height) = (height, width);
        }

        var bounds = new Rect2D(Round(centerX - (width / 2)), Round(centerY - (height / 2)), Round(width), Round(height));
        return new ShownTextFrame(bounds, Angle.FromDegrees(turn), IsVertical(item), GetAnchor(item, hasBullets), CentersAnchor(item, hasBullets), margins);

        static Length Round(double emu)
        {
            return new Length((long)Math.Round(emu));
        }
    }

    private static double Fraction(LayoutItem item, ParameterId id, double otherwise)
    {
        double percent = item.Parameters.GetDouble(id, otherwise);
        return double.IsFinite(percent) ? Math.Clamp(percent, 0, 1000) / 100 : otherwise / 100;
    }
}
