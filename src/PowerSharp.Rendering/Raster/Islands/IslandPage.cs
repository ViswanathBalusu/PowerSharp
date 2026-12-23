// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// An island as a page of its own, for an engine that draws whole pages and the subtrees of layers only (T26.10.01): the commands that <see cref="RasterIslandRenderer"/> executes, with the
/// resources of the page and every scope closed. The fallback planner asks for such islands, for example for a fill with a sweep gradient (FR-DLS-079).
/// </summary>
internal static class IslandPage
{
    /// <summary>Makes the page of an island.</summary>
    /// <param name="request">The request, validated by the caller; it names commands of the page and not a sub-list.</param>
    /// <param name="placement">The rectangle that the island covers, on the grid (<see cref="IslandGrid.Placement"/>).</param>
    /// <returns>The page; drawn whole it gives the pixels of the island, whose background the caller fills.</returns>
    internal static DisplayList Create(IslandRequest request, RectangleF placement)
    {
        ArgumentNullException.ThrowIfNull(request);
        DisplayList page = request.Page;
        ReadOnlySpan<Command> all = page.Commands;
        int end = request.FirstCommand + request.CommandCount;
        var commands = new List<Command>();
        if (request.Background == IslandBackground.Backdrop)
        {
            foreach ((int first, int next) in IslandBackdrop.Collect(page, request.FirstCommand, end, placement).Spans)
            {
                commands.AddRange(all[first..next]);
            }
        }
        else
        {
            using var prefix = IslandScopePrefix.Collect(page, request.FirstCommand);
            foreach (int index in prefix.Indices)
            {
                commands.Add(all[index]);
            }

            commands.AddRange(all[request.FirstCommand..end]);
        }

        var open = new Stack<Opcode>();
        foreach (Command command in commands)
        {
            if (IslandScopePrefix.IsOpening(command.Opcode))
            {
                open.Push(command.Opcode);
            }
            else if (IslandScopePrefix.IsClosing(command.Opcode))
            {
                open.Pop();
            }
        }

        // Only the scopes around the island are open, which are transforms, clips and elements.
        while (open.TryPop(out Opcode opcode))
        {
            commands.Add(opcode switch
            {
                Opcode.PushTransform => Command.PopTransform(),
                Opcode.PushClip or Opcode.PushClipGlyphs => Command.PopClip(),
                Opcode.BeginElement => Command.EndElement(),
                _ => throw new InvalidOperationException($"The island leaves a {opcode} open."),
            });
        }

        return new DisplayList(page.PageSize, page.Background, page.Info, [.. commands], [], page.Resources, page.Payloads);
    }
}
