// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The resolution at which a raster island is rendered, and the size in pixels it then has: the requested resolution (300 DPI unless the
/// backend chose another), lowered until the island fits the pixel-buffer limit (spec 03 section 5.1, FR-DLS-075).
/// </summary>
/// <remarks>
/// <para>
/// The pixel count is that of the island on the pixel grid anchored at the page origin, which is how renderers place islands
/// (<see cref="RasterIsland"/>): the left and top edge of the bounds are snapped down and the right and bottom edge up to a multiple of
/// <c>72 / Dpi</c> points. The count is therefore never smaller than the area of the bounds in device pixels, and it is what the limit is
/// checked against.
/// </para>
/// <para>
/// When the island does not fit at the requested resolution, <see cref="Choose"/> picks the highest resolution that does, found
/// analytically and then lowered in steps of 0.01 DPI until the grid-aligned island fits, and reports warning <c>PS0301</c> with the
/// requested and the chosen resolution. The reduction is uniform: both axes keep the same resolution.
/// </para>
/// </remarks>
/// <param name="Dpi">The resolution in dots per inch of page space that the island is rendered at.</param>
/// <param name="RequestedDpi">The resolution that was asked for before the pixel limit lowered it.</param>
/// <param name="PixelSize">The size in pixels of the grid-aligned island at <paramref name="Dpi"/>; zero when the bounds were empty.</param>
public readonly record struct IslandResolution(float Dpi, float RequestedDpi, Size2I PixelSize)
{
    /// <summary>The smallest pixel limit that <see cref="Choose"/> accepts: 16 pixels, so that an island of any size can be lowered until it fits.</summary>
    public const long MinimumPixelLimit = 16;

    private const int MaxLoweringSteps = 64;
    private const double LoweringStep = 0.01;

    /// <summary>Gets a value that tells whether the pixel limit lowered the resolution below the requested one.</summary>
    public bool IsReduced => Dpi < RequestedDpi;

    /// <summary>Gets the number of pixels of the island, <see cref="PixelSize"/> width times height.</summary>
    public long PixelCount => PixelSize.PixelCount;

    /// <summary>Chooses the resolution of an island.</summary>
    /// <param name="bounds">The page-space bounds of the island in points; finite. Empty bounds give a size of 0 x 0 and no reduction.</param>
    /// <param name="requestedDpi">The resolution that the backend asks for, for example <see cref="PlannerOptions.IslandDpi"/>, or <see langword="null"/> for <see cref="PlannerOptions.DefaultIslandDpi"/> (300 DPI).</param>
    /// <param name="pixelLimit">The most pixels that an island may have; for example <c>MaxRasterIslandPixels</c> of the resource limits. At least <see cref="MinimumPixelLimit"/>.</param>
    /// <param name="reporter">Receives <c>PS0301</c> when the resolution is lowered, or <see langword="null"/> to report nothing.</param>
    /// <param name="pageIndex">The index of the page that holds the island, for the location of the diagnostic, or <see langword="null"/> when unknown.</param>
    /// <returns>The resolution: <paramref name="requestedDpi"/> when the island fits, otherwise the highest resolution that fits.</returns>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="bounds"/> is not finite, <paramref name="requestedDpi"/> is not finite and greater than 0, or <paramref name="pixelLimit"/> is less than <see cref="MinimumPixelLimit"/>.
    /// </exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS0301</c> diagnostic aborted the operation (<c>abortAt</c> or a sink that answers abort).</exception>
    public static IslandResolution Choose(RectangleF bounds, float? requestedDpi, long pixelLimit, DiagnosticsReporter? reporter = null, int? pageIndex = null)
    {
        if (!bounds.IsFinite)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), bounds, "The bounds of an island must be finite.");
        }

        float requested = requestedDpi ?? PlannerOptions.DefaultIslandDpi;
        if (!(float.IsFinite(requested) && requested > 0f))
        {
            throw new ArgumentOutOfRangeException(
                nameof(requestedDpi),
                requestedDpi,
                string.Create(CultureInfo.InvariantCulture, $"The resolution must be a finite number of dots per inch greater than 0, not {requested}."));
        }

        if (pixelLimit < MinimumPixelLimit)
        {
            throw new ArgumentOutOfRangeException(
                nameof(pixelLimit),
                pixelLimit,
                string.Create(CultureInfo.InvariantCulture, $"The pixel limit must be at least {MinimumPixelLimit}."));
        }

        if (bounds.IsEmpty)
        {
            return new IslandResolution(requested, requested, default);
        }

        if (TryFit(bounds, requested, pixelLimit, out Size2I size))
        {
            return new IslandResolution(requested, requested, size);
        }

        float dpi = LowerUntilFit(bounds, requested, pixelLimit, out size);
        var chosen = new IslandResolution(dpi, requested, size);
        if (reporter is not null)
        {
            ReportReduced(reporter, bounds, chosen, pixelLimit, pageIndex);
        }

        return chosen;
    }

    // The grid-aligned pixel size of the bounds at a resolution; false when it has more pixels than the limit or a side beyond int.
    private static bool TryFit(RectangleF bounds, float dpi, long pixelLimit, out Size2I size)
    {
        // The product of two floats is exact in double and the division rounds once, so an edge that lies exactly on the grid (72 pt at
        // 300 DPI is pixel 300) is a whole number and not 300.00000000000006.
        double left = Math.Floor(Device(bounds.Left, dpi));
        double top = Math.Floor(Device(bounds.Top, dpi));
        double width = Math.Ceiling(Device(bounds.Right, dpi)) - left;
        double height = Math.Ceiling(Device(bounds.Bottom, dpi)) - top;
        if (width > int.MaxValue || height > int.MaxValue || width * height > pixelLimit)
        {
            size = default;
            return false;
        }

        size = new Size2I((int)width, (int)height);
        return true;
    }

    private static double Device(float point, float dpi)
    {
        return (double)point * dpi / 72.0;
    }

    private static float LowerUntilFit(RectangleF bounds, float requested, long pixelLimit, out Size2I size)
    {
        double width = (double)bounds.Right - bounds.Left;
        double height = (double)bounds.Bottom - bounds.Top;
        double area = width * height;
        double sum = width + height;
        double longest = Math.Max(width, height);

        // The island has at most one pixel more than the bounds per axis on average: (W k + 1)(H k + 1) = limit, solved for the
        // scale k in pixels per point, in the form that does not cancel; and no side may pass int.MaxValue.
        double budget = pixelLimit - 1.0;
        double k = 2.0 * budget / (sum + Math.Sqrt((sum * sum) + (4.0 * area * budget)));
        k = Math.Min(k, (int.MaxValue - 2.0) / longest);
        float dpi = (float)Math.Min(k * 72.0, requested);
        if (dpi >= requested)
        {
            dpi = MathF.BitDecrement(requested);
        }

        for (int step = 0; step < MaxLoweringSteps && dpi > LoweringStep; step++)
        {
            if (TryFit(bounds, dpi, pixelLimit, out size))
            {
                return dpi;
            }

            dpi = (float)(dpi - LoweringStep);
        }

        // The estimate was far off: take the scale at which even the worst grid alignment, two pixels more than the bounds per axis,
        // fits, then halve it until the exact size does; each halving cuts the pixel count to a quarter.
        double worstBudget = pixelLimit - 4.0;
        double worstCase = worstBudget / (sum + Math.Sqrt((sum * sum) + (area * worstBudget)));
        dpi = (float)(Math.Min(worstCase, (int.MaxValue - 2.0) / longest) * 72.0 * 0.999);
        for (int step = 0; step < MaxLoweringSteps; step++)
        {
            if (dpi > 0f && TryFit(bounds, dpi, pixelLimit, out size))
            {
                return dpi;
            }

            dpi *= 0.5f;
        }

        throw new InvalidOperationException("No resolution lets the island fit the pixel limit.");
    }

    private static void ReportReduced(DiagnosticsReporter reporter, RectangleF bounds, IslandResolution chosen, long pixelLimit, int? pageIndex)
    {
        DiagnosticDescriptor descriptor = Graphics.Diagnostics.DiagnosticDescriptors.RasterIslandResolutionReduced;
        if (reporter.IsEnabled(descriptor))
        {
            string requestedText = MessageText.Invariant(chosen.RequestedDpi);
            string chosenText = MessageText.Invariant(chosen.Dpi);
            string boundsText = string.Create(CultureInfo.InvariantCulture, $"{bounds.X}, {bounds.Y}, {bounds.Width}, {bounds.Height}");
            reporter.Report(
                descriptor,
                pageIndex is { } index ? new DiagnosticLocation(PageIndex: index) : null,
                [
                    new KeyValuePair<string, string>("requestedDpi", requestedText),
                    new KeyValuePair<string, string>("dpi", chosenText),
                    new KeyValuePair<string, string>("pixelLimit", MessageText.Invariant(pixelLimit)),
                    new KeyValuePair<string, string>("pixelWidth", MessageText.Invariant(chosen.PixelSize.Width)),
                    new KeyValuePair<string, string>("pixelHeight", MessageText.Invariant(chosen.PixelSize.Height)),
                    new KeyValuePair<string, string>("bounds", boundsText),
                ],
                deduplicationKey: string.Concat(pageIndex is { } page ? MessageText.Invariant(page) : "-", "|", boundsText, "|", requestedText, "|", chosenText));
        }

        reporter.ThrowIfAborted();
    }
}
