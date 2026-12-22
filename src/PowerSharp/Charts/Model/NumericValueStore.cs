// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>
/// The numbers of a dimension in one array, with a bit for each point that has one (spec 16 section 7). It is as long as the last point needs, whatever number of points a file claims. It does not change once it is
/// part of a <see cref="ChartValues"/>.
/// </summary>
internal sealed class NumericValueStore
{
    private double[] _values;
    private ulong[] _present;
    private Dictionary<int, string>? _errors;
    private Dictionary<int, string>? _formatCodes;

    /// <summary>Initializes an empty store.</summary>
    /// <param name="capacity">The number of points that are expected.</param>
    public NumericValueStore(int capacity = 0)
    {
        _values = capacity == 0 ? [] : new double[capacity];
        _present = capacity == 0 ? [] : new ulong[(capacity + 63) >> 6];
    }

    /// <summary>Gets the index behind the last point.</summary>
    public int Length { get; private set; }

    /// <summary>Gets the numbers, with 0 for a point without one.</summary>
    public ReadOnlySpan<double> Values => _values.AsSpan(0, Length);

    /// <summary>Gets a value indicating whether a point has a number or an error.</summary>
    /// <param name="index">The index, which can be beyond <see cref="Length"/>.</param>
    /// <returns><see langword="true"/> when it has.</returns>
    public bool Has(int index)
    {
        return (uint)index < (uint)Length && (_present[index >> 6] & (1UL << (index & 63))) != 0;
    }

    /// <summary>Adds a number.</summary>
    /// <param name="index">The index.</param>
    /// <param name="value">The number.</param>
    /// <param name="formatCode">The number format of the point itself, or <see langword="null"/>.</param>
    /// <returns><see langword="false"/> when the point has a value, which stays (FR-CHM-062).</returns>
    public bool TryAdd(int index, double value, string? formatCode = null)
    {
        if (!Take(index))
        {
            return false;
        }

        _values[index] = value;
        if (formatCode is not null)
        {
            (_formatCodes ??= []).Add(index, formatCode);
        }

        return true;
    }

    /// <summary>Adds an error.</summary>
    /// <param name="index">The index.</param>
    /// <param name="token">The token.</param>
    /// <returns><see langword="false"/> when the point has a value, which stays.</returns>
    public bool TryAddError(int index, string token)
    {
        if (!Take(index))
        {
            return false;
        }

        (_errors ??= []).Add(index, token);
        return true;
    }

    /// <summary>Gets a value.</summary>
    /// <param name="index">The index, which can be beyond <see cref="Length"/>.</param>
    /// <returns>The value, which is blank for a point without one.</returns>
    public ChartValue Get(int index)
    {
        if (!Has(index))
        {
            return ChartValue.Blank;
        }

        return _errors is not null && _errors.TryGetValue(index, out string? token)
            ? new ChartValue(ChartValueKind.Error, 0, token, null)
            : new ChartValue(ChartValueKind.Number, _values[index], null, _formatCodes?.GetValueOrDefault(index));
    }

    private bool Take(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        if (Has(index))
        {
            return false;
        }

        if (index >= _values.Length)
        {
            int size = (int)Math.Min(Array.MaxLength, Math.Max(index + 1L, Math.Max(16L, _values.Length * 2L)));
            Array.Resize(ref _values, size);
            Array.Resize(ref _present, (int)((size + 63L) >> 6));
        }

        Length = Math.Max(Length, index + 1);
        _present[index >> 6] |= 1UL << (index & 63);
        return true;
    }
}
