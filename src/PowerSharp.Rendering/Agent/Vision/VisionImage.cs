// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Rendering.Vision;

/// <summary>An encoded image for a vision model with what it shows (spec 38 section 8).</summary>
public sealed class VisionImage
{
    internal VisionImage(RenderedImage image, VisionImageFormat format, float scale, RectangleF region, ElementRef slide, MarkMap marks)
        : this(image.Encode(format == VisionImageFormat.Jpeg ? RasterFormat.Jpeg : RasterFormat.Png), image.Width, image.Height, format)
    {
        Scale = scale;
        Region = region;
        DeckVersion = image.PresentationVersion;
        Slide = slide;
        Marks = marks;
    }

    internal VisionImage(ReadOnlyMemory<byte> data, int width, int height, VisionImageFormat format)
    {
        Data = data;
        Width = width;
        Height = height;
        Format = format;
    }

    /// <summary>Gets the encoded image.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the format of <see cref="Data"/>.</summary>
    public VisionImageFormat Format { get; }

    /// <summary>Gets the media type of <see cref="Data"/>: <c>image/png</c> or <c>image/jpeg</c>.</summary>
    public string MediaType => Format == VisionImageFormat.Jpeg ? "image/jpeg" : "image/png";

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the pixels per point (FR-AIX-170).</summary>
    public float Scale { get; internal init; }

    /// <summary>Gets the part of the slide that the image shows, in points; it is empty for a contact sheet and for a visual diff.</summary>
    public RectangleF Region { get; internal init; }

    /// <summary>Gets the <see cref="Presentation.Version"/> that the image shows; for a visual diff that of the after deck.</summary>
    public long DeckVersion { get; internal init; }

    /// <summary>Gets the ref of the slide, or <see langword="null"/> for a contact sheet. For a visual diff it is the slide after the changes, or before them when it was removed.</summary>
    public ElementRef? Slide { get; internal init; }

    /// <summary>Gets where the elements are in the image; it is empty for a contact sheet and for the image of a comparison.</summary>
    public MarkMap Marks { get; internal init; } = MarkMap.Empty;

    /// <summary>Gets what the elements of the slide were, for a comparison; <see langword="null"/> when marks are drawn over them.</summary>
    internal IReadOnlyDictionary<ElementRef, ShapeFingerprint>? Fingerprints { get; init; }
}
