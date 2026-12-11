// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The kind of placeholder that <c>SlideLayout.AddPlaceholder</c> creates (spec 07 section 6.12, FR-DOM-052). A kind stands for a
/// type and an orientation: for example <see cref="VerticalText"/> is a <see cref="PlaceholderType.Body"/> placeholder with
/// <see cref="PlaceholderOrientation.Vertical"/>. The values are stable.
/// </summary>
public enum PlaceholderKind
{
    /// <summary>A content placeholder (<c>obj</c>).</summary>
    Content = 0,

    /// <summary>A vertical content placeholder (<c>obj</c>, <c>vert</c>).</summary>
    VerticalContent = 1,

    /// <summary>A text placeholder (<c>body</c>).</summary>
    Text = 2,

    /// <summary>A vertical text placeholder (<c>body</c>, <c>vert</c>).</summary>
    VerticalText = 3,

    /// <summary>A picture placeholder (<c>pic</c>).</summary>
    Picture = 4,

    /// <summary>A chart placeholder (<c>chart</c>).</summary>
    Chart = 5,

    /// <summary>A table placeholder (<c>tbl</c>).</summary>
    Table = 6,

    /// <summary>A SmartArt placeholder (<c>dgm</c>).</summary>
    SmartArt = 7,

    /// <summary>A media placeholder (<c>media</c>).</summary>
    Media = 8,

    /// <summary>An online image placeholder (<c>clipArt</c>).</summary>
    OnlineImage = 9,
}
