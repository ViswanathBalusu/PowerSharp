// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>What the file says about an ActiveX control.</summary>
/// <param name="ClassId">The class of the control.</param>
/// <param name="ProgId">The programmatic identifier, or <see langword="null"/>.</param>
/// <param name="Storage">The persisted state of the control, or <see langword="null"/>.</param>
internal sealed record PptControl(Guid ClassId, string? ProgId, ExOleObjStg? Storage);

/// <summary>
/// Maps an <c>ExControlContainer</c> and its <c>ExControlStg</c> to an ActiveX control with the storage of its state (FR-PPT-237). The control is never
/// created or run.
/// </summary>
/// <param name="reader">The reader of the document container.</param>
/// <param name="objects">The external objects.</param>
/// <param name="store">The persist object store.</param>
/// <param name="presentation">The presentation.</param>
/// <param name="limits">The limits of the load.</param>
/// <param name="reporter">The reporter of the load.</param>
internal sealed class ControlMapper(
    RecordReader reader, ExternalObjectIndex objects, PersistObjectStore store, Presentation presentation, PptLimits limits, DiagnosticsReporter reporter)
{
    // The controls of [MS-OFORMS] 2.2 and Windows Media Player. For these the class is known without the storage, which then stays compressed.
    private static readonly Dictionary<string, Guid> s_classIds = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Forms.CommandButton.1"] = new("D7053240-CE69-11CD-A777-00DD01143C57"),
        ["Forms.TextBox.1"] = new("8BD21D10-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.ListBox.1"] = new("8BD21D20-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.ComboBox.1"] = new("8BD21D30-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.CheckBox.1"] = new("8BD21D40-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.OptionButton.1"] = new("8BD21D50-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.ToggleButton.1"] = new("8BD21D60-EC42-11CE-9E0D-00AA006002F3"),
        ["Forms.Label.1"] = new("978C9E23-D4B0-11CE-BF2D-00AA003F40D0"),
        ["Forms.ScrollBar.1"] = new("DFD181E0-5E2F-11CE-A449-00AA004A803D"),
        ["Forms.SpinButton.1"] = new("79176FB0-B7F2-11CE-97EF-00AA006D2776"),
        ["Forms.Image.1"] = new("4C599241-6926-101B-9992-00000B65C6F9"),
        ["WMPlayer.OCX.7"] = ActiveXClassIds.WindowsMediaPlayer,
    };

    /// <summary>Gets the programmatic identifier of a control that is known by its class.</summary>
    /// <param name="classId">The class.</param>
    /// <returns>The identifier, or <see langword="null"/>.</returns>
    internal static string? GetProgId(Guid classId)
    {
        foreach ((string progId, Guid known) in s_classIds)
        {
            if (known == classId)
            {
                return progId;
            }
        }

        return null;
    }

    /// <summary>Finds a control.</summary>
    /// <param name="exObjId">The identifier that the shape names.</param>
    /// <returns>The control; <see langword="null"/> when there is none, or its class is told neither by its name nor by its storage.</returns>
    internal PptControl? Find(uint exObjId)
    {
        if (!objects.TryGet(exObjId, ExternalObjectKind.Control, out ExternalObjectEntry? entry))
        {
            return null;
        }

        string? progId = OleObjectMapper.ReadString(reader, entry.Record, OleObjectMapper.ProgIdInstance);
        var storage = ExOleObjStg.Find(store, entry.Ole?.PersistIdRef ?? 0, limits, reporter);
        Guid classId = progId is not null && s_classIds.TryGetValue(progId, out Guid known) ? known : ReadClassId(storage);
        return classId == Guid.Empty ? null : new PptControl(classId, progId, storage);
    }

    /// <summary>Creates the control of the model.</summary>
    /// <param name="control">The control of the file.</param>
    /// <param name="name">The name of the shape.</param>
    /// <param name="frame">The place of the shape.</param>
    /// <returns>The control, whose state is decompressed when somebody asks for it.</returns>
    internal ActiveXControl Create(PptControl control, string name, ShapeFrame frame)
    {
        ArgumentNullException.ThrowIfNull(control);
        BlobStore blobs = presentation.Blobs;
        return control.Storage is { } storage
            ? new ActiveXControl(name, control.ClassId, ActiveXPersistence.Storage, frame, null, () => storage.Register(blobs), id => blobs.Get(id).OpenRead())
            : new ActiveXControl(name, control.ClassId, ActiveXPersistence.Storage, frame);
    }

    // The class of an object is the one of the root of its compound file.
    private static Guid ReadClassId(ExOleObjStg? storage)
    {
        if (storage is null || !storage.TryGetBytes(out byte[]? bytes))
        {
            return Guid.Empty;
        }

        try
        {
            using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
            using var content = new MemoryStream(bytes, writable: false);
            using var file = CompoundFile.Open(content, scope);
            return file.Root.ClassId;
        }
        catch (PowerSharpException)
        {
            return Guid.Empty;
        }
    }
}
