// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The settings of the shared fallback planner that <see cref="BackendRunner"/> applies to every page before the backend sees it
/// (spec 03 section 5, FR-DLS-073, FR-DLS-075).
/// </summary>
/// <remarks>
/// The raster-island renderer is not an option of the planner: the rewritten list names each island by an
/// <see cref="IslandImageResource"/>, and the backend renders it with its own <see cref="IRasterIslandRenderer"/>.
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

    /// <summary>
    /// Gets the resource limits of the operation, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>: the pixel-buffer
    /// limit of raster islands (<see cref="ResourceLimits.MaxRasterIslandPixels"/>, FR-DLS-075) and the limits that the rewritten list is
    /// built under (FR-DLS-017).
    /// </summary>
    public ResourceLimits? Limits { get; init; }

    /// <summary>
    /// Gets the reporter that receives the diagnostics of the planner, or <see langword="null"/> to report nothing: <c>PS0301</c> when an
    /// island resolution is lowered, and the diagnostics of the builder that makes the rewritten list.
    /// </summary>
    public DiagnosticsReporter? Diagnostics { get; init; }

    /// <summary>
    /// Gets the name of the backend that the planner works for, or <see langword="null"/> when it is not known: the value of the
    /// <c>powersharp.render.fallback.backend</c> tag of the fallback counter and the <c>backend</c> argument of <c>PS0302</c>
    /// (<see cref="FallbackReporting"/>, FR-DLS-077). <see cref="BackendRunner"/> fills it with the type name of the backend when it is
    /// <see langword="null"/>; a caller of <see cref="FallbackRewriter"/> that leaves it out is reported as <c>unknown</c>.
    /// </summary>
    public string? BackendName { get; init; }

    /// <summary>Gets the most pixels that one island may have: <see cref="ResourceLimits.MaxRasterIslandPixels"/> of <see cref="Limits"/>, at least <see cref="IslandResolution.MinimumPixelLimit"/>.</summary>
    internal long IslandPixelLimit => Math.Max((Limits ?? ResourceLimits.Server).MaxRasterIslandPixels, IslandResolution.MinimumPixelLimit);
}
