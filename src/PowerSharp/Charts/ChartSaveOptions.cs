// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Charts;

/// <summary>
/// What a save writes for the fallback picture of an extended chart (spec 16 section 3.19, SR-CHM-012). An extended chart (<c>cx:</c>) is written in
/// <c>mc:AlternateContent</c>; applications that do not know the chart read the fallback instead.
/// </summary>
public enum ExtendedChartFallback
{
    /// <summary>Re-emit the fallback that was read; a chart that had none gets the placeholder shape.</summary>
    Keep = 0,

    /// <summary>Re-emit the fallback that was read while the chart and its frame are unchanged since load, and write a new picture otherwise. The default.</summary>
    SnapshotWhenChanged = 1,

    /// <summary>Always write a new picture from the chart snapshot service of the save.</summary>
    Snapshot = 2,

    /// <summary>Write the placeholder shape.</summary>
    Placeholder = 3,
}

/// <summary>
/// Options of saving charts (spec 16 section 3.19, IR-CHM-005). They are composed into <see cref="SaveOptions.Charts"/>.
/// </summary>
/// <remarks>
/// <para>
/// The record is immutable; change a copy with a <c>with</c> expression. Every value is validated when it is set, so an instance that exists is
/// valid: a value outside its range throws <see cref="ArgumentOutOfRangeException"/> from the initializer, and <see cref="SaveOptions.Validate"/> only
/// checks that the composed value is not <see langword="null"/>.
/// </para>
/// </remarks>
public sealed record ChartSaveOptions
{
    /// <summary>Gets the options with the defaults of spec 16 section 3.19.</summary>
    public static ChartSaveOptions Default { get; } = new();

    /// <summary>
    /// Gets what a save writes as the fallback of an extended chart (SR-CHM-012). The default is <see cref="ExtendedChartFallback.SnapshotWhenChanged"/>.
    /// A new picture needs the chart snapshot service of <see cref="SaveOptions.Layout"/>; without it the save keeps the fallback that was read (or writes
    /// the placeholder) and reports PS1615 once per chart.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a member of <see cref="ExtendedChartFallback"/>.</exception>
    public ExtendedChartFallback ExtendedFallback
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(ExtendedFallback), value, "The value is not a member of ExtendedChartFallback.");
            }

            field = value;
        }
    } = ExtendedChartFallback.SnapshotWhenChanged;

    /// <summary>
    /// Gets whether a save refreshes the stale caches of each chart before it writes them (FR-CHM-342). The default is <see langword="true"/>. With
    /// <see langword="false"/> the stale caches are written as they are and PS1612 is reported once per chart.
    /// </summary>
    public bool RefreshStaleCaches { get; init; } = true;

    /// <summary>
    /// Gets whether a save writes the style parts (<c>cs:chartStyle</c> and <c>cs:colorStyle</c>) that the preset of a new chart declares (FR-CHM-203,
    /// SR-CHM-092). The default is <see langword="true"/>. With <see langword="false"/> only the parts that were loaded are written.
    /// </summary>
    public bool WriteStyleParts { get; init; } = true;
}
