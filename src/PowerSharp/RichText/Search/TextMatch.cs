// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.AgentInterface;

namespace PowerSharp.RichText;

/// <summary>A place that a search found (spec 11 FR-TXT-290, FR-TXT-303).</summary>
/// <param name="Range">The ref of the matched text, usable as the target of an operation.</param>
/// <param name="Container">The ref of the text body that holds it.</param>
/// <param name="Value">The matched text.</param>
/// <param name="Context">The match with up to 40 UTF-16 code units of its paragraph on each side.</param>
/// <param name="ParagraphIndex">The index of the paragraph in its body.</param>
/// <param name="Start">The agent-text offset of the match in its paragraph.</param>
/// <param name="Length">The length of the match in UTF-16 code units of agent text.</param>
public sealed record TextMatch(ElementRef Range, ElementRef Container, string Value, string Context, int ParagraphIndex, int Start, int Length);

/// <summary>Why a match was left as it was (FR-TXT-299, FR-TXT-302).</summary>
public enum SkipReason
{
    /// <summary>The match covers all or a part of a field.</summary>
    SpansField = 0,

    /// <summary>The match covers a math item.</summary>
    SpansMath = 1,

    /// <summary>The match covers inline content that is only preserved.</summary>
    SpansPreserved = 2,

    /// <summary>There are more matches than <see cref="TextSearchOptions.MaxMatches"/>, so nothing was changed.</summary>
    LimitReached = 3,
}

/// <summary>A match that was not changed.</summary>
/// <param name="Match">The match.</param>
/// <param name="Reason">Why it was left.</param>
public sealed record SkippedMatch(TextMatch Match, SkipReason Reason);

/// <summary>What a replacement did (spec 11 section 6.8.3).</summary>
/// <param name="Replaced">The number of replaced matches.</param>
/// <param name="Matches">The replaced matches: <see cref="TextMatch.Value"/> is the text that was there, the ref covers the text that is there now.</param>
/// <param name="Skipped">The matches that were left, with refs into the text after the change.</param>
public sealed record TextReplaceResult(int Replaced, IReadOnlyList<TextMatch> Matches, IReadOnlyList<SkippedMatch> Skipped);

/// <summary>How matches are replaced.</summary>
public sealed record ReplaceOptions
{
    /// <summary>
    /// Gets a value indicating whether a literal replacement takes the case of what it replaces (FR-TXT-248): all upper case, all lower case or
    /// capitalized words. A regular expression replacement is written as given.
    /// </summary>
    public bool PreserveCase { get; init; }
}
