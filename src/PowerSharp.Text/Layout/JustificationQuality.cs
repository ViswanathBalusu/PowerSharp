// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Text.Layout;

/// <summary>Where justified lines take the space from that fills them (chapter 12 section 6.11.8, FR-LYT-203, FR-LYT-204).</summary>
[Experimental("PSEXP003")]
public enum JustificationQuality
{
    /// <summary>Only the gaps that the alignment opens grow, for most text the spaces between the words, as in PowerPoint.</summary>
    Standard = 0,

    /// <summary>
    /// When the spaces between the words would grow by more than one half, the letters within the words take a part: the advance of a glyph grows by at
    /// most 2 percent and the space between two letters by at most 0.03 em. The spaces between the words stay narrower, so that fewer rivers run through the
    /// text. Outlines are not stretched, lines break at the same places and are as wide as with <see cref="Standard"/>. The letters do not stand where
    /// PowerPoint puts them: use it for output that is not opened there again, such as PDF.
    /// </summary>
    High = 1,
}
