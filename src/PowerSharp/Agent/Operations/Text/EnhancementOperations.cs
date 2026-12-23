// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.AgentInterface.Operations.Fonts;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>Gives text that has no language of the document the language of its script (spec 11 section 6.11, FR-TXT-215, FR-TXT-435).</summary>
public sealed record TagLanguagesOperation() : DeckOperation("tagLanguages")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>
    /// Gets BCP 47 tags by the ISO 15924 code of a script, such as <c>Cyrl</c> with <c>uk-UA</c>, that go before the default ones. Latin (<c>Latn</c>) and Han (<c>Hani</c>) have no default, so text in them is
    /// tagged only when the map names them.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Map { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>Puts typographic signs in the place of typewriter ones, by the language of each run (FR-TXT-249, FR-TXT-435).</summary>
public sealed record ApplyTypographyOperation() : DeckOperation("applyTypography")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets a value indicating whether straight quotation marks and apostrophes become those of the language.</summary>
    public bool Quotes { get; init; }

    /// <summary>Gets a value indicating whether two hyphens become an en dash.</summary>
    public bool Dashes { get; init; }

    /// <summary>Gets a value indicating whether three full stops become an ellipsis.</summary>
    public bool Ellipsis { get; init; }

    /// <summary>Gets a value indicating whether French text gets a narrow no-break space before <c>:</c>, <c>;</c>, <c>!</c> and <c>?</c>.</summary>
    public bool FrenchSpacing { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class EnhancementOperations
{
    /// <summary>The corrections that a result lists; the counts are always of all.</summary>
    internal const int MaxListed = 200;

    public static void ValidateTag(TagLanguagesOperation operation, ValidationContext context)
    {
        var seen = new HashSet<Primitives.Unicode.UnicodeScript>();
        foreach ((string code, string tag) in operation.Map ?? LanguageTaggingOptions.Default.Map)
        {
            string pointer = "/map/" + code.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
            if (!ScriptCodes.TryGet(code, out Primitives.Unicode.UnicodeScript script) || !seen.Add(script))
            {
                context.Report(
                    PsaCodes.ValueOutOfRange, "/map", "A key of map is not the ISO 15924 code of a Unicode script, or a script is there twice.", null, ["Latn", "Cyrl", "Arab", "Hani", "Hira"],
                    Primitives.Diagnostics.MessageText.Sanitize(code), "Write each script once, as its four letters, such as Latn or Cyrl.");
                continue;
            }

            _ = TextOperationErrors.CheckLanguage(context, tag ?? string.Empty, pointer);
        }

        CheckScope(context, operation.Target, operation.Targets, operation.OverrideLocks);
    }

    public static void ApplyTag(TagLanguagesOperation operation, ApplyContext context)
    {
        var options = new LanguageTaggingOptions { Map = operation.Map ?? LanguageTaggingOptions.Default.Map };
        int tagged = 0;
        int undecided = 0;
        foreach (IGrouping<TextBody, TextScopeParagraph> body in Bodies(context, operation.Target, operation.Targets))
        {
            TextTargets.Changing(context, body.Key);
            LanguageTaggingResult result = LanguageTagger.Apply(body.Select(static entry => entry.Paragraph), options);
            tagged += result.Tagged;
            undecided += result.Undecided;
            if (result.Tagged > 0)
            {
                context.ReportChanged(TextTargets.RefOf(body.Key));
            }
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["tagged"] = tagged, ["undecided"] = undecided }));
    }

    public static void ValidateTypography(ApplyTypographyOperation operation, ValidationContext context)
    {
        CheckScope(context, operation.Target, operation.Targets, operation.OverrideLocks);
    }

    public static void ApplyTypography(ApplyTypographyOperation operation, ApplyContext context)
    {
        var options = new TypographyOptions { Quotes = operation.Quotes, Dashes = operation.Dashes, Ellipsis = operation.Ellipsis, FrenchSpacing = operation.FrenchSpacing };
        var listed = new JsonArray();
        var counts = new SortedDictionary<TypographyCategory, int>();
        int total = 0;
        foreach (IGrouping<TextBody, TextScopeParagraph> body in Bodies(context, operation.Target, operation.Targets))
        {
            TextTargets.Changing(context, body.Key);
            TypographyResult result = TypographyFixer.Apply(body.Select(static entry => entry.Paragraph), options);
            if (result.Changes.Count == 0)
            {
                continue;
            }

            context.ReportChanged(TextTargets.RefOf(body.Key));
            Paragraph? paragraph = null;
            int start = 0;
            foreach (TypographyChange change in result.Changes)
            {
                counts[change.Category] = counts.GetValueOrDefault(change.Category) + 1;
                if (total++ < MaxListed)
                {
                    if (!ReferenceEquals(paragraph, change.Paragraph))
                    {
                        paragraph = change.Paragraph;
                        start = AgentText.GetParagraphStart(body.Key, body.Key.IndexOf(paragraph));
                    }

                    listed.Add((JsonNode)new JsonObject
                    {
                        ["ref"] = body.Key.GetRange(start + change.Offset, change.After.Length).ToRef().ToString(),
                        ["category"] = NameOf(change.Category),
                        ["before"] = change.Before,
                        ["after"] = change.After,
                    });
                }
            }
        }

        var numbers = new JsonObject();
        foreach ((TypographyCategory category, int count) in counts)
        {
            numbers[NameOf(category)] = count;
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["total"] = total, ["counts"] = numbers, ["changes"] = listed }));
    }

    private static string NameOf(TypographyCategory category)
    {
        return JsonNamingPolicy.CamelCase.ConvertName(category.ToString());
    }

    private static void CheckScope(ValidationContext context, string? target, IReadOnlyList<string>? targets, bool overrideLocks)
    {
        if (TextScopes.Validate(context, target, targets, Scope(), overrideLocks) is { } scope)
        {
            TextScopes.CheckLocks(context, scope.Select(static entry => entry.Body).Distinct(), overrideLocks);
        }
    }

    private static IEnumerable<IGrouping<TextBody, TextScopeParagraph>> Bodies(ApplyContext context, string? target, IReadOnlyList<string>? targets)
    {
        return TextScopes.Resolve(context, target, targets, Scope()).GroupBy(static entry => entry.Body);
    }

    // The notes of the slides belong to the text of the deck; layouts and masters are left to a ref of their own.
    private static TextSearchOptions Scope()
    {
        return new TextSearchOptions { Scopes = TextSearchScopes.Slides | TextSearchScopes.Notes };
    }
}
