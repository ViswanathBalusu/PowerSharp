// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// The result of <see cref="ColorResolver.Explain(ColorSpec, IColorContext)"/>: the resolved color together with the base color,
/// every step that was applied on the way and the diagnostic codes that were raised (FR-CORE-196). <c>DeckView</c>, tests and
/// the command line use it to show why a color looks the way it does.
/// </summary>
/// <remarks>
/// <see cref="Color"/> is bit-identical to what <see cref="ColorResolver.Resolve(ColorSpec, IColorContext)"/> returns for the same
/// spec and context (FR-CORE-197). The steps are in the order they were applied: for a scheme color, the steps of the slot's spec
/// (depth 1 and deeper) come first and the transforms of the referencing spec (depth 0) last.
/// </remarks>
public sealed class ColorResolution
{
    private static readonly ColorResolutionStep[] s_noSteps = [];
    private static readonly DiagnosticCode[] s_noCodes = [];

    private readonly ReadOnlyCollection<ColorResolutionStep> _steps;
    private readonly ReadOnlyCollection<DiagnosticCode> _codes;

    internal ColorResolution(ColorF color, ColorF baseColor, ColorResolutionStep[]? steps, DiagnosticCode[]? codes)
    {
        Color = color;
        BaseColor = baseColor;
        _steps = new ReadOnlyCollection<ColorResolutionStep>(steps is { Length: > 0 } ? steps : s_noSteps);
        _codes = new ReadOnlyCollection<DiagnosticCode>(codes is { Length: > 0 } ? codes : s_noCodes);
    }

    /// <summary>Gets the resolved color: gamma-encoded sRGB with straight alpha, each component in [0, 1].</summary>
    public ColorF Color { get; }

    /// <summary>
    /// Gets the base color of the explained spec before its own transforms: the color of its model, or for a scheme color the
    /// resolved color of the slot's spec, with the slot's own transforms already applied (FR-CORE-191).
    /// </summary>
    public ColorF BaseColor { get; }

    /// <summary>
    /// Gets the steps in the order they were applied: each base color and each applied transform with the intermediate color after it.
    /// A transform beyond the limit of 256 per spec is not applied and has no step (FR-CORE-177).
    /// </summary>
    public IReadOnlyList<ColorResolutionStep> Steps => _steps;

    /// <summary>
    /// Gets the codes of the diagnostics the resolution raised (PS0401 to PS0405 and PS0407), each code once, in the order it was first
    /// raised; empty when the color resolved without a problem.
    /// </summary>
    public IReadOnlyList<DiagnosticCode> DiagnosticCodes => _codes;

    /// <summary>Gets a value telling whether the resolution raised any diagnostic.</summary>
    public bool HasDiagnostics => _codes.Count > 0;

    /// <summary>Returns a short text for debugging with the step count and the diagnostic codes.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"ColorResolution {_steps.Count} steps, {_codes.Count} diagnostics");
    }
}

/// <summary>
/// One step of an explained resolution: the base color of a spec, or one applied transform, with the color after it
/// (<see cref="ColorResolution.Steps"/>).
/// </summary>
/// <param name="Depth">0 for the explained spec; 1 and deeper for the specs of scheme slots it resolved through.</param>
/// <param name="Transform">The transform that was applied, or <see langword="null"/> when the step is the base color of the spec at <paramref name="Depth"/>.</param>
/// <param name="Color">The color after the step, in the range of <see cref="ColorF"/>. For a transform it is the running color after that transform and all before it.</param>
public readonly record struct ColorResolutionStep(int Depth, ColorTransform? Transform, ColorF Color)
{
    /// <summary>Gets a value telling whether the step is the base color of a spec and not a transform.</summary>
    public bool IsBase => Transform is null;
}
