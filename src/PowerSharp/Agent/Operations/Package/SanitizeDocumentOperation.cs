// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Sanitization;

namespace PowerSharp.AgentInterface.Operations.Package;

/// <summary>
/// Removes hidden data, personal data and active content of the selected categories (<c>sanitizeDocument</c>, FR-ENH-082). The result says how much of each category was
/// removed and where, and what could not be removed; it never shows what was there. A dry run reports the same and changes nothing.
/// </summary>
public sealed record SanitizeDocumentOperation() : DeckOperation("sanitizeDocument")
{
    /// <summary>Gets the categories to remove, by the names of <see cref="SanitizeCategory"/> in camel case.</summary>
    public required IReadOnlyList<string> Categories { get; init; }

    /// <summary>Gets regular expressions that <c>piiRedaction</c> redacts besides the built-in kinds; they run without backtracking.</summary>
    public IReadOnlyList<string>? PiiPatterns { get; init; }

    /// <summary>Gets the text that stands for a redacted value, <c>[redacted]</c> when absent.</summary>
    public string? Mask { get; init; }
}

internal static class SanitizeDocumentOperations
{
    private const string UnknownCategory = "PSA4005";
    private const int MaxMaskLength = 64;

    /// <summary>The names of the categories, in the order of the enumeration.</summary>
    internal static readonly string[] Names = [.. Enum.GetNames<SanitizeCategory>().Select(JsonNamingPolicy.CamelCase.ConvertName)];

    private static readonly SanitizeCategory[] s_values = Enum.GetValues<SanitizeCategory>();

    /// <summary>The name that the operation has for a category.</summary>
    /// <param name="category">The category.</param>
    /// <returns>The name.</returns>
    internal static string NameOf(SanitizeCategory category)
    {
        return Names[Array.IndexOf(s_values, category)];
    }

    public static void Validate(SanitizeDocumentOperation operation, ValidationContext context)
    {
        if (operation.Categories.Count == 0)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/categories", "Name at least one category to remove.", null, Names, "0", "Give one or more categories.");
        }

        for (int i = 0; i < operation.Categories.Count; i++)
        {
            string name = operation.Categories[i];
            if (!Names.Contains(name, StringComparer.Ordinal))
            {
                context.Report(
                    UnknownCategory,
                    "/categories/" + i.ToString(CultureInfo.InvariantCulture),
                    "'" + MessageText.Sanitize(name) + "' is not a sanitize category.",
                    null,
                    Names,
                    MessageText.Sanitize(name),
                    "Use one of the listed names.");
            }
        }

        if (operation.Mask is { Length: 0 or > MaxMaskLength } mask)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/mask", "The mask has 1 to 64 characters.", null, ["1 to 64 characters"], mask.Length.ToString(CultureInfo.InvariantCulture), "Give a shorter mask or omit it.");
        }

        // One pattern at a time, so that the error names the one that is wrong. The message does not quote it.
        for (int i = 0; i < (operation.PiiPatterns?.Count ?? 0); i++)
        {
            try
            {
                new PiiRedactionOptions { Kinds = [], Patterns = [operation.PiiPatterns![i]] }.Validate();
            }
            catch (ArgumentException)
            {
                context.Report(
                    PsaCodes.ValueOutOfRange,
                    "/piiPatterns/" + i.ToString(CultureInfo.InvariantCulture),
                    "The pattern is not a regular expression that runs without backtracking.",
                    null,
                    ["a regular expression without backreferences, lookarounds and atomic groups"],
                    null,
                    "Correct the pattern.");
            }
        }
    }

    public static void Apply(SanitizeDocumentOperation operation, ApplyContext context)
    {
        var redaction = new PiiRedactionOptions { Patterns = operation.PiiPatterns ?? [], Mask = operation.Mask ?? PiiRedactionOptions.DefaultMask };
        var options = new SanitizeOptions
        {
            Categories = [.. operation.Categories.Select(static name => s_values[Array.IndexOf(Names, name)]).Distinct()],
            PiiRedaction = redaction,
        };
        SanitizeResult result = Sanitizer.Run(context.Presentation, options, context.IsDryRun, context.Scope.Cancellation);
        if (result.Removals.Count > 0)
        {
            context.ReportChanged(ElementRef.Deck);
        }

        context.ReportData(ToData(result));
    }

    private static JsonElement ToData(SanitizeResult result)
    {
        var removed = new JsonArray();
        foreach (IGrouping<SanitizeCategory, SanitizeRemoval> group in result.Removals.GroupBy(static removal => removal.Category))
        {
            JsonObject item = Item(group.Key, null, group.SelectMany(static removal => removal.Refs), group.SelectMany(static removal => removal.PartNames), group.Sum(static removal => removal.BytesFreed));
            string[] notes = [.. group.Select(static removal => removal.Note).OfType<string>().Distinct(StringComparer.Ordinal)];
            if (notes.Length > 0)
            {
                item["note"] = string.Join(' ', notes);
            }

            removed.Add((JsonNode)item);
        }

        var kept = new JsonArray();
        foreach (SanitizeRemainder item in result.NotRemoved)
        {
            kept.Add((JsonNode)Item(item.Category, item.Reason, item.Refs, item.PartNames, 0));
        }

        return JsonElement.Parse(new JsonObject { ["removed"] = removed, ["notRemoved"] = kept, ["bytesFreed"] = result.BytesFreed }.ToJsonString());
    }

    private static JsonObject Item(SanitizeCategory category, string? reason, IEnumerable<ElementRef> refs, IEnumerable<string> partNames, long bytes)
    {
        var item = new JsonObject { ["category"] = NameOf(category) };
        if (reason is not null)
        {
            item["reason"] = reason;
        }

        string[] places = [.. refs.Select(static reference => reference.ToString()).Distinct(StringComparer.Ordinal)];
        if (places.Length > 0)
        {
            item["refs"] = Texts(places);
        }

        string[] parts = [.. partNames.Distinct(StringComparer.Ordinal)];
        if (parts.Length > 0)
        {
            item["parts"] = Texts(parts);
        }

        if (bytes > 0)
        {
            item["bytesFreed"] = bytes;
        }

        return item;
    }

    private static JsonArray Texts(string[] values)
    {
        return new JsonArray([.. values.Select(static value => (JsonNode)JsonValue.Create(value))]);
    }
}
