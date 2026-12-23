// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba;

namespace PowerSharp.Formats.Ppt.Ole;

/// <summary>The VBA project of a file.</summary>
/// <param name="Storage">The <c>VbaProjectStg</c>.</param>
/// <param name="HasMacros"><c>fHasMacros</c>: whether the project has macros.</param>
/// <param name="Version">The version of the VBA runtime that wrote it.</param>
internal sealed record PptVbaProject(ExOleObjStg Storage, bool HasMacros, uint Version);

/// <summary>
/// Finds the <c>VbaProjectStg</c> that the <c>VBAInfoAtom</c> names and hands it to the presentation as the source of its VBA project (FR-PPT-239). It
/// is decompressed when somebody asks for the project; no macro is ever run.
/// </summary>
internal static class VbaStorageLocator
{
    /// <summary>The name of the preserved record that keeps the <c>VBAInfoAtom</c> with <c>fHasMacros</c>.</summary>
    internal const string InfoRecordName = nameof(RecordType.VbaInfoAtom);

    private const int HasMacrosOffset = RecordHeader.Size + 4;

    /// <summary>Finds the project.</summary>
    /// <param name="info">The information of the document.</param>
    /// <param name="store">The persist object store.</param>
    /// <param name="limits">The limits of the load.</param>
    /// <param name="reporter">The reporter of the load.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    internal static PptVbaProject? Find(DocInfoList info, PersistObjectStore store, PptLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(info);
        return info.Vba is { } vba && ExOleObjStg.Find(store, vba.PersistIdRef, limits, reporter) is { } storage
            ? new PptVbaProject(storage, vba.HasMacros, vba.Version)
            : null;
    }

    /// <summary>Gives the project to the presentation and records <c>fHasMacros</c>.</summary>
    /// <param name="project">The project.</param>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options of the load.</param>
    /// <param name="reporter">The reporter of the load.</param>
    [SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The scope lives as long as the project, which is opened after the load; it holds nothing before.")]
    internal static void Attach(PptVbaProject project, Presentation presentation, LoadOptions options, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(options);
        byte[] atom = new byte[RecordHeader.Size + DocInfoListReader.VbaInfoAtomLength];
        BinaryPrimitives.WriteUInt16LittleEndian(atom, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(atom.AsSpan(2), (ushort)RecordType.VbaInfoAtom);
        BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(4), DocInfoListReader.VbaInfoAtomLength);
        BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(HasMacrosOffset), project.HasMacros ? 1u : 0u);
        BinaryPrimitives.WriteUInt32LittleEndian(atom.AsSpan(HasMacrosOffset + sizeof(uint)), project.Version);
        presentation.Settings.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, InfoRecordName, atom));

        // The project is read after the load, so that its duration does not count.
        var scope = new OperationScope(
            options.Limits with { MaxDuration = null }, reporter, timeProvider: options.TimeProvider, temporaryDirectory: options.Blobs.TemporaryDirectory);
        presentation.AttachVbaProjectReader(new VbaProjectReader(project.Storage, scope, options.Vba));
    }

    /// <summary>Tells what the file stated in <c>fHasMacros</c>.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The value; <see langword="null"/> when the presentation was read from a file without a VBA project or from another format.</returns>
    internal static bool? HasMacros(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        foreach (PreservedPayload payload in presentation.Settings.Preserved)
        {
            if (payload.LocalName == InfoRecordName && payload.Data.Length >= HasMacrosOffset + sizeof(uint))
            {
                return BinaryPrimitives.ReadUInt32LittleEndian(payload.Data.Span[HasMacrosOffset..]) != 0;
            }
        }

        return null;
    }
}
