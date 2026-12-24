// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// The commands of a page that one picture replaces, because a composite operator that no layer isolates acts on what lies under it (spec 03 FR-DLS-079, spec 29 FR-SVG-047).
/// </summary>
/// <remarks>
/// Such an operator can put the layer under the page (<c>DestinationOver</c>) or take away from the page (<c>DestinationAtop</c>), which nothing that is drawn over the page can do. So the page up to and
/// with the last of these layers, its background included, is one picture, and nothing of it is written before that picture. What follows is written as always, in the scopes that are open around it.
/// </remarks>
/// <param name="First">The first command of the last such layer, or the command that draws a sub-list or a vector picture with one.</param>
/// <param name="Last">Its last command, which is the last one that is replaced.</param>
/// <param name="Open">The commands up to <paramref name="Last"/> whose scopes stay open after it.</param>
internal sealed record SvgPageReplacement(int First, int Last, IReadOnlySet<int> Open)
{
    /// <summary>Finds what a picture has to replace.</summary>
    /// <param name="layers">Scans the layers.</param>
    /// <param name="page">The page.</param>
    /// <param name="ct">Checked before every command.</param>
    /// <returns>The commands, or <see langword="null"/> when the page has no such operator.</returns>
    public static SvgPageReplacement? Find(SvgLayerWriter layers, DisplayList page, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(layers);
        ArgumentNullException.ThrowIfNull(page);
        ReadOnlySpan<Command> commands = page.Commands;
        Dictionary<int, SvgLayerExtent>? extents = null;
        var open = new List<int>();
        SvgPageReplacement? found = null;
        for (int index = 0; index < commands.Length; index++)
        {
            ct.ThrowIfCancellationRequested();
            Command command = commands[index];
            int last = index;
            bool acts = false;
            switch (command.Opcode)
            {
                case Opcode.PushLayer:
                    extents ??= layers.Scan(page, commands, page.Payloads, ct);
                    SvgLayerExtent extent = extents[index];
                    last = extent.End;
                    acts = extent.ExposesComposite;
                    break;
                case Opcode.DrawList:
                    acts = SvgLayerWriter.HasExposedOperator(page, command.AsDrawList(page.Payloads).SubList, ct);
                    break;
                case Opcode.DrawImage when page.Resources[command.AsDrawImage(page.Payloads).Image] is ImageResource { VectorContent: { } vector }:
                    acts = SvgLayerWriter.HasExposedOperator(page, vector, ct);
                    break;
                case Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement:
                    open.Add(index);
                    break;
                case Opcode.PopTransform or Opcode.PopClip or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement when open.Count > 0:
                    open.RemoveAt(open.Count - 1);
                    break;
                default:
                    break;
            }

            if (acts)
            {
                found = new SvgPageReplacement(index, last, new HashSet<int>(open));
            }

            index = last;
        }

        return found;
    }

    /// <summary>Tells whether the picture has a command of the page, which is then not written.</summary>
    /// <param name="index">The command.</param>
    public bool Holds(int index)
    {
        return index <= Last && !Open.Contains(index);
    }
}
