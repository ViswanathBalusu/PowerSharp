// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Testing.Parity;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>A page that is cut down to what two backends draw differently.</summary>
/// <param name="Command">The first command after which they differ, in the list of the whole page.</param>
/// <param name="Page">The smaller page, which still differs.</param>
/// <param name="IsWholePrefix">Whether the command differs only together with the commands before it, so that <paramref name="Page"/> has them all.</param>
internal sealed record ReducedPage(DifferingCommand Command, DisplayList Page, bool IsWholePrefix)
{
    /// <summary>Gets the page in the text form of the conformance scenes.</summary>
    /// <returns>The content of a <c>.dl.txt</c> file.</returns>
    public string ToText()
    {
        return DisplayListTextWriter.ToText(Page);
    }

    /// <summary>Writes the page.</summary>
    /// <param name="folder">The folder, which is made when it is missing.</param>
    /// <param name="name">The name without an extension.</param>
    /// <returns>The path of the <c>.dl.txt</c> file.</returns>
    public string Write(string folder, string name)
    {
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, name + ".dl.txt");
        File.WriteAllText(path, ToText());
        return path;
    }
}

/// <summary>Reduces a page that fails the parity suite to the command that does it (T26.13.04, RR-NAT-002). docs/native/parity-triage.md tells how to use it.</summary>
internal static class ParityReducer
{
    /// <summary>Finds the first command that takes the outputs out of the tolerance, and keeps it with the scopes that are open around it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="reference">The managed rasterizer.</param>
    /// <param name="candidate">The core.</param>
    /// <returns>The reduced page, or <see langword="null"/> when the page is within the tolerance or already differs without commands.</returns>
    public static ReducedPage? Reduce(DisplayList page, int dpi, IParityBackend reference, IParityBackend candidate)
    {
        if (CommandBisector.FindFirst(page, dpi, reference, candidate) is not { } command)
        {
            return null;
        }

        DisplayList chain = DisplayListSlice.With(page, WithScopes(page, command.Index));
        ParityResult result = ParityHarness.CompareImages("reduced", 1, reference.Render(chain, dpi), candidate.Render(chain, dpi));
        return result.Passed ? new ReducedPage(command, DisplayListSlice.Prefix(page, command.Index + 1), true) : new ReducedPage(command, chain, false);
    }

    // The openings of the scopes around the command, the command, and the ends. A command that ends a scope draws what is in it, as a layer does, so the whole scope stays.
    private static Command[] WithScopes(DisplayList page, int index)
    {
        ReadOnlySpan<Command> commands = page.Commands;
        List<int> open = [];
        for (int i = 0; i < index; i++)
        {
            if (IsStart(commands[i].Opcode))
            {
                open.Add(i);
            }
            else if (IsEnd(commands[i].Opcode))
            {
                open.RemoveAt(open.Count - 1);
            }
        }

        int first = index;
        if (IsEnd(commands[index].Opcode))
        {
            first = open[^1];
            open.RemoveAt(open.Count - 1);
        }

        List<Command> kept = [];
        foreach (int scope in open)
        {
            kept.Add(commands[scope]);
        }

        kept.AddRange(commands[first..(index + 1)]);

        // Prefix closes what is open after the command, in the right order; the ends are what it has beyond the commands that were asked for.
        kept.AddRange(DisplayListSlice.Prefix(page, index + 1).Commands[(index + 1)..]);
        return [.. kept];
    }

    private static bool IsStart(Opcode opcode)
    {
        return opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement;
    }

    private static bool IsEnd(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }
}
