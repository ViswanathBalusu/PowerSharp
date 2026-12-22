// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>The properties of <see cref="EffectiveTextBodyProperties"/>, for <see cref="EffectiveTextBodyProperties.Explain"/>.</summary>
public enum TextBodyProperty
{
    /// <summary>The rotation of the text (<c>rot</c>).</summary>
    Rotation = 0,

    /// <summary>The space of the first and last paragraph counts (<c>spcFirstLastPara</c>).</summary>
    SpaceFirstLastParagraph = 1,

    /// <summary>The vertical overflow (<c>vertOverflow</c>).</summary>
    VerticalOverflow = 2,

    /// <summary>The horizontal overflow (<c>horzOverflow</c>).</summary>
    HorizontalOverflow = 3,

    /// <summary>The text direction (<c>vert</c>).</summary>
    VerticalType = 4,

    /// <summary>The wrapping (<c>wrap</c>).</summary>
    Wrap = 5,

    /// <summary>The left inset (<c>lIns</c>).</summary>
    InsetLeft = 6,

    /// <summary>The top inset (<c>tIns</c>).</summary>
    InsetTop = 7,

    /// <summary>The right inset (<c>rIns</c>).</summary>
    InsetRight = 8,

    /// <summary>The bottom inset (<c>bIns</c>).</summary>
    InsetBottom = 9,

    /// <summary>The number of columns (<c>numCol</c>).</summary>
    ColumnCount = 10,

    /// <summary>The space between columns (<c>spcCol</c>).</summary>
    ColumnSpacing = 11,

    /// <summary>Columns from right to left (<c>rtlCol</c>).</summary>
    RightToLeftColumns = 12,

    /// <summary>Converted from WordArt (<c>fromWordArt</c>).</summary>
    FromWordArt = 13,

    /// <summary>The vertical anchor (<c>anchor</c>).</summary>
    Anchor = 14,

    /// <summary>Horizontally centered text box (<c>anchorCtr</c>).</summary>
    AnchorCenter = 15,

    /// <summary>Forced anti-aliasing (<c>forceAA</c>).</summary>
    ForceAntialias = 16,

    /// <summary>Upright text (<c>upright</c>).</summary>
    Upright = 17,

    /// <summary>Simplified line spacing (<c>compatLnSpc</c>).</summary>
    CompatibleLineSpacing = 18,

    /// <summary>The text warp (<c>a:prstTxWarp</c>).</summary>
    Warp = 19,

    /// <summary>The autofit choice.</summary>
    Autofit = 20,
}
