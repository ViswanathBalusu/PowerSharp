// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Export.Pdf.Structure;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf;

/// <content>The tags and artifacts of the display list (S27.16).</content>
internal sealed partial class PdfPageEmitter
{
    /// <summary>Gets the writer of the marked content, or <see langword="null"/> when tags and artifacts are ignored.</summary>
    public MarkedContentWriter? Tags { get; init; }

    // Every command that draws needs an open sequence; a group and a shared sub-list ask for theirs where they write Do.
    private void MarkContent(Command command, CommandPayloads payloads)
    {
        DisplayList page = _page!;
        if (Tags!.Links is not null && _baseToPage is { } baseToPage && command.Opcode is Opcode.DrawGlyphRun or Opcode.PushClipGlyphs)
        {
            GlyphRunId id = command.Opcode == Opcode.DrawGlyphRun ? command.AsDrawGlyphRun(payloads).GlyphRun : command.AsPushClipGlyphs().GlyphRun;
            Tags.EnterRun(GetRun(id), _content.CurrentTransform.Then(baseToPage));
        }

        bool draws = command.Opcode switch
        {
            Opcode.FillPath => Draws(page.Resources[command.AsFillPath().Path], page.Resources[command.AsFillPath().Paint]),
            Opcode.StrokePath => Draws(page.Resources[command.AsStrokePath().Path], page.Resources[command.AsStrokePath().Paint]),
            Opcode.DrawImage => command.AsDrawImage(payloads).Opacity > 0f,
            Opcode.PushClipGlyphs => GetRun(command.AsPushClipGlyphs().GlyphRun).GlyphCount > 0,
            Opcode.DrawGlyphRun => GetRun(command.AsDrawGlyphRun(payloads).GlyphRun).GlyphCount > 0,
            _ => false,
        };
        if (draws)
        {
            Tags.BeginContent();
        }
    }

    private static bool Draws(Path path, Paint paint)
    {
        return !path.IsEmpty && paint is not SolidPaint { Color.A: <= 0f };
    }

    private void DrawMarkedRun(DrawGlyphRunView view, int depth, CancellationToken ct)
    {
        bool isSpan = Tags?.BeginRun(GetRun(view.GlyphRun)) ?? false;
        DrawGlyphRun(view, depth, ct);
        if (isSpan)
        {
            Tags!.EndRun();
        }
    }

    // A group with tags of its own has its marked content in the form, whose Do stays outside of every sequence; any other group is content of
    // the open tag as a whole (ISO 32000-1 section 14.7.4.3).
    private MarkedContentWriter? MarkGroup(ReadOnlySpan<Command> content, CommandPayloads payloads)
    {
        if (Tags is null)
        {
            return null;
        }

        if (!Tags.IsInArtifact && HasStructure(_page!, content, payloads, 0))
        {
            Tags.EndContent();
            return Tags;
        }

        return null;
    }

    private static bool HasStructure(DisplayList page, ReadOnlySpan<Command> commands, CommandPayloads payloads, int depth)
    {
        foreach (Command command in commands)
        {
            if (command.Opcode is Opcode.BeginTag or Opcode.BeginArtifact)
            {
                return true;
            }

            if (command.Opcode == Opcode.DrawList && depth < MaxSubListDepth)
            {
                SubList subList = page.Resources.SubLists[command.AsDrawList(payloads).SubList];
                if (HasStructure(page, subList.Commands, subList.Payloads, depth + 1))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
