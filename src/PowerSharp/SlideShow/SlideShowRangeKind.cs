// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>The kind of a <see cref="SlideShowRange"/> (spec 07 FR-DOM-261).</summary>
public enum SlideShowRangeKind
{
    /// <summary>Every slide (<c>p:sldAll</c>). The default.</summary>
    All = 0,

    /// <summary>The slides from one slide number to another, both included (<c>p:sldRg</c>).</summary>
    Slides = 1,

    /// <summary>The slides of one custom show of the presentation, in the order of the show (<c>p:custShow@id</c>).</summary>
    CustomShow = 2,
}
