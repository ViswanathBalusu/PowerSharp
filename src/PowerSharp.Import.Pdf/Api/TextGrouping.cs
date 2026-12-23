// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>What one text box of an imported page holds (spec 31 FR-IMP-310).</summary>
public enum TextGrouping
{
    /// <summary>One line.</summary>
    Lines = 0,

    /// <summary>One paragraph.</summary>
    Paragraphs,

    /// <summary>One block, such as a column.</summary>
    Blocks,
}
