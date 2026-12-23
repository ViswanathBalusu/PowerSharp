// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Import.Pdf.Color;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Paint;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Content;

/// <summary>The shapes at the ends of lines (ISO 32000-2 table 53), with the numbers of the operator <c>J</c>.</summary>
internal enum PdfLineCap : byte
{
    /// <summary>The line ends at its end point.</summary>
    Butt = 0,

    /// <summary>A semicircle.</summary>
    Round,

    /// <summary>Half a square.</summary>
    Square,
}

/// <summary>The shapes at the corners of lines (table 54), with the numbers of the operator <c>j</c>.</summary>
internal enum PdfLineJoin : byte
{
    /// <summary>The outer edges are extended until they meet.</summary>
    Miter = 0,

    /// <summary>A circle.</summary>
    Round,

    /// <summary>The corner is cut.</summary>
    Bevel,
}

/// <summary>The rules that say what is inside of a path (section 8.5.3.3).</summary>
internal enum PdfFillRule : byte
{
    /// <summary>The nonzero winding number rule.</summary>
    NonZero = 0,

    /// <summary>The even-odd rule.</summary>
    EvenOdd,
}

/// <summary>The rendering intents (section 8.6.5.8). They are kept, but colors are always converted relative-colorimetrically (spec 31 section 6.3).</summary>
internal enum PdfRenderingIntent : byte
{
    /// <summary>RelativeColorimetric, also for unknown names.</summary>
    RelativeColorimetric = 0,

    /// <summary>AbsoluteColorimetric.</summary>
    AbsoluteColorimetric,

    /// <summary>Saturation.</summary>
    Saturation,

    /// <summary>Perceptual.</summary>
    Perceptual,
}

/// <summary>The standard blend modes (section 11.3.5). The names are those of the standard.</summary>
internal enum PdfBlendMode : byte
{
    /// <summary>Normal, also for <c>Compatible</c> and unknown names.</summary>
    Normal = 0,

    /// <summary>Multiply.</summary>
    Multiply,

    /// <summary>Screen.</summary>
    Screen,

    /// <summary>Overlay.</summary>
    Overlay,

    /// <summary>Darken.</summary>
    Darken,

    /// <summary>Lighten.</summary>
    Lighten,

    /// <summary>ColorDodge.</summary>
    ColorDodge,

    /// <summary>ColorBurn.</summary>
    ColorBurn,

    /// <summary>HardLight.</summary>
    HardLight,

    /// <summary>SoftLight.</summary>
    SoftLight,

    /// <summary>Difference.</summary>
    Difference,

    /// <summary>Exclusion.</summary>
    Exclusion,

    /// <summary>Hue.</summary>
    Hue,

    /// <summary>Saturation.</summary>
    Saturation,

    /// <summary>Color.</summary>
    Color,

    /// <summary>Luminosity.</summary>
    Luminosity,
}

/// <summary>A dash pattern in user space.</summary>
/// <param name="Lengths">The lengths of dashes and gaps, not negative and not all 0; empty for a solid line.</param>
/// <param name="Phase">The distance into the pattern at which the line starts, not negative.</param>
internal sealed record PdfDash(IReadOnlyList<double> Lengths, double Phase)
{
    /// <summary>Gets the pattern of a solid line.</summary>
    public static PdfDash Solid { get; } = new([], 0);
}

/// <summary>A pattern that is painted with.</summary>
/// <param name="Definition">The pattern: the stream of a tiling pattern or the dictionary of a shading pattern.</param>
/// <param name="Reference">The reference to it, or <see langword="null"/>.</param>
/// <param name="BaseMatrix">The matrix from the default space of the page or form that uses the pattern to page space (spec 31 FR-IMP-242).</param>
/// <param name="Color">The color of an uncolored pattern.</param>
internal sealed record PdfPattern(PdfObject Definition, PdfReference? Reference, PdfMatrix BaseMatrix, PdfRgb Color)
{
    /// <summary>Gets a value that tells whether the pattern was read, as those of all marks are.</summary>
    public bool IsRead => Shading is not null || Tiling is not null;

    /// <summary>Gets the matrix from the space of the pattern to page space.</summary>
    public PdfMatrix Matrix { get; init; }

    /// <summary>Gets the shading of a shading pattern.</summary>
    public PdfShading? Shading { get; init; }

    /// <summary>Gets the cell of a tiling pattern.</summary>
    public TilingPattern? Tiling { get; init; }
}

/// <summary>What is painted with: a color, a pattern, or nothing.</summary>
/// <param name="Color">The color, or that of an uncolored pattern.</param>
/// <param name="Pattern">The pattern, or <see langword="null"/>.</param>
/// <param name="IsNone">Whether nothing is painted: the colorant <c>None</c>, or the pattern space before a pattern was chosen.</param>
internal sealed record PdfPaint(PdfRgb Color, PdfPattern? Pattern = null, bool IsNone = false)
{
    /// <summary>Gets black, the initial paint.</summary>
    public static PdfPaint Black { get; } = new(PdfRgb.Black);
}

/// <summary>A soft mask (section 11.6.5.2).</summary>
/// <param name="Definition">The soft-mask dictionary.</param>
/// <param name="Matrix">The matrix from user space to page space when it was set, which is that of its group.</param>
internal sealed record PdfSoftMask(PdfDictionary Definition, PdfMatrix Matrix)
{
    /// <summary>Gets what the mask is made from. The masks of all marks have it.</summary>
    public PdfMaskContent? Content { get; init; }
}

/// <summary>The parameters of text that are part of the graphics state (section 9.3.1). The text and line matrices are not.</summary>
internal sealed record PdfTextState
{
    /// <summary>Gets the initial state.</summary>
    public static PdfTextState Default { get; } = new();

    /// <summary>Gets the additional space after each character, <c>Tc</c>.</summary>
    public double CharacterSpacing { get; init; }

    /// <summary>Gets the additional space after each word space, <c>Tw</c>.</summary>
    public double WordSpacing { get; init; }

    /// <summary>Gets the horizontal scaling in percent, <c>Tz</c>.</summary>
    public double HorizontalScaling { get; init; } = 100;

    /// <summary>Gets the distance between lines, <c>TL</c>.</summary>
    public double Leading { get; init; }

    /// <summary>Gets the rendering mode from 0 to 7, <c>Tr</c>.</summary>
    public int RenderingMode { get; init; }

    /// <summary>Gets the rise, <c>Ts</c>.</summary>
    public double Rise { get; init; }

    /// <summary>Gets the font, <c>Tf</c>, or <see langword="null"/> before one was set.</summary>
    public PdfDictionary? Font { get; init; }

    /// <summary>Gets the reference to the font, or <see langword="null"/>.</summary>
    public PdfReference? FontReference { get; init; }

    /// <summary>Gets the size of the font.</summary>
    public double FontSize { get; init; }
}

/// <summary>The graphics state (ISO 32000-2 section 8.4, spec 31 FR-IMP-121). <c>q</c> keeps a copy; the values are immutable, so a copy is cheap.</summary>
internal sealed class GraphicsState
{
    /// <summary>Gets or sets the matrix from user space to page space, which is the default user space of the page.</summary>
    public PdfMatrix Matrix { get; set; } = PdfMatrix.Identity;

    /// <summary>Gets or sets the clip, or <see langword="null"/> when nothing is clipped.</summary>
    public ClipChain? Clip { get; set; }

    /// <summary>Gets or sets the color space of lines.</summary>
    public PdfColorSpace StrokeSpace { get; set; } = DeviceGraySpace.Instance;

    /// <summary>Gets or sets the paint of lines.</summary>
    public PdfPaint Stroke { get; set; } = PdfPaint.Black;

    /// <summary>Gets or sets the color space of areas.</summary>
    public PdfColorSpace FillSpace { get; set; } = DeviceGraySpace.Instance;

    /// <summary>Gets or sets the paint of areas.</summary>
    public PdfPaint Fill { get; set; } = PdfPaint.Black;

    /// <summary>Gets or sets the state of text.</summary>
    public PdfTextState Text { get; set; } = PdfTextState.Default;

    /// <summary>Gets or sets the line width in user space; 0 is the thinnest line of the device.</summary>
    public double LineWidth { get; set; } = 1;

    /// <summary>Gets or sets the line cap.</summary>
    public PdfLineCap LineCap { get; set; }

    /// <summary>Gets or sets the line join.</summary>
    public PdfLineJoin LineJoin { get; set; }

    /// <summary>Gets or sets the miter limit.</summary>
    public double MiterLimit { get; set; } = 10;

    /// <summary>Gets or sets the dash pattern.</summary>
    public PdfDash Dash { get; set; } = PdfDash.Solid;

    /// <summary>Gets or sets the rendering intent.</summary>
    public PdfRenderingIntent Intent { get; set; }

    /// <summary>Gets or sets a value that tells whether lines are adjusted to the pixels of the device.</summary>
    public bool StrokeAdjustment { get; set; }

    /// <summary>Gets or sets the blend mode.</summary>
    public PdfBlendMode BlendMode { get; set; }

    /// <summary>Gets or sets the soft mask, or <see langword="null"/>.</summary>
    public PdfSoftMask? SoftMask { get; set; }

    /// <summary>Gets or sets the opacity of lines.</summary>
    public double StrokeAlpha { get; set; } = 1;

    /// <summary>Gets or sets the opacity of areas and images.</summary>
    public double FillAlpha { get; set; } = 1;

    /// <summary>Gets or sets a value that tells whether the opacities and the soft mask are shape and not opacity (<c>AIS</c>).</summary>
    public bool AlphaIsShape { get; set; }

    /// <summary>Gets or sets a value that tells whether lines overprint.</summary>
    public bool StrokeOverprint { get; set; }

    /// <summary>Gets or sets a value that tells whether areas overprint.</summary>
    public bool FillOverprint { get; set; }

    /// <summary>Gets or sets the overprint mode, 0 or 1.</summary>
    public int OverprintMode { get; set; }

    /// <summary>Gets or sets the flatness tolerance.</summary>
    public double Flatness { get; set; } = 1;

    /// <summary>Makes a copy.</summary>
    /// <returns>The copy.</returns>
    public GraphicsState Clone()
    {
        return (GraphicsState)MemberwiseClone();
    }
}
