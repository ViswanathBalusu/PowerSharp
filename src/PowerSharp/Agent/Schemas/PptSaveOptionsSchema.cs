// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The published schema of <see cref="PreviewConversionOptions"/>, the <c>pptSaveOptions</c> of agents (spec 22 section 12.2, FR-PPT-502), and the check of values: what is wrong is
/// <c>PSA2202</c> with the place, what is expected and what was found (FR-PPT-503).
/// </summary>
/// <remarks>
/// <see cref="PptSaveOptions.MediaLinks"/> and <see cref="PptSaveOptions.ReportCollector"/> are matters of the host and have no member.
/// </remarks>
internal static class PptSaveOptionsSchema
{
    internal const string InvalidValue = "PSA2202";
    internal const string LossRejected = "PSA2203";

    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "ppt-save-options";

    private static readonly Lazy<JsonSchemaValidator> s_schema = new(static () =>
    {
        _ = AgentSchemas.TryGetText(SchemaName, out string? text);
        using var document = JsonDocument.Parse(text!);
        return JsonSchemaValidator.Create(document.RootElement);
    });

    /// <summary>Reads the options from JSON and checks them.</summary>
    /// <param name="json">The JSON object.</param>
    /// <param name="options">The options, or <see langword="null"/> when there are errors.</param>
    /// <param name="errors">What is wrong, all of it <see cref="InvalidValue"/>, with JSON Pointers from the object on; empty when a save can use the options.</param>
    /// <returns><see langword="true"/> when the options were read.</returns>
    internal static bool TryRead(JsonElement json, [NotNullWhen(true)] out PreviewConversionOptions? options, out IReadOnlyList<OpError> errors)
    {
        options = null;
        JsonSchemaValidationResult result = s_schema.Value.Validate(json);
        if (!result.IsValid)
        {
            errors = [.. result.Violations.Select(static found => new OpError(InvalidValue, null, null, found.InstancePointer, found.Message, null, found.Expected, found.Found, found.Hint))];
            return false;
        }

        PreviewConversionOptions read = json.Deserialize(PptSaveOptionsJsonContext.Default.PreviewConversionOptions)!;
        errors = Validate(read);
        options = errors.Count == 0 ? read : null;
        return options is not null;
    }

    /// <summary>Checks the values that the schema leaves open.</summary>
    /// <param name="options">The options.</param>
    /// <returns>The errors, with JSON Pointers from the options on; none when a save can use them.</returns>
    internal static IReadOnlyList<OpError> Validate(PreviewConversionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var errors = new List<OpError>();
        if (options.LossPolicy is { } policy && !PreviewConversionOperations.PolicyNames.Contains(policy, StringComparer.Ordinal))
        {
            string found = MessageText.Sanitize(policy);
            errors.Add(new OpError(InvalidValue, null, null, "/lossPolicy", "'" + found + "' is not a loss policy.", null, PreviewConversionOperations.PolicyNames, found, "Use one of the listed policies."));
        }

        if (options.RootStorageClassId is { } id && !Guid.TryParse(id, out _))
        {
            errors.Add(new OpError(
                InvalidValue, null, null, "/rootStorageClassId", "The class identifier of the root storage is not a GUID.", null, ["a GUID, such as 64818d10-4f9b-11cf-86ea-00aa00b929e8"], MessageText.Sanitize(id),
                "Give a GUID, or leave the option out."));
        }

        return errors;
    }

    /// <summary>Adds the descriptions of the options.</summary>
    /// <param name="constraints">The constraints to add to.</param>
    /// <returns>Both together.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        ArgumentNullException.ThrowIfNull(constraints);
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe("writeRoundTripRecords", "Write the records from which newer versions of PowerPoint read back what the format cannot say; true by default."),
                Describe("writeLegacyAnimation", "Write the animation settings of PowerPoint 97 too; true by default."),
                Describe("compressMetafiles", "Compress EMF, WMF and PICT pictures; true by default."),
                Describe("compressEmbeddedStorages", "Compress embedded objects and the macro project; true by default."),
                Describe("writeThumbnail", "Write a picture of the first slide; true by default."),
                Describe("embedFonts", "Embed the fonts that allow it; false by default."),
                Describe("preserveDowngradedOoxml", "Keep the PPTX package that the deck came from inside the file; false by default."),
            ]));
    }

    private static SchemaConstraint Describe(string property, string description)
    {
        return new SchemaConstraint(typeof(PreviewConversionOptions), property, "{ \"description\": \"" + description + "\" }");
    }
}

/// <summary>The source-generated metadata of the options as a document of their own.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(PreviewConversionOptions))]
internal sealed partial class PptSaveOptionsJsonContext : JsonSerializerContext;
