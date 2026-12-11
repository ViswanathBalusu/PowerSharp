// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The frame shape of the pictures of a photo album (<c>p:photoAlbum@frame</c>, <c>ST_PhotoAlbumFrameShape</c> of ECMA-376
/// part 1 section 19.7, spec 07 FR-DOM-264, SR-DOM-008). The members map one to one to the seven schema tokens
/// <c>frameStyle1</c> to <c>frameStyle7</c>; the default is <see cref="FrameStyle1"/>.
/// </summary>
public enum PhotoAlbumFrameShape
{
    /// <summary>The first frame style (<c>frameStyle1</c>).</summary>
    FrameStyle1 = 0,

    /// <summary>The second frame style (<c>frameStyle2</c>).</summary>
    FrameStyle2 = 1,

    /// <summary>The third frame style (<c>frameStyle3</c>).</summary>
    FrameStyle3 = 2,

    /// <summary>The fourth frame style (<c>frameStyle4</c>).</summary>
    FrameStyle4 = 3,

    /// <summary>The fifth frame style (<c>frameStyle5</c>).</summary>
    FrameStyle5 = 4,

    /// <summary>The sixth frame style (<c>frameStyle6</c>).</summary>
    FrameStyle6 = 5,

    /// <summary>The seventh frame style (<c>frameStyle7</c>).</summary>
    FrameStyle7 = 6,
}
