// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;

namespace PowerSharp.Export.Pdf.Content;

/// <summary>
/// An affine matrix in the row-vector convention of PDF (ISO 32000-2 section 8.3.4) and of the display list: a point (x, y) maps to
/// (a·x + c·y + e, b·x + d·y + f), and <c>a b c d e f cm</c> writes the components in this order. Computed in <see cref="double"/>
/// with plain multiplications and additions in a fixed order, so products are the same on every platform.
/// </summary>
/// <param name="A">The x scale component, <c>M11</c>.</param>
/// <param name="B">The y shear component, <c>M12</c>.</param>
/// <param name="C">The x shear component, <c>M21</c>.</param>
/// <param name="D">The y scale component, <c>M22</c>.</param>
/// <param name="E">The x translation, <c>M31</c>.</param>
/// <param name="F">The y translation, <c>M32</c>.</param>
internal readonly record struct PdfMatrix(double A, double B, double C, double D, double E, double F)
{
    /// <summary>Gets the identity matrix.</summary>
    public static PdfMatrix Identity => new(1, 0, 0, 1, 0, 0);

    /// <summary>Converts a display-list matrix exactly; every <see cref="float"/> is a <see cref="double"/>.</summary>
    /// <param name="matrix">The matrix.</param>
    /// <returns>The same matrix in double precision.</returns>
    public static PdfMatrix From(Matrix3x2 matrix)
    {
        return new PdfMatrix(matrix.M11, matrix.M12, matrix.M21, matrix.M22, matrix.M31, matrix.M32);
    }

    /// <summary>Gets the matrix that applies this matrix first and <paramref name="outer"/> second: <c>p × this × outer</c>.</summary>
    /// <param name="outer">The matrix applied after this one, such as the current transformation matrix.</param>
    /// <returns>The product.</returns>
    public PdfMatrix Then(in PdfMatrix outer)
    {
        return new PdfMatrix(
            (A * outer.A) + (B * outer.C),
            (A * outer.B) + (B * outer.D),
            (C * outer.A) + (D * outer.C),
            (C * outer.B) + (D * outer.D),
            (E * outer.A) + (F * outer.C) + outer.E,
            (E * outer.B) + (F * outer.D) + outer.F);
    }

    /// <summary>Converts the matrix to single precision for the geometry helpers of the display list.</summary>
    /// <returns>The nearest <see cref="Matrix3x2"/>; components beyond the <see cref="float"/> range become infinite.</returns>
    public Matrix3x2 ToMatrix3x2()
    {
        return new Matrix3x2((float)A, (float)B, (float)C, (float)D, (float)E, (float)F);
    }
}

/// <summary>
/// Follows the parameters of the PDF graphics state that a content stream sets (ISO 32000-2 section 8.4): line width, cap, join, miter
/// limit, dash pattern, the fill and stroke colors, the constant opacities, the last ExtGState and the current transformation matrix. It tells the
/// <see cref="PdfContentWriter"/> whether an operator would change anything, so that operators setting a value already in effect are
/// left out, and it saves and restores its knowledge with <c>q</c> and <c>Q</c> (spec 27 FR-PDF-057, SR-PDF-025).
/// </summary>
/// <remarks>
/// <para>
/// Values are compared as written: lengths, limits and color components in units of 1/10,000 (the precision of content-stream reals,
/// FR-PDF-030), so two values that print the same are the same value. A page content stream starts from the defaults of ISO 32000-2
/// Table 51 and Table 52 (line width 1, butt caps, miter joins, miter limit 10, solid lines); the colors and the ExtGState start
/// unknown, so the first color is always written in DeviceRGB. A Form XObject or pattern inherits the state of the place it is
/// painted, so there every parameter starts unknown.
/// </para>
/// <para>
/// An ExtGState is known by its resource name only. The writer's ExtGStates carry transparency entries (<c>/CA</c>, <c>/ca</c>,
/// <c>/BM</c>, <c>/SMask</c>) and must not set a parameter that is tracked here, such as <c>/LW</c> or <c>/D</c>; otherwise this
/// tracker would trust a value that the ExtGState changed.
/// </para>
/// </remarks>
internal sealed class GraphicsStateTracker
{
    /// <summary>The line width that ISO 32000-2 Table 51 gives a new page, in units of 1/10,000.</summary>
    public const long DefaultLineWidthUnits = 10_000;

    /// <summary>The miter limit that ISO 32000-2 Table 52 gives a new page, in units of 1/10,000.</summary>
    public const long DefaultMiterLimitUnits = 100_000;

    /// <summary>The constant opacity that ISO 32000-2 Table 51 gives a new page (<c>/CA</c> and <c>/ca</c> are 1), in units of 1/10,000.</summary>
    public const long OpaqueAlphaUnits = 10_000;

    private readonly List<State> _saved = [];
    private State _current;

    /// <summary>Creates a tracker.</summary>
    /// <param name="inheritsState">
    /// <see langword="false"/> for a page content stream, which starts from the default state; <see langword="true"/> for a Form XObject
    /// or pattern, whose state comes from where it is painted and is unknown.
    /// </param>
    /// <param name="startsOpaque">
    /// <see langword="true"/> for the content of a transparency group, which starts with both constant opacities 1 whatever the state it is
    /// painted in (ISO 32000-2 section 11.6.6); only meaningful together with <paramref name="inheritsState"/>.
    /// </param>
    public GraphicsStateTracker(bool inheritsState, bool startsOpaque = false)
    {
        _current = new State
        {
            Known = inheritsState
                ? (startsOpaque ? Parameter.FillAlpha | Parameter.StrokeAlpha : Parameter.None)
                : Parameter.LineWidth | Parameter.LineCap | Parameter.LineJoin | Parameter.MiterLimit | Parameter.Dash | Parameter.FillAlpha | Parameter.StrokeAlpha | Parameter.TextRenderMode,
            LineWidth = DefaultLineWidthUnits,
            MiterLimit = DefaultMiterLimitUnits,
            FillAlpha = OpaqueAlphaUnits,
            StrokeAlpha = OpaqueAlphaUnits,
            Dash = [],
            Ctm = PdfMatrix.Identity,
        };
    }

    [Flags]
    private enum Parameter
    {
        None = 0,
        LineWidth = 1,
        LineCap = 2,
        LineJoin = 4,
        MiterLimit = 8,
        Dash = 16,
        FillColor = 32,
        StrokeColor = 64,
        ExtGState = 128,
        FillAlpha = 256,
        StrokeAlpha = 512,
        TextRenderMode = 1024,
    }

    /// <summary>Gets the number of states saved with <see cref="Save"/> and not yet restored: the <c>q</c> nesting depth.</summary>
    public int Depth => _saved.Count;

    /// <summary>Gets the current transformation matrix relative to the start of the content stream.</summary>
    public PdfMatrix Ctm => _current.Ctm;

    /// <summary>Saves the state, as <c>q</c> does.</summary>
    public void Save()
    {
        _saved.Add(_current);
    }

    /// <summary>Restores the state saved last, as <c>Q</c> does.</summary>
    /// <exception cref="InvalidOperationException">No state is saved.</exception>
    public void Restore()
    {
        if (_saved.Count == 0)
        {
            throw new InvalidOperationException("Q has no matching q.");
        }

        _current = _saved[^1];
        _saved.RemoveAt(_saved.Count - 1);
    }

    /// <summary>Concatenates a matrix to the current transformation matrix, as <c>cm</c> does.</summary>
    /// <param name="matrix">The matrix, applied before the current one.</param>
    public void Concatenate(in PdfMatrix matrix)
    {
        _current.Ctm = matrix.Then(_current.Ctm);
    }

    /// <summary>Records a line width and tells whether <c>w</c> must be written.</summary>
    /// <param name="units">The width in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool SetLineWidth(long units)
    {
        if (Has(Parameter.LineWidth) && _current.LineWidth == units)
        {
            return false;
        }

        _current.LineWidth = units;
        _current.Known |= Parameter.LineWidth;
        return true;
    }

    /// <summary>Records a line cap style and tells whether <c>J</c> must be written.</summary>
    /// <param name="cap">The PDF cap style: 0 butt, 1 round, 2 projecting square.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool SetLineCap(int cap)
    {
        if (Has(Parameter.LineCap) && _current.LineCap == cap)
        {
            return false;
        }

        _current.LineCap = cap;
        _current.Known |= Parameter.LineCap;
        return true;
    }

    /// <summary>Records a line join style and tells whether <c>j</c> must be written.</summary>
    /// <param name="join">The PDF join style: 0 miter, 1 round, 2 bevel.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool SetLineJoin(int join)
    {
        if (Has(Parameter.LineJoin) && _current.LineJoin == join)
        {
            return false;
        }

        _current.LineJoin = join;
        _current.Known |= Parameter.LineJoin;
        return true;
    }

    /// <summary>Records a miter limit and tells whether <c>M</c> must be written.</summary>
    /// <param name="units">The miter limit in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool SetMiterLimit(long units)
    {
        if (Has(Parameter.MiterLimit) && _current.MiterLimit == units)
        {
            return false;
        }

        _current.MiterLimit = units;
        _current.Known |= Parameter.MiterLimit;
        return true;
    }

    /// <summary>Records a dash pattern and tells whether <c>d</c> must be written.</summary>
    /// <param name="array">The dash array in units of 1/10,000; empty for a solid line.</param>
    /// <param name="phase">The dash phase in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the pattern differs from the one in effect or that one is unknown.</returns>
    public bool SetDash(ReadOnlySpan<long> array, long phase)
    {
        if (Has(Parameter.Dash) && _current.DashPhase == phase && array.SequenceEqual(_current.Dash))
        {
            return false;
        }

        // The array is replaced, never changed in place, so saved states can share it.
        _current.Dash = array.ToArray();
        _current.DashPhase = phase;
        _current.Known |= Parameter.Dash;
        return true;
    }

    /// <summary>Records a text rendering mode and tells whether <c>Tr</c> must be written.</summary>
    /// <param name="mode">The mode, 0 to 7.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool SetTextRenderMode(int mode)
    {
        if (Has(Parameter.TextRenderMode) && _current.TextRenderMode == mode)
        {
            return false;
        }

        _current.TextRenderMode = mode;
        _current.Known |= Parameter.TextRenderMode;
        return true;
    }

    /// <summary>Records a DeviceRGB fill color and tells whether <c>rg</c> must be written.</summary>
    /// <param name="red">The red component in units of 1/10,000.</param>
    /// <param name="green">The green component in units of 1/10,000.</param>
    /// <param name="blue">The blue component in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the color differs from the one in effect or that one is unknown.</returns>
    public bool SetFillColor(long red, long green, long blue)
    {
        var color = new Rgb(red, green, blue);
        if (Has(Parameter.FillColor) && _current.FillColor == color)
        {
            return false;
        }

        _current.FillColor = color;
        _current.Known |= Parameter.FillColor;
        return true;
    }

    /// <summary>Records a DeviceRGB stroke color and tells whether <c>RG</c> must be written.</summary>
    /// <param name="red">The red component in units of 1/10,000.</param>
    /// <param name="green">The green component in units of 1/10,000.</param>
    /// <param name="blue">The blue component in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the color differs from the one in effect or that one is unknown.</returns>
    public bool SetStrokeColor(long red, long green, long blue)
    {
        var color = new Rgb(red, green, blue);
        if (Has(Parameter.StrokeColor) && _current.StrokeColor == color)
        {
            return false;
        }

        _current.StrokeColor = color;
        _current.Known |= Parameter.StrokeColor;
        return true;
    }

    /// <summary>Records the ExtGState applied with <c>gs</c> and tells whether it must be written.</summary>
    /// <param name="name">The resource name of the ExtGState.</param>
    /// <returns><see langword="true"/> unless the same ExtGState was the last one applied in the current state.</returns>
    /// <remarks>An ExtGState of an unknown kind may set <c>/CA</c> and <c>/ca</c>, so the constant opacities are unknown afterwards (see <see cref="SetOpacityState"/>).</remarks>
    public bool SetExtGState(string name)
    {
        if (Has(Parameter.ExtGState) && string.Equals(_current.ExtGState, name, StringComparison.Ordinal))
        {
            return false;
        }

        _current.ExtGState = name;
        _current.Known = (_current.Known | Parameter.ExtGState) & ~(Parameter.FillAlpha | Parameter.StrokeAlpha);
        return true;
    }

    /// <summary>Tells whether the non-stroking (fill) constant opacity <c>/ca</c> must be set to a value.</summary>
    /// <param name="units">The opacity in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool NeedsFillAlpha(long units)
    {
        return !Has(Parameter.FillAlpha) || _current.FillAlpha != units;
    }

    /// <summary>Tells whether the stroking constant opacity <c>/CA</c> must be set to a value.</summary>
    /// <param name="units">The opacity in units of 1/10,000.</param>
    /// <returns><see langword="true"/> when the value differs from the one in effect or that one is unknown.</returns>
    public bool NeedsStrokeAlpha(long units)
    {
        return !Has(Parameter.StrokeAlpha) || _current.StrokeAlpha != units;
    }

    /// <summary>
    /// Records an ExtGState that sets the constant opacities and was applied with <c>gs</c>: the opacities it sets become known, the
    /// ones it leaves out keep their state, and the ExtGState becomes the last one applied.
    /// </summary>
    /// <param name="name">The resource name of the ExtGState.</param>
    /// <param name="strokeUnits">The <c>/CA</c> it sets in units of 1/10,000, or <see langword="null"/> when it has no <c>/CA</c>.</param>
    /// <param name="fillUnits">The <c>/ca</c> it sets in units of 1/10,000, or <see langword="null"/> when it has no <c>/ca</c>.</param>
    public void SetOpacityState(string name, long? strokeUnits, long? fillUnits)
    {
        _current.ExtGState = name;
        _current.Known |= Parameter.ExtGState;
        if (strokeUnits is { } stroke)
        {
            _current.StrokeAlpha = stroke;
            _current.Known |= Parameter.StrokeAlpha;
        }

        if (fillUnits is { } fill)
        {
            _current.FillAlpha = fill;
            _current.Known |= Parameter.FillAlpha;
        }
    }

    private bool Has(Parameter parameter)
    {
        return (_current.Known & parameter) != 0;
    }

    private readonly record struct Rgb(long Red, long Green, long Blue);

    private struct State
    {
        public Parameter Known;
        public long LineWidth;
        public int LineCap;
        public int LineJoin;
        public long MiterLimit;
        public long[] Dash;
        public long DashPhase;
        public Rgb FillColor;
        public Rgb StrokeColor;
        public int TextRenderMode;
        public long FillAlpha;
        public long StrokeAlpha;
        public string? ExtGState;
        public PdfMatrix Ctm;
    }
}
