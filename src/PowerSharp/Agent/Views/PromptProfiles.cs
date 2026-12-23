// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Ready-made describe options for prompts.</summary>
public static class PromptProfiles
{
    /// <summary>The token budget of <see cref="Compact"/> (FR-AIX-114).</summary>
    public const int CompactTokens = 6000;

    /// <summary>
    /// Gets the order in which <see cref="Compact"/> leaves out optional fields until the view fits, before it cuts content: links, fields, math,
    /// image references, identifiers, dates, comment authors, replies, comments, bullets, alternative titles, decorative flags, alternative texts
    /// and last the notes.
    /// </summary>
    public static IReadOnlyList<string> CompactOmissionOrder { get; } =
    [
        "links", "hyperlink", "fields", "math", "image", "bulletImage", "backgroundImage", "id", "created", "author", "replies", "comments", "bullet",
        "altTitle", "decorative", "altText", "notes",
    ];

    /// <summary>
    /// Gets the profile for small local models: a content view within <see cref="CompactTokens"/> estimated tokens. Optional fields go first, in
    /// <see cref="CompactOmissionOrder"/>, then content is cut as for any budget.
    /// </summary>
    public static DescribeOptions Compact { get; } = new(DetailLevel.Content) { MaxTokens = CompactTokens, OmissionOrder = CompactOmissionOrder };
}
