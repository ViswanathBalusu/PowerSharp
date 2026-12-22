// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Graphics.Tags;

/// <summary>What the labels of a list are (ISO 32000-1 Table 347).</summary>
public enum ListNumbering
{
    /// <summary>No numbering, or a mark or numbering that has no name here.</summary>
    None = 0,

    /// <summary>A filled circle.</summary>
    Disc = 1,

    /// <summary>An open circle.</summary>
    Circle = 2,

    /// <summary>A filled square.</summary>
    Square = 3,

    /// <summary>1, 2, 3.</summary>
    [SuppressMessage("Naming", "CA1720:Identifier contains type name", Justification = "Named after the ListNumbering value of ISO 32000-1 Table 347.")]
    Decimal = 4,

    /// <summary>I, II, III.</summary>
    UpperRoman = 5,

    /// <summary>i, ii, iii.</summary>
    LowerRoman = 6,

    /// <summary>A, B, C.</summary>
    UpperAlpha = 7,

    /// <summary>a, b, c.</summary>
    LowerAlpha = 8,
}
