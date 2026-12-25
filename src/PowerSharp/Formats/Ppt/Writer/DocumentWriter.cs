// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Slides;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes the <c>DocumentContainer</c> (FR-PPT-315, FR-PPT-337) in the order of children that PowerPoint 16.0 uses.
/// </summary>
/// <remarks>
/// <para>
/// The pages must be written before it, into buffers of their own: the font collection, the drawing group and the shape identifiers follow from them.
/// </para>
/// <para>
/// <b>Preserved records.</b> What the read kept of the document goes back where it was: records of the later versions into the tag of their version, foreign tags into the
/// tags, drawing group records into the drawing group, and any other record in front of the end.
/// </para>
/// </remarks>
internal static class DocumentWriter
{
    private const byte DocumentAtomVersion = 1;
    private const byte PropertiesVersion = 3;
    private const ushort MasterList = 1;
    private const ushort SlideList = 0;
    private const ushort NotesList = 2;
    private const ushort SplitMenuColorCount = 4;

    // Every persist atom of a page with shapes has this flag (measured): the page has more than the text of an outline.
    private const uint HasOtherDataFlag = 4;

    // The defaults of new shapes, as PowerPoint writes them: fill, line and shadow follow the color scheme, and text fits its shape.
    private static readonly (ushort Id, uint Value)[] s_shapeDefaults =
        [(0x0181, 0x0800_0004), (0x0183, 0x0800_0000), (0x01BF, 0x0010_0010), (0x01C0, 0x0800_0001), (0x01FF, 0x0008_0008), (0x0201, 0x0800_0002)];

    private static readonly uint[] s_splitMenuColors = [0x0800_0004, 0x0800_0001, 0x0800_0002, 0x1000_00F7];

    /// <summary>Writes the container.</summary>
    /// <param name="writer">The writer, at the start of the first persist object.</param>
    /// <param name="context">The save, whose pages are written.</param>
    internal static void Write(RecordWriter writer, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        Presentation presentation = context.Presentation;
        List<ReadOnlyMemory<byte>> preserved = GetPreserved(presentation);
        writer.BeginContainer((ushort)RecordType.Document);
        WriteDocumentAtom(writer, context);
        context.Stage.WriteExternalObjects(writer);
        WriteEnvironment(writer, context);
        context.Stage.WriteSounds(writer);
        WriteDrawingGroup(writer, context, preserved);
        WriteList(writer, MasterList, context.Plan.Of(PptPageRole.MainMaster, PptPageRole.TitleMaster));
        WriteInformation(writer, context, preserved);
        DocumentSettingsWriter.WriteHeadersFooters(writer, HeadersFooters.SlidesInstance);
        DocumentSettingsWriter.WriteHeadersFooters(writer, HeadersFooters.NotesInstance);
        WriteList(writer, SlideList, context.Plan.Of(PptPageRole.Slide, PptPageRole.Slide));
        WriteList(writer, NotesList, context.Plan.Of(PptPageRole.Notes, PptPageRole.Notes));
        DocumentSettingsWriter.WriteShows(writer, context);
        WritePreserved(writer, preserved, RecordType.Summary);
        WritePreserved(writer, preserved, RecordType.DocRoutingSlipAtom);
        DocumentSettingsWriter.WritePrintOptions(writer, presentation.PrintForReading);
        foreach (ReadOnlyMemory<byte> record in preserved)
        {
            writer.WriteRecord(record.Span);
        }

        if (context.Plan.WritesRoundTripRecords)
        {
            RoundTripWriter.WriteTableStyles(writer, context);
        }

        writer.WriteAtom((ushort)RecordType.EndDocumentAtom, []);
        writer.EndContainer();
    }

    /// <summary>Writes the <c>DocumentAtom</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="context">The save.</param>
    internal static void WriteDocumentAtom(RecordWriter writer, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        Presentation presentation = context.Presentation;
        PresentationSettings settings = presentation.Settings;
        SlideSize slides = presentation.SlideSize;
        Size2D notes = presentation.NotesSize;
        writer.BeginAtom((ushort)RecordType.DocumentAtom, DocumentAtomVersion);
        writer.WriteInt32((int)MasterUnits.FromLength(slides.Width));
        writer.WriteInt32((int)MasterUnits.FromLength(slides.Height));
        writer.WriteInt32((int)MasterUnits.FromLength(notes.Width));
        writer.WriteInt32((int)MasterUnits.FromLength(notes.Height));
        if (settings.ServerZoom is { } ratio)
        {
            writer.WriteInt32(ratio.Units);
            writer.WriteInt32(Ratio.FromPercent(100).Units);
        }
        else if (PreservedRecords.Find(settings, DocumentContainerInfo.ServerZoomRecordName) is { Length: 8 } zoom)
        {
            writer.Write(zoom.Span);
        }
        else
        {
            writer.WriteInt32(1);
            writer.WriteInt32(2);
        }

        writer.WriteUInt32(context.Plan.FindSingle(PptPageRole.NotesMaster)?.PersistId ?? 0);
        writer.WriteUInt32(context.Plan.FindSingle(PptPageRole.HandoutMaster)?.PersistId ?? 0);
        writer.WriteInt16((short)Math.Clamp(presentation.FirstSlideNumber, 0, 9999));
        writer.WriteUInt16(SlideSizeTypeTable.FromPreset(slides.Preset));
        writer.WriteByte(ToByte(context.Options.EmbedFonts || settings.EffectiveEmbedTrueTypeFonts));
        writer.WriteByte(ToByte(!settings.EffectiveShowSpecialPlaceholdersOnTitleSlide));
        writer.WriteByte(ToByte(settings.EffectiveRightToLeft));
        writer.WriteByte(ToByte(presentation.ViewPropertiesForReading.EffectiveShowComments));
        writer.EndAtom();
    }

    private static byte ToByte(bool value)
    {
        return value ? (byte)1 : (byte)0;
    }

    private static void WriteEnvironment(RecordWriter writer, PptWriteContext context)
    {
        writer.BeginContainer((ushort)RecordType.Environment);
        DocumentSettingsWriter.WriteKinsoku(writer, context.Presentation);
        context.Fonts.Write(writer, context.Options.EmbedFonts ? PptFontEmbedding.Select(context.Presentation, context.Services, context.Losses) : []);
        context.WriteEnvironmentText(writer);
        writer.EndContainer();
    }

    private static void WriteDrawingGroup(RecordWriter writer, PptWriteContext context, List<ReadOnlyMemory<byte>> preserved)
    {
        writer.BeginContainer((ushort)RecordType.DrawingGroup);
        writer.BeginContainer((ushort)RecordType.OfficeArtDggContainer);
        context.ShapeIds.Write(writer);
        context.Stage.WritePictures(writer);
        if (!WritePreserved(writer, preserved, RecordType.OfficeArtFOPT))
        {
            writer.BeginAtom((ushort)RecordType.OfficeArtFOPT, PropertiesVersion, (ushort)s_shapeDefaults.Length);
            foreach ((ushort id, uint value) in s_shapeDefaults)
            {
                writer.WriteUInt16(id);
                writer.WriteUInt32(value);
            }

            writer.EndAtom();
        }

        WritePreserved(writer, preserved, RecordType.OfficeArtTertiaryFOPT);
        WritePreserved(writer, preserved, RecordType.OfficeArtColorMRUContainer);
        if (!WritePreserved(writer, preserved, RecordType.OfficeArtSplitMenuColorContainer))
        {
            writer.BeginAtom((ushort)RecordType.OfficeArtSplitMenuColorContainer, instance: SplitMenuColorCount);
            foreach (uint color in s_splitMenuColors)
            {
                writer.WriteUInt32(color);
            }

            writer.EndAtom();
        }

        writer.EndContainer();
        writer.EndContainer();
    }

    private static void WriteList(RecordWriter writer, ushort instance, IEnumerable<PptPageEntry> pages)
    {
        bool any = false;
        foreach (PptPageEntry page in pages)
        {
            if (!any)
            {
                writer.BeginContainer((ushort)RecordType.SlideListWithText, instance);
                any = true;
            }

            // The text is in the shapes, so the atom counts no texts.
            writer.BeginAtom((ushort)RecordType.SlidePersistAtom);
            writer.WriteUInt32(page.PersistId);
            writer.WriteUInt32(instance == MasterList || (page.Role == PptPageRole.Slide && page.Page.Shapes.Shapes.Count == 0) ? 0 : HasOtherDataFlag);
            writer.WriteInt32(0);
            writer.WriteUInt32(page.RecordId);
            writer.WriteUInt32(0);
            writer.EndAtom();
        }

        if (any)
        {
            writer.EndContainer();
        }
    }

    private static void WriteInformation(RecordWriter writer, PptWriteContext context, List<ReadOnlyMemory<byte>> preserved)
    {
        Presentation presentation = context.Presentation;
        writer.BeginContainer((ushort)RecordType.List);
        context.Stage.WriteInformation(writer);
        DocumentSettingsWriter.WriteViews(writer, presentation.ViewPropertiesForReading);
        byte[] tag12 = ProgTagWriter.Capture(context.Scope.Diagnostics, data =>
        {
            if (context.Plan.WritesRoundTripRecords)
            {
                data.WriteAtom((ushort)RecordType.RoundTripDocFlags12Atom, [ToByte(presentation.Settings.EffectiveAutoCompressPictures)]);
            }
        });
        byte[] tag11 = ProgTagWriter.Capture(context.Scope.Diagnostics, data => WritePreserved(data, preserved, RecordType.SmartTagStore11Container));
        byte[] tag10 = ProgTagWriter.Capture(context.Scope.Diagnostics, data =>
        {
            context.Fonts.Write10(data);
            DocumentSettingsWriter.WriteDocumentFlags(data, presentation);
            DocumentSettingsWriter.WriteCommentAuthors(data, presentation);
            WritePreserved(data, preserved, RecordType.PhotoAlbumInfo10Atom);
            WritePreserved(data, preserved, RecordType.DocToolbarStates10Atom);
        });
        byte[] tag9 = ProgTagWriter.Capture(context.Scope.Diagnostics, data =>
        {
            DocumentSettingsWriter.WriteKinsoku9(data, presentation);
            context.Stage.WriteDocumentExtensions9(data);
            WritePreserved(data, preserved, RecordType.HtmlPublishInfo9);
            WritePreserved(data, preserved, RecordType.BroadcastDocInfo9);
            WritePreserved(data, preserved, RecordType.EnvelopeFlags9Atom);
            WritePreserved(data, preserved, RecordType.EnvelopeData9Atom);
        });
        byte[] original = DowngradedDocumentTag.Create(context);
        TagCollection? strings = presentation.ExistingCustomData?.Tags;
        bool hasForeign = preserved.Exists(static record => PreservedRecords.GetType(record.Span) == RecordType.ProgBinaryTag);
        if (strings is { Count: > 0 } || hasForeign || tag12.Length + tag11.Length + tag10.Length + tag9.Length + original.Length > 0)
        {
            writer.BeginContainer((ushort)RecordType.ProgTags);
            if (strings is not null)
            {
                ProgTagWriter.WriteStrings(writer, strings);
            }

            ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag12, tag12);
            ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag11, tag11);
            ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag10, tag10);
            ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag9, tag9);
            _ = WritePreserved(writer, preserved, RecordType.ProgBinaryTag);
            ProgTagWriter.WriteBinary(writer, DowngradedOoxmlTagWriter.TagName, original);
            writer.EndContainer();
        }

        writer.EndContainer();
    }

    private static List<ReadOnlyMemory<byte>> GetPreserved(Presentation presentation)
    {
        var result = new List<ReadOnlyMemory<byte>>();
        if (presentation.Settings.PreservedOrNull is { } preserved)
        {
            foreach (PreservedPayload payload in preserved)
            {
                // The information about a VBA project belongs to its storage, which is a persist object of its own.
                if (payload is { Format: PreservedFormat.Ppt, IsBinary: true } && payload.LocalName != DocumentContainerInfo.ServerZoomRecordName
                    && PreservedRecords.IsWholeRecord(payload.Data.Span) && PreservedRecords.GetType(payload.Data.Span) is var type
                    && type != RecordType.VbaInfoAtom && !RoundTripKeeper.IsKept(type))
                {
                    result.Add(payload.Data);
                }
            }
        }

        return result;
    }

    // Writes the records of a type and takes them off the list.
    private static bool WritePreserved(RecordWriter writer, List<ReadOnlyMemory<byte>> preserved, RecordType type)
    {
        bool any = false;
        for (int i = 0; i < preserved.Count;)
        {
            if (PreservedRecords.GetType(preserved[i].Span) != type)
            {
                i++;
                continue;
            }

            writer.WriteRecord(preserved[i].Span);
            preserved.RemoveAt(i);
            any = true;
        }

        return any;
    }
}
