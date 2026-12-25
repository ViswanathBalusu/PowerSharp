// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Zip;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Contracts;

/// <summary>
/// The JSON contract of a save in the PPTX family (spec 21 section 12.2, FR-PPTX-301), which the <c>save_presentation</c> tool and the command line take. Its schema is
/// published as <c>pptx-save-request</c>.
/// </summary>
/// <remarks>
/// <para>
/// A member that is <see langword="null"/> or missing keeps the default of <see cref="PptxSaveOptions"/>. <see cref="ToOptions"/> and <see cref="From"/> map the request to
/// the options and back. <see cref="PptxSaveOptions.PictureCompression"/> and <see cref="PptxSaveOptions.ZipTimestamp"/> have no member here: an agent compresses pictures
/// with an operation, and the time stamp exists for reproducible files of a build.
/// </para>
/// <para><see cref="Validate"/> finds what the schema cannot say: <c>PSA2101</c> and <c>PSA2102</c>.</para>
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PptxSaveRequest
{
    private const string MacroContentRejected = "PSA2101";
    private const string OptionNotValidForFormat = "PSA2102";

    private static readonly string[] s_formatNames = [.. PptxSaveFormats.Names];
    private static readonly PptxSaveOptions s_defaults = new();

    /// <summary>Gets the format: <c>pptx</c>, <c>pptm</c>, <c>ppsx</c>, <c>ppsm</c>, <c>potx</c>, <c>potm</c>, or <c>xml</c> for <see cref="DocumentFormat.PptxFlatXml"/>.</summary>
    [JsonConverter(typeof(PptxSaveFormatConverter))]
    public required DocumentFormat Format { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.Conformance"/>.</summary>
    public OoxmlConformance? Conformance { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.Thumbnail"/>. A flat XML file has none (<c>PSA2102</c>).</summary>
    public ThumbnailPolicy? Thumbnail { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.ForceRewrite"/>.</summary>
    public bool? ForceRewrite { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.EmbedOperationLog"/>.</summary>
    public bool? EmbedOperationLog { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.PartNaming"/>.</summary>
    public PartNamingPolicy? PartNaming { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.Macros"/>.</summary>
    public MacroPolicy? Macros { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.StrictContent"/>.</summary>
    public StrictContentPolicy? StrictContent { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.ImageDeduplication"/>.</summary>
    public ImageDeduplication? ImageDeduplication { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.DiscardImageEditingData"/>.</summary>
    public bool? DiscardImageEditingData { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.MathFallback"/>.</summary>
    public MathFallbackPolicy? MathFallback { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.SmartArtDrawing"/>.</summary>
    public SmartArtSavePolicy? SmartArtDrawing { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.Zip64"/>. A flat XML file is no ZIP file (<c>PSA2102</c>).</summary>
    public Zip64Mode? Zip64 { get; init; }

    /// <summary>Gets <see cref="PptxSaveOptions.Compression"/>. A flat XML file is no ZIP file (<c>PSA2102</c>).</summary>
    public CompressionLevel? Compression { get; init; }

    /// <summary>Creates the request that asks for a format and options. Options with their default value are left out.</summary>
    /// <param name="format">The format.</param>
    /// <param name="options">The options.</param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    public static PptxSaveRequest From(DocumentFormat format, PptxSaveOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new PptxSaveRequest
        {
            Format = format,
            Conformance = Set(options.Conformance, s_defaults.Conformance),
            Thumbnail = Set(options.Thumbnail, s_defaults.Thumbnail),
            ForceRewrite = Set(options.ForceRewrite, s_defaults.ForceRewrite),
            EmbedOperationLog = Set(options.EmbedOperationLog, s_defaults.EmbedOperationLog),
            PartNaming = Set(options.PartNaming, s_defaults.PartNaming),
            Macros = Set(options.Macros, s_defaults.Macros),
            StrictContent = Set(options.StrictContent, s_defaults.StrictContent),
            ImageDeduplication = Set(options.ImageDeduplication, s_defaults.ImageDeduplication),
            DiscardImageEditingData = Set(options.DiscardImageEditingData, s_defaults.DiscardImageEditingData),
            MathFallback = options.MathFallback,
            SmartArtDrawing = Set(options.SmartArtDrawing, s_defaults.SmartArtDrawing),
            Zip64 = Set(options.Zip64, s_defaults.Zip64),
            Compression = Set(options.Compression, s_defaults.Compression),
        };
    }

    /// <summary>Reads a request from JSON: the text is checked against the published schema first.</summary>
    /// <param name="json">The JSON text.</param>
    /// <param name="request">The request, or <see langword="null"/> when there are errors.</param>
    /// <param name="errors">What is wrong with the text; empty when it was read. <see cref="Validate"/> is not part of it.</param>
    /// <returns><see langword="true"/> when the request was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    public static bool TryParse(string json, [NotNullWhen(true)] out PptxSaveRequest? request, out IReadOnlyList<OpError> errors)
    {
        ArgumentNullException.ThrowIfNull(json);
        request = null;
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { AllowDuplicateProperties = false });
            JsonSchemaValidationResult result = PptxSaveRequestJson.Schema.Validate(document.RootElement);
            if (!result.IsValid)
            {
                var found = new OpError[result.Violations.Count];
                for (int i = 0; i < found.Length; i++)
                {
                    JsonSchemaViolation violation = result.Violations[i];
                    found[i] = new OpError(violation.Code, null, null, violation.InstancePointer, violation.Message, null, violation.Expected, violation.Found, violation.Hint);
                }

                errors = found;
                return false;
            }

            request = document.RootElement.Deserialize(PptxSaveRequestJsonContext.Default.PptxSaveRequest)!;
            errors = [];
            return true;
        }
        catch (JsonException)
        {
            errors = [new OpError(PsaCodes.SchemaViolation, null, null, string.Empty, PsaCodes.Format(PsaCodes.SchemaViolation, "The save request is not valid JSON."), null, [], null, null)];
            return false;
        }
    }

    /// <summary>Writes the request as JSON, without the members that are <see langword="null"/>.</summary>
    /// <returns>The JSON text, which <see cref="TryParse"/> reads.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, PptxSaveRequestJsonContext.Default.PptxSaveRequest);
    }

    /// <summary>Gives the options of the request, with the defaults for what it leaves out.</summary>
    /// <returns>The options.</returns>
    public PptxSaveOptions ToOptions()
    {
        return new PptxSaveOptions
        {
            Conformance = Conformance ?? s_defaults.Conformance,
            Thumbnail = Thumbnail ?? s_defaults.Thumbnail,
            ForceRewrite = ForceRewrite ?? s_defaults.ForceRewrite,
            EmbedOperationLog = EmbedOperationLog ?? s_defaults.EmbedOperationLog,
            PartNaming = PartNaming ?? s_defaults.PartNaming,
            Macros = Macros ?? s_defaults.Macros,
            StrictContent = StrictContent ?? s_defaults.StrictContent,
            ImageDeduplication = ImageDeduplication ?? s_defaults.ImageDeduplication,
            DiscardImageEditingData = DiscardImageEditingData ?? s_defaults.DiscardImageEditingData,
            MathFallback = MathFallback,
            SmartArtDrawing = SmartArtDrawing ?? s_defaults.SmartArtDrawing,
            Zip64 = Zip64 ?? s_defaults.Zip64,
            Compression = Compression ?? s_defaults.Compression,
        };
    }

    /// <summary>Checks the options against the format and, when it is given, against the presentation.</summary>
    /// <param name="presentation">The presentation to save, or <see langword="null"/> to check the request alone. It is not changed, and its macro project is not parsed.</param>
    /// <returns>
    /// The errors, none when the save can run: <c>PSA2102</c> for a format outside the PPTX family and for each option that the format has no use for, and <c>PSA2101</c> when
    /// the presentation has macros, <see cref="Macros"/> is <see cref="MacroPolicy.Fail"/> and the format has no macros.
    /// </returns>
    public IReadOnlyList<OpError> Validate(Presentation? presentation = null)
    {
        if (!PptxVariants.IsPptxFamily(Format))
        {
            return [Error(OptionNotValidForFormat, "/format", FormattableString.Invariant($"The format {Format} is not of the PPTX family."), s_formatNames, Format.ToString())];
        }

        var errors = new List<OpError>();
        if (Format == DocumentFormat.PptxFlatXml)
        {
            CheckFlat(Thumbnail is null ? null : JsonNamingPolicy.CamelCase.ConvertName(Thumbnail.Value.ToString()), "thumbnail", "has no thumbnail");
            CheckFlat(Zip64 is null ? null : JsonNamingPolicy.CamelCase.ConvertName(Zip64.Value.ToString()), "zip64", "is not a ZIP file");
            CheckFlat(Compression is null ? null : JsonNamingPolicy.CamelCase.ConvertName(Compression.Value.ToString()), "compression", "is not a ZIP file");
        }

        if (Macros == MacroPolicy.Fail
            && presentation is not null
            && !PptxWriter.ResolveVariant(Format, presentation.SourceFormat ?? DocumentFormat.Unknown).IsMacroEnabled
            && (presentation.IsVbaProjectUntouched || presentation.VbaProject is not null))
        {
            errors.Add(Error(MacroContentRejected, "/macros", null, ["dropWithWarning"], "fail"));
        }

        return errors;

        void CheckFlat(string? value, string member, string reason)
        {
            if (value is not null)
            {
                errors.Add(Error(OptionNotValidForFormat, "/" + member, "The option " + member + " is not valid for the format xml: a flat XML file " + reason + ".", [], value));
            }
        }
    }

    private static T? Set<T>(T value, T initial)
        where T : struct
    {
        return EqualityComparer<T>.Default.Equals(value, initial) ? null : value;
    }

    private static OpError Error(string code, string pointer, string? detail, IReadOnlyList<string> expected, string? found)
    {
        return new OpError(code, null, null, pointer, PsaCodes.Format(code, detail), null, expected, found, null);
    }
}

/// <summary>The names of the formats in a <see cref="PptxSaveRequest"/>: the extensions of the files.</summary>
internal static class PptxSaveFormats
{
    private static readonly (string Name, DocumentFormat Format)[] s_all =
    [
        ("pptx", DocumentFormat.Pptx),
        ("pptm", DocumentFormat.Pptm),
        ("ppsx", DocumentFormat.Ppsx),
        ("ppsm", DocumentFormat.Ppsm),
        ("potx", DocumentFormat.Potx),
        ("potm", DocumentFormat.Potm),
        ("xml", DocumentFormat.PptxFlatXml),
    ];

    /// <summary>Gets the names in the order of the specification.</summary>
    internal static IEnumerable<string> Names => Array.ConvertAll(s_all, static item => item.Name);

    /// <summary>Finds the format of a name.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The format, or <see langword="null"/>.</returns>
    internal static DocumentFormat? Find(string? name)
    {
        foreach ((string candidate, DocumentFormat format) in s_all)
        {
            if (candidate == name)
            {
                return format;
            }
        }

        return null;
    }

    /// <summary>Finds the name of a format.</summary>
    /// <param name="format">The format.</param>
    /// <returns>The name, or <see langword="null"/> when the format is not of the PPTX family.</returns>
    internal static string? NameOf(DocumentFormat format)
    {
        foreach ((string name, DocumentFormat candidate) in s_all)
        {
            if (candidate == format)
            {
                return name;
            }
        }

        return null;
    }
}

/// <summary>Reads and writes <see cref="PptxSaveRequest.Format"/>.</summary>
internal sealed class PptxSaveFormatConverter : JsonConverter<DocumentFormat>
{
    /// <inheritdoc/>
    public override DocumentFormat Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return PptxSaveFormats.Find(reader.TokenType == JsonTokenType.String ? reader.GetString() : null) ?? throw new JsonException("The format is not one of the PPTX family.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, DocumentFormat value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStringValue(PptxSaveFormats.NameOf(value) ?? throw new JsonException("The format is not one of the PPTX family."));
    }
}

/// <summary>The published schema of <see cref="PptxSaveRequest"/> and what its generation adds to the shape of the type.</summary>
internal static class PptxSaveRequestJson
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "pptx-save-request";

    private static readonly Lazy<JsonSchemaValidator> s_schema = new(static () =>
    {
        _ = AgentSchemas.TryGetText(SchemaName, out string? text);
        using var document = JsonDocument.Parse(text!);
        return JsonSchemaValidator.Create(document.RootElement);
    });

    /// <summary>Gets the validator of the embedded schema.</summary>
    internal static JsonSchemaValidator Schema => s_schema.Value;

    /// <summary>Adds the constraints of the request.</summary>
    /// <param name="constraints">The constraints to add to.</param>
    /// <returns>Both together.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                new(typeof(PptxSaveRequest), "format", """{ "type": "string", "enum": [ "pptx", "pptm", "ppsx", "ppsm", "potx", "potm", "xml" ], "description": "The file format; xml is the flat XML form of a presentation." }"""),
                Describe("conformance", "The conformance class of the output. asLoaded, the default, keeps the class of the source and is transitional for a new deck."),
                Describe("thumbnail", "What happens to the thumbnail of the first slide; the default is regenerateWhenAvailable. Not valid with the format xml."),
                Describe("forceRewrite", "Write every part again, also the unchanged ones that are copied by default."),
                Describe("partNaming", "Keep the part names of the source, the default, or number the parts anew."),
                Describe("macros", "What happens to macros when the format has none: drop them with a warning, the default, or refuse the save."),
                Describe("strictContent", "What happens to content that the strict class does not allow: drop it with a warning, the default, or refuse the save."),
                Describe("imageDeduplication", "Whether equal images share one part."),
                Describe("discardImageEditingData", "Leave out the data that undoes picture effects."),
                Describe("mathFallback", "What programs that do not read equations show for a new or changed equation: a picture, the equation as linear text, or nothing. The default is picture when the pictures can be made, and linearText otherwise."),
                Describe("smartArtDrawing", "What is saved as the shapes of a created or edited SmartArt diagram, which programs without a SmartArt layout engine show: regenerate, the default, lays the diagram out again; keepStale keeps the old shapes; omit leaves them out for every diagram."),
                Describe("zip64", "When the ZIP64 records are written; the default is ifNecessary. Not valid with the format xml."),
                Describe("compression", "The compression of the ZIP entries; the default is optimal. Not valid with the format xml."),
            ]));
    }

    private static SchemaConstraint Describe(string property, string description)
    {
        return new SchemaConstraint(typeof(PptxSaveRequest), property, "{ \"description\": \"" + description + "\" }");
    }

    /// <summary>The names of an enumeration in camel case, never its numbers.</summary>
    /// <typeparam name="T">The enumeration.</typeparam>
    internal sealed class Names<T>() : JsonStringEnumConverter<T>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        where T : struct, Enum;
}

/// <summary>The source-generated metadata of <see cref="PptxSaveRequest"/>.</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    GenerationMode = JsonSourceGenerationMode.Metadata,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Converters =
    [
        typeof(PptxSaveRequestJson.Names<OoxmlConformance>), typeof(PptxSaveRequestJson.Names<ThumbnailPolicy>), typeof(PptxSaveRequestJson.Names<PartNamingPolicy>),
        typeof(PptxSaveRequestJson.Names<MacroPolicy>), typeof(PptxSaveRequestJson.Names<StrictContentPolicy>), typeof(PptxSaveRequestJson.Names<ImageDeduplication>),
        typeof(PptxSaveRequestJson.Names<MathFallbackPolicy>), typeof(PptxSaveRequestJson.Names<SmartArtSavePolicy>), typeof(PptxSaveRequestJson.Names<Zip64Mode>), typeof(PptxSaveRequestJson.Names<CompressionLevel>),
    ])]
[JsonSerializable(typeof(PptxSaveRequest))]
internal sealed partial class PptxSaveRequestJsonContext : JsonSerializerContext;
