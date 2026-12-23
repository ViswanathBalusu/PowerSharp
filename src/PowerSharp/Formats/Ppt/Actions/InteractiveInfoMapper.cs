// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Actions;

/// <summary>
/// Maps the <c>InteractiveInfo</c> containers of shapes and text ranges to hyperlinks by the table of spec 22 section 5.6
/// (T22.12.01, FR-PPT-190, FR-PPT-195).
/// </summary>
/// <param name="external">Resolves external hyperlinks.</param>
/// <param name="special">Maps macros, programs, OLE verbs, media and custom shows.</param>
/// <param name="sounds">Gives the sound of an identifier, or <see langword="null"/> when there is none.</param>
/// <param name="reporter">The reporter of the load.</param>
internal sealed class InteractiveInfoMapper(ExHyperlinkMapper external, SpecialActionMapper special, Func<uint, HyperlinkSound?> sounds, DiagnosticsReporter reporter)
{
    private const int AtomLength = 16;
    private const byte AnimatedFlag = 1;
    private const byte StopSoundFlag = 2;
    private const byte ShowReturnFlag = 4;

    /// <summary>Maps a container.</summary>
    /// <param name="reader">The reader of the container.</param>
    /// <param name="container">The container.</param>
    /// <returns>The link, or <see langword="null"/> when it does nothing or cannot be resolved (PS2223).</returns>
    internal Hyperlink? Map(RecordReader reader, in RecordEntry container)
    {
        if (!DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.InteractiveInfoAtom, AtomLength, out _, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        var cursor = new TextAtomCursor(TextAtomCursor.ToSpan(body));
        uint soundId = cursor.ReadUInt32();
        uint hyperlinkId = cursor.ReadUInt32();
        var action = (PptAction)cursor.ReadByte();
        byte verb = cursor.ReadByte();
        byte jump = cursor.ReadByte();
        byte flags = cursor.ReadByte();
        var kind = (PptLinkKind)cursor.ReadByte();
        Hyperlink? link = action switch
        {
            PptAction.None => Hyperlink.None,
            PptAction.Jump => ActionMap.GetJump(jump),
            PptAction.Hyperlink => external.Map(hyperlinkId, kind),
            _ => special.Map(action, ReadName(reader, container), verb, (flags & ShowReturnFlag) != 0),
        };
        if (link is null && action is PptAction.Hyperlink or PptAction.CustomShow)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.OutlineTextReferenceOrHyperlinkLocation, container.Offset, "hyperlink");
        }

        HyperlinkSound? sound = soundId == 0 ? null : sounds(soundId);
        bool stopsSound = soundId == 0 && (flags & StopSoundFlag) != 0;
        bool highlights = (flags & AnimatedFlag) != 0;
        if (sound is null && !stopsSound && !highlights)
        {
            return ReferenceEquals(link, Hyperlink.None) ? null : link;
        }

        // An action whose target is lost keeps its sound, as an action that does nothing does.
        return (link ?? Hyperlink.None) with { Sound = sound, EndSounds = stopsSound, HighlightClick = highlights };
    }

    private static string? ReadName(RecordReader reader, in RecordEntry container)
    {
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.CString)
            {
                return CStringAtom.Read(reader, child, out _);
            }
        }

        return null;
    }
}
