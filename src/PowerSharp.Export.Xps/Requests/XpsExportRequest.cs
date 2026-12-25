// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Xps.Requests;

/// <summary>
/// The member <c>xps</c> of an export request (spec 28 section 12.1, FR-XPS-110): everything that <see cref="XpsExportOptions"/> can do. Its schema is published as
/// <c>xps-export-request</c>. A member that is <see langword="null"/> or missing keeps the default of the options.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record XpsExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "xps-export-request";

    /// <summary>Gets the variant: <c>xps</c> or <c>oxps</c>.</summary>
    public string? Variant { get; init; }

    /// <summary>Gets how fonts are written.</summary>
    public XpsFontsRequest? Fonts { get; init; }

    /// <summary>Gets how pictures are written.</summary>
    public XpsImagesRequest? Images { get; init; }

    /// <summary>Gets a value indicating whether the document has an outline.</summary>
    public bool? DocumentOutline { get; init; }

    /// <summary>Gets the thumbnail. An explicit <c>null</c> in the JSON means none.</summary>
    public XpsThumbnailRequest? Thumbnail { get; init; }

    /// <summary>Gets a value indicating whether the properties of the presentation are written.</summary>
    public bool? CoreProperties { get; init; }

    /// <summary>Gets a value indicating whether what several pages show is written once.</summary>
    public bool? ReuseSharedContent { get; init; }

    /// <summary>Gets the compression: <c>fastest</c>, <c>optimal</c> or <c>smallest</c>.</summary>
    public string? ZipCompression { get; init; }
}

/// <summary>The member <c>xps.fonts</c>; see <see cref="XpsFontOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record XpsFontsRequest
{
    /// <summary>Gets whether a font is written whole or with the used characters.</summary>
    public XpsFontEmbedding? Embedding { get; init; }

    /// <summary>Gets a value indicating whether fonts are obfuscated.</summary>
    public bool? Obfuscate { get; init; }

    /// <summary>Gets what happens to text in a font that may not be embedded.</summary>
    public RestrictedFontHandling? Restricted { get; init; }

    /// <summary>Gets how a bold style that a font lacks is made.</summary>
    public XpsSyntheticBold? SyntheticBold { get; init; }
}

/// <summary>The member <c>xps.images</c>; see <see cref="XpsImageOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record XpsImagesRequest
{
    /// <summary>Gets the quality of JPEG images, from 1 to 100.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets a value indicating whether JPEG images are kept as they are.</summary>
    public bool? PassThroughJpeg { get; init; }

    /// <summary>Gets the resolution above which pictures are reduced, from 36 to 2400 dots per inch. An explicit <c>null</c> in the JSON means no reduction.</summary>
    public float? SufficientResolution { get; init; }

    /// <summary>Gets a value indicating whether metafiles become PNG images.</summary>
    public bool? MetafilesAsPng { get; init; }

    /// <summary>Gets the resolution of metafiles that become images, from 72 to 1200 dots per inch.</summary>
    public float? MetafileRasterDpi { get; init; }

    /// <summary>Gets the resolution of effects that become images, from 72 to 1200 dots per inch.</summary>
    public float? RasterIslandDpi { get; init; }
}

/// <summary>The member <c>xps.thumbnail</c>; see <see cref="XpsThumbnailOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record XpsThumbnailRequest
{
    /// <summary>Gets the longest edge in pixels, from 32 to 1024.</summary>
    public int? MaxLongEdge { get; init; }

    /// <summary>Gets the format.</summary>
    public ThumbnailFormat? Format { get; init; }
}

/// <summary>The source-generated metadata of <see cref="XpsExportRequest"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters =
    [
        typeof(ExportRequestJson.Names<XpsFontEmbedding>), typeof(ExportRequestJson.Names<RestrictedFontHandling>), typeof(ExportRequestJson.Names<XpsSyntheticBold>),
        typeof(ExportRequestJson.Names<ThumbnailFormat>),
    ])]
[JsonSerializable(typeof(XpsExportRequest))]
internal sealed partial class XpsExportRequestJsonContext : JsonSerializerContext;
