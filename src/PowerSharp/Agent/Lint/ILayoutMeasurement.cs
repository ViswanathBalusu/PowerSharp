// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>
/// What the layout lint rules of <c>PowerSharp.Rendering</c> ask for (spec 38 section 7, FR-AIX-051; PSL3820 to PSL3827): the measured
/// layout of one slide, taken from the engine that renders it, so that what lint says matches what a viewer sees.
/// </summary>
/// <remarks>
/// <para>
/// The interface sits in the core package, which has no reference to rendering: it has only types of the core and of
/// <c>PowerSharp.Primitives</c>, in points. <c>PowerSharp.Rendering</c> implements it on the scene builder and its text layout, caches the
/// result per slide and presentation version, and hands it to the layout rules through its lint module (<c>RenderingLintModule</c>). A
/// rule never lays out text or computes bounds itself.
/// </para>
/// <para>
/// A run of <see cref="DeckLinter"/> does not change the presentation, so an implementation may cache by slide and
/// <see cref="Presentation.Version"/>, and several runs may call it at once: an implementation is safe to call from several threads.
/// </para>
/// </remarks>
public interface ILayoutMeasurement
{
    /// <summary>Measures the layout of a slide as it is drawn: master, layout and slide shapes that appear on it, with the effective values.</summary>
    /// <param name="slide">The slide, which is not changed.</param>
    /// <param name="cancellationToken">A token that cancels the measurement.</param>
    /// <returns>
    /// The measurement. An element whose measurement failed is left out of <see cref="SlideMeasurement.Elements"/>, never guessed
    /// (spec 24 FR-SCN-521), so a rule reports nothing about it.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="slide"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// The slide cannot be measured at all, for example because its layout cannot be built. The linter notes the failure
    /// (<see cref="LintNoteKind.RuleFailed"/>) and goes on with the next slide.
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
    SlideMeasurement MeasureSlide(Slide slide, CancellationToken cancellationToken);
}
