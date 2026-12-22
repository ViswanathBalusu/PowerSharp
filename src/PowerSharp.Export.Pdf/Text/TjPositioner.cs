// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>
/// Computes the adjustments of a <c>TJ</c> array (spec 27 section 6.8, FR-PDF-203, RR-PDF-005). The pen moves as the viewer moves it, by the integer
/// widths of <c>/W</c> and the written adjustments, and every target is absolute, so an error never adds up along the run.
/// </summary>
/// <remarks>
/// A glyph whose pen is within <see cref="Tolerance"/> of its target gets no adjustment: rounding <c>/W</c> to whole thousandths moves almost every
/// glyph of a font with 2,048 units per em a little, and an adjustment for each would double the size of the text.
/// </remarks>
internal struct TjPositioner
{
    /// <summary>The largest distance from the target that is left as it is, in thousandths of an em.</summary>
    public const double Tolerance = 0.5;

    /// <summary>The largest adjustment of a <c>TJ</c> array, within the reals of PDF 1.4 (FR-PDF-043); a longer way needs a new <c>Tm</c>.</summary>
    public const double MaxAdjustment = 32_000;

    private readonly double _emSize;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="emSize">The font size in points.</param>
    /// <param name="pen">The position of the pen along the baseline in points.</param>
    public TjPositioner(double emSize, double pen)
    {
        _emSize = emSize;
        Pen = pen;
    }

    /// <summary>Gets the position of the pen along the baseline in points, as a viewer computes it.</summary>
    public double Pen { get; private set; }

    /// <summary>Gets the adjustment that moves the pen to a target.</summary>
    /// <param name="target">The position of the next glyph in points.</param>
    /// <returns>The number for the <c>TJ</c> array with three decimals, or 0 when none is needed. A positive number moves the pen back.</returns>
    public readonly double GetAdjustment(double target)
    {
        double distance = (Pen - target) * 1000 / _emSize;
        return Math.Abs(distance) <= Tolerance ? 0 : Math.Round(distance, 3, MidpointRounding.AwayFromZero);
    }

    /// <summary>Moves the pen over an adjustment and a glyph.</summary>
    /// <param name="adjustment">The adjustment before the glyph, or 0.</param>
    /// <param name="width">The width of the glyph in <c>/W</c>, in thousandths of an em.</param>
    public void Show(double adjustment, int width)
    {
        Pen += (width - adjustment) * _emSize / 1000;
    }
}
