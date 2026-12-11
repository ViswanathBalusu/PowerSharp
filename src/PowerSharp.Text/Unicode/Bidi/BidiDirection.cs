// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Unicode;

/// <summary>The base direction of a <see cref="BidiParagraph"/> (UAX #9, chapter 12 section 3.4, FR-LYT-103).</summary>
public enum BidiDirection
{
    /// <summary>Left to right: paragraph embedding level 0.</summary>
    LeftToRight = 0,

    /// <summary>Right to left: paragraph embedding level 1.</summary>
    RightToLeft = 1,

    /// <summary>
    /// From the text by rules P2 and P3: right to left when the first strong character outside isolates is R or AL, otherwise
    /// left to right. Layout does not use it: a DrawingML paragraph takes its direction from its effective <c>rtl</c>.
    /// </summary>
    Auto = 2,
}
