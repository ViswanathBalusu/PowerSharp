// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering;

/// <summary>What text fields show on a rendered page (spec 11 RR-TXT-010).</summary>
public enum FieldRendering
{
    /// <summary>Slide numbers, dates and times are computed for the page and the clock of <see cref="RenderOptions.Time"/>.</summary>
    Evaluated = 0,

    /// <summary>Every field shows the text that is stored in the file.</summary>
    Cached,
}
