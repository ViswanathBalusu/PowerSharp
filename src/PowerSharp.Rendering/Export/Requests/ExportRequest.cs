// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Rendering.Export.Requests;

/// <summary>
/// The <c>exportPresentation</c> request that every format shares (spec 27 section 12.2, FR-PDF-481). It is data only: <c>ExportOperations</c> of the package
/// <c>PowerSharp.Conversion</c> checks and runs it. Its schema is published as <c>export-request</c>.
/// </summary>
/// <remarks>A member that is <see langword="null"/> or missing keeps its default. A member that does not exist is refused.</remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "export-request";

    /// <summary>Gets the format: <c>pdf</c>, <c>xps</c>, <c>svg</c>, <c>emf</c>, <c>png</c>, <c>jpeg</c>, <c>tiff</c>, <c>gif</c>, <c>html</c>, <c>html5</c>, <c>markdown</c>, <c>xaml</c> or <c>frames</c>.</summary>
    public required string Format { get; init; }

    /// <summary>Gets the slides: an array of refs such as <c>slide:256</c>, or a text of positions such as <c>1-3,5</c>. All slides when it is missing.</summary>
    public JsonElement? Slides { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are written.</summary>
    public bool? IncludeHidden { get; init; }

    /// <summary>Gets what is on a page.</summary>
    public ExportLayoutRequest? Layout { get; init; }

    /// <summary>Gets a value indicating whether each slide has a thin frame.</summary>
    public bool? SlideFrame { get; init; }

    /// <summary>Gets what charts have beyond what PowerPoint draws. Every format that draws charts has it; the data table is for tagged PDF.</summary>
    public VisionChartOptions? Charts { get; init; }

    /// <summary>Gets where the file goes. Only a dry run can be without it.</summary>
    public ExportOutputRequest? Output { get; init; }

    /// <summary>Gets the version that the presentation must have (<c>PSA3801</c>), from an earlier read.</summary>
    public long? IfMatchVersion { get; init; }

    /// <summary>Gets a value indicating whether the request is only checked: nothing is drawn or written.</summary>
    public bool? DryRun { get; init; }

    /// <summary>Gets the parameters of the format <c>pdf</c>, whose schema is <c>pdf-export-request</c>.</summary>
    public JsonElement? Pdf { get; init; }

    /// <summary>Gets the parameters of the format <c>xps</c>, whose schema is <c>xps-export-request</c>.</summary>
    public JsonElement? Xps { get; init; }

    /// <summary>Gets the parameters of the format <c>svg</c>, whose schema is <c>svg-export-request</c>.</summary>
    public JsonElement? Svg { get; init; }

    /// <summary>Gets the parameters of the format <c>emf</c>, whose schema is <c>emf-export-request</c>.</summary>
    public JsonElement? Emf { get; init; }

    /// <summary>Gets the parameters of the format <c>png</c>, whose schema is <c>raster-options</c>.</summary>
    public JsonElement? Png { get; init; }

    /// <summary>Gets the parameters of the format <c>jpeg</c>, whose schema is <c>raster-options</c>.</summary>
    public JsonElement? Jpeg { get; init; }

    /// <summary>Gets the parameters of the format <c>tiff</c>, whose schema is <c>tiff-options</c>.</summary>
    public JsonElement? Tiff { get; init; }

    /// <summary>Gets the parameters of the format <c>gif</c>, whose schema is <c>gif-export-request</c>.</summary>
    public JsonElement? Gif { get; init; }

    /// <summary>Gets the parameters of the format <c>html</c>, whose schema is <c>html-export-request</c>.</summary>
    public JsonElement? Html { get; init; }

    /// <summary>Gets the parameters of the format <c>html5</c>, whose schema is <c>html5-export-request</c>.</summary>
    public JsonElement? Html5 { get; init; }

    /// <summary>Gets the parameters of the format <c>markdown</c>, whose schema is <c>markdown-export-request</c>.</summary>
    public JsonElement? Markdown { get; init; }

    /// <summary>Gets the parameters of the format <c>xaml</c>, whose schema is <c>xaml-export-request</c>.</summary>
    public JsonElement? Xaml { get; init; }

    /// <summary>Gets the parameters of the format <c>frames</c>, whose schema is <c>frames-export-request</c>.</summary>
    public JsonElement? Frames { get; init; }

    /// <summary>Gets the parameters of every format by the name of the format, which is also the name of the member; <see langword="null"/> for those that the request does not have.</summary>
    internal IReadOnlyList<(string Format, JsonElement? Options)> FormatOptions =>
    [
        ("pdf", Pdf), ("xps", Xps), ("svg", Svg), ("emf", Emf), ("png", Png), ("jpeg", Jpeg), ("tiff", Tiff), ("gif", Gif), ("html", Html), ("html5", Html5), ("markdown", Markdown), ("xaml", Xaml),
        ("frames", Frames),
    ];
}

/// <summary>Where an export goes.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ExportOutputRequest
{
    /// <summary>Gets the target, such as a file name. The host decides what it means and whether it is allowed.</summary>
    public required string Target { get; init; }

    /// <summary>Gets a value indicating whether something that exists is replaced.</summary>
    public bool? Overwrite { get; init; }
}
