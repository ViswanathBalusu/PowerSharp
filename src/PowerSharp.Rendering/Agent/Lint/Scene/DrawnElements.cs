// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Rendering.Lint;

/// <summary>Finds the elements of a page that draw something, from the markers in its display list. A shape without a fill, a line and text is on the page and draws nothing.</summary>
internal static class DrawnElements
{
    /// <summary>Gets the refs of the elements that draw something; a group does when one of its shapes does.</summary>
    internal static IReadOnlySet<string> Of(DisplayList page)
    {
        var walk = new Walk(page);
        _ = walk.Visit(page.Commands, page.Payloads);
        return walk.Found;
    }

    private sealed class Walk(DisplayList page)
    {
        private readonly List<string?> _open = [];
        private readonly Dictionary<SubListId, bool> _lists = [];

        internal HashSet<string> Found { get; } = new(StringComparer.Ordinal);

        /// <summary>Looks through commands.</summary>
        /// <returns>Whether they draw something.</returns>
        internal bool Visit(ReadOnlySpan<Command> commands, CommandPayloads payloads)
        {
            bool draws = false;
            foreach (Command command in commands)
            {
                switch (command.Opcode)
                {
                    case Opcode.BeginElement:
                        _open.Add(command.AsBeginElement(payloads).ElementRef);
                        break;
                    case Opcode.EndElement:
                        _open.RemoveAt(_open.Count - 1);
                        break;
                    case Opcode.FillPath or Opcode.StrokePath or Opcode.DrawImage or Opcode.DrawGlyphRun:
                    case Opcode.DrawList when Draws(command.AsDrawList(payloads).SubList):
                        draws = true;
                        AddOpen();
                        break;
                    default:
                        break;
                }
            }

            return draws;
        }

        private bool Draws(SubListId id)
        {
            if (!_lists.TryGetValue(id, out bool draws))
            {
                SubList list = page.Resources.SubLists[id];
                draws = Visit(list.Commands, list.Payloads);
                _lists.Add(id, draws);
            }

            return draws;
        }

        private void AddOpen()
        {
            // What is around an element that was added was added with it.
            for (int i = _open.Count - 1; i >= 0; i--)
            {
                if (_open[i] is { } reference && !Found.Add(reference))
                {
                    break;
                }
            }
        }
    }
}
