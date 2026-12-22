// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>The properties of <see cref="EffectiveParagraphProperties"/>, for <see cref="EffectiveParagraphProperties.Explain"/>.</summary>
public enum ParagraphProperty
{
    /// <summary>The left margin (<c>marL</c>).</summary>
    MarginLeft = 0,

    /// <summary>The right margin (<c>marR</c>).</summary>
    MarginRight = 1,

    /// <summary>The indent of the first line (<c>indent</c>).</summary>
    Indent = 2,

    /// <summary>The alignment (<c>algn</c>).</summary>
    Alignment = 3,

    /// <summary>The default tab size (<c>defTabSz</c>).</summary>
    DefaultTabSize = 4,

    /// <summary>The right-to-left flag (<c>rtl</c>).</summary>
    RightToLeft = 5,

    /// <summary>East Asian line breaking (<c>eaLnBrk</c>).</summary>
    EastAsianLineBreak = 6,

    /// <summary>Latin line breaking inside words (<c>latinLnBrk</c>).</summary>
    LatinLineBreak = 7,

    /// <summary>Hanging punctuation (<c>hangingPunct</c>).</summary>
    HangingPunctuation = 8,

    /// <summary>The vertical alignment of fonts on a line (<c>fontAlgn</c>).</summary>
    FontAlignment = 9,

    /// <summary>The line spacing (<c>a:lnSpc</c>).</summary>
    LineSpacing = 10,

    /// <summary>The space before the paragraph (<c>a:spcBef</c>).</summary>
    SpaceBefore = 11,

    /// <summary>The space after the paragraph (<c>a:spcAft</c>).</summary>
    SpaceAfter = 12,

    /// <summary>The tab stops (<c>a:tabLst</c>).</summary>
    TabStops = 13,

    /// <summary>The kind of the bullet.</summary>
    Bullet = 14,

    /// <summary>The color of the bullet.</summary>
    BulletColor = 15,

    /// <summary>The size of the bullet.</summary>
    BulletSize = 16,

    /// <summary>The typeface of the bullet.</summary>
    BulletFont = 17,
}
