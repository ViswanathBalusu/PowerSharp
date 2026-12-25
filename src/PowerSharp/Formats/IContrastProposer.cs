// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formats;

/// <summary>What the operation <c>fixContrast</c> needs from a text layout service; the one of the rendering package has it.</summary>
internal interface IContrastProposer
{
    /// <summary>Finds the text of a slide with too little contrast and a color for it. The slide is not changed.</summary>
    /// <param name="slide">The slide.</param>
    /// <param name="scope">What to look at, or <see langword="null"/> for the whole slide.</param>
    /// <param name="cancellationToken">Cancels the measurement.</param>
    /// <returns>One entry for each run of text with too little contrast, or <see langword="null"/> when the slide cannot be measured.</returns>
    IReadOnlyList<ContrastProposal>? Propose(Slide slide, RefScopeSet? scope, CancellationToken cancellationToken);
}

/// <summary>Text with too little contrast.</summary>
/// <param name="Ref">The ref of the text range.</param>
/// <param name="Ratio">The contrast ratio that it has.</param>
/// <param name="Required">The ratio that WCAG 2.2 AA asks for.</param>
/// <param name="Color">The nearest color with enough contrast, or <see langword="null"/> when no color has it on all of the background.</param>
/// <param name="NewRatio">The ratio with that color, or 0.</param>
internal sealed record ContrastProposal(ElementRef Ref, double Ratio, double Required, ColorSpec? Color, double NewRatio);
