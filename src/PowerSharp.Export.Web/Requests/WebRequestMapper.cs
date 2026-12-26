// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Web.Html;
using PowerSharp.Export.Web.Templating;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;

namespace PowerSharp.Export.Web.Requests;

/// <summary>
/// Makes the options of the web formats from the members <c>html</c>, <c>html5</c>, <c>markdown</c>, <c>xaml</c>, <c>gif</c> and <c>frames</c> of an export request (spec 30 section 12.1,
/// FR-WEB-340). Every error has the JSON Pointer of the member from the start of the request.
/// </summary>
internal static class WebRequestMapper
{
    private const string TemplateError = "PSA3001";
    private const int MaxTemplates = 64;
    private const int MaxTemplateBytes = 256 * 1024;
    private const int MaxFamilies = 64;
    private const int MaxFamilyLength = 256;
    private const int MaxPathLength = 256;
    private const int MaxUrlLength = 2048;
    private const int MinFrameSide = 16;
    private const int MaxFrameSide = 4096;
    private const int MaxMilliseconds = 600_000;

    private static readonly (string Name, RasterFormat Value)[] s_bitmaps = [("png", RasterFormat.Png), ("jpeg", RasterFormat.Jpeg)];
    private static readonly (string Name, MarkdownNewLine Value)[] s_newLines = [("crlf", MarkdownNewLine.CrLf), ("lf", MarkdownNewLine.Lf), ("cr", MarkdownNewLine.Cr)];

    /// <summary>Reads the member <c>html</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="notes">Where notes and comments are when the member does not say it.</param>
    /// <param name="needsFiles">Whether the request asks for files beside the page or for several pages, so that one stream cannot take them.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static HtmlExportOptions MapHtml(JsonElement? json, HtmlNotesOptions notes, out bool needsFiles, ICollection<OpError> errors)
    {
        needsFiles = false;
        var defaults = new HtmlExportOptions { Notes = notes };
        if (Read(json, WebExportRequestJsonContext.Default.HtmlExportRequest, "/html", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        needsFiles = read.Layout == HtmlLayout.SlidePerFile || read.SlideEmbedding == HtmlSlideEmbedding.External || read.Fonts?.Embedding == HtmlFontEmbedding.Link || read.Media?.Files == HtmlResourceMode.Link;
        check.Text(read.Css ?? string.Empty, WebOptionsValidation.MaxCssBytes, "/html/css", "at most 1 MiB of UTF-8");

        if (!IsValid(static value => WebOptionsValidation.RequireLanguage(value, nameof(HtmlExportOptions.Language)), read.Language))
        {
            check.Refuse("/html/language", "The value is not a language tag of BCP 47.", ["en-US"]);
        }

        return defaults with
        {
            Layout = read.Layout ?? defaults.Layout,
            SlideImages = Images(read.SlideImages, defaults.SlideImages, "/html/slideImages", check, errors),
            SlideEmbedding = read.SlideEmbedding ?? defaults.SlideEmbedding,
            SemanticLayer = read.SemanticLayer ?? defaults.SemanticLayer,
            Responsive = read.Responsive ?? defaults.Responsive,
            ShowSlideTitles = read.ShowSlideTitles ?? defaults.ShowSlideTitles,
            OpenExternalLinksInNewTab = read.OpenExternalLinksInNewTab ?? defaults.OpenExternalLinksInNewTab,
            Language = read.Language ?? defaults.Language,
            Notes = new HtmlNotesOptions(read.Notes ?? notes.Notes, read.Comments ?? notes.Comments, read.CommentsWithoutAuthor ?? notes.CommentsWithoutAuthor),
            Fonts = Fonts(read.Fonts, "/html/fonts", check),
            Media = Media(read.Media, "/html/media", check),
            Images = Pictures(json, read.Images, "/html/images", check),
            Css = read.Css,
            Templates = Templates(read.Templates, defaults.Templates, static (set, key, text) => set.With(key, text), "/html/templates", check, errors),
        };
    }

    /// <summary>Reads the member <c>html5</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="notes">Where notes and comments are when the member does not say it.</param>
    /// <param name="needsFiles">Whether the request asks for files beside the page, so that one stream cannot take them.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static Html5ExportOptions MapHtml5(JsonElement? json, HtmlNotesOptions notes, out bool needsFiles, ICollection<OpError> errors)
    {
        needsFiles = false;
        var defaults = new Html5ExportOptions { Notes = notes };
        if (Read(json, WebExportRequestJsonContext.Default.Html5ExportRequest, "/html5", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        needsFiles = read.Resources == HtmlResourceMode.Link || read.Player?.ExternalScript == true || read.Fonts?.Embedding == HtmlFontEmbedding.Link;
        if (read.Media?.Files is not null)
        {
            check.Refuse("/html5/media/files", "The member resources says for all files of the page where they are.", ["resources"]);
        }

        Html5PlayerOptions player = defaults.Player;
        return defaults with
        {
            AnimateTransitions = read.AnimateTransitions ?? defaults.AnimateTransitions,
            AnimateShapes = read.AnimateShapes ?? defaults.AnimateShapes,
            Resources = read.Resources ?? defaults.Resources,
            Player = new Html5PlayerOptions
            {
                Controls = read.Player?.Controls ?? player.Controls,
                Keyboard = read.Player?.Keyboard ?? player.Keyboard,
                HashNavigation = read.Player?.HashNavigation ?? player.HashNavigation,
                AutoPlay = read.Player?.AutoPlay ?? player.AutoPlay,
                Loop = read.Player?.Loop ?? player.Loop,
                RespectReducedMotion = read.Player?.RespectReducedMotion ?? player.RespectReducedMotion,
                ExternalScript = read.Player?.ExternalScript ?? player.ExternalScript,
            },
            SemanticLayer = read.SemanticLayer ?? defaults.SemanticLayer,
            Notes = new HtmlNotesOptions(read.Notes ?? notes.Notes, read.Comments ?? notes.Comments, read.CommentsWithoutAuthor ?? notes.CommentsWithoutAuthor),
            Fonts = Fonts(read.Fonts, "/html5/fonts", check),
            Media = Media(read.Media, "/html5/media", check),
            Images = Pictures(json, read.Images, "/html5/images", check),
            Templates = Templates(read.Templates, defaults.Templates, static (set, key, text) => set.With(key, text), "/html5/templates", check, errors),
        };
    }

    /// <summary>Reads the member <c>markdown</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static MarkdownExportOptions MapMarkdown(JsonElement? json, ICollection<OpError> errors)
    {
        var defaults = new MarkdownExportOptions();
        if (Read(json, WebExportRequestJsonContext.Default.MarkdownExportRequest, "/markdown", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        check.Text(read.BaseUrl, MaxUrlLength, "/markdown/baseUrl");
        if (read.SlideNumberFormat?.Length > WebOptionsValidation.MaxSlideNumberFormatLength)
        {
            check.Text(read.SlideNumberFormat, WebOptionsValidation.MaxSlideNumberFormatLength, "/markdown/slideNumberFormat");
        }
        else if (read.SlideNumberFormat is not null && !IsValid(static value => WebOptionsValidation.RequireSlideNumberFormat(value, nameof(MarkdownExportOptions.SlideNumberFormat)), read.SlideNumberFormat))
        {
            check.Refuse("/markdown/slideNumberFormat", "The format has {0} for the number and {1} for the count, each at most once, and {{ and }} for braces.", [defaults.SlideNumberFormat]);
        }

        return defaults with
        {
            Flavor = read.Flavor ?? defaults.Flavor,
            Profile = read.Profile ?? defaults.Profile,
            ExportType = read.ExportType ?? defaults.ExportType,
            FileName = Path(read.FileName, defaults.FileName, "/markdown/fileName", check),
            ImagesFolder = Path(read.ImagesFolder, defaults.ImagesFolder, "/markdown/imagesFolder", check),
            BaseUrl = read.BaseUrl ?? defaults.BaseUrl,
            NewLine = check.Choice(read.NewLine, s_newLines, defaults.NewLine, "/markdown/newLine"),
            RepeatedSpaces = read.RepeatedSpaces ?? defaults.RepeatedSpaces,
            RemoveEmptyLines = read.RemoveEmptyLines ?? defaults.RemoveEmptyLines,
            IncludeHiddenSlides = read.IncludeHiddenSlides ?? defaults.IncludeHiddenSlides,
            IncludeNotes = read.IncludeNotes ?? defaults.IncludeNotes,
            IncludeComments = read.IncludeComments ?? defaults.IncludeComments,
            ShowSlideNumbers = read.ShowSlideNumbers ?? defaults.ShowSlideNumbers,
            SlideNumberFormat = read.SlideNumberFormat ?? defaults.SlideNumberFormat,
            IncludeRefs = read.IncludeRefs ?? defaults.IncludeRefs,
            VisualImages = Images(read.VisualImages, defaults.VisualImages, "/markdown/visualImages", check, errors),
        };
    }

    /// <summary>Reads the member <c>xaml</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="hasPattern">Whether the request names the files; otherwise they have the names of the export.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static XamlExportOptions MapXaml(JsonElement? json, out bool hasPattern, ICollection<OpError> errors)
    {
        var defaults = new XamlExportOptions();
        hasPattern = false;
        if (Read(json, WebExportRequestJsonContext.Default.XamlExportRequest, "/xaml", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        XamlExportOptions options = defaults with { IncludeHiddenSlides = read.IncludeHiddenSlides ?? defaults.IncludeHiddenSlides, Text = read.Text ?? defaults.Text };
        if (read.FileNamePattern is not { } pattern)
        {
            return options;
        }

        hasPattern = true;
        if (pattern.Length > MaxPathLength)
        {
            check.Text(pattern, MaxPathLength, "/xaml/fileNamePattern");
        }
        else if (!pattern.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase) || !IsValid(static value => (new XamlExportOptions { FileNamePattern = value! }).Validate(), pattern))
        {
            check.Refuse("/xaml/fileNamePattern", "The names have {0}, the number of the slide, end in .xaml and are relative paths.", [defaults.FileNamePattern]);
        }

        return options with { FileNamePattern = pattern };
    }

    /// <summary>Reads the member <c>gif</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static GifExportOptions MapGif(JsonElement? json, ICollection<OpError> errors)
    {
        var defaults = new GifExportOptions();
        if (Read(json, WebExportRequestJsonContext.Default.GifExportRequest, "/gif", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        check.Range(read.TransitionFramesPerSecond, WebOptionsValidation.MinGifTransitionRate, WebOptionsValidation.MaxGifTransitionRate, "/gif/transitionFramesPerSecond");
        check.Range(read.LoopCount, 0, ushort.MaxValue, "/gif/loopCount");
        return defaults with
        {
            FrameSize = Size(read.FrameSize, "/gif/frameSize", check),
            IncludeHiddenSlides = read.IncludeHiddenSlides ?? defaults.IncludeHiddenSlides,
            AnimateShapes = read.AnimateShapes ?? defaults.AnimateShapes,
            OptimizeFrames = read.OptimizeFrames ?? defaults.OptimizeFrames,
            TransitionFramesPerSecond = read.TransitionFramesPerSecond ?? defaults.TransitionFramesPerSecond,
            DefaultSlideDuration = Time(read.DefaultSlideDurationMs, defaults.DefaultSlideDuration, "/gif/defaultSlideDurationMs", check),
            ClickStepDuration = Time(read.ClickStepDurationMs, defaults.ClickStepDuration, "/gif/clickStepDurationMs", check),
            LoopCount = read.LoopCount ?? defaults.LoopCount,
            Palette = read.Palette ?? defaults.Palette,
            Dither = read.Dither ?? defaults.Dither,
        };
    }

    /// <summary>Reads the member <c>frames</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="maxFrames">The most frames when the member does not say it.</param>
    /// <param name="errors">Gets the errors.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static FrameGenerationOptions MapFrames(JsonElement? json, int maxFrames, ICollection<OpError> errors)
    {
        var defaults = new FrameGenerationOptions { MaxFrames = maxFrames };
        if (Read(json, WebExportRequestJsonContext.Default.FramesExportRequest, "/frames", errors) is not { } read)
        {
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        check.Range(read.FramesPerSecond, WebOptionsValidation.MinFrameRate, WebOptionsValidation.MaxFrameRate, "/frames/framesPerSecond");
        check.Range(read.MaxFrames, WebOptionsValidation.MinMaxFrames, WebOptionsValidation.MaxMaxFrames, "/frames/maxFrames");
        return defaults with
        {
            FramesPerSecond = read.FramesPerSecond ?? defaults.FramesPerSecond,
            FrameSize = Size(read.FrameSize, "/frames/frameSize", check),
            IncludeTransitions = read.IncludeTransitions ?? defaults.IncludeTransitions,
            AnimateShapes = read.AnimateShapes ?? defaults.AnimateShapes,
            IncludeHiddenSlides = read.IncludeHiddenSlides ?? defaults.IncludeHiddenSlides,
            ReducedMotion = read.ReducedMotion ?? defaults.ReducedMotion,
            DefaultSlideDuration = Time(read.DefaultSlideDurationMs, defaults.DefaultSlideDuration, "/frames/defaultSlideDurationMs", check),
            ClickStepDuration = Time(read.ClickStepDurationMs, defaults.ClickStepDuration, "/frames/clickStepDurationMs", check),
            MaxFrames = read.MaxFrames ?? defaults.MaxFrames,
        };
    }

    private static T? Read<T>(JsonElement? json, JsonTypeInfo<T> contract, string pointer, ICollection<OpError> errors)
        where T : class
    {
        if (json is not { } element)
        {
            return null;
        }

        if (ExportRequestJson.TryRead(element, contract, pointer, out T? read, out OpError? error))
        {
            return read;
        }

        errors.Add(error);
        return null;
    }

    private static SlideImageFormat Images(WebSlideImagesJson? json, SlideImageFormat standard, string pointer, ExportRequestChecks check, ICollection<OpError> errors)
    {
        if (json?.Value is not { } element)
        {
            return standard;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            if (element.ValueKind == JsonValueKind.String && element.ValueEquals("svg"))
            {
                return SlideImageFormat.Svg();
            }

            check.Refuse(pointer, "The value is svg, or an object with the member bitmap.", ["svg", "{\"bitmap\":{\"scale\":1,\"format\":\"png\"}}"]);
            return standard;
        }

        if (!ExportRequestJson.TryRead(element, WebExportRequestJsonContext.Default.WebSlideImagesRequest, pointer, out WebSlideImagesRequest? read, out OpError? error))
        {
            errors.Add(error);
            return standard;
        }

        if (read.Bitmap is not { } bitmap)
        {
            check.Refuse(pointer + "/bitmap", "An object is expected.", ["object"]);
            return standard;
        }

        check.Range(bitmap.Scale, 0.1f, 10, pointer + "/bitmap/scale");
        RasterFormat format = check.Choice(bitmap.Format, s_bitmaps, RasterFormat.Png, pointer + "/bitmap/format");
        return bitmap.Scale is null or (>= 0.1f and <= 10) ? SlideImageFormat.Bitmap(bitmap.Scale ?? 1, format) : standard;
    }

    private static HtmlFontOptions Fonts(WebFontsRequest? read, string pointer, ExportRequestChecks check)
    {
        var defaults = new HtmlFontOptions();
        IReadOnlyList<string> families = read?.ExcludedFamilies ?? defaults.ExcludedFamilies;
        check.Count(families.Count, MaxFamilies, pointer + "/excludedFamilies");
        for (int i = 0; i < Math.Min(families.Count, MaxFamilies); i++)
        {
            string place = pointer + "/excludedFamilies/" + MessageText.Invariant(i);
            if (string.IsNullOrWhiteSpace(families[i]))
            {
                check.Refuse(place, "The font family has no name.", ["Arial"]);
            }

            check.Text(families[i], MaxFamilyLength, place);
        }

        return new HtmlFontOptions { Embedding = read?.Embedding ?? defaults.Embedding, ExcludedFamilies = families, Subset = read?.Subset ?? defaults.Subset };
    }

    private static HtmlMediaOptions Media(WebMediaRequest? read, string pointer, ExportRequestChecks check)
    {
        var defaults = new HtmlMediaOptions();
        check.Range(read?.MaxEmbeddedBytes, 0, WebOptionsValidation.MaxEmbeddedBytesLimit, pointer + "/maxEmbeddedBytes");
        if (read?.BaseUri is { } start && (start.Length > MaxUrlLength || !UrlPolicy.Check(start, UrlUse.Resource).IsAllowed || start.AsSpan().IndexOfAny('?', '#') >= 0))
        {
            check.Refuse(pointer + "/baseUri", "The base is an address that pages use, without a query or a fragment.", ["https://example.com/media/"]);
        }

        return new HtmlMediaOptions
        {
            Mode = read?.Mode ?? defaults.Mode,
            Files = read?.Files ?? defaults.Files,
            MaxEmbeddedBytes = read?.MaxEmbeddedBytes ?? defaults.MaxEmbeddedBytes,
            BaseUri = read?.BaseUri,
            Captions = read?.Captions ?? defaults.Captions,
        };
    }

    private static HtmlImageOptions Pictures(JsonElement? json, WebImagesRequest? read, string pointer, ExportRequestChecks check)
    {
        var defaults = new HtmlImageOptions();
        check.Range(read?.JpegQuality, WebOptionsValidation.MinJpegQuality, WebOptionsValidation.MaxJpegQuality, pointer + "/jpegQuality");
        check.Range(read?.SufficientResolution, WebOptionsValidation.MinSufficientResolution, WebOptionsValidation.MaxSufficientResolution, pointer + "/sufficientResolution");
        return new HtmlImageOptions(
            read?.JpegQuality ?? defaults.JpegQuality,
            json is { } element && ExportRequestJson.IsNull(element, "images", "sufficientResolution") ? null : read?.SufficientResolution ?? defaults.SufficientResolution,
            read?.DeleteCroppedAreas ?? defaults.DeleteCroppedAreas);
    }

    // The engine is the one without code, so a template of a request can only arrange what the export gives it.
    private static T Templates<T>(Dictionary<string, string>? read, T set, Func<T, string, string, T> replace, string pointer, ExportRequestChecks check, ICollection<OpError> errors)
        where T : class
    {
        check.Count(read?.Count ?? 0, MaxTemplates, pointer);
        foreach ((string key, string text) in (read ?? []).Take(MaxTemplates).OrderBy(static item => item.Key, StringComparer.Ordinal))
        {
            string place = MessageText.Sanitize(pointer + "/" + key.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal));
            if (key.Length == 0 || text is null)
            {
                check.Refuse(place, "A template has a key and a text.", ["html-slide"]);
                continue;
            }

            check.Text(text, MaxTemplateBytes, place, "at most 256 KiB of UTF-8");
            if (Encoding.UTF8.GetByteCount(text) > MaxTemplateBytes)
            {
                continue;
            }

            try
            {
                set = replace(set, key, text);
            }
            catch (WebTemplateException exception)
            {
                string at = exception.Line > 0 ? "line " + MessageText.Invariant(exception.Line) + ", column " + MessageText.Invariant(exception.Column) + ": " : string.Empty;
                errors.Add(ExportRequestJson.Error(TemplateError, place, MessageText.Sanitize(key) + ", " + at + exception.Message));
            }
        }

        return set;
    }

    private static string Path(string? value, string standard, string pointer, ExportRequestChecks check)
    {
        if (value is null)
        {
            return standard;
        }

        check.Text(value, MaxPathLength, pointer);
        if (value.Length <= MaxPathLength && !ExportPathValidator.TryValidate(value, out string? problem))
        {
            check.Refuse(pointer, "The value is not a relative path: " + problem, [standard]);
        }

        return value;
    }

    private static PixelSize? Size(WebFrameSizeRequest? read, string pointer, ExportRequestChecks check)
    {
        check.Range(read?.Width, MinFrameSide, MaxFrameSide, pointer + "/width");
        check.Range(read?.Height, MinFrameSide, MaxFrameSide, pointer + "/height");
        return read is null ? null : new PixelSize(read.Width, read.Height);
    }

    private static TimeSpan Time(int? milliseconds, TimeSpan standard, string pointer, ExportRequestChecks check)
    {
        check.Range(milliseconds, 1, MaxMilliseconds, pointer);
        return milliseconds is { } value ? TimeSpan.FromMilliseconds(value) : standard;
    }

    private static bool IsValid(Action<string?> require, string? value)
    {
        try
        {
            require(value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
