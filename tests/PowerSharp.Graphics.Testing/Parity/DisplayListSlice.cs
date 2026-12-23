// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Testing.Parity;

/// <summary>Makes display lists with other commands over the resources of an existing one (T36.07.02).</summary>
public static class DisplayListSlice
{
    /// <summary>Gets a list that draws only the first commands. Scopes that are open after them are closed.</summary>
    /// <param name="list">The list.</param>
    /// <param name="count">The number of commands to keep.</param>
    /// <returns>The shorter list, or <paramref name="list"/> itself when it has no more commands.</returns>
    public static DisplayList Prefix(DisplayList list, int count)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ReadOnlySpan<Command> commands = list.Commands;
        if (count >= commands.Length)
        {
            return list;
        }

        // The list is balanced, so the end of every open scope is among the commands that are left out, innermost first.
        List<Command> kept = [.. commands[..count]];
        int depth = 0;
        foreach (Command command in commands[count..])
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement:
                    depth++;
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement:
                    if (depth == 0)
                    {
                        kept.Add(command);
                    }
                    else
                    {
                        depth--;
                    }

                    break;
                default:
                    break;
            }
        }

        return With(list, [.. kept]);
    }

    /// <summary>Gets a list with other commands and the same page and resources.</summary>
    /// <param name="list">The list whose resources the commands use.</param>
    /// <param name="commands">The commands. The new list keeps the array.</param>
    /// <returns>The new list.</returns>
    public static DisplayList With(DisplayList list, Command[] commands)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(commands);
        return Create(list.PageSize, list.Background, list.Info, commands, [], list.Resources, list.Payloads, 0);
    }

    // The builder can only make lists from scratch, with new resource IDs. The harness must not change anything but the commands, and a test library gets no
    // access to internals (FR-TST-010), so this names the one constructor it needs. A changed signature fails the tests of this class at once.
    [UnsafeAccessor(UnsafeAccessorKind.Constructor)]
    private static extern DisplayList Create(
        SizeF pageSize,
        ColorF? background,
        PageInfo info,
        Command[] commands,
        RectangleF[] commandBounds,
        DisplayListResources<Paths.Path, Paint, StrokeStyle, object, object, SubList, object, object> resources,
        CommandPayloads payloads,
        int droppedCommandCount);
}
