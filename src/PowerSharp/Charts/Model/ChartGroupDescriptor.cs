// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Charts;

/// <summary>What tells one chart group from another when series types are combined (FR-CHM-031).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="BarGrouping">The grouping of a bar group, or <see langword="null"/>.</param>
/// <param name="LineGrouping">The grouping of a line or area group, or <see langword="null"/>.</param>
/// <param name="Direction">The direction of a bar group, or <see langword="null"/>.</param>
/// <param name="Shape">The shape of a 3D bar group, or <see langword="null"/>.</param>
public readonly record struct ChartGroupDescriptor(ChartGroupKind Kind, BarGrouping? BarGrouping, LineGrouping? LineGrouping, BarDirection? Direction, BarShape? Shape);
