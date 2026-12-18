// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;

namespace PowerSharp.Vba;

/// <summary>
/// An entry of a stored project that chapter 33 does not map, copied with its metadata and bytes so that the writer can re-emit it
/// after the compound file it came from is gone (FR-VBA-005, SR-VBA-009).
/// </summary>
/// <param name="ParentPath">The storage that held the entry: empty for the root storage, <c>VBA</c> for the <c>VBA</c> storage.</param>
/// <param name="Entry">The copy: a storage with its subtree or a stream with its bytes.</param>
internal sealed record VbaPreservedCopy(string ParentPath, VbaDesignerEntry Entry);

/// <summary>
/// What a project was read from that the public model does not hold and that the writer puts back: the <c>dir</c> records the model has no
/// member for (system kind, locales, library flags, compatibility version, constants text, cookies, documentation strings, unknown
/// records), the parsed <c>PROJECT</c> stream, and copies of the entries that are preserved (FR-VBA-005, FR-VBA-025, FR-VBA-062).
/// </summary>
/// <remarks>
/// Modules and references are matched to their stored records by identity, so a module or reference added later has no record and is
/// written with the defaults, and a removed one is simply not written.
/// </remarks>
internal sealed class VbaLoadedProject
{
    /// <summary>Gets the read options the project was read with.</summary>
    internal required VbaReadOptions ReadOptions { get; init; }

    /// <summary>Gets the PROJECTINFORMATION records.</summary>
    internal required DirProjectInformation Information { get; init; }

    /// <summary>Gets the records of the references section that belong to no reference.</summary>
    internal required IReadOnlyList<DirRecord> ReferenceUnknownRecords { get; init; }

    /// <summary>Gets <c>PROJECTCOOKIE</c>, or <see langword="null"/> when it was absent.</summary>
    internal required ushort? ProjectCookie { get; init; }

    /// <summary>Gets the records of the modules section that belong to no module.</summary>
    internal required IReadOnlyList<DirRecord> ModuleSectionUnknownRecords { get; init; }

    /// <summary>Gets the parsed <c>PROJECT</c> stream, or <see langword="null"/> when the project had none.</summary>
    internal required ProjectStreamData? ProjectStream { get; init; }

    /// <summary>Gets the stored records of the loaded modules, by module identity.</summary>
    internal required IReadOnlyDictionary<VbaModule, ModuleReadResult> Modules { get; init; }

    /// <summary>Gets the stored records of the loaded references, by reference identity.</summary>
    internal required IReadOnlyDictionary<VbaReference, DirReference> References { get; init; }

    /// <summary>Gets the names of the modules as loaded, compared case-insensitively.</summary>
    internal required IReadOnlySet<string> ModuleNames { get; init; }

    /// <summary>
    /// Gets the copies of the preserved entries in the order of their storages: the root's (the <c>PROJECTlk</c> stream, host streams,
    /// the signature streams and storages that are no designer) and then those of <c>VBA</c> (its storages and the streams that are
    /// neither module streams nor <c>__SRP_</c> performance caches).
    /// </summary>
    internal required IReadOnlyList<VbaPreservedCopy> PreservedEntries { get; init; }
}

/// <summary>
/// Assembles a <see cref="VbaProject"/> from its opened compound file: the <c>dir</c> stream with the project information, references and
/// modules, the <c>PROJECT</c> stream, the module sources and the preserved entries (spec 33 section 6.1, FR-VBA-001 to FR-VBA-064). It is
/// the reading half of <see cref="VbaProject.FromBinary"/>, and <see cref="VbaProject.EnsureLoaded"/> runs it on the first access to a
/// project whose storage <see cref="VbaProjectReader"/> opened but did not read (FR-VBA-004, T33.04.05).
/// </summary>
/// <remarks>
/// <para>
/// The section readers of S33.01 do the parsing; this type runs them in order (project information first, so that the code page is known,
/// then the references, the <c>PROJECT</c> stream and the modules) and keeps what the writer needs in a <see cref="VbaLoadedProject"/>.
/// Everything is copied out of the compound file, so the project stays usable after the file is disposed. The <c>PROJECTwm</c> stream is
/// not read: it only confirms names, and the writer regenerates it (FR-VBA-063).
/// </para>
/// <para>
/// The streams of the <c>VBA</c> storage named <c>__SRP_</c> followed by a number are the host's compiled performance caches; they are not
/// kept, because a project that is written is written source-only (spec 33 section 1, FR-VBA-085). Module streams of modules that the
/// <c>dir</c> stream names are the modules' own; any other stream or storage is preserved.
/// </para>
/// </remarks>
internal static class VbaProjectLoader
{
    /// <summary>The most bytes a project may have (FR-VBA-180: 256 MiB). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const long MaxProjectBytes = 256L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxProjectBytes"/> in a limit failure.</summary>
    internal const string ProjectBytesLimitName = "MaxVbaProjectBytes";

    /// <summary>The name of the limit of one preserved stream in a limit failure; the bound is that of a designer storage.</summary>
    internal const string PreservedStreamLimitName = "MaxVbaPreservedStreamBytes";

    /// <summary>The prefix of the performance-cache streams of the host inside <c>VBA</c>.</summary>
    internal const string PerformanceCachePrefix = "__SRP_";

    /// <summary>
    /// Reads a project from the bytes of its compound file (IR-VBA-004, FR-VBA-088).
    /// </summary>
    /// <param name="data">The bytes.</param>
    /// <param name="options">The read options.</param>
    /// <param name="scope">The operation scope; the project does not keep it.</param>
    /// <returns>The project, unchanged.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">The bytes are not a compound file (PS0671), hold no project (PS3303) or a stream is corrupt (PS3301, PS3303).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static VbaProject FromBinary(ReadOnlyMemory<byte> data, VbaReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (data.Length > MaxProjectBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(new LimitId(ProjectBytesLimitName), MaxProjectBytes, data.Length);
        }

        // The project keeps this copy: an unchanged project is written back as exactly these bytes (FR-VBA-086, IR-VBA-004).
        byte[] original = data.ToArray();
        using Stream stream = new MemoryStream(original, writable: false);
        using var file = CompoundFile.Open(stream, scope);
        VbaProjectStorage? storage = VbaProjectReader.Map(file, stream);
        if (storage is null)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.DirRecordOverrunsStream;
            var location = new DiagnosticLocation(PartName: DirStreamReader.DefaultPartName);
            scope.Diagnostics.ReportAndThrow(
                descriptor,
                new CorruptDocumentException(descriptor.Code, "The compound file has no VBA storage with a dir stream, so it holds no VBA project.", location),
                location);
        }

        var project = new VbaProject();
        Populate(project, storage, options, scope);
        project.OriginalBytes = original;
        project.ResetEdited();
        return project;
    }

    /// <summary>
    /// Reads the stored project of <paramref name="storage"/> into <paramref name="project"/>: its properties, references and modules, and
    /// sets <see cref="VbaProject.Loaded"/>. The edited flag is not changed. A loaded module whose name a module of the project already has
    /// is not added. Everything is read and copied before the project is touched, so a project whose read failed is unchanged.
    /// </summary>
    /// <param name="project">The project that receives what was read.</param>
    /// <param name="storage">The opened compound file of the project.</param>
    /// <param name="options">The read options.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="CorruptDocumentException">A stream is corrupt (PS3301, PS3303) or its sector chain is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Populate(VbaProject project, VbaProjectStorage storage, VbaReadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);

        using var dir = DirStreamReader.Open(storage.DirStream, scope);
        DirProjectInformation information = dir.ReadProjectInformation();
        DirReferences references = ReferenceReader.Read(dir);
        ProjectStreamData? projectStream = ProjectStreamReader.Read(storage.ProjectStream, dir.Encoding, scope);
        IReadOnlyList<ModuleReadResult> modules = ModuleReader.ReadWithSection(
            dir,
            storage,
            projectStream?.Declarations ?? ProjectModuleDeclarations.Empty,
            scope,
            out DirModulesSection section);

        // The preserved entries are copied before the project is touched: that copy can fail on a damaged or oversized entry, and a
        // project whose read failed has to stay as it was so that the next access can read it again.
        var moduleStreams = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var designerStorages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModuleReadResult result in modules)
        {
            if (result.StreamName is { } streamName)
            {
                moduleStreams.Add(streamName);
            }

            if (result.Module is VbaDesignerModule { DesignerStorage: { } designer })
            {
                designerStorages.Add(designer.Name);
            }
        }

        List<VbaPreservedCopy> preserved = CopyPreserved(storage, moduleStreams, designerStorages, scope);

        project.SetLoadedProperties(
            information.Name,
            information.CodePage ?? DirStreamReader.FallbackCodePage,
            information.Version,
            EmptyToNull(information.Description),
            EmptyToNull(information.HelpFile1),
            EmptyToNull(information.HelpFile2),
            information.HelpContext ?? 0,
            information.ConstantList);
        projectStream?.ApplyTo(project);

        var referenceMap = new Dictionary<VbaReference, DirReference>(ReferenceEqualityComparer.Instance);
        foreach (DirReference reference in references.Items)
        {
            project.References.AddLoaded(reference.Reference);
            referenceMap.Add(reference.Reference, reference);
        }

        var moduleMap = new Dictionary<VbaModule, ModuleReadResult>(ReferenceEqualityComparer.Instance);
        var moduleNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModuleReadResult result in modules)
        {
            if (project.Modules.Find(result.Module.Name) is not null)
            {
                continue;
            }

            project.Modules.AddLoaded(result.Module);
            moduleMap.Add(result.Module, result);
            moduleNames.Add(result.Module.Name);
        }

        project.Loaded = new VbaLoadedProject
        {
            ReadOptions = options,
            Information = information,
            ReferenceUnknownRecords = references.UnknownRecords,
            ProjectCookie = section.ProjectCookie,
            ModuleSectionUnknownRecords = section.UnknownRecords,
            ProjectStream = projectStream,
            Modules = moduleMap,
            References = referenceMap,
            ModuleNames = moduleNames,
            PreservedEntries = preserved,
        };
    }

    private static string? EmptyToNull(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    // The entries the writer re-emits: the preserved entries other than the designer storages (which their modules carry), and the
    // streams of VBA that are neither module streams nor performance caches.
    private static List<VbaPreservedCopy> CopyPreserved(
        VbaProjectStorage storage,
        HashSet<string> moduleStreams,
        HashSet<string> designerStorages,
        OperationScope scope)
    {
        var copies = new List<VbaPreservedCopy>();
        foreach (VbaPreservedEntry entry in storage.PreservedEntries)
        {
            if (entry.ParentPath.Length == 0 && entry.Entry is CfbStorage && designerStorages.Contains(entry.Entry.Name))
            {
                continue;
            }

            copies.Add(new VbaPreservedCopy(entry.ParentPath, Copy(entry.Entry, entry.Path, scope)));
        }

        foreach (CfbStreamEntry stream in storage.VbaStorageStreams)
        {
            if (moduleStreams.Contains(stream.Name) || stream.Name.StartsWith(PerformanceCachePrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            copies.Add(new VbaPreservedCopy(VbaProjectStorage.VbaStorageName, Copy(stream, VbaProjectStorage.VbaStorageName + "/" + stream.Name, scope)));
        }

        return copies;
    }

    private static VbaDesignerEntry Copy(CfbEntry entry, string path, OperationScope scope)
    {
        scope.Cancellation.ThrowIfCancellationRequested();
        if (entry is CfbStorage subtree)
        {
            return DesignerStoragePreserver.Preserve(subtree, scope, path).Root;
        }

        var stream = (CfbStreamEntry)entry;
        long length = stream.Length;
        if (length > DesignerStoragePreserver.MaxDesignerStorageBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(PreservedStreamLimitName),
                DesignerStoragePreserver.MaxDesignerStorageBytes,
                length,
                new DiagnosticLocation(PartName: path));
        }

        // length is at most 64 MiB, so the array is sized from a checked value (FR-VBA-181).
        byte[] content = new byte[(int)length];
        using (Stream input = stream.OpenRead())
        {
            input.ReadExactly(content);
        }

        return VbaDesignerEntry.ForStream(stream, content);
    }
}
