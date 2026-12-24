// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using PowerSharp.Accessibility;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// The source-generated JSON contract of lint findings and reports (spec 38 section 7, FR-AIX-162, NFR-AIX-003): it writes them without
/// reflection, so it is safe for NativeAOT and trimming.
/// </summary>
/// <remarks>
/// <para>
/// A finding is an object with the members <c>ruleId</c>, <c>severity</c>, <c>ref</c>, <c>message</c>, <c>values</c>, <c>thresholds</c> and
/// <c>suggestedOps</c>, in this order; every member is always written, so an agent can rely on the shape. The severity is its camelCase
/// token (<c>info</c>, <c>warning</c>, <c>error</c>), the ref its canonical string, <c>values</c> and <c>thresholds</c> are objects whose
/// members are the named numbers and texts in the order the rule gave them (the thresholds in declaration order), and
/// <c>suggestedOps</c> is an array of operations in the form of a request: each has the <c>op</c> discriminator, so an agent can send the
/// array back as <c>ops</c> unchanged. A report is an object with <c>layout</c> (<c>available</c> or <c>unavailable</c>, as in a
/// <see cref="DeckView"/>), <c>findings</c> in the order of <see cref="LintReport.Findings"/> (slide order, then ref, then rule code),
/// <c>notes</c> (<c>kind</c>, <c>ruleId</c> or <see langword="null"/>, <c>ref</c> or <see langword="null"/>, <c>message</c>) and, last
/// because it changes with every edit, <c>version</c>.
/// </para>
/// <para>
/// Numbers are written in the shortest form that reads back as the same number, with a point, whatever the culture. Text uses the encoder of
/// <see cref="DeckView.ToJson"/>: letters of every script are readable, control characters, bidirectional formatting characters,
/// supplementary-plane characters and the HTML-sensitive characters are <c>\u</c> escapes. The output has no insignificant white space, so the
/// same report always gives the same text.
/// </para>
/// <para>
/// Operations belong to a registry, which names them and knows their contracts, so the options that write a report are made from the options of
/// an <see cref="OperationRegistry"/> and cached for it. Findings are written, not read: reading them back is not part of the contract. The
/// context is internal, like the other contracts of the library; <see cref="LintFinding.ToJson"/> and <see cref="LintReport.ToJson"/> are
/// its public doors.
/// </para>
/// </remarks>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, GenerationMode = JsonSourceGenerationMode.Metadata)]
[JsonSerializable(typeof(LintReportJson))]
[JsonSerializable(typeof(LintFindingJson))]
[JsonSerializable(typeof(AccessibilityReportJson))]
internal sealed partial class LintJsonContext : JsonSerializerContext
{
    /// <summary>Writes a <see cref="DiagnosticSeverity"/> as its camelCase name.</summary>
    internal sealed class SeverityConverter : JsonStringEnumConverter<DiagnosticSeverity>
    {
        /// <summary>Creates the converter.</summary>
        public SeverityConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Writes a <see cref="LintNoteKind"/> as its camelCase name.</summary>
    internal sealed class NoteKindConverter : JsonStringEnumConverter<LintNoteKind>
    {
        /// <summary>Creates the converter.</summary>
        public NoteKindConverter()
            : base(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        {
        }
    }

    /// <summary>Writes named values as an object with a number or a text for each name, in order.</summary>
    internal sealed class ValueMapConverter : JsonConverter<LintValueMap>
    {
        /// <inheritdoc/>
        public override LintValueMap Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("Lint values are a JSON object.");
            }

            var values = new List<LintValue>();
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                string name = reader.GetString()!;
                _ = reader.Read();
                try
                {
                    values.Add(reader.TokenType == JsonTokenType.Number ? new LintValue(name, reader.GetDouble()) : new LintValue(name, reader.GetString()!));
                }
                catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
                {
                    throw new JsonException("A lint value has a name or a value that is not allowed.", exception);
                }
            }

            return new LintValueMap(values);
        }

        /// <inheritdoc/>
        public override void Write(Utf8JsonWriter writer, LintValueMap value, JsonSerializerOptions options)
        {
            ArgumentNullException.ThrowIfNull(writer);
            ArgumentNullException.ThrowIfNull(value);
            writer.WriteStartObject();
            foreach (LintValue item in value.Values)
            {
                if (item.Number is { } number)
                {
                    writer.WriteNumber(item.Name, number);
                }
                else
                {
                    writer.WriteString(item.Name, item.Text);
                }
            }

            writer.WriteEndObject();
        }
    }
}

/// <summary>Writes findings and reports with <see cref="LintJsonContext"/>, with the options of an operation registry.</summary>
internal static class LintJsonWriter
{
    private static readonly ConditionalWeakTable<OperationRegistry, Writer> s_writers = new();

    /// <summary>Writes a finding as compact JSON.</summary>
    /// <param name="finding">The finding.</param>
    /// <param name="registry">The registry that knows the suggested operations.</param>
    /// <returns>The JSON text.</returns>
    internal static string Write(LintFinding finding, OperationRegistry registry)
    {
        Writer writer = WriterFor(registry);
        return JsonSerializer.Serialize(LintFindingJson.From(finding, registry), writer.Finding);
    }

    /// <summary>Writes a report as compact JSON.</summary>
    /// <param name="report">The report.</param>
    /// <param name="registry">The registry that knows the suggested operations.</param>
    /// <returns>The JSON text.</returns>
    internal static string Write(LintReport report, OperationRegistry registry)
    {
        Writer writer = WriterFor(registry);
        return JsonSerializer.Serialize(LintReportJson.From(report, registry), writer.Report);
    }

    /// <summary>Writes an accessibility report as compact JSON.</summary>
    /// <param name="report">The report.</param>
    /// <param name="registry">The registry that knows the suggested operations.</param>
    /// <param name="standard">The standard whose numbers name the criteria.</param>
    /// <returns>The JSON text.</returns>
    internal static string Write(AccessibilityReport report, OperationRegistry registry, AccessibilityStandard standard)
    {
        Writer writer = WriterFor(registry);
        return JsonSerializer.Serialize(AccessibilityReportJson.From(report, registry, standard), writer.Accessibility);
    }

    private static Writer WriterFor(OperationRegistry registry)
    {
        return s_writers.GetValue(registry, static key => new Writer(key));
    }

    /// <summary>The type information of one registry: the contracts of the registry's operations with the contracts of this context.</summary>
    private sealed class Writer
    {
        internal Writer(OperationRegistry registry)
        {
            // The registry's options name the operations (FR-AIX-131); this context's contracts are added after them.
            var options = new JsonSerializerOptions(registry.SerializerOptions)
            {
                Encoder = DeckViewJsonContext.Encoder,
                TypeInfoResolver = JsonTypeInfoResolver.Combine(registry.SerializerOptions.TypeInfoResolver!, LintJsonContext.Default),
            };
            options.MakeReadOnly();
            Finding = (JsonTypeInfo<LintFindingJson>)options.GetTypeInfo(typeof(LintFindingJson));
            Report = (JsonTypeInfo<LintReportJson>)options.GetTypeInfo(typeof(LintReportJson));
            Accessibility = (JsonTypeInfo<AccessibilityReportJson>)options.GetTypeInfo(typeof(AccessibilityReportJson));
        }

        internal JsonTypeInfo<LintFindingJson> Finding { get; }

        internal JsonTypeInfo<LintReportJson> Report { get; }

        internal JsonTypeInfo<AccessibilityReportJson> Accessibility { get; }
    }
}

/// <summary>The values or thresholds of a finding as one JSON object.</summary>
[JsonConverter(typeof(LintJsonContext.ValueMapConverter))]
internal sealed class LintValueMap(IReadOnlyList<LintValue> values)
{
    /// <summary>Gets the values, with different names, in the order they are written.</summary>
    internal IReadOnlyList<LintValue> Values { get; } = values;
}

/// <summary>The JSON shape of a <see cref="LintFinding"/>; the members are written in declaration order.</summary>
internal sealed class LintFindingJson
{
    /// <summary>Gets the rule code.</summary>
    public required string RuleId { get; init; }

    /// <summary>Gets the severity.</summary>
    [JsonConverter(typeof(LintJsonContext.SeverityConverter))]
    public required DiagnosticSeverity Severity { get; init; }

    /// <summary>Gets the ref of the element.</summary>
    public required ElementRef Ref { get; init; }

    /// <summary>Gets the message.</summary>
    public required string Message { get; init; }

    /// <summary>Gets what the rule measured or found.</summary>
    public required LintValueMap Values { get; init; }

    /// <summary>Gets the thresholds in effect.</summary>
    public required LintValueMap Thresholds { get; init; }

    /// <summary>Gets the operations that fix the problem.</summary>
    public required IReadOnlyList<DeckOperation> SuggestedOps { get; init; }

    /// <summary>Maps a finding.</summary>
    /// <param name="finding">The finding.</param>
    /// <param name="registry">The registry, which must know the type of every suggested operation.</param>
    /// <returns>The JSON shape.</returns>
    internal static LintFindingJson From(LintFinding finding, OperationRegistry registry)
    {
        // A suggested operation of a type that the registry does not know cannot be written; say which one, instead of the serializer's text.
        foreach (DeckOperation operation in finding.SuggestedOps)
        {
            _ = registry.GetDescriptor(operation);
        }

        return new LintFindingJson
        {
            RuleId = finding.RuleId,
            Severity = finding.Severity,
            Ref = finding.Ref,
            Message = finding.Message,
            Values = new LintValueMap(finding.Values),
            Thresholds = new LintValueMap(finding.Thresholds),
            SuggestedOps = finding.SuggestedOps,
        };
    }
}

/// <summary>The JSON shape of a <see cref="LintNote"/>.</summary>
internal sealed class LintNoteJson
{
    /// <summary>Gets the kind.</summary>
    [JsonConverter(typeof(LintJsonContext.NoteKindConverter))]
    public required LintNoteKind Kind { get; init; }

    /// <summary>Gets the rule code, or <see langword="null"/>.</summary>
    public required string? RuleId { get; init; }

    /// <summary>Gets the ref, or <see langword="null"/>.</summary>
    public required ElementRef? Ref { get; init; }

    /// <summary>Gets the message.</summary>
    public required string Message { get; init; }
}

/// <summary>The JSON shape of a <see cref="LintReport"/>; the members are written in declaration order.</summary>
internal sealed class LintReportJson
{
    /// <summary>Gets <c>available</c> or <c>unavailable</c>.</summary>
    public required string Layout { get; init; }

    /// <summary>Gets the findings.</summary>
    public required IReadOnlyList<LintFindingJson> Findings { get; init; }

    /// <summary>Gets the notes.</summary>
    public required IReadOnlyList<LintNoteJson> Notes { get; init; }

    /// <summary>Gets the presentation version that was checked.</summary>
    public required long Version { get; init; }

    /// <summary>Maps a report.</summary>
    /// <param name="report">The report.</param>
    /// <param name="registry">The registry, which must know the type of every suggested operation.</param>
    /// <returns>The JSON shape.</returns>
    internal static LintReportJson From(LintReport report, OperationRegistry registry)
    {
        var findings = new LintFindingJson[report.Findings.Count];
        for (int i = 0; i < findings.Length; i++)
        {
            findings[i] = LintFindingJson.From(report.Findings[i], registry);
        }

        var notes = new LintNoteJson[report.Notes.Count];
        for (int i = 0; i < notes.Length; i++)
        {
            LintNote note = report.Notes[i];
            notes[i] = new LintNoteJson { Kind = note.Kind, RuleId = note.RuleId, Ref = note.Ref, Message = note.Message };
        }

        return new LintReportJson
        {
            Layout = report.IsLayoutAvailable ? "available" : "unavailable",
            Findings = findings,
            Notes = notes,
            Version = report.Version,
        };
    }
}
