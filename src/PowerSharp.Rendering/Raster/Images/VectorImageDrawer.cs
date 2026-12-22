// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Execution;

namespace PowerSharp.Rendering.Raster.Images;

/// <summary>
/// Opens the scopes under which the sub-list of a vector image is drawn (spec 25 section 4.8, FR-RAS-177, T25.04.07): a clip to the
/// destination parallelogram, an isolated layer when the image is not opaque, and the sub-list under
/// <see cref="VectorImage.DestinationTransform(ImageResource, Matrix3x2, RectangleF)"/>. Nothing is rasterized to an intermediate image
/// other than that layer.
/// </summary>
/// <remarks>The executor draws the sub-list and then closes the layer and the clip.</remarks>
internal static class VectorImageDrawer
{
    /// <summary>Opens the scopes of an image whose guard has passed.</summary>
    /// <param name="context">The context of the render.</param>
    /// <param name="command">The command.</param>
    /// <param name="image">The vector image resource of the command.</param>
    /// <param name="layered">Receives whether a layer was opened.</param>
    /// <returns>The index of the sub-list that was entered, or −1 when nothing is drawn and nothing was opened.</returns>
    internal static int Enter(RenderContext context, DrawImageView command, ImageResource image, out bool layered)
    {
        layered = false;
        RasterState state = context.State;
        Matrix3x2 device = PaintSpace.Compose(command.Transform, state.Transform);
        if (image.VectorContent is not { } content
            || context.Page is not { } page
            || !page.Resources.SubLists.TryGet(content, out _)
            || !ImageMapping.IsDrawable(device, command.SourceRect))
        {
            return -1;
        }

        Matrix3x2 m = command.Transform;
        var parallelogram = new PathBuilder()
            .MoveTo(Vector2.Transform(new Vector2(0f, 0f), m))
            .LineTo(Vector2.Transform(new Vector2(1f, 0f), m))
            .LineTo(Vector2.Transform(new Vector2(1f, 1f), m))
            .LineTo(Vector2.Transform(new Vector2(0f, 1f), m))
            .Close()
            .ToPath();
        Matrix3x2 transform = VectorImage.DestinationTransform(image, m, command.SourceRect);

        state.PushClip(HandlerGuards.ClipDeviceBounds(context, parallelogram));
        context.Clips.PushLayerClip(context, parallelogram);
        if (command.Opacity < 1f)
        {
            var layer = new LayerParams(command.Opacity, isolated: true, bounds: parallelogram.Bounds);
            state.PushLayer(layer);
            context.Layers.Push(context, layer);
            layered = true;
        }

        state.PushSubList(transform);
        return content.Index;
    }
}
