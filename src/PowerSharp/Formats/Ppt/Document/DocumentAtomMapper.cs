// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// The values of a <c>DocumentAtom</c> ([MS-PPT] 2.4.2, <c>RT_DocumentAtom</c> 0x03E9, 40 bytes): the slide and notes size in master units
/// and the settings of the presentation (FR-PPT-040).
/// </summary>
/// <param name="SlideWidthUnits"><c>slideSize.x</c> in master units.</param>
/// <param name="SlideHeightUnits"><c>slideSize.y</c> in master units.</param>
/// <param name="NotesWidthUnits"><c>notesSize.x</c> in master units.</param>
/// <param name="NotesHeightUnits"><c>notesSize.y</c> in master units.</param>
/// <param name="ServerZoomNumerator"><c>serverZoom.numer</c>; kept as preserved data.</param>
/// <param name="ServerZoomDenominator"><c>serverZoom.denom</c>; kept as preserved data.</param>
/// <param name="NotesMasterPersistIdRef"><c>notesMasterPersistIdRef</c>: the persist identifier of the notes master, 0 for none.</param>
/// <param name="HandoutMasterPersistIdRef"><c>handoutMasterPersistIdRef</c>: the persist identifier of the handout master, 0 for none.</param>
/// <param name="FirstSlideNumber"><c>firstSlideNum</c>.</param>
/// <param name="SlideSizeType"><c>slideSizeType</c> as stored (table 5.2.1, see <see cref="SlideSizeTypeTable"/>).</param>
/// <param name="SaveWithFonts"><c>fSaveWithFonts</c>.</param>
/// <param name="OmitTitlePlace"><c>fOmitTitlePlace</c>.</param>
/// <param name="RightToLeft"><c>fRightToLeft</c>.</param>
/// <param name="ShowComments"><c>fShowComments</c>.</param>
internal sealed record DocumentAtomInfo(
    int SlideWidthUnits,
    int SlideHeightUnits,
    int NotesWidthUnits,
    int NotesHeightUnits,
    int ServerZoomNumerator,
    int ServerZoomDenominator,
    uint NotesMasterPersistIdRef,
    uint HandoutMasterPersistIdRef,
    short FirstSlideNumber,
    ushort SlideSizeType,
    bool SaveWithFonts,
    bool OmitTitlePlace,
    bool RightToLeft,
    bool ShowComments)
{
    /// <summary>Gets the slide size in EMU, converted by SR-PPT-001, with the preset of <see cref="SlideSizeType"/>.</summary>
    internal SlideSize SlideSize => new(
        MasterUnits.ToLength(SlideWidthUnits),
        MasterUnits.ToLength(SlideHeightUnits),
        SlideSizeTypeTable.ToPreset(SlideSizeType));

    /// <summary>Gets the notes size in EMU, converted by SR-PPT-001.</summary>
    internal Size2D NotesSize => new(MasterUnits.ToLength(NotesWidthUnits), MasterUnits.ToLength(NotesHeightUnits));

    /// <summary>Gets a value indicating whether the slide size is usable: both sides are positive.</summary>
    internal bool HasSlideSize => SlideWidthUnits > 0 && SlideHeightUnits > 0;

    /// <summary>Gets a value indicating whether the notes size is usable: both sides are positive.</summary>
    internal bool HasNotesSize => NotesWidthUnits > 0 && NotesHeightUnits > 0;

    /// <summary>Gets the 8 bytes of <c>serverZoom</c> (<c>numer</c>, <c>denom</c>) as the file stores them, for the preserved payload.</summary>
    /// <returns>The bytes.</returns>
    internal byte[] GetServerZoomBytes()
    {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, ServerZoomNumerator);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), ServerZoomDenominator);
        return bytes;
    }
}

/// <summary>
/// The table 5.2.1 of spec 22 with the forward and the reverse lookup (SR-PPT-020): <c>DocumentAtom.slideSizeType</c> to the slide-size
/// preset of the model and back. The binary values are those of <c>SlideSizeEnum</c> of [MS-PPT]: 0 screen, 1 letter paper, 2 A4 paper, 3 35 mm,
/// 4 overhead, 5 banner, 6 custom.
/// </summary>
internal static class SlideSizeTypeTable
{
    /// <summary>The binary value of <c>SST_Custom</c>.</summary>
    internal const ushort Custom = 6;

    /// <summary>Maps a stored slide-size type to the preset of the model; a value outside the table is <see cref="SlideSizePreset.Custom"/>.</summary>
    /// <param name="type">The stored value.</param>
    /// <returns>The preset.</returns>
    internal static SlideSizePreset ToPreset(ushort type)
    {
        return type switch
        {
            0 => SlideSizePreset.Screen4x3,
            1 => SlideSizePreset.Letter,
            2 => SlideSizePreset.A4,
            3 => SlideSizePreset.Slide35mm,
            4 => SlideSizePreset.Overhead,
            5 => SlideSizePreset.Banner,
            _ => SlideSizePreset.Custom,
        };
    }

    /// <summary>Maps a preset to the value to write; any preset the table has no row for is written as <c>SST_Custom</c> with the exact size.</summary>
    /// <param name="preset">The preset.</param>
    /// <returns>The binary value.</returns>
    internal static ushort FromPreset(SlideSizePreset preset)
    {
        return preset switch
        {
            SlideSizePreset.Screen4x3 => 0,
            SlideSizePreset.Letter => 1,
            SlideSizePreset.A4 => 2,
            SlideSizePreset.Slide35mm => 3,
            SlideSizePreset.Overhead => 4,
            SlideSizePreset.Banner => 5,
            _ => Custom,
        };
    }

    /// <summary>Gets a value indicating whether a stored value is one the table has a row for.</summary>
    /// <param name="type">The stored value.</param>
    /// <returns><see langword="true"/> for 0 to 6.</returns>
    internal static bool IsKnown(ushort type)
    {
        return type <= Custom;
    }
}

/// <summary>
/// Reads the <c>DocumentAtom</c> and maps it to the presentation (FR-PPT-040, FR-PPT-251, SR-PPT-001): slide and notes size, slide-size type,
/// first slide number, right-to-left, save-with-fonts, omit-title-place and show-comments.
/// </summary>
/// <remarks>
/// <para>
/// Lengths convert as EMU = round(units × 1587.5), ties away from zero (<see cref="MasterUnits"/>), so an odd number of master units is a half
/// EMU and rounds away from zero. A slide or notes size that is not positive in both sides is not used: the model keeps the size it has and PS2204
/// is reported. A <c>slideSizeType</c> outside table 5.2.1 maps to <c>custom</c> and is reported as PS2206.
/// </para>
/// <para>
/// A setting is declared in the model only when it differs from the schema default, so that a file that says what the default says does not
/// declare it: <c>rtl</c> only when right-to-left, <c>embedTrueTypeFonts</c> only when <c>fSaveWithFonts</c> is set,
/// <c>showSpecialPlsOnTitleSld</c> only as false when <c>fOmitTitlePlace</c> is set (FR-PPT-251: no headers and footers on the title slide) and
/// <c>showComments</c> only as false. The first slide number and both sizes are always assigned.
/// </para>
/// </remarks>
internal static class DocumentAtomMapper
{
    /// <summary>The <c>recType</c> of the atom.</summary>
    internal const ushort RecordTypeValue = 0x03E9;

    /// <summary>The size of the fields of the atom in bytes (<c>recLen</c> 0x28).</summary>
    internal const int FixedLength = 40;

    private const int SlideWidthOffset = 0;
    private const int SlideHeightOffset = 4;
    private const int NotesWidthOffset = 8;
    private const int NotesHeightOffset = 12;
    private const int ZoomNumeratorOffset = 16;
    private const int ZoomDenominatorOffset = 20;
    private const int NotesMasterOffset = 24;
    private const int HandoutMasterOffset = 28;
    private const int FirstSlideNumberOffset = 32;
    private const int SlideSizeTypeOffset = 34;
    private const int SaveWithFontsOffset = 36;
    private const int OmitTitlePlaceOffset = 37;
    private const int RightToLeftOffset = 38;
    private const int ShowCommentsOffset = 39;

    /// <summary>Reads a <c>DocumentAtom</c>.</summary>
    /// <param name="reader">The record reader the record came from.</param>
    /// <param name="record">The record, a child of the document container.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2204 and PS2206.</param>
    /// <param name="info">The values, or <see langword="null"/> when the atom is shorter than its fields (PS2204 was reported).</param>
    /// <returns><see langword="true"/> when the atom was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static bool TryRead(RecordReader reader, in RecordEntry record, DiagnosticsReporter reporter, out DocumentAtomInfo? info)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(reporter);
        info = null;
        if (!reader.TryGetBody(record, FixedLength, out ReadOnlySequence<byte> body))
        {
            return false;
        }

        _ = reader.CheckVersionAndInstance(record, 1, 0);
        Span<byte> data = stackalloc byte[FixedLength];
        body.Slice(0, FixedLength).CopyTo(data);
        info = new DocumentAtomInfo(
            BinaryPrimitives.ReadInt32LittleEndian(data[SlideWidthOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[SlideHeightOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[NotesWidthOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[NotesHeightOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[ZoomNumeratorOffset..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[ZoomDenominatorOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[NotesMasterOffset..]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[HandoutMasterOffset..]),
            BinaryPrimitives.ReadInt16LittleEndian(data[FirstSlideNumberOffset..]),
            BinaryPrimitives.ReadUInt16LittleEndian(data[SlideSizeTypeOffset..]),
            data[SaveWithFontsOffset] != 0,
            data[OmitTitlePlaceOffset] != 0,
            data[RightToLeftOffset] != 0,
            data[ShowCommentsOffset] != 0);

        if (!SlideSizeTypeTable.IsKnown(info.SlideSizeType))
        {
            Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "slideSizeType");
        }

        if (!info.HasSlideSize)
        {
            Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, record.Offset, "slideSize");
        }

        if (!info.HasNotesSize)
        {
            Report(reporter, DiagnosticDescriptors.RecordLengthExceedsItsParent, record.Offset, "notesSize");
        }

        return true;
    }

    /// <summary>Applies the values to the presentation (FR-PPT-040, FR-PPT-251).</summary>
    /// <param name="info">The values.</param>
    /// <param name="presentation">The presentation being loaded.</param>
    /// <exception cref="ArgumentNullException"><paramref name="info"/> or <paramref name="presentation"/> is <see langword="null"/>.</exception>
    internal static void Apply(DocumentAtomInfo info, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(presentation);
        if (info.HasSlideSize)
        {
            presentation.SlideSize = info.SlideSize;
        }

        if (info.HasNotesSize)
        {
            presentation.LoadNotesSize(info.NotesSize);
        }

        presentation.LoadFirstSlideNumber(info.FirstSlideNumber);
        PresentationSettings settings = presentation.Settings;
        if (info.RightToLeft)
        {
            settings.RightToLeft = true;
        }

        if (info.SaveWithFonts)
        {
            settings.EmbedTrueTypeFonts = true;
        }

        if (info.OmitTitlePlace)
        {
            settings.ShowSpecialPlaceholdersOnTitleSlide = false;
        }

        if (!info.ShowComments)
        {
            presentation.ViewProperties.ShowComments = false;
        }
    }

    private static void Report(DiagnosticsReporter reporter, DiagnosticDescriptor descriptor, long offset, string field)
    {
        if (!reporter.IsEnabled(descriptor))
        {
            return;
        }

        reporter.Report(
            descriptor,
            new DiagnosticLocation(PartName: PptStreamSet.PowerPointDocumentName, ByteOffset: offset),
            default,
            string.Create(CultureInfo.InvariantCulture, $"DocumentAtom.{field}@{offset}"));
    }
}
