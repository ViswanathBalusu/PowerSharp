// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Formats;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Equations;

/// <summary>Renders the fallback picture of a shape with math (spec 19 FR-MTH-212): the shape alone, on a transparent ground, as PNG.</summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
internal sealed class MathSnapshotService(IFontProvider? fonts = null) : IMathSnapshotService
{
    /// <inheritdoc/>
    public ReadOnlyMemory<byte> RenderPicture(Shape shape, int dotsPerInch, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentOutOfRangeException.ThrowIfLessThan(dotsPerInch, 1);

        // A shape that no slide, layout or master holds has no page to be built from; the save then writes linear text.
        if (shape.Presentation is not { } presentation || !ElementRef.TryOf(shape, out ElementRef? reference))
        {
            return ReadOnlyMemory<byte>.Empty;
        }

        var raster = new RasterOptions { Dpi = dotsPerInch };
        using var dispatch = new RasterDispatch(presentation, raster, new RenderOptions { Structure = StructureMode.None }, fonts);
        using RenderedImage image = dispatch.Render(dispatch.Session.BuildShapePage(reference, new ShapePageOptions(ShapeImageBounds.Shape, IncludeBackground: false), cancellationToken), cancellationToken);
        using var output = new MemoryStream();
        image.Pixels.Encode(output, new PngEncoderOptions(), cancellationToken);
        return output.ToArray();
    }
}
