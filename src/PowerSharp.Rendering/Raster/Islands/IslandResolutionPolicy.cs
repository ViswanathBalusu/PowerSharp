// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Backends;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// Chooses the resolution that an island is rendered at, so that its grid-aligned pixel count stays within
/// <c>MaxRasterIslandPixels</c> (spec 25 section 4.11, FR-RAS-262; spec 05 RR-DIA-002).
/// </summary>
/// <remarks>
/// <para>
/// <b>Policy.</b> An island that fits at the requested resolution keeps it and nothing is reported. An island that does not fit is
/// rendered at the highest resolution not above the requested one at which it fits: <see cref="IslandResolution.Choose"/> finds it
/// analytically and lowers it in steps of 0.01 dpi, at most 64 steps, until the grid-aligned island fits, so the planner of spec 03
/// section 5.1 and the renderer size an island by the same arithmetic. The reduction is uniform, so both axes keep one resolution, and
/// the pixel count is counted after snapping to the island grid (<see cref="IslandGrid"/>), never from the area of the bounds alone.
/// </para>
/// <para>
/// <b>Diagnostics.</b> A reduction reports <c>PS0510</c> (<c>LimitClamped</c>) with the arguments <c>limit</c>, <c>configured</c> and
/// <c>observed</c> of the limit checks, and in addition the island <c>bounds</c> in points, the <c>requestedDpi</c> and the used
/// <c>dpi</c>, and the <c>pixelWidth</c> and <c>pixelHeight</c> of the island that results. The request of an island that the planner
/// has already lowered with <c>PS0301</c> carries the lowered resolution, so <c>PS0510</c> appears only when the renderer lowers it
/// further. <c>MaxRasterIslandPixels</c> allows the action Clamp only, so an island is never refused for its size, except where no
/// resolution can fit it (a limit below <see cref="IslandResolution.MinimumPixelLimit"/> pixels).
/// </para>
/// <para>
/// The placement rectangle of the island is that of the grid at the used resolution (<see cref="IslandGrid.Placement"/>).
/// </para>
/// </remarks>
internal static class IslandResolutionPolicy
{
    private static readonly DiagnosticCode s_code = DiagnosticCode.Parse("PS0510", CultureInfo.InvariantCulture);

    /// <summary>Snaps an island to the grid of the highest resolution at which it fits the pixel limit.</summary>
    /// <param name="bounds">The page-space bounds of the island in points; finite and not empty.</param>
    /// <param name="requestedDpi">The resolution that the request asks for; finite and greater than 0.</param>
    /// <param name="pixelLimit">The most pixels that an island may have (<c>MaxRasterIslandPixels</c>).</param>
    /// <param name="budget">Delivers <c>PS0510</c> when the resolution is lowered, and <c>PS0511</c> when no resolution fits.</param>
    /// <param name="location">Where the island lies, for the diagnostics, or <see langword="null"/>.</param>
    /// <returns>The grid of the island at <paramref name="requestedDpi"/> when it fits, otherwise at the highest resolution that fits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite or is empty, or <paramref name="requestedDpi"/> is not finite and greater than 0.</exception>
    /// <exception cref="ArgumentException">An edge of the island is further than <see cref="IslandGrid.MaxDeviceOffset"/> pixels from the page origin at the used resolution.</exception>
    /// <exception cref="ResourceLimitExceededException">The limit is below <see cref="IslandResolution.MinimumPixelLimit"/> and the island does not fit it at the requested resolution.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS0510</c> diagnostic aborted the operation.</exception>
    internal static IslandGrid Resolve(RectangleF bounds, float requestedDpi, long pixelLimit, ResourceBudget budget, DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(budget);
        var requested = IslandGrid.Snap(bounds, requestedDpi);
        long observed = requested.PixelCount;
        if (observed <= pixelLimit)
        {
            return requested;
        }

        if (pixelLimit < IslandResolution.MinimumPixelLimit)
        {
            // No resolution is promised to fit fewer pixels than this; the island is refused like an input beyond its limit.
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRasterIslandPixels, pixelLimit, observed, location);
        }

        var chosen = IslandResolution.Choose(bounds, requestedDpi, pixelLimit);
        var grid = IslandGrid.Snap(bounds, chosen.Dpi);
        if (grid.PixelCount > pixelLimit)
        {
            // The sizing of the planner and the grid disagree; never allocate more than the limit allows.
            budget.Diagnostics.ThrowLimitExceeded(LimitIds.MaxRasterIslandPixels, pixelLimit, grid.PixelCount, location);
        }

        Report(budget.Diagnostics, bounds, requestedDpi, grid, pixelLimit, observed, location);
        return grid;
    }

    private static void Report(DiagnosticsReporter reporter, RectangleF bounds, float requestedDpi, IslandGrid grid, long pixelLimit, long observed, DiagnosticLocation? location)
    {
        // PS0510 belongs to PowerSharp.Primitives, whose descriptor is internal and whose limit check names only the limit and the two
        // values; the island needs its bounds and both resolutions in the diagnostic (RR-DIA-002), so it is built here with the
        // registry's code, severity and category and the registry's message extended by the island.
        if (reporter.IsEnabled(s_code, DiagnosticSeverity.Warning))
        {
            string boundsText = string.Create(CultureInfo.InvariantCulture, $"{bounds.X}, {bounds.Y}, {bounds.Width}, {bounds.Height}");
            string requestedText = MessageText.Invariant(requestedDpi);
            string usedText = MessageText.Invariant(grid.Dpi);
            string limitText = MessageText.Invariant(pixelLimit);
            string observedText = MessageText.Invariant(observed);
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"The limit {LimitIds.MaxRasterIslandPixels.Name} of {limitText} was exceeded by {observedText}; the content was reduced to fit: the raster island at ({boundsText}) pt is rendered at {usedText} dpi instead of {requestedText} dpi ({grid.Width} x {grid.Height} pixels).");
            reporter.Report(
                new Diagnostic
                {
                    Code = s_code,
                    Severity = DiagnosticSeverity.Warning,
                    Category = DiagnosticCategory.Limits,
                    Message = message,
                    Location = location,
                    Arguments =
                    [
                        new KeyValuePair<string, string>("limit", LimitIds.MaxRasterIslandPixels.Name),
                        new KeyValuePair<string, string>("configured", limitText),
                        new KeyValuePair<string, string>("observed", observedText),
                        new KeyValuePair<string, string>("bounds", boundsText),
                        new KeyValuePair<string, string>("requestedDpi", requestedText),
                        new KeyValuePair<string, string>("dpi", usedText),
                        new KeyValuePair<string, string>("pixelWidth", MessageText.Invariant(grid.Width)),
                        new KeyValuePair<string, string>("pixelHeight", MessageText.Invariant(grid.Height)),
                    ],
                },
                string.Concat(
                    location?.PageIndex is { } page ? MessageText.Invariant(page) : "-",
                    "|",
                    boundsText,
                    "|",
                    requestedText,
                    "|",
                    usedText));
        }

        reporter.ThrowIfAborted();
    }
}
