// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Images;

/// <summary>The files of the images that the pages of a deck share: one per image and its placed size.</summary>
internal sealed class SvgSharedImages
{
    private readonly Dictionary<ImageResource, (SvgImageUse Use, string Href)> _files = [];

    /// <summary>Finds the file of an image that has enough pixels for a use.</summary>
    /// <param name="image">The image.</param>
    /// <param name="use">The use.</param>
    /// <param name="href">The URL of the file.</param>
    /// <returns>Whether there is one.</returns>
    public bool TryGet(ImageResource image, SvgImageUse use, out string href)
    {
        bool found = _files.TryGetValue(image, out (SvgImageUse Use, string Href) file) && file.Use.Width >= use.Width && file.Use.Height >= use.Height;
        href = found ? file.Href : string.Empty;
        return found;
    }

    /// <summary>Remembers a file.</summary>
    /// <param name="image">The image.</param>
    /// <param name="use">The use that it was written for.</param>
    /// <param name="href">Its URL.</param>
    public void Add(ImageResource image, SvgImageUse use, string href)
    {
        _files[image] = (use, href);
    }
}

/// <summary>
/// Writes the raster images of a document (spec 29 FR-SVG-050 to FR-SVG-055, FR-SVG-057): <c>&lt;image&gt;</c> elements over the unit square under the matrix of the draw, with the picture as a data
/// URI or a file. An image that the document draws more than once is defined once and drawn with <c>&lt;use&gt;</c>.
/// </summary>
internal sealed class SvgImageWriter
{
    private readonly SvgDefinitions _definitions;
    private readonly SvgProfile _profile;
    private readonly SvgImageEncoder _encoder;
    private readonly SvgImageUsage _usage;
    private readonly bool _deleteCroppedAreas;
    private readonly SvgResourceWriter? _resources;
    private readonly SvgSharedImages? _shared;
    private readonly Dictionary<ImageResource, string?> _hrefs = [];
    private readonly HashSet<string> _written = new(StringComparer.Ordinal);

    /// <summary>Creates the writer of a document.</summary>
    /// <param name="definitions">The definitions of the document.</param>
    /// <param name="profile">The profile.</param>
    /// <param name="encoder">The encoder.</param>
    /// <param name="usage">The draws of the images of the document.</param>
    /// <param name="deleteCroppedAreas">The option <see cref="SvgExportOptions.DeleteCroppedAreas"/>.</param>
    /// <param name="resources">Writes the files of external images; <see langword="null"/> for data URIs.</param>
    /// <param name="shared">The images of the pages before, when a deck shares its files.</param>
    public SvgImageWriter(
        SvgDefinitions definitions,
        SvgProfile profile,
        SvgImageEncoder encoder,
        SvgImageUsage usage,
        bool deleteCroppedAreas = true,
        SvgResourceWriter? resources = null,
        SvgSharedImages? shared = null)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        ArgumentNullException.ThrowIfNull(encoder);
        ArgumentNullException.ThrowIfNull(usage);
        _definitions = definitions;
        _profile = profile;
        _encoder = encoder;
        _usage = usage;
        _deleteCroppedAreas = deleteCroppedAreas;
        _resources = resources;
        _shared = shared;
    }

    /// <summary>Gets the option <see cref="SvgExportOptions.DeleteCroppedAreas"/>.</summary>
    public bool DeleteCroppedAreas => _deleteCroppedAreas;

    /// <summary>Gets the number of different images in data URIs.</summary>
    public int EmbeddedCount => _resources is null ? _written.Count : 0;

    /// <summary>Gets the characters of all data URIs, for the size of the document.</summary>
    public long InlineLength { get; private set; }

    /// <summary>Gets the number of different images in files.</summary>
    public int ExternalCount => _resources is null ? 0 : _written.Count;

    /// <summary>Writes the draw of a raster image.</summary>
    /// <param name="body">Receives the element.</param>
    /// <param name="image">The image; no vector image.</param>
    /// <param name="transform">The matrix that maps the unit square to the destination in the space of the element.</param>
    /// <param name="sourceRect">The part of the cropped image that is drawn, as fractions of it.</param>
    /// <param name="interpolation">The interpolation.</param>
    /// <param name="opacity">The opacity, 0 to 1.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns><see langword="false"/> when the image has to be rendered: it cannot be decoded, or it has an effect that the page provides the paint of.</returns>
    public bool TryWrite(SvgPageBuffer body, ImageResource image, Matrix3x2 transform, RectangleF sourceRect, ImageInterpolation interpolation, float opacity, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(image);
        if (image.Effects.Any(static effect => effect is BlurImageEffect or FillOverlayImageEffect))
        {
            return false;
        }

        SvgImagePlacement placement = SvgCropPolicy.Resolve(image, sourceRect, transform, _deleteCroppedAreas);
        SvgImageUse use = _usage.Get(placement.Image);
        if (Href(placement.Image, use, ct) is not { } href)
        {
            return false;
        }

        if (placement.Clip is { } clip)
        {
            string id = _definitions.GetOrAdd(SvgDefinitionKind.ClipPath, SvgGroupWriter.BuildClipPath(clip, Graphics.Paths.FillRule.NonZero, antialias: true, body.CoordinateDecimals));
            _ = body.StartElement("g").Attribute(SvgGroupWriter.ClipPathAttribute, "url(#" + id + ")");
        }

        WriteElement(body, href, placement.Transform, define: use.Draws != 1 || !_usage.IsComplete, interpolation, opacity);
        if (placement.Clip is not null)
        {
            _ = body.EndElement();
        }

        return true;
    }

    /// <summary>Writes a rendered picture; pictures with equal pixels share one definition (FR-SVG-047).</summary>
    /// <param name="body">Receives the element.</param>
    /// <param name="picture">The picture.</param>
    /// <param name="transform">The matrix that maps the unit square to the destination.</param>
    public void WriteRendered(SvgPageBuffer body, SvgEncodedImage picture, Matrix3x2 transform)
    {
        ArgumentNullException.ThrowIfNull(body);
        WriteElement(body, Store(picture), transform, define: true, ImageInterpolation.Bilinear, 1f);
    }

    private string? Href(ImageResource image, SvgImageUse use, CancellationToken ct)
    {
        if (_hrefs.TryGetValue(image, out string? known))
        {
            return known;
        }

        SvgImageUse size = _usage.IsComplete ? use : default;
        if (_shared is null || !_shared.TryGet(image, size, out string? href))
        {
            href = _encoder.Encode(image, size, ct) is { } encoded ? Store(encoded) : null;
            if (href is not null)
            {
                _shared?.Add(image, size.Width > 0d ? size : new SvgImageUse(0, double.MaxValue, double.MaxValue), href);
            }
        }
        else
        {
            _ = _written.Add(href);
        }

        _hrefs.Add(image, href);
        return href;
    }

    private string Store(SvgEncodedImage picture)
    {
        ReadOnlySpan<byte> bytes = picture.Bytes.Span;
        string href;
        if (_resources is null)
        {
            // RFC 4648 section 4 without line breaks (FR-SVG-051).
            href = SvgDataUri.Create(picture.MediaType, bytes);
            InlineLength += href.Length;
        }
        else
        {
            string name = BlobId.Compute(bytes).ToString()[..12];
            href = _resources.Write(SvgResourceKind.Image, "images/" + name + (picture.IsJpeg ? ".jpg" : ".png"), picture.MediaType, bytes);
        }

        _ = _written.Add(href);
        return href;
    }

    private void WriteElement(SvgPageBuffer body, string href, Matrix3x2 transform, bool define, ImageInterpolation interpolation, float opacity)
    {
        string reference = _profile == SvgProfile.Svg11 ? "xlink:href" : "href";
        if (define)
        {
            var definition = new SvgPageBuffer(body.CoordinateDecimals);
            _ = StartImage(definition).Attribute(reference, href).EndElement();
            string id = _definitions.GetOrAdd(SvgDefinitionKind.Image, definition);
            WritePlacement(body.StartElement("use"), transform);
            _ = body.Attribute(reference, "#" + id);
        }
        else
        {
            WritePlacement(StartImage(body), transform);
            _ = body.Attribute(reference, href);
        }

        string alpha = SvgLayerWriter.FormatOpacity(opacity);
        if (alpha != "1")
        {
            _ = body.Attribute(SvgLayerWriter.OpacityAttribute, alpha);
        }

        if (interpolation == ImageInterpolation.Nearest)
        {
            _ = body.Attribute("image-rendering", _profile == SvgProfile.Svg11 ? "optimizeSpeed" : "pixelated");
        }

        _ = body.EndElement();
    }

    private static SvgPageBuffer StartImage(SvgPageBuffer buffer)
    {
        return buffer.StartElement("image")
            .Attribute("x", 0)
            .Attribute("y", 0)
            .Attribute("width", 1)
            .Attribute("height", 1)
            .Attribute("preserveAspectRatio", "none");
    }

    private static void WritePlacement(SvgPageBuffer buffer, Matrix3x2 m)
    {
        _ = buffer.AttributeMatrix(SvgGroupWriter.TransformAttribute, m.M11, m.M12, m.M21, m.M22, m.M31, m.M32);
    }
}
