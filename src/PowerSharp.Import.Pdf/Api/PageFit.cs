// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Import.Pdf;

/// <summary>How a page is fitted into a slide (spec 31 FR-IMP-273).</summary>
public enum PageFit
{
    /// <summary>The whole page, as large as the slide allows, in its center.</summary>
    Contain = 0,

    /// <summary>The slide is covered, and what does not fit is outside of it. Pictures are cropped to the slide.</summary>
    Cover,

    /// <summary>The page is stretched to the size of the slide.</summary>
    Stretch,

    /// <summary>The original size, from the top left corner.</summary>
    None,
}
