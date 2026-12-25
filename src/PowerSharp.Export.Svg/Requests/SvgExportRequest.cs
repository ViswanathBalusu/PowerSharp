// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace PowerSharp.Export.Svg.Requests;

/// <summary>
/// The member <c>svg</c> of an export request (spec 29 section 12.1, FR-SVG-150): everything that <see cref="SvgExportOptions"/> and <see cref="SvgDeckOptions"/> can do except callbacks
/// and event handlers, which are code. Its schema is published as <c>svg-export-request</c>. A member that is <see langword="null"/> or missing keeps the value of the preset.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SvgExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "svg-export-request";

    /// <summary>Gets the preset that the other members change: <c>default</c>, <c>simple</c> or <c>wysiwyg</c>.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets the profile: <c>svg1.1</c> or <c>svg2</c>.</summary>
    public string? Profile { get; init; }

    /// <summary>Gets how text is written: <c>text</c> or <c>outlines</c>.</summary>
    public string? Text { get; init; }

    /// <summary>Gets where fonts come from: <c>embedWoff2</c>, <c>embedWoff</c>, <c>link</c> or <c>system</c>.</summary>
    public string? Fonts { get; init; }

    /// <summary>Gets what happens to effects: <c>filters</c>, <c>raster</c> or <c>drop</c>.</summary>
    public string? Effects { get; init; }

    /// <summary>Gets where pictures are: <c>dataUri</c> or <c>external</c>.</summary>
    public string? Images { get; init; }

    /// <summary>Gets the size of the root element.</summary>
    public SvgSizeRequest? Size { get; init; }

    /// <summary>Gets a value indicating whether the root fills its container.</summary>
    public bool? Responsive { get; init; }

    /// <summary>Gets a value indicating whether titles, roles and labels are written.</summary>
    public bool? Accessibility { get; init; }

    /// <summary>Gets a value indicating whether the cropped areas of pictures are removed.</summary>
    public bool? DeleteCroppedAreas { get; init; }

    /// <summary>Gets a value indicating whether rectangle gradients are drawn as wedges.</summary>
    public bool? SplitRectGradients { get; init; }

    /// <summary>Gets a value indicating whether metafiles become PNG images.</summary>
    public bool? MetafilesAsImages { get; init; }

    /// <summary>Gets the quality of JPEG images, from 1 to 100.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets the resolution above which pictures are reduced, from 36 to 2400 dots per inch. An explicit <c>null</c> in the JSON means no reduction.</summary>
    public float? SufficientResolution { get; init; }

    /// <summary>Gets the resolution of metafiles that become images, from 72 to 1200 dots per inch.</summary>
    public float? MetafileRasterDpi { get; init; }

    /// <summary>Gets the resolution of effects that become images, from 72 to 1200 dots per inch.</summary>
    public float? RasterIslandDpi { get; init; }

    /// <summary>Gets the prefix of every ID.</summary>
    public string? IdPrefix { get; init; }

    /// <summary>Gets the number of fractional digits of coordinates, from 0 to 6.</summary>
    public int? CoordinateDecimals { get; init; }

    /// <summary>Gets the names of the files; <c>{0}</c> is the number of the slide.</summary>
    public string? FileNamePattern { get; init; }

    /// <summary>Gets a value indicating whether a picture or font of several slides is one file.</summary>
    public bool? SharedResources { get; init; }

    /// <summary>Gets how a shape of <see cref="Shapes"/> is written.</summary>
    public ShapeExportRequest? ShapeExport { get; init; }

    /// <summary>Gets the refs of shapes that are exported in place of the slides, one file for each.</summary>
    public IReadOnlyList<string>? Shapes { get; init; }

    /// <summary>Gets the attributes of single shapes.</summary>
    public IReadOnlyList<SvgShapeAttributesRequest>? ShapeAttributes { get; init; }
}

/// <summary>The member <c>svg.size</c>; see <see cref="SvgSizing"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SvgSizeRequest
{
    /// <summary>Gets the unit: <c>in</c>, <c>cm</c>, <c>mm</c>, <c>pt</c>, <c>pc</c>, <c>em</c>, <c>ex</c>, <c>px</c> or <c>%</c>.</summary>
    public string? Unit { get; init; }

    /// <summary>Gets the size of one <c>em</c> in points, from 1 to 144.</summary>
    public float? EmSizePoints { get; init; }

    /// <summary>Gets the pixels of one inch, from 24 to 1200.</summary>
    public float? PixelsPerInch { get; init; }
}

/// <summary>The members <c>svg.shapeExport</c> and <c>emf.shapeExport</c>; see <see cref="SvgShapeExportOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ShapeExportRequest
{
    /// <summary>Gets a value indicating whether the page is the frame of the shape and not what is drawn.</summary>
    public bool? UseFrameSize { get; init; }

    /// <summary>Gets a value indicating whether the shape keeps its rotation.</summary>
    public bool? UseFrameRotation { get; init; }
}

/// <summary>An item of <c>svg.shapeAttributes</c>: what the callback of the typed API sets for one shape, without event handlers (FR-SVG-152, FR-SVG-153).</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record SvgShapeAttributesRequest
{
    /// <summary>Gets the ref of the shape.</summary>
    public required string Ref { get; init; }

    /// <summary>Gets the ID.</summary>
    public string? Id { get; init; }

    /// <summary>Gets the class tokens.</summary>
    public IReadOnlyList<string>? Classes { get; init; }

    /// <summary>Gets the values of <c>data-*</c> attributes by their names without <c>data-</c>.</summary>
    public IReadOnlyDictionary<string, string>? Data { get; init; }

    /// <summary>Gets the label for assistive technology.</summary>
    public string? AriaLabel { get; init; }
}
