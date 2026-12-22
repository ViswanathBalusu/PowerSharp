// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>Whether pages carry a logical structure (spec 24 section 6.17).</summary>
public enum StructureMode
{
    /// <summary>No structure tags.</summary>
    None = 0,

    /// <summary>Structure elements for tagged PDF and accessible HTML.</summary>
    Tagged = 1,
}

/// <summary>The order in which the elements of a tagged page are read (FR-SCN-408).</summary>
public enum ReadingOrderMode
{
    /// <summary>The order of the shape tree.</summary>
    Document = 0,

    /// <summary>The title first, the rest in the order of the shape tree.</summary>
    TitleFirst = 1,

    /// <summary>By rows from top to bottom and by columns in the writing direction of the deck.</summary>
    Visual = 2,
}
