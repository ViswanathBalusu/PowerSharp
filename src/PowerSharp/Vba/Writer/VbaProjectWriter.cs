// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;
using PowerSharp.Vba.Modules;
using PowerSharp.Vba.Signatures;

namespace PowerSharp.Vba.Writer;

/// <summary>
/// The text encoding of a project being written: the code page of its <c>PROJECTCODEPAGE</c> record, a strict encoder for the strings that
/// are stored only in that code page and a lenient one for those whose exact text a Unicode companion keeps (FR-VBA-045, FR-VBA-087,
/// SR-VBA-002).
/// </summary>
/// <remarks>
/// <para>
/// The strict encoder refuses a character the code page cannot encode, with PS3305 and <see cref="FeatureNotSupportedException"/>; it does
/// not apply the best-fit mappings of the Windows code pages, which would silently turn such a character into another one. The lenient
/// encoder replaces such a character with <c>?</c>, as the host does for the MBCS half of a pair whose Unicode half is exact.
/// </para>
/// <para>
/// A code page that no encoding is available for (the reader fell back to Windows-1252 with PS3302 when it read the project) is still the
/// one the record declares, and the strings are encoded with Windows-1252, the page they were decoded with, so they come back unchanged.
/// </para>
/// </remarks>
internal sealed class VbaTextEncoding
{
    private readonly OperationScope _scope;

    private VbaTextEncoding(int codePage, Encoding strict, Encoding lenient, OperationScope scope)
    {
        CodePage = codePage;
        Strict = strict;
        Lenient = lenient;
        _scope = scope;
    }

    /// <summary>Gets the code page that <c>PROJECTCODEPAGE</c> declares.</summary>
    internal int CodePage { get; }

    /// <summary>Gets the encoding that throws for a character it cannot encode.</summary>
    internal Encoding Strict { get; }

    /// <summary>Gets the encoding that replaces a character it cannot encode with <c>?</c>.</summary>
    internal Encoding Lenient { get; }

    /// <summary>Creates the encodings of a code page.</summary>
    /// <param name="codePage">The code page of the project.</param>
    /// <param name="scope">The operation scope, for PS3305.</param>
    /// <returns>The encodings.</returns>
    internal static VbaTextEncoding Create(int codePage, OperationScope scope)
    {
        Encoding strict = FindStrict(codePage);
        Encoding lenient = TryGet(codePage, new EncoderReplacementFallback("?"))
            ?? TryGet(DirStreamReader.FallbackCodePage, new EncoderReplacementFallback("?"))
            ?? Encoding.GetEncoding(28591, new EncoderReplacementFallback("?"), DecoderFallback.ReplacementFallback);
        return new VbaTextEncoding(codePage, strict, lenient, scope);
    }

    /// <summary>Gets the encoding that throws for a character that a project of a code page cannot store.</summary>
    /// <param name="codePage">The code page of the project.</param>
    /// <returns>The encoding.</returns>
    internal static Encoding FindStrict(int codePage)
    {
        return TryGet(codePage, EncoderFallback.ExceptionFallback)
            ?? TryGet(DirStreamReader.FallbackCodePage, EncoderFallback.ExceptionFallback)
            ?? Encoding.GetEncoding(28591, EncoderFallback.ExceptionFallback, DecoderFallback.ReplacementFallback);
    }

    /// <summary>
    /// Encodes a string that is stored only in the project code page; a character the code page cannot encode fails with PS3305.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="subject">What the text is, for the message, such as <c>source of module 'Module1'</c>; document text in it must be sanitized.</param>
    /// <param name="partName">The part the text is written to, for the diagnostic location.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="FeatureNotSupportedException">The text holds a character the code page cannot encode (PS3305).</exception>
    internal byte[] EncodeStrict(string text, string subject, string partName)
    {
        try
        {
            return Strict.GetBytes(text);
        }
        catch (EncoderFallbackException exception)
        {
            int unknown = exception.CharUnknownHigh != '\0'
                ? char.ConvertToUtf32(exception.CharUnknownHigh, exception.CharUnknownLow)
                : exception.CharUnknown;
            string message = string.Create(
                CultureInfo.InvariantCulture,
                $"The {subject} holds the character U+{unknown:X4} at index {exception.Index}, which the project code page {CodePage} cannot encode.");
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.SourceContainsCharactersProjectCodePage;
            var location = new DiagnosticLocation(PartName: partName);
            _scope.Diagnostics.ReportAndThrow(
                descriptor,
                new FeatureNotSupportedException(descriptor.Code, message, location, exception),
                location);
            throw;
        }
    }

    /// <summary>Encodes a string whose exact text a Unicode companion keeps; a character the code page cannot encode becomes <c>?</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The bytes.</returns>
    internal byte[] EncodeLenient(string text)
    {
        return Lenient.GetBytes(text);
    }

    // The wide encodings are not MBCS, as for the reader (DirStreamReader).
    private static Encoding? TryGet(int codePage, EncoderFallback fallback)
    {
        if (codePage is <= 0 or > ushort.MaxValue or 1200 or 1201 or 12000 or 12001)
        {
            return null;
        }

        Encoding? encoding = CodePagesEncodingProvider.Instance.GetEncoding(codePage, fallback, DecoderFallback.ReplacementFallback);
        if (encoding is not null)
        {
            return encoding;
        }

        try
        {
            return Encoding.GetEncoding(codePage, fallback, DecoderFallback.ReplacementFallback);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>One module as the writer lays it out: the stream that holds it and the bytes that go into it.</summary>
/// <param name="Module">The module.</param>
/// <param name="StreamName">The name of the module stream in <c>VBA</c> (<c>MODULESTREAMNAME</c>).</param>
/// <param name="Content">The stream content: an empty <c>PerformanceCache</c> and the compressed source, so <c>MODULEOFFSET</c> is 0.</param>
/// <param name="Loaded">The module's stored records, or <see langword="null"/> for a module that was added.</param>
internal sealed record VbaModuleStreamPlan(VbaModule Module, string StreamName, byte[] Content, DirModuleRecord? Loaded);

/// <summary>
/// Writes a VBA project as a compound file, source-only, so that the host recompiles it on open (FR-VBA-084, FR-VBA-085, FR-VBA-087 to
/// FR-VBA-089, SR-VBA-001, SR-VBA-003 to SR-VBA-006, SR-VBA-009; [MS-OVBA] 2.2 and 2.3).
/// </summary>
/// <remarks>
/// <para>
/// The layout is that of [MS-OVBA] 2.2: the root storage holds the <c>VBA</c> storage, the <c>PROJECT</c> and <c>PROJECTwm</c> streams, the
/// designer storages of the <c>UserForm</c> modules and the preserved entries; <c>VBA</c> holds the <c>_VBA_PROJECT</c> stream, the
/// compressed <c>dir</c> stream (<see cref="DirStreamWriter"/>), one stream per module and the preserved entries of <c>VBA</c>. The
/// <c>PROJECT</c> and <c>PROJECTwm</c> streams come from <see cref="ProjectStreamWriter"/>.
/// </para>
/// <para>
/// Source-only (FR-VBA-085, SR-VBA-004, SR-VBA-006): every module stream is the module's source in the project code page, compressed
/// ([MS-OVBA] 2.4.1) and preceded by an empty <c>PerformanceCache</c>, so its <c>MODULEOFFSET</c> is 0; <c>_VBA_PROJECT</c> is the seven-byte
/// header of [MS-OVBA] 2.3.4.1 with no cache: <c>Reserved1</c> 0x61CC, <c>Version</c> 0xFFFF (which no host version matches, so the host
/// ignores any cache and recompiles), <c>Reserved2</c> 0x00 and <c>Reserved3</c> 0x0000. No compiled state is fabricated, and the host's
/// <c>__SRP_</c> cache streams of a loaded project are not written. The value is the one [MS-OVBA] prescribes; D-125 records whether a
/// value observed from PowerPoint fixtures replaces it.
/// </para>
/// <para>
/// Preserved content (FR-VBA-005, FR-VBA-044, SR-VBA-009): the designer storages and the other preserved streams and storages are written
/// with the bytes and metadata they were read with. The digital-signature streams (<c>\u0005DigitalSignature</c>,
/// <c>\u0005DigitalSignatureEx</c>, <c>\u0005DigitalSignatureExt</c>) are not: a rebuilt project no longer matches what they sign, so they are
/// dropped and PS3308 is reported once (FR-VBA-125).
/// </para>
/// <para>
/// Determinism (FR-VBA-089): every byte follows from the model and what was loaded. New entries carry no class identifier and no times, the
/// compression is canonical and the compound file writer lays sectors out from the tree alone, so the same project gives the same bytes.
/// </para>
/// <para>
/// This type always rebuilds. <see cref="VbaWriteDecision"/> chooses between it and the verbatim copy of an unchanged project (FR-VBA-086).
/// A project whose compound file was opened lazily (<see cref="VbaProject.Storage"/>) is read in full first
/// (<see cref="VbaProject.EnsureLoaded"/>), so that its modules and references are written.
/// </para>
/// </remarks>
internal static class VbaProjectWriter
{
    /// <summary>The legacy signature stream at the root ([MS-OVBA] 2.2).</summary>
    internal const string SignatureStreamName = "\u0005DigitalSignature";

    /// <summary>The agile signature stream at the root.</summary>
    internal const string SignatureExStreamName = "\u0005DigitalSignatureEx";

    /// <summary>The V3 signature stream at the root.</summary>
    internal const string SignatureExtStreamName = "\u0005DigitalSignatureExt";

    private const int MaxStreamNameLength = 31;

    /// <summary>Gets the <c>_VBA_PROJECT</c> stream of a source-only project ([MS-OVBA] 2.3.4.1, SR-VBA-006).</summary>
    internal static ReadOnlySpan<byte> VbaProjectStub => [0xCC, 0x61, 0xFF, 0xFF, 0x00, 0x00, 0x00];

    /// <summary>Writes a project and returns the bytes of its compound file.</summary>
    /// <param name="project">The project.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">A string stored only in the code page holds a character it cannot encode (PS3305).</exception>
    /// <exception cref="ResourceLimitExceededException">The project has more modules or larger sources than the limits allow (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">A lazily opened project could not be read (PS3301, PS3303, PS0671).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static byte[] Write(VbaProject project, OperationScope scope)
    {
        using var output = new MemoryStream();
        Write(project, output, scope);
        return output.ToArray();
    }

    /// <summary>Writes a project's compound file to a stream, from its current position.</summary>
    /// <param name="project">The project.</param>
    /// <param name="output">The writable output; it is not disposed.</param>
    /// <param name="scope">The operation scope.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="FeatureNotSupportedException">A string stored only in the code page holds a character it cannot encode (PS3305).</exception>
    /// <exception cref="ResourceLimitExceededException">The project has more modules or larger sources than the limits allow (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">A lazily opened project could not be read (PS3301, PS3303, PS0671).</exception>
    /// <exception cref="InvalidOperationException">A preserved entry of a damaged project has a name a compound file cannot hold.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Write(VbaProject project, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        // A project that was opened lazily is read in full here; damage is reported to the scope the project was opened with.
        project.EnsureLoaded();
        VbaLoadedProject? loaded = project.Loaded;
        var text = VbaTextEncoding.Create(project.CodePage, scope);
        IReadOnlyList<VbaPreservedCopy> preserved = loaded?.PreservedEntries ?? [];
        List<VbaModuleStreamPlan> modules = PlanModules(project, loaded, preserved, text, scope);

        byte[] dir = VbaCompressor.Compress(DirStreamWriter.Write(project, loaded, modules, text));
        byte[] projectStream = ProjectStreamWriter.WriteProject(project, loaded, text);
        byte[] projectWm = ProjectStreamWriter.WriteProjectWm(project, text);

        using var file = CompoundFile.Create(CfbVersion.V3);
        CfbStorage root = file.Root;
        CfbStorage vba = root.AddStorage(VbaProjectStorage.VbaStorageName);
        vba.AddStream(VbaProjectStorage.VbaProjectStreamName).SetContent(VbaProjectStub.ToArray());
        vba.AddStream(VbaProjectStorage.DirStreamName).SetContent(dir);
        foreach (VbaModuleStreamPlan module in modules)
        {
            vba.AddStream(module.StreamName).SetContent(module.Content);
        }

        root.AddStream(VbaProjectStorage.ProjectStreamName).SetContent(projectStream);
        root.AddStream(VbaProjectStorage.ProjectWmStreamName).SetContent(projectWm);
        foreach (VbaModule module in project.Modules)
        {
            if (module is VbaDesignerModule { DesignerStorage: { } designer } && !HasEntry(root, designer.Name))
            {
                DesignerStoragePreserver.Emit(designer, root);
            }
        }

        EmitPreserved(preserved, root, vba, scope);
        file.Save(output, new CfbWriteOptions(CfbVersion.V3), scope);
    }

    // Lays out the module streams: names, encoded and compressed source, in project order (FR-VBA-045, FR-VBA-085, SR-VBA-004).
    private static List<VbaModuleStreamPlan> PlanModules(
        VbaProject project,
        VbaLoadedProject? loaded,
        IReadOnlyList<VbaPreservedCopy> preserved,
        VbaTextEncoding text,
        OperationScope scope)
    {
        if (project.Modules.Count > VbaLimits.MaxModules)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(VbaLimits.ModulesName),
                VbaLimits.MaxModules,
                project.Modules.Count,
                new DiagnosticLocation(PartName: DirStreamReader.DefaultPartName));
        }

        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            VbaProjectStorage.DirStreamName,
            VbaProjectStorage.VbaProjectStreamName,
        };
        foreach (VbaPreservedCopy entry in preserved)
        {
            if (entry.ParentPath.Length > 0)
            {
                used.Add(entry.Entry.Name);
            }
        }

        var plans = new List<VbaModuleStreamPlan>(project.Modules.Count);
        foreach (VbaModule module in project.Modules)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            ModuleReadResult? stored = loaded is not null && loaded.Modules.TryGetValue(module, out ModuleReadResult? result) ? result : null;
            string streamName = ChooseStreamName(module.Name, stored, used);
            string partName = VbaProjectStorage.VbaStorageName + "/" + streamName;
            byte[] source = text.EncodeStrict(module.SourceCode, "source of module '" + MessageText.Sanitize(module.Name) + "'", partName);
            if (source.Length > VbaLimits.MaxModuleSourceBytes)
            {
                scope.Diagnostics.ThrowLimitExceeded(
                    new LimitId(VbaLimits.ModuleSourceBytesName),
                    VbaLimits.MaxModuleSourceBytes,
                    source.Length,
                    new DiagnosticLocation(PartName: partName));
            }

            plans.Add(new VbaModuleStreamPlan(module, streamName, VbaCompressor.Compress(source), stored?.Record));
        }

        return plans;
    }

    // The stream of a loaded module keeps its name; an added module's stream is named like the module. A name that is taken or that a
    // compound file cannot hold gets a numeric suffix.
    private static string ChooseStreamName(string moduleName, ModuleReadResult? stored, HashSet<string> used)
    {
        string preferred = stored?.StreamName
            ?? FirstNonEmpty(stored?.Record.StreamNameUnicode, stored?.Record.StreamName)
            ?? moduleName;
        if (IsValidStreamName(preferred) && used.Add(preferred))
        {
            return preferred;
        }

        string stem = IsValidStreamName(moduleName) ? moduleName : "Module";
        for (int number = 1; ; number++)
        {
            string suffix = "_" + number.ToString(CultureInfo.InvariantCulture);
            string candidate = (stem.Length + suffix.Length > MaxStreamNameLength ? stem[..(MaxStreamNameLength - suffix.Length)] : stem) + suffix;
            if (used.Add(candidate))
            {
                return candidate;
            }
        }
    }

    private static string? FirstNonEmpty(string? first, string? second)
    {
        return !string.IsNullOrEmpty(first) ? first : !string.IsNullOrEmpty(second) ? second : null;
    }

    private static bool IsValidStreamName(string name)
    {
        return name.Length is > 0 and <= MaxStreamNameLength && name.AsSpan().IndexOfAny("/\\:!\0") < 0;
    }

    private static bool HasEntry(CfbStorage storage, string name)
    {
        return storage.GetStorage(name) is not null || storage.GetStream(name) is not null;
    }

    private static bool IsSignature(VbaPreservedCopy entry)
    {
        return entry.ParentPath.Length == 0 && !entry.Entry.IsStorage && VbaSignatureLocator.SchemeOfStream(entry.Entry.Name) is not null;
    }

    private static void EmitPreserved(IReadOnlyList<VbaPreservedCopy> preserved, CfbStorage root, CfbStorage vba, OperationScope scope)
    {
        bool droppedSignature = false;
        foreach (VbaPreservedCopy entry in preserved)
        {
            if (IsSignature(entry))
            {
                droppedSignature = true;
                continue;
            }

            CfbStorage parent = entry.ParentPath.Length == 0 ? root : vba;
            if (HasEntry(parent, entry.Entry.Name))
            {
                continue;
            }

            if (entry.Entry.IsStorage)
            {
                DesignerStoragePreserver.Emit(new VbaDesignerStorage(entry.Entry, 0, 0), parent);
                continue;
            }

            CfbStreamEntry stream;
            try
            {
                stream = parent.AddStream(entry.Entry.Name);
            }
            catch (ArgumentException exception)
            {
                throw new InvalidOperationException(
                    "The preserved entry '" + MessageText.Sanitize(entry.Entry.Name) + "' has a name that a compound file cannot hold.",
                    exception);
            }

            stream.ClassId = entry.Entry.ClassId;
            stream.StateBits = entry.Entry.StateBits;
            stream.CreationTimeUtc = entry.Entry.CreationTimeUtc;
            stream.ModifiedTimeUtc = entry.Entry.ModifiedTimeUtc;
            stream.SetContent(entry.Entry.Content!);
        }

        if (droppedSignature)
        {
            VbaSignatureInvalidation.Report(scope);
        }
    }
}
