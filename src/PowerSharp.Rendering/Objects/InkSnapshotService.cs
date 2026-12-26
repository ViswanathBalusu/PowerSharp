// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Objects;

/// <summary>Draws ink for the formats without ink (spec 22 FR-PPT-366, spec 23 FR-ODP-414): the strokes alone, on a transparent ground, as PNG.</summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class InkSnapshotService(IFontProvider? fonts = null) : IInkSnapshotService
{
    private const float PointsPerInch = 72;

    // The longest side of a picture. Ink on a poster gets a lower resolution.
    private const float MaxPixels = 8192;

    /// <inheritdoc/>
    public InkSnapshot? RenderPicture(InkShape ink, int dotsPerInch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ink);
        ArgumentOutOfRangeException.ThrowIfLessThan(dotsPerInch, 1);

        // Ink that no slide, layout or master holds has no page to be built from.
        if (ink.Presentation is not { } presentation || !ElementRef.TryOf(ink, out ElementRef? reference))
        {
            return null;
        }

        // The place of the picture is relative to the frame, so that a group can scale both.
        _ = SceneComponents.Default.Transforms.GetShapeTransform(ink, out SizeF size);
        if (!(size.Width > 0) || !(size.Height > 0) || InkRenderer.GetStrokeBounds(ink, size, cancellationToken) is not { } strokes)
        {
            return null;
        }

        RectangleF area = VisualBounds.Unite(new RectangleF(0, 0, size.Width, size.Height), strokes);
        float dpi = Math.Min(dotsPerInch, MaxPixels * PointsPerInch / Math.Max(area.Width, area.Height));

        // A picture is not multiplied with what is below it as the ink of a highlighter is, so that ink has to be translucent.
        var options = new RenderOptions { Structure = StructureMode.None, Ink = new InkRenderOptions { InterpretMaskAsOpacity = true } };
        using var dispatch = new RasterDispatch(presentation, new RasterOptions { Dpi = dpi }, options, fonts);
        using RenderedImage image = dispatch.Render(dispatch.Session.BuildShapePage(reference, new ShapePageOptions { OwnArea = area }, cancellationToken), cancellationToken);
        using var output = new MemoryStream();
        image.Pixels.Encode(output, new PngEncoderOptions(), cancellationToken);
        return new InkSnapshot(
            output.ToArray(),
            new RelativeRect(
                Ratio.FromFraction(area.X / size.Width),
                Ratio.FromFraction(area.Y / size.Height),
                Ratio.FromFraction((size.Width - area.Right) / size.Width),
                Ratio.FromFraction((size.Height - area.Bottom) / size.Height)));
    }
}
