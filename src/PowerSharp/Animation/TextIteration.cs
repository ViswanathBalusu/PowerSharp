// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>The unit of the text that an iteration steps over (<c>p:iterate@type</c>, <c>ST_IterateType</c>, spec 20 section 3.4, FR-ANI-046, SR-ANI-050).</summary>
public enum IterationUnit
{
    /// <summary>A whole element: a paragraph of the target text, or the shape when it has no text range (<c>el</c>, the default).</summary>
    Element,

    /// <summary>A word (<c>wd</c>).</summary>
    Word,

    /// <summary>A letter (<c>lt</c>).</summary>
    Letter,
}

/// <summary>
/// How a time node repeats over the parts of its target text (<c>p:iterate</c>, <c>CT_TLIterateData</c>, spec 20 sections 3.4 and
/// 6.9, FR-ANI-046, FR-ANI-047, SR-ANI-050): the unit, the direction and the interval between the starts of the parts, which is a
/// fraction of the node's duration (<c>p:tmPct</c>) or an absolute time (<c>p:tmAbs</c>).
/// </summary>
/// <remarks>
/// <para>
/// Exactly one interval is set: a fraction or a time. The constructors throw when both or neither is given, and the properties
/// have no setters, so an iteration is always valid and a changed one is a new value. The type has value equality.
/// </para>
/// <para>
/// An <c>iterate</c> element without an interval child has the default interval of 10% of the duration (FR-ANI-047);
/// <see cref="WithDefaultInterval"/> creates it and <see cref="IsIntervalDefaulted"/> remembers that the file did not declare the
/// interval. The writer always writes it, for PowerPoint does not open a file without.
/// </para>
/// </remarks>
public sealed record TextIteration
{
    /// <summary>The interval of an iteration without an interval child, 10% of the duration (<c>ST_PositivePercentage</c> default of <c>p:tmPct</c>, FR-ANI-047).</summary>
    public static readonly Ratio DefaultIntervalFraction = Ratio.FromPercent(10);

    /// <summary>Initializes an iteration whose interval is a fraction of the node's duration.</summary>
    /// <param name="unit">The unit of the parts.</param>
    /// <param name="backwards">Whether the parts start from the last one.</param>
    /// <param name="intervalFraction">The interval as a fraction of the duration, 0 or more where <see cref="Ratio.One"/> is 100%.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not a member of <see cref="IterationUnit"/>, or <paramref name="intervalFraction"/> is negative.</exception>
    public TextIteration(IterationUnit unit, bool backwards, Ratio intervalFraction)
        : this(unit, backwards, intervalFraction, null)
    {
    }

    /// <summary>Initializes an iteration whose interval is an absolute time.</summary>
    /// <param name="unit">The unit of the parts.</param>
    /// <param name="backwards">Whether the parts start from the last one.</param>
    /// <param name="intervalTime">The interval as a time.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not a member of <see cref="IterationUnit"/>.</exception>
    public TextIteration(IterationUnit unit, bool backwards, TimeValue intervalTime)
        : this(unit, backwards, null, intervalTime)
    {
    }

    /// <summary>Initializes an iteration from the two interval choices, of which exactly one must be set.</summary>
    /// <param name="unit">The unit of the parts.</param>
    /// <param name="backwards">Whether the parts start from the last one.</param>
    /// <param name="intervalFraction">The interval as a fraction of the duration, or <see langword="null"/>.</param>
    /// <param name="intervalTime">The interval as a time, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not a member of <see cref="IterationUnit"/>, or <paramref name="intervalFraction"/> is negative.</exception>
    /// <exception cref="ArgumentException">Both intervals are set, or neither is.</exception>
    public TextIteration(IterationUnit unit, bool backwards, Ratio? intervalFraction, TimeValue? intervalTime)
    {
        ModelProperty.ThrowIfUndefined(unit, nameof(unit));
        if (intervalFraction is not null && intervalTime is not null)
        {
            throw new ArgumentException(
                "An iteration has exactly one interval, but both a fraction of the duration and a time were given. Set intervalFraction (p:tmPct) or intervalTime (p:tmAbs), not both.",
                nameof(intervalTime));
        }

        if (intervalFraction is null && intervalTime is null)
        {
            throw new ArgumentException(
                "An iteration has exactly one interval, but neither a fraction of the duration nor a time was given. Set intervalFraction (p:tmPct) or intervalTime (p:tmAbs), or use WithDefaultInterval.",
                nameof(intervalFraction));
        }

        if (intervalFraction is { Units: < 0 } negative)
        {
            throw new ArgumentOutOfRangeException(nameof(intervalFraction), negative, "The interval cannot be negative.");
        }

        Unit = unit;
        Backwards = backwards;
        IntervalFraction = intervalFraction;
        IntervalTime = intervalTime;
    }

    private TextIteration(IterationUnit unit, bool backwards)
    {
        ModelProperty.ThrowIfUndefined(unit, nameof(unit));
        Unit = unit;
        Backwards = backwards;
        IntervalFraction = DefaultIntervalFraction;
        IsIntervalDefaulted = true;
    }

    /// <summary>Gets the unit of the parts (<c>type</c>).</summary>
    public IterationUnit Unit { get; }

    /// <summary>Gets a value indicating whether the parts start from the last one (<c>backwards</c>).</summary>
    public bool Backwards { get; }

    /// <summary>Gets the interval as a fraction of the node's duration (<c>p:tmPct</c>), or <see langword="null"/> when the interval is a time.</summary>
    public Ratio? IntervalFraction { get; }

    /// <summary>Gets the interval as a time (<c>p:tmAbs</c>), or <see langword="null"/> when the interval is a fraction.</summary>
    public TimeValue? IntervalTime { get; }

    /// <summary>
    /// Gets a value indicating whether the iteration has the default interval of 10% because its file has no interval child
    /// (FR-ANI-047); <see cref="IntervalFraction"/> then holds <see cref="DefaultIntervalFraction"/> and the writer leaves the
    /// interval out.
    /// </summary>
    public bool IsIntervalDefaulted { get; }

    /// <summary>Creates the iteration of an <c>iterate</c> element that has no interval child: the default interval of 10% of the duration (FR-ANI-047).</summary>
    /// <param name="unit">The unit of the parts.</param>
    /// <param name="backwards">Whether the parts start from the last one.</param>
    /// <returns>The iteration.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="unit"/> is not a member of <see cref="IterationUnit"/>.</exception>
    public static TextIteration WithDefaultInterval(IterationUnit unit = IterationUnit.Element, bool backwards = false)
    {
        return new TextIteration(unit, backwards);
    }
}
