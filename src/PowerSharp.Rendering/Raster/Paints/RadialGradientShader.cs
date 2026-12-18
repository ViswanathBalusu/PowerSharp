// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <see cref="RadialGradientPaint"/> (spec 25 section 4.7, FR-RAS-132, RR-RAS-008, T25.03.04): the two-circle radial
/// shading of ISO 32000-2 section 8.7.4.5 (type 3), evaluated at the centre of every pixel.
/// </summary>
/// <remarks>
/// <para>
/// <b>Parameter.</b> The circle at parameter s has the centre <c>c(s) = c0 + s (c1 − c0)</c> and the radius <c>r(s) = r0 + s (r1 − r0)</c>,
/// where (c0, r0) is the focal circle (t = 0) and (c1, r1) the end circle (t = 1). A pixel centre p takes the largest s with
/// <c>r(s) ≥ 0</c> and <c>‖p − c(s)‖ = r(s)</c>; <see cref="ExtendMapping"/> maps it into [0, 1] with the extend mode of the paint and the
/// pixel takes entry <see cref="GradientLut.IndexOf"/> of the gradient table. A pixel for which no such s exists is left unpainted
/// (transparent black), which happens outside the cone of a focal circle that is not inside the end circle.
/// </para>
/// <para>
/// <b>Operation order.</b> With <c>d = c1 − c0</c>, <c>δr = r1 − r0</c> and <c>q = p − c0</c> the condition is the quadratic
/// <c>a s² − 2 b s + c = 0</c>. The constants d, δr, <c>a = (dx² + dy²) − δr²</c>, <c>r0 δr</c> and <c>r0²</c> are computed once per command
/// in <see cref="double"/> and rounded to <see cref="float"/>. Per pixel, in <see cref="float"/> and without fused multiply-add:
/// <c>qx = px − c0x</c>, <c>qy = py − c0y</c>, <c>b = ((qx × dx) + (qy × dy)) + r0δr</c>, <c>c = ((qx × qx) + (qy × qy)) − r0²</c>. When a is
/// 0 the equation is linear and its root is <c>c ÷ (2 × b)</c> (none when b is 0). Otherwise <c>D = (b × b) − (a × c)</c>; a negative D
/// has no root; else, with <c>k = b + √D</c> when b ≥ 0 and <c>b − √D</c> otherwise, the roots are <c>k ÷ a</c> and <c>c ÷ k</c>, computed
/// without cancellation (a k of 0 is the double root 0). The larger root is taken when <c>r0 + (s × δr) ≥ 0</c> and it is finite, else the
/// smaller one on the same condition. The square root is the correctly rounded IEEE 754 one, so every platform gets the same bits.
/// </para>
/// <para>
/// <b>Covering gradients.</b> When a is negative, one circle strictly contains the other (‖d‖ &lt; |δr|), and every point of the plane
/// lies on a circle of the family: D is never negative and one of the two roots has r(s) ≥ 0. The shader then clamps a D that rounding
/// made negative to 0 and takes the smaller root when the larger one fails the radius test, so that no pixel is left unpainted by a
/// rounding error and the shader is opaque when its table is. This is the common OOXML <c>path="circle"</c> gradient, whose focal point lies
/// inside the end circle.
/// </para>
/// <para>
/// <b>Identical circles.</b> When the two circles coincide the gradient has no direction: with an end radius of 0 the whole plane takes
/// the colour of the last stop (a constant source), as SVG paints a gradient with a zero radius; with a positive radius nothing is painted,
/// as the HTML canvas does. Both follow the reference evaluator of S03.04.
/// </para>
/// </remarks>
internal sealed class RadialGradientShader : ISpanShader
{
    private readonly PaintSpaceMapper _mapper;
    private readonly GradientLut _table;
    private readonly ExtendMode _extend;
    private readonly bool _covering;
    private readonly float _focalX;
    private readonly float _focalY;
    private readonly float _r0;
    private readonly float _dx;
    private readonly float _dy;
    private readonly float _dr;
    private readonly float _a;
    private readonly float _r0Dr;
    private readonly float _r0Squared;

    private RadialGradientShader(RadialGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, double dx, double dy, double dr)
    {
        _mapper = mapper;
        _table = table;
        _extend = paint.Extend;
        _focalX = paint.FocalCenter.X;
        _focalY = paint.FocalCenter.Y;
        _r0 = paint.FocalRadius;
        _dx = (float)dx;
        _dy = (float)dy;
        _dr = (float)dr;
        double r0 = paint.FocalRadius;
        _a = (float)(((dx * dx) + (dy * dy)) - (dr * dr));
        _r0Dr = (float)(r0 * dr);
        _r0Squared = (float)(r0 * r0);
        _covering = _a < 0f;
    }

    /// <inheritdoc/>
    public bool IsOpaque => _covering && _table.IsOpaque;

    /// <summary>Creates the source that draws a radial gradient.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="mapper">The mapper from the device to the paint space of <paramref name="paint"/>.</param>
    /// <param name="table">The gradient table of the stops, space and alpha mode of <paramref name="paint"/>.</param>
    /// <param name="source">Receives the source when the method returns <see langword="true"/>: a shader, or a constant colour for two identical circles of radius 0.</param>
    /// <returns><see langword="false"/> when the gradient paints nothing: two identical circles with a positive radius.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/> or <paramref name="table"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(RadialGradientPaint paint, PaintSpaceMapper mapper, GradientLut table, out SpanSource source)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(table);
        double dx = (double)paint.Center.X - paint.FocalCenter.X;
        double dy = (double)paint.Center.Y - paint.FocalCenter.Y;
        double dr = (double)paint.Radius - paint.FocalRadius;
        if (dx == 0.0 && dy == 0.0 && dr == 0.0)
        {
            if (paint.Radius != 0f)
            {
                source = default;
                return false;
            }

            Rgba32 last = table[GradientLut.LastIndex];
            source = SpanSource.Solid(last.R, last.G, last.B, last.A);
            return true;
        }

        source = SpanSource.FromShader(new RadialGradientShader(paint, mapper, table, dx, dy, dr));
        return true;
    }

    /// <inheritdoc/>
    public void Shade(int x, int y, Span<byte> destination)
    {
        Span<uint> pixels = MemoryMarshal.Cast<byte, uint>(destination);
        ReadOnlySpan<uint> table = MemoryMarshal.Cast<byte, uint>(_table.Entries);
        for (int i = 0; i < pixels.Length; i++)
        {
            _mapper.Map(x + i, y, out float paintX, out float paintY);
            pixels[i] = TrySolve(paintX - _focalX, paintY - _focalY, out float s)
                ? table[GradientLut.IndexOf(ExtendMapping.Map(s, _extend))]
                : 0u;
        }
    }

    // Finds the parameter of the circle through the point q (relative to the focal centre), as the remarks of the type describe.
    private bool TrySolve(float qx, float qy, out float s)
    {
        float b = ((qx * _dx) + (qy * _dy)) + _r0Dr;
        float c = ((qx * qx) + (qy * qy)) - _r0Squared;
        if (_a == 0f)
        {
            s = c / (2f * b);
            return b != 0f && IsValid(s);
        }

        float discriminant = (b * b) - (_a * c);
        if (!(discriminant >= 0f))
        {
            if (!_covering)
            {
                s = 0f;
                return false;
            }

            discriminant = 0f;
        }

        float root = MathF.Sqrt(discriminant);
        float k = b >= 0f ? b + root : b - root;
        if (k == 0f)
        {
            s = 0f;
            return _covering || IsValid(s);
        }

        float first = k / _a;
        float second = c / k;
        float larger = first >= second ? first : second;
        float smaller = first >= second ? second : first;
        if (IsValid(larger))
        {
            s = larger;
            return true;
        }

        s = smaller;
        return _covering || IsValid(smaller);
    }

    private bool IsValid(float s)
    {
        return float.IsFinite(s) && _r0 + (s * _dr) >= 0f;
    }
}
