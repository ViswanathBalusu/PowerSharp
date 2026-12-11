// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The settings of the shared fallback planner that <see cref="BackendRunner"/> applies to every page before the backend sees it
/// (spec 03 section 5, FR-DLS-073, FR-DLS-075).
/// </summary>
/// <remarks>
/// The planner of S03.08 adds its remaining inputs (the raster-island renderer and the diagnostics sink) to this type as the stories
/// that need them land.
/// </remarks>
public sealed record PlannerOptions
{
    /// <summary>The resolution of raster islands when a backend does not choose one: 300 DPI in page space (spec 03 section 5.1, FR-DLS-075).</summary>
    public const float DefaultIslandDpi = 300f;

    private readonly float? _islandDpi;

    /// <summary>Gets the options that use every default.</summary>
    public static PlannerOptions Default { get; } = new PlannerOptions();

    /// <summary>
    /// Gets the resolution in dots per inch of page space at which raster islands are rendered, or <see langword="null"/> for
    /// <see cref="DefaultIslandDpi"/>; the planner lowers it when the island would exceed the pixel-buffer limit (FR-DLS-075).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite and greater than 0.</exception>
    public float? IslandDpi
    {
        get => _islandDpi;
        init
        {
            if (value is { } dpi && !(float.IsFinite(dpi) && dpi > 0f))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(value),
                    value,
                    string.Create(CultureInfo.InvariantCulture, $"The island resolution must be a finite number of dots per inch greater than 0, not {dpi}."));
            }

            _islandDpi = value;
        }
    }

    /// <summary>Gets the resolution that islands use when nothing lowers it: <see cref="IslandDpi"/> or <see cref="DefaultIslandDpi"/>.</summary>
    public float EffectiveIslandDpi => _islandDpi ?? DefaultIslandDpi;
}
