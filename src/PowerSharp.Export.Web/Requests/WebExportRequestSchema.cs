// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Web.Requests;

/// <summary>What the schemas of the requests of the web formats say beyond the types: texts, ranges and names (spec 30 section 12.1).</summary>
internal static class WebExportRequestSchema
{
    private const string SlideImages = """{ "description": "The text svg, or PNG or JPEG pictures such as {\"bitmap\":{\"scale\":2,\"format\":\"png\"}} with a scale from 0.1 to 10.", "anyOf": [ { "type": "string", "enum": [ "svg" ] }, { "type": "object", "properties": { "bitmap": { "type": "object", "properties": { "scale": { "type": "number", "minimum": 0.1, "maximum": 10 }, "format": { "type": "string", "enum": [ "png", "jpeg" ] } }, "additionalProperties": false } }, "required": [ "bitmap" ], "additionalProperties": false } ] }""";
    private const string Templates = """{ "maxProperties": 64, "description": "Templates by key that replace the built-in ones, each at most 256 KiB. They arrange what the export gives them and have no code." }""";
    private const string Milliseconds = """{ "minimum": 1, "maximum": 600000, "description": """;

    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            [new("webSlideImages", typeof(WebSlideImagesJson), SlideImages)],
            [
            Describe<HtmlExportRequest>("layout", "One page with all slides (document, the default), one that shows a slide at a time (slideShow), or a page for each slide (slidePerFile), which needs a target that ends in .zip."),
            Describe<HtmlExportRequest>("slideImages", "The pictures of the slides; the default is svg."),
            Describe<HtmlExportRequest>("slideEmbedding", "Whether the pictures of the slides are in the page, the default, or files next to it, which need a target that ends in .zip."),
            Describe<HtmlExportRequest>("semanticLayer", "Whether the content is also structured HTML: for assistive technology only, the default, visible, or not at all."),
            Describe<HtmlExportRequest>("responsive", "Whether slides scale to the window; the default is true."),
            Describe<HtmlExportRequest>("showSlideTitles", "Whether titles are shown above the slides; the default is true."),
            Describe<HtmlExportRequest>("openExternalLinksInNewTab", "Whether links to other sites open in a new tab."),
            Describe<HtmlExportRequest>("language", "The language of the page, such as en-US; that of the deck when it is left out."),
            Describe<HtmlExportRequest>("notes", "Where the notes are; the layout of the request decides when it is left out."),
            Describe<HtmlExportRequest>("comments", "Where the comments are; the layout of the request decides when it is left out."),
            Describe<HtmlExportRequest>("commentsWithoutAuthor", "Whether comments without an author are written; the default is true."),
            Describe<HtmlExportRequest>("fonts", "How the fonts are carried."),
            Describe<HtmlExportRequest>("media", "How videos and sounds are written."),
            Describe<HtmlExportRequest>("images", "How the pictures on the slides are written."),
            new(typeof(HtmlExportRequest), "css", """{ "maxLength": 1048576, "description": "A style sheet that comes after the built-in one. One with @import or url() is left out." }"""),
            new(typeof(HtmlExportRequest), "templates", Templates),
            Describe<Html5ExportRequest>("animateTransitions", "Whether slides come with their transitions; the default is true."),
            Describe<Html5ExportRequest>("animateShapes", "Whether shapes move; the default is true."),
            Describe<Html5ExportRequest>("resources", "Whether everything is in the page (embed, the default) or in files next to it (link), which need a target that ends in .zip."),
            Describe<Html5ExportRequest>("player", "What the player does."),
            Describe<Html5ExportRequest>("semanticLayer", "Whether the content is also structured HTML: for assistive technology only, the default, visible, or not at all."),
            Describe<Html5ExportRequest>("notes", "Where the notes are; the layout of the request decides when it is left out."),
            Describe<Html5ExportRequest>("comments", "Where the comments are; the layout of the request decides when it is left out."),
            Describe<Html5ExportRequest>("commentsWithoutAuthor", "Whether comments without an author are written; the default is true."),
            Describe<Html5ExportRequest>("fonts", "How the fonts are carried."),
            Describe<Html5ExportRequest>("media", "How videos and sounds are written. The member resources decides where their files are."),
            Describe<Html5ExportRequest>("images", "How the pictures on the slides are written."),
            new(typeof(Html5ExportRequest), "templates", Templates),
            Describe<Html5PlayerRequest>("controls", "Whether there are buttons; the default is true."),
            Describe<Html5PlayerRequest>("keyboard", "Whether keys move the show; the default is true."),
            Describe<Html5PlayerRequest>("hashNavigation", "Whether the address of the page has the place in the show; the default is true."),
            Describe<Html5PlayerRequest>("autoPlay", "Whether the show starts and goes on by itself."),
            Describe<Html5PlayerRequest>("loop", "Whether the first slide comes after the last."),
            Describe<Html5PlayerRequest>("respectReducedMotion", "Whether viewers who ask for less motion see none; the default is true."),
            Describe<Html5PlayerRequest>("externalScript", "Whether the script is a file next to the page, which needs a target that ends in .zip."),
            Describe<WebFontsRequest>("embedding", "The format of the fonts, woff2 by default; none for those of the viewer, link for files next to the page."),
            new(typeof(WebFontsRequest), "excludedFamilies", """{ "maxItems": 64, "description": "Families that are never carried." }"""),
            Describe<WebFontsRequest>("subset", "Whether a font has only the characters that are used; the default is true."),
            Describe<WebMediaRequest>("mode", "Whether there are players, the default, posters that link to the media, or nothing."),
            Describe<WebMediaRequest>("files", "Whether media are files next to the page (link) or in it (embed). Not for html5, which has the member resources."),
            new(typeof(WebMediaRequest), "maxEmbeddedBytes", """{ "minimum": 0, "maximum": 2147483648, "description": "Media of more bytes are always files; the default is 10485760." }"""),
            Describe<WebMediaRequest>("baseUri", "The start of the URLs of media, an address without a query or a fragment."),
            Describe<WebMediaRequest>("captions", "Whether captions are written; the default is true."),
            new(typeof(WebImagesRequest), "jpegQuality", """{ "minimum": 1, "maximum": 100, "description": "The quality of new JPEG data; the default is 90." }"""),
            new(typeof(WebImagesRequest), "sufficientResolution", """{ "minimum": 36, "maximum": 2400, "description": "Pictures with more pixels per inch are made smaller; the default is 150. null keeps every pixel." }"""),
            Describe<WebImagesRequest>("deleteCroppedAreas", "Whether what is cropped from pictures is removed from the file; the default is true."),
            Describe<MarkdownExportRequest>("flavor", "The dialect; the default is CommonMark with tables and strikethrough."),
            Describe<MarkdownExportRequest>("profile", "For people (standard, the default), for language models (llmFriendly), or for the Markdown import of PowerSharp (powerSharpRoundTrip)."),
            Describe<MarkdownExportRequest>("exportType", "Text and pictures (sequential, the default), text only, or a picture of each slide with its text (visual)."),
            new(typeof(MarkdownExportRequest), "fileName", """{ "minLength": 1, "maxLength": 256, "description": "The path of the Markdown file in a ZIP file; the default is presentation.md." }"""),
            new(typeof(MarkdownExportRequest), "imagesFolder", """{ "minLength": 1, "maxLength": 256, "description": "The folder of the pictures, relative to the Markdown file; the default is images." }"""),
            new(typeof(MarkdownExportRequest), "baseUrl", """{ "maxLength": 2048, "description": "What is put before the path of every picture." }"""),
            new(typeof(MarkdownExportRequest), "newLine", """{ "enum": [ "crlf", "lf", "cr" ], "description": "The line ending; the default is lf." }"""),
            Describe<MarkdownExportRequest>("repeatedSpaces", "How runs of spaces are written; the default keeps them."),
            Describe<MarkdownExportRequest>("removeEmptyLines", "Whether empty lines and paragraphs are left out."),
            Describe<MarkdownExportRequest>("includeHiddenSlides", "The same as includeHidden of the request, which wins when both are given."),
            Describe<MarkdownExportRequest>("includeNotes", "Whether notes are written; the default is true."),
            Describe<MarkdownExportRequest>("includeComments", "Whether comments are written."),
            Describe<MarkdownExportRequest>("showSlideNumbers", "Whether each slide has a line with its number."),
            Describe<MarkdownExportRequest>("includeRefs", "Whether the refs of slides and shapes are written as comments."),
            new(typeof(MarkdownExportRequest), "slideNumberFormat", """{ "maxLength": 64, "description": "The line with the number: {0} is the number, {1} the count. The default is Slide {0}." }"""),
            Describe<MarkdownExportRequest>("visualImages", "The pictures of the slides when exportType is visual; the default is a PNG picture."),
            Describe<XamlExportRequest>("includeHiddenSlides", "The same as includeHidden of the request, which wins when both are given."),
            Describe<XamlExportRequest>("text", "Whether text is glyphs of font files, the default, or outlines."),
            new(typeof(XamlExportRequest), "fileNamePattern", """{ "maxLength": 256, "pattern": "^[^{}]*\\{0\\}[^{}]*\\.xaml$", "description": "The names of the pages; {0} is the number of the slide." }"""),
            new(typeof(WebFrameSizeRequest), "width", """{ "minimum": 16, "maximum": 4096, "description": "The width in pixels." }"""),
            new(typeof(WebFrameSizeRequest), "height", """{ "minimum": 16, "maximum": 4096, "description": "The height in pixels." }"""),
            Describe<GifExportRequest>("frameSize", "The size of the frames; that of the slides when it is left out or null."),
            Describe<GifExportRequest>("includeHiddenSlides", "The same as includeHidden of the request, which wins when both are given."),
            Describe<GifExportRequest>("animateShapes", "Whether the animations of shapes are shown, and not only transitions."),
            Describe<GifExportRequest>("optimizeFrames", "Whether a frame has only what changes; the default is true."),
            new(typeof(GifExportRequest), "transitionFramesPerSecond", """{ "minimum": 1, "maximum": 50, "description": "The frames per second while something moves; the default is 25." }"""),
            new(typeof(GifExportRequest), "defaultSlideDurationMs", Milliseconds + "\"How long a slide without a time of its own is shown; the default is 1000.\" }"),
            new(typeof(GifExportRequest), "clickStepDurationMs", Milliseconds + "\"How long a slide rests after a click step; the default is 1000.\" }"),
            new(typeof(GifExportRequest), "loopCount", """{ "minimum": 0, "maximum": 65535, "description": "How many times the show plays; 0, the default, is forever." }"""),
            Describe<GifExportRequest>("palette", "Whether all frames share their colors, or each has its own, the default."),
            Describe<GifExportRequest>("dither", "How colors that are not in the palette are shown; the default is floydSteinberg."),
            new(typeof(FramesExportRequest), "framesPerSecond", """{ "minimum": 1, "maximum": 120, "description": "The frames per second; the default is 30." }"""),
            Describe<FramesExportRequest>("frameSize", "The size of the frames; that of the slides when it is left out or null."),
            Describe<FramesExportRequest>("includeTransitions", "Whether transitions are shown; the default is true."),
            Describe<FramesExportRequest>("animateShapes", "Whether the animations of shapes are shown; the default is true."),
            Describe<FramesExportRequest>("includeHiddenSlides", "The same as includeHidden of the request, which wins when both are given."),
            Describe<FramesExportRequest>("reducedMotion", "Whether movements become fades."),
            new(typeof(FramesExportRequest), "defaultSlideDurationMs", Milliseconds + "\"How long a slide without a time of its own is shown; the default is 2000.\" }"),
            new(typeof(FramesExportRequest), "clickStepDurationMs", Milliseconds + "\"The time after a click step; the default is 1000.\" }"),
            new(typeof(FramesExportRequest), "maxFrames", """{ "minimum": 1, "maximum": 1000000, "description": "A show with more frames is refused; the default is 20000." }"""),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string text)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": " + "\"" + JsonEncodedText.Encode(text) + "\"" + " }");
    }
}
