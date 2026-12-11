// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The named slide sizes of a presentation (<c>p:sldSz@type</c>, <c>ST_SlideSizeType</c>, spec 07 section 6.4). The
/// dimensions of each preset are given by <see cref="SlideSize.FromPreset"/>.
/// </summary>
/// <remarks>
/// <see cref="Widescreen"/> has no <c>ST_SlideSizeType</c> token: the file writes it, like <see cref="Custom"/>, without a
/// <c>type</c> attribute, and a file without one whose size is 12,192,000 × 6,858,000 EMU reads as <see cref="Widescreen"/>
/// (SR-DOM-005, mapped by the PPTX presentation part reader and writer).
/// </remarks>
public enum SlideSizePreset
{
    /// <summary>A size that matches no preset (<c>custom</c>, or no <c>type</c>). It has no fixed dimensions.</summary>
    Custom,

    /// <summary>On-screen show, 4:3 (<c>screen4x3</c>): 10 × 7.5 inches.</summary>
    Screen4x3,

    /// <summary>US letter paper (<c>letter</c>): 10 × 7.5 inches.</summary>
    Letter,

    /// <summary>A4 paper (<c>A4</c>): 10.83 × 7.5 inches.</summary>
    A4,

    /// <summary>35 mm film (<c>35mm</c>): 11.25 × 7.5 inches.</summary>
    Slide35mm,

    /// <summary>Overhead transparency (<c>overhead</c>): 10 × 7.5 inches.</summary>
    Overhead,

    /// <summary>Banner (<c>banner</c>): 8 × 1 inches.</summary>
    Banner,

    /// <summary>Ledger paper (<c>ledger</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    Ledger,

    /// <summary>A3 paper (<c>A3</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    A3,

    /// <summary>B4 ISO paper (<c>B4ISO</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    B4Iso,

    /// <summary>B5 ISO paper (<c>B5ISO</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    B5Iso,

    /// <summary>B4 JIS paper (<c>B4JIS</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    B4Jis,

    /// <summary>B5 JIS paper (<c>B5JIS</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    B5Jis,

    /// <summary>Hagaki postcard (<c>hagakiCard</c>). Its dimensions are not yet confirmed; see <see cref="SlideSize.FromPreset"/>.</summary>
    HagakiCard,

    /// <summary>On-screen show, 16:9 (<c>screen16x9</c>): 10 × 5.625 inches.</summary>
    Screen16x9,

    /// <summary>On-screen show, 16:10 (<c>screen16x10</c>): 10 × 6.25 inches.</summary>
    Screen16x10,

    /// <summary>Widescreen, 16:9 (no token): 13.333 × 7.5 inches, the size of a new presentation.</summary>
    Widescreen,
}
