// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Tables;

/// <summary>The areas of a table that a part of a table style formats (the children of <c>a:tblStyle</c>, ECMA-376 Part 1 §20.1.4.2.26; spec 13 section 6.2).</summary>
public enum TableRegion
{
    /// <summary>Every cell (<c>a:wholeTbl</c>).</summary>
    WholeTable = 0,

    /// <summary>The odd row bands (<c>a:band1H</c>).</summary>
    Band1Horizontal = 1,

    /// <summary>The even row bands (<c>a:band2H</c>).</summary>
    Band2Horizontal = 2,

    /// <summary>The odd column bands (<c>a:band1V</c>).</summary>
    Band1Vertical = 3,

    /// <summary>The even column bands (<c>a:band2V</c>).</summary>
    Band2Vertical = 4,

    /// <summary>The header row (<c>a:firstRow</c>).</summary>
    FirstRow = 5,

    /// <summary>The total row (<c>a:lastRow</c>).</summary>
    LastRow = 6,

    /// <summary>The first column (<c>a:firstCol</c>).</summary>
    FirstColumn = 7,

    /// <summary>The last column (<c>a:lastCol</c>).</summary>
    LastColumn = 8,

    /// <summary>The top-left corner cell (<c>a:nwCell</c>).</summary>
    NorthWestCell = 9,

    /// <summary>The top-right corner cell (<c>a:neCell</c>).</summary>
    NorthEastCell = 10,

    /// <summary>The bottom-left corner cell (<c>a:swCell</c>).</summary>
    SouthWestCell = 11,

    /// <summary>The bottom-right corner cell (<c>a:seCell</c>).</summary>
    SouthEastCell = 12,
}
