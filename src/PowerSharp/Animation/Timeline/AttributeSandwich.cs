// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace PowerSharp.Animation;

/// <summary>How a value joins the value below it (FR-ANI-416).</summary>
internal enum CompositionMode
{
    /// <summary>It takes the place of the value below it.</summary>
    Replace,

    /// <summary>It is added.</summary>
    Sum,

    /// <summary>It is multiplied.</summary>
    Multiply,
}

/// <summary>Puts the values of behaviors on the same attribute on top of each other: what started later lies above, and of two that started together the later one in the file.</summary>
internal static class AttributeSandwich
{
    /// <summary>Gets the way in which a behavior joins. PowerPoint writes <c>base</c> on effects whose values are the final ones, so it means the same as <c>repl</c>.</summary>
    /// <param name="additive">What the behavior declares.</param>
    /// <param name="isOffsetOnly">Whether the behavior has only a value to add.</param>
    /// <returns>The way.</returns>
    public static CompositionMode ModeOf(BehaviorAdditive? additive, bool isOffsetOnly = false)
    {
        return additive switch
        {
            BehaviorAdditive.Multiply => CompositionMode.Multiply,
            BehaviorAdditive.Sum => CompositionMode.Sum,
            _ => isOffsetOnly ? CompositionMode.Sum : CompositionMode.Replace,
        };
    }

    /// <summary>Puts a value on top of another.</summary>
    /// <param name="mode">The way.</param>
    /// <param name="underlying">The value below.</param>
    /// <param name="value">The value.</param>
    /// <returns>The result.</returns>
    public static double Compose(CompositionMode mode, double underlying, double value)
    {
        return mode switch
        {
            CompositionMode.Sum => underlying + value,
            CompositionMode.Multiply => underlying * value,
            _ => value,
        };
    }

    /// <summary>Sorts what runs in the order in which it is put on top of each other.</summary>
    /// <param name="contributions">The list.</param>
    /// <param name="from">The first entry to sort.</param>
    public static void Sort(List<Contribution> contributions, int from)
    {
        Span<Contribution> items = CollectionsMarshal.AsSpan(contributions)[from..];
        bool isSorted = true;
        for (int i = 1; i < items.Length && isSorted; i++)
        {
            isSorted = items[i - 1].Order <= items[i].Order;
        }

        if (isSorted)
        {
            return;
        }

        // The position is part of the key: what comes from one container with a time of its own is sorted already and stays so.
        long[] keys = new long[items.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            keys[i] = ((long)items[i].Order << 32) | (uint)i;
        }

        keys.AsSpan().Sort(items);
    }
}

/// <summary>A behavior that has a value at the evaluated moment.</summary>
/// <param name="Node">The index of the node.</param>
/// <param name="Order">The run of the node, or of the container with a time of its own that holds it: what started later has a higher number.</param>
/// <param name="Progress">How far the behavior is, 0 to 1.</param>
/// <param name="Iteration">The number of passes before this one.</param>
/// <param name="Pass">The number of passes of the containers around it, which gives other random numbers.</param>
/// <param name="Part">The part of the iterated text, or -1.</param>
/// <param name="IsEnded">Whether only the fill keeps the value.</param>
internal readonly record struct Contribution(int Node, int Order, double Progress, int Iteration, int Pass, int Part, bool IsEnded);
