// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>
/// Maps the view records of the document information list to the view properties, and the flags for private information and embedded fonts to the settings
/// (FR-PPT-025, FR-PPT-262, FR-PPT-263). What is the default of PPTX stays undeclared, as in the files that PowerPoint converts.
/// </summary>
internal static class ViewSettingsMapper
{
    private const int NormalAtomLength = 20;
    private const int ViewInfoLength = 52;
    private const int SlideViewAtomLength = 3;
    private const int GuideLength = 8;
    private const int GridLength = 8;
    private const int OriginOffset = 40;
    private const int VariableScaleOffset = 48;
    private const int DraftOffset = 49;
    private const ushort NotesInstance = 1;

    /// <summary>Applies the settings.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="info">The document information list.</param>
    /// <param name="lastView">The view in which the file was saved.</param>
    /// <param name="presentation">The presentation.</param>
    internal static void Apply(RecordReader reader, DocInfoList info, ViewType lastView, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(presentation);
        ViewProperties views = presentation.ViewProperties;
        views.LastView = lastView;
        foreach (DocumentViewRecord view in info.Views)
        {
            switch (view.Kind)
            {
                case DocumentViewKind.NormalViewSet:
                    views.Normal ??= ReadNormal(reader, view.Record);
                    break;
                case DocumentViewKind.Slide when view.Record.Header.Instance == NotesInstance:
                    views.Notes ??= ReadSlideView(reader, view.Record);
                    break;
                case DocumentViewKind.Slide:
                    views.Slide ??= ReadSlideView(reader, view.Record);
                    break;
                case DocumentViewKind.Outline when ReadInfo(reader, view.Record) is { } outline:
                    views.Outline ??= Scale(new OutlineViewProperties(), outline);
                    break;
                case DocumentViewKind.Sorter when ReadInfo(reader, view.Record) is { } sorter:
                    views.Sorter ??= Scale(new SorterViewProperties { ShowFormatting = sorter[DraftOffset] != 0 ? false : null }, sorter);
                    break;
                case DocumentViewKind.NotesTextView when ReadInfo(reader, view.Record) is { } notes:
                    views.NotesText ??= Scale(new NotesTextViewProperties(), notes);
                    break;
                default:
                    break;
            }
        }

        foreach (RecordEntry record in ProgTagMapper.ReadExtension(reader, info, ProgTagMapper.Tag10))
        {
            switch (record.Header.Type)
            {
                case (ushort)RecordType.GridSpacing10Atom when reader.TryGetBody(record, GridLength, out ReadOnlySequence<byte> grid):
                    views.GridSpacing = ReadGrid(grid) ?? views.GridSpacing;
                    break;
                case (ushort)RecordType.FilterPrivacyFlags10Atom when IsSet(reader, record):
                    presentation.Settings.RemovePersonalInfoOnSave = true;
                    break;
                case (ushort)RecordType.FontEmbedFlags10Atom when IsSet(reader, record):
                    presentation.Settings.SaveSubsetFonts = true;
                    break;
                default:
                    break;
            }
        }
    }

    // fRemovePII and fSubset are the first bits of their atoms.
    private static bool IsSet(RecordReader reader, in RecordEntry record)
    {
        return reader.TryGetBody(record, sizeof(uint), out ReadOnlySequence<byte> body) && (DocumentReports.ReadUInt32(body, 0) & 1) != 0;
    }

    // The unit is 1/1024 of a master unit, of which an inch has 576.
    private static Size2D? ReadGrid(in ReadOnlySequence<byte> body)
    {
        const long PerInch = 576 * 1024;
        int x = (int)DocumentReports.ReadUInt32(body, 0);
        int y = (int)DocumentReports.ReadUInt32(body, 4);
        return x > 0 && y > 0 ? new Size2D(new Length(x * Length.EmuPerInch / PerInch), new Length(y * Length.EmuPerInch / PerInch)) : null;
    }

    private static NormalViewProperties? ReadNormal(RecordReader reader, in RecordEntry container)
    {
        if (!DocumentReports.TryFindAtom(
            reader, container, (ushort)RecordType.NormalViewSetInfo9Atom, NormalAtomLength, out _, out ReadOnlySequence<byte> body))
        {
            return null;
        }

        Span<byte> atom = stackalloc byte[NormalAtomLength];
        body.Slice(0, NormalAtomLength).CopyTo(atom);
        return new NormalViewProperties
        {
            RestoredLeft = ReadPortion(atom),
            RestoredTop = ReadPortion(atom[8..]),
            VerticalBarState = ReadState(atom[16]),
            HorizontalBarState = ReadState(atom[17]),
            PreferSingleView = atom[18] != 0 ? true : null,
            SnapVerticalSplitter = (atom[19] & 2) != 0 ? true : null,
        };
    }

    // PowerPoint 16.0 writes the numerator of a portion with a minus.
    private static RestoredRegion? ReadPortion(ReadOnlySpan<byte> ratio)
    {
        double numerator = BinaryPrimitives.ReadInt32LittleEndian(ratio);
        double denominator = BinaryPrimitives.ReadInt32LittleEndian(ratio[4..]);
        double portion = Math.Abs(numerator / denominator);
        return portion is >= 0 and <= 1 ? new RestoredRegion(new Ratio((int)Math.Round(portion * 100_000))) : null;
    }

    private static SplitterBarState? ReadState(byte state)
    {
        return state switch
        {
            0 => SplitterBarState.Minimized,
            2 => SplitterBarState.Maximized,
            _ => null,
        };
    }

    private static CommonSlideViewProperties? ReadSlideView(RecordReader reader, in RecordEntry container)
    {
        var view = new CommonSlideViewProperties();
        if (ReadInfo(reader, container) is { } info)
        {
            _ = Scale(view, info);
            view.VariableScale = info[VariableScaleOffset] != 0 ? true : null;
        }

        if (DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.SlideViewInfoAtom, SlideViewAtomLength, out _, out ReadOnlySequence<byte> body))
        {
            Span<byte> snap = stackalloc byte[SlideViewAtomLength];
            body.Slice(0, SlideViewAtomLength).CopyTo(snap);
            view.SnapToGrid = snap[1] != 0 ? null : false;
            view.SnapToObjects = snap[2] != 0 ? true : null;
        }

        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == (ushort)RecordType.GuideAtom && reader.TryGetBody(child, GuideLength, out ReadOnlySequence<byte> guide))
            {
                _ = view.Guides.AddLoaded(
                    DocumentReports.ReadUInt32(guide, 0) == 0 ? DrawingGuideOrientation.Horizontal : DrawingGuideOrientation.Vertical,
                    MasterUnits.ToLength((int)DocumentReports.ReadUInt32(guide, 4)),
                    color: null,
                    id: null,
                    name: null,
                    userDrawn: false);
            }
        }

        return view;
    }

    private static byte[]? ReadInfo(RecordReader reader, in RecordEntry container)
    {
        return DocumentReports.TryFindAtom(reader, container, (ushort)RecordType.ViewInfoAtom, ViewInfoLength, out _, out ReadOnlySequence<byte> body)
            ? body.Slice(0, ViewInfoLength).ToArray()
            : null;
    }

    private static T Scale<T>(T view, byte[] info)
        where T : CommonViewProperties
    {
        view.ScaleX = new Rational(Read(info, 0), Read(info, 4));
        view.ScaleY = new Rational(Read(info, 8), Read(info, 12));

        // The origin has the units of the view, and PPTX the same number.
        view.Origin = new Point2D(new Length(Read(info, OriginOffset)), new Length(Read(info, OriginOffset + 4)));
        return view;
    }

    private static int Read(byte[] info, int offset)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(info.AsSpan(offset));
    }
}
