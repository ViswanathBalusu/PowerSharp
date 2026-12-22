// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.RichText;

/// <summary>The properties of <see cref="EffectiveRunProperties"/>, for <see cref="EffectiveRunProperties.Explain"/>.</summary>
public enum RunProperty
{
    /// <summary>The font size (<c>sz</c>).</summary>
    Size = 0,

    /// <summary>Bold (<c>b</c>).</summary>
    Bold = 1,

    /// <summary>Italic (<c>i</c>).</summary>
    Italic = 2,

    /// <summary>The underline style (<c>u</c>).</summary>
    Underline = 3,

    /// <summary>The strike-through (<c>strike</c>).</summary>
    Strike = 4,

    /// <summary>The capitalization (<c>cap</c>).</summary>
    Caps = 5,

    /// <summary>The character spacing (<c>spc</c>).</summary>
    Spacing = 6,

    /// <summary>The size from which kerning applies (<c>kern</c>).</summary>
    KerningMinSize = 7,

    /// <summary>The baseline offset (<c>baseline</c>).</summary>
    Baseline = 8,

    /// <summary>The language (<c>lang</c>).</summary>
    Language = 9,

    /// <summary>The alternate language (<c>altLang</c>).</summary>
    AlternateLanguage = 10,

    /// <summary>The Latin font (<c>a:latin</c>).</summary>
    Latin = 11,

    /// <summary>The East Asian font (<c>a:ea</c>).</summary>
    EastAsian = 12,

    /// <summary>The complex-script font (<c>a:cs</c>).</summary>
    ComplexScript = 13,

    /// <summary>The symbol font (<c>a:sym</c>).</summary>
    Symbol = 14,

    /// <summary>The fill.</summary>
    Fill = 15,

    /// <summary>The outline (<c>a:ln</c>).</summary>
    Outline = 16,

    /// <summary>The effects.</summary>
    Effects = 17,

    /// <summary>The highlight color (<c>a:highlight</c>).</summary>
    Highlight = 18,

    /// <summary>The line of the underline.</summary>
    UnderlineLine = 19,

    /// <summary>The fill of the underline.</summary>
    UnderlineFill = 20,

    /// <summary>The hyperlink followed on a click.</summary>
    ClickHyperlink = 21,

    /// <summary>The hyperlink followed when the pointer is over the text.</summary>
    HoverHyperlink = 22,

    /// <summary>The right-to-left flag (<c>a:rtl</c>).</summary>
    RightToLeft = 23,

    /// <summary>Horizontal numbers in vertical text (<c>kumimoji</c>).</summary>
    Kumimoji = 24,

    /// <summary>Equal glyph heights (<c>normalizeH</c>).</summary>
    NormalizeHeight = 25,

    /// <summary>No proofing (<c>noProof</c>).</summary>
    NoProof = 26,
}
