// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Vba.Compression;
using PowerSharp.Vba.Dir;

namespace PowerSharp.Vba.Modules;

/// <summary>
/// Reads the <c>PROJECTMODULES</c> section of the <c>dir</c> stream and builds the modules of a project: it locates each module
/// stream, decompresses the source from <c>TextOffset</c>, decodes it with the project code page, normalizes the line endings and
/// resolves the module's kind (FR-VBA-023, FR-VBA-024, FR-VBA-040 to FR-VBA-043, FR-VBA-045, IR-VBA-002; [MS-OVBA] 2.3.4.2.3 and
/// 2.3.4.3).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ReadRecords"/> turns the records into <see cref="DirModuleRecord"/> values, <see cref="ReadSource"/> reads one module's
/// source, and <see cref="Read"/> does both for every module and returns the finished modules. The caller (the story that assembles the
/// project) runs <see cref="DirStreamReader.ReadProjectInformation"/> first, so that the code page is known, then the reader of the
/// references (T33.01.03), then this reader; it adds the modules to <see cref="VbaProject.Modules"/> with
/// <c>VbaModuleCollection.AddLoaded</c> and attaches the <c>PROJECT</c> stream's lists as <see cref="ProjectModuleDeclarations"/>.
/// </para>
/// <para>
/// If the cursor of the <c>dir</c> reader still stands in the references section, the reader steps over those records by their size
/// (every record of the section, nested ones included, is an id, a size and that many bytes) until it reaches <c>PROJECTMODULES</c>.
/// It discards them: parsing the references is the reader of T33.01.03's job and it leaves the cursor in front of the modules, which
/// makes the skipping a no-op.
/// </para>
/// <para>
/// The source is decoded and held as a string when the project is read. FR-VBA-004 would also defer a module's source to its first
/// access; the model type <see cref="VbaModule"/> holds the text itself, so that stays with the story that gives the model a lazy
/// source. <see cref="ReadSource"/> reads one module on its own for that. A module whose stream is missing, whose <c>TextOffset</c> lies at
/// or past the end of the stream, or that holds no source bytes there is an empty module (FR-VBA-043); the <c>PerformanceCache</c> in front
/// of <c>TextOffset</c> is never parsed (FR-VBA-040).
/// </para>
/// <para>
/// The module name is <c>MODULENAME</c>. When the source's <c>Attribute VB_Name</c> line names something else, the line is rewritten to
/// the module name and PS3304 is reported with the line (FR-VBA-042). A source without such a line is left as it is.
/// </para>
/// <para>
/// Failures: a record that overruns the <c>dir</c> stream is PS3303, and a module stream whose compression is corrupt or expands past
/// the source limit is PS3301, both <c>CorruptDocumentException</c>; more modules than <see cref="MaxModules"/>, or a module stream
/// longer than any compressed source of <see cref="MaxSourceBytes"/> can be, is a <c>ResourceLimitExceededException</c> (PS0511).
/// Nothing is allocated from a size before it is checked against the stream and the limits (FR-VBA-181), and cancellation is
/// honoured once per module (FR-VBA-185).
/// </para>
/// </remarks>
internal static class ModuleReader
{
    /// <summary>The most modules a project may have (FR-VBA-180). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const int MaxModules = 10_000;

    /// <summary>The most bytes the source of one module may have once decompressed (FR-VBA-180: 32 MiB). T33.10.01 moves the bound into the VBA limits.</summary>
    internal const long MaxSourceBytes = 32L * 1024 * 1024;

    /// <summary>The name of the limit of <see cref="MaxModules"/> in a limit failure.</summary>
    internal const string ModulesLimitName = "MaxVbaModules";

    /// <summary>The name of the limit of the compressed module stream in a limit failure.</summary>
    internal const string SourceLimitName = "MaxVbaModuleSourceBytes";

    private const int ChunkSize = VbaDecompressor.ChunkSize;
    private const int MaxChunkBytes = 4098;
    private const string VbaStoragePrefix = VbaProjectStorage.VbaStorageName + "/";

    /// <summary>
    /// Returns the most bytes a compressed container of at most <paramref name="maxSourceBytes"/> decompressed bytes can have: the
    /// signature byte and, per 4096-byte chunk, a header and at most 4096 stored bytes.
    /// </summary>
    /// <param name="maxSourceBytes">The decompressed bound.</param>
    /// <returns>The compressed bound.</returns>
    internal static long MaxCompressedBytes(long maxSourceBytes)
    {
        return 1 + (((maxSourceBytes + ChunkSize - 1) / ChunkSize) * MaxChunkBytes);
    }

    /// <summary>
    /// Reads the records of the <c>PROJECTMODULES</c> section, from the cursor to the terminator of the <c>dir</c> stream (which it
    /// leaves unread) or to the end of the stream (FR-VBA-023, FR-VBA-025).
    /// </summary>
    /// <param name="dir">The <c>dir</c> reader, whose project information was read.</param>
    /// <param name="scope">The operation scope, for the limit and cancellation.</param>
    /// <param name="maxModules">The most modules accepted, <see cref="MaxModules"/> by default.</param>
    /// <returns>The section.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="dir"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The project information of <paramref name="dir"/> was not read yet.</exception>
    /// <exception cref="CorruptDocumentException">A record overruns the stream (PS3303).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream has more modules than <paramref name="maxModules"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static DirModulesSection ReadRecords(DirStreamReader dir, OperationScope scope, int maxModules = MaxModules)
    {
        ArgumentNullException.ThrowIfNull(dir);
        ArgumentNullException.ThrowIfNull(scope);
        Encoding encoding = dir.Encoding;
        SkipToModules(dir);

        var section = new DirModulesSection();
        while (dir.TryPeekId(out ushort id) && id != DirRecordIds.Terminator)
        {
            if (id == ModuleRecordIds.Name)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                if (section.Modules.Count >= maxModules)
                {
                    scope.Diagnostics.ThrowLimitExceeded(
                        new LimitId(ModulesLimitName),
                        maxModules,
                        (long)section.Modules.Count + 1,
                        new DiagnosticLocation(PartName: DirStreamReader.DefaultPartName, ByteOffset: dir.Position));
                }

                section.Modules.Add(ReadModule(dir, encoding));
                continue;
            }

            DirRecord record = dir.ReadRecord();
            if (record.Id == DirRecordIds.Modules && section.DeclaredCount is null && record.Data.Length == sizeof(ushort))
            {
                section.DeclaredCount = BinaryPrimitives.ReadUInt16LittleEndian(record.Data.Span);
            }
            else if (record.Id == ModuleRecordIds.ProjectCookie && section.ProjectCookie is null && record.Data.Length == sizeof(ushort))
            {
                section.ProjectCookie = BinaryPrimitives.ReadUInt16LittleEndian(record.Data.Span);
            }
            else
            {
                section.UnknownRecords.Add(record.ToOwned());
            }
        }

        return section;
    }

    /// <summary>
    /// Reads the source of one module: the bytes of its stream from <paramref name="textOffset"/> are decompressed, decoded with the
    /// project code page and normalized to CR LF line endings (FR-VBA-040, FR-VBA-041, FR-VBA-043, FR-VBA-045). Attribute lines stay in
    /// the text.
    /// </summary>
    /// <param name="stream">The module stream, or <see langword="null"/> when the project has none, which gives an empty source.</param>
    /// <param name="textOffset">The length of the <c>PerformanceCache</c> in front of the compressed source.</param>
    /// <param name="encoding">The encoding of the project code page.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="partName">The part name for diagnostics, such as <c>VBA/Module1</c>.</param>
    /// <param name="maxSourceBytes">The most decompressed bytes accepted, <see cref="MaxSourceBytes"/> by default.</param>
    /// <returns>The source text; empty when the stream holds no source bytes at <paramref name="textOffset"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="encoding"/>, <paramref name="scope"/> or <paramref name="partName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxSourceBytes"/> is not positive or is above <see cref="MaxSourceBytes"/>.</exception>
    /// <exception cref="CorruptDocumentException">The compression of the source is corrupt or expands past <paramref name="maxSourceBytes"/> (PS3301), or the stream's sector chain is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The stream after <paramref name="textOffset"/> is longer than a source of <paramref name="maxSourceBytes"/> can compress to (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static string ReadSource(
        CfbStreamEntry? stream,
        uint textOffset,
        Encoding encoding,
        OperationScope scope,
        string partName,
        long maxSourceBytes = MaxSourceBytes)
    {
        ArgumentNullException.ThrowIfNull(encoding);
        using VbaDecompressedBuffer? buffer = ReadSourceBytes(stream, textOffset, scope, partName, maxSourceBytes);
        return buffer is null ? string.Empty : VbaSourceText.NormalizeLineEndings(encoding.GetString(buffer.Span));
    }

    /// <summary>Reads the source of one module as it is stored: the decompressed bytes in the project code page, with the line endings of the file.</summary>
    /// <param name="stream">The module stream, or <see langword="null"/> when the project has none.</param>
    /// <param name="textOffset">The length of the <c>PerformanceCache</c> in front of the compressed source.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="partName">The part name for diagnostics.</param>
    /// <param name="maxSourceBytes">The most decompressed bytes accepted.</param>
    /// <returns>The bytes, which the caller disposes, or <see langword="null"/> when the stream holds no source.</returns>
    /// <exception cref="CorruptDocumentException">The compression of the source is corrupt (PS3301), or the stream's sector chain is not valid (PS0671).</exception>
    /// <exception cref="ResourceLimitExceededException">The source is larger than <paramref name="maxSourceBytes"/> can compress to (PS0511).</exception>
    internal static VbaDecompressedBuffer? ReadSourceBytes(
        CfbStreamEntry? stream,
        uint textOffset,
        OperationScope scope,
        string partName,
        long maxSourceBytes = MaxSourceBytes)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSourceBytes);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxSourceBytes, MaxSourceBytes);
        scope.Cancellation.ThrowIfCancellationRequested();
        if (stream is null)
        {
            return null;
        }

        long length = stream.Length;
        if (textOffset >= length)
        {
            return null;
        }

        long remaining = length - textOffset;
        long maxCompressed = MaxCompressedBytes(maxSourceBytes);
        if (remaining > maxCompressed)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(SourceLimitName),
                maxCompressed,
                remaining,
                new DiagnosticLocation(PartName: partName, ByteOffset: textOffset));
        }

        // remaining is at most MaxCompressedBytes(32 MiB), so the array is sized from a checked value (FR-VBA-181).
        byte[] compressed = new byte[(int)remaining];
        using (Stream content = stream.OpenRead())
        {
            content.Seek(textOffset, SeekOrigin.Begin);
            content.ReadExactly(compressed);
        }

        try
        {
            return VbaDecompressor.Decompress(compressed, maxSourceBytes);
        }
        catch (InvalidDataException exception)
        {
            ThrowCorrupt(scope, partName, textOffset, exception);
            throw;
        }
    }

    /// <summary>
    /// Reads the module records and every module's source and builds the modules (FR-VBA-023, FR-VBA-024, FR-VBA-042). The modules are not
    /// attached to a project.
    /// </summary>
    /// <param name="dir">The <c>dir</c> reader, whose project information was read.</param>
    /// <param name="storage">The opened project, which holds the module streams and the designer storages.</param>
    /// <param name="declarations">The module lists of the <c>PROJECT</c> stream, or <see cref="ProjectModuleDeclarations.Empty"/> when the project has none.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The modules with their records, in <c>dir</c> order.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The project information of <paramref name="dir"/> was not read yet.</exception>
    /// <exception cref="CorruptDocumentException">A record overruns the <c>dir</c> stream (PS3303) or a module's compression is corrupt (PS3301).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <see cref="MaxModules"/> or <see cref="MaxSourceBytes"/> is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<ModuleReadResult> Read(
        DirStreamReader dir,
        VbaProjectStorage storage,
        ProjectModuleDeclarations declarations,
        OperationScope scope)
    {
        return ReadWithSection(dir, storage, declarations, scope, out _);
    }

    /// <summary>
    /// Reads the module records and every module's source and builds the modules, like
    /// <see cref="Read(DirStreamReader, VbaProjectStorage, ProjectModuleDeclarations, OperationScope)"/>, and also returns the
    /// section with its project cookie and the records that belong to no module, which the project writer re-emits (FR-VBA-025).
    /// </summary>
    /// <param name="dir">The <c>dir</c> reader, whose project information was read.</param>
    /// <param name="storage">The opened project, which holds the module streams and the designer storages.</param>
    /// <param name="declarations">The module lists of the <c>PROJECT</c> stream.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="section">The <c>PROJECTMODULES</c> section as read.</param>
    /// <returns>The modules with their records, in <c>dir</c> order.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The project information of <paramref name="dir"/> was not read yet.</exception>
    /// <exception cref="CorruptDocumentException">A record overruns the <c>dir</c> stream (PS3303) or a module's compression is corrupt (PS3301).</exception>
    /// <exception cref="ResourceLimitExceededException">A limit of <see cref="MaxModules"/> or <see cref="MaxSourceBytes"/> is exceeded (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static IReadOnlyList<ModuleReadResult> ReadWithSection(
        DirStreamReader dir,
        VbaProjectStorage storage,
        ProjectModuleDeclarations declarations,
        OperationScope scope,
        out DirModulesSection section)
    {
        ArgumentNullException.ThrowIfNull(dir);
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(declarations);
        ArgumentNullException.ThrowIfNull(scope);

        Encoding encoding = dir.Encoding;
        section = ReadRecords(dir, scope);
        var results = new List<ModuleReadResult>(section.Modules.Count);
        foreach (DirModuleRecord record in section.Modules)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            ModuleReadResult? result = Build(record, storage, declarations, encoding, scope);
            if (result is not null)
            {
                results.Add(result);
            }
        }

        return results;
    }

    private static ModuleReadResult? Build(
        DirModuleRecord record,
        VbaProjectStorage storage,
        ProjectModuleDeclarations declarations,
        Encoding encoding,
        OperationScope scope)
    {
        string? name = NameOf(record);
        if (name is null)
        {
            // A module with no name at all cannot be told from another and cannot be referred to; nothing is invented for it.
            return null;
        }

        CfbStreamEntry? stream = FindStream(storage, record, name);
        string partName = VbaStoragePrefix + (stream?.Name ?? FirstNonEmpty(record.StreamNameUnicode, record.StreamName) ?? name);
        string source = ReadSource(stream, record.TextOffset.GetValueOrDefault(), encoding, scope, partName);
        source = RepairVbName(source, name, partName, scope);

        CfbStorage? designer = FindDesignerStorage(storage, record, name);
        VbaModuleKind kind = ModuleKindResolver.Resolve(name, record.ModuleType, declarations, designer is not null);
        VbaModule module = kind switch
        {
            VbaModuleKind.Document => new VbaDocumentModule(name, source, declarations.TryGetDocumentCookie(name, out int cookie) ? cookie : null),
            VbaModuleKind.Designer => new VbaDesignerModule(name, source, DesignerStoragePreserver.Preserve(designer!, scope, designer!.Name)),
            VbaModuleKind.Class => new VbaClassModule(name, source),
            _ => new VbaStandardModule(name, source),
        };
        module.IsPrivate = record.IsPrivate;
        return new ModuleReadResult(module, record, stream?.Name);
    }

    private static string? NameOf(DirModuleRecord record)
    {
        return FirstNonEmpty(record.Name, record.NameUnicode, record.StreamNameUnicode, record.StreamName);
    }

    /// <summary>Finds the stream of a module.</summary>
    /// <param name="storage">The opened project.</param>
    /// <param name="record">The records of the module.</param>
    /// <returns>The stream, or <see langword="null"/> when the project has none for the module.</returns>
    internal static CfbStreamEntry? FindStream(VbaProjectStorage storage, DirModuleRecord record)
    {
        ArgumentNullException.ThrowIfNull(storage);
        ArgumentNullException.ThrowIfNull(record);
        return NameOf(record) is { } name ? FindStream(storage, record, name) : null;
    }

    // The module stream is found by its stream name; the Unicode name is the exact one, the MBCS name goes through the code page and can
    // differ, and a stream named like the module is how producers that write no stream name record lay it out.
    private static CfbStreamEntry? FindStream(VbaProjectStorage storage, DirModuleRecord record, string moduleName)
    {
        foreach (string? candidate in (ReadOnlySpan<string?>)[record.StreamNameUnicode, record.StreamName, moduleName])
        {
            if (!string.IsNullOrEmpty(candidate) && storage.VbaStorage.GetStream(candidate) is { } stream)
            {
                return stream;
            }
        }

        return null;
    }

    // The designer storage of a module is the storage of the root that is named like the module's stream, or like the module, and that
    // chapter 33 does not map (FR-VBA-044, FR-VBA-005): a storage of the root other than VBA. Names compare as the compound file compares them.
    private static CfbStorage? FindDesignerStorage(VbaProjectStorage storage, DirModuleRecord record, string moduleName)
    {
        foreach (string? candidate in (ReadOnlySpan<string?>)[record.StreamNameUnicode, record.StreamName, moduleName])
        {
            if (!string.IsNullOrEmpty(candidate)
                && storage.File.Root.GetStorage(candidate) is { } found
                && !ReferenceEquals(found, storage.VbaStorage))
            {
                return found;
            }
        }

        return null;
    }

    private static string? FirstNonEmpty(string? first, string? second, string? third = null, string? fourth = null)
    {
        foreach (string? candidate in (ReadOnlySpan<string?>)[first, second, third, fourth])
        {
            if (!string.IsNullOrEmpty(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    // ---- Module records ----

    // Steps over the records in front of PROJECTMODULES by their size. A reference record, nested ones included, is an id, a size and
    // that many bytes, so no knowledge of the references is needed to find the first module record.
    private static void SkipToModules(DirStreamReader dir)
    {
        while (dir.TryPeekId(out ushort id)
            && id != DirRecordIds.Modules
            && id != DirRecordIds.Terminator
            && id != ModuleRecordIds.ProjectCookie
            && id != ModuleRecordIds.Name)
        {
            dir.ReadRecord();
        }
    }

    // Reads one module: MODULENAME, which the caller has seen, and the records up to MODULETERMINATOR, the next MODULENAME or the
    // terminator of the stream. A module that ends without its terminator is still a module.
    private static DirModuleRecord ReadModule(DirStreamReader dir, Encoding encoding)
    {
        DirRecord first = dir.ReadRecord();
        var module = new DirModuleRecord { Offset = first.Offset };
        Accept(module, first, encoding);
        while (dir.TryPeekId(out ushort id) && id != DirRecordIds.Terminator && id != ModuleRecordIds.Name)
        {
            DirRecord record = dir.ReadRecord();
            if (record.Id == ModuleRecordIds.Terminator)
            {
                break;
            }

            if (!Accept(module, record, encoding))
            {
                module.UnknownRecords.Add(record.ToOwned());
            }
        }

        return module;
    }

    // Stores the record in its field. A record that is not recognised, is repeated or has a size its id does not allow is refused.
    private static bool Accept(DirModuleRecord module, DirRecord record, Encoding encoding)
    {
        ReadOnlySpan<byte> data = record.Data.Span;
        switch (record.Id)
        {
            case ModuleRecordIds.Name when module.Name is null:
                module.Name = encoding.GetString(data);
                return true;
            case ModuleRecordIds.NameUnicode when module.NameUnicode is null:
                module.NameUnicode = DecodeUnicode(data);
                return true;
            case ModuleRecordIds.StreamName when module.StreamName is null:
                module.StreamName = encoding.GetString(data);
                return true;
            case ModuleRecordIds.StreamNameUnicode when module.StreamNameUnicode is null:
                module.StreamNameUnicode = DecodeUnicode(data);
                return true;
            case ModuleRecordIds.DocString when module.DocString is null:
                module.DocString = encoding.GetString(data);
                return true;
            case ModuleRecordIds.DocStringUnicode when module.DocStringUnicode is null:
                module.DocStringUnicode = DecodeUnicode(data);
                return true;
            default:
                return AcceptFixed(module, record, data);
        }
    }

    private static bool AcceptFixed(DirModuleRecord module, DirRecord record, ReadOnlySpan<byte> data)
    {
        switch (record.Id)
        {
            case ModuleRecordIds.Offset when module.TextOffset is null && data.Length == sizeof(uint):
                module.TextOffset = BinaryPrimitives.ReadUInt32LittleEndian(data);
                return true;
            case ModuleRecordIds.HelpContext when module.HelpContext is null && data.Length == sizeof(uint):
                module.HelpContext = BinaryPrimitives.ReadInt32LittleEndian(data);
                return true;
            case ModuleRecordIds.Cookie when module.Cookie is null && data.Length == sizeof(ushort):
                module.Cookie = BinaryPrimitives.ReadUInt16LittleEndian(data);
                return true;
            case ModuleKindResolver.ProceduralModuleType or ModuleKindResolver.ClassModuleType when module.ModuleType is null:
                module.ModuleType = record.Id;
                return true;
            case ModuleRecordIds.ReadOnly when !module.IsReadOnly:
                module.IsReadOnly = true;
                return true;
            case ModuleRecordIds.Private when !module.IsPrivate:
                module.IsPrivate = true;
                return true;
            default:
                return false;
        }
    }

    // An odd size cannot be UTF-16: the last byte is dropped rather than the record refused.
    private static string DecodeUnicode(ReadOnlySpan<byte> data)
    {
        return Encoding.Unicode.GetString(data[..(data.Length & ~1)]);
    }

    // ---- The VB_Name attribute ----

    // Rewrites the Attribute VB_Name line when it names something other than the module (FR-VBA-042). Only the first such line counts.
    private static string RepairVbName(string source, string moduleName, string partName, OperationScope scope)
    {
        int lineStart = 0;
        int lineNumber = 1;
        while (lineStart < source.Length)
        {
            int newline = source.IndexOf('\n', lineStart);
            int lineEnd = newline < 0 ? source.Length : newline;
            int contentEnd = lineEnd > lineStart && source[lineEnd - 1] == '\r' ? lineEnd - 1 : lineEnd;
            if (TryReadVbName(source.AsSpan(lineStart, contentEnd - lineStart), out int valueStart, out string? declared))
            {
                if (string.Equals(declared, moduleName, StringComparison.Ordinal))
                {
                    return source;
                }

                scope.Diagnostics.Report(
                    DiagnosticDescriptors.ModuleNameAndVBNameDiffer,
                    new DiagnosticLocation(PartName: partName, Line: lineNumber));
                return string.Concat(
                    source[..(lineStart + valueStart)],
                    " \"",
                    moduleName.Replace("\"", "\"\"", StringComparison.Ordinal),
                    "\"",
                    source[contentEnd..]);
            }

            if (newline < 0)
            {
                break;
            }

            lineStart = newline + 1;
            lineNumber++;
        }

        return source;
    }

    // Matches [space] Attribute [space] VB_Name [space] = value, ignoring case as VBA does. valueStart is the index after the '='.
    private static bool TryReadVbName(ReadOnlySpan<char> line, out int valueStart, [NotNullWhen(true)] out string? value)
    {
        valueStart = 0;
        value = null;
        int position = SkipBlanks(line, 0);
        if (!TakeWord(line, ref position, "Attribute"))
        {
            return false;
        }

        int afterAttribute = position;
        position = SkipBlanks(line, position);
        if (position == afterAttribute || !TakeWord(line, ref position, "VB_Name"))
        {
            return false;
        }

        position = SkipBlanks(line, position);
        if (position >= line.Length || line[position] != '=')
        {
            return false;
        }

        valueStart = position + 1;
        value = ParseValue(line[valueStart..].Trim());
        return true;
    }

    private static int SkipBlanks(ReadOnlySpan<char> line, int position)
    {
        while (position < line.Length && line[position] is ' ' or '\t')
        {
            position++;
        }

        return position;
    }

    private static bool TakeWord(ReadOnlySpan<char> line, ref int position, string word)
    {
        if (line.Length - position < word.Length || !line.Slice(position, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        position += word.Length;
        return true;
    }

    // "Name" with "" for a quote inside; an unquoted value is taken as it is.
    private static string ParseValue(ReadOnlySpan<char> text)
    {
        if (text.Length >= 2 && text[0] == '"' && text[^1] == '"')
        {
            return text[1..^1].ToString().Replace("\"\"", "\"", StringComparison.Ordinal);
        }

        return text.ToString();
    }

    [DoesNotReturn]
    private static void ThrowCorrupt(OperationScope scope, string partName, uint textOffset, InvalidDataException exception)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.VBACompressionStreamCorrupt;
        var location = new DiagnosticLocation(PartName: partName, ByteOffset: textOffset);
        scope.Diagnostics.ReportAndThrow(
            descriptor,
            new CorruptDocumentException(descriptor.Code, exception.Message, location, exception),
            location);
    }
}
