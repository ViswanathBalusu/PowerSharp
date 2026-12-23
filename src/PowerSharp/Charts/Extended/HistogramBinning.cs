// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The width of a bin is in the unit of the data, not a length (spec 16 section 3.14).

using System;

namespace PowerSharp.Charts;

/// <summary>How a histogram makes its bins.</summary>
public enum HistogramBinMode
{
    /// <summary>The application chooses the bins (<c>cx:binning</c> without a size and a count).</summary>
    Automatic = 0,

    /// <summary>One bin for each category, with the sum of its values (<c>cx:aggregation</c>).</summary>
    ByCategory = 1,

    /// <summary>Bins of the width <see cref="HistogramBinning.BinWidth"/>.</summary>
    BinWidth = 2,

    /// <summary><see cref="HistogramBinning.BinCount"/> bins.</summary>
    BinCount = 3,
}

/// <summary>Which end of its interval belongs to a bin.</summary>
public enum BinIntervalClosure
{
    /// <summary>The upper end.</summary>
    Right = 0,

    /// <summary>The lower end.</summary>
    Left = 1,
}

/// <summary>What a <see cref="BinLimit"/> is.</summary>
public enum BinLimitKind
{
    /// <summary>There is no bin for the values beyond.</summary>
    None = 0,

    /// <summary>The application chooses the limit.</summary>
    Automatic = 1,

    /// <summary>The limit is <see cref="BinLimit.Value"/>.</summary>
    Value = 2,
}

/// <summary>The limit of the underflow or the overflow bin of a histogram.</summary>
/// <param name="Kind">What the limit is.</param>
/// <param name="Value">The limit for <see cref="BinLimitKind.Value"/>; otherwise 0.</param>
public readonly record struct BinLimit(BinLimitKind Kind, double Value);

/// <summary>The bins of a histogram or of the columns of a Pareto chart (<c>cx:binning</c> or <c>cx:aggregation</c>).</summary>
public sealed class HistogramBinning : ExtendedSeriesSettings
{
    private const int MaximumBinCount = 1000;

    private HistogramBinMode _mode;
    private double? _binWidth;
    private int? _binCount;
    private BinIntervalClosure _closure;
    private BinLimit _underflow;
    private BinLimit _overflow;
    private bool _isUnbinned;

    internal HistogramBinning()
    {
    }

    /// <inheritdoc/>
    public override ExtendedSeriesLayout Layout => ExtendedSeriesLayout.ClusteredColumn;

    /// <summary>Gets or sets how the bins are made. Setting <see cref="BinWidth"/> or <see cref="BinCount"/> sets the mode as well.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="HistogramBinMode"/>.</exception>
    /// <exception cref="InvalidOperationException">The mode needs a width or a count that is not set.</exception>
    public HistogramBinMode Mode
    {
        get => _mode;
        set
        {
            if ((value == HistogramBinMode.BinWidth && _binWidth is null) || (value == HistogramBinMode.BinCount && _binCount is null))
            {
                throw new InvalidOperationException("Set " + value + " to a number instead; that sets the mode.");
            }

            using var batch = ChangeBatch.Begin(this);
            SetEnum(ref _mode, value);
            _ = ModelProperty.Set(this, ref _isUnbinned, false);
        }
    }

    /// <summary>Gets a value indicating whether the file has the columns without <c>cx:binning</c> and <c>cx:aggregation</c>, and nothing has set the bins since. PowerPoint draws one column for each value then.</summary>
    internal bool IsUnbinned => _isUnbinned && _mode == HistogramBinMode.Automatic && _closure == BinIntervalClosure.Right && _underflow.Kind == BinLimitKind.None && _overflow.Kind == BinLimitKind.None;

    /// <summary>Gets or sets the width of the bins, or <see langword="null"/>. A number sets the mode to <see cref="HistogramBinMode.BinWidth"/>, and <see langword="null"/> ends that mode.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a finite number greater than zero.</exception>
    public double? BinWidth
    {
        get => _binWidth;
        set
        {
            ThrowIfNotPositive(value);
            using var batch = ChangeBatch.Begin(this);
            _ = ModelProperty.Set(this, ref _binWidth, value);
            SetMode(value is not null, HistogramBinMode.BinWidth);
        }
    }

    /// <summary>Gets or sets the number of bins from 1 to 1000, or <see langword="null"/>. A number sets the mode to <see cref="HistogramBinMode.BinCount"/>, and <see langword="null"/> ends that mode.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not from 1 to 1000.</exception>
    public int? BinCount
    {
        get => _binCount;
        set
        {
            using var batch = ChangeBatch.Begin(this);
            SetInRange(ref _binCount, value, 1, MaximumBinCount);
            SetMode(value is not null, HistogramBinMode.BinCount);
        }
    }

    /// <summary>Gets or sets which end of its interval belongs to a bin.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="BinIntervalClosure"/>.</exception>
    public BinIntervalClosure Closure
    {
        get => _closure;
        set => SetEnum(ref _closure, value);
    }

    /// <summary>Gets or sets the limit below which the values share one bin.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not a member of <see cref="BinLimitKind"/>, or the value is not finite.</exception>
    public BinLimit Underflow
    {
        get => _underflow;
        set => ModelProperty.Set(this, ref _underflow, Check(value));
    }

    /// <summary>Gets or sets the limit above which the values share one bin.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The kind is not a member of <see cref="BinLimitKind"/>, or the value is not finite.</exception>
    public BinLimit Overflow
    {
        get => _overflow;
        set => ModelProperty.Set(this, ref _overflow, Check(value));
    }

    /// <summary>Takes whether the file has one of the two elements.</summary>
    /// <param name="isUnbinned">Whether it has none.</param>
    internal void LoadIsUnbinned(bool isUnbinned)
    {
        _isUnbinned = isUnbinned;
    }

    internal override ChartElement Copy(ChartCloner cloner)
    {
        return new HistogramBinning { _isUnbinned = _isUnbinned, _mode = _mode, _binWidth = _binWidth, _binCount = _binCount, _closure = _closure, _underflow = _underflow, _overflow = _overflow };
    }

    private static BinLimit Check(BinLimit limit)
    {
        ModelProperty.ThrowIfUndefined(limit.Kind, nameof(limit));
        ThrowIfNotFinite(limit.Value);
        return limit.Kind == BinLimitKind.Value ? limit : new BinLimit(limit.Kind, 0);
    }

    private void SetMode(bool isSet, HistogramBinMode mode)
    {
        if (isSet || _mode == mode)
        {
            SetEnum(ref _mode, isSet ? mode : HistogramBinMode.Automatic);
        }
    }
}
