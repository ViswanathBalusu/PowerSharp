// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;

namespace PowerSharp.SmartArt;

/// <summary>Why a layout does not show a node (spec 18 section 6.16, FR-SMA-281).</summary>
public enum HiddenReason
{
    /// <summary>No iteration of the definition goes down to the node.</summary>
    DepthNotShown = 0,

    /// <summary>A point filter of an iteration removed it.</summary>
    TypeFiltered = 1,

    /// <summary>The count, start or step of an iteration skipped it.</summary>
    CountLimited = 2,

    /// <summary>The branch of a condition that would show it was not taken.</summary>
    ConditionExcluded = 3,
}

/// <summary>A hidden node with the reason.</summary>
/// <param name="Node">The key of the node.</param>
/// <param name="Reason">The reason.</param>
/// <param name="ElementPath">The path of the element of the layout definition that left it out; empty without a readable definition.</param>
public sealed record HiddenNodeExplanation(SmartArtNodeKey Node, HiddenReason Reason, string ElementPath);

/// <summary>What the layout engine did, as far as a caller asked for it (spec 18 section 6.16).</summary>
/// <param name="Entries">The steps, in the order of the presentation tree.</param>
/// <param name="HiddenNodes">The nodes that the layout does not show.</param>
public sealed record SmartArtLayoutTrace(IReadOnlyList<SmartArtTraceEntry> Entries, IReadOnlyList<HiddenNodeExplanation> HiddenNodes);

/// <summary>The kind of a step of a trace.</summary>
public enum TraceStep
{
    /// <summary>A constraint gave a value.</summary>
    Constraint = 0,

    /// <summary>A rule changed a value.</summary>
    Rule = 1,

    /// <summary>A font size was fitted to a shape.</summary>
    FontFit = 2,

    /// <summary>The content was scaled to fit.</summary>
    FrameFit = 3,

    /// <summary>Something was done in another way than the definition says; the detail has the diagnostic code.</summary>
    Fallback = 4,
}

/// <summary>One step of the layout of a diagram.</summary>
/// <param name="PresentationName">The name of the layout node; empty for a step of the whole diagram.</param>
/// <param name="Node">The key of the node that the layout node shows, or <see langword="null"/>.</param>
/// <param name="Step">The kind of the step.</param>
/// <param name="ElementPath">The path of the element of the layout definition; empty when there is none.</param>
/// <param name="Detail">The values, in the invariant culture.</param>
public sealed record SmartArtTraceEntry(string PresentationName, SmartArtNodeKey? Node, TraceStep Step, string ElementPath, string Detail);
