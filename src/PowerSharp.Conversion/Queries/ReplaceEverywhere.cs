// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;

namespace PowerSharp.Conversion;

/// <summary>How <see cref="PresentationQueries.ReplaceTextEverywhere"/> finds and replaces (spec 34 section 3.2, FR-LOW-105).</summary>
public sealed record ReplaceEverywhereOptions
{
    /// <summary>Gets a value indicating whether the text of layouts and masters is replaced too.</summary>
    public bool IncludeMasters { get; init; }

    /// <summary>Gets how the text is found, or <see langword="null"/> for <see cref="TextSearchOptions.Default"/>, which does not regard case and takes the slides alone.</summary>
    public TextSearchOptions? Search { get; init; }

    /// <summary>Gets a value indicating whether the replacement takes the case of what it replaces.</summary>
    public bool PreserveCase { get; init; }

    /// <summary>Gets the format that the replaced text gets on top of the one it has, or <see langword="null"/> for none.</summary>
    public RunFormatPatch? Format { get; init; }
}

/// <summary>What <see cref="PresentationQueries.ReplaceTextEverywhere"/> did.</summary>
/// <param name="Replaced">The number of places that were replaced.</param>
/// <param name="Matches">The places: the text that was there, and a ref to what is there now.</param>
/// <param name="Skipped">The places that were left, with the reason: they cover a field or an equation, or there are too many.</param>
public sealed record ReplaceResult(int Replaced, IReadOnlyList<TextMatch> Matches, IReadOnlyList<SkippedMatch> Skipped);

public static partial class PresentationQueries
{
    /// <summary>
    /// Replaces a text in all slides, and with <see cref="ReplaceEverywhereOptions.IncludeMasters"/> in layouts and masters (spec 34 FR-LOW-105, spec 11 section 6.8). The call
    /// is one change of the presentation; when it is refused, nothing changes.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="find">The text to find, not empty.</param>
    /// <param name="replace">The text to write. A line feed starts a paragraph and a vertical tab is a line break.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <returns>What was replaced and what was left.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/>, <paramref name="find"/> or <paramref name="replace"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The text to find or an option is not valid, or <paramref name="replace"/> has a character that text cannot hold.</exception>
    public static ReplaceResult ReplaceTextEverywhere(this Presentation presentation, string find, string replace, ReplaceEverywhereOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(find);
        ArgumentNullException.ThrowIfNull(replace);
        options ??= new ReplaceEverywhereOptions();
        TextSearchOptions search = options.Search ?? TextSearchOptions.Default;
        if (options.IncludeMasters)
        {
            search = search with { Scopes = search.Scopes | TextSearchScopes.Layouts | TextSearchScopes.Masters };
        }

        TextReplaceResult result = TextReplacer.Replace(
            presentation, TextScopeWalker.Walk(presentation, search), find, replace, search, new ReplaceOptions { PreserveCase = options.PreserveCase }, options.Format);
        return new ReplaceResult(result.Replaced, result.Matches, result.Skipped);
    }
}
