// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Colors.Transforms;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// Turns a declared <see cref="ColorSpec"/> into the <see cref="ColorF"/> a renderer paints, in the context of the element the
/// color belongs to (spec 04 section 6.9, FR-CORE-190 to FR-CORE-197, FR-CORE-199).
/// </summary>
/// <remarks>
/// <para>
/// The resolver computes the base color of the spec by kind, then applies the transforms of the spec in order with the engine
/// of spec 04 section 6.8. A scheme color asks <see cref="IColorContext.GetSchemeColor(SchemeColor)"/> for the spec of its slot and
/// resolves that spec first, with its own transforms, so that the transforms of the referencing spec apply to the result
/// (FR-CORE-191). The recursion stops at depth 8 and at a spec that is already being resolved (FR-CORE-192). At most 256
/// transforms of a spec are applied (FR-CORE-177), so that resolving a spec costs at most 8 x 256 transform steps (FR-CORE-342).
/// </para>
/// <para>
/// Resolution is pure: the same spec and the same context state give bit-identical results on every platform (FR-CORE-197).
/// Everything is computed in double precision without quantization between steps, and the result is narrowed to
/// <see cref="float"/> once; reducing a <see cref="ColorF"/> to 8 bits is the job of <see cref="Quantization"/> alone.
/// A problem never throws: an unusable color resolves to opaque black, and the diagnostic goes to the reporter or, with
/// <see cref="Explain(ColorSpec, IColorContext)"/>, to <see cref="ColorResolution.DiagnosticCodes"/>.
/// </para>
/// <para>
/// A transform whose value is outside the schema range of its element is applied as it was read, the way the engine clamps every
/// step (spec 04 section 6.8), and the resolution reports PS0403 once.
/// </para>
/// </remarks>
public static class ColorResolver
{
    /// <summary>The deepest level of scheme or placeholder-color recursion; a spec at a deeper level resolves to black with PS0401 (FR-CORE-192).</summary>
    internal const int MaxDepth = 8;

    /// <summary>The number of transforms of one spec that are applied; the rest are kept but skipped with PS0407 (FR-CORE-177).</summary>
    internal const int MaxTransforms = 256;

    /// <summary>Resolves a spec to its effective color (FR-CORE-190).</summary>
    /// <param name="spec">The declared color.</param>
    /// <param name="context">The context that supplies scheme colors and the system color policy.</param>
    /// <returns>The color: gamma-encoded sRGB with straight alpha. A problem gives opaque black as the base color of the failing part; see <see cref="Explain(ColorSpec, IColorContext)"/> for what went wrong.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static ColorF Resolve(ColorSpec spec, IColorContext context)
    {
        return Resolve(spec, context, null);
    }

    /// <summary>Resolves a spec to its effective color and reports the problems it meets to a reporter (FR-CORE-190).</summary>
    /// <param name="spec">The declared color.</param>
    /// <param name="context">The context that supplies scheme colors and the system color policy.</param>
    /// <param name="reporter">
    /// The reporter of the operation the color is resolved for, or <see langword="null"/> to report nothing. Each of PS0401 to
    /// PS0405 and PS0407 is reported at most once per call, and only when the reporter wants it (FR-DIA-049).
    /// </param>
    /// <returns>The color: gamma-encoded sRGB with straight alpha.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static ColorF Resolve(ColorSpec spec, IColorContext context, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(context);

        var walk = new Walk(context, reporter, explain: false);
        return walk.ResolveSpec(spec, 0).ToColorF();
    }

    /// <summary>
    /// Resolves a spec like <see cref="Resolve(ColorSpec, IColorContext)"/> and records how: the base color, each applied step with its
    /// intermediate color, the final color and the diagnostic codes raised (FR-CORE-196).
    /// </summary>
    /// <param name="spec">The declared color.</param>
    /// <param name="context">The context that supplies scheme colors and the system color policy.</param>
    /// <returns>The explanation; its <see cref="ColorResolution.Color"/> equals the result of <see cref="Resolve(ColorSpec, IColorContext)"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static ColorResolution Explain(ColorSpec spec, IColorContext context)
    {
        return Explain(spec, context, null);
    }

    /// <summary>Explains a resolution and also reports the problems it meets to a reporter (FR-CORE-196).</summary>
    /// <param name="spec">The declared color.</param>
    /// <param name="context">The context that supplies scheme colors and the system color policy.</param>
    /// <param name="reporter">The reporter of the operation, or <see langword="null"/> to report nothing; the codes are returned in the result either way.</param>
    /// <returns>The explanation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="spec"/> or <paramref name="context"/> is <see langword="null"/>.</exception>
    public static ColorResolution Explain(ColorSpec spec, IColorContext context, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(spec);
        ArgumentNullException.ThrowIfNull(context);

        var walk = new Walk(context, reporter, explain: true);
        var color = walk.ResolveSpec(spec, 0).ToColorF();
        return walk.ToResolution(color);
    }

    // The specs that are being resolved, outermost first: depth 0 to MaxDepth.
    [InlineArray(MaxDepth + 1)]
    private struct SpecStack
    {
        private ColorSpec? _element;
    }

    // One resolution. A struct on the caller's stack, so that Resolve allocates nothing for an ordinary color.
    private struct Walk
    {
        private static readonly RunningColor s_black = new(0.0, 0.0, 0.0, 1.0);

        private readonly IColorContext _context;
        private readonly DiagnosticsReporter? _reporter;
        private readonly List<ColorResolutionStep>? _steps;
        private readonly List<DiagnosticCode>? _codes;
        private SpecStack _stack;
        private int _raised;
        private ColorF _rootBase;

        public Walk(IColorContext context, DiagnosticsReporter? reporter, bool explain)
        {
            _context = context;
            _reporter = reporter;
            _steps = explain ? [] : null;
            _codes = explain ? [] : null;
            _raised = 0;
            _rootBase = default;
        }

        public readonly ColorResolution ToResolution(ColorF color)
        {
            return new ColorResolution(color, _rootBase, _steps?.ToArray(), _codes?.ToArray());
        }

        public RunningColor ResolveSpec(ColorSpec spec, int depth)
        {
            if (depth > MaxDepth || IsOnStack(spec, depth))
            {
                Raise(DiagnosticDescriptors.ColorResolutionCycle);
                RecordBase(depth, s_black);
                return s_black;
            }

            _stack[depth] = spec;
            RunningColor start = ResolveBase(spec, depth, out bool fromSlot);
            if (!fromSlot)
            {
                RecordBase(depth, start);
            }
            else if (depth == 0)
            {
                _rootBase = start.ToColorF();
            }

            return ApplyTransforms(spec, start, depth);
        }

        private readonly bool IsOnStack(ColorSpec spec, int depth)
        {
            for (int i = 0; i < depth; i++)
            {
                if (_stack[i]!.Equals(spec))
                {
                    return true;
                }
            }

            return false;
        }

        private void RecordBase(int depth, RunningColor color)
        {
            var resolved = color.ToColorF();
            if (depth == 0)
            {
                _rootBase = resolved;
            }

            _steps?.Add(new ColorResolutionStep(depth, null, resolved));
        }

        private RunningColor ResolveBase(ColorSpec spec, int depth, out bool fromSlot)
        {
            fromSlot = false;
            switch (spec.Kind)
            {
                case ColorKind.Srgb:
                    return RunningColor.FromRgb24(spec.Srgb);
                case ColorKind.ScRgb:
                    return ScRgbBase(spec.ScRgb);
                case ColorKind.Hsl:
                    return HslBase(spec.Hsl);
                case ColorKind.Scheme:
                    return SchemeBase(spec, depth, out fromSlot);
                case ColorKind.System:
                    return SystemBase(spec);
                case ColorKind.Preset:
                    if (PresetColors.GetCanonical(spec.Preset) == PresetColor.Unknown)
                    {
                        Raise(DiagnosticDescriptors.UnknownColorToken);
                        return s_black;
                    }

                    return RunningColor.FromRgb24(PresetColors.GetRgb(spec.Preset));
                default:
                    // ColorKind.Unknown, and a kind that is not a defined member.
                    Raise(DiagnosticDescriptors.UnknownColorToken);
                    return s_black;
            }
        }

        private RunningColor ScRgbBase(ScRgbValue value)
        {
            // Each component is linear light as a fraction (Units / 100,000), clamped to [0, 1], then encoded (spec 04 section 6.9).
            double r = ClampBase(value.R.ToFraction());
            double g = ClampBase(value.G.ToFraction());
            double b = ClampBase(value.B.ToFraction());
            return new RunningColor(SrgbTransfer.Encode(r), SrgbTransfer.Encode(g), SrgbTransfer.Encode(b), 1.0);
        }

        private RunningColor HslBase(HslValue value)
        {
            // The hue is normalized to [0, 360); saturation and luminance are clamped to [0, 1] (FR-CORE-199).
            double hue = value.Hue.Normalize().Degrees;
            double saturation = ClampBase(value.Saturation.ToFraction());
            double luminance = ClampBase(value.Luminance.ToFraction());
            return RunningColor.FromHsl(hue, saturation, luminance, 1.0).Clamped();
        }

        private RunningColor SchemeBase(ColorSpec spec, int depth, out bool fromSlot)
        {
            fromSlot = false;
            SchemeColor slot = spec.Scheme;
            if ((uint)slot >= (uint)SchemeColor.Unknown)
            {
                Raise(DiagnosticDescriptors.UnknownColorToken);
                return s_black;
            }

            ColorSpec? slotSpec = _context.GetSchemeColor(slot);
            if (slotSpec is null)
            {
                Raise(slot == SchemeColor.PlaceholderColor ? DiagnosticDescriptors.PlaceholderColorWithoutContext : DiagnosticDescriptors.SchemeColorUnavailable);
                return s_black;
            }

            fromSlot = true;
            return ResolveSpec(slotSpec, depth + 1);
        }

        private RunningColor SystemBase(ColorSpec spec)
        {
            SystemColor color = spec.System;
            if ((uint)color >= (uint)SystemColor.Unknown)
            {
                Raise(DiagnosticDescriptors.UnknownColorToken);
                return s_black;
            }

            SystemColorPolicy policy = _context.SystemColors ?? SystemColorPolicy.Default;
            if (policy.PreferLastColor && spec.LastColor is { } last)
            {
                return RunningColor.FromRgb24(last);
            }

            if (policy.Overrides is { } overrides && overrides.TryGetValue(color, out Rgb24 overridden))
            {
                return RunningColor.FromRgb24(overridden);
            }

            if (SystemColorTable.TryGetRgb(color, out Rgb24 builtIn))
            {
                return RunningColor.FromRgb24(builtIn);
            }

            Raise(DiagnosticDescriptors.UnknownColorToken);
            return s_black;
        }

        private RunningColor ApplyTransforms(ColorSpec spec, RunningColor start, int depth)
        {
            IReadOnlyList<ColorTransform> list = spec.Transforms;
            int total = list.Count;
            if (total == 0)
            {
                return start;
            }

            int count = total > MaxTransforms ? MaxTransforms : total;
            if (total > MaxTransforms)
            {
                Raise(DiagnosticDescriptors.TooManyColorTransforms);
            }

            Span<ColorTransform> transforms = count <= 32 ? stackalloc ColorTransform[32] : new ColorTransform[count];
            transforms = transforms[..count];
            for (int i = 0; i < count; i++)
            {
                ColorTransform transform = list[i];
                transforms[i] = transform;
                if (!transform.IsInSchemaRange)
                {
                    Raise(DiagnosticDescriptors.ColorValueOutOfRange);
                }
            }

            if (_steps is null)
            {
                return TransformEngine.Apply(start, transforms);
            }

            // Explain: the color after each step is the engine's result for the prefix up to that step; the last prefix is the whole
            // list, so the final color is exactly the one Resolve computes.
            RunningColor result = start;
            for (int i = 0; i < count; i++)
            {
                result = TransformEngine.Apply(start, transforms[..(i + 1)]);
                _steps.Add(new ColorResolutionStep(depth, transforms[i], result.ToColorF()));
            }

            return result;
        }

        // Clamps a base component to [0, 1] and reports PS0403 when that changed it (FR-CORE-199).
        private double ClampBase(double value)
        {
            if (value >= 0.0 && value <= 1.0)
            {
                return value;
            }

            Raise(DiagnosticDescriptors.ColorValueOutOfRange);
            return value < 0.0 ? 0.0 : 1.0;
        }

        // Records a diagnostic code the first time it is raised in this resolution and passes it to the reporter when it wants it.
        private void Raise(DiagnosticDescriptor descriptor)
        {
            int bit = 1 << descriptor.Code.Number;
            if ((_raised & bit) != 0)
            {
                return;
            }

            _raised |= bit;
            _codes?.Add(descriptor.Code);
            if (_reporter is { } reporter && reporter.IsEnabled(descriptor))
            {
                reporter.Report(descriptor);
            }
        }
    }
}
