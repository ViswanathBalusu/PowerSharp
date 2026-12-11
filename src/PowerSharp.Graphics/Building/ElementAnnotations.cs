// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// Derives the <see cref="ElementIndex"/> of a command stream from its element annotations (spec 03 section 4, FR-DLS-019).
/// </summary>
/// <remarks>
/// <para>
/// The builder records an annotation as an <see cref="Opcode.BeginElement"/>/<see cref="Opcode.EndElement"/> scope that draws
/// nothing (<see cref="DisplayListBuilder.BeginElement"/>), so the annotations are part of the command stream and nothing about them
/// is lost by interning (resources are interned, element refs are payloads of the commands), by sub-lists (a sub-list keeps its own
/// annotations and <see cref="DisplayListBuilder.ImportSubList"/> replays them) or by dropping (FR-DLS-018 never drops annotation
/// commands). The bounds are not computed again: the <see cref="BoundsTracker"/> already stores the bounds of the whole scope on its
/// opening command, the union of the clipped bounds of the commands inside, a <c>DrawList</c> command contributing the content bounds
/// of its sub-list under its matrix (so an element drawn through a sub-list has bounds), and the bounds of the links inside; nested
/// scopes contribute their own bounds, so a group contains its children.
/// </para>
/// <para>
/// The scan is tolerant: the display list of a decoder is not checked for balance, so a closing command without an opening one is
/// ignored and a scope that is still open at the end of the stream ends at the last command.
/// </para>
/// </remarks>
internal static class ElementAnnotations
{
    /// <summary>Builds the index of the element scopes of a command stream.</summary>
    /// <param name="commands">The commands in drawing order.</param>
    /// <param name="payloads">The payload tables of the commands, which hold the element refs.</param>
    /// <param name="commandBounds">One bounds rectangle per command, or empty when the producer did not compute bounds.</param>
    /// <returns>The index; the scopes are in the order their opening commands appear.</returns>
    internal static ElementIndex Build(ReadOnlySpan<Command> commands, CommandPayloads payloads, ReadOnlySpan<RectangleF> commandBounds)
    {
        bool hasBounds = !commandBounds.IsEmpty;
        if (payloads.ElementRefCount == 0)
        {
            return new ElementIndex([], hasBounds);
        }

        var entries = new List<ElementEntry>();
        var open = new List<int>();
        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (opcode == Opcode.BeginElement)
            {
                int parent = open.Count == 0 ? -1 : open[^1];
                string elementRef = commands[i].AsBeginElement(payloads).ElementRef;
                entries.Add(new ElementEntry(elementRef, i, i, hasBounds ? commandBounds[i] : default, open.Count, parent));
                open.Add(entries.Count - 1);
            }
            else if (opcode == Opcode.EndElement && open.Count != 0)
            {
                int index = open[^1];
                open.RemoveAt(open.Count - 1);
                entries[index] = entries[index] with { EndCommand = i };
            }
        }

        foreach (int index in open)
        {
            entries[index] = entries[index] with { EndCommand = commands.Length - 1 };
        }

        return new ElementIndex(entries.ToArray(), hasBounds);
    }
}
