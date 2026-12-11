// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The page-space rectangle that a raster island covers, the pixel grid it lies on and, for a blend-mode fallback, the backdrop under
/// it (spec 03 sections 5.1 and 5.2, FR-DLS-071, FR-DLS-076).
/// </summary>
/// <remarks>
/// <para>
/// <b>Bounds.</b> The island is confined to the construct that needs it: the stored bounds of the opening command of a layer
/// (<see cref="DisplayList.CommandBounds"/>) are the union of its content within the bounds hint, grown by the effect bounds of its
/// effect stack, and intersected with the layer clip and the clips open around the layer, so they are the layer's effect bounds within
/// the active clip. They are intersected with the page, giving <see cref="ConfinedBounds"/>, which is then expanded outward to whole
/// pixels of the grid at <see cref="Dpi"/> that is anchored at the page origin, giving <see cref="Bounds"/>. A construct that paints
/// nothing visible, or lies outside the page, has no island: <see cref="IsEmpty"/> is <see langword="true"/>. A list without stored
/// bounds is confined to the page, which is conservative.
/// </para>
/// <para>
/// <b>Resolution.</b> <see cref="Dpi"/> is chosen by <see cref="IslandResolution.Choose"/> for <see cref="ConfinedBounds"/>: the requested
/// resolution (300 DPI by default), lowered when the island would exceed the pixel limit, with warning <c>PS0301</c>.
/// </para>
/// <para>
/// <b>Grid.</b> The edges of <see cref="Bounds"/> are the float values nearest to the grid lines on the inner side, so that the
/// rectangle contains <see cref="ConfinedBounds"/> and that snapping it again, with the arithmetic of <see cref="IslandResolution"/>
/// and <see cref="RasterIsland"/>, gives the same pixels. It can reach less than one pixel beyond the page edge.
/// </para>
/// <para>
/// <b>Backdrop.</b> When the backdrop is wanted (a blend-mode fallback), <see cref="Backdrop"/> lists the earlier commands of the page
/// that can paint into the island, as whole units in drawing order: every earlier drawing command and every earlier closed scope whose
/// stored bounds share area with <see cref="Bounds"/>, at the level of the layer and at the levels of the scopes around it. The page
/// background is part of the backdrop as well, which <see cref="Background"/> says. The commands of the layer itself are those from
/// <see cref="CommandIndex"/> to <see cref="EndIndex"/>.
/// </para>
/// <para>An instance is immutable and can be read from any number of threads.</para>
/// </remarks>
public sealed class IslandBounds
{
    private readonly BackdropRange[] _backdrop;

    private IslandBounds(
        int commandIndex,
        int endIndex,
        RectangleF confinedBounds,
        RectangleF bounds,
        long pixelX,
        long pixelY,
        Size2I pixelSize,
        IslandResolution resolution,
        BackdropRange[] backdrop,
        bool wantsBackdrop)
    {
        CommandIndex = commandIndex;
        EndIndex = endIndex;
        ConfinedBounds = confinedBounds;
        Bounds = bounds;
        PixelX = pixelX;
        PixelY = pixelY;
        PixelSize = pixelSize;
        Dpi = resolution.Dpi;
        RequestedDpi = resolution.RequestedDpi;
        _backdrop = backdrop;
        Background = wantsBackdrop && !pixelSize.IsEmpty ? IslandBackground.Backdrop : IslandBackground.Transparent;
    }

    /// <summary>Gets the index of the command that the island is for: the opening command of a layer, or a single drawing command.</summary>
    public int CommandIndex { get; }

    /// <summary>Gets the index of the closing command of a scope, or the same as <see cref="CommandIndex"/> for a single command.</summary>
    public int EndIndex { get; }

    /// <summary>Gets a value that tells whether there is nothing to rasterize: the construct paints nothing that is visible on the page.</summary>
    public bool IsEmpty => PixelSize.IsEmpty;

    /// <summary>
    /// Gets the bounds of the construct, in points: its effect bounds within the active clip, intersected with the page, before they are
    /// expanded to the pixel grid. The default rectangle when <see cref="IsEmpty"/>.
    /// </summary>
    public RectangleF ConfinedBounds { get; }

    /// <summary>
    /// Gets the page-space rectangle in points that the island covers: <see cref="ConfinedBounds"/> expanded outward to whole pixels of
    /// the grid at <see cref="Dpi"/> anchored at the page origin. Use it as the bounds of an <see cref="IslandRequest"/> and as the
    /// placement of the resulting <see cref="RasterIsland"/>. The default rectangle when <see cref="IsEmpty"/>.
    /// </summary>
    public RectangleF Bounds { get; }

    /// <summary>Gets the column of the grid cell at the left edge of <see cref="Bounds"/>, counted from the page origin.</summary>
    public long PixelX { get; }

    /// <summary>Gets the row of the grid cell at the top edge of <see cref="Bounds"/>, counted from the page origin.</summary>
    public long PixelY { get; }

    /// <summary>Gets the size of the island in pixels at <see cref="Dpi"/>; the zero size when <see cref="IsEmpty"/>.</summary>
    public Size2I PixelSize { get; }

    /// <summary>Gets the resolution in dots per inch of page space that the island is rendered at.</summary>
    public float Dpi { get; }

    /// <summary>Gets the resolution that was asked for before the pixel limit lowered it.</summary>
    public float RequestedDpi { get; }

    /// <summary>Gets a value that tells whether the pixel limit lowered <see cref="Dpi"/> below <see cref="RequestedDpi"/>.</summary>
    public bool IsDpiReduced => Dpi < RequestedDpi;

    /// <summary>
    /// Gets the earlier commands that are drawn into the island before the layer, in drawing order; empty when the backdrop was not
    /// wanted, when nothing under the island can paint into it, or when <see cref="IsEmpty"/>.
    /// </summary>
    /// <remarks>The ranges do not overlap. The span is a read-only view of the object's storage; reading it does not allocate.</remarks>
    public ReadOnlySpan<BackdropRange> Backdrop => _backdrop;

    /// <summary>
    /// Gets what the island contains besides the commands of the construct: <see cref="IslandBackground.Backdrop"/> when the backdrop was
    /// wanted (the page background and <see cref="Backdrop"/> are drawn first), otherwise <see cref="IslandBackground.Transparent"/>.
    /// </summary>
    public IslandBackground Background { get; }

    /// <summary>Finds the island of a command or scope of a page.</summary>
    /// <param name="page">The page that holds the command.</param>
    /// <param name="commandIndex">The index of a drawing command or of the opening command of a scope, for example a <c>PushLayer</c>.</param>
    /// <param name="includeBackdrop"><see langword="true"/> to collect the backdrop under the island, as a blend-mode fallback needs.</param>
    /// <param name="requestedDpi">The resolution that the backend asks for, or <see langword="null"/> for <see cref="PlannerOptions.DefaultIslandDpi"/>.</param>
    /// <param name="pixelLimit">The most pixels that an island may have, for example <c>MaxRasterIslandPixels</c> of the resource limits; at least <see cref="IslandResolution.MinimumPixelLimit"/>.</param>
    /// <param name="reporter">Receives <c>PS0301</c> when the resolution is lowered, or <see langword="null"/> to report nothing.</param>
    /// <returns>The island; <see cref="IsEmpty"/> when the construct has no visible bounds on the page.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="commandIndex"/> is not a command of the page, <paramref name="requestedDpi"/> is not finite and greater than 0, or
    /// <paramref name="pixelLimit"/> is less than <see cref="IslandResolution.MinimumPixelLimit"/>.
    /// </exception>
    /// <exception cref="ArgumentException">The command is a closing command; name the opening command of the scope instead.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS0301</c> diagnostic aborted the operation.</exception>
    public static IslandBounds ForCommand(DisplayList page, int commandIndex, bool includeBackdrop, float? requestedDpi, long pixelLimit, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfNegative(commandIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(commandIndex, page.CommandCount);

        ReadOnlySpan<Command> commands = page.Commands;
        Opcode opcode = commands[commandIndex].Opcode;
        if (ScopeStack.IsClosing(opcode))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"Command {commandIndex} is a {opcode} command; an island is named by the opening command of a scope."),
                nameof(commandIndex));
        }

        int endIndex = ScopeStack.IsOpening(opcode) ? FindClosing(commands, commandIndex) : commandIndex;
        var pageRect = new RectangleF(0f, 0f, page.PageSize.Width, page.PageSize.Height);
        RectangleF stored = page.HasCommandBounds ? page.GetCommandBounds(commandIndex) : pageRect;
        if (RectangleF.Intersect(stored, pageRect) is not { } confined)
        {
            // The resolution of empty bounds is the requested one; Choose validates the arguments on the way.
            var none = IslandResolution.Choose(default, requestedDpi, pixelLimit);
            return new IslandBounds(commandIndex, endIndex, default, default, 0L, 0L, default, none, [], includeBackdrop);
        }

        var resolution = IslandResolution.Choose(confined, requestedDpi, pixelLimit, reporter, page.Info.Index);
        float dpi = resolution.Dpi;
        double left = Math.Floor(Device(confined.Left, dpi));
        double top = Math.Floor(Device(confined.Top, dpi));
        double right = Math.Ceiling(Device(confined.Right, dpi));
        double bottom = Math.Ceiling(Device(confined.Bottom, dpi));
        var size = new Size2I((int)(right - left), (int)(bottom - top));
        var snapped = RectangleF.FromEdges(
            InnerEdge(left, dpi, true),
            InnerEdge(top, dpi, true),
            InnerEdge(right, dpi, false),
            InnerEdge(bottom, dpi, false));
        BackdropRange[] backdrop = includeBackdrop ? CollectBackdrop(page, commandIndex, snapped) : [];
        return new IslandBounds(commandIndex, endIndex, confined, snapped, (long)left, (long)top, size, resolution, backdrop, includeBackdrop);
    }

    /// <summary>Finds the island for one entry of a <see cref="FallbackPlan"/>.</summary>
    /// <param name="page">The page that the plan was made for, <see cref="FallbackPlan.List"/>.</param>
    /// <param name="entry">An entry of the plan whose construct is on the page itself.</param>
    /// <param name="requestedDpi">The resolution that the backend asks for, or <see langword="null"/> for <see cref="PlannerOptions.DefaultIslandDpi"/>.</param>
    /// <param name="pixelLimit">The most pixels that an island may have; at least <see cref="IslandResolution.MinimumPixelLimit"/>.</param>
    /// <param name="reporter">Receives <c>PS0301</c> when the resolution is lowered, or <see langword="null"/> to report nothing.</param>
    /// <returns>
    /// The island of the construct of <paramref name="entry"/>; the backdrop is collected for an entry whose rule is
    /// <see cref="FallbackRule.BackdropIsland"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The entry is in a sub-list: a sub-list stores no bounds and has no place on the page until it is drawn, so the island of such a
    /// construct is sized where the sub-list is drawn.
    /// </exception>
    /// <exception cref="ArgumentOutOfRangeException">See <see cref="ForCommand"/>.</exception>
    /// <exception cref="DiagnosticAbortedException">The <c>PS0301</c> diagnostic aborted the operation.</exception>
    public static IslandBounds ForEntry(DisplayList page, FallbackEntry entry, float? requestedDpi, long pixelLimit, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (entry.SubList is { } subList)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The entry is in sub-list {subList.Index}, which stores no bounds; size the island where the sub-list is drawn."),
                nameof(entry));
        }

        return ForCommand(page, entry.CommandIndex, entry.Rule == FallbackRule.BackdropIsland, requestedDpi, pixelLimit, reporter);
    }

    /// <summary>Formats the commands, the bounds, the pixel size and the backdrop with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>IslandBounds 3..7: (72, 72, 144, 72) pt, 600 x 300 px at 300 dpi, 2 backdrop ranges</c> or <c>IslandBounds 3..7: empty</c>.</returns>
    public override string ToString()
    {
        string commands = EndIndex == CommandIndex
            ? CommandIndex.ToString(CultureInfo.InvariantCulture)
            : string.Create(CultureInfo.InvariantCulture, $"{CommandIndex}..{EndIndex}");
        return IsEmpty
            ? string.Create(CultureInfo.InvariantCulture, $"IslandBounds {commands}: empty")
            : string.Create(CultureInfo.InvariantCulture, $"IslandBounds {commands}: {Bounds} pt, {PixelSize} px at {Dpi} dpi, {_backdrop.Length} backdrop ranges");
    }

    // The same arithmetic as IslandResolution and RasterIsland: the product of two floats is exact in double, and the division rounds once.
    private static double Device(float point, float dpi)
    {
        return (double)point * dpi / 72.0;
    }

    // The float for the grid line at a whole device pixel, on the inner side of the island: the smallest float whose device position is
    // not below the line (lower edge), or the largest whose position is not above it (upper edge), in the arithmetic of Device. The
    // floor or ceiling of the position of the float, which is how IslandResolution and the renderer snap, then gives the line again,
    // and every float that snaps to the island is inside the rectangle.
    private static float InnerEdge(double devicePixel, float dpi, bool isLowerEdge)
    {
        float edge = (float)(devicePixel * 72.0 / dpi);
        if (isLowerEdge)
        {
            while (Device(edge, dpi) < devicePixel)
            {
                edge = MathF.BitIncrement(edge);
            }

            for (float below = MathF.BitDecrement(edge); Device(below, dpi) >= devicePixel; below = MathF.BitDecrement(edge))
            {
                edge = below;
            }
        }
        else
        {
            while (Device(edge, dpi) > devicePixel)
            {
                edge = MathF.BitDecrement(edge);
            }

            for (float above = MathF.BitIncrement(edge); Device(above, dpi) <= devicePixel; above = MathF.BitIncrement(edge))
            {
                edge = above;
            }
        }

        return edge;
    }

    // The index of the command that closes the scope opened at an index; the last command when the stream is unbalanced.
    private static int FindClosing(ReadOnlySpan<Command> commands, int opening)
    {
        int depth = 0;
        for (int i = opening; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (ScopeStack.IsOpening(opcode))
            {
                depth++;
            }
            else if (ScopeStack.IsClosing(opcode) && --depth == 0)
            {
                return i;
            }
        }

        return commands.Length - 1;
    }

    // The drawing commands and closed scopes before a layer, at the layer's level and at the levels of its enclosing scopes, whose
    // bounds share area with the island. A scope that is still open at the layer is entered, not listed.
    private static BackdropRange[] CollectBackdrop(DisplayList page, int layerIndex, RectangleF island)
    {
        ReadOnlySpan<Command> commands = page.Commands;
        bool hasBounds = page.HasCommandBounds;
        var units = new List<BackdropRange>();
        var open = new List<int>();
        for (int i = 0; i < layerIndex; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (ScopeStack.IsOpening(opcode))
            {
                open.Add(i);
            }
            else if (ScopeStack.IsClosing(opcode))
            {
                if (open.Count == 0)
                {
                    continue;
                }

                int start = open[^1];
                open.RemoveAt(open.Count - 1);

                // What was listed inside the scope is part of it: the scope replaces it, or leaves it out when it is out of reach.
                while (units.Count > 0 && units[^1].FirstCommand > start)
                {
                    units.RemoveAt(units.Count - 1);
                }

                if (!hasBounds || page.GetCommandBounds(start).IntersectsWith(island))
                {
                    units.Add(new BackdropRange(start, i - start + 1, open.Count == 0 ? -1 : open[^1]));
                }
            }
            else if (opcode is Opcode.FillPath or Opcode.StrokePath or Opcode.DrawImage or Opcode.DrawGlyphRun or Opcode.DrawList
                && (!hasBounds || page.GetCommandBounds(i).IntersectsWith(island)))
            {
                units.Add(new BackdropRange(i, 1, open.Count == 0 ? -1 : open[^1]));
            }
        }

        return [.. units];
    }
}
