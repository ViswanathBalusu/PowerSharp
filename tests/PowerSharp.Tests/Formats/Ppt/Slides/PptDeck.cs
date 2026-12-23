// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.Slides;

/// <summary>
/// Writes a small PowerPoint 97-2003 file record by record, as [MS-PPT] lays it out, and loads it through the public entry point. One main master with a
/// title and a body is there from the start.
/// </summary>
internal sealed class PptDeck
{
    internal const uint MasterId = 0x80000000;
    internal const byte MasterTitle = 1;
    internal const byte MasterBody = 2;
    internal const byte CenterTitle = 3;
    internal const byte SubTitle = 4;
    internal const byte SlideCenterTitle = 0x0F;
    internal const byte SlideSubTitle = 0x10;
    internal const byte MasterDate = 7;
    internal const byte MasterSlideNumber = 8;
    internal const byte MasterFooter = 9;
    internal const byte NotesSlideImage = 0x0B;
    internal const byte NotesBody = 0x0C;
    internal const byte Title = 0x0D;
    internal const byte Body = 0x0E;

    private readonly List<(uint Id, byte[] Record)> _objects = [];
    private readonly List<byte[]> _masterList = [];
    private readonly List<byte[]> _slideList = [];
    private readonly List<byte[]> _notesList = [];
    private readonly List<byte[]> _documentRecords = [];
    private uint _nextPersistId = 2;
    private uint _notesMaster;
    private uint _handoutMaster;

    internal PptDeck(params byte[][] masterExtras)
    {
        AddMaster(
            MasterId,
            [
                Scheme(0x101010, 0x202020, 0x303030, 0x404040, 0x505050, 0x606060, 0x707070, 0x808080),
                Drawing(
                    Shape(1025, 288, 173, 5472, 893, MasterTitle, 0, 0, [PptText.Header(0), PptText.Bytes("Title style")]),
                    Shape(1026, 288, 1008, 5472, 3859, MasterBody, 1, 0, [PptText.Header(1), PptText.Bytes("Body style")]),
                    Shape(1027, 288, 3934, 1632, 4234, MasterDate, 2, 2, [PptText.Header(4), PptText.Bytes("*"), GenericDate(0)]),
                    Shape(1028, 1968, 3934, 3792, 4234, MasterFooter, 3, 2, [PptText.Header(4), PptText.Bytes("*"), Meta(0x0FFA, 0)]),
                    Shape(1029, 4128, 3934, 5472, 4234, MasterSlideNumber, 4, 2, [PptText.Header(4), PptText.Bytes("*"), Meta(0x0FD8, 0)])),
                .. masterExtras,
            ]);
    }

    internal bool OmitTitlePlace { get; set; }

    internal List<byte[]> DocumentRecords => _documentRecords;

    internal CollectingDiagnosticsSink Sink { get; } = new();

    internal string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

    internal static byte[] SlideAtom(uint geometry, uint masterId, int flags, params byte[] placeholders)
    {
        byte[] types = new byte[8];
        placeholders.CopyTo(types, 0);
        return PptRecords.Record(
            0x03EF, 2, 0, new ByteWriter().U32(geometry).U8([.. types.Select(static t => (int)t)]).U32(masterId, 0).U16(flags, 0).ToArray());
    }

    internal static byte[] Scheme(params int[] colors)
    {
        var writer = new ByteWriter();
        foreach (int color in colors)
        {
            _ = writer.U8(color >> 16, color >> 8, color, 0);
        }

        return PptRecords.Atom(0x07F0, writer.ToArray(), 1);
    }

    internal static byte[] Meta(ushort type, uint position)
    {
        return PptRecords.Atom(type, PptRecords.U32(position));
    }

    internal static byte[] GenericDate(uint position)
    {
        return Meta(0x0FF8, position);
    }

    internal static byte[] Drawing(params byte[][] shapes)
    {
        byte[] root = PptRecords.Container(0xF004, 0, PptRecords.Record(0xF009, 1, 0, new byte[16]), PptRecords.Record(0xF00A, 2, 0, PptRecords.U32(1024, 5)));
        // The background shape lies beside the group of the shapes, not in it.
        byte[][] backgrounds = [.. shapes.Where(IsBackground)];
        byte[] group = PptRecords.Container(0xF003, 0, [root, .. shapes.Where(static s => !IsBackground(s))]);
        return PptRecords.Container(0x040C, 0, PptRecords.Container(0xF002, 0, [group, .. backgrounds]));
    }

    internal static byte[] Shape(
        uint id, int left, int top, int right, int bottom, byte placement = 0, int position = -1, int size = 0, byte[][]? text = null, byte[]? clientData = null)
    {
        byte[] marker = placement == 0
            ? []
            : PptRecords.Atom(0x0BC3, new ByteWriter().U32((uint)position).U8(placement, size, 0, 0).ToArray());
        List<byte[]> children =
        [
            PptRecords.Record(0xF00A, 2, 1, PptRecords.U32(id, 0xA00)),
            PptRecords.Atom(0xF010, new ByteWriter().U16(top, left, right, bottom).ToArray()),
            PptRecords.Container(0xF011, 0, marker, clientData ?? []),
        ];
        if (text is not null)
        {
            children.Add(PptRecords.Container(PptText.TextboxType, 0, text));
        }

        return PptRecords.Container(0xF004, 0, [.. children]);
    }

    // The flags of the OfficeArtFSP, the first record of the container: fBackground is bit 10.
    private static bool IsBackground(byte[] shape)
    {
        return (BinaryPrimitives.ReadUInt32LittleEndian(System.MemoryExtensions.AsSpan(shape, 8 + 8 + 4)) & 0x400) != 0;
    }

    internal static byte[] Background(uint id)
    {
        // OfficeArtFOPT with fillColor and the fill booleans (fUsefFilled, fFilled).
        byte[] properties = PptRecords.Record(0xF00B, 3, 2, new ByteWriter().U16(0x0181).U32(0x0000FF).U16(0x01BF).U32(0x00100010).ToArray());
        return PptRecords.Container(0xF004, 0, PptRecords.Record(0xF00A, 2, 1, PptRecords.U32(id, 0xC00)), properties);
    }

    internal static byte[] HeadersFooters(ushort instance, int format, int flags, string? date = null, string? header = null, string? footer = null)
    {
        List<byte[]> children = [PptRecords.Atom(0x0FDA, new ByteWriter().U16(format, flags).ToArray())];
        if (date is not null)
        {
            children.Add(PptRecords.CString(0, date));
        }

        if (header is not null)
        {
            children.Add(PptRecords.CString(1, header));
        }

        if (footer is not null)
        {
            children.Add(PptRecords.CString(2, footer));
        }

        return PptRecords.Container(0x0FD9, instance, [.. children]);
    }

    internal void AddMaster(uint masterId, params byte[][] children)
    {
        uint persist = AddObject(PptRecords.Container(PptRecords.MainMasterType, 0, [SlideAtom(1, 0, 7, MasterTitle, MasterBody, 0x0A, 7, 9, 8), .. children]));
        _masterList.Add(Persist(persist, 0, masterId));
    }

    internal void AddTitleMaster(uint masterId, params byte[][] children)
    {
        _masterList.Add(Persist(AddObject(PptRecords.Container(PptRecords.SlideType, 0, children)), 0, masterId));
    }

    internal void AddSlide(uint slideId, byte[] atom, byte[][]? outline = null, params byte[][] children)
    {
        uint persist = AddObject(PptRecords.Container(PptRecords.SlideType, 0, [atom, .. children]));
        _slideList.Add(Persist(persist, outline?.Count(static r => BinaryPrimitives.ReadUInt16LittleEndian(System.MemoryExtensions.AsSpan(r, 2)) == 0x0F9F) ?? 0, slideId));
        _slideList.AddRange(outline ?? []);
    }

    internal void AddNotes(uint notesId, uint slideId, int flags, params byte[][] children)
    {
        byte[] atom = PptRecords.Record(PptRecords.NotesAtomType, 1, 0, new ByteWriter().U32(slideId).U16(flags, 0).ToArray());
        _notesList.Add(Persist(AddObject(PptRecords.Container(PptRecords.NotesType, 0, [atom, .. children])), 0, notesId));
    }

    internal void SetNotesMaster(params byte[][] children)
    {
        byte[] atom = PptRecords.Record(PptRecords.NotesAtomType, 1, 0, new ByteWriter().U32(0).U16(0, 0).ToArray());
        _notesMaster = AddObject(PptRecords.Container(PptRecords.NotesType, 0, [atom, .. children]));
    }

    internal void SetHandoutMaster(params byte[][] children)
    {
        _handoutMaster = AddObject(PptRecords.Container(0x0FC9, 0, children));
    }

    internal byte[] ToFile()
    {
        byte[] atom = PptRecords.Record(
            0x03E9,
            1,
            0,
            new ByteWriter().U32(5760, 4320, 4320, 5760, 1, 2, _notesMaster, _handoutMaster).U16(1, 0).U8(0, OmitTitlePlace ? 1 : 0, 0, 1).ToArray());
        byte[] document = PptRecords.Container(
            PptRecords.DocumentType,
            0,
            [
                atom,
                .. _documentRecords,
                PptRecords.Container(0x0FF0, 1, [.. _masterList]),
                .. _slideList.Count == 0 ? [] : new[] { PptRecords.Container(0x0FF0, 0, [.. _slideList]) },
                .. _notesList.Count == 0 ? [] : new[] { PptRecords.Container(0x0FF0, 2, [.. _notesList]) },
            ]);
        byte[] stream = new PptDocumentFile(document, [.. _objects]).Stream;
        return SyntheticPpt.Cfb(stream, SyntheticPpt.CurrentUser(stream.Length - 36));
    }

    internal Presentation Load(LoadOptions? options = null)
    {
        return Presentation.Load(
            ToFile(), (options ?? new LoadOptions()) with { Format = DocumentFormat.Ppt, Diagnostics = new DiagnosticsOptions { Sink = Sink } });
    }

    private static byte[] Persist(uint persistId, int texts, uint id)
    {
        return PptRecords.Atom(PptRecords.SlidePersistAtomType, PptRecords.U32(persistId, 4, (uint)texts, id, 0));
    }

    /// <summary>Adds a persist object that a record of the document names, such as a storage.</summary>
    /// <param name="record">The record.</param>
    /// <returns>The persist identifier.</returns>
    internal uint AddObject(byte[] record)
    {
        uint id = _nextPersistId++;
        _objects.Add((id, record));
        return id;
    }
}
