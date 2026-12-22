// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>The pages a text search covers (spec 11 section 3.3, FR-TXT-296).</summary>
/// <remarks>The values are flags and stable.</remarks>
[Flags]
public enum TextSearchScopes
{
    /// <summary>No page.</summary>
    None = 0,

    /// <summary>The slides.</summary>
    Slides = 1,

    /// <summary>The notes slides.</summary>
    Notes = 2,

    /// <summary>The layouts.</summary>
    Layouts = 4,

    /// <summary>The slide masters.</summary>
    Masters = 8,

    /// <summary>The notes master.</summary>
    NotesMaster = 16,

    /// <summary>The handout master.</summary>
    HandoutMaster = 32,
}

/// <summary>The options of text search, replace and highlight (spec 11 sections 3.3 and 6.8, IR-TXT-006).</summary>
public sealed record TextSearchOptions : OptionsBase
{
    private const TextSearchScopes AllScopes = TextSearchScopes.Slides | TextSearchScopes.Notes | TextSearchScopes.Layouts
        | TextSearchScopes.Masters | TextSearchScopes.NotesMaster | TextSearchScopes.HandoutMaster;

    /// <summary>Gets the default options: the slides, with tables and SmartArt, ignoring case.</summary>
    public static TextSearchOptions Default { get; } = new();

    /// <summary>Gets a value indicating whether the case must match; the comparison is ordinal either way.</summary>
    public bool MatchCase { get; init; }

    /// <summary>Gets a value indicating whether a match must be bounded by characters that are not word characters (section 6.8.2).</summary>
    public bool WholeWords { get; init; }

    /// <summary>Gets a value indicating whether the pattern is a .NET regular expression, matched independently of the culture.</summary>
    public bool UseRegex { get; init; }

    /// <summary>Gets the timeout of a regular expression: positive and at most 10 seconds (FR-TXT-341).</summary>
    public TimeSpan RegexTimeout { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Gets the pages that are searched.</summary>
    public TextSearchScopes Scopes { get; init; } = TextSearchScopes.Slides;

    /// <summary>Gets a value indicating whether the text of table cells is searched.</summary>
    public bool IncludeTables { get; init; } = true;

    /// <summary>Gets a value indicating whether the text of SmartArt nodes is searched.</summary>
    public bool IncludeSmartArt { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether chart titles and data labels are searched. The model has no chart text yet, so the value has
    /// no effect so far.
    /// </summary>
    public bool IncludeCharts { get; init; }

    /// <summary>Gets a value indicating whether the cached text of fields is searched; otherwise a field matches nothing.</summary>
    public bool IncludeFields { get; init; }

    /// <summary>Gets a value indicating whether hidden slides, and their notes, are searched.</summary>
    public bool IncludeHiddenSlides { get; init; } = true;

    /// <summary>
    /// Gets the elements whose subtrees the search is restricted to, or <see langword="null"/> for no restriction; an empty list
    /// selects nothing. The refs name pages, shapes, table cells, text bodies or paragraphs, without a text range.
    /// </summary>
    public IReadOnlyList<ElementRef>? Within { get; init; }

    /// <summary>Gets the largest number of matches, at least 1.</summary>
    public int MaxMatches { get; init; } = TextLimits.MaxMatches;

    /// <inheritdoc/>
    public override void Validate()
    {
        if (RegexTimeout <= TimeSpan.Zero || RegexTimeout > TextLimits.RegexTimeoutCap)
        {
            ThrowInvalid(nameof(RegexTimeout), "The timeout must be positive and at most 10 seconds (Text.RegexTimeoutCap).");
        }

        if ((Scopes & ~AllScopes) != 0)
        {
            ThrowInvalid(nameof(Scopes), "The value has bits that are no member of TextSearchScopes.");
        }

        RequireAtLeast(MaxMatches, 1, nameof(MaxMatches));
        if (Within is { } within)
        {
            foreach (ElementRef reference in within)
            {
                if (reference is null || reference.Range is not null)
                {
                    ThrowInvalid(nameof(Within), "The refs must not be null and must not have a text range.");
                }
            }
        }
    }
}
