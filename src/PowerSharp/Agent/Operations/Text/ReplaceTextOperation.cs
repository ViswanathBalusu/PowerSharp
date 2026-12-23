// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The <c>replaceText</c> operation (spec 11 section 12.3).</summary>
public sealed record ReplaceTextOperation() : DeckOperation("replaceText")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the text or regular expression to find, 1 to 10,000 characters.</summary>
    public required string Find { get; init; }

    /// <summary>Gets the replacement, at most 100,000 characters.</summary>
    public required string Replace { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Find"/> is a regular expression.</summary>
    public bool Regex { get; init; }

    /// <summary>Gets a value indicating whether case counts.</summary>
    public bool MatchCase { get; init; }

    /// <summary>Gets a value indicating whether only whole words match.</summary>
    public bool WholeWords { get; init; }

    /// <summary>Gets the pages to search: slides (the default), notes, layouts, masters, notesMaster, handoutMaster.</summary>
    public IReadOnlyList<string>? Scopes { get; init; }

    /// <summary>Gets whether table cells are searched; true by default.</summary>
    public bool? IncludeTables { get; init; }

    /// <summary>Gets whether SmartArt nodes are searched; true by default.</summary>
    public bool? IncludeSmartArt { get; init; }

    /// <summary>Gets a value indicating whether chart text is searched.</summary>
    public bool IncludeCharts { get; init; }

    /// <summary>Gets a value indicating whether the text of fields is searched; matches in fields are never replaced.</summary>
    public bool IncludeFields { get; init; }

    /// <summary>Gets a value indicating whether a literal replacement takes the case of its match.</summary>
    public bool PreserveCase { get; init; }

    /// <summary>Gets the largest number of replacements, 1 to 100,000; 10,000 by default. More matches fail the operation.</summary>
    public int? MaxReplacements { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

/// <summary>The search members that <c>replaceText</c> and <c>highlightText</c> share.</summary>
internal static class SearchOperations
{
    public const int DefaultMaxReplacements = 10_000;

    private const int MaxFindLength = 10_000;

    private const int MaxReplaceLength = 100_000;

    internal static readonly IReadOnlyDictionary<string, TextSearchScopes> ScopeNames = new Dictionary<string, TextSearchScopes>(StringComparer.Ordinal)
    {
        ["slides"] = TextSearchScopes.Slides,
        ["notes"] = TextSearchScopes.Notes,
        ["layouts"] = TextSearchScopes.Layouts,
        ["masters"] = TextSearchScopes.Masters,
        ["notesMaster"] = TextSearchScopes.NotesMaster,
        ["handoutMaster"] = TextSearchScopes.HandoutMaster,
    };

    public static TextSearchOptions Options(
        bool regex, bool matchCase, bool wholeWords, IReadOnlyList<string>? scopes, bool? includeTables, bool? includeSmartArt, bool includeCharts, bool includeFields)
    {
        TextSearchScopes pages = scopes is null ? TextSearchScopes.Slides : TextSearchScopes.None;
        foreach (string scope in scopes ?? [])
        {
            pages |= ScopeNames.GetValueOrDefault(scope);
        }

        return new TextSearchOptions
        {
            UseRegex = regex,
            MatchCase = matchCase,
            WholeWords = wholeWords,
            Scopes = pages,
            IncludeTables = includeTables ?? true,
            IncludeSmartArt = includeSmartArt ?? true,
            IncludeCharts = includeCharts,
            IncludeFields = includeFields,
        };
    }

    public static bool CheckPattern(ValidationContext context, string find, TextSearchOptions options, IReadOnlyList<string>? scopes)
    {
        TextFormatChecks.Names(context, scopes, ScopeNames.Keys, "/scopes");
        if (find.Length is 0 or > MaxFindLength)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/find", "find holds 1 to 10,000 characters.", null, ["1 to 10000 characters"],
                TextOperationErrors.Say($"{find.Length} characters"), "Give a shorter pattern.");
            return false;
        }

        if (!options.UseRegex && find.Contains(TextValidation.ObjectReplacement, StringComparison.Ordinal))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/find", "U+FFFC stands for items that are not text and cannot be searched.", null, ["text"], "U+FFFC",
                "Leave the character out of the pattern.");
            return false;
        }

        if (options.UseRegex)
        {
            try
            {
                _ = RegexMatcher.Create(find, options.MatchCase, options.RegexTimeout);
            }
            catch (RegexParseException exception)
            {
                TextOperationErrors.InvalidRegex(context, "/find", exception.Message, exception.Offset);
                return false;
            }
        }

        return true;
    }

    /// <summary>Runs the search without changing anything, so that a refused operation has changed nothing.</summary>
    public static List<(TextBody Body, int Count)>? Search(ValidationContext context, IReadOnlyList<TextScopeParagraph> scope, string find, TextSearchOptions options)
    {
        var matcher = TextMatcher.Create(find, options);
        var found = new List<(TextBody, int)>();
        try
        {
            foreach (TextScopeParagraph entry in scope)
            {
                int count = matcher.Match(entry.Paragraph, SearchableText.Create(entry.Paragraph, options.IncludeFields)).Count;
                if (count > 0)
                {
                    found.Add((entry.Body, count));
                }
            }
        }
        catch (ResourceLimitExceededException)
        {
            TextOperationErrors.RegexTimeout(context, "/find");
            return null;
        }

        return found;
    }

    public static void Report(ApplyContext context, TextReplaceResult result)
    {
        var bodies = new HashSet<string>(StringComparer.Ordinal);
        foreach (TextMatch match in result.Matches)
        {
            if (bodies.Add(match.Container.ToString()))
            {
                context.ReportChanged(match.Container);
            }
        }

        foreach (SkippedMatch skipped in result.Skipped)
        {
            context.ReportWarning(
                TextOperationErrors.SplitsItemCode,
                "/find",
                PsaCodes.Format(TextOperationErrors.SplitsItemCode, TextOperationErrors.Say($"A match was left as it is ({skipped.Reason}).")),
                skipped.Match.Range.ToString(),
                null,
                null,
                "Matches that cover a field, a math item or preserved content are never changed.");
        }
    }
}

internal static class ReplaceTextOperations
{
    private const int MaxReplaceLength = 100_000;

    public static void Validate(ReplaceTextOperation operation, ValidationContext context)
    {
        TextSearchOptions options = Options(operation);
        int limit = operation.MaxReplacements ?? SearchOperations.DefaultMaxReplacements;
        bool valid = SearchOperations.CheckPattern(context, operation.Find, options, operation.Scopes)
            & context.CheckRange<int>(limit, 1, TextLimits.MaxMatches, "/maxReplacements");
        if (operation.Replace.Length > MaxReplaceLength)
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/replace", "replace holds at most 100,000 characters.", null, ["at most 100000 characters"],
                TextOperationErrors.Say($"{operation.Replace.Length} characters"), "Give a shorter replacement.");
            valid = false;
        }

        valid &= TextOperationErrors.CheckCharacters(context, operation.Replace, "/replace", oneParagraph: false);
        if (TextScopes.Validate(context, operation.Target, operation.Targets, options, operation.OverrideLocks) is not { } scope || !valid)
        {
            return;
        }

        if (SearchOperations.Search(context, scope, operation.Find, options) is not { } found)
        {
            return;
        }

        int matches = found.Sum(static entry => entry.Count);
        if (matches > limit)
        {
            TextOperationErrors.ReplacementLimit(context, "/maxReplacements", matches, limit);
            return;
        }

        TextScopes.CheckLocks(context, found.Select(static entry => entry.Body), operation.OverrideLocks);
    }

    public static void Apply(ReplaceTextOperation operation, ApplyContext context)
    {
        TextSearchOptions options = Options(operation);
        List<TextScopeParagraph> scope = TextScopes.Resolve(context, operation.Target, operation.Targets, options);
        TextReplaceResult result = TextReplacer.Replace(
            context.Presentation, scope, operation.Find, operation.Replace, options, new ReplaceOptions { PreserveCase = operation.PreserveCase });
        SearchOperations.Report(context, result);
    }

    private static TextSearchOptions Options(ReplaceTextOperation operation)
    {
        return SearchOperations.Options(
            operation.Regex, operation.MatchCase, operation.WholeWords, operation.Scopes, operation.IncludeTables, operation.IncludeSmartArt,
            operation.IncludeCharts, operation.IncludeFields);
    }
}
