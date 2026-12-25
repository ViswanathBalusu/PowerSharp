// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Metafiles;
using PowerSharp.Imaging.Svg;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;
using DrawnFormat = PowerSharp.Graphics.Images.ImageFormat;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Chooses between the vector image of a blip and its raster image, and draws the first one (FR-SCN-212). A vector image is a sub-list that is
/// scaled to its place, never pixels (RR-IMG-001).
/// </summary>
internal static class VectorImageSelector
{
    /// <summary>
    /// Gets the vector image to draw, or <see langword="null"/> for the raster image: without <see cref="RenderOptions.PreferSvg"/>, when the file cannot be
    /// interpreted, and for what only pixels can show, which are the effects of images and the tint of a path. A vector image that has no raster image
    /// is drawn without those. An EMF, WMF or PICT is drawn when the SVG is not.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="blip">The picture.</param>
    /// <param name="mode">The tint of the path that the picture fills.</param>
    /// <param name="source">The file of the vector image.</param>
    internal static VectorImage? Select(PageBuildState page, Blip blip, PathFillMode mode, out PresentationImage? source)
    {
        Presentation presentation = page.Snapshot.Presentation;
        bool hasRaster = blip.Link is not null;
        PresentationImage? svg = null;
        PresentationImage? metafile = null;
        if (blip.Image is { } main && main.TryResolve(presentation, out PresentationImage? image))
        {
            if (image.Format == ImageFormat.Svg)
            {
                svg = image;
            }
            else if (image.Format is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict)
            {
                metafile = image;
            }
            else
            {
                hasRaster |= image.Format != ImageFormat.Unknown;
            }
        }

        if (blip.SvgImage is { } extension && extension.TryResolve(presentation, out PresentationImage? preferred))
        {
            svg = preferred;
        }

        bool needsPixels = blip.Effects.Count > 0 || PathFillModeColors.GetOverlay(mode) is not null;
        bool hasFallback = hasRaster || metafile is not null;
        source = svg;
        VectorImage? vector = svg is null || (hasFallback && !page.Options.PreferSvg) || (hasRaster && needsPixels)
            ? null
            : page.Request.Caches.VectorImages.Get(page, svg);
        if (vector is null && metafile is not null && !(hasRaster && needsPixels))
        {
            source = metafile;
            vector = page.Request.Caches.VectorImages.Get(page, metafile);
        }

        return vector;
    }

    /// <summary>Draws the part of a vector image that a crop shows.</summary>
    /// <param name="page">The page.</param>
    /// <param name="image">The image, whose sub-list the page has once.</param>
    /// <param name="source">The part, in fractions of the size.</param>
    /// <param name="toDestination">The matrix from the unit square to the place of the part.</param>
    /// <param name="file">The file of the vector image, which names a picture that is an image draw.</param>
    internal static void Draw(PageBuildState page, VectorImage image, RectangleF source, Matrix3x2 toDestination, PresentationImage file)
    {
        if (!(source.Width > 0 && source.Height > 0))
        {
            return;
        }

        if (file.Format is ImageFormat.Emf or ImageFormat.Wmf && VectorImageCache.HasOutputPixels(image))
        {
            Matrix3x2 toPage = Matrix3x2.CreateScale(1 / (source.Width * image.Size.Width), 1 / (source.Height * image.Size.Height)) * toDestination;
            image = page.Request.Caches.VectorImages.Get(page, file, PixelSize(toPage)) ?? image;
        }

        if (!page.VectorImages.TryGetValue(image, out SubListId content))
        {
            content = page.ImportPicture(image.Content);
            page.VectorImages.Add(image, content);
        }

        DisplayListBuilder builder = page.Builder;
        SizeF size = image.Size;
        var toUnit = new Matrix3x2(
            1 / (source.Width * size.Width), 0, 0, 1 / (source.Height * size.Height), -source.X / source.Width, -source.Y / source.Height);
        DrawnFormat format = file.Format switch
        {
            // A display list has no format for PICT; what it says of a vector image is only that it is a metafile.
            ImageFormat.Emf or ImageFormat.Pict => DrawnFormat.Emf,
            ImageFormat.Wmf => DrawnFormat.Wmf,
            _ => DrawnFormat.Svg,
        };
        bool isWhole = source.X <= 0 && source.Y <= 0 && source.Right >= 1 && source.Bottom >= 1;
        if (page.Options.MetafilesAsImages && format is not DrawnFormat.Svg)
        {
            // A negative crop has to stay a part of the matrix: the crop of an image resource is inside of the image.
            float left = MathF.Max(source.X, 0);
            float top = MathF.Max(source.Y, 0);
            var visible = new RectangleF(left, top, MathF.Min(source.Right, 1) - left, MathF.Min(source.Bottom, 1) - top);
            if (visible.Width > 0 && visible.Height > 0)
            {
                var metafile = Graphics.Images.ImageResource.CreateVector(file.Id, format, content, size, visible);
                var toSource = new Matrix3x2(
                    visible.Width / source.Width, 0, 0, visible.Height / source.Height, (visible.X - source.X) / source.Width, (visible.Y - source.Y) / source.Height);
                builder.DrawImage(builder.AddImage(metafile), toSource * toDestination, new RectangleF(0, 0, 1, 1));
            }

            return;
        }

        if (isWhole)
        {
            builder.DrawList(content, toUnit * toDestination);
            return;
        }

        if (page.Options.CroppedVectorsAsImages)
        {
            var cropped = Graphics.Images.ImageResource.CreateVector(file.Id, format, content, size, source);
            builder.DrawImage(builder.AddImage(cropped), toDestination, new RectangleF(0, 0, 1, 1));
            return;
        }

        using BuilderScope transform = builder.Transform(toDestination);
        using BuilderScope clip = builder.Clip(builder.AddPath(ShapeOutline.OfBox(new SizeF(1, 1)).Boundary), FillRule.NonZero);
        builder.DrawList(content, toUnit);
    }

    // The size that a cell of a pattern fill has on the page, in the space of an image that a matrix places there.
    private static SizeF PixelSize(in Matrix3x2 toPage)
    {
        const float Cell = 0.75f;
        float width = Cell / new Vector2(toPage.M11, toPage.M12).Length();
        float height = Cell / new Vector2(toPage.M21, toPage.M22).Length();
        return width > 0 && height > 0 && float.IsFinite(width) && float.IsFinite(height) ? new SizeF(width, height) : new SizeF(Cell, Cell);
    }
}

/// <summary>The interpreted vector images of a session. Each is interpreted once; one that cannot be is remembered as <see langword="null"/>.</summary>
internal sealed class VectorImageCache
{
    /// <summary>The most images that are kept; more are interpreted again on every page.</summary>
    private const int Capacity = 256;

    private static readonly MetafileOptions s_metafileDefaults = new();

    private readonly ConcurrentDictionary<(BlobId Id, SizeF PixelSize), Lazy<VectorImage?>> _images = [];

    /// <summary>Gets a value that tells whether an image has hatches, pattern brushes or thin dashed lines, which are measured in pixels of the output.</summary>
    internal static bool HasOutputPixels(VectorImage image)
    {
        foreach (Paint paint in image.Content.Resources.Paints.AsSpan())
        {
            if (paint is PatternPaint)
            {
                return true;
            }
        }

        foreach (StrokeStyle stroke in image.Content.Resources.Strokes.AsSpan())
        {
            if (stroke is { IsHairline: true, IsDashed: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gets the interpretation of an image.</summary>
    /// <param name="page">The page.</param>
    /// <param name="image">The file.</param>
    /// <param name="pixelSize">The size of a pixel of the output in the space of a metafile, or nothing for its natural size.</param>
    internal VectorImage? Get(PageBuildState page, PresentationImage image, SizeF? pixelSize = null)
    {
        SizeF pixel = pixelSize ?? s_metafileDefaults.PixelSize;
        (BlobId, SizeF) id = (image.Id, pixel);
        if (!_images.TryGetValue(id, out Lazy<VectorImage?>? entry))
        {
            entry = new Lazy<VectorImage?>(() => Interpret(page, image, pixel), LazyThreadSafetyMode.ExecutionAndPublication);
            if (_images.Count < Capacity)
            {
                entry = _images.GetOrAdd(id, entry);
            }
        }

        try
        {
            return entry.Value;
        }
        catch (OperationCanceledException)
        {
            // A canceled build must not decide what later builds see.
            _ = _images.TryRemove(id, out _);
            throw;
        }
    }

    internal void Clear()
    {
        _images.Clear();
    }

    private static VectorImage? Interpret(PageBuildState page, PresentationImage image, SizeF pixelSize)
    {
        if (image.ByteLength > ResourceLimits.Server.MaxXmlPartBytes)
        {
            return null;
        }

        try
        {
            if (image.Format is ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict)
            {
                var options = new MetafileOptions
                {
                    Fonts = page.Snapshot.Fonts,
                    Blobs = page.Snapshot.Presentation.Blobs,
                    Diagnostics = page.Options.Diagnostics,
                    PixelSize = pixelSize,
                };
                return MetafileInterpreter.Interpret(image.ReadAllBytes().Span, options, page.CancellationToken);
            }

            var document = SvgDocument.Load(image.ReadAllBytes().Span, new SvgLoadOptions { Diagnostics = page.Options.Diagnostics }, page.CancellationToken);
            return document.Interpret(new SvgInterpretOptions { Fonts = page.Snapshot.Fonts, Diagnostics = page.Options.Diagnostics }, page.CancellationToken);
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }
}
