// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The positions of the categories along a text axis (spec 17 section 6.3.7). Every position is a distance in points from the start of the axis: its left or its bottom end.</summary>
internal readonly struct CategoryAxisMapper
{
    private readonly double _length;
    private readonly bool _reversed;

    /// <summary>Initializes the axis.</summary>
    /// <param name="count">The number of categories, that of the longest list of the series on the axis.</param>
    /// <param name="length">The length of the axis in points.</param>
    /// <param name="crossBetween">Whether the crossing axis lies between two categories or on one.</param>
    /// <param name="reversed">Whether the first category is at the far end.</param>
    internal CategoryAxisMapper(int count, double length, CrossBetween crossBetween, bool reversed)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        Count = count;
        _length = length;
        _reversed = reversed;

        // A single category has no interval to lie at the end of, so it is centered as if between two others.
        IsBetween = crossBetween == CrossBetween.Between || count <= 1;
    }

    /// <summary>Gets the number of categories.</summary>
    internal int Count { get; }

    /// <summary>Gets a value indicating whether every category lies in the middle of a slot of its own.</summary>
    internal bool IsBetween { get; }

    /// <summary>Gets the length that belongs to one category.</summary>
    internal double SlotLength => Count == 0 ? _length : _length / (IsBetween ? Count : Count - 1);

    /// <summary>Gets the position of a category.</summary>
    /// <param name="index">The 0-based category.</param>
    internal double PositionOf(int index)
    {
        return At(IsBetween ? index + 0.5 : index);
    }

    /// <summary>Gets the positions of the tick marks: the boundaries of the slots, or the categories, every <paramref name="skip"/>-th from the first.</summary>
    /// <param name="skip">The distance of two marks in categories (<c>c:tickMarkSkip</c>), at least 1.</param>
    /// <param name="first">A slot that has a mark at its start, and from which the distance counts.</param>
    internal double[] TickPositions(int skip, int first = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(skip, 1);
        if (Count == 0)
        {
            return [];
        }

        int last = IsBetween ? Count : Count - 1;
        int start = first % skip;
        double[] positions = new double[start > last ? 0 : ((last - start) / skip) + 1];
        for (int i = 0; i < positions.Length; i++)
        {
            positions[i] = At(start + (i * skip));
        }

        return positions;
    }

    /// <summary>Gets the position where the slot of a category begins, or that of the category itself when nothing is between two of them.</summary>
    internal double BoundaryOf(int index)
    {
        return At(index);
    }

    /// <summary>Gets the position where the crossing axis meets this one.</summary>
    /// <param name="crossing">The resolved crossing.</param>
    /// <remarks>Between categories the axis runs along the near edge of the slot of the category that it crosses at; the far end is that of the last slot.</remarks>
    internal double PositionOf(CategoryCrossing crossing)
    {
        return crossing.IsAtEnd ? At(IsBetween ? Math.Max(Count, 1) : Count - 1) : At(crossing.Category - 1);
    }

    private double At(double slots)
    {
        double position = slots * SlotLength;
        return _reversed ? _length - position : position;
    }
}

/// <summary>Where an axis crosses a category axis.</summary>
/// <param name="Category">The 1-based category.</param>
/// <param name="IsAtEnd">Whether the axis crosses at the far end of the last category.</param>
internal readonly record struct CategoryCrossing(int Category, bool IsAtEnd);
