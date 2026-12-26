// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.Text.Layout;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>What the fills of a line of text are laid out in.</summary>
/// <param name="Element">The shape.</param>
/// <param name="ToPage">The matrix from the frame of the layout to the page.</param>
/// <param name="Box">The box of the line in the frame of the layout.</param>
internal readonly record struct TextLineFrame(ElementContext Element, Matrix3x2 ToPage, RectangleF Box)
{
    /// <summary>Gets the matrix from the current space to the frame of the layout, or <see langword="null"/> while the frame is the current space.</summary>
    internal Matrix3x2? SpaceToFrame { get; init; }

    /// <summary>Gets where the baseline lies in the frame of the layout.</summary>
    internal float Baseline { get; init; }

    /// <summary>Gets a value indicating whether the characters stand one below the other (<c>wordArtVert</c>, <c>wordArtVertRtl</c>).</summary>
    internal bool IsStacked { get; init; }

    /// <summary>Gets a value indicating whether the lengths of effects stay as they are declared, as in WordArt, instead of growing with the line.</summary>
    internal bool KeepsEffectLengths { get; init; }

    /// <summary>Gets how far 3D formatting reaches beyond the glyphs, for the area of a layer of effects.</summary>
    internal float Overhang { get; init; }

    /// <summary>Gets a value indicating whether glyph runs are drawn invisibly and decorations not at all, because text in 3D consists of outlines.</summary>
    internal bool IsInvisible { get; init; }

    /// <summary>Gets what draws these outlines with each part of the line, or <see langword="null"/> when there are none or all of them are drawn already.</summary>
    internal Text3DApproximator? ThreeD { get; init; }

    /// <summary>
    /// Gets the frame for a run whose glyphs stand upright. Fills run along the column as the text does, but those of stacked characters across
    /// it: their box stands upright too.
    /// </summary>
    internal TextLineFrame ToUpright()
    {
        return IsStacked
            ? new TextLineFrame(Element, VerticalTextEmitter.UprightToFrame * ToPage, new RectangleF(-Box.Bottom, Box.Left, Box.Height, Box.Width))
            : this with { SpaceToFrame = VerticalTextEmitter.UprightToFrame };
    }

    /// <summary>Gets the matrix from the current space to the page.</summary>
    internal Matrix3x2 SpaceToPage => SpaceToFrame is { } space ? space * ToPage : ToPage;

    /// <summary>Gets the matrix from the box, whose corner is the origin, to the page.</summary>
    internal Matrix3x2 BoxToPage => Matrix3x2.CreateTranslation(Box.X, Box.Y) * ToPage;

    /// <summary>
    /// Gets the frame of a line. Measured in PowerPoint: every line has a box of its own, which all its runs share. It reaches from the bullet to the
    /// last character that is not white space, and from the ascent to the descent, whatever the line spacing is.
    /// </summary>
    internal static TextLineFrame Of(ElementContext element, TextLayout layout, int line, Matrix3x2 toPage)
    {
        LayoutLine content = layout.Lines[line];
        float left = content.Bounds.Left;
        float right = content.Bounds.Right;
        for (int i = 0; i < layout.Bullets.Count; i++)
        {
            if (layout.Bullets[i] is { } bullet && bullet.LineIndex == line)
            {
                left = Math.Min(left, bullet.Bounds.Left);
                right = Math.Max(right, bullet.Bounds.Right);
            }
        }

        return new TextLineFrame(element, toPage, RectangleF.FromEdges(left, content.BaselinePt - content.AscentPt, right, content.BaselinePt + content.DescentPt)) { Baseline = content.BaselinePt };
    }
}

/// <summary>Makes the paints of text (FR-SCN-135, FR-SCN-136).</summary>
internal static class RunPaintMapper
{
    /// <summary>The width of an outline that declares none, the default of <c>a:ln@w</c>.</summary>
    private static readonly Length s_defaultWidth = new(9525);

    /// <summary>Gets the fill of a run, or of a bullet that has a color of its own.</summary>
    internal static Fill GetFill(TextPaintSource source)
    {
        return source.BulletColor is { } color ? Fill.Solid(color) : source.Run.Fill;
    }

    /// <summary>
    /// Adds the paint of a fill, or returns <see langword="null"/> when it draws nothing. A picture is no paint: <see cref="TextClipFillEmitter"/> draws
    /// it, and only text whose picture is missing gets here, which then has the color of plain text.
    /// </summary>
    internal static PaintId? Add(Fill fill, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        EffectiveTheme colors = page.Colors.Theme;
        Paint? paint = fill switch
        {
            NoFill => null,
            SolidFill solid => SolidPaintMapper.Map(solid.Color, colors),
            GradientFill gradient => MapGradient(gradient, colors, line),
            PatternFill pattern => PatternPaintMapper.Map(pattern, page, colors, line.SpaceToPage, role: PaintRole.Text),
            _ => SolidPaintMapper.Map(ColorSpec.FromScheme(SchemeColor.Text1), colors),
        };
        return paint is null ? null : page.Builder.AddPaint(paint);
    }

    /// <summary>Gets the line, the stroke style and the paint of the outline of a run, or <see langword="null"/> when it draws nothing.</summary>
    internal static (LineProperties Line, StrokeStyle Style, PaintId Paint)? AddOutline(LineProperties? outline, in TextLineFrame line)
    {
        if (outline?.Fill is not { } fill || Add(fill, line) is not { } paint)
        {
            return null;
        }

        LineProperties resolved = Complete(outline);
        return (resolved, StrokeStyleMapper.Map(resolved), paint);
    }

    /// <summary>Gives an outline without a width the default one.</summary>
    internal static LineProperties Complete(LineProperties outline)
    {
        return outline.Width is null ? outline with { Width = s_defaultWidth } : outline;
    }

    /// <summary>The gradient always turns with the text.</summary>
    private static Paint? MapGradient(GradientFill gradient, EffectiveTheme colors, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        if (GradientStopMapper.Map(gradient, colors) is not { } stops)
        {
            page.ReportOnce(DiagnosticDescriptors.GradientWithNoStops, line.Element.Ref, line.Element.Ref);
            return null;
        }

        if (stops.IsSolid || !(line.Box.Width > 0 && line.Box.Height > 0))
        {
            return new SolidPaint(stops[0].Color);
        }

        GradientFill turning = gradient with { RotateWithShape = true };
        var size = new SizeF(line.Box.Width, line.Box.Height);
        var rotation = new FillRotation(size, line.BoxToPage, line.SpaceToPage);
        DisplayListBuilder builder = page.Builder;
        return gradient.Shading is PathShading shading
            ? PathGradientMapper.Map(turning, shading, stops, rotation, ShapeGradientForm.Outline, builder.AddPath)
            : LinearGradientMapper.Map(turning, stops, rotation);
    }
}
