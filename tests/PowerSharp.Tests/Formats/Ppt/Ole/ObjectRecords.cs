// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using PowerSharp.Tests.Formats.Ppt.Slides;
using PowerSharp.Tests.Formats.Ppt.Text;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Ole;

/// <summary>
/// The records of external objects ([MS-PPT] 2.10), written byte by byte, and slides whose only shape shows such an object. The shapes have a PNG
/// picture. Every storage is made here with the compound file writer; nothing in it can run.
/// </summary>
internal static class ObjectRecords
{
    internal const ushort PictureFrame = 75;
    internal const ushort HostControl = 201;

    private const ushort StorageType = 0x1011;
    private const uint SlideId = 256;

    internal static byte[] Poster { get; } = BlipRecords.PatternPng(0xF0F0F0F0_0F0F0F0F);

    /// <summary>An <c>ExObjListContainer</c> with its atom.</summary>
    internal static byte[] List(params byte[][] objects)
    {
        return PptRecords.Container(0x0409, 0, [PptRecords.Atom(0x040A, PptRecords.U32(100)), .. objects]);
    }

    /// <summary>An <c>ExOleObjAtom</c>.</summary>
    internal static byte[] ObjectAtom(uint id, uint persistId, uint aspect = 1, uint type = 0, uint subType = 0)
    {
        return PptRecords.Record(0x0FC3, 1, 0, PptRecords.U32(aspect, type, id, subType, persistId, 0));
    }

    /// <summary>An <c>ExOleEmbedContainer</c>.</summary>
    internal static byte[] Embed(uint id, uint persistId, string progId, uint aspect = 1, uint subType = 0, uint colorFollow = 0)
    {
        return PptRecords.Container(
            0x0FCC,
            0,
            PptRecords.Atom(0x0FCD, PptRecords.U32(colorFollow, 0)),
            ObjectAtom(id, persistId, aspect, 0, subType),
            PptRecords.CString(1, "Menu name"),
            PptRecords.CString(2, progId),
            PptRecords.CString(3, "Clipboard name"));
    }

    /// <summary>An <c>ExOleObjStg</c>, <c>ExControlStg</c> or <c>VbaProjectStg</c> as it is.</summary>
    internal static byte[] Stored(byte[] content)
    {
        return PptRecords.Atom(StorageType, content);
    }

    /// <summary>The same with its size and a ZLIB stream; the size can be stated wrong.</summary>
    internal static byte[] Compressed(byte[] content, uint? size = null)
    {
        return PptRecords.Atom(StorageType, [.. PptRecords.U32(size ?? (uint)content.Length), .. BlipRecords.Deflate(content)], 1);
    }

    /// <summary>A compound file.</summary>
    internal static byte[] Cfb(Guid classId, params (string Name, byte[] Content)[] streams)
    {
        using var file = CompoundFile.Create();
        file.Root.ClassId = classId;
        foreach ((string name, byte[] content) in streams)
        {
            file.Root.AddStream(name).SetContent(content);
        }

        return Save(file);
    }

    /// <summary>The bytes of a compound file.</summary>
    internal static byte[] Save(CompoundFile file)
    {
        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    /// <summary>The reference of a shape to an external object.</summary>
    internal static byte[] Reference(uint id)
    {
        return PptRecords.Atom(0x0BC1, PptRecords.U32(id));
    }

    /// <summary>The action of a click that plays the media of the shape.</summary>
    internal static byte[] MediaAction()
    {
        return PptRecords.Container(0x0FF2, 0, PptRecords.Atom(0x0FF3, new ByteWriter().U32(0, 0).U8(6, 0, 0, 0, 0xFF, 0, 0, 0).ToArray()));
    }

    /// <summary>Adds a slide with one shape that has the picture.</summary>
    internal static void AddSlide(PptDeck deck, ushort shapeType, uint flags, uint slideId, params byte[][] clientData)
    {
        byte[] shape = F.ShapeRecord(
            shapeType, 2050, 0xA00 | flags, [(0x4104, 1), (0xC380, F.Text("Thing"))], F.Anchor(100, 200, 700, 800), F.ClientData(clientData));
        deck.AddSlide(slideId, PptDeck.SlideAtom(7, PptDeck.MasterId, 7), null, PptDeck.Drawing(shape));
    }

    /// <summary>Makes a deck of one slide with one shape for an external object.</summary>
    internal static PptDeck Deck(ushort shapeType, uint flags, byte[] externalObject, params byte[][] clientData)
    {
        var deck = new PptDeck();
        AddPictures(deck);
        deck.DocumentRecords.Add(List(externalObject));
        AddSlide(deck, shapeType, flags, SlideId, clientData);
        return deck;
    }

    /// <summary>Adds the store with the picture that the shapes show.</summary>
    internal static void AddPictures(PptDeck deck)
    {
        byte[] store = PptRecords.Container(0xF001, 1, BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, Poster)));
        deck.DocumentRecords.Add(PptRecords.Container(0x040B, 0, PptRecords.Container(0xF000, 0, F.DrawingGroupAtom(), store)));
    }

    /// <summary>Opens a deck as far as the document container and gives it to a mapper.</summary>
    internal static T Open<T>(PptDeck deck, Func<PptReader, PersistObject, DocumentContainerInfo, DiagnosticsReporter, T> map)
    {
        using OperationScope scope = SyntheticPpt.Scope(out CollectingDiagnosticsSink _);
        var ppt = PptReader.Open(new MemoryStream(deck.ToFile(), false), null, new PptLoadOptions(), scope);
        Assert.AreEqual(
            PersistLookupStatus.Found,
            ppt.Store.TryGet(ppt.Directory.CurrentEdit.DocPersistIdRef, PersistObjectRecordKind.Document, out PersistObject document));
        return map(ppt, document, DocumentContainerReader.Read(document, scope.Diagnostics), scope.Diagnostics);
    }

    internal static byte[] ReadAll(Stream stream)
    {
        using (stream)
        {
            using var target = new MemoryStream();
            stream.CopyTo(target);
            return target.ToArray();
        }
    }
}
