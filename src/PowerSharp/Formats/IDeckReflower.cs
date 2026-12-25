// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface;

namespace PowerSharp.Formats;

/// <summary>What the mode <c>reflow</c> of the operation <c>resizeSlides</c> needs from a text layout service; the one of the rendering package has it (spec 40 FR-ENH-121).</summary>
internal interface IDeckReflower
{
    /// <summary>Changes the slide size and lays the content out for it.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="size">The new size, which is in range.</param>
    /// <param name="cancellationToken">Cancels before the first change.</param>
    /// <returns>The shapes that stand badly afterwards.</returns>
    IReadOnlyList<ReflowProblem> Reflow(Presentation presentation, SlideSize size, CancellationToken cancellationToken);
}

/// <summary>A shape that lies outside the slide or over a placeholder after a reflow.</summary>
/// <param name="Shape">The shape.</param>
/// <param name="Message">What is wrong with it.</param>
internal readonly record struct ReflowProblem(ElementRef Shape, string Message);
