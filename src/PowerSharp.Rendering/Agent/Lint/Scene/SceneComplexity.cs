// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Lint;

/// <summary>How much work a page is for an export with a fixed layout, estimated with the fallback planner of spec 03 section 5.2 and without drawing anything.</summary>
/// <param name="Commands">The commands of the display list, with those of its shared lists once each.</param>
/// <param name="Islands">How many parts of the page become pictures because PDF cannot express them, such as soft edges.</param>
/// <param name="IslandShare">The area of these pictures together over that of the page; above 1 when they lie on each other.</param>
internal readonly record struct SceneComplexity(int Commands, int Islands, double IslandShare)
{
    /// <summary>What a PDF file expresses natively (FR-PDF-101).</summary>
    internal const BackendCapabilities Pdf =
        BackendCapabilities.BlendModes
        | BackendCapabilities.SoftMasks
        | BackendCapabilities.Isolation
        | BackendCapabilities.RectGradients
        | BackendCapabilities.PatternPaint
        | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags;

    /// <summary>Estimates a page.</summary>
    internal static SceneComplexity Of(DisplayList page)
    {
        var islands = new Dictionary<int, int>();
        bool[] lists = new bool[page.Resources.SubLists.Count];
        foreach (FallbackEntry entry in FallbackPlanner.Plan(page, Pdf).Entries)
        {
            if (entry.Rule is not (FallbackRule.LayerIsland or FallbackRule.BackdropIsland or FallbackRule.FillIsland))
            {
                continue;
            }

            if (entry.SubList is { } list)
            {
                lists[list.Index] = true;
            }
            else
            {
                islands[entry.CommandIndex] = Math.Max(entry.EndIndex, islands.GetValueOrDefault(entry.CommandIndex));
            }
        }

        // A list draws only lists that were made before it. One with an island is drawn as a picture as a whole.
        int commands = page.CommandCount;
        for (int i = 0; i < lists.Length; i++)
        {
            SubList list = page.Resources.SubLists[new SubListId(i)];
            commands += list.CommandCount;
            foreach (Command command in list.Commands)
            {
                lists[i] |= command.Opcode == Opcode.DrawList && lists[command.AsDrawList(list.Payloads).SubList.Index];
            }
        }

        int count = 0;
        double area = 0;
        var whole = new RectangleF(0, 0, page.PageSize.Width, page.PageSize.Height);
        for (int i = 0; i < page.CommandCount; i++)
        {
            Command command = page.Commands[i];
            bool isIsland = islands.TryGetValue(i, out int end);
            if (!isIsland && !(command.Opcode == Opcode.DrawList && lists[command.AsDrawList(page.Payloads).SubList.Index]))
            {
                continue;
            }

            if (RectangleF.Intersect(page.HasCommandBounds ? page.GetCommandBounds(i) : whole, whole) is { IsEmpty: false } bounds)
            {
                count++;
                area += (double)bounds.Width * bounds.Height;
            }

            // What is inside of an island is drawn with it.
            i = isIsland ? Math.Max(i, end) : i;
        }

        return new SceneComplexity(commands, count, area / ((double)whole.Width * whole.Height));
    }
}
