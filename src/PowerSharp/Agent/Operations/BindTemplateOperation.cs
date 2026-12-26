// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Binding;
using PowerSharp.Enhancements;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Fills the template that is open from JSON data (<c>bindTemplate</c>, spec 40 section 12, FR-ENH-053); the same as <see cref="TemplateBinding.Bind"/> with
/// <see cref="BindOptions.InPlace"/>. <see cref="RunAsNewDeck"/> leaves the template as it is and makes a new deck.
/// </summary>
public sealed record BindTemplateOperation() : DeckOperation("bindTemplate")
{
    /// <summary>Gets the data, an object or an array. Its texts are inserted as they are and never read as tags.</summary>
    public required JsonElement Data { get; init; }

    /// <summary>Gets the culture of numbers and dates as a language tag such as <c>de-DE</c>, or <see langword="null"/> for the invariant culture.</summary>
    public string? Culture { get; init; }

    /// <summary>Gets what happens to paths without a value, or <see langword="null"/> to keep their tags.</summary>
    [JsonConverter(typeof(UnresolvedPolicyConverter))]
    public UnresolvedPolicy? Unresolved { get; init; }

    /// <summary>Gets how pictures fill their frame when their marker does not say it, or <see langword="null"/> for the whole image.</summary>
    [JsonConverter(typeof(BindingPictureFitConverter))]
    public BindingPictureFit? Fit { get; init; }

    /// <summary>Gets a JSON schema that the data must follow, such as the one that <c>extractBindingSchema</c> gives, or <see langword="null"/>.</summary>
    public JsonElement? Schema { get; init; }

    /// <summary>Gets a lower limit of generated paragraphs, or <see langword="null"/> for that of the host.</summary>
    public int? MaxGeneratedParagraphs { get; init; }

    /// <summary>Gets a lower limit of generated slides, or <see langword="null"/> for that of the host.</summary>
    public int? MaxGeneratedSlides { get; init; }

    /// <summary>Gets a lower limit of nested blocks, or <see langword="null"/> for that of the host.</summary>
    public int? MaxNestingDepth { get; init; }

    /// <summary>Gets what the caller in this process adds, which JSON cannot say.</summary>
    [JsonIgnore]
    internal BindTemplateHost? Host { get; init; }

    /// <summary>
    /// Binds a copy of an open template and gives the new deck to the host (<c>bindTemplate</c> with <c>asNewDeck</c>, FR-ENH-904). The template and its version stay as they are.
    /// </summary>
    /// <param name="template">The handle of the template.</param>
    /// <param name="operation">What to bind.</param>
    /// <param name="findDeck">Returns the open deck of a handle, or <see langword="null"/>.</param>
    /// <param name="keepDeck">Keeps the new deck, which it then owns, and returns its handle. It is called at most once, and neither after an error nor for a dry run.</param>
    /// <param name="options">The limits, the layout services and the image resolver of the host, or <see langword="null"/>. What <paramref name="operation"/> says goes before it.</param>
    /// <param name="dryRun">Whether the binding is only tried: the result then has neither a handle nor slides.</param>
    /// <returns>
    /// The handle, the report (what the operation says as its data) and the slides, or the first error with a report that lists all of them: <c>PSA4002</c>, <c>PSA4003</c>, or
    /// <c>PSA4010</c> when the template is not open.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="operation"/>, <paramref name="findDeck"/> or <paramref name="keepDeck"/> is <see langword="null"/>.</exception>
    public static NewDeckResult RunAsNewDeck(
        string? template,
        BindTemplateOperation operation,
        Func<string, Presentation?> findDeck,
        Func<Presentation, string> keepDeck,
        BindOptions? options = null,
        bool dryRun = false)
    {
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(findDeck);
        ArgumentNullException.ThrowIfNull(keepDeck);
        if (string.IsNullOrEmpty(template) || findDeck(template) is not { IsDisposed: false } source)
        {
            return NewDeckResult.Failed("PSA4010", "/template", PsaCodes.Format("PSA4010", "The handle is '" + MessageText.Sanitize(template ?? string.Empty) + "'."));
        }

        if ((TemplateBinder.FindBrokenText(operation.Data, "/data") ?? (operation.Schema is { } schema ? TemplateBinder.FindBrokenText(schema, "/schema") : null)) is { } broken)
        {
            return NewDeckResult.Failed(broken.Code, broken.JsonPointer, broken.Message, BindTemplateOperations.Describe([broken]));
        }

        var host = new BindTemplateHost(options ?? BindOptions.Default, IsTyped: false);
        Presentation? copy = TemplateBinder.Copy(source);
        try
        {
            ApplyResult result = new OperationEngine(OperationRegistry.Core).Apply(copy, [operation with { Host = host }], host.ApplyOptions);
            if (!result.Succeeded)
            {
                OpError error = result.Errors[0];
                return NewDeckResult.Failed(error.Code, BindTemplateOperations.PointerInOperation(error), error.Message, BindTemplateOperations.Describe(result.Errors));
            }

            if (dryRun)
            {
                return NewDeckResult.Checked();
            }

            Presentation made = copy;
            copy = null;
            return NewDeckResult.Keep(made, result.Operations[0].Data?.GetRawText(), keepDeck);
        }
        finally
        {
            copy?.Dispose();
        }
    }
}

/// <summary>What a caller in this process gives to one binding, and what it gets back.</summary>
/// <param name="Options">The options.</param>
/// <param name="IsTyped">Whether the options are all there is to say; else the members of the operation go before them.</param>
internal sealed record BindTemplateHost(BindOptions Options, bool IsTyped)
{
    /// <summary>Gets or sets what the binding did.</summary>
    public BindingReport? Report { get; set; }

    /// <summary>Gets the options of the engine.</summary>
    public ApplyOptions ApplyOptions => new(ReturnDiff: false, Lint: false) { Layout = Options.Layout };
}

internal sealed class UnresolvedPolicyConverter() : JsonStringEnumConverter<UnresolvedPolicy>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class BindingPictureFitConverter() : JsonStringEnumConverter<BindingPictureFit>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>The operations of template binding.</summary>
internal sealed class BindingOperationModule : IOperationModule
{
    private BindingOperationModule()
    {
    }

    internal static BindingOperationModule Instance => LazyInitializer.EnsureInitialized(ref field, static () => new BindingOperationModule());

    public string Name => "PowerSharp.Binding";

    // Not idempotent and not destructive: the tags are gone after the first time, and what a user wrote beside them stays.
    public IReadOnlyList<OperationDescriptor> Operations { get; } =
    [
        new OperationDescriptor<BindTemplateOperation>(
            "bindTemplate", "Deck", OperationFlags.None, BindingOperationJsonContext.Default.BindTemplateOperation,
            static () => Schema("bindTemplate"), BindTemplateOperations.Validate, BindTemplateOperations.Apply),
    ];

    private static JsonElement Schema(string name)
    {
        return AgentSchemas.TryGetText("operations/" + name, out string? text)
            ? JsonElement.Parse(text)
            : throw new InvalidOperationException("The schema of operation '" + name + "' is not embedded in the assembly.");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BindTemplateOperation))]
internal sealed partial class BindingOperationJsonContext : JsonSerializerContext;

/// <summary>What the schema of <c>bindTemplate</c> says beyond its types.</summary>
internal static class BindingSchemaConstraints
{
    internal static SchemaConstraints AddTo(SchemaConstraints core)
    {
        SchemaConstraint[] constraints =
        [
            new(typeof(BindTemplateOperation), null, """{ "examples": [ { "op": "bindTemplate", "data": { "customer": { "name": "Contoso" }, "items": [ { "name": "Widget", "price": 9.5 } ] }, "culture": "en-US", "unresolved": "error" } ] }"""),
            new(typeof(BindTemplateOperation), "data", """{ "type": ["object", "array"], "description": "The data that extractBindingSchema describes. Texts are inserted literally." }"""),
            new(typeof(BindTemplateOperation), "culture", """{ "minLength": 1, "maxLength": 85, "description": "Language tag for the number and date filters, such as de-DE; the invariant culture when absent." }"""),
            new(typeof(BindTemplateOperation), "unresolved", """{ "description": "What happens to paths without a value: keep the tag (the default), blank, or error." }"""),
            new(typeof(BindTemplateOperation), "fit", """{ "description": "How pictures fill their frame when their marker does not say it; contain when absent." }"""),
            new(typeof(BindTemplateOperation), "schema", """{ "type": ["object", "null"], "description": "A schema that the data must follow, such as that of extractBindingSchema; a required path without a value then fails." }"""),
            new(typeof(BindTemplateOperation), "maxGeneratedParagraphs", """{ "minimum": 1, "description": "Lowers the limit of the host, 10000 by default." }"""),
            new(typeof(BindTemplateOperation), "maxGeneratedSlides", """{ "minimum": 1, "description": "Lowers the limit of the host, 1000 by default." }"""),
            new(typeof(BindTemplateOperation), "maxNestingDepth", """{ "minimum": 1, "description": "Lowers the limit of the host, 16 by default." }"""),
        ];

        return SchemaConstraints.Create(core.Definitions, [.. core.Constraints, .. constraints]);
    }
}

/// <summary>Validates and applies <c>bindTemplate</c>.</summary>
internal static class BindTemplateOperations
{
    // The data of a result names this many paths and shapes; the counts cover all of them.
    internal const int MaxListed = 50;

    public static void Validate(BindTemplateOperation operation, ValidationContext context)
    {
        if (operation.Host is { IsTyped: true })
        {
            return;
        }

        EnhancementLimits limits = (operation.Host?.Options ?? BindOptions.Default).Limits;
        CheckLimit(operation.MaxGeneratedParagraphs, limits.MaxGeneratedParagraphs, "/maxGeneratedParagraphs");
        CheckLimit(operation.MaxGeneratedSlides, limits.MaxGeneratedSlides, "/maxGeneratedSlides");
        CheckLimit(operation.MaxNestingDepth, limits.MaxBindingNestingDepth, "/maxNestingDepth");
        if (operation.Culture is { } name && FindCulture(name) is null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/culture", PsaCodes.Format(PsaCodes.SchemaViolation, "'" + MessageText.Sanitize(name) + "' is not a culture that this computer knows."),
                expected: ["a language tag such as en-US"], found: MessageText.Sanitize(name));
        }

        void CheckLimit(int? value, int most, string pointer)
        {
            if (value is { } number && (number < 1 || number > most))
            {
                context.Report(
                    PsaCodes.ValueOutOfRange, pointer, PsaCodes.Format(PsaCodes.ValueOutOfRange, "An operation can lower a limit of the host but not raise it."),
                    expected: [string.Create(CultureInfo.InvariantCulture, $"1 to {most}")], found: number.ToString(CultureInfo.InvariantCulture));
            }
        }
    }

    public static void Apply(BindTemplateOperation operation, ApplyContext context)
    {
        BindOptions options = ToOptions(operation, context);
        BindingReport report = TemplateBinder.Bind(context.Presentation, operation.Data, options, node => context.ReportChanging(ElementRef.Of(node)), context.Scope.Cancellation);
        Report(report.CreatedSlides, context.ReportCreated);
        Report(report.ChangedShapes, context.ReportChanged);
        Report(report.RemovedSlides, context.ReportDeleted);
        Report(report.RemovedShapes, context.ReportDeleted);
        foreach (UnresolvedBinding unresolved in report.Unresolved.Take(MaxListed))
        {
            context.ReportWarning(EnhancementCodes.UnresolvedBindingPath, "/data", "The data has no value for the path '" + MessageText.Sanitize(unresolved.Path) + "'.", unresolved.Ref);
        }

        context.ReportData(FontEmbeddingOperations.ToData(ToJson(report)));
        operation.Host?.Report = report;

        static void Report(IReadOnlyList<ElementRef> references, Action<ElementRef> report)
        {
            foreach (ElementRef reference in references)
            {
                report(reference);
            }
        }
    }

    /// <summary>Writes the options of a typed call as an operation, so that a log of operations says the same.</summary>
    internal static BindTemplateOperation ToOperation(JsonElement data, BindTemplateHost host)
    {
        BindOptions options = host.Options;
        EnhancementLimits limits = options.Limits;
        return new BindTemplateOperation
        {
            Data = data,
            Culture = options.Culture.Name.Length > 0 ? options.Culture.Name : null,
            Unresolved = options.Unresolved,
            Fit = options.PictureFit,
            Schema = options.Schema,
            MaxGeneratedParagraphs = Changed(limits.MaxGeneratedParagraphs, EnhancementLimits.DefaultMaxGeneratedParagraphs),
            MaxGeneratedSlides = Changed(limits.MaxGeneratedSlides, EnhancementLimits.DefaultMaxGeneratedSlides),
            MaxNestingDepth = Changed(limits.MaxBindingNestingDepth, EnhancementLimits.DefaultMaxBindingNestingDepth),
            Host = host,
        };

        static int? Changed(int value, int standard)
        {
            return value == standard ? null : value;
        }
    }

    /// <summary>Gets the JSON Pointer of an error in the operation, without its place in the batch.</summary>
    internal static string PointerInOperation(OpError error)
    {
        string batch = error.OperationIndex is { } index ? OpError.PointerOf(index) : string.Empty;
        return error.JsonPointer.StartsWith(batch, StringComparison.Ordinal) ? error.JsonPointer[batch.Length..] : error.JsonPointer;
    }

    /// <summary>Lists errors as JSON.</summary>
    internal static string Describe(IReadOnlyList<OpError> errors)
    {
        return new JsonObject
        {
            ["errors"] = new JsonArray([.. errors.Select(static error => (JsonNode)new JsonObject
            {
                ["code"] = error.Code,
                ["message"] = error.Message,
                ["ref"] = error.Target,
            })]),
        }.ToJsonString();
    }

    private static CultureInfo? FindCulture(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name, predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            return null;
        }
    }

    private static BindOptions ToOptions(BindTemplateOperation operation, ApplyContext context)
    {
        BindOptions options = operation.Host?.Options ?? new BindOptions { Layout = context.Layout };
        if (operation.Host is not { IsTyped: true })
        {
            options = options with
            {
                Culture = operation.Culture is { } name ? FindCulture(name) ?? options.Culture : options.Culture,
                Unresolved = operation.Unresolved ?? options.Unresolved,
                PictureFit = operation.Fit ?? options.PictureFit,
                Schema = operation.Schema ?? options.Schema,
                Limits = options.Limits with
                {
                    MaxGeneratedParagraphs = operation.MaxGeneratedParagraphs ?? options.Limits.MaxGeneratedParagraphs,
                    MaxGeneratedSlides = operation.MaxGeneratedSlides ?? options.Limits.MaxGeneratedSlides,
                    MaxBindingNestingDepth = operation.MaxNestingDepth ?? options.Limits.MaxBindingNestingDepth,
                },
            };
        }

        // A dry run draws nothing, because its images are thrown away.
        return context.IsDryRun ? options with { Layout = options.Layout with { Images = null, ImageTranscoder = null } } : options;
    }

    private static JsonObject ToJson(BindingReport report)
    {
        var json = new JsonObject
        {
            ["createdSlides"] = report.CreatedSlides.Count,
            ["removedSlides"] = report.RemovedSlides.Count,
            ["unresolvedCount"] = report.Unresolved.Count,
            ["unresolved"] = new JsonArray([.. report.Unresolved.Take(MaxListed).Select(static item => (JsonNode)new JsonObject { ["path"] = item.Path, ["ref"] = item.Ref })]),
            ["overflow"] = report.IsOverflowMeasured ? "measured" : "notMeasured",
        };
        if (report.IsOverflowMeasured)
        {
            json["overflowed"] = new JsonArray([.. report.OverflowedShapes.Take(MaxListed).Select(static item => (JsonNode)JsonValue.Create(item.ToString()))]);
        }

        return json;
    }
}
