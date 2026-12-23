// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>Maps the <c>NamedShowsContainer</c> to custom shows and the <c>SlideShowDocInfoAtom</c> to the settings of the slide show (FR-PPT-253, FR-PPT-254).</summary>
internal static class SlideShowSettingsMapper
{
    private const int AtomLength = 80;
    private const int RestartOffset = 4;
    private const int StartOffset = 8;
    private const int EndOffset = 10;
    private const int ShowNameOffset = 12;
    private const int FlagsOffset = 76;

    [Flags]
    private enum ShowFlags
    {
        AutoAdvance = 0x001,
        SkipBuilds = 0x002,
        SlideRange = 0x004,
        NamedShow = 0x008,
        Browse = 0x010,
        Kiosk = 0x020,
        SkipNarration = 0x040,
        Loop = 0x080,
        HideScrollBar = 0x100,
    }

    /// <summary>Adds the custom shows. The slides are in the presentation already, and actions that name a show are read later.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="document">The document container.</param>
    /// <param name="slides">The slides by the identifiers of the file.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="reporter">The reporter of the load.</param>
    internal static void AddShows(
        RecordReader reader, in RecordEntry document, IReadOnlyDictionary<uint, Slide> slides, Presentation presentation, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(slides);
        ArgumentNullException.ThrowIfNull(presentation);
        if (DrawingReader.Find(reader, document, RecordType.NamedShows) is not { } shows)
        {
            return;
        }

        foreach (RecordEntry show in reader.Children(shows))
        {
            if (show.Header.Type == (ushort)RecordType.NamedShow && show.Header.IsContainer)
            {
                AddShow(reader, show, slides, presentation, reporter);
            }
        }
    }

    /// <summary>Applies the settings of the slide show. Without the atom nothing is declared.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="document">The document container.</param>
    /// <param name="presentation">The presentation, which has its custom shows.</param>
    internal static void Apply(RecordReader reader, in RecordEntry document, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (!DocumentReports.TryFindAtom(reader, document, (ushort)RecordType.SlideShowDocInfoAtom, AtomLength, out _, out ReadOnlySequence<byte> body))
        {
            return;
        }

        Span<byte> atom = stackalloc byte[AtomLength];
        body.Slice(0, AtomLength).CopyTo(atom);
        var flags = (ShowFlags)BinaryPrimitives.ReadUInt16LittleEndian(atom[FlagsOffset..]);
        SlideShowSettings settings = presentation.SlideShow;
        settings.PenColor = ReadColor(atom);
        settings.Mode = flags.HasFlag(ShowFlags.Kiosk) ? SlideShowMode.Kiosk
            : flags.HasFlag(ShowFlags.Browse) ? SlideShowMode.Browsed
            : SlideShowMode.Presenter;

        // The largest value stands for the default of the application.
        int restart = BinaryPrimitives.ReadInt32LittleEndian(atom[RestartOffset..]);
        if (settings.Mode == SlideShowMode.Kiosk && restart is >= 0 and < int.MaxValue)
        {
            settings.KioskRestart = TimeSpan.FromMilliseconds(restart);
        }

        // What is the default of PPTX stays undeclared, except for the narration, which PowerPoint always states.
        settings.Loop = flags.HasFlag(ShowFlags.Loop) ? true : null;
        settings.ShowNarration = !flags.HasFlag(ShowFlags.SkipNarration) ? true : null;
        settings.ShowAnimation = flags.HasFlag(ShowFlags.SkipBuilds) ? false : null;
        settings.UseTimings = flags.HasFlag(ShowFlags.AutoAdvance) ? null : false;
        settings.ShowScrollbar = settings.Mode == SlideShowMode.Browsed && flags.HasFlag(ShowFlags.HideScrollBar) ? false : null;
        settings.Range = ReadRange(atom, flags, presentation);
    }

    private static SlideShowRange ReadRange(ReadOnlySpan<byte> atom, ShowFlags flags, Presentation presentation)
    {
        // A range of slides wins over a named show ([MS-PPT] 2.4.15.1).
        if (flags.HasFlag(ShowFlags.SlideRange))
        {
            int start = BinaryPrimitives.ReadInt16LittleEndian(atom[StartOffset..]);
            int end = BinaryPrimitives.ReadInt16LittleEndian(atom[EndOffset..]);
            return start >= 1 && end >= start ? SlideShowRange.FromSlides(start, end) : SlideShowRange.All;
        }

        if (!flags.HasFlag(ShowFlags.NamedShow))
        {
            return SlideShowRange.All;
        }

        string name = Encoding.Unicode.GetString(atom[ShowNameOffset..FlagsOffset]);
        int length = name.IndexOf('\0', StringComparison.Ordinal);
        return presentation.CustomShows.FindByName(length < 0 ? name : name[..length]) is { } show ? SlideShowRange.FromCustomShow(show) : SlideShowRange.All;
    }

    /// <summary>Reads a <c>ColorIndexStruct</c>.</summary>
    /// <param name="color">Its four bytes.</param>
    /// <returns>The color, or <see langword="null"/> for an index without a color.</returns>
    internal static ColorSpec? ReadColor(ReadOnlySpan<byte> color)
    {
        byte index = color[3];
        return index == ColorIndexStruct.SRgb ? ColorSpec.FromSrgb(color[0], color[1], color[2])
            : ColorSchemeMap.TryGetSchemeColor(index, out SchemeColor scheme) ? ColorSpec.FromScheme(scheme)
            : null;
    }

    private static void AddShow(
        RecordReader reader, in RecordEntry record, IReadOnlyDictionary<uint, Slide> slides, Presentation presentation, DiagnosticsReporter reporter)
    {
        string name = string.Empty;
        var shown = new List<Slide>();
        foreach (RecordEntry child in reader.Children(record))
        {
            if (child.Header.Type == CStringAtom.RecordTypeValue)
            {
                name = CStringAtom.Read(reader, child, out _).TrimEnd('\0');
            }
            else if (child.Header.Type == (ushort)RecordType.NamedShowSlidesAtom)
            {
                ReadOnlySequence<byte> ids = reader.Body(child);
                for (int offset = 0; offset + sizeof(uint) <= ids.Length; offset += sizeof(uint))
                {
                    if (slides.TryGetValue(DocumentReports.ReadUInt32(ids, offset), out Slide? slide))
                    {
                        shown.Add(slide);
                    }
                    else
                    {
                        DocumentReports.Report(reporter, DiagnosticDescriptors.InvalidPersistDirectoryEntryOrPersist, child.Offset, "slide of a custom show");
                    }
                }
            }
        }

        if (name.Length == 0 || presentation.CustomShows.FindByName(name) is not null)
        {
            DocumentReports.Report(reporter, DiagnosticDescriptors.UnexpectedRecordVersionInstanceOrDuplicate, record.Offset, "custom show without a name of its own");
            return;
        }

        _ = presentation.CustomShows.AddLoaded(name, null, shown);
    }
}
