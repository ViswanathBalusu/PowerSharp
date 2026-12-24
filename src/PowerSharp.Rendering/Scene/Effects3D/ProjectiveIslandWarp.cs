// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Equations;
using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws a shape that a perspective camera sees as a picture with the exact view of the camera (the part of FR-SCN-185 for perspective presets, spec 24 section 6.8.1).</summary>
/// <remarks>
/// A display list has affine transforms only, so the shape is drawn as without its camera, made into pixels by <see cref="SceneContributors.Islands"/>, and the pixels are moved. The text is
/// in the picture; the caller draws its glyph runs invisibly above it, which keeps it searchable. Without a renderer, for a view that is behind the eye in part, for shapes that a video moves and for text with
/// equations or a warp the affine fit of <see cref="AffineCameraProjector"/> is drawn.
/// </remarks>
internal static class ProjectiveIslandWarp
{
    private const float Dpi = 300;

    private const float LeastDpi = 1;

    /// <summary>Draws the picture of a shape.</summary>
    /// <param name="element">The shape.</param>
    /// <param name="draw">Draws the parts of the shape without its camera.</param>
    /// <param name="emitter">What <paramref name="draw"/> gets.</param>
    /// <returns><see langword="false"/> when nothing was drawn and the shape needs the affine fit.</returns>
    internal static bool TryDraw(ElementContext element, Action<ElementContext, ElementEmitter> draw, ElementEmitter emitter)
    {
        PageBuildState page = element.Page;
        if (page.Options.Contributors.Islands is not { } renderer || !IsSeenInPerspective(element) || GetView(element) is not { } view || HasOtherText(element))
        {
            return false;
        }

        PageBuildState own = page.Detach();
        var content = new ElementContext(own, element.Shape, element.Ref, element.Transform, element.Size);
        draw(content, emitter);
        bool isIncomplete = own.Builder.IsCommandBudgetSpent;
        DisplayList list = own.Builder.Build();
        if (isIncomplete || list.CommandCount == 0 || GetBounds(content, list) is not { IsEmpty: false, IsFinite: true } bounds)
        {
            return false;
        }

        // The page can be scaled around a shape in a group.
        Matrix3x2 toPage = page.Builder.CurrentTransform;
        float scale = Math.Max(new Vector2(toPage.M11, toPage.M12).Length(), new Vector2(toPage.M21, toPage.M22).Length());
        float dpi = Dpi * scale;
        if (!(dpi >= LeastDpi) || !float.IsFinite(dpi))
        {
            return false;
        }

        using RasterIsland island = renderer.Render(IslandRequest.ForPage(list, bounds, dpi), page.CancellationToken);
        if (Warp(island, view, RasterLimits.Default.MaxRasterIslandPixels, page.CancellationToken) is not { } picture)
        {
            return false;
        }

        using (picture.Pixels)
        {
            using var output = new MemoryStream();
            picture.Pixels.Encode(output, new PngEncoderOptions(), page.CancellationToken);
            var image = ImageResource.CreateRaster(page.Snapshot.Presentation.Blobs.Add(output.ToArray()), DrawnFormat.Png, new Size2I(picture.Pixels.Width, picture.Pixels.Height), picture.Dpi, picture.Dpi);
            RectangleF place = picture.Place;
            using var artifact = EmissionScope.Open(element.Builder);
            if (element.Structure == ElementStructure.Blocks)
            {
                element.Builder.BeginArtifact(ArtifactKind.Layout);
            }

            element.Builder.DrawImage(element.Builder.AddImage(image), new Matrix3x2(place.Width, 0, 0, place.Height, place.X, place.Y), new RectangleF(0, 0, 1, 1));
        }

        foreach (PageReport report in own.Reports!)
        {
            page.ReportOnce(report.Descriptor, report.Subject, report.ElementRef, report.Arguments);
        }

        return true;
    }

    /// <summary>Gets the exact view of the camera of a shape, a map from the current space to itself, or <see langword="null"/> when there is none.</summary>
    internal static ProjectiveMap? GetView(ElementContext element)
    {
        if (element.Format.Scene3D.Value is not { } scene || !Matrix3x2.Invert(element.Transform, out Matrix3x2 toBox))
        {
            return null;
        }

        Matrix3x2 mirror = AffineCameraProjector.GetMirror(element.Shape, element.Size);
        float height = element.Format.Shape3D.Value?.Z is { } z ? (float)z.ToPoints() : 0;
        return ProjectiveMap.OfCamera(CameraTransform.Create(scene.Camera), element.Size, height) is { } view
            ? ProjectiveMap.FromAffine(toBox * mirror).Then(view).Then(ProjectiveMap.FromAffine(mirror * element.Transform))
            : null;
    }

    /// <summary>Moves the pixels of an island.</summary>
    /// <param name="island">The island.</param>
    /// <param name="view">Where its points go.</param>
    /// <param name="maxPixels">The most pixels of the result; a larger one gets a lower resolution.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The pixels, which the caller disposes, with their place and resolution, or <see langword="null"/> when a corner of the island is behind the eye.</returns>
    internal static (RasterImage Pixels, RectangleF Place, float Dpi)? Warp(RasterIsland island, in ProjectiveMap view, long maxPixels, CancellationToken ct)
    {
        RectangleF source = island.Placement;
        if (view.Invert() is not { } back
            || !view.TryMap(source.Left, source.Top, out (double X, double Y) a) || !view.TryMap(source.Right, source.Top, out (double X, double Y) b)
            || !view.TryMap(source.Right, source.Bottom, out (double X, double Y) c) || !view.TryMap(source.Left, source.Bottom, out (double X, double Y) d))
        {
            return null;
        }

        double left = Math.Min(Math.Min(a.X, b.X), Math.Min(c.X, d.X));
        double top = Math.Min(Math.Min(a.Y, b.Y), Math.Min(c.Y, d.Y));
        double width = Math.Max(Math.Max(a.X, b.X), Math.Max(c.X, d.X)) - left;
        double height = Math.Max(Math.Max(a.Y, b.Y), Math.Max(c.Y, d.Y)) - top;
        double pixels = island.Dpi / 72.0;
        pixels *= Math.Min(1, Math.Sqrt(maxPixels / Math.Max((width * pixels + 2) * (height * pixels + 2), 1)));

        // The edges are on the grid of whole pixels, as those of islands are.
        double startX = Math.Floor(left * pixels);
        double startY = Math.Floor(top * pixels);
        double columns = Math.Ceiling((left + width) * pixels) - startX;
        double rows = Math.Ceiling((top + height) * pixels) - startY;
        if (!(columns is >= 1 and <= int.MaxValue && rows is >= 1 and <= int.MaxValue) || columns * rows > maxPixels)
        {
            return null;
        }

        double dpi = pixels * 72;
        var image = RasterImage.Create((int)columns, (int)rows, PixelFormat.Rgba32, dpi, dpi, budget: null);
        for (int row = 0; row < image.Height; row++)
        {
            ct.ThrowIfCancellationRequested();
            FillRow(island, back, image.GetRowSpan(row), startX, startY + row, pixels);
        }

        return (image, RectangleF.FromEdges((float)(startX / pixels), (float)(startY / pixels), (float)((startX + columns) / pixels), (float)((startY + rows) / pixels)), (float)dpi);
    }

    // Every pixel is the mean of four points in it, which keeps lines whole where the view makes them smaller.
    private static void FillRow(RasterIsland island, in ProjectiveMap back, Span<byte> row, double startX, double y, double pixels)
    {
        ReadOnlySpan<double> places = [0.25, 0.75];
        double perPoint = island.Dpi / 72.0;
        for (int column = 0; column * 4 < row.Length; column++)
        {
            Vector4 sum = default;
            foreach (double down in places)
            {
                foreach (double along in places)
                {
                    if (back.TryMap((startX + column + along) / pixels, (y + down) / pixels, out (double X, double Y) from))
                    {
                        sum += Sample(island.Image, ((from.X - island.Placement.X) * perPoint) - 0.5, ((from.Y - island.Placement.Y) * perPoint) - 0.5);
                    }
                }
            }

            // PNG has colors that are not multiplied by their opacity.
            float alpha = sum.W / 4;
            if (alpha >= 0.5f)
            {
                var color = Vector4.Min(sum / sum.W * 255, new Vector4(255));
                row[column * 4] = (byte)(color.X + 0.5f);
                row[(column * 4) + 1] = (byte)(color.Y + 0.5f);
                row[(column * 4) + 2] = (byte)(color.Z + 0.5f);
                row[(column * 4) + 3] = (byte)(alpha + 0.5f);
            }
        }
    }

    private static Vector4 Sample(MaterializedImage image, double x, double y)
    {
        if (!(x > -1 && y > -1 && x < image.Size.Width && y < image.Size.Height))
        {
            return default;
        }

        int column = (int)Math.Floor(x);
        int row = (int)Math.Floor(y);
        float right = (float)(x - column);
        float down = (float)(y - row);
        return Vector4.Lerp(
            Vector4.Lerp(Read(image, column, row), Read(image, column + 1, row), right),
            Vector4.Lerp(Read(image, column, row + 1), Read(image, column + 1, row + 1), right),
            down);
    }

    // There is nothing around the island.
    private static Vector4 Read(MaterializedImage image, int column, int row)
    {
        if ((uint)column >= (uint)image.Size.Width || (uint)row >= (uint)image.Size.Height)
        {
            return default;
        }

        ReadOnlySpan<byte> pixel = image.Pixels.Slice((row * image.Stride) + (column * 4), 4);
        return new Vector4(pixel[0], pixel[1], pixel[2], pixel[3]);
    }

    private static bool IsSeenInPerspective(ElementContext element)
    {
        // The colors of the other modes are filtered on the page, which does not see those of the picture.
        return element is { Shape: AutoShape or Connector or PictureFrame, Look: null, Diagram: null, Projection: not null, Page: { Animation: null, Options.ColorMode: OutputColorMode.Color } }
            && element.Format.Scene3D.Value is { } scene && AffineCameraProjector.IsFitted(scene.Camera);
    }

    private static bool HasOtherText(ElementContext element)
    {
        return element.TextBody is { } body && (body.Properties.Warp is not null || body.Paragraphs.Any(static paragraph => paragraph.Items.Any(static item => item is MathItem)));
    }

    private static RectangleF GetBounds(ElementContext element, DisplayList list)
    {
        RectangleF bounds = element.Bounds.Visual;
        for (int i = 0; i < list.CommandCount; i++)
        {
            if (list.Commands[i].Opcode is Opcode.FillPath or Opcode.StrokePath or Opcode.DrawImage or Opcode.DrawGlyphRun or Opcode.DrawList && list.GetCommandBounds(i) is { IsEmpty: false } drawn)
            {
                bounds = VisualBounds.Unite(bounds, drawn);
            }
        }

        return bounds;
    }
}
