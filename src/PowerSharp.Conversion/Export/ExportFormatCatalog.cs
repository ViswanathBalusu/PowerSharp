// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.Export.Pdf;

namespace PowerSharp.Conversion.Export;

/// <summary>A format of export requests (spec 27 sections 12.2 and 12.3).</summary>
/// <param name="Name">The name in a request.</param>
/// <param name="Format">The format of the dispatch, or <see langword="null"/> for the frames of a show, which only a request has.</param>
/// <param name="MultiFile">Whether the format writes several files, which one output takes as a ZIP file.</param>
/// <param name="Layouts">The kinds of pages.</param>
internal sealed record ExportFormatEntry(string Name, ExportFormat? Format, bool MultiFile, IReadOnlyList<string> Layouts)
{
    /// <summary>Gets a value indicating whether comments and notes can be on the pages.</summary>
    public bool HasNotesAndComments => Layouts.Contains("notes");

    /// <summary>Gets the extension of the file, with its dot.</summary>
    public string Extension => Format is { } format ? ExportFormats.GetDefaultExtension(format) : ".zip";

    /// <summary>Gets the media type of the file.</summary>
    public string MediaType => Format is { } format ? FormatDispatch.MediaTypeOf(format) : ExportFormatCatalog.ZipMediaType;

    /// <summary>Gets the package that writes the format.</summary>
    public string Package => Format is { } format ? ExportFormats.GetPackageName(format) : "PowerSharp.Export.Web";
}

/// <summary>The formats of export requests, and the answer to <c>describeExportFormats</c> (spec 27 section 12.3, FR-PDF-487).</summary>
internal static class ExportFormatCatalog
{
    internal const string ZipMediaType = "application/zip";
    internal const string PdfSchemaId = "https://schemas.powersharp.dev/agent/pdf-export-request/1.0/pdf-export-request.schema.json";

    private static readonly string[] s_all = ["slides", "notes", "handout"];
    private static readonly string[] s_web = ["slides", "notes"];
    private static readonly string[] s_slides = ["slides"];

    // The tokens that are complete by themselves; WTPDF comes only together with PDF/UA-2, as pdfua-2+wtpdf-reuse.
    private static readonly string[] s_tokens =
    [
        "pdf-1.4", "pdf-1.5", "pdf-1.6", "pdf-1.7", "pdf-2.0", "pdfa-1a", "pdfa-1b", "pdfa-2a", "pdfa-2b", "pdfa-2u", "pdfa-3a", "pdfa-3b", "pdfa-3u",
        "pdfa-4", "pdfa-4f", "pdfa-4e", "pdfua-1", "pdfua-2",
    ];

    /// <summary>Gets the formats, in the order of the specification.</summary>
    public static IReadOnlyList<ExportFormatEntry> All { get; } =
    [
        new("pdf", ExportFormat.Pdf, false, s_all),
        new("xps", ExportFormat.Xps, false, s_all),
        new("svg", ExportFormat.Svg, true, s_slides),
        new("emf", ExportFormat.Emf, true, s_slides),
        new("png", ExportFormat.Png, true, s_slides),
        new("jpeg", ExportFormat.Jpeg, true, s_slides),
        new("tiff", ExportFormat.Tiff, false, s_slides),
        new("gif", ExportFormat.Gif, false, s_slides),
        new("html", ExportFormat.Html, false, s_web),
        new("html5", ExportFormat.Html5, false, s_web),
        new("markdown", ExportFormat.Markdown, true, s_slides),
        new("xaml", ExportFormat.Xaml, true, s_slides),
        new("frames", null, true, s_slides),
    ];

    /// <summary>Gets the names of the formats.</summary>
    public static IReadOnlyList<string> Names { get; } = [.. All.Select(static entry => entry.Name)];

    /// <summary>Finds a format by its name.</summary>
    public static ExportFormatEntry? Find(string name)
    {
        return All.FirstOrDefault(entry => string.Equals(entry.Name, name, StringComparison.Ordinal));
    }

    /// <summary>Writes the answer to <c>describeExportFormats</c>.</summary>
    public static JsonElement Describe()
    {
        return ExportResultJson.Write(static writer =>
        {
            writer.WriteStartArray("formats");
            foreach (ExportFormatEntry entry in All)
            {
                writer.WriteStartObject();
                writer.WriteString("format", entry.Name);
                writer.WriteString("mediaType", entry.MediaType);
                writer.WriteString("extension", entry.Extension);
                writer.WriteString("package", entry.Package);

                // This package needs all exporters, so none can be absent.
                writer.WriteBoolean("available", true);
                writer.WriteBoolean("multiFile", entry.MultiFile);
                bool isPdf = entry.Format == ExportFormat.Pdf;
                if (isPdf)
                {
                    writer.WriteString("optionsSchema", PdfSchemaId);
                }
                else
                {
                    writer.WriteNull("optionsSchema");
                }

                Strings(writer, "layouts", entry.Layouts);
                Strings(writer, "compliance", isPdf ? s_tokens : []);
                writer.WriteStartObject("defaults");
                writer.WriteString("layout", "slides");
                if (isPdf)
                {
                    writer.WriteString("compliance", new PdfExportOptions().Compliance.ToString());
                }

                writer.WriteEndObject();
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        });
    }

    private static void Strings(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        writer.WriteStartArray(name);
        foreach (string value in values)
        {
            writer.WriteStringValue(value);
        }

        writer.WriteEndArray();
    }
}
