// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Ai;

/// <summary>The JSON Schema of the answers of one feature: it goes with the call, and the answer is checked against it (FR-AIS-070, FR-AIS-153).</summary>
internal sealed class StructuredResponses
{
    private const int MaxErrors = 20;

    private readonly ChatResponseFormatJson _format;
    private readonly JsonSchemaValidator _validator;

    /// <summary>Makes the checks of a schema.</summary>
    /// <param name="name">The name of the schema, in letters, digits and underscores.</param>
    /// <param name="schema">The schema.</param>
    internal StructuredResponses(string name, JsonElement schema)
    {
        _format = ChatResponseFormat.ForJsonSchema(schema, name);
        _validator = JsonSchemaValidator.Create(schema);
    }

    /// <summary>Makes the settings of a call that asks for such an answer.</summary>
    internal ChatOptions CreateChatOptions(AiFeatureOptions options)
    {
        ChatOptions made = options.CreateChatOptions();
        if (options.SendResponseFormat)
        {
            made.ResponseFormat = _format;
        }

        return made;
    }

    /// <summary>Reads an answer.</summary>
    /// <param name="text">The text of the model.</param>
    /// <param name="value">The value when it fits the schema.</param>
    /// <returns>The errors, each with its place; none when the answer fits.</returns>
    internal IReadOnlyList<string> Read(string text, out JsonElement value)
    {
        value = default;
        JsonElement read;
        try
        {
            read = JsonElement.Parse(WithoutFence(text));
        }
        catch (JsonException)
        {
            return ["/: The answer is not one JSON value."];
        }

        JsonSchemaValidationResult result = _validator.Validate(read);
        if (result.IsValid)
        {
            value = read;
            return [];
        }

        return [.. result.Violations.Take(MaxErrors).Select(static error =>
            (error.InstancePointer.Length == 0 ? "/" : error.InstancePointer) + ": " + error.Message + (error.Expected.Count == 0 ? string.Empty : " Expected: " + string.Join(", ", error.Expected.Take(MaxErrors)) + "."))];
    }

    // Small models put JSON into a code fence whatever they are told.
    private static string WithoutFence(string text)
    {
        string trimmed = text.Trim();
        int line = trimmed.IndexOf('\n', StringComparison.Ordinal);
        return line > 0 && trimmed.Length > line + 3 && trimmed.StartsWith("```", StringComparison.Ordinal) && trimmed.EndsWith("```", StringComparison.Ordinal) ? trimmed[(line + 1)..^3] : trimmed;
    }
}
