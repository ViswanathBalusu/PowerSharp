// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Profiles;

/// <summary>Turns the scopes that would nest <c>q</c> deeper than the profile allows into raster islands (spec 27 FR-PDF-066).</summary>
internal static class NestingFallback
{
    // What one drawing command adds at most: the clip of a paint, its state and the matrix of an image.
    private const int DrawingDepth = 3;

    /// <summary>The deepest scope that is written as such.</summary>
    public const int MaxScopeDepth = PdfContentWriterSettings.Pdf14MaxSaveDepth - DrawingDepth;

    /// <summary>Tells whether the scopes of a page, with those of its sub-lists, nest too deep.</summary>
    public static bool IsNeeded(DisplayList page)
    {
        return IsTooDeep(page, page.Commands, page.Payloads, 0, 0);
    }

    /// <summary>Finds the outermost commands whose scope would be too deep, in a page without sub-lists.</summary>
    /// <returns>The indexes of the commands that open these scopes, in order.</returns>
    public static List<int> FindScopes(DisplayList page)
    {
        var result = new List<int>();
        var saves = new Stack<int>();
        ReadOnlySpan<Command> commands = page.Commands;
        int depth = 0;
        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (ProfileIslandPage.Opens(opcode))
            {
                int added = Saves(commands, i);
                if (depth + added > MaxScopeDepth)
                {
                    result.Add(i);
                    i = ProfileIslandPage.FindEnd(commands, i);
                    continue;
                }

                depth += added;
                saves.Push(added);
            }
            else if (ProfileIslandPage.Closes(opcode))
            {
                depth -= saves.Pop();
            }
        }

        return result;
    }

    /// <summary>Rewrites a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="settings">How islands are made.</param>
    /// <returns>The same page when nothing nests too deep.</returns>
    public static DisplayList Rewrite(DisplayList page, in ProfileIslandSettings settings)
    {
        if (!IsNeeded(page))
        {
            return page;
        }

        DisplayList source = ProfileIslandPage.Expand(page, settings);
        List<int> scopes = FindScopes(source);
        if (scopes.Count == 0)
        {
            return page;
        }

        Report(page, scopes.Count, settings.Diagnostics);
        var result = new ProfileIslandPage(source, settings);
        int next = 0;
        for (int i = 0; i < source.CommandCount; i++)
        {
            if (next == scopes.Count || i != scopes[next])
            {
                result.Copy(i);
                continue;
            }

            next++;
            int end = ProfileIslandPage.FindEnd(source.Commands, i);
            var bounds = IslandBounds.ForCommand(source, i, includeBackdrop: false, settings.Dpi, settings.PixelLimit, settings.Diagnostics);
            result.CopyWithoutPaint(i, end);
            if (!bounds.IsEmpty)
            {
                var request = IslandRequest.ForCommandRange(source, i, end - i + 1, bounds.Bounds, bounds.Dpi, IslandBackground.Transparent);
                _ = result.DrawIsland(request, new IslandResolution(bounds.Dpi, bounds.RequestedDpi, bounds.PixelSize));
            }

            i = end;
        }

        return result.Builder.Build();
    }

    /// <summary>Reports <c>PS2707</c> once for a page.</summary>
    public static void Report(DisplayList page, int count, DiagnosticsReporter? reporter)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.NestingLimitReached;
        if (reporter?.IsEnabled(descriptor) != true)
        {
            return;
        }

        string number = page.Info.Index.ToString(CultureInfo.InvariantCulture);
        KeyValuePair<string, string>[] arguments = [new("page", number), new("count", count.ToString(CultureInfo.InvariantCulture))];
        reporter.Report(descriptor, new DiagnosticLocation(PageIndex: page.Info.Index), arguments, "PS2707|" + number);
        reporter.ThrowIfAborted();
    }

    // The q that a scope can add; transforms that follow each other directly are one cm.
    private static int Saves(ReadOnlySpan<Command> commands, int index)
    {
        return commands[index].Opcode switch
        {
            Opcode.PushTransform => index > 0 && commands[index - 1].Opcode == Opcode.PushTransform ? 0 : 1,
            Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer => 1,
            _ => 0,
        };
    }

    private static bool IsTooDeep(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth, int level)
    {
        var saves = new Stack<int>();
        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (ProfileIslandPage.Opens(opcode))
            {
                saves.Push(Saves(commands, i));
                depth += saves.Peek();
                if (depth > MaxScopeDepth)
                {
                    return true;
                }
            }
            else if (ProfileIslandPage.Closes(opcode))
            {
                depth -= saves.Pop();
            }
            else if (opcode == Opcode.DrawList && level < PdfPageEmitter.MaxSubListDepth)
            {
                SubList content = page.Resources.SubLists[commands[i].AsDrawList(payloads).SubList];
                if (depth + 1 > MaxScopeDepth || IsTooDeep(page, content.Commands, content.Payloads, depth + 1, level + 1))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
