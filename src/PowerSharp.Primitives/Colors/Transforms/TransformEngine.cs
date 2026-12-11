// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>
/// The color transform engine (spec 04 section 6.8, FR-CORE-163): applies a list of transforms strictly in list order to a
/// running color, each in the space of its family. Everything stays in double precision without quantization between steps
/// (FR-CORE-173). The running color is gamma-encoded sRGB; the engine converts to the HSL hexcone model only for the hue,
/// saturation and luminance families and keeps the hue, saturation and lightness between consecutive steps of those families,
/// converting back to RGB only when a later step needs RGB or at the end (section 6.7).
/// </summary>
internal static class TransformEngine
{
    /// <summary>Applies transforms in list order to a color.</summary>
    /// <param name="color">The base color; its components are clamped to [0, 1] first (NaN counts as 0).</param>
    /// <param name="transforms">The transforms, applied from the first to the last.</param>
    /// <returns>The color after the last transform, clamped to [0, 1], in gamma-encoded RGB.</returns>
    /// <remarks>
    /// The limit of 256 transforms per spec (FR-CORE-177) is the resolver's business: the engine applies every transform it is
    /// given. A kind that is not a defined member leaves the color unchanged.
    /// </remarks>
    internal static RunningColor Apply(RunningColor color, ReadOnlySpan<ColorTransform> transforms)
    {
        return Apply(color, transforms, TransformSpaceTable.Default);
    }

    /// <summary>Applies transforms in list order to a color, taking the working space of each RGB-family kind from a table.</summary>
    /// <param name="color">The base color; its components are clamped to [0, 1] first (NaN counts as 0).</param>
    /// <param name="transforms">The transforms, applied from the first to the last.</param>
    /// <param name="spaces">The working spaces of the RGB families (FR-CORE-176).</param>
    /// <returns>The color after the last transform, clamped to [0, 1], in gamma-encoded RGB.</returns>
    internal static RunningColor Apply(RunningColor color, ReadOnlySpan<ColorTransform> transforms, TransformSpaceTable spaces)
    {
        var state = new State(color.Clamped(), spaces);
        foreach (ColorTransform transform in transforms)
        {
            state.Step(transform);
        }

        return state.ToRunningColor();
    }

    /// <summary>Applies one transform to a color.</summary>
    /// <param name="color">The base color; its components are clamped to [0, 1] first.</param>
    /// <param name="transform">The transform.</param>
    /// <returns>The color after the transform, clamped to [0, 1], in gamma-encoded RGB.</returns>
    internal static RunningColor Apply(RunningColor color, ColorTransform transform)
    {
        return Apply(color, new ReadOnlySpan<ColorTransform>(in transform), TransformSpaceTable.Default);
    }

    /// <summary>Applies one transform to a color, taking the working space of RGB-family kinds from a table.</summary>
    /// <param name="color">The base color; its components are clamped to [0, 1] first.</param>
    /// <param name="transform">The transform.</param>
    /// <param name="spaces">The working spaces of the RGB families (FR-CORE-176).</param>
    /// <returns>The color after the transform, clamped to [0, 1], in gamma-encoded RGB.</returns>
    internal static RunningColor Apply(RunningColor color, ColorTransform transform, TransformSpaceTable spaces)
    {
        return Apply(color, new ReadOnlySpan<ColorTransform>(in transform), spaces);
    }

    /// <summary>Clamps a value to [0, 1]; NaN becomes 0.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The clamped value.</returns>
    internal static double Clamp01(double value)
    {
        if (!(value > 0.0))
        {
            return 0.0;
        }

        return value > 1.0 ? 1.0 : value;
    }

    // The color between steps: either gamma-encoded RGB or HSL, never both, plus the alpha, which no family converts.
    private struct State
    {
        private double _r;
        private double _g;
        private double _b;
        private double _h;
        private double _s;
        private double _l;
        private double _a;
        private bool _isHsl;
        private readonly TransformSpaceTable _spaces;

        public State(RunningColor color, TransformSpaceTable spaces)
        {
            _spaces = spaces;
            _r = color.R;
            _g = color.G;
            _b = color.B;
            _a = color.A;
            _h = 0.0;
            _s = 0.0;
            _l = 0.0;
            _isHsl = false;
        }

        public void Step(ColorTransform transform)
        {
            ColorTransformKind kind = transform.Kind;
            if (AlphaTransforms.IsAlphaKind(kind))
            {
                _a = AlphaTransforms.Apply(transform, _a);
            }
            else if (HslTransforms.IsHslKind(kind))
            {
                EnsureHsl();
                HslTransforms.Apply(transform, ref _h, ref _s, ref _l);
            }
            else if (RgbTransforms.IsRgbKind(kind))
            {
                EnsureRgb();
                RgbTransforms.Apply(transform, _spaces.GetSpace(kind), ref _r, ref _g, ref _b);
            }
        }

        public RunningColor ToRunningColor()
        {
            EnsureRgb();
            return new RunningColor(_r, _g, _b, _a);
        }

        private void EnsureHsl()
        {
            if (!_isHsl)
            {
                HslConversion.RgbToHsl(_r, _g, _b, out _h, out _s, out _l);
                _isHsl = true;
            }
        }

        private void EnsureRgb()
        {
            if (_isHsl)
            {
                HslConversion.HslToRgb(_h, _s, _l, out _r, out _g, out _b);
                _r = Clamp01(_r);
                _g = Clamp01(_g);
                _b = Clamp01(_b);
                _isHsl = false;
            }
        }
    }
}
