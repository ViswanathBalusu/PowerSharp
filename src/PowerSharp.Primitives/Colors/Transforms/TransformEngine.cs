// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Primitives.Colors.Transforms;

/// <summary>
/// The color transform engine (spec 04 section 6.8, FR-CORE-163): applies a list of transforms strictly in list order to a
/// running color, each in the space of its family. Everything stays in double precision without quantization between steps
/// (FR-CORE-173). The running color is gamma-encoded sRGB in [0, 1] after every step: a step of the hue, saturation and
/// luminance families converts to the HSL hexcone model and back, so a color that reached white, black or a gray has lost its
/// hue for the next step (section 6.7), as in PowerPoint.
/// </summary>
internal static class TransformEngine
{
    private const double GrayTolerance = 1e-12;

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

    // The color between steps: gamma-encoded RGB in [0, 1] and the alpha, which no family converts.
    private struct State
    {
        private double _r;
        private double _g;
        private double _b;
        private double _a;
        private readonly TransformSpaceTable _spaces;

        public State(RunningColor color, TransformSpaceTable spaces)
        {
            _spaces = spaces;
            _r = color.R;
            _g = color.G;
            _b = color.B;
            _a = color.A;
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
                StepHsl(transform);
            }
            else if (RgbTransforms.IsRgbKind(kind))
            {
                RgbTransforms.Apply(transform, _spaces.GetSpace(kind), ref _r, ref _g, ref _b);
            }
        }

        public readonly RunningColor ToRunningColor()
        {
            return new RunningColor(_r, _g, _b, _a);
        }

        private void StepHsl(ColorTransform transform)
        {
            // Rounding can leave a gray whose components differ in the last bits, from which a hue and a saturation of any size would follow.
            bool isGray = Math.Max(_r, Math.Max(_g, _b)) - Math.Min(_r, Math.Min(_g, _b)) < GrayTolerance;
            if (isGray)
            {
                _g = _r;
                _b = _r;
            }

            HslConversion.RgbToHsl(_r, _g, _b, out double hue, out double saturation, out double lightness);
            HslTransforms.Apply(transform, ref hue, ref saturation, ref lightness);
            HslConversion.HslToRgb(hue, saturation, lightness, out _r, out _g, out _b);
            if (isGray && hue == 0.0 && saturation != 0.0)
            {
                // PowerPoint gives a gray that receives a saturation the hue 0, but for blue it continues the first segment of the hue circle to -120 degrees
                // instead of taking 240: 3p - 2q in the terms of section 6.7, where red is q and green is p (spec 04 section 6.8).
                _b = (3.0 * _g) - (2.0 * _r);
            }

            _r = Clamp01(_r);
            _g = Clamp01(_g);
            _b = Clamp01(_b);
        }
    }
}
