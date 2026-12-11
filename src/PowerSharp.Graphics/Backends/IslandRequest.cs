// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// What an <see cref="IRasterIslandRenderer"/> is asked to rasterize: a run of commands of a display list, the page-space bounds that
/// the island covers, the resolution and the background policy (spec 03 section 5.1, FR-DLS-074).
/// </summary>
/// <remarks>
/// <para>
/// The commands are a range of the commands of the page (<see cref="ForCommandRange"/>), for example a <c>PushLayer</c> up to its
/// matching <c>PopLayer</c>, or all commands of a sub-list of the page (<see cref="ForSubList"/>). The resources that the commands
/// refer to are always those of <see cref="Page"/>, because a sub-list has no resource tables of its own. The range should cover whole
/// scopes; the renderer replays the transform and clip state that is in effect at the first command of a page range.
/// </para>
/// <para>
/// <see cref="Bounds"/> is in page space, in points. The renderer snaps it outward to the pixel grid of <see cref="Dpi"/> that is
/// anchored at the page origin, so the rectangle of the returned <see cref="RasterIsland"/> can be larger than the bounds. The request
/// is immutable.
/// </para>
/// </remarks>
public sealed class IslandRequest
{
    private readonly SubList? _subList;

    private IslandRequest(DisplayList page, SubListId? subListId, SubList? subList, int firstCommand, int commandCount, RectangleF bounds, float dpi, IslandBackground background)
    {
        Page = page;
        SubListId = subListId;
        _subList = subList;
        FirstCommand = firstCommand;
        CommandCount = commandCount;
        Bounds = bounds;
        Dpi = dpi;
        Background = background;
    }

    /// <summary>Gets the display list whose resources the commands use; for a page range, also the list that holds the commands.</summary>
    public DisplayList Page { get; }

    /// <summary>Gets the sub-list of <see cref="Page"/> whose commands are rendered, or <see langword="null"/> when the commands are those of the page.</summary>
    public SubListId? SubListId { get; }

    /// <summary>Gets the index of the first command to render, in the commands of the page or of the sub-list.</summary>
    public int FirstCommand { get; }

    /// <summary>Gets the number of commands to render, starting at <see cref="FirstCommand"/>.</summary>
    public int CommandCount { get; }

    /// <summary>Gets the page-space rectangle in points that the island must cover; finite and not empty.</summary>
    public RectangleF Bounds { get; }

    /// <summary>Gets the resolution in dots per inch of page space (pixels per 72 points); finite and greater than 0.</summary>
    public float Dpi { get; }

    /// <summary>Gets what the island contains besides the commands.</summary>
    public IslandBackground Background { get; }

    /// <summary>Gets the commands to render: the slice of the commands of the page or of the sub-list that this request names.</summary>
    /// <remarks>The span is a view of the immutable command storage; reading it does not allocate.</remarks>
    public ReadOnlySpan<Command> Commands
    {
        get
        {
            ReadOnlySpan<Command> source = _subList is null ? Page.Commands : _subList.Commands;
            return source.Slice(FirstCommand, CommandCount);
        }
    }

    /// <summary>Gets the payload side tables that the commands of <see cref="Commands"/> read their fields from.</summary>
    public CommandPayloads Payloads => _subList is null ? Page.Payloads : _subList.Payloads;

    /// <summary>Creates a request for a range of the commands of a page.</summary>
    /// <param name="page">The page that holds the commands.</param>
    /// <param name="firstCommand">The index of the first command, for example of a <c>PushLayer</c>.</param>
    /// <param name="commandCount">The number of commands, for example up to and including the matching <c>PopLayer</c>; may be 0.</param>
    /// <param name="bounds">The page-space bounds in points; finite and not empty.</param>
    /// <param name="dpi">The resolution in dots per inch; finite and greater than 0.</param>
    /// <param name="background">What the island contains besides the commands.</param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The range is not inside the commands of the page, <paramref name="bounds"/> is not finite or is empty, <paramref name="dpi"/> is not
    /// finite and greater than 0, or <paramref name="background"/> is not a defined value.
    /// </exception>
    public static IslandRequest ForCommandRange(DisplayList page, int firstCommand, int commandCount, RectangleF bounds, float dpi, IslandBackground background = IslandBackground.Transparent)
    {
        ArgumentNullException.ThrowIfNull(page);
        CheckRange(firstCommand, commandCount, page.CommandCount);
        CheckCommon(bounds, dpi, background);
        return new IslandRequest(page, null, null, firstCommand, commandCount, bounds, dpi, background);
    }

    /// <summary>Creates a request for all commands of a sub-list of a page.</summary>
    /// <param name="page">The page that holds the sub-list and the resources the sub-list uses.</param>
    /// <param name="subList">The ID of the sub-list in <see cref="DisplayList.Resources"/> of <paramref name="page"/>.</param>
    /// <param name="bounds">The page-space bounds in points; finite and not empty.</param>
    /// <param name="dpi">The resolution in dots per inch; finite and greater than 0.</param>
    /// <param name="background">What the island contains besides the commands.</param>
    /// <returns>The request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="subList"/> is not a sub-list of the page, <paramref name="bounds"/> is not finite or is empty, <paramref name="dpi"/> is
    /// not finite and greater than 0, or <paramref name="background"/> is not a defined value.
    /// </exception>
    public static IslandRequest ForSubList(DisplayList page, SubListId subList, RectangleF bounds, float dpi, IslandBackground background = IslandBackground.Transparent)
    {
        ArgumentNullException.ThrowIfNull(page);
        if (!page.Resources.TryGet(subList, out SubList? resolved))
        {
            throw new ArgumentOutOfRangeException(
                nameof(subList),
                subList,
                string.Create(CultureInfo.InvariantCulture, $"The page has {page.Resources.SubListCount} sub-lists; there is none with this ID."));
        }

        CheckCommon(bounds, dpi, background);
        return new IslandRequest(page, subList, resolved, 0, resolved.CommandCount, bounds, dpi, background);
    }

    /// <summary>
    /// Creates a request for the whole page: its background and every command, within the bounds. This is how exporters and importers
    /// get a full-page raster fallback.
    /// </summary>
    /// <param name="page">The page to rasterize.</param>
    /// <param name="bounds">The page-space bounds in points; finite and not empty.</param>
    /// <param name="dpi">The resolution in dots per inch; finite and greater than 0.</param>
    /// <returns>A request for all commands with <see cref="IslandBackground.PageBackground"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite or is empty, or <paramref name="dpi"/> is not finite and greater than 0.</exception>
    public static IslandRequest ForPage(DisplayList page, RectangleF bounds, float dpi)
    {
        ArgumentNullException.ThrowIfNull(page);
        CheckCommon(bounds, dpi, IslandBackground.PageBackground);
        return new IslandRequest(page, null, null, 0, page.CommandCount, bounds, dpi, IslandBackground.PageBackground);
    }

    /// <summary>Formats the source, the range, the bounds and the resolution with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>IslandRequest commands 4..9 of Slide 0 "Slide 1", bounds (10, 10, 100, 50) pt at 300 dpi, Transparent</c>.</returns>
    public override string ToString()
    {
        string source = SubListId is { } id ? string.Create(CultureInfo.InvariantCulture, $"sub-list {id.Index}") : "commands";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"IslandRequest {source} {FirstCommand}..{FirstCommand + CommandCount} of {Page.Info}, bounds ({Bounds.X}, {Bounds.Y}, {Bounds.Width}, {Bounds.Height}) pt at {Dpi} dpi, {Background}");
    }

    private static void CheckRange(int firstCommand, int commandCount, int available)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(firstCommand);
        ArgumentOutOfRangeException.ThrowIfNegative(commandCount);
        if (firstCommand > available || commandCount > available - firstCommand)
        {
            throw new ArgumentOutOfRangeException(
                nameof(commandCount),
                commandCount,
                string.Create(CultureInfo.InvariantCulture, $"The range {firstCommand}..{(long)firstCommand + commandCount} is not inside the {available} commands."));
        }
    }

    private static void CheckCommon(RectangleF bounds, float dpi, IslandBackground background)
    {
        if (!bounds.IsFinite || bounds.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(
                nameof(bounds),
                bounds,
                "The bounds of an island must be finite and have a positive width and height.");
        }

        if (!(float.IsFinite(dpi) && dpi > 0f))
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi),
                dpi,
                string.Create(CultureInfo.InvariantCulture, $"The resolution must be a finite number of dots per inch greater than 0, not {dpi}."));
        }

        if (!Enum.IsDefined(background))
        {
            throw new ArgumentOutOfRangeException(nameof(background), background, "The background policy is not defined.");
        }
    }
}
