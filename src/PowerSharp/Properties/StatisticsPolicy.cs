// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// Whether saving recomputes the statistics of the extended properties: the counts of slides, words and so on, the heading pairs
/// and the titles of parts (<see cref="SaveOptions.Statistics"/>; spec 07 FR-DOM-182, section 6.9).
/// </summary>
public enum StatisticsPolicy
{
    /// <summary>Saving recomputes them when the presentation changed since it was loaded or created. The default.</summary>
    UpdateIfModified = 0,

    /// <summary>Saving writes the values the presentation holds, which are the ones the file had when it was loaded.</summary>
    Preserve = 1,

    /// <summary>Saving always recomputes them.</summary>
    Always = 2,
}
