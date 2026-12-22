// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Animation;

/// <summary>What became of the search for an animation target.</summary>
public enum TargetResolutionStatus
{
    /// <summary>The page has what the target names.</summary>
    Resolved = 0,

    /// <summary>The page has no shape with the ID.</summary>
    MissingShape = 1,

    /// <summary>The shape has no shape with the ID inside it.</summary>
    MissingSubShape = 2,

    /// <summary>The shape has no text, or its text ends before the range does.</summary>
    MissingText = 3,

    /// <summary>The shape is no chart, or its chart does not have the series.</summary>
    MissingSeries = 4,

    /// <summary>The chart does not have the category.</summary>
    MissingCategory = 5,

    /// <summary>The shape is no SmartArt graphic, or its diagram does not have the node.</summary>
    MissingNode = 6,
}

/// <summary>What <see cref="AnimationTarget.Resolve"/> found on a page, or what is missing there (FR-ANI-092).</summary>
public sealed class TargetResolution
{
    internal TargetResolution(TargetResolutionStatus status)
    {
        Status = status;
    }

    /// <summary>Gets what became of the search.</summary>
    public TargetResolutionStatus Status { get; }

    /// <summary>Gets whether the page has what the target names.</summary>
    public bool IsResolved => Status == TargetResolutionStatus.Resolved;

    /// <summary>Gets what is missing, or <see langword="null"/> when nothing is.</summary>
    public string? Problem { get; internal init; }

    /// <summary>Gets the shape, or <see langword="null"/> for the slide, for a sound and when it is missing. For a shape inside another it is the inner one.</summary>
    public Shape? Shape { get; internal init; }

    /// <summary>Gets the paragraphs of a paragraph range; otherwise the list is empty.</summary>
    public IReadOnlyList<Paragraph> Paragraphs { get; internal init; } = [];

    /// <summary>Gets the text of a character range, or <see langword="null"/>.</summary>
    public TextRange? Text { get; internal init; }

    /// <summary>Gets the series of a chart element, or <see langword="null"/> when the target names none.</summary>
    public ChartSeries? Series { get; internal init; }

    /// <summary>Gets the zero-based category of a chart element, or <see langword="null"/> when the target names none.</summary>
    public int? CategoryIndex { get; internal init; }

    /// <summary>Gets the node of a SmartArt element, or <see langword="null"/> when the target names none.</summary>
    public SmartArtNode? Node { get; internal init; }
}
