// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics.Binary;

/// <summary>
/// Writes command streams of the PSDL binary format (docs/formats/psdl.md section 6): each command is its opcode byte followed by the packed
/// payload of that opcode, without padding, and a stream is the commands of the page or of one sub-list back to back.
/// </summary>
/// <remarks>
/// The payload length of every opcode is fixed in major version 1, so the length of a stream follows from its opcodes alone
/// (<see cref="MeasureStream"/>) and the encoder knows the size of <c>COMMANDS</c> before it writes a byte. Resource IDs are written as the
/// table positions they are; the commands that name a record of a table the encoder numbers itself (<c>PushLayer</c> names a <c>LAYERS</c>
/// record, <c>BeginElement</c> an <c>ELEMENTS</c> record) take the next number of a counter that runs over all streams in file order.
/// </remarks>
internal static class PsdlCommandWriter
{
    /// <summary>Gets the number of payload bytes that follow an opcode (docs/formats/psdl.md section 6.1).</summary>
    /// <param name="opcode">A defined opcode.</param>
    /// <returns>The payload length in bytes; 0 for the commands that close a scope.</returns>
    internal static int PayloadLength(Opcode opcode)
    {
        return opcode switch
        {
            Opcode.PushTransform => 24,
            Opcode.PopTransform => 0,
            Opcode.PushClip => 6,
            Opcode.PushClipGlyphs => 4,
            Opcode.PopClip => 0,
            Opcode.PushLayer => 4,
            Opcode.PopLayer => 0,
            Opcode.FillPath => 9,
            Opcode.StrokePath => 12,
            Opcode.DrawImage => 49,
            Opcode.DrawGlyphRun => 16,
            Opcode.DrawList => 28,
            Opcode.BeginTag => 4,
            Opcode.EndTag => 0,
            Opcode.BeginArtifact => 1,
            Opcode.EndArtifact => 0,
            Opcode.Link => 8,
            Opcode.BeginElement => 4,
            Opcode.EndElement => 0,
            _ => throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"The opcode {(byte)opcode} has no binary form.")),
        };
    }

    /// <summary>Gets the number of bytes that a command stream takes: one opcode byte plus the payload for every command.</summary>
    /// <param name="commands">The commands of the page or of a sub-list.</param>
    /// <returns>The byte length of the stream.</returns>
    internal static long MeasureStream(ReadOnlySpan<Command> commands)
    {
        long length = 0;
        foreach (Command command in commands)
        {
            length += 1 + PayloadLength(command.Opcode);
        }

        return length;
    }

    /// <summary>Writes a command stream.</summary>
    /// <param name="writer">The writer of the file.</param>
    /// <param name="commands">The commands of the page or of a sub-list.</param>
    /// <param name="payloads">The payload side tables of those commands.</param>
    /// <param name="nextLayer">The index of the next <c>LAYERS</c> record; every <c>PushLayer</c> takes one and advances it.</param>
    /// <param name="nextElement">The index of the next <c>ELEMENTS</c> record; every <c>BeginElement</c> takes one and advances it.</param>
    internal static void WriteStream(ref PsdlSectionWriter writer, ReadOnlySpan<Command> commands, CommandPayloads payloads, ref uint nextLayer, ref uint nextElement)
    {
        foreach (Command command in commands)
        {
            writer.WriteU8((byte)command.Opcode);
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    writer.WriteMatrix(command.AsPushTransform(payloads).Transform);
                    break;

                case Opcode.PushClip:
                    {
                        PushClipView view = command.AsPushClip();
                        writer.WriteU32(Index(view.Path.Index));
                        writer.WriteU8((byte)view.FillRule);
                        writer.WriteBool(view.Antialias);
                        break;
                    }

                case Opcode.PushClipGlyphs:
                    writer.WriteU32(Index(command.AsPushClipGlyphs().GlyphRun.Index));
                    break;

                case Opcode.PushLayer:
                    writer.WriteU32(nextLayer++);
                    break;

                case Opcode.FillPath:
                    {
                        FillPathView view = command.AsFillPath();
                        writer.WriteU32(Index(view.Path.Index));
                        writer.WriteU32(Index(view.Paint.Index));
                        writer.WriteU8((byte)view.FillRule);
                        break;
                    }

                case Opcode.StrokePath:
                    {
                        StrokePathView view = command.AsStrokePath();
                        writer.WriteU32(Index(view.Path.Index));
                        writer.WriteU32(Index(view.Stroke.Index));
                        writer.WriteU32(Index(view.Paint.Index));
                        break;
                    }

                case Opcode.DrawImage:
                    {
                        DrawImageView view = command.AsDrawImage(payloads);
                        writer.WriteU32(Index(view.Image.Index));
                        writer.WriteMatrix(view.Transform);
                        writer.WriteRect(view.SourceRect);
                        writer.WriteF32(view.Opacity);
                        writer.WriteU8((byte)view.Interpolation);
                        break;
                    }

                case Opcode.DrawGlyphRun:
                    {
                        DrawGlyphRunView view = command.AsDrawGlyphRun(payloads);
                        writer.WriteU32(Index(view.GlyphRun.Index));
                        writer.WriteU32(view.FillPaint is { } fill ? Index(fill.Index) : PsdlSectionWriter.None);
                        writer.WriteU32(view.Stroke is { } stroke ? Index(stroke.Index) : PsdlSectionWriter.None);
                        writer.WriteU32(view.StrokePaint is { } strokePaint ? Index(strokePaint.Index) : PsdlSectionWriter.None);
                        break;
                    }

                case Opcode.DrawList:
                    {
                        DrawListView view = command.AsDrawList(payloads);
                        writer.WriteU32(Index(view.SubList.Index));
                        writer.WriteMatrix(view.Transform);
                        break;
                    }

                case Opcode.BeginTag:
                    writer.WriteU32(Index(command.AsBeginTag().Tag.Index));
                    break;

                case Opcode.BeginArtifact:
                    writer.WriteU8((byte)command.AsBeginArtifact().Kind);
                    break;

                case Opcode.Link:
                    {
                        LinkView view = command.AsLink();
                        writer.WriteU32(Index(view.Region.Index));
                        writer.WriteU32(Index(view.Target.Index));
                        break;
                    }

                case Opcode.BeginElement:
                    writer.WriteU32(nextElement++);
                    break;

                case Opcode.PopTransform:
                case Opcode.PopClip:
                case Opcode.PopLayer:
                case Opcode.EndTag:
                case Opcode.EndArtifact:
                case Opcode.EndElement:
                    break;

                default:
                    throw new InvalidOperationException(
                        string.Create(CultureInfo.InvariantCulture, $"The opcode {(byte)command.Opcode} has no binary form."));
            }
        }
    }

    // A resource ID of a built list is never negative; the check keeps a corrupt one from becoming a large valid-looking index.
    private static uint Index(int index)
    {
        if (index < 0)
        {
            throw new InvalidOperationException(
                string.Create(CultureInfo.InvariantCulture, $"A command refers to the resource index {index}, which is negative."));
        }

        return (uint)index;
    }
}
