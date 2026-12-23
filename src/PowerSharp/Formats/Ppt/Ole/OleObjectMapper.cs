// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>The kind of an OLE object as the file states it (<c>ExOleObjSubTypeEnum</c>, [MS-PPT] 2.13.10; FR-PPT-238).</summary>
internal enum PptOleObjectKind
{
    /// <summary>Another kind.</summary>
    Default = 0x00,

    /// <summary>Clip art.</summary>
    ClipArt = 0x01,

    /// <summary>A Word document.</summary>
    WordDocument = 0x02,

    /// <summary>An Excel worksheet.</summary>
    ExcelWorksheet = 0x03,

    /// <summary>A Microsoft Graph chart.</summary>
    Graph = 0x04,

    /// <summary>An organization chart.</summary>
    OrganizationChart = 0x05,

    /// <summary>An equation.</summary>
    Equation = 0x06,

    /// <summary>A WordArt object.</summary>
    WordArt = 0x07,

    /// <summary>A sound.</summary>
    Sound = 0x08,

    /// <summary>A Project document.</summary>
    Project = 0x0C,

    /// <summary>A Note-It object.</summary>
    NoteIt = 0x0D,

    /// <summary>An Excel chart.</summary>
    ExcelChart = 0x0E,

    /// <summary>A Media Player object.</summary>
    MediaPlayer = 0x0F,

    /// <summary>A WordPad document.</summary>
    WordPad = 0x10,

    /// <summary>A Visio drawing.</summary>
    Visio = 0x11,

    /// <summary>An OpenDocument text.</summary>
    OpenDocumentText = 0x12,

    /// <summary>An OpenDocument spreadsheet.</summary>
    OpenDocumentSpreadsheet = 0x13,

    /// <summary>An OpenDocument presentation.</summary>
    OpenDocumentPresentation = 0x14,
}

/// <summary>
/// Maps the embedded and linked OLE objects of the external object list to the sources and the settings of OLE frames (FR-PPT-234 to FR-PPT-236,
/// FR-PPT-238, FR-PPT-240). Objects of MS Graph, Excel charts and equations stay OLE objects. The storage of an embedded object is only read when
/// somebody asks for its data; the one of a link is read for the path.
/// </summary>
/// <param name="reader">The reader of the document container.</param>
/// <param name="objects">The external objects.</param>
/// <param name="store">The persist object store.</param>
/// <param name="presentation">The presentation.</param>
/// <param name="limits">The limits of the load.</param>
/// <param name="reporter">The reporter of the load.</param>
internal sealed class OleObjectMapper(
    RecordReader reader, ExternalObjectIndex objects, PersistObjectStore store, Presentation presentation, PptLimits limits, DiagnosticsReporter reporter)
{
    /// <summary>The <c>recInstance</c> of the <c>MenuNameAtom</c>.</summary>
    internal const ushort MenuNameInstance = 1;

    /// <summary>The <c>recInstance</c> of the <c>ProgIDAtom</c>.</summary>
    internal const ushort ProgIdInstance = 2;

    /// <summary>The <c>recInstance</c> of the <c>ClipboardNameAtom</c>.</summary>
    internal const ushort ClipboardNameInstance = 3;

    private const uint IconAspect = 4;
    private const uint UpdateAlways = 1;
    private const int ColorFollowLength = 4;
    private const int LinkAtomLength = 8;
    private const int SubTypeOffset = RecordHeader.Size + 12;

    /// <summary>Reads a string of an external object.</summary>
    /// <param name="reader">The reader of the document container.</param>
    /// <param name="container">The container of the object.</param>
    /// <param name="instance">The <c>recInstance</c> of the string.</param>
    /// <returns>The string, or <see langword="null"/>.</returns>
    internal static string? ReadString(RecordReader reader, in RecordEntry container, ushort instance)
    {
        ArgumentNullException.ThrowIfNull(reader);
        foreach (RecordEntry child in reader.Children(container))
        {
            if (child.Header.Type == CStringAtom.RecordTypeValue && child.Header.Instance == instance)
            {
                string text = CStringAtom.Read(reader, child, out _).TrimEnd('\0');
                return text.Length == 0 ? null : text;
            }
        }

        return null;
    }

    /// <summary>Gets the kind that the file stated for an OLE object, a hint for views and conversions (FR-PPT-238).</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The kind; <see langword="null"/> for an object that was not read from a <c>.ppt</c> file, whose data was replaced since, or whose kind is not one of the enumeration.</returns>
    internal static PptOleObjectKind? GetKind(OleObjectFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.IsSourceReplaced || frame.PreservedOrNull is not { } preserved)
        {
            return null;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload.IsBinary && payload.Data.Length >= SubTypeOffset + sizeof(uint)
                && BinaryPrimitives.ReadUInt16LittleEndian(payload.Data.Span[sizeof(ushort)..]) == (ushort)RecordType.ExternalOleObjectAtom)
            {
                var kind = (PptOleObjectKind)BinaryPrimitives.ReadUInt32LittleEndian(payload.Data.Span[SubTypeOffset..]);
                return Enum.IsDefined(kind) ? kind : null;
            }
        }

        return null;
    }

    /// <summary>Creates the frame of an OLE shape with everything the external object says; the preview comes from the shape.</summary>
    /// <param name="exObjId">The identifier of the object, or <see langword="null"/> when the shape names none.</param>
    /// <param name="preview">The picture of the shape, or <see langword="null"/>.</param>
    /// <returns>The frame; one without data when the object does not exist, which is reported with PS2203.</returns>
    internal OleObjectFrame Create(uint? exObjId, PictureFill? preview)
    {
        if (exObjId is not { } id || !objects.TryGet(id, out ExternalObjectEntry? entry)
            || entry.Kind is not (ExternalObjectKind.OleEmbed or ExternalObjectKind.OleLink or ExternalObjectKind.Control))
        {
            return CreateEmpty(presentation, preview);
        }

        string? progId = ReadString(reader, entry.Record, ProgIdInstance);
        string? name = ReadString(reader, entry.Record, MenuNameInstance);
        OleObjectSource source = (entry.Kind == ExternalObjectKind.OleLink ? GetLink(entry) : null) ?? (OleObjectSource)GetData(entry, progId, name);
        var frame = new OleObjectFrame(source)
        {
            ProgId = progId,
            ObjectName = name,
            DisplayAsIcon = entry.Ole?.DrawAspect == IconAspect,
            FollowColorScheme = GetColorScheme(entry),
        };

        // The names of the model go before the preview, which would count as out of date otherwise.
        frame.SetImported(source, preview ?? ReadMetafile(entry.Record));
        foreach (RecordEntry child in reader.Children(entry.Record))
        {
            // What the frame has no property for: the kind, the name of the class and the picture of the icon.
            if (child.Header.Type is (ushort)RecordType.ExternalOleObjectAtom or (ushort)RecordType.MetaFile
                || (child.Header.Type == CStringAtom.RecordTypeValue && child.Header.Instance == ClipboardNameInstance))
            {
                PreservedRecords.Add(frame, reader, child);
            }
        }

        return frame;
    }

    /// <summary>Creates a frame without data.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="preview">The picture of the shape, or <see langword="null"/>.</param>
    /// <returns>The frame.</returns>
    internal static OleObjectFrame CreateEmpty(Presentation presentation, PictureFill? preview)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        var data = new EmbeddedOle(new OleEmbeddedData(() => presentation.Blobs.Add([]), static () => OleDataKind.Unknown) { Home = presentation });
        var frame = new OleObjectFrame(data);
        frame.SetImported(data, preview);
        return frame;
    }

    private EmbeddedOle GetData(ExternalObjectEntry entry, string? progId, string? name)
    {
        var storage = ExOleObjStg.Find(store, entry.Ole?.PersistIdRef ?? 0, limits, reporter);
        var data = new Lazy<Primitives.Blobs.BlobId>(() => storage?.Register(presentation.Blobs) ?? presentation.Blobs.Add([]));
        return new EmbeddedOle(new OleEmbeddedData(() => data.Value, () =>
        {
            using Stream content = presentation.Blobs.Get(data.Value).OpenRead();
            return OleObjectReader.DetectKind(content);
        })
        {
            ProgId = progId,
            ObjectName = name,
            Home = presentation,
        });
    }

    // The path of a link is in the storage only. Without a readable one the storage stays the data of the object, so that nothing is lost.
    private LinkedOle? GetLink(ExternalObjectEntry entry)
    {
        if (ExOleObjStg.Find(store, entry.Ole?.PersistIdRef ?? 0, limits, reporter) is not { } storage || !storage.TryGetBytes(out byte[]? bytes))
        {
            return null;
        }

        string? path;
        try
        {
            using var scope = new OperationScope(PowerSharp.Primitives.Limits.ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var content = new MemoryStream(bytes, writable: false);
            using var file = CompoundFile.Open(content, scope);
            if (file.Root.GetStream(OleLinkMoniker.StreamName) is not { } stream || stream.Length > limits.MaxDecompressedBlobBytes || stream.Length > int.MaxValue)
            {
                return null;
            }

            byte[] moniker = new byte[stream.Length];
            using Stream source = stream.OpenRead();
            source.ReadExactly(moniker);
            path = OleLinkMoniker.Read(moniker);
        }
        catch (Exception exception) when (exception is PowerSharpException or EndOfStreamException)
        {
            return null;
        }

        bool isAutomatic = DocumentReports.TryFindAtom(
            reader, entry.Record, (ushort)RecordType.ExternalOleLinkAtom, LinkAtomLength, out _, out ReadOnlySequence<byte> body)
            && DocumentReports.ReadUInt32(body, 4) == UpdateAlways;
        return path is not null && Uri.TryCreate(path, UriKind.RelativeOrAbsolute, out Uri? target) ? new LinkedOle(target, isAutomatic) : null;
    }

    private OleColorScheme GetColorScheme(ExternalObjectEntry entry)
    {
        return DocumentReports.TryFindAtom(
            reader, entry.Record, (ushort)RecordType.ExternalOleEmbedAtom, ColorFollowLength, out _, out ReadOnlySequence<byte> body)
            ? DocumentReports.ReadUInt32(body, 0) switch
            {
                1 => OleColorScheme.Full,
                2 => OleColorScheme.TextAndBackground,
                _ => OleColorScheme.None,
            }
            : OleColorScheme.None;
    }

    // A MetafileBlob: the mapping mode, the size in 0.01 mm and a WMF without a header that states its size.
    private PictureFill? ReadMetafile(in RecordEntry container)
    {
        const int Head = 6;
        const int EmuPerUnit = 360;
        if (DrawingReader.Find(reader, container, RecordType.MetaFile) is not { } record || record.BodyLength <= Head)
        {
            return null;
        }

        byte[] body = reader.Body(record).ToArray();
        int width = BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(2));
        int height = BinaryPrimitives.ReadInt16LittleEndian(body.AsSpan(4));
        byte[] header = new MetafileHeader(0, 0, 0, width, height, width * EmuPerUnit, height * EmuPerUnit, 0, MetafileCompression.None).CreatePlaceableHeader();
        try
        {
            return new PictureFill(new Blip(presentation.Images.Add((byte[])[.. header, .. body.AsSpan(Head)]).Reference), null, new StretchMode(null));
        }
        catch (Exception exception) when (exception is PowerSharpException or ArgumentException)
        {
            // No metafile: the object shows nothing, and the record is kept.
            return null;
        }
    }
}
