// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Paths;

namespace PowerSharp.Text.Layout;

/// <summary>What a <see cref="TextDecoration"/> is. The values are in the order in which they are drawn around the glyphs (RR-LYT-007).</summary>
public enum TextDecorationKind
{
    /// <summary>The band behind highlighted text, drawn before the glyphs.</summary>
    Highlight = 0,

    /// <summary>An underline, drawn after the glyphs.</summary>
    Underline = 1,

    /// <summary>One or two lines through the text, drawn after the glyphs.</summary>
    Strikethrough = 2,
}

/// <summary>
/// A highlight, underline or strikethrough as an outline to fill with the nonzero rule, or as lines to stroke when it
/// <see cref="IsHairline">is a hairline</see>, in the frame of the layout. It is never part of a glyph run.
/// </summary>
/// <param name="Kind">What it is.</param>
/// <param name="ParagraphIndex">The index of the paragraph.</param>
/// <param name="LineIndex">The index of the line in <see cref="TextLayout.Lines"/>.</param>
/// <param name="StyleKey">The style key of the run whose paint fills the outline.</param>
/// <param name="Outline">The outline in points.</param>
public sealed record TextDecoration(TextDecorationKind Kind, int ParagraphIndex, int LineIndex, int StyleKey, Path Outline)
{
    /// <summary>
    /// Gets a value indicating whether <see cref="Outline"/> holds open lines to stroke with the thinnest line of the device, a width of 0,
    /// instead of an area to fill. The waves of thin wavy underlines are.
    /// </summary>
    public bool IsHairline { get; init; }
}
