// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Shapes;
using PowerSharp.Pictures;

#pragma warning disable PSR003 // Crop insets are fractions of the image and scales are percent, not lengths.

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary>Where the image of an operation comes from: exactly one of the members (spec 14 section 12.3, FR-IMG-668).</summary>
public sealed record ImageSourceSpecJson
{
    /// <summary>Gets the ref of an image of the presentation, <c>image:</c> and 8 or more hexadecimal digits.</summary>
    public string? Image { get; init; }

    /// <summary>Gets a <c>data:image/&lt;type&gt;;base64,</c> URI of at most 32 MiB of data.</summary>
    public string? DataUri { get; init; }

    /// <summary>Gets a path, which only the resolver of the caller reads.</summary>
    public string? Path { get; init; }

    /// <summary>Gets an SVG document as text, at most 8 MiB.</summary>
    public string? Svg { get; init; }
}

/// <summary>A point of an image as an operation gives it: <c>{"x": 0.5, "y": 0.2}</c>, or <c>"auto"</c>.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(FocalPointJsonConverter))]
public sealed record FocalPointJson(JsonElement Value);

/// <summary>A ratio of width to height as an operation gives it: a number, or the string <c>"W:H"</c>.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(AspectRatioJsonConverter))]
public sealed record AspectRatioJson(JsonElement Value);

/// <summary>The insets of a crop as fractions of the image, from -1 (padding) to under 1.</summary>
public sealed record CropJson
{
    /// <summary>Gets the inset at the left.</summary>
    public double Left { get; init; }

    /// <summary>Gets the inset at the top.</summary>
    public double Top { get; init; }

    /// <summary>Gets the inset at the right.</summary>
    public double Right { get; init; }

    /// <summary>Gets the inset at the bottom.</summary>
    public double Bottom { get; init; }
}

/// <summary>A crop that follows from the image and the frame.</summary>
[JsonConverter(typeof(CropModeConverter))]
public enum CropMode
{
    /// <summary>The image covers the frame.</summary>
    Fill,

    /// <summary>The whole image shows, centred in the frame.</summary>
    Fit,

    /// <summary>The crop is removed.</summary>
    Reset,
}

/// <summary>The size that <c>scalePicture</c> goes back to.</summary>
[JsonConverter(typeof(ScalePictureResetConverter))]
public enum ScalePictureReset
{
    /// <summary>The visible part at its size.</summary>
    Natural,

    /// <summary>The natural size, scaled down to fit the slide.</summary>
    NaturalFitToSlide,

    /// <summary>The width stays.</summary>
    KeepWidth,

    /// <summary>The height stays.</summary>
    KeepHeight,
}

/// <summary>A scale in percent of the visible part of the image.</summary>
public sealed record PictureScaleJson
{
    /// <summary>Gets the scale of the width, 1 to 10000 percent.</summary>
    public required double Width { get; init; }

    /// <summary>Gets the scale of the height, 1 to 10000 percent.</summary>
    public required double Height { get; init; }
}

/// <summary>The locks of a picture to set; a lock that is left out stays as it is.</summary>
public sealed record PictureLocksJson
{
    /// <summary>Gets whether grouping is forbidden.</summary>
    public bool? NoGrouping { get; init; }

    /// <summary>Gets whether selecting is forbidden.</summary>
    public bool? NoSelect { get; init; }

    /// <summary>Gets whether rotating is forbidden.</summary>
    public bool? NoRotation { get; init; }

    /// <summary>Gets whether changing the aspect ratio is forbidden.</summary>
    public bool? NoChangeAspect { get; init; }

    /// <summary>Gets whether moving is forbidden.</summary>
    public bool? NoMove { get; init; }

    /// <summary>Gets whether resizing is forbidden.</summary>
    public bool? NoResize { get; init; }

    /// <summary>Gets whether editing points is forbidden.</summary>
    public bool? NoEditPoints { get; init; }

    /// <summary>Gets whether adjust handles are forbidden.</summary>
    public bool? NoAdjustHandles { get; init; }

    /// <summary>Gets whether changing arrowheads is forbidden.</summary>
    public bool? NoChangeArrowheads { get; init; }

    /// <summary>Gets whether changing the shape type is forbidden.</summary>
    public bool? NoChangeShapeType { get; init; }

    /// <summary>Gets whether cropping is forbidden.</summary>
    public bool? NoCrop { get; init; }
}

/// <summary>Adds a picture, or puts one into an empty placeholder (FR-IMG-660).</summary>
public sealed record AddPictureOperation() : DeckOperation("addPicture")
{
    /// <summary>Gets the slide, layout, master or group that receives the picture; give this or <see cref="Placeholder"/>.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the empty placeholder that receives the picture.</summary>
    public string? Placeholder { get; init; }

    /// <summary>Gets where the image comes from.</summary>
    public required ImageSourceSpecJson Source { get; init; }

    /// <summary>Gets the place of the picture.</summary>
    public BoundsJson? Bounds { get; init; }

    /// <summary>Gets how the image takes the bounds: contain with bounds, natural without.</summary>
    [JsonConverter(typeof(PictureFitConverter))]
    public PictureFit? Fit { get; init; }

    /// <summary>Gets the point of the image that a crop keeps in view.</summary>
    public FocalPointJson? FocalPoint { get; init; }

    /// <summary>Gets the alternative text.</summary>
    public string? AltText { get; init; }

    /// <summary>Gets the title of the alternative text.</summary>
    public string? Title { get; init; }

    /// <summary>Gets whether the picture is decoration that assistive technology skips.</summary>
    public bool? Decorative { get; init; }

    /// <summary>Gets the name of the shape.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the raster fallback of an SVG source as a data URI.</summary>
    public string? SvgFallback { get; init; }

    /// <summary>Gets whether the picture also keeps a link to the path of the source.</summary>
    public bool? Link { get; init; }

    /// <summary>Gets whether the aspect ratio is locked; <see langword="true"/> when left out.</summary>
    public bool? LockAspect { get; init; }

    /// <summary>Gets the position in the z-order, 0 at the back; on top when left out.</summary>
    public int? ZIndex { get; init; }

    /// <summary>Gets how the Exif orientation of a JPEG is applied.</summary>
    [JsonConverter(typeof(ImageOrientationModeConverter))]
    public ImageOrientationMode? Orientation { get; init; }
}

/// <summary>Replaces the image of a picture, of a picture fill or background, or everywhere (FR-IMG-661).</summary>
public sealed record ReplaceImageOperation() : DeckOperation("replaceImage")
{
    /// <summary>Gets a picture, a shape with a picture fill, a slide, layout or master with a picture background, or an <c>image:</c> ref for every use.</summary>
    public required string Target { get; init; }

    /// <summary>Gets where the new image comes from.</summary>
    public required ImageSourceSpecJson Source { get; init; }

    /// <summary>Gets how the new image takes the frame of a picture; cover when left out.</summary>
    [JsonConverter(typeof(ReplaceImageFitConverter))]
    public ReplaceImageFit? Fit { get; init; }

    /// <summary>Gets the point of the image that <c>cover</c> keeps in view.</summary>
    public FocalPointJson? FocalPoint { get; init; }

    /// <summary>Gets whether the locks of the picture are ignored.</summary>
    public bool? OverrideLocks { get; init; }
}

/// <summary>Crops a picture (FR-IMG-662): exactly one of <see cref="Crop"/>, <see cref="Mode"/> and <see cref="AspectRatio"/>.</summary>
public sealed record CropImageOperation() : DeckOperation("cropImage")
{
    /// <summary>Gets the picture.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the insets.</summary>
    public CropJson? Crop { get; init; }

    /// <summary>Gets fill, fit or reset.</summary>
    public CropMode? Mode { get; init; }

    /// <summary>Gets the aspect ratio that the visible part takes, from 0.05 to 20.</summary>
    public AspectRatioJson? AspectRatio { get; init; }

    /// <summary>Gets the preset geometry that the picture takes, such as <c>ellipse</c>.</summary>
    public string? Shape { get; init; }

    /// <summary>Gets the point of the image that a crop keeps in view.</summary>
    public FocalPointJson? FocalPoint { get; init; }

    /// <summary>Gets whether the pixels outside the crop are deleted; needs the image processing service.</summary>
    public bool? DeleteCroppedAreas { get; init; }

    /// <summary>Gets whether the locks of the picture are ignored.</summary>
    public bool? OverrideLocks { get; init; }
}

/// <summary>Scales a picture relative to its image, or resets its size (FR-IMG-663): exactly one of <see cref="Scale"/> and <see cref="Reset"/>.</summary>
public sealed record ScalePictureOperation() : DeckOperation("scalePicture")
{
    /// <summary>Gets the picture.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the scale in percent.</summary>
    public PictureScaleJson? Scale { get; init; }

    /// <summary>Gets the size to go back to.</summary>
    public ScalePictureReset? Reset { get; init; }

    /// <summary>Gets whether the locks of the picture are ignored.</summary>
    public bool? OverrideLocks { get; init; }
}

/// <summary>Sets and clears the locks of a picture (FR-IMG-663).</summary>
public sealed record SetPictureLocksOperation() : DeckOperation("setPictureLocks")
{
    /// <summary>Gets the picture.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the locks to set or clear.</summary>
    public required PictureLocksJson Locks { get; init; }
}

/// <summary>Embeds linked images (FR-IMG-665); the resolver of the caller reads them.</summary>
public sealed record EmbedLinkedImagesOperation() : DeckOperation("embedLinkedImages")
{
    /// <summary>Gets the slides, layouts, masters or shapes to take the links from; the whole presentation when left out.</summary>
    public IReadOnlyList<string>? Scope { get; init; }

    /// <summary>Gets whether the links stay beside the embedded images.</summary>
    public bool? KeepLink { get; init; }
}

/// <summary>Sets or removes the link of a picture (FR-IMG-665).</summary>
public sealed record SetImageLinkOperation() : DeckOperation("setImageLink")
{
    /// <summary>Gets the picture.</summary>
    public required string Target { get; init; }

    /// <summary>Gets an absolute file, http or https URI or a relative reference, or <see langword="null"/> to remove the link.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public required string? Link { get; init; }

    /// <summary>Gets whether the locks of the picture are ignored.</summary>
    public bool? OverrideLocks { get; init; }
}

/// <summary>A target resolution as an operation gives it: pixels per inch, or <c>"document"</c>.</summary>
/// <param name="Value">The JSON value.</param>
[JsonConverter(typeof(TargetPpiJsonConverter))]
public sealed record TargetPpiJson(JsonElement Value);

/// <summary>Compresses pictures to a resolution and deletes cropped areas (FR-IMG-664); needs the image processing service.</summary>
public sealed record CompressImagesOperation() : DeckOperation("compressImages")
{
    /// <summary>Gets the slides, groups and pictures to compress; the whole presentation when left out.</summary>
    public IReadOnlyList<string>? Scope { get; init; }

    /// <summary>Gets 330, 220, 150, 96, 72, another value from 36 to 1200, or <c>document</c>, which is the default.</summary>
    public TargetPpiJson? TargetPpi { get; init; }

    /// <summary>Gets whether cropped areas are deleted; true when left out.</summary>
    public bool? DeleteCroppedAreas { get; init; }

    /// <summary>Gets the quality of recompressed JPEG images, 1 to 100; 90 when left out.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets whether recompressed BMP and uncompressed TIFF images become PNG; true when left out.</summary>
    public bool? ConvertUncompressed { get; init; }

    /// <summary>Gets whether WebP, AVIF, JPEG XL and HEIC images become PNG or JPEG; true when left out.</summary>
    public bool? TranscodeIncompatible { get; init; }

    /// <summary>Gets whether the quality follows the content; not available yet, so only false is taken.</summary>
    public bool? ContentAware { get; init; }
}

/// <summary>Renders the raster images of SVG pictures again (FR-IMG-666); needs the image processing service.</summary>
public sealed record RefreshSvgFallbacksOperation() : DeckOperation("refreshSvgFallbacks")
{
    /// <summary>Gets the slides, layouts, masters or pictures; the whole presentation when left out.</summary>
    public IReadOnlyList<string>? Scope { get; init; }

    /// <summary>Gets the pixels per 96 DPI pixel of the SVG image, from 0.5 to 4; 2 when left out.</summary>
    public double? Scale { get; init; }
}

internal sealed class TargetPpiJsonConverter : JsonConverter<TargetPpiJson>
{
    public override TargetPpiJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new TargetPpiJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, TargetPpiJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>Removes the images that nothing uses (FR-IMG-665).</summary>
public sealed record RemoveUnusedImagesOperation() : DeckOperation("removeUnusedImages");

internal sealed class FocalPointJsonConverter : JsonConverter<FocalPointJson>
{
    public override FocalPointJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new FocalPointJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, FocalPointJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

internal sealed class AspectRatioJsonConverter : JsonConverter<AspectRatioJson>
{
    public override AspectRatioJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new AspectRatioJson(JsonElement.ParseValue(ref reader));
    }

    public override void Write(Utf8JsonWriter writer, AspectRatioJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

internal sealed class CropModeConverter() : JsonStringEnumConverter<CropMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ScalePictureResetConverter() : JsonStringEnumConverter<ScalePictureReset>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class PictureFitConverter() : JsonStringEnumConverter<PictureFit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ReplaceImageFitConverter() : JsonStringEnumConverter<ReplaceImageFit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class ImageOrientationModeConverter : JsonStringEnumConverter<ImageOrientationMode>
{
    public ImageOrientationModeConverter()
        : base(OrientationNames.Instance, allowIntegerValues: false)
    {
    }

    // The names of spec 14 section 12.3.
    private sealed class OrientationNames : JsonNamingPolicy
    {
        public static OrientationNames Instance { get; } = new();

        public override string ConvertName(string name)
        {
            return name == nameof(ImageOrientationMode.ReencodePixels) ? "reencode" : CamelCase.ConvertName(name);
        }
    }
}
