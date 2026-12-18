// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// The commands that an island with <see cref="PowerSharp.Graphics.Backends.IslandBackground.Backdrop"/> executes: the page content under
/// the first command of the island, in the scopes that are open around that command, followed by the commands of the island itself, so
/// that a layer with a blend mode is composited against what lies under it (spec 25 section 4.11, FR-RAS-261; spec 03 section 5.2,
/// FR-DLS-076, T25.06.03).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is under the island.</b> <see cref="Collect"/> walks the commands before the first command of the island once, as
/// <see cref="PowerSharp.Graphics.Backends.IslandBounds"/> does for the planner, and keeps the units of drawing that can paint into the
/// island: every drawing command (<c>FillPath</c>, <c>StrokePath</c>, <c>DrawImage</c>, <c>DrawGlyphRun</c>, <c>DrawList</c>) and every
/// closed scope whose stored bounds (<see cref="DisplayList.GetCommandBounds"/>, computed by the display list builder in page space) share
/// area with the bounds of the island. A closed scope is one unit with everything inside it; a scope whose bounds are out of reach
/// takes its commands with it, so none of them is executed. A page without stored bounds keeps every unit, which is conservative.
/// </para>
/// <para>
/// <b>Open scopes.</b> A scope that is open at the first command of the island is entered, not listed: its transform and clip (and its
/// element annotation) apply to the commands inside it that come before the island, as they do on the page. A unit is executed under the
/// scopes that were open where it lies, never under a scope that opened after it, so a clip that opens between two units applies only
/// to the later one. Open layers, tags and artifacts are not replayed, as for the island itself: what an enclosing layer does applies to
/// the page, not to the island (<see cref="IslandScopePrefix"/>).
/// </para>
/// <para>
/// The spans are in drawing order and do not overlap; a span of one command is the opening command of a scope that stays open. The page
/// background is not part of the spans; the renderer fills it before the first span.
/// </para>
/// </remarks>
internal readonly struct IslandBackdrop
{
    private readonly (int First, int End)[] _spans;

    private IslandBackdrop((int First, int End)[] spans, int backdropCount)
    {
        _spans = spans;
        BackdropCount = backdropCount;
    }

    /// <summary>Gets the spans of commands to execute in order: the open scopes and the backdrop units, then the commands of the island.</summary>
    /// <remarks>Each span is the first command and the index after the last command, in the commands of the page.</remarks>
    internal ReadOnlySpan<(int First, int End)> Spans => _spans;

    /// <summary>Gets the number of spans before the commands of the island: the open scopes that are entered plus the backdrop units.</summary>
    internal int BackdropCount { get; }

    /// <summary>Finds what an island executes under its own commands, and the commands themselves.</summary>
    /// <param name="page">The page, validated by the caller.</param>
    /// <param name="first">The index of the first command of the island; the commands before it are the candidates for the backdrop.</param>
    /// <param name="end">The index after the last command of the island.</param>
    /// <param name="island">The page-space rectangle that the island covers, on the grid (<see cref="IslandGrid.Placement"/>).</param>
    /// <returns>The spans to execute, in drawing order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="page"/> is <see langword="null"/>.</exception>
    internal static IslandBackdrop Collect(DisplayList page, int first, int end, RectangleF island)
    {
        ArgumentNullException.ThrowIfNull(page);
        ReadOnlySpan<Command> commands = page.Commands;
        bool hasBounds = page.HasCommandBounds;
        var units = new List<(int First, int End)>();
        var open = new List<int>();
        int limit = Math.Min(first, commands.Length);
        for (int i = 0; i < limit; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (IslandScopePrefix.IsOpening(opcode))
            {
                open.Add(i);
            }
            else if (IslandScopePrefix.IsClosing(opcode))
            {
                if (open.Count == 0)
                {
                    continue;
                }

                int start = open[^1];
                open.RemoveAt(open.Count - 1);

                // What was listed inside the scope is part of it: the scope replaces it, or leaves it out when it is out of reach.
                while (units.Count > 0 && units[^1].First > start)
                {
                    units.RemoveAt(units.Count - 1);
                }

                if (!hasBounds || page.GetCommandBounds(start).IntersectsWith(island))
                {
                    units.Add((start, i + 1));
                }
            }
            else if (opcode is Opcode.FillPath or Opcode.StrokePath or Opcode.DrawImage or Opcode.DrawGlyphRun or Opcode.DrawList
                && (!hasBounds || page.GetCommandBounds(i).IntersectsWith(island)))
            {
                units.Add((i, i + 1));
            }
        }

        // The scopes still open carry state that the units inside them see. Every unit lies before the scope that opened after it, so
        // the two lists merge by the index of their first command.
        var spans = new List<(int First, int End)>(units.Count + open.Count + 1);
        int unit = 0;
        foreach (int scope in open)
        {
            if (commands[scope].Opcode is not (Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.BeginElement))
            {
                continue;
            }

            while (unit < units.Count && units[unit].First < scope)
            {
                spans.Add(units[unit++]);
            }

            spans.Add((scope, scope + 1));
        }

        while (unit < units.Count)
        {
            spans.Add(units[unit++]);
        }

        int backdropCount = spans.Count;
        spans.Add((first, end));
        return new IslandBackdrop([.. spans], backdropCount);
    }
}
