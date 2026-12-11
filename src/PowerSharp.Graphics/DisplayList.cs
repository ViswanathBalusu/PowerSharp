// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

// The resource and layer types of chapter 03 are defined by later stories. Until each exists, the display list closes the
// generic tables over object; the task that adds a type replaces its alias here (and the matching PublicAPI.Unshipped.txt lines):
//   PendingPath     -> Path          (T03.03.01)     PendingStroke   -> StrokeStyle    (T03.03.01)
//   PendingPaint    -> Paint         (T03.04.01)     PendingLayer    -> LayerParams    (T03.05.01)
//   PendingImage    -> ImageResource (T03.06.01)     PendingGlyphRun -> GlyphRun       (T03.07.02)
//   PendingSubList  -> the sub-list type (T03.02.04) PendingTag      -> StructureTag   (S03.15)
//   PendingLink     -> LinkTarget (spec 03 section 4.8)
using PendingGlyphRun = object;
using PendingImage = object;
using PendingLayer = object;
using PendingLink = object;
using PendingPaint = object;
using PendingPath = object;
using PendingStroke = object;
using PendingSubList = object;
using PendingTag = object;

namespace PowerSharp.Graphics;

/// <summary>
/// The immutable, backend-neutral drawing of one page: its size, background, page description, the command stream, the
/// resources the commands refer to, the command payload side tables and the per-command bounds (spec 03 section 4,
/// IR-DLS-001, IR-DLS-006).
/// </summary>
/// <remarks>
/// <para>
/// A display list is created by the display-list builder (or a decoder) and never changes afterwards: it owns private copies
/// of its command and bounds arrays, its resource tables and payload tables are frozen, and it has no mutating member. Any
/// number of threads may read the same list at once without locking, and enumerating <see cref="Commands"/> allocates nothing.
/// </para>
/// <para>
/// Page space is measured in points with the origin at the top-left corner, x to the right and y downward (spec 03 section 3).
/// </para>
/// <para>
/// Fields that do not fit in a 16-byte <see cref="Command"/> are read from <see cref="Payloads"/> through the typed views of
/// the command, for example <c>command.AsDrawImage(list.Payloads)</c>; resource IDs in the views index <see cref="Resources"/>.
/// </para>
/// <para>
/// Until the resource and layer types of chapter 03 exist, <see cref="Resources"/> and <see cref="Payloads"/> are closed over
/// <see cref="object"/>; each story that defines one of those types closes the corresponding type argument over it.
/// </para>
/// </remarks>
public sealed class DisplayList
{
    private readonly Command[] _commands;
    private readonly RectangleF[] _commandBounds;

    // The caller hands over ownership of the arrays and must not change them afterwards; the builder and the decoders pass
    // arrays they created for this list only.
    internal DisplayList(
        SizeF pageSize,
        ColorF? background,
        PageInfo info,
        Command[] commands,
        RectangleF[] commandBounds,
        DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> resources,
        CommandPayloads<PendingLayer> payloads)
    {
        if (!pageSize.IsFinite || pageSize.Width < 0f || pageSize.Height < 0f)
        {
            throw new ArgumentOutOfRangeException(nameof(pageSize), pageSize, "The page size must be finite and not negative.");
        }

        if (background is { } color && !(float.IsFinite(color.R) && float.IsFinite(color.G) && float.IsFinite(color.B) && float.IsFinite(color.A)))
        {
            throw new ArgumentOutOfRangeException(nameof(background), color, "The background color has a NaN or infinite component.");
        }

        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(commandBounds);
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(payloads);
        if (commandBounds.Length != 0 && commandBounds.Length != commands.Length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"There are {commandBounds.Length} command bounds for {commands.Length} commands; pass one per command or none."),
                nameof(commandBounds));
        }

        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (opcode is Opcode.None or > Command.MaxOpcode)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"Command {i} has the undefined opcode {(byte)opcode}."),
                    nameof(commands));
            }
        }

        PageSize = pageSize;
        Background = background;
        Info = info;
        _commands = commands;
        _commandBounds = commandBounds;
        Resources = resources;
        Payloads = payloads;
    }

    /// <summary>Gets the size of the page in points.</summary>
    public SizeF PageSize { get; }

    /// <summary>Gets the color that fills the page before the first command, or <see langword="null"/> for a transparent page.</summary>
    public ColorF? Background { get; }

    /// <summary>Gets the description of the page: kind, index, label, language and source element.</summary>
    public PageInfo Info { get; }

    /// <summary>Gets the commands in drawing order; scoped commands are balanced.</summary>
    /// <remarks>The span is a read-only view of the list's own storage; enumerating it does not allocate.</remarks>
    public ReadOnlySpan<Command> Commands => _commands;

    /// <summary>Gets the number of commands.</summary>
    public int CommandCount => _commands.Length;

    /// <summary>Gets the frozen resource tables (paths, paints, strokes, images, glyph runs, sub-lists, links and tags) the commands refer to.</summary>
    public DisplayListResources<PendingPath, PendingPaint, PendingStroke, PendingImage, PendingGlyphRun, PendingSubList, PendingLink, PendingTag> Resources { get; }

    /// <summary>Gets the frozen payload side tables (matrices, layer parameters, image and glyph-run draw parameters, element refs) of the commands.</summary>
    public CommandPayloads<PendingLayer> Payloads { get; }

    /// <summary>Gets a value that tells whether the list stores page-space bounds for its commands.</summary>
    /// <remarks>When <see langword="true"/>, <see cref="CommandBounds"/> has exactly one entry per command.</remarks>
    public bool HasCommandBounds => _commandBounds.Length != 0;

    /// <summary>
    /// Gets the conservative page-space bounds of the commands (FR-DLS-016): entry <c>i</c> belongs to command <c>i</c>, and
    /// the span is empty when the producer did not compute bounds.
    /// </summary>
    /// <remarks>
    /// The builder defines what each entry covers (the drawn area of a drawing command, the whole scope for a scope-opening
    /// command). Backends use the bounds for culling and raster-island sizing. Enumerating the span does not allocate.
    /// </remarks>
    public ReadOnlySpan<RectangleF> CommandBounds => _commandBounds;

    /// <summary>Gets the conservative page-space bounds of one command.</summary>
    /// <param name="index">The zero-based index of the command in <see cref="Commands"/>.</param>
    /// <returns>The bounds stored for the command.</returns>
    /// <exception cref="InvalidOperationException">The list stores no command bounds (<see cref="HasCommandBounds"/> is <see langword="false"/>).</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="CommandCount"/>.</exception>
    public RectangleF GetCommandBounds(int index)
    {
        if (_commandBounds.Length == 0)
        {
            throw new InvalidOperationException("The display list stores no command bounds.");
        }

        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _commandBounds.Length);
        return _commandBounds[index];
    }

    /// <summary>Formats the page description, the page size and the command count with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>Slide 0 "Slide 1": 960 x 540 pt, 42 commands</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"{Info}: {PageSize.Width} x {PageSize.Height} pt, {_commands.Length} commands");
    }
}
