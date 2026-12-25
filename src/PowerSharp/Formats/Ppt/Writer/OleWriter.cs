// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PowerSharp.Formats.Ppt.Ole;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// Writes OLE objects, controls and the VBA project: their containers in the list of external objects and their storages, which are persist objects of their own ([MS-PPT] 2.10.24 to 2.10.36,
/// FR-PPT-330, FR-PPT-331, FR-PPT-334). It is the inverse of <see cref="OleObjectMapper"/> and <see cref="ControlMapper"/>. Nothing of an object is opened or run.
/// </summary>
/// <remarks>
/// <para>
/// <b>Storages.</b> A compound file is written as it is. An OOXML package is put into the stream <c>Package</c> of a new compound file with the class of its application and a <c>\1CompObj</c>
/// stream, as PowerPoint 16.0 does (measured); one of an unknown application becomes a <c>Package</c> object with the file inside. A link gets a storage with a <c>\1Ole</c> stream that has
/// the moniker of its source.
/// </para>
/// <para>
/// <b>What has no form:</b> an object without data or with data that is neither, and a control that keeps its properties in a property bag. The caller writes their picture.
/// </para>
/// </remarks>
/// <param name="presentation">The presentation.</param>
/// <param name="objects">Gives the identifiers.</param>
/// <param name="options">The options of the save.</param>
/// <param name="scope">The operation.</param>
/// <param name="vbaSignature">The signature that the VBA project gets, or <see langword="null"/> for none.</param>
internal sealed class OleWriter(Presentation presentation, ExternalObjectWriter objects, PptSaveOptions options, OperationScope scope, VbaSignatureRequest? vbaSignature = null)
{
    private const uint ContentAspect = 1;
    private const uint IconAspect = 4;
    private const uint UpdateAlways = 1;
    private const uint UpdateOnCall = 3;
    private const byte ObjectAtomVersion = 1;
    private const string PackageStream = "Package";
    private const string ControlStream = "contents";
    private const int ClassIdSize = 16;

    // The class of a link that the system itself handles.
    private static readonly Guid s_linkClass = new("00000300-0000-0000-C000-000000000046");

    // The classes that the applications register for their packages, with the texts that they put into \1CompObj. The ones of a presentation are measured.
    private static readonly Dictionary<string, (Guid Class, string UserType, string? Format)> s_packages = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Word.Document.12"] = (new("F4754C9B-64F5-4B40-8AF4-679732AC0607"), "Microsoft Word Document", "MSWordDoc"),
        ["Word.DocumentMacroEnabled.12"] = (new("18A06B6B-2F3F-4E2B-A611-52BE631B2D22"), "Microsoft Word Macro-Enabled Document", "MSWordDoc"),
        ["Excel.Sheet.12"] = (new("00020830-0000-0000-C000-000000000046"), "Microsoft Excel Worksheet", null),
        ["Excel.SheetMacroEnabled.12"] = (new("00020832-0000-0000-C000-000000000046"), "Microsoft Excel Macro-Enabled Worksheet", null),
        ["Excel.SheetBinaryMacroEnabled.12"] = (new("00020833-0000-0000-C000-000000000046"), "Microsoft Excel Binary Worksheet", null),
        ["PowerPoint.Show.12"] = (new("CF4F55F4-8F87-4D47-80BB-5808164BB3F8"), "Microsoft PowerPoint Presentation", "MSPresentation"),
        ["PowerPoint.ShowMacroEnabled.12"] = (new("DC020317-E6E2-4A62-B9FA-B3EFE16626F4"), "Microsoft PowerPoint Macro-Enabled Presentation", "MSPresentation"),
        ["PowerPoint.Slide.12"] = (new("048EB43E-2059-422F-95E0-557DA96038AF"), "Microsoft PowerPoint Slide", null),
        ["PowerPoint.SlideMacroEnabled.12"] = (new("3C18EAE4-BC25-4134-B7DF-1ECA1337DDDC"), "Microsoft PowerPoint Macro-Enabled Slide", null),
    };

    // The kinds that an identifier tells.
    private static readonly (string Prefix, PptOleObjectKind Kind)[] s_kinds =
    [
        ("Word.Document", PptOleObjectKind.WordDocument),
        ("Excel.Sheet", PptOleObjectKind.ExcelWorksheet),
        ("Excel.Chart", PptOleObjectKind.ExcelChart),
        ("MSGraph.Chart", PptOleObjectKind.Graph),
        ("Equation.", PptOleObjectKind.Equation),
        ("MSProject.Project", PptOleObjectKind.Project),
        ("Visio.Drawing", PptOleObjectKind.Visio),
        ("WordPad.Document", PptOleObjectKind.WordPad),
        ("opendocument.WriterDocument", PptOleObjectKind.OpenDocumentText),
        ("opendocument.CalcDocument", PptOleObjectKind.OpenDocumentSpreadsheet),
        ("opendocument.ImpressDocument", PptOleObjectKind.OpenDocumentPresentation),
    ];

    private readonly List<(Func<byte[]> Create, StorageId PersistId)> _storages = [];
    private VbaProject? _project;
    private bool _hasMacros;
    private uint _projectId;

    /// <summary>Adds an OLE object.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>The identifier; 0 when the object has no form in the file.</returns>
    internal uint Add(OleObjectFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        if (frame.Source is LinkedOle link)
        {
            string target = link.Target.OriginalString;
            return target.Length == 0 ? 0 : AddLink(frame, link, target);
        }

        return frame.Source is EmbeddedOle { Data: { } data } && GetStorage(frame, data) is { } create ? AddEmbedded(frame, create) : 0;
    }

    /// <summary>Adds a control.</summary>
    /// <param name="control">The control.</param>
    /// <param name="slideId">The identifier of its slide.</param>
    /// <returns>The identifier; 0 when the control has no form in the file.</returns>
    internal uint Add(ActiveXControl control, uint slideId)
    {
        ArgumentNullException.ThrowIfNull(control);
        if (control.BinaryData is not { } data || presentation.Blobs.Get(data).Length == 0
            || control.Persistence is not (ActiveXPersistence.Storage or ActiveXPersistence.Stream or ActiveXPersistence.StreamInit))
        {
            return 0;
        }

        bool isStorage = control.Persistence == ActiveXPersistence.Storage;
        if (isStorage && !IsCompoundFile(data))
        {
            return 0;
        }

        Guid classId = control.ClassId;
        StorageId persistId = AddStorage(() => isStorage ? ReadAll(data) : WrapStream(classId, ReadAll(data)));
        string name = control.Name;
        string? progId = ControlMapper.GetProgId(classId);
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)RecordType.ExternalOleControl);
            writer.BeginAtom((ushort)RecordType.ExternalOleControlAtom);
            writer.WriteUInt32(slideId);
            writer.EndAtom();
            WriteObjectAtom(writer, ContentAspect, ObjectType.Control, id, PptOleObjectKind.Default, persistId);
            WriteNames(writer, name, progId, name);
            writer.EndContainer();
        });
    }

    /// <summary>Gives the storages their persist identifiers. The pages have theirs, and all objects are added.</summary>
    /// <param name="allocate">Allocates an identifier.</param>
    internal void Allocate(Func<PersistObjectKind, uint> allocate)
    {
        ArgumentNullException.ThrowIfNull(allocate);
        foreach ((_, StorageId id) in _storages)
        {
            id.Value = allocate(PersistObjectKind.ExternalObjectStorage);
        }

        // Reading the project makes it known, so what the file said about macros is asked first.
        bool isUntouched = presentation.IsVbaProjectUntouched;
        _project = presentation.VbaProject;
        if (_project is not null)
        {
            _hasMacros = !isUntouched || VbaStorageLocator.HasMacros(presentation) != false;
            _projectId = allocate(PersistObjectKind.VbaStorage);
        }
    }

    /// <summary>Writes the <c>VBAInfoContainer</c> when the presentation has a project.</summary>
    /// <param name="writer">The writer, in the information list of the document.</param>
    internal void WriteInformation(RecordWriter writer)
    {
        if (_projectId != 0)
        {
            VbaStorageWriter.WriteInfoContainer(writer, _projectId, _hasMacros);
        }
    }

    /// <summary>Writes the storages, each as a persist object.</summary>
    /// <param name="persist">Registers the objects.</param>
    /// <param name="writer">The writer, behind the pages.</param>
    internal void WriteStorages(PersistWriter persist, RecordWriter writer)
    {
        ArgumentNullException.ThrowIfNull(persist);
        foreach ((Func<byte[]> create, StorageId id) in _storages)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            _ = persist.BeginObject(id.Value);
            VbaStorageWriter.WriteStorageObject(writer, create(), options.CompressEmbeddedStorages);
        }

        if (_project is not null)
        {
            _ = persist.BeginObject(_projectId);
            VbaStorageWriter.WriteStorageObject(writer, VbaStorageWriter.BuildStorage(_project, scope, vbaSignature), options.CompressEmbeddedStorages);
        }
    }

    private uint AddEmbedded(OleObjectFrame frame, Func<byte[]> create)
    {
        StorageId persistId = AddStorage(create);
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)RecordType.ExternalOleEmbed);
            writer.BeginAtom((ushort)RecordType.ExternalOleEmbedAtom);
            writer.WriteUInt32(frame.FollowColorScheme switch
            {
                OleColorScheme.Full => 1,
                OleColorScheme.TextAndBackground => 2,
                _ => 0,
            });

            // PowerPoint writes that the server cannot be locked, and nothing else (measured).
            writer.WriteUInt32(1);
            writer.EndAtom();
            WriteFrame(writer, id, frame, ObjectType.Embedded, persistId);
            writer.EndContainer();
        });
    }

    private uint AddLink(OleObjectFrame frame, LinkedOle link, string target)
    {
        bool isAutomatic = link.UpdateAutomatically;
        StorageId persistId = AddStorage(() => CreateFile(s_linkClass, (OleLinkMoniker.StreamName, OleLinkMoniker.Write(target, isAutomatic))));
        return objects.Add((writer, id) =>
        {
            writer.BeginContainer((ushort)RecordType.ExternalOleLink);
            writer.BeginAtom((ushort)RecordType.ExternalOleLinkAtom);
            writer.WriteUInt32(0);
            writer.WriteUInt32(isAutomatic ? UpdateAlways : UpdateOnCall);
            writer.WriteUInt32(0);
            writer.EndAtom();
            WriteFrame(writer, id, frame, ObjectType.Linked, persistId);
            writer.EndContainer();
        });
    }

    private static void WriteFrame(RecordWriter writer, uint id, OleObjectFrame frame, ObjectType type, StorageId persistId)
    {
        PptOleObjectKind kind = OleObjectMapper.GetKind(frame) ?? GetKind(frame.ProgId);
        WriteObjectAtom(writer, frame.DisplayAsIcon ? IconAspect : ContentAspect, type, id, kind, persistId);
        PreservedPayload? clipboardName = Find(frame, RecordType.CString);
        WriteNames(writer, frame.ObjectName, frame.ProgId, clipboardName is null ? frame.ObjectName ?? frame.ProgId : null);
        foreach (PreservedPayload? kept in (ReadOnlySpan<PreservedPayload?>)[clipboardName, Find(frame, RecordType.MetaFile)])
        {
            if (kept is not null)
            {
                writer.WriteRecord(kept.Data.Span);
            }
        }
    }

    // The records that the read kept, while the frame still has the object that they describe.
    private static PreservedPayload? Find(OleObjectFrame frame, RecordType type)
    {
        if (frame.IsSourceReplaced || frame.PreservedOrNull is not { } preserved)
        {
            return null;
        }

        foreach (PreservedPayload payload in preserved)
        {
            if (payload is { Format: PreservedFormat.Ppt, IsBinary: true }
                && PreservedRecords.IsWholeRecord(payload.Data.Span) && PreservedRecords.GetType(payload.Data.Span) == type)
            {
                return payload;
            }
        }

        return null;
    }

    private static PptOleObjectKind GetKind(string? progId)
    {
        if (progId is not null)
        {
            foreach ((string prefix, PptOleObjectKind kind) in s_kinds)
            {
                if (progId.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    return kind;
                }
            }
        }

        return PptOleObjectKind.Default;
    }

    private static void WriteObjectAtom(RecordWriter writer, uint aspect, ObjectType type, uint id, PptOleObjectKind kind, StorageId persistId)
    {
        writer.BeginAtom((ushort)RecordType.ExternalOleObjectAtom, ObjectAtomVersion);
        writer.WriteUInt32(aspect);
        writer.WriteUInt32((uint)type);
        writer.WriteUInt32(id);
        writer.WriteUInt32((uint)kind);
        writer.WriteUInt32(persistId.Value);
        writer.WriteUInt32(0);
        writer.EndAtom();
    }

    private static void WriteNames(RecordWriter writer, string? menuName, string? progId, string? clipboardName)
    {
        ReadOnlySpan<(ushort Instance, string? Text)> names =
        [
            (OleObjectMapper.MenuNameInstance, menuName), (OleObjectMapper.ProgIdInstance, progId), (OleObjectMapper.ClipboardNameInstance, clipboardName),
        ];
        foreach ((ushort instance, string? text) in names)
        {
            if (!string.IsNullOrEmpty(text))
            {
                ProgTagWriter.WriteString(writer, instance, text);
            }
        }
    }

    private StorageId AddStorage(Func<byte[]> create)
    {
        var id = new StorageId();
        _storages.Add((create, id));
        return id;
    }

    // Gives how to make the storage, so that no object is in memory before its turn.
    private Func<byte[]>? GetStorage(OleObjectFrame frame, OleEmbeddedData data)
    {
        BlobId bytes = data.Data;
        if (presentation.Blobs.Get(bytes).Length == 0)
        {
            return null;
        }

        switch (data.SignatureKind)
        {
            case OleDataKind.CompoundFile:
                return () => ReadAll(bytes);
            case OleDataKind.OoxmlPackage when frame.ProgId is { } progId && s_packages.TryGetValue(progId, out (Guid Class, string UserType, string? Format) known):
                return () => CreateFile(known.Class, (PackageStream, ReadAll(bytes)), (CompObjStream.Name, CompObjStream.Write(known.UserType, known.Format)));
            case OleDataKind.OoxmlPackage:
                string name = data.FileName is { Length: > 0 } file ? file : PackageStream;
                return () => PackageObjectWriter.Write(name, ReadAll(bytes));
            default:
                return null;
        }
    }

    // A stream starts with the class of the control, which the storage has at its root.
    private byte[] WrapStream(Guid classId, byte[] data)
    {
        ReadOnlySpan<byte> content = data;
        if (content.Length >= ClassIdSize && new Guid(content[..ClassIdSize]) == classId)
        {
            content = content[ClassIdSize..];
        }

        return CreateFile(classId, (ControlStream, content.ToArray()));
    }

    private byte[] CreateFile(Guid classId, params ReadOnlySpan<(string Name, byte[] Content)> streams)
    {
        using var file = CompoundFile.Create();
        file.Root.ClassId = classId;
        foreach ((string name, byte[] content) in streams)
        {
            file.Root.AddStream(name).SetContent(content);
        }

        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    private bool IsCompoundFile(BlobId blob)
    {
        using Stream content = presentation.Blobs.Get(blob).OpenRead();
        return OleObjectReader.DetectKind(content) == OleDataKind.CompoundFile;
    }

    private byte[] ReadAll(BlobId blob)
    {
        using Stream content = presentation.Blobs.Get(blob).OpenRead();
        using var copy = new MemoryStream((int)Math.Min(presentation.Blobs.Get(blob).Length, Array.MaxLength));
        content.CopyTo(copy);
        return copy.ToArray();
    }

    // ExOleObjAtom.type.
    private enum ObjectType : uint
    {
        Embedded = 0,
        Linked = 1,
        Control = 2,
    }

    // The identifier of a storage, which is known when all pages are written.
    private sealed class StorageId
    {
        internal uint Value { get; set; }
    }
}
