// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// The variations of <c>CFF2</c> charstrings at one instance (OpenType 1.9.1, "CFF2", "blend" and "vsindex"; chapter 12 FR-LYT-015,
/// FR-LYT-332): the scalars of the regions of the item variation store of the <c>CFF2</c> table, and the <c>blend</c> operator that
/// <see cref="Type2Interpreter"/> runs in its <c>CFF2</c> dialect.
/// </summary>
/// <remarks>
/// <para>
/// <c>vsindex</c> selects an item variation data subtable of the store (by default the <c>vsindex</c> of the glyph's Private DICT, else
/// 0); its region index list gives <c>k</c>, the number of regions, and the order of the deltas. <c>blend</c> takes <c>n</c> from the top
/// of the stack, then <c>n</c> default values followed by <c>n</c> groups of <c>k</c> deltas, the first group for the first value; it
/// leaves the <c>n</c> values, each plus the sum of its deltas scaled by the scalars of their regions at the instance. The blended values
/// stay in 16.16 fixed point, rounded to the nearest 1/65536 with halves away from zero; at the default instance every scalar is 0 and
/// the deltas are only dropped.
/// </para>
/// <para>
/// The scalars of a subtable are computed on first use and kept. A <c>vsindex</c> that names no subtable, a store that is missing, a
/// negative value count or fewer operands than <c>n * (k + 1) + 1</c> make the charstring broken, which the caller reports with PS1202.
/// The object is immutable to its users and thread-safe: two threads that compute the same scalars store equal arrays.
/// </para>
/// </remarks>
internal sealed class CharstringVariations
{
    private readonly ItemVariationStore _store;
    private readonly ItemVariationInstance _instance;
    private readonly double[]?[] _scalars;

    /// <summary>Initializes the variations of an instance.</summary>
    /// <param name="store">The item variation store of the <c>CFF2</c> table.</param>
    /// <param name="coordinates">The normalized coordinates in <c>F2DOT14</c> units, one per axis in <c>fvar</c> order; empty for the default instance.</param>
    public CharstringVariations(ItemVariationStore store, ReadOnlySpan<int> coordinates)
    {
        ArgumentNullException.ThrowIfNull(store);
        _store = store;
        _instance = store.CreateInstance(coordinates);

        // One slot per item variation data subtable; Parse bounded their number by the table.
        _scalars = new double[]?[store.DataCount];
    }

    /// <summary>Gets a value indicating whether no region applies at the instance, so that every blend gives its default values.</summary>
    public bool IsNeutral => _instance.IsNeutral;

    /// <summary>Runs the <c>blend</c> operator on an operand stack.</summary>
    /// <param name="variations">The variations of the instance, or <see langword="null"/> when the <c>CFF2</c> table has no usable store.</param>
    /// <param name="vsindex">The item variation data selected by <c>vsindex</c>.</param>
    /// <param name="stack">The operand stack, 16.16 fixed point.</param>
    /// <param name="count">The number of operands on the stack; on success, the count after the blend.</param>
    /// <returns><see cref="CharstringError.None"/>, or why the blend cannot run.</returns>
    public static CharstringError Blend(CharstringVariations? variations, int vsindex, Span<int> stack, ref int count)
    {
        if (count < 1)
        {
            return CharstringError.StackUnderflow;
        }

        if (variations?.GetScalars(vsindex) is not { } scalars)
        {
            return CharstringError.InvalidOperand;
        }

        int values = stack[count - 1] >> 16;
        if (values < 0)
        {
            return CharstringError.InvalidOperand;
        }

        int regions = scalars.Length;
        long needed = ((long)values * (regions + 1)) + 1;
        if (needed > count)
        {
            return CharstringError.StackUnderflow;
        }

        int first = count - (int)needed;
        int deltas = first + values;
        for (int i = 0; i < values; i++)
        {
            double sum = 0;
            int row = deltas + (i * regions);
            for (int r = 0; r < regions; r++)
            {
                double scalar = scalars[r];
                if (scalar != 0)
                {
                    sum += scalar * stack[row + r];
                }
            }

            if (sum != 0)
            {
                long blended = stack[first + i] + (long)Math.Round(sum, MidpointRounding.AwayFromZero);
                stack[first + i] = blended > int.MaxValue ? int.MaxValue : blended < int.MinValue ? int.MinValue : (int)blended;
            }
        }

        count = first + values;
        return CharstringError.None;
    }

    /// <summary>Gets the scalars of the regions of an item variation data subtable at the instance, in the order of its region index list.</summary>
    /// <param name="vsindex">The outer index of the subtable.</param>
    /// <returns>The <c>k</c> scalars; <see langword="null"/> when the store has no such subtable.</returns>
    public double[]? GetScalars(int vsindex)
    {
        if ((uint)vsindex >= (uint)_scalars.Length)
        {
            return null;
        }

        double[]? scalars = Volatile.Read(ref _scalars[vsindex]);
        if (scalars is not null)
        {
            return scalars;
        }

        int count = _store.GetRegionIndexCount(vsindex);
        if (count < 0)
        {
            return null;
        }

        // At most 65,535 regions, whose indexes GetRegionIndexCount found inside the table.
        scalars = new double[count];
        for (int r = 0; r < count; r++)
        {
            scalars[r] = _instance.GetRegionScalar(_store.GetRegionIndex(vsindex, r));
        }

        Volatile.Write(ref _scalars[vsindex], scalars);
        return scalars;
    }
}
