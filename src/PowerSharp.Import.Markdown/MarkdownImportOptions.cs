// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Resources;

namespace PowerSharp.Import.Markdown;

/// <summary>Where a Markdown document is cut into slides (spec 40 FR-ENH-061).</summary>
public enum MarkdownSplitOn
{
    /// <summary>At thematic breaks when the document has one, else at level-2 headings, with level-1 headings as section slides.</summary>
    Auto = 0,

    /// <summary>At thematic breaks (<c>---</c>).</summary>
    ThematicBreak = 1,

    /// <summary>Before each level-1 heading.</summary>
    Heading1 = 2,

    /// <summary>Before each level-2 heading.</summary>
    Heading2 = 3,
}

/// <summary>The options of a Markdown import.</summary>
public sealed record MarkdownImportOptions
{
    /// <summary>Gets where the document is cut into slides.</summary>
    public MarkdownSplitOn SplitOn
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(SplitOn), value, "The value is not a member of MarkdownSplitOn.");
            }

            field = value;
        }
    }

    /// <summary>Gets the only way images are read. Without one, only <c>data:</c> images are kept and every other one is reported; nothing is fetched.</summary>
    public IResourceResolver? ResourceResolver { get; init; }
}
