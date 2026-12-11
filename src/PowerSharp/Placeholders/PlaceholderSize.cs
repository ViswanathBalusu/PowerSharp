// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The size of a placeholder relative to the content area it shares with others (<c>p:ph@sz</c>, <c>ST_PlaceholderSize</c> of
/// ECMA-376 part 1 section 19.7, spec 07 section 4.6, FR-DOM-100, SR-DOM-032). The default is <see cref="Full"/>.
/// </summary>
public enum PlaceholderSize
{
    /// <summary>The placeholder fills the content area (<c>full</c>).</summary>
    Full = 0,

    /// <summary>The placeholder fills half of the content area (<c>half</c>).</summary>
    Half = 1,

    /// <summary>The placeholder fills a quarter of the content area (<c>quarter</c>).</summary>
    Quarter = 2,
}
