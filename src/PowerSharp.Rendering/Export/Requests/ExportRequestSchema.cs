// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Rendering.Export.Requests;

/// <summary>What the schema of <see cref="ExportRequest"/> says beyond the types: texts, ranges and the names of formats (spec 27 section 12.2, FR-PDF-481).</summary>
internal static class ExportRequestSchema
{
    /// <summary>Adds the table to the tables of the library.</summary>
    /// <param name="constraints">The tables so far.</param>
    /// <returns>All of them.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
            new(typeof(ExportRequest), "format", """{ "type": "string", "enum": [ "pdf", "xps", "svg", "emf", "png", "jpeg", "tiff", "gif", "html", "html5", "markdown", "xaml", "frames" ], "description": "The format of the file." }"""),
            new(typeof(ExportRequest), "slides", """{ "type": [ "array", "string" ], "description": "The slides, in order: refs of slides in an array, or positions from 1 in a text such as 1-3,5,8-. All when left out." }"""),
            Describe<ExportRequest>("includeHidden", "Whether hidden slides are exported too; the default is false."),
            Describe<ExportRequest>("layout", "What is on a page; the default is one slide."),
            Describe<ExportRequest>("slideFrame", "Whether a thin frame is drawn around the slides (pdf and xps)."),
            Describe<ExportRequest>("charts", "What charts have beyond what PowerPoint draws; the default is nothing."),
            Describe<ExportRequest>("output", "Where the file goes. Needed unless dryRun is set."),
            new(typeof(ExportRequest), "ifMatchVersion", """{ "minimum": 0, "description": "Export only when the deck still has this version." }"""),
            Describe<ExportRequest>("dryRun", "Whether to check the request and count the pages without writing."),
            new(typeof(ExportRequest), "pdf", """{ "type": "object", "description": "The options of a PDF file: the schema pdf-export-request." }"""),
            new(typeof(ExportRequest), "xps", """{ "type": "object", "description": "The options of an XPS file: the schema xps-export-request." }"""),
            new(typeof(ExportRequest), "svg", """{ "type": "object", "description": "The options of SVG files: the schema svg-export-request." }"""),
            new(typeof(ExportRequest), "emf", """{ "type": "object", "description": "The options of EMF files: the schema emf-export-request." }"""),
            new(typeof(ExportRequest), "png", """{ "type": "object", "description": "The options of PNG images: the schema raster-options." }"""),
            new(typeof(ExportRequest), "jpeg", """{ "type": "object", "description": "The options of JPEG images: the schema raster-options." }"""),
            new(typeof(ExportRequest), "tiff", """{ "type": "object", "description": "The options of a TIFF file: the schema tiff-options." }"""),
            new(typeof(ExportRequest), "gif", """{ "type": "object", "maxProperties": 0, "description": "The options of an animated GIF. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportRequest), "html", """{ "type": "object", "maxProperties": 0, "description": "The options of an HTML page. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportRequest), "html5", """{ "type": "object", "maxProperties": 0, "description": "The options of an HTML page with animations. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportRequest), "markdown", """{ "type": "object", "maxProperties": 0, "description": "The options of a Markdown file. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportRequest), "xaml", """{ "type": "object", "maxProperties": 0, "description": "The options of XAML files. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportRequest), "frames", """{ "type": "object", "maxProperties": 0, "description": "The options of the frames of a show. The defaults are used; the object has no members yet." }"""),
            new(typeof(ExportOutputRequest), "target", """{ "minLength": 1, "maxLength": 4096, "description": "The name of the file. The host decides whether and where it is written." }"""),
            Describe<ExportOutputRequest>("overwrite", "Whether a file that exists is replaced; the default is false."),
            Describe<ExportLayoutRequest>("kind", "What a page shows: a slide, a slide with its notes, or several slides. The default is slides."),
            Describe<ExportLayoutRequest>("handout", "The arrangement of a handout."),
            Describe<ExportLayoutRequest>("notes", "How notes are shown."),
            Describe<ExportLayoutRequest>("comments", "Whether and where comments are shown."),
            new(typeof(ExportHandoutRequest), "slidesPerPage", """{ "enum": [ 1, 2, 3, 4, 6, 9 ], "description": "The number of slides on a page; the default is 6." }"""),
            Describe<ExportHandoutRequest>("order", "Whether the slides go along the rows or down the columns."),
            Describe<ExportHandoutRequest>("frameSlides", "Whether each slide has a frame."),
            Describe<ExportHandoutRequest>("slideNumbers", "Whether each slide has its number."),
            Describe<ExportNotesRequest>("position", "Whether notes that are too long go on to another page (full) or are cut (truncated)."),
            Describe<ExportCommentsRequest>("position", "Where the comments are; the default is none."),
            Describe<ExportCommentsRequest>("includeNoAuthor", "Whether comments without an author are shown."),
            .. VisionChartOptions.GetSchemaConstraints(),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string text)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": " + "\"" + JsonEncodedText.Encode(text) + "\"" + " }");
    }
}
