// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>What a node of the compiled graph is.</summary>
internal enum TimeGraphKind
{
    /// <summary>A container whose children run side by side.</summary>
    Parallel,

    /// <summary>A container whose children run one after the other.</summary>
    Sequence,

    /// <summary>A container of which one child runs at a time.</summary>
    Exclusive,

    /// <summary>A behavior.</summary>
    Behavior,

    /// <summary>A sound or a video.</summary>
    Media,
}

/// <summary>A node of the timing tree, compiled (FR-ANI-400). It is not changed after <see cref="TimeGraph.Compile"/>. Times are milliseconds; infinity stands for indefinite.</summary>
internal sealed class TimeGraphNode
{
    /// <summary>Gets the position of the node in document order.</summary>
    public required int Index { get; init; }

    /// <summary>Gets the ID of the node in the file, 0 for one that has none.</summary>
    public required uint Id { get; init; }

    /// <summary>Gets what the node is.</summary>
    public required TimeGraphKind Kind { get; init; }

    /// <summary>Gets the index of the container, or for a sub node the index of its master; -1 for the root.</summary>
    public required int Parent { get; init; }

    /// <summary>Gets whether the node is in the list of sub nodes of its master.</summary>
    public bool IsSubNode { get; init; }

    /// <summary>Gets the position among the children of the container.</summary>
    public int Ordinal { get; init; }

    /// <summary>Gets or sets the index after the last node below this one.</summary>
    public int End { get; set; }

    /// <summary>Gets or sets the children.</summary>
    public int[] Children { get; set; } = [];

    /// <summary>Gets or sets the sub nodes.</summary>
    public int[] SubNodes { get; set; } = [];

    /// <summary>Gets the start conditions; none means a start with the container.</summary>
    public TimeGraphCondition[] Begin { get; init; } = [];

    /// <summary>Gets the end conditions.</summary>
    public TimeGraphCondition[] EndConditions { get; init; } = [];

    /// <summary>Gets which child ends a container that has no duration.</summary>
    public RuntimeNode EndSync { get; init; } = RuntimeNode.Last;

    /// <summary>Gets the index of the node that ends a container that has no duration, or -1.</summary>
    public int EndSyncNode { get; set; } = -1;

    /// <summary>Gets or sets the declared duration of one pass, or NaN when the children give it.</summary>
    public double Duration { get; set; } = double.NaN;

    /// <summary>Gets or sets how often the node runs.</summary>
    public double RepeatCount { get; set; } = 1;

    /// <summary>Gets or sets whether the count is in the file.</summary>
    public bool HasRepeatCount { get; set; }

    /// <summary>Gets or sets how long the node goes on repeating, or NaN.</summary>
    public double RepeatDuration { get; set; } = double.NaN;

    /// <summary>Gets or sets the speed; below 0 the node runs backwards.</summary>
    public double Speed { get; set; } = 1;

    /// <summary>Gets the part of a pass in which it speeds up.</summary>
    public double Accelerate { get; init; }

    /// <summary>Gets the part of a pass in which it slows down.</summary>
    public double Decelerate { get; init; }

    /// <summary>Gets whether each pass runs back to its start.</summary>
    public bool AutoReverse { get; init; }

    /// <summary>Gets the points of the time filter, or <see langword="null"/>.</summary>
    public (double Time, double Value)[]? FilterPoints { get; init; }

    /// <summary>Gets when the node may start again.</summary>
    public TimeNodeRestart Restart { get; init; }

    /// <summary>Gets what stays after the end.</summary>
    public TimeNodeFill Fill { get; init; }

    /// <summary>Gets when a sub node without start conditions starts.</summary>
    public MasterRelation? MasterRelation { get; init; }

    /// <summary>Gets whether the node is an effect that starts after the one before it.</summary>
    public bool IsAfterEffect { get; init; }

    /// <summary>Gets whether a sequence lets the running child go on when it moves on.</summary>
    public bool IsConcurrent { get; init; }

    /// <summary>Gets whether a sequence takes the running child to its end when it moves on.</summary>
    public bool SeeksOnNext { get; init; }

    /// <summary>Gets what moves a sequence on.</summary>
    public TimeGraphCondition[] Next { get; init; } = [];

    /// <summary>Gets whether a click on the slide moves a sequence on.</summary>
    public bool AdvancesOnClick { get; init; }

    /// <summary>Gets or sets the text passes of an iteration, or <see langword="null"/>.</summary>
    public IterationPlan? Iteration { get; set; }

    /// <summary>Gets or sets the schedule of the children in the time of one pass, when the pass has a time of its own; <see langword="null"/> when the children run in the time of the container.</summary>
    public TimelineSchedule? OwnSchedule { get; set; }

    /// <summary>Gets or sets the program of a behavior, or <see langword="null"/> when the node changes nothing.</summary>
    public BehaviorProgram? Program { get; set; }

    /// <summary>Gets or sets what the program changes.</summary>
    public TargetSlots Slots { get; set; }

    /// <summary>Gets or sets the target of a behavior or of an iterating effect, or <see langword="null"/>.</summary>
    public TargetKey? Key { get; set; }

    /// <summary>Gets or sets the index of the node whose text parts the behavior goes through, or -1.</summary>
    public int PlanNode { get; set; } = -1;

    /// <summary>Gets whether the node is there for the fade that takes the place of a moving entrance or exit (FR-ANI-587).</summary>
    public bool IsFadePlace { get; init; }

    /// <summary>Gets what happens when the node starts, or <see langword="null"/>.</summary>
    public TimelineEventSource? Event { get; init; }

    /// <summary>Gets or sets whether the node or one below it keeps its value until the slide ends.</summary>
    public bool HasTransitionFill { get; set; }

    /// <summary>Gets the position of the effect that holds the node in <see cref="TimeGraph.Effects"/>, or -1.</summary>
    public int Effect { get; init; } = -1;

    /// <summary>Gets whether the node is a container.</summary>
    public bool IsContainer => Kind <= TimeGraphKind.Exclusive;

    /// <summary>Gets whether one pass of the node has a time of its own, so that its children cannot run in the time of the container.</summary>
    public bool HasOwnTime => IsContainer && (HasRepeatCount || !double.IsNaN(RepeatDuration) || Speed != 1 || Accelerate > 0 || Decelerate > 0 || AutoReverse || FilterPoints is not null || Iteration is not null);

    /// <summary>Gets whether the node goes without an end but does not change anything after it started.</summary>
    public bool IsStill => Kind == TimeGraphKind.Media || (Kind == TimeGraphKind.Behavior && Program is null or { IsConstant: true });
}

/// <summary>What a condition waits for.</summary>
internal enum TimeGraphEvent
{
    /// <summary>The time after the start of the container, or the end of the node before it in a sequence.</summary>
    Offset,

    /// <summary>The next action of the sequence, or nothing outside a sequence.</summary>
    Indefinite,

    /// <summary>The start of a node.</summary>
    Begin,

    /// <summary>The end of a node.</summary>
    End,

    /// <summary>The next click on the slide.</summary>
    Next,

    /// <summary>A click on a shape.</summary>
    Shape,

    /// <summary>A bookmark of a sound or video.</summary>
    Bookmark,

    /// <summary>The command that stops sounds.</summary>
    StopSounds,

    /// <summary>Something that the engine does not see, such as a mouse that moves over a shape.</summary>
    Never,
}

/// <summary>A compiled condition.</summary>
/// <param name="Event">What it waits for.</param>
/// <param name="Delay">The time from there, in milliseconds.</param>
/// <param name="Node">The index of the node of <see cref="TimeGraphEvent.Begin"/> and <see cref="TimeGraphEvent.End"/>.</param>
/// <param name="ShapeId">The shape of <see cref="TimeGraphEvent.Shape"/> and <see cref="TimeGraphEvent.Bookmark"/>.</param>
/// <param name="Bookmark">The name of the bookmark.</param>
internal readonly record struct TimeGraphCondition(TimeGraphEvent Event, double Delay, int Node = -1, uint ShapeId = 0, string? Bookmark = null)
{
    /// <summary>Gets whether a click on a shape or a bookmark is what the condition waits for.</summary>
    /// <param name="shapeId">The ID of the shape.</param>
    /// <param name="bookmark">The bookmark, or <see langword="null"/> for a click.</param>
    /// <returns>Whether it is.</returns>
    public bool Matches(uint shapeId, string? bookmark)
    {
        return ShapeId == shapeId && (bookmark is null ? Event == TimeGraphEvent.Shape : Event == TimeGraphEvent.Bookmark && string.Equals(Bookmark, bookmark, StringComparison.Ordinal));
    }
}

/// <summary>A run of slots that a behavior changes.</summary>
/// <param name="First">The first slot.</param>
/// <param name="Count">The number of slots.</param>
/// <param name="Background">The slot of the shape without its text that changes too, or -1.</param>
internal readonly record struct TargetSlots(int First, int Count, int Background = -1);
