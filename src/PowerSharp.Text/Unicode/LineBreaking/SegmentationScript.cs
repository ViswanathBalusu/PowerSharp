// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Text.Unicode;

/// <summary>A script whose words are found with a dictionary because its text has no spaces between words (chapter 12 section 6.9.1, FR-LYT-116).</summary>
/// <remarks>The values are stored in the data files of the word lists: a value never changes.</remarks>
public enum SegmentationScript : byte
{
    /// <summary>Thai, the block U+0E00 to U+0E7F.</summary>
    Thai = 0,

    /// <summary>Lao, the block U+0E80 to U+0EFF.</summary>
    Lao = 1,

    /// <summary>Khmer, the blocks U+1780 to U+17FF and U+19E0 to U+19FF.</summary>
    Khmer = 2,

    /// <summary>Myanmar (Burmese), the blocks U+1000 to U+109F, U+A9E0 to U+A9FF and U+AA60 to U+AA7F.</summary>
    Myanmar = 3,
}
