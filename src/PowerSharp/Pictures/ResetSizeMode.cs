// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Pictures;

/// <summary>How <see cref="PictureFrame.ResetSize"/> sizes a picture from the natural size of its visible part (spec 14 section 3.3, FR-IMG-115).</summary>
public enum ResetSizeMode
{
    /// <summary>The frame takes the natural size of the visible part; the top-left corner stays.</summary>
    NaturalSize,

    /// <summary>The natural size, scaled down uniformly to fit the slide when it is larger.</summary>
    NaturalSizeFitToSlide,

    /// <summary>The width stays and the height follows the aspect of the visible part.</summary>
    KeepWidth,

    /// <summary>The height stays and the width follows the aspect of the visible part.</summary>
    KeepHeight,
}
