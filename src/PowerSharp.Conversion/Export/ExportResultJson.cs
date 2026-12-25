// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Conversion.Export;

/// <summary>What an export request did, for <see cref="ExportResultJson"/>.</summary>
internal sealed record ExportOutcome
{
    /// <summary>Gets the name of the format.</summary>
    public required string Format { get; init; }

    /// <summary>Gets a value indicating whether a file was written; a dry run writes none.</summary>
    public required bool Written { get; init; }

    /// <summary>Gets the number of pages.</summary>
    public required int PageCount { get; init; }

    /// <summary>Gets the size of the file.</summary>
    public long BytesWritten { get; init; }

    /// <summary>Gets the target as the request has it, or <see langword="null"/>.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the media type of the file.</summary>
    public required string MediaType { get; init; }

    /// <summary>Gets the digest of the file in hexadecimal digits, or <see langword="null"/>.</summary>
    public string? Sha256 { get; init; }

    /// <summary>Gets the address of the file, or <see langword="null"/>.</summary>
    public Uri? Link { get; init; }

    /// <summary>Gets the profile of a PDF file as it was resolved, or <see langword="null"/>.</summary>
    public PdfProfile? Profile { get; init; }

    /// <summary>Gets what the export counted, or <see langword="null"/>.</summary>
    public PdfExportStatistics? Statistics { get; init; }

    /// <summary>Gets the diagnostics.</summary>
    public IReadOnlyList<Diagnostic> Diagnostics { get; init; } = [];

    /// <summary>Gets the findings of the preflight as JSON.</summary>
    public IReadOnlyList<JsonElement> Preflight { get; init; } = [];
}

/// <summary>Writes the <c>ExportResult</c> of spec 27 section 12.6 and the error of a request that was refused (spec 38 section 6.3).</summary>
internal static class ExportResultJson
{
    private const string OptionChanged = "PS2702";

    // The rest is counted, so that the result of a great presentation stays readable.
    private const int MaxDiagnostics = 100;

    /// <summary>Writes a result.</summary>
    public static JsonElement Write(ExportOutcome outcome)
    {
        return Write(writer =>
        {
            writer.WriteString("format", outcome.Format);
            writer.WriteBoolean("written", outcome.Written);
            writer.WriteNumber("pageCount", outcome.PageCount);
            writer.WriteNumber("bytesWritten", outcome.BytesWritten);
            if (outcome.Target is { } target)
            {
                writer.WriteStartObject("output");
                writer.WriteString("target", target);
                writer.WriteString("mediaType", outcome.MediaType);
                Optional(writer, "sha256", outcome.Sha256);
                Optional(writer, "link", outcome.Link?.ToString());
                writer.WriteEndObject();
            }

            Optional(writer, "compliance", outcome.Profile?.Compliance.ToString());
            WriteAdjustments(writer, outcome.Profile);
            WriteDiagnostics(writer, outcome.Diagnostics);
            if (outcome.Statistics is { } statistics)
            {
                WriteStatistics(writer, statistics);
            }

            writer.WriteStartArray("preflight");
            foreach (JsonElement finding in outcome.Preflight)
            {
                finding.WriteTo(writer);
            }

            writer.WriteEndArray();
        });
    }

    /// <summary>Writes an error.</summary>
    /// <param name="error">The error.</param>
    /// <param name="suggestedOps">The operations that would help, as JSON, or <see langword="null"/>.</param>
    public static JsonElement Write(OpError error, IReadOnlyList<JsonElement>? suggestedOps = null)
    {
        return Write(writer =>
        {
            writer.WriteStartObject("error");
            writer.WriteString("code", error.Code);
            writer.WriteString("jsonPointer", error.JsonPointer);
            writer.WriteString("message", error.Message);
            Optional(writer, "target", error.Target);
            if (error.Expected.Count > 0)
            {
                writer.WriteStartArray("expected");
                foreach (string item in error.Expected)
                {
                    writer.WriteStringValue(item);
                }

                writer.WriteEndArray();
            }

            Optional(writer, "found", error.Found);
            Optional(writer, "hint", error.Hint);
            if (suggestedOps is { Count: > 0 })
            {
                writer.WriteStartArray("suggestedOps");
                foreach (JsonElement operation in suggestedOps)
                {
                    operation.WriteTo(writer);
                }

                writer.WriteEndArray();
            }

            writer.WriteEndObject();
        });
    }

    /// <summary>Writes an object.</summary>
    public static JsonElement Write(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            write(writer);
            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory);
        return document.RootElement.Clone();
    }

    private static void WriteAdjustments(Utf8JsonWriter writer, PdfProfile? profile)
    {
        writer.WriteStartArray("adjustments");
        foreach (PdfProfileRule rule in profile is null ? [] : profile.ForcedSettings.Concat(profile.DisabledFeatures).Where(static rule => rule.ChangesOption))
        {
            writer.WriteStartObject();
            writer.WriteString("code", OptionChanged);
            writer.WriteString("setting", JsonNamingPolicy.CamelCase.ConvertName(rule.Setting));
            if (bool.TryParse(rule.Value, out bool flag))
            {
                writer.WriteBoolean("value", flag);
            }
            else
            {
                writer.WriteString("value", rule.Value);
            }

            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteDiagnostics(Utf8JsonWriter writer, IReadOnlyList<Diagnostic> diagnostics)
    {
        Diagnostic[] shown = [.. diagnostics.Where(static item => item.Code.ToString() != OptionChanged)];
        writer.WriteStartArray("diagnostics");
        foreach (Diagnostic item in shown.Take(MaxDiagnostics))
        {
            writer.WriteStartObject();
            writer.WriteString("code", item.Code.ToString());
            writer.WriteString("severity", JsonNamingPolicy.CamelCase.ConvertName(item.Severity.ToString()));
            writer.WriteString("message", MessageText.Sanitize(item.Message));
            Optional(writer, "ref", item.ElementRef);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        if (shown.Length > MaxDiagnostics)
        {
            writer.WriteNumber("diagnosticsOmitted", shown.Length - MaxDiagnostics);
        }
    }

    private static void WriteStatistics(Utf8JsonWriter writer, PdfExportStatistics statistics)
    {
        writer.WriteStartObject("statistics");
        writer.WriteNumber("fontsSubset", statistics.FontsSubset);
        writer.WriteNumber("fontsFull", statistics.FontsFull);
        writer.WriteNumber("fontsOutlined", statistics.FontsOutlined);
        writer.WriteNumber("fontsNotEmbedded", statistics.FontsNotEmbedded);
        writer.WriteNumber("imagesPassedThrough", statistics.ImagesPassedThrough);
        writer.WriteNumber("imagesFlate", statistics.ImagesFlate);
        writer.WriteNumber("imagesJpeg", statistics.ImagesJpeg);
        writer.WriteNumber("imagesDownsampled", statistics.ImagesDownsampled);
        writer.WriteNumber("rasterIslands", statistics.RasterIslands);
        writer.WriteNumber("rasterIslandPixels", statistics.RasterIslandPixels);
        writer.WriteNumber("formXObjects", statistics.FormXObjects);
        writer.WriteNumber("linkAnnotations", statistics.LinkAnnotations);
        writer.WriteNumber("outlineItems", statistics.OutlineItems);
        writer.WriteNumber("structureElements", statistics.StructureElements);
        writer.WriteNumber("embeddedFiles", statistics.EmbeddedFiles);
        writer.WriteEndObject();
    }

    private static void Optional(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
        {
            writer.WriteString(name, value);
        }
    }
}
