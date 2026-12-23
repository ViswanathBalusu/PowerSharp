// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>The <c>highlightText</c> operation (spec 11 section 12.3).</summary>
public sealed record HighlightTextOperation() : DeckOperation("highlightText")
{
    /// <summary>Gets one scope ref; the deck by default.</summary>
    public string? Target { get; init; }

    /// <summary>Gets the scope refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets the text or regular expression to find, 1 to 10,000 characters.</summary>
    public required string Find { get; init; }

    /// <summary>Gets the highlight color, or null to remove the highlight of the matches.</summary>
    public ColorValueJson? Color { get; init; }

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

    /// <summary>Gets a value indicating whether the text of fields is searched; matches in fields are never changed.</summary>
    public bool IncludeFields { get; init; }

    /// <summary>Gets a value indicating whether text locks are passed over.</summary>
    public bool OverrideLocks { get; init; }
}

internal static class HighlightTextOperations
{
    public static void Validate(HighlightTextOperation operation, ValidationContext context)
    {
        TextSearchOptions options = Options(operation);
        bool valid = SearchOperations.CheckPattern(context, operation.Find, options, operation.Scopes);
        if (TextScopes.Validate(context, operation.Target, operation.Targets, options, operation.OverrideLocks) is { } scope
            && valid
            && SearchOperations.Search(context, scope, operation.Find, options) is { } found)
        {
            TextScopes.CheckLocks(context, found.Select(static entry => entry.Body), operation.OverrideLocks);
        }
    }

    public static void Apply(HighlightTextOperation operation, ApplyContext context)
    {
        TextSearchOptions options = Options(operation);
        List<TextScopeParagraph> scope = TextScopes.Resolve(context, operation.Target, operation.Targets, options);
        SearchOperations.Report(context, TextHighlighter.Highlight(context.Presentation, scope, operation.Find, operation.Color?.Color, options));
    }

    private static TextSearchOptions Options(HighlightTextOperation operation)
    {
        return SearchOperations.Options(
            operation.Regex, operation.MatchCase, operation.WholeWords, operation.Scopes, operation.IncludeTables, operation.IncludeSmartArt,
            operation.IncludeCharts, operation.IncludeFields);
    }
}
