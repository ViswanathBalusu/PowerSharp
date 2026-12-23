// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>What <see cref="ChartData.Refresh"/> did.</summary>
/// <param name="ReferenceCount">The number of caches that were written from cells. It is 0 when the linked workbook could not be opened.</param>
/// <param name="Recalculated">Whether formulas were recalculated first.</param>
public sealed record ChartRefreshResult(int ReferenceCount, bool Recalculated);
