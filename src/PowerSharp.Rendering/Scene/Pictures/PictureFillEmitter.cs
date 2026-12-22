// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the picture fills of shapes and backgrounds, and the pictures themselves (FR-SCN-074, FR-SCN-097, FR-SCN-210).</summary>
internal sealed class PictureFillEmitter : IPictureFillEmitter
{
    /// <summary>
    /// What a fill with neither <c>a:stretch</c> nor <c>a:tile</c> is. The standard does not say; PowerPoint draws tiles of the natural size, for
    /// pictures as well.
    /// </summary>
    private static readonly PictureFillMode s_undeclaredMode = TileMode.Default;

    private static readonly RectangleF s_unitSquare = new(0, 0, 1, 1);

    public void Fill(PageBuildState page, PictureFill fill, FillArea area)
    {
        if (!TryDraw(page, fill, area))
        {
            page.ReportOnce(DiagnosticDescriptors.ContributorFallback, "picture fill " + area.Ref, area.Ref);
        }
    }

    /// <summary>Draws a picture inside of an outline; <see langword="false"/> when there is no picture that can be drawn.</summary>
    internal static bool TryDraw(PageBuildState page, PictureFill fill, FillArea area)
    {
        PictureFillMode mode = fill.Mode ?? s_undeclaredMode;
        RelativeRect crop = fill.SourceRect ?? RelativeRect.None;
        PaintFrame frame = new FillRotation(area.Box, area.BoxToPage ?? area.ToPage, area.ToPage).GetFrame(fill.RotateWithShape ?? true);
        RelativeRect insets = (mode as StretchMode)?.FillRect ?? RelativeRect.None;
        var placement = PicturePlacement.Of(frame.Box, insets, crop);
        if (placement.IsEmpty || area.Outline.IsEmpty)
        {
            return true;
        }

        if (mode is not TileMode && VectorImageSelector.Select(page, fill.Blip, area.Mode) is { } vector)
        {
            using BuilderScope clip = ClipTo(page.Builder, placement, frame, area);
            VectorImageSelector.Draw(page, vector, placement.Source, placement.Transform * frame.Transform, VectorImageSelector.SourceOf(page, fill.Blip));
            return true;
        }

        if (ImageResourceFactory.Create(page, fill.Blip, placement.Source, area.Colors, area.Mode, area.Ref) is not { } image)
        {
            return false;
        }

        if (mode is TileMode tile)
        {
            TiledPictureFill.Draw(page.Builder, image, tile, crop, frame, area);
        }
        else
        {
            Stretch(page.Builder, image, placement, frame, area);
        }

        return true;
    }

    private static void Stretch(DisplayListBuilder builder, ImageResource image, in PicturePlacement placement, in PaintFrame frame, FillArea area)
    {
        using BuilderScope clip = ClipTo(builder, placement, frame, area);
        builder.DrawImage(builder.AddImage(image), placement.Transform * frame.Transform, s_unitSquare);
    }

    /// <summary>Clips to the outline, unless the picture is inside of it: a clip at its edge would soften that edge twice.</summary>
    private static BuilderScope ClipTo(DisplayListBuilder builder, in PicturePlacement placement, in PaintFrame frame, FillArea area)
    {
        bool isInside = frame.Transform.IsIdentity && IsRectangleAround(area.Outline, placement.Visible);
        return isInside ? default : builder.Clip(builder.AddPath(area.Outline), area.FillRule);
    }

    /// <summary>Tells whether a path is an upright rectangle that holds another one.</summary>
    private static bool IsRectangleAround(Path path, RectangleF inner)
    {
        const float Tolerance = 1e-3f;
        ReadOnlySpan<Vector2> points = path.Points;
        if (points.Length is not (4 or 5) || path.Verbs[0] != PathVerb.MoveTo || path.Verbs[1..].Contains(PathVerb.MoveTo))
        {
            return false;
        }

        RectangleF bounds = path.Bounds;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 point = points[i];
            Vector2 next = points[(i + 1) % points.Length];
            bool isCorner = (point.X == bounds.Left || point.X == bounds.Right) && (point.Y == bounds.Top || point.Y == bounds.Bottom);
            bool isLast = i == points.Length - 1;
            if (!isCorner || (point.X != next.X && point.Y != next.Y) || (point == next && !(isLast && points.Length == 5)))
            {
                return false;
            }
        }

        return bounds.Left <= inner.Left + Tolerance
            && bounds.Top <= inner.Top + Tolerance
            && bounds.Right >= inner.Right - Tolerance
            && bounds.Bottom >= inner.Bottom - Tolerance;
    }
}
