// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Functions;

namespace PowerSharp.Spreadsheet.Calculation;

/// <summary>
/// What the volatile functions of one recalculation read (spec 16 section 6.12.6, FR-CHM-324): the clock of <c>TODAY</c> and <c>NOW</c> and the seed
/// of the counter-based generator of <c>RAND</c> and <c>RANDBETWEEN</c>. It makes the <see cref="FunctionContext"/> of each formula cell.
/// </summary>
/// <remarks>
/// <para>
/// The clock is <see cref="RecalculationOptions.Time"/>, or else the <see cref="TimeProvider"/> of the load or create options that made the workbook
/// (<see cref="ChartWorkbook.TimeProvider"/>). It is read through <see cref="TimeProvider.GetLocalNow"/>, so the time zone is its
/// <see cref="TimeProvider.LocalTimeZone"/>. It is read lazily, the first time a <c>TODAY</c> or <c>NOW</c> call is evaluated, and at most once per
/// recalculation: every call of the run sees the same instant. A run that evaluates no such call reads no clock, which is the default, because
/// volatile cells keep their cached values unless volatile recalculation is enabled (constraint C8 of spec 00).
/// </para>
/// <para>
/// Every formula cell gets its own <see cref="CounterRandom"/>, keyed by the seed, the cell's worksheet index, row and column, whose call positions
/// start at 0 for each evaluation of the formula.
/// </para>
/// </remarks>
internal sealed class VolatileContext
{
    /// <summary>Initializes the context of one recalculation.</summary>
    /// <param name="time">The clock of <c>TODAY</c> and <c>NOW</c>.</param>
    /// <param name="randomSeed">The seed of <c>RAND</c> and <c>RANDBETWEEN</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="time"/> is <see langword="null"/>.</exception>
    internal VolatileContext(TimeProvider time, ulong randomSeed)
    {
        ArgumentNullException.ThrowIfNull(time);
        Time = new SnapshotClock(time);
        RandomSeed = randomSeed;
    }

    /// <summary>Gets the clock of <c>TODAY</c> and <c>NOW</c>: the source clock, read at most once.</summary>
    internal TimeProvider Time { get; }

    /// <summary>Gets the seed of <c>RAND</c> and <c>RANDBETWEEN</c>.</summary>
    internal ulong RandomSeed { get; }

    /// <summary>Makes the context of a recalculation of a workbook: the options' clock, else the workbook's, and the options' seed.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="options">The options of the recalculation.</param>
    /// <returns>The context.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static VolatileContext For(ChartWorkbook workbook, RecalculationOptions options)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(options);
        return new VolatileContext(options.Time ?? workbook.TimeProvider, options.RandomSeed);
    }

    /// <summary>Makes the function context of one evaluation of a formula cell.</summary>
    /// <param name="unsupported">The record of unsupported functions of the recalculation.</param>
    /// <param name="cachedValue">The cached value of the cell.</param>
    /// <param name="sheet">The worksheet of the cell.</param>
    /// <param name="row">The zero-based row of the cell.</param>
    /// <param name="column">The zero-based column of the cell.</param>
    /// <returns>The context, with the clock and a generator keyed by the cell.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is <see langword="null"/>.</exception>
    internal FunctionContext CreateFunctionContext(UnsupportedFunctionLog unsupported, CellValue cachedValue, Worksheet sheet, int row, int column)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new FunctionContext(unsupported, cachedValue)
        {
            Time = Time,
            RandomSource = new CounterRandom(RandomSeed, sheet.Index, row, column),
            Cell = (sheet, row, column),
        };
    }

    /// <summary>A clock that reads its source the first time it is asked and gives that instant afterwards; the time zone is the source's.</summary>
    private sealed class SnapshotClock(TimeProvider source) : TimeProvider
    {
        private DateTimeOffset? _now;

        public override TimeZoneInfo LocalTimeZone => source.LocalTimeZone;

        public override DateTimeOffset GetUtcNow()
        {
            _now ??= source.GetUtcNow();
            return _now.Value;
        }
    }
}
