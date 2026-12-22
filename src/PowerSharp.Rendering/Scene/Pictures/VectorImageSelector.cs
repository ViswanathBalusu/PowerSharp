// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Svg;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Chooses between the vector image of a blip and its raster image, and draws the first one (FR-SCN-212). A vector image is a sub-list that is
/// scaled to its place, never pixels (RR-IMG-001).
/// </summary>
/// <remarks>Only SVG has an interpreter yet; EMF and WMF pictures have a raster image or the placeholder of missing images.</remarks>
internal static class VectorImageSelector
{
    /// <summary>
    /// Gets the vector image to draw, or <see langword="null"/> for the raster image: without <see cref="RenderOptions.PreferSvg"/>, when the SVG cannot be
    /// interpreted, and for what only pixels can show, which are the effects of images and the tint of a path. An SVG that has no raster image
    /// is drawn without those.
    /// </summary>
    internal static VectorImage? Select(PageBuildState page, Blip blip, PathFillMode mode)
    {
        Presentation presentation = page.Snapshot.Presentation;
        bool hasRaster = blip.Link is not null;
        PresentationImage? svg = null;
        if (blip.Image is { } main && main.TryResolve(presentation, out PresentationImage? image))
        {
            if (image.Format == ImageFormat.Svg)
            {
                svg = image;
            }
            else
            {
                hasRaster |= image.Format is not (ImageFormat.Unknown or ImageFormat.Emf or ImageFormat.Wmf or ImageFormat.Pict);
            }
        }

        if (blip.SvgImage is { } extension && extension.TryResolve(presentation, out PresentationImage? preferred))
        {
            svg = preferred;
        }

        bool needsPixels = blip.Effects.Count > 0 || PathFillModeColors.GetOverlay(mode) is not null;
        return svg is null || (hasRaster && (needsPixels || !page.Options.PreferSvg)) ? null : page.Request.Caches.VectorImages.Get(page, svg);
    }

    /// <summary>Gets the file of the vector image that <see cref="Select"/> chose for a blip.</summary>
    internal static BlobId SourceOf(PageBuildState page, Blip blip)
    {
        Presentation presentation = page.Snapshot.Presentation;
        return (blip.SvgImage is { } extension && extension.TryResolve(presentation, out PresentationImage? image)) || (blip.Image is { } main && main.TryResolve(presentation, out image))
            ? image.Id
            : default;
    }

    /// <summary>Draws the part of a vector image that a crop shows.</summary>
    /// <param name="page">The page.</param>
    /// <param name="image">The image, whose sub-list the page has once.</param>
    /// <param name="source">The part, in fractions of the size.</param>
    /// <param name="toDestination">The matrix from the unit square to the place of the part.</param>
    /// <param name="blob">The file of the vector image, which names a cropped picture that is an image draw.</param>
    internal static void Draw(PageBuildState page, VectorImage image, RectangleF source, Matrix3x2 toDestination, BlobId blob)
    {
        if (!(source.Width > 0 && source.Height > 0))
        {
            return;
        }

        if (!page.VectorImages.TryGetValue(image, out SubListId content))
        {
            content = page.Builder.ImportSubList(image.Content);
            page.VectorImages.Add(image, content);
        }

        DisplayListBuilder builder = page.Builder;
        SizeF size = image.Size;
        var toUnit = new Matrix3x2(
            1 / (source.Width * size.Width), 0, 0, 1 / (source.Height * size.Height), -source.X / source.Width, -source.Y / source.Height);
        bool isWhole = source.X <= 0 && source.Y <= 0 && source.Right >= 1 && source.Bottom >= 1;
        if (isWhole)
        {
            builder.DrawList(content, toUnit * toDestination);
            return;
        }

        if (page.Options.CroppedVectorsAsImages)
        {
            var cropped = Graphics.Images.ImageResource.CreateVector(blob, Graphics.Images.ImageFormat.Svg, content, size, source);
            builder.DrawImage(builder.AddImage(cropped), toDestination, new RectangleF(0, 0, 1, 1));
            return;
        }

        using BuilderScope transform = builder.Transform(toDestination);
        using BuilderScope clip = builder.Clip(builder.AddPath(ShapeOutline.OfBox(new SizeF(1, 1)).Boundary), FillRule.NonZero);
        builder.DrawList(content, toUnit);
    }
}

/// <summary>The interpreted vector images of a session. Each is interpreted once; one that cannot be is remembered as <see langword="null"/>.</summary>
internal sealed class VectorImageCache
{
    /// <summary>The most images that are kept; more are interpreted again on every page.</summary>
    private const int Capacity = 256;

    private readonly ConcurrentDictionary<BlobId, Lazy<VectorImage?>> _images = [];

    internal VectorImage? Get(PageBuildState page, PresentationImage image)
    {
        BlobId id = image.Id;
        if (!_images.TryGetValue(id, out Lazy<VectorImage?>? entry))
        {
            entry = new Lazy<VectorImage?>(() => Interpret(page, image), LazyThreadSafetyMode.ExecutionAndPublication);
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

    private static VectorImage? Interpret(PageBuildState page, PresentationImage image)
    {
        if (image.ByteLength > ResourceLimits.Server.MaxXmlPartBytes)
        {
            return null;
        }

        try
        {
            var document = SvgDocument.Load(image.ReadAllBytes().Span, new SvgLoadOptions { Diagnostics = page.Options.Diagnostics }, page.CancellationToken);
            return document.Interpret(new SvgInterpretOptions { Fonts = page.Snapshot.Fonts, Diagnostics = page.Options.Diagnostics }, page.CancellationToken);
        }
        catch (Exception exception) when (exception is ImageDecodeException or ResourceLimitExceededException)
        {
            return null;
        }
    }
}