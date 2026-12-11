// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics;

/// <summary>
/// A reusable, immutable run of display-list commands that the commands, paints and soft masks of a page refer to by
/// <see cref="Resources.SubListId"/> (spec 03 section 4.1, FR-DLS-015): master content, pattern tiles, soft-mask content and
/// metafile content.
/// </summary>
/// <remarks>
/// <para>
/// A sub-list has its own balanced command stream and its own payload side tables (matrices, layer parameters, image and
/// glyph-run draw parameters, element refs), but no resource tables of its own: the resource IDs of its commands index the
/// <see cref="DisplayList.Resources"/> of the display list that holds it, so a path or paint used by the page and by a sub-list
/// is stored once. A sub-list is therefore drawn from the display list it belongs to, never alone.
/// </para>
/// <para>
/// A sub-list is created by <see cref="Building.DisplayListBuilder.EndSubList"/>, after all its commands exist, so it can only
/// refer to sub-lists that were finished before it: the references form an acyclic graph in which every sub-list refers to
/// lower IDs only. <see cref="Depth"/> counts the longest chain of such references.
/// </para>
/// <para>A sub-list never changes, so it can be read from any number of threads at once. Enumerating <see cref="Commands"/> does not allocate.</para>
/// </remarks>
public sealed class SubList
{
    private readonly Command[] _commands;

    // The caller hands over ownership of the array and must not change it afterwards.
    internal SubList(Command[] commands, CommandPayloads payloads, int depth)
    {
        _commands = commands;
        Payloads = payloads;
        Depth = depth;
    }

    /// <summary>Gets the commands in drawing order; scoped commands are balanced.</summary>
    /// <remarks>The span is a read-only view of the sub-list's own storage; enumerating it does not allocate.</remarks>
    public ReadOnlySpan<Command> Commands => _commands;

    /// <summary>Gets the number of commands.</summary>
    public int CommandCount => _commands.Length;

    /// <summary>Gets the payload side tables of the commands; read the fields through the typed views of <see cref="Command"/>.</summary>
    public CommandPayloads Payloads { get; }

    /// <summary>
    /// Gets the nesting depth: 1 for a sub-list that refers to no other sub-list, otherwise 1 plus the largest depth of the
    /// sub-lists that its commands, paints and soft masks refer to.
    /// </summary>
    /// <remarks>The builder rejects a reference to a sub-list whose depth is above its limit (default 32).</remarks>
    public int Depth { get; }

    /// <summary>Formats the command count and the depth with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>SubList: 12 commands, depth 2</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"SubList: {_commands.Length} commands, depth {Depth}");
    }
}
