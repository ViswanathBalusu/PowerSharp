// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the picture that fills text, inside of a clip to the glyphs or to the outline of a decoration (FR-SCN-135, spec 24 section 6.6.2).</summary>
internal static class TextClipFillEmitter
{
    /// <summary>Draws the picture over the box of the line; <see langword="false"/> when it cannot be drawn.</summary>
    /// <param name="picture">The fill, which always turns with the text.</param>
    /// <param name="line">The line.</param>
    /// <remarks>The caller has pushed the clip.</remarks>
    internal static bool TryDraw(PictureFill picture, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        var size = new SizeF(line.Box.Width, line.Box.Height);

        // Glyphs can reach out of the box; tiles go on there.
        float margin = size.Height;
        PathBuilder area = new PathBuilder()
            .MoveTo(new Vector2(-margin, -margin))
            .LineTo(new Vector2(size.Width + margin, -margin))
            .LineTo(new Vector2(size.Width + margin, size.Height + margin))
            .LineTo(new Vector2(-margin, size.Height + margin))
            .Close();
        Matrix3x2 frameToSpace = line.SpaceToFrame is { } space && Matrix3x2.Invert(space, out Matrix3x2 inverse) ? inverse : Matrix3x2.Identity;
        using BuilderScope transform = page.Builder.Transform(Matrix3x2.CreateTranslation(line.Box.X, line.Box.Y) * frameToSpace);
        PictureFill turning = picture with { RotateWithShape = true };
        bool isDrawn = PictureFillEmitter.TryDraw(page, turning, new FillArea(turning, area.ToPath(), size, page.Colors.Theme, line.Element.Ref) { ToPage = line.BoxToPage });
        if (!isDrawn)
        {
            page.ReportOnce(DiagnosticDescriptors.ContributorFallback, "picture fill " + line.Element.Ref, line.Element.Ref);
        }

        return isDrawn;
    }
}
