// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Layout;

/// <summary>Where lines may break between two characters (chapter 12 section 6.9).</summary>
public enum LineBreakBehavior
{
    /// <summary>
    /// The opportunities that PowerPoint uses. Outside East Asian text a line breaks after a space, a hyphen-minus, an en dash and an em
    /// dash and before a tab, not after characters such as <c>/</c>, <c>?</c> and <c>|</c>. Next to an East Asian character it breaks
    /// everywhere but at the characters that must not start or end a line.
    /// </summary>
    PowerPoint = 0,

    /// <summary>
    /// The opportunities of the Unicode line breaking algorithm (UAX #14) with the tailorings of the presentation. Text can then break at
    /// other places than in PowerPoint, for example inside a URL.
    /// </summary>
    Unicode = 1,
}

/// <summary>The options of text layout (chapter 12 section 3.4). The defaults lay text out like PowerPoint.</summary>
public sealed record TextLayoutOptions
{
    /// <summary>Gets the default options.</summary>
    public static TextLayoutOptions Default { get; } = new();

    /// <summary>Gets where lines may break.</summary>
    public LineBreakBehavior LineBreakBehavior { get; init; }

    /// <summary>Gets whose rules tabs, indents, bullets and equal character heights follow.</summary>
    public TextLayoutRules Rules { get; init; }

    /// <summary>Gets a value indicating whether optional ligatures are off in all text.</summary>
    public bool DisableLigatures { get; init; }
}