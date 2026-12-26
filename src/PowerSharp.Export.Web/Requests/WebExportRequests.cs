// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Web.Requests;

/// <summary>
/// The member <c>html</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="HtmlExportOptions"/> can do except hooks and policies, which are code. Its schema is
/// published as <c>html-export-request</c>. A member that is <see langword="null"/> or missing keeps the default of the options.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record HtmlExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "html-export-request";

    /// <summary>Gets how the slides are divided into pages.</summary>
    public HtmlLayout? Layout { get; init; }

    /// <summary>Gets the pictures of the slides: the text <c>svg</c>, or an object with the member <c>bitmap</c> (<see cref="WebBitmapRequest"/>).</summary>
    public WebSlideImagesJson? SlideImages { get; init; }

    /// <summary>Gets where the pictures of the slides are.</summary>
    public HtmlSlideEmbedding? SlideEmbedding { get; init; }

    /// <summary>Gets whether the content of the slides is also structured HTML.</summary>
    public HtmlSemanticLayer? SemanticLayer { get; init; }

    /// <summary>Gets a value indicating whether slides scale to the window.</summary>
    public bool? Responsive { get; init; }

    /// <summary>Gets a value indicating whether titles are shown above the slides.</summary>
    public bool? ShowSlideTitles { get; init; }

    /// <summary>Gets a value indicating whether links to other sites open in a new tab.</summary>
    public bool? OpenExternalLinksInNewTab { get; init; }

    /// <summary>Gets the language, a BCP 47 tag.</summary>
    public string? Language { get; init; }

    /// <summary>Gets where the notes are. Without it the layout of the request decides.</summary>
    public HtmlSidePlacement? Notes { get; init; }

    /// <summary>Gets where the comments are. Without it the layout of the request decides.</summary>
    public HtmlSidePlacement? Comments { get; init; }

    /// <summary>Gets a value indicating whether comments without an author are written.</summary>
    public bool? CommentsWithoutAuthor { get; init; }

    /// <summary>Gets how fonts are carried.</summary>
    public WebFontsRequest? Fonts { get; init; }

    /// <summary>Gets how media are written.</summary>
    public WebMediaRequest? Media { get; init; }

    /// <summary>Gets how pictures are written.</summary>
    public WebImagesRequest? Images { get; init; }

    /// <summary>Gets a style sheet of at most 1 MiB, which the export sanitizes.</summary>
    public string? Css { get; init; }

    /// <summary>Gets templates by their keys that replace the built-in ones.</summary>
    public Dictionary<string, string>? Templates { get; init; }
}

/// <summary>The member <c>html5</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="Html5ExportOptions"/> can do. Its schema is published as <c>html5-export-request</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record Html5ExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "html5-export-request";

    /// <summary>Gets a value indicating whether slides come with their transitions.</summary>
    public bool? AnimateTransitions { get; init; }

    /// <summary>Gets a value indicating whether shapes move.</summary>
    public bool? AnimateShapes { get; init; }

    /// <summary>Gets whether everything is in the page or in files beside it.</summary>
    public HtmlResourceMode? Resources { get; init; }

    /// <summary>Gets what the player does.</summary>
    public Html5PlayerRequest? Player { get; init; }

    /// <summary>Gets whether the content of the slides is also structured HTML.</summary>
    public HtmlSemanticLayer? SemanticLayer { get; init; }

    /// <summary>Gets where the notes are. Without it the layout of the request decides.</summary>
    public HtmlSidePlacement? Notes { get; init; }

    /// <summary>Gets where the comments are. Without it the layout of the request decides.</summary>
    public HtmlSidePlacement? Comments { get; init; }

    /// <summary>Gets a value indicating whether comments without an author are written.</summary>
    public bool? CommentsWithoutAuthor { get; init; }

    /// <summary>Gets how fonts are carried.</summary>
    public WebFontsRequest? Fonts { get; init; }

    /// <summary>Gets how media are written. <see cref="Resources"/> decides where their files are.</summary>
    public WebMediaRequest? Media { get; init; }

    /// <summary>Gets how pictures are written.</summary>
    public WebImagesRequest? Images { get; init; }

    /// <summary>Gets templates by their keys that replace the built-in ones.</summary>
    public Dictionary<string, string>? Templates { get; init; }
}

/// <summary>The member <c>html5.player</c>; see <see cref="Html5PlayerOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record Html5PlayerRequest
{
    /// <summary>Gets a value indicating whether there are buttons.</summary>
    public bool? Controls { get; init; }

    /// <summary>Gets a value indicating whether keys move the show.</summary>
    public bool? Keyboard { get; init; }

    /// <summary>Gets a value indicating whether the address of the page has the place in the show.</summary>
    public bool? HashNavigation { get; init; }

    /// <summary>Gets a value indicating whether the show starts and goes on by itself.</summary>
    public bool? AutoPlay { get; init; }

    /// <summary>Gets a value indicating whether the first slide comes after the last.</summary>
    public bool? Loop { get; init; }

    /// <summary>Gets a value indicating whether viewers who ask for less motion see none.</summary>
    public bool? RespectReducedMotion { get; init; }

    /// <summary>Gets a value indicating whether the script is a file beside the page.</summary>
    public bool? ExternalScript { get; init; }
}

/// <summary>The value of the member <c>bitmap</c> of <c>slideImages</c> and <c>visualImages</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebBitmapRequest
{
    /// <summary>Gets the scale of the slide size, from 0.1 to 10.</summary>
    public float? Scale { get; init; }

    /// <summary>Gets the format: <c>png</c> or <c>jpeg</c>.</summary>
    public string? Format { get; init; }
}

/// <summary>The JSON of <c>slideImages</c> and <c>visualImages</c>, a text or an object: <see cref="WebRequestMapper"/> reads it, so that an error has its place.</summary>
/// <param name="Value">The JSON.</param>
[JsonConverter(typeof(WebSlideImagesJsonConverter))]
internal sealed record WebSlideImagesJson(JsonElement Value);

/// <summary>Keeps the JSON of a <see cref="WebSlideImagesJson"/>.</summary>
internal sealed class WebSlideImagesJsonConverter : JsonConverter<WebSlideImagesJson>
{
    /// <inheritdoc/>
    public override WebSlideImagesJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return new WebSlideImagesJson(JsonElement.ParseValue(ref reader));
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, WebSlideImagesJson value, JsonSerializerOptions options)
    {
        value.Value.WriteTo(writer);
    }
}

/// <summary>The object of <c>slideImages</c> and <c>visualImages</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebSlideImagesRequest
{
    /// <summary>Gets the options of PNG or JPEG pictures.</summary>
    public required WebBitmapRequest Bitmap { get; init; }
}

/// <summary>The members <c>html.fonts</c> and <c>html5.fonts</c>; see <see cref="HtmlFontOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebFontsRequest
{
    /// <summary>Gets the format of the fonts.</summary>
    public HtmlFontEmbedding? Embedding { get; init; }

    /// <summary>Gets the families that are not carried, at most 64.</summary>
    public IReadOnlyList<string>? ExcludedFamilies { get; init; }

    /// <summary>Gets a value indicating whether fonts have only the characters that are used.</summary>
    public bool? Subset { get; init; }
}

/// <summary>The members <c>html.media</c> and <c>html5.media</c>; see <see cref="HtmlMediaOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebMediaRequest
{
    /// <summary>Gets what is written for a video or a sound.</summary>
    public HtmlMediaMode? Mode { get; init; }

    /// <summary>Gets whether media are files or part of the page. HTML5 has its member <c>resources</c> for this.</summary>
    public HtmlResourceMode? Files { get; init; }

    /// <summary>Gets the size above which media are always files, from 0 to 2,147,483,648 bytes.</summary>
    public long? MaxEmbeddedBytes { get; init; }

    /// <summary>Gets the absolute base of the URLs of media.</summary>
    public string? BaseUri { get; init; }

    /// <summary>Gets a value indicating whether captions are written.</summary>
    public bool? Captions { get; init; }
}

/// <summary>The members <c>html.images</c> and <c>html5.images</c>; see <see cref="HtmlImageOptions"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebImagesRequest
{
    /// <summary>Gets the quality of JPEG pictures, from 1 to 100.</summary>
    public int? JpegQuality { get; init; }

    /// <summary>Gets the resolution above which pictures are reduced, from 36 to 2400 dots per inch. An explicit <c>null</c> in the JSON means no reduction.</summary>
    public float? SufficientResolution { get; init; }

    /// <summary>Gets a value indicating whether the hidden parts of cropped pictures are left out.</summary>
    public bool? DeleteCroppedAreas { get; init; }
}

/// <summary>The member <c>markdown</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="MarkdownExportOptions"/> can do. Its schema is published as <c>markdown-export-request</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record MarkdownExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "markdown-export-request";

    /// <summary>Gets the dialect.</summary>
    public MarkdownFlavor? Flavor { get; init; }

    /// <summary>Gets for whom the file is.</summary>
    public MarkdownProfile? Profile { get; init; }

    /// <summary>Gets what the file holds.</summary>
    public MarkdownExportType? ExportType { get; init; }

    /// <summary>Gets the path of the Markdown file in a ZIP file. A target that is the Markdown file itself has its own name.</summary>
    public string? FileName { get; init; }

    /// <summary>Gets the folder of the pictures, relative to the Markdown file.</summary>
    public string? ImagesFolder { get; init; }

    /// <summary>Gets what is put before the path of every picture.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>Gets the line ending: <c>crlf</c>, <c>lf</c> or <c>cr</c>.</summary>
    public string? NewLine { get; init; }

    /// <summary>Gets how runs of spaces are written.</summary>
    public RepeatedSpaceHandling? RepeatedSpaces { get; init; }

    /// <summary>Gets a value indicating whether empty lines are left out.</summary>
    public bool? RemoveEmptyLines { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are written, as with the member <c>includeHidden</c> of the request.</summary>
    public bool? IncludeHiddenSlides { get; init; }

    /// <summary>Gets a value indicating whether notes are written.</summary>
    public bool? IncludeNotes { get; init; }

    /// <summary>Gets a value indicating whether comments are written.</summary>
    public bool? IncludeComments { get; init; }

    /// <summary>Gets a value indicating whether each slide has a line with its number.</summary>
    public bool? ShowSlideNumbers { get; init; }

    /// <summary>Gets a value indicating whether the refs of slides and shapes are written.</summary>
    public bool? IncludeRefs { get; init; }

    /// <summary>Gets the format of the line with the number, at most 64 characters.</summary>
    public string? SlideNumberFormat { get; init; }

    /// <summary>Gets the pictures of the slides of a visual export: the text <c>svg</c>, or an object with the member <c>bitmap</c> (<see cref="WebBitmapRequest"/>).</summary>
    public WebSlideImagesJson? VisualImages { get; init; }
}

/// <summary>The member <c>xaml</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="XamlExportOptions"/> can do. Its schema is published as <c>xaml-export-request</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record XamlExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "xaml-export-request";

    /// <summary>Gets a value indicating whether hidden slides are written, as with the member <c>includeHidden</c> of the request.</summary>
    public bool? IncludeHiddenSlides { get; init; }

    /// <summary>Gets how text is written.</summary>
    public XamlTextMode? Text { get; init; }

    /// <summary>Gets the names of the pages; <c>{0}</c> is the number of the slide.</summary>
    public string? FileNamePattern { get; init; }
}

/// <summary>The size of a frame in pixels.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record WebFrameSizeRequest
{
    /// <summary>Gets the width, from 16 to 4096.</summary>
    public required int Width { get; init; }

    /// <summary>Gets the height, from 16 to 4096.</summary>
    public required int Height { get; init; }
}

/// <summary>The member <c>gif</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="GifExportOptions"/> can do. Its schema is published as <c>gif-export-request</c>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record GifExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "gif-export-request";

    /// <summary>Gets the size of the frames; <see langword="null"/> for that of the slides.</summary>
    public WebFrameSizeRequest? FrameSize { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are shown, as with the member <c>includeHidden</c> of the request.</summary>
    public bool? IncludeHiddenSlides { get; init; }

    /// <summary>Gets a value indicating whether shapes are animated.</summary>
    public bool? AnimateShapes { get; init; }

    /// <summary>Gets a value indicating whether a frame has only what changes.</summary>
    public bool? OptimizeFrames { get; init; }

    /// <summary>Gets the frames per second while something moves, from 1 to 50.</summary>
    public int? TransitionFramesPerSecond { get; init; }

    /// <summary>Gets how long a slide without a time of its own is shown, from 1 to 600,000 milliseconds.</summary>
    public int? DefaultSlideDurationMs { get; init; }

    /// <summary>Gets how long a slide rests after a click step, from 1 to 600,000 milliseconds.</summary>
    public int? ClickStepDurationMs { get; init; }

    /// <summary>Gets how many times the show plays, from 0, which is forever, to 65,535.</summary>
    public int? LoopCount { get; init; }

    /// <summary>Gets which colors the frames share.</summary>
    public GifPalette? Palette { get; init; }

    /// <summary>Gets how colors that are not in the palette are shown.</summary>
    public GifDither? Dither { get; init; }
}

/// <summary>
/// The member <c>frames</c> of an export request (spec 30 section 12.1, FR-WEB-340): what <see cref="PowerSharp.Rendering.Animation.FrameGenerationOptions"/> can do. Its schema is published as
/// <c>frames-export-request</c>.
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record FramesExportRequest
{
    /// <summary>The name of the published schema.</summary>
    internal const string SchemaName = "frames-export-request";

    /// <summary>Gets the frames per second, from 1 to 120.</summary>
    public double? FramesPerSecond { get; init; }

    /// <summary>Gets the size of the frames; <see langword="null"/> for that of the slides.</summary>
    public WebFrameSizeRequest? FrameSize { get; init; }

    /// <summary>Gets a value indicating whether transitions are shown.</summary>
    public bool? IncludeTransitions { get; init; }

    /// <summary>Gets a value indicating whether shapes are animated.</summary>
    public bool? AnimateShapes { get; init; }

    /// <summary>Gets a value indicating whether hidden slides are shown, as with the member <c>includeHidden</c> of the request.</summary>
    public bool? IncludeHiddenSlides { get; init; }

    /// <summary>Gets a value indicating whether movements become fades.</summary>
    public bool? ReducedMotion { get; init; }

    /// <summary>Gets how long a slide without a time of its own is shown, from 1 to 600,000 milliseconds.</summary>
    public int? DefaultSlideDurationMs { get; init; }

    /// <summary>Gets the time after a click step, from 1 to 600,000 milliseconds.</summary>
    public int? ClickStepDurationMs { get; init; }

    /// <summary>Gets the most frames, from 1 to 1,000,000.</summary>
    public int? MaxFrames { get; init; }
}

/// <summary>The source-generated metadata of the requests of the web formats.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters = [
        typeof(ExportRequestJson.Names<HtmlLayout>), typeof(ExportRequestJson.Names<HtmlSlideEmbedding>), typeof(ExportRequestJson.Names<HtmlSemanticLayer>), typeof(ExportRequestJson.Names<HtmlSidePlacement>),
        typeof(ExportRequestJson.Names<HtmlFontEmbedding>), typeof(ExportRequestJson.Names<HtmlMediaMode>), typeof(ExportRequestJson.Names<HtmlResourceMode>), typeof(ExportRequestJson.Names<MarkdownFlavor>),
        typeof(ExportRequestJson.Names<MarkdownProfile>), typeof(ExportRequestJson.Names<MarkdownExportType>), typeof(ExportRequestJson.Names<RepeatedSpaceHandling>), typeof(ExportRequestJson.Names<XamlTextMode>),
        typeof(ExportRequestJson.Names<GifPalette>), typeof(ExportRequestJson.Names<GifDither>),
    ])]
[JsonSerializable(typeof(HtmlExportRequest))]
[JsonSerializable(typeof(Html5ExportRequest))]
[JsonSerializable(typeof(WebSlideImagesRequest))]
[JsonSerializable(typeof(MarkdownExportRequest))]
[JsonSerializable(typeof(XamlExportRequest))]
[JsonSerializable(typeof(GifExportRequest))]
[JsonSerializable(typeof(FramesExportRequest))]
internal sealed partial class WebExportRequestJsonContext : JsonSerializerContext;
