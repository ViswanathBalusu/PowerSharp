// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes slides, notes pages, the notes master and the handout master (FR-PPT-317, FR-PPT-318).
/// </summary>
/// <remarks>
/// <para>
/// <b>Layout.</b> With round-trip records a slide names its content master, and its <c>SlideAtom</c> has the geometry of a blank slide without placeholder types, as PowerPoint 16.0
/// writes it. Without them the row of the layout table (section 5.2) says what the layout is, and the slide names the main master or the title master.
/// </para>
/// <para>
/// <b>Colors.</b> Every slide has its color scheme (measured); a flag says that it is the one of the master.
/// </para>
/// </remarks>
internal static class SlideWriter
{
    private const byte SlideAtomVersion = 2;
    private const byte NotesAtomVersion = 1;
    private const ushort SchemeInstance = 1;
    private const ushort NameInstance = 3;
    private const int ShowInfoLength = 16;
    private const int ShowInfoFlags = 10;
    private const byte ManualAdvance = 1;
    private const byte HiddenFlag = 4;

    /// <summary>Gives the row of the layout table for a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The row of its layout type, or the nearest one for a layout that the format does not have.</returns>
    internal static SlideLayoutRow GetLayoutRow(Slide slide)
    {
        ArgumentNullException.ThrowIfNull(slide);
        var types = new List<byte>();
        ShapeCollection? shapes = slide.Layout?.Shapes.Shapes;
        for (int i = 0; i < shapes?.Count; i++)
        {
            if (shapes[i].Placeholder is { } marker
                && marker.Type is not (PlaceholderType.DateTime or PlaceholderType.Footer or PlaceholderType.SlideNumber)
                && PlaceholderMap.TryGetPlacementId(marker.Type, marker.Orientation, PageKind.Slide, out byte placement))
            {
                types.Add(placement);
            }
        }

        return SlideLayoutMap.FindNearest(slide.Layout?.LayoutType ?? SlideLayoutType.Blank, types.ToArray());
    }

    /// <summary>Writes the <c>SlideContainer</c> of a slide.</summary>
    /// <param name="writer">The writer, at the start of the persist object.</param>
    /// <param name="page">The slide.</param>
    /// <param name="context">The save.</param>
    internal static void WriteSlide(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        var slide = (Slide)page.Page;
        bool isBlank = context.Plan.WritesRoundTripRecords;
        SlideLayoutRow? row = isBlank ? null : GetLayoutRow(slide);
        writer.BeginContainer((ushort)RecordType.Slide);
        WriteSlideAtom(
            writer,
            row?.Geometry ?? PptSlideGeometry.Blank,
            row?.Placeholders ?? [],
            context.GetMaster(page)?.RecordId ?? 0,
            context.Plan.Find(slide.Notes)?.RecordId ?? 0,
            GetFlags(page, slide.ShowMasterShapes));
        WriteShowInfo(writer, page, context, slide.Hidden);
        if (!isBlank)
        {
            DocumentSettingsWriter.WritePageHeadersFooters(writer, slide.HeaderFooter);
        }

        WriteContent(writer, page, context);
        if (isBlank)
        {
            RoundTripWriter.WriteOverrides(writer, slide, context);
        }

        if (isBlank && page.Master is { } master)
        {
            WriteNumber(writer, RecordType.RoundTripCompositeMasterId12Atom, (uint)master.MasterNumber);
        }

        context.Stage.WritePageRecords(writer, page);
        writer.EndContainer();
    }

    /// <summary>Writes the <c>NotesContainer</c> of a notes page or of the notes master, or the <c>HandoutContainer</c>.</summary>
    /// <param name="writer">The writer, at the start of the persist object.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal static void WriteNotes(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        bool isHandout = page.Role == PptPageRole.HandoutMaster;
        writer.BeginContainer((ushort)(isHandout ? RecordType.Handout : RecordType.Notes));
        if (page.Page is NotesSlide notes)
        {
            WriteNotesAtom(writer, context.Plan.Find(notes.Slide)?.RecordId ?? 0, GetFlags(page, notes.ShowMasterShapes));
        }
        else if (!isHandout)
        {
            WriteNotesAtom(writer, PptWritePlan.FirstMasterId, 2);
        }

        WriteContent(writer, page, context);
        if (context.Plan.WritesRoundTripRecords)
        {
            if (page.Page is NotesMaster master)
            {
                RoundTripWriter.WriteTheme(writer, master.ThemeForReading, master, context);
                RoundTripWriter.WriteColorMap(writer, master.ColorMapOrNull ?? new Themes.ColorMap(), master, context);
                RoundTripWriter.WriteHeaderFooterDefaults(writer, master.HeaderFooter);
                var styles = new MasterTextStyles();
                styles.Body.CopyFrom(master.NotesStyle, null);
                RoundTripWriter.WriteTextStyles(writer, RecordType.RoundTripNotesMasterTextStyles12Atom, styles, master, context);
            }
            else if (page.Page is NotesSlide)
            {
                RoundTripWriter.WriteOverrides(writer, page.Page, context);
            }
            else if (page.Page is HandoutMaster handout)
            {
                RoundTripWriter.WriteTheme(writer, handout.ThemeForReading, handout, context);
                RoundTripWriter.WriteColorMap(writer, handout.ColorMapOrNull ?? new Themes.ColorMap(), handout, context);
                RoundTripWriter.WriteHeaderFooterDefaults(writer, handout.HeaderFooter);
            }
        }

        context.Stage.WritePageRecords(writer, page);
        writer.EndContainer();
    }

    /// <summary>Writes a <c>SlideAtom</c>.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="geometry">The layout.</param>
    /// <param name="placeholders">The placeholder types of the layout, at most eight.</param>
    /// <param name="master">The identifier of the master, or 0.</param>
    /// <param name="notes">The identifier of the notes page, or 0.</param>
    /// <param name="flags">What the page takes from its master.</param>
    internal static void WriteSlideAtom(RecordWriter writer, PptSlideGeometry geometry, ReadOnlySpan<byte> placeholders, uint master, uint notes, ushort flags)
    {
        ArgumentNullException.ThrowIfNull(writer);
        Span<byte> types = stackalloc byte[8];
        types.Clear();
        placeholders.CopyTo(types);
        writer.BeginAtom((ushort)RecordType.SlideAtom, SlideAtomVersion);
        writer.WriteUInt32((uint)geometry);
        writer.Write(types);
        writer.WriteUInt32(master);
        writer.WriteUInt32(notes);
        writer.WriteUInt16(flags);
        writer.WriteUInt16(0);
        writer.EndAtom();
    }

    /// <summary>Writes the <c>SlideShowSlideInfoAtom</c> of a page that is hidden or has a transition.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    /// <param name="isHidden">Whether a slide show leaves the slide out.</param>
    internal static void WriteShowInfo(RecordWriter writer, PptPageEntry page, PptWriteContext context, bool isHidden = false)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(context);
        Span<byte> body = stackalloc byte[ShowInfoLength];
        body.Clear();
        body[ShowInfoFlags] = (byte)(ManualAdvance | (isHidden ? HiddenFlag : 0));
        if (context.Stage.FillShowInfo(body, page) || isHidden)
        {
            writer.WriteAtom((ushort)RecordType.SlideShowSlideInfoAtom, body);
        }
    }

    /// <summary>Writes the drawing, the color scheme, the name and the tags of a page.</summary>
    /// <param name="writer">The writer, in the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="context">The save.</param>
    internal static void WriteContent(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(context);
        WritePreserved(writer, page.Page);
        context.Stage.WriteDrawing(writer, page, context);
        PptColorScheme.Create(page.Page.GetEffectiveTheme()).Write(writer, SchemeInstance);

        // A main master and its theme often have the same name, which is behind the round-trip records.
        if (page.Page.Name is { Length: > 0 } name && !(page.Page is SlideMaster master && master.ThemeForReading.Name == name))
        {
            ProgTagWriter.WriteString(writer, NameInstance, name);
        }

        WriteTags(writer, page, context);
    }

    /// <summary>Writes an atom with one number.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="type">The type of the atom.</param>
    /// <param name="value">The number.</param>
    internal static void WriteNumber(RecordWriter writer, RecordType type, uint value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.BeginAtom((ushort)type);
        writer.WriteUInt32(value);
        writer.EndAtom();
    }

    private static void WriteTags(RecordWriter writer, PptPageEntry page, PptWriteContext context)
    {
        TagCollection? strings = page.Page.ExistingCustomData?.Tags;
        TextStyleLevels? styles = page.Role is PptPageRole.MainMaster or PptPageRole.ContentMaster ? context.GetStyles(page) : null;
        byte[] tag9 = styles is null ? [] : ProgTagWriter.Capture(context.Scope.Diagnostics, writer => TextMasterStyleWriter.WriteExtensions9(writer, styles));
        byte[] tag10 = ProgTagWriter.Capture(context.Scope.Diagnostics, writer =>
        {
            if (styles is not null)
            {
                TextMasterStyleWriter.WriteExtensions10(writer, styles);
            }

            if (page.Page is Slide slide)
            {
                DocumentSettingsWriter.WriteComments(writer, slide, context.Losses.IsOmitted(slide, "comment.threaded"));
            }

            if (context.Stage.HasPageExtensions(page))
            {
                context.Stage.WritePageExtensions(writer, page);
            }
        });
        if (strings is not { Count: > 0 } && tag9.Length == 0 && tag10.Length == 0)
        {
            return;
        }

        writer.BeginContainer((ushort)RecordType.ProgTags);
        if (strings is not null)
        {
            ProgTagWriter.WriteStrings(writer, strings);
        }

        ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag9, tag9);
        ProgTagWriter.WriteBinary(writer, ProgTagWriter.Tag10, tag10);
        writer.EndContainer();
    }

    // Records that no reader of the library knows stay with their page. The reader also keeps some that the writer builds from the model.
    private static void WritePreserved(RecordWriter writer, SlideBase page)
    {
        if (page.PreservedOrNull is not { } preserved)
        {
            return;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload is { Format: PreservedFormat.Ppt, IsBinary: true } && PreservedRecords.IsWholeRecord(payload.Data.Span)
                && PreservedRecords.GetType(payload.Data.Span) is var type
                && type is not (RecordType.SlideAtom or RecordType.NotesAtom or RecordType.SlideShowSlideInfoAtom) && !RoundTripKeeper.IsKept(type))
            {
                writer.WriteRecord(payload.Data.Span);
            }
        }
    }

    private static void WriteNotesAtom(RecordWriter writer, uint slide, ushort flags)
    {
        writer.BeginAtom((ushort)RecordType.NotesAtom, NotesAtomVersion);
        writer.WriteUInt32(slide);
        writer.WriteUInt16(flags);
        writer.WriteUInt16(0);
        writer.EndAtom();
    }

    // Bit 0: the shapes of the master show; bit 1: the color scheme is that of the master; bit 2: so is the background.
    private static ushort GetFlags(PptPageEntry page, bool showsMasterShapes)
    {
        SlideBase? master = page.Page switch
        {
            Slide slide => slide.Layout?.Master,
            _ => page.Page.HomePresentation.NotesMaster,
        };
        bool hasOwnColors = master is not null && !PptColorScheme.Create(page.Page.GetEffectiveTheme()).Equals(PptColorScheme.Create(master.GetEffectiveTheme()));
        return (ushort)((showsMasterShapes ? 1 : 0) | (hasOwnColors ? 0 : 2) | (page.Page.BackgroundOrNull is null ? 4 : 0));
    }
}
