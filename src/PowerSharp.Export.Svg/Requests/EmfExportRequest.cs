// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Svg.Requests;

/// <summary>
/// The member <c>emf</c> of an export request (spec 29 section 12.1, FR-SVG-154): everything that <see cref="EmfExportOptions"/> and <see cref="EmfDeckOptions"/> can do. Its schema is
/// published as <c>emf-export-request</c>. A member that is <see langword="null"/> or missing keeps the default of the options.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record EmfExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "emf-export-request";

    /// <summary>Gets which records are written.</summary>
    public EmfMode? Mode { get; init; }

    /// <summary>Gets how text is written.</summary>
    public EmfTextMode? Text { get; init; }

    /// <summary>Gets the resolution of the reference device, from 72 to 600 pixels per inch.</summary>
    public float? ReferenceDpi { get; init; }

    /// <summary>Gets the resolution of effects that become images, from 72 to 1200 dots per inch.</summary>
    public float? RasterIslandDpi { get; init; }

    /// <summary>Gets the compression of pictures.</summary>
    public EmfImageCompression? Images { get; init; }

    /// <summary>Gets the quality of JPEG images, from 1 to 100.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets the resolution above which pictures are reduced, from 36 to 2400 dots per inch. An explicit <c>null</c> in the JSON means no reduction.</summary>
    public float? SufficientResolution { get; init; }

    /// <summary>Gets the title in the file, at most 256 characters.</summary>
    public string? Description { get; init; }

    /// <summary>Gets the names of the files; <c>{0}</c> is the number of the slide.</summary>
    public string? FileNamePattern { get; init; }

    /// <summary>Gets how a shape of <see cref="Shapes"/> is written.</summary>
    public ShapeExportRequest? ShapeExport { get; init; }

    /// <summary>Gets the refs of shapes that are exported in place of the slides, one file for each.</summary>
    public IReadOnlyList<string>? Shapes { get; init; }
}

/// <summary>The source-generated metadata of <see cref="SvgExportRequest"/> and <see cref="EmfExportRequest"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [typeof(ExportRequestJson.Names<EmfMode>), typeof(ExportRequestJson.Names<EmfTextMode>), typeof(ExportRequestJson.Names<EmfImageCompression>)])]
[JsonSerializable(typeof(SvgExportRequest))]
[JsonSerializable(typeof(EmfExportRequest))]
internal sealed partial class SvgExportRequestJsonContext : JsonSerializerContext;
