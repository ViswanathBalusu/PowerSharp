// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Text;

/// <summary>
/// Maps <c>p:notesStyle</c> of the notes master to its <see cref="NotesMaster.NotesStyle"/> and back (spec 11 SR-TXT-142, FR-TXT-112, spec 07 SR-DOM-023) with
/// <see cref="ListStyleMapper"/>. The element is written when it was in the file or the style holds something.
/// </summary>
internal static class NotesStyleMapper
{
    /// <summary>Reads the <c>p:notesStyle</c> that the reader is on.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="reader">The reader, on the start tag.</param>
    /// <param name="master">The notes master.</param>
    /// <param name="recorder">The recorder of the part, or <see langword="null"/>.</param>
    /// <param name="hyperlinks">The part that is read, for hyperlinks, or <see langword="null"/>.</param>
    /// <param name="images">The part that is read, for picture bullets, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    public static void Read(
        PptxReadContext context, PptxPartReader reader, NotesMaster master, PreservedXmlRecorder? recorder = null, IHyperlinkReadHost? hyperlinks = null, IBlipReadHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        ListStyleMapper.Read(context, reader, master.NotesStyle, recorder, hyperlinks, images);
    }

    /// <summary>Writes the <c>p:notesStyle</c> of the notes master, unless it has none.</summary>
    /// <param name="writer">The part writer, in the content of <c>p:notesMaster</c>.</param>
    /// <param name="master">The notes master.</param>
    /// <param name="emitter">The emitter of the part, or <see langword="null"/> to drop preserved content.</param>
    /// <param name="hyperlinks">The part that is written, for hyperlinks, or <see langword="null"/>.</param>
    /// <param name="images">The part that is written, for picture bullets, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="master"/> is <see langword="null"/>.</exception>
    public static void Write(PptxXmlWriter writer, NotesMaster master, PreservedXmlEmitter? emitter = null, IHyperlinkWriteHost? hyperlinks = null, IBlipWriteHost? images = null)
    {
        ArgumentNullException.ThrowIfNull(master);
        if (ListStyleMapper.IsWritten(master.NotesStyle))
        {
            ListStyleMapper.Write(writer, "p", PptxNames.NotesStyle, master.NotesStyle, emitter, hyperlinks, images);
        }
    }
}
