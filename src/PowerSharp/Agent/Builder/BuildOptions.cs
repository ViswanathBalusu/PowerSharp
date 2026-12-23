// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.AgentInterface.Builder;

/// <summary>What the builder does with text that does not fit its placeholder (spec 38 section 9).</summary>
public enum OverflowStep
{
    /// <summary>Turns on normal autofit.</summary>
    Autofit,

    /// <summary>Shrinks the text down to <see cref="OverflowPolicy.MinFontSizePoints"/>.</summary>
    Shrink,

    /// <summary>Continues on further slides titled "&lt;title&gt; (cont.)".</summary>
    Split,

    /// <summary>Fails the build.</summary>
    Error,
}

/// <summary>The steps tried in order when text does not fit, and their limits.</summary>
public sealed record OverflowPolicy
{
    /// <summary>Gets the steps in the order they are tried: autofit, shrink, split and error unless given.</summary>
    public IReadOnlyList<OverflowStep> Steps { get => field ?? [OverflowStep.Autofit, OverflowStep.Shrink, OverflowStep.Split, OverflowStep.Error]; init; }

    /// <summary>Gets the smallest font size the shrink step goes down to, in points.</summary>
    public double MinFontSizePoints { get; init; } = 12;

    /// <summary>Gets the most continuation slides one outline slide may become.</summary>
    public int MaxContinuationSlides { get; init; } = 10;
}

/// <summary>The options of <c>DeckBuilder</c> (spec 38 section 9).</summary>
public sealed record BuildOptions
{
    /// <summary>Gets the template to build on; it wins over <see cref="DeckOutline.Template"/>.</summary>
    public Presentation? Template { get; init; }

    /// <summary>Gets the resolver of <see cref="DeckOutline.Template"/>; it returns <see langword="null"/> for an unknown name.</summary>
    public Func<string, Presentation?>? ResolveTemplate { get; init; }

    /// <summary>
    /// Gets the resolver of <see cref="OutlineImage.Source"/>; it returns <see langword="null"/> for an unknown source. It is the only way
    /// the builder gets picture bytes other than blob references (FR-AIX-183).
    /// </summary>
    public Func<string, ReadOnlyMemory<byte>?>? ResolveImage { get; init; }

    /// <summary>Gets the overflow policy.</summary>
    public OverflowPolicy Overflow { get => field ?? new(); init; }

    /// <summary>
    /// Gets the layout services, whose <see cref="LayoutServices.TextFit"/> measures the text. Without it the builder estimates from the number of characters;
    /// the package PowerSharp.Rendering has one (<c>RenderingLayoutServices.Default</c>).
    /// </summary>
    public LayoutServices Layout { get => field ?? LayoutServices.None; init; }

    /// <summary>Gets what estimates how much text the placeholders hold when layouts are compared; <see cref="CapacityEstimator.Heuristic"/> unless given.</summary>
    public IPlaceholderCapacityEstimator Capacity { get => field ?? CapacityEstimator.Heuristic; init; }

    /// <summary>Gets the linter that checks the deck for the report; the structural rules unless given.</summary>
    public DeckLinter Linter { get => field ?? new(); init; }

    /// <summary>
    /// Gets the handler that receives the progress of the build (FR-AIX-143, FR-DIA-210), or <see langword="null"/> (the default) for none. It is
    /// called on the thread that builds, throttled as FR-DIA-212 says: <see cref="ProgressPhase.Applying"/> counts the outline slides,
    /// <see cref="ProgressPhase.Linting"/> follows, and a build that gives a deck ends with fraction 1. An exception of the handler ends the build
    /// and propagates.
    /// </summary>
    public IProgress<ProgressInfo>? Progress { get; init; }

    /// <summary>Gets the clock of the progress throttle, for tests; <see langword="null"/> means the system clock.</summary>
    internal TimeProvider? TimeProvider { get; init; }
}
