// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The dump of a PowerPoint 97-2003 file (T22.01.05, TR-PPT-002). It lives in its own file so that tools/PptDump/PptDump.cs, the file-based app
// with the command line, and tests/PowerSharp.Tests/Formats/Ppt/PptDumpSnapshotTests.cs compile the same code (the pattern of tools/CodeRegistry
// and tools/bombs). The reader types it uses are internal to the PowerSharp assembly, which makes its internals visible to both assemblies.
using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tools;

/// <summary>
/// Prints the structure of a PPT, PPS or POT file as stable text (TR-PPT-002): the stream list, the <c>Current User</c> atom, the user-edit chain
/// with every persist directory and the merged directory, the record tree of the <c>PowerPoint Document</c> and <c>Pictures</c> streams, and the
/// diagnostics of the reader.
/// </summary>
/// <remarks>
/// <para>
/// The format (version 1) is line oriented, ASCII only, has LF line endings and no value that depends on the machine, the culture, the time or
/// the directory of the file, so a dump of a file is the same everywhere and a round-trip test or a bug report can compare two dumps with a plain
/// text comparison. Sections start with a line in square brackets: <c>[streams]</c>, <c>[current-user]</c>, <c>[user-edits]</c>,
/// <c>[persist-directory]</c>, <c>[records PowerPoint Document]</c>, <c>[records Pictures]</c> and <c>[diagnostics]</c>. Offsets and record types are
/// hexadecimal with a <c>0x</c> prefix and a fixed width; counts and lengths are decimal. The record tree prints, for each record, its offset, the
/// name of its type, <c>type</c>, <c>ver</c> (<c>recVer</c>), <c>inst</c> (<c>recInstance</c>) and <c>len</c> (<c>recLen</c> as the file states it),
/// indented two spaces per level of nesting, and then the flags <c>clamped</c>, <c>unknown</c>, <c>misplaced</c> and <c>mismatch</c> that say what
/// the reader did with it.
/// </para>
/// <para>
/// The dump reads the user edits and the persist directory itself, tolerantly and with plain bounds checks, because it exists to show a damaged file
/// as it is: a chain that loops, an offset outside the stream or a missing <c>Current User</c> stream is printed, not repaired. Where the
/// <c>Current User</c> stream gives no usable user edit, it lists the user edits that a scan of the stream finds, the way the recovery of the load
/// pipeline would (FR-PPT-026), and follows the newest one whose persist directory is where a persist directory atom starts.
/// </para>
/// </remarks>
internal static class PptDumper
{
    /// <summary>The version of the output format, printed in the first line.</summary>
    internal const string FormatVersion = "1";

    private const ushort UserEditType = 0x0FF5;
    private const ushort CurrentUserType = 0x0FF6;
    private const ushort PersistDirectoryType = 0x1772;
    private const int UserEditMinimumLength = 0x1C;
    private const int UserEditEncryptedLength = 0x20;
    private const int ExitUsage = 2;

    private const string Usage = """
        Usage: dotnet run tools/PptDump/PptDump.cs -- <file.ppt|pps|pot> [--output <file>]

        Prints the stream list, the Current User atom, the user-edit chain, the persist directory and the record tree of a
        PowerPoint 97-2003 file as stable text (docs/dev/pptdump.md).

          --output <file>   write the dump to a file instead of the console (UTF-8, LF line endings)

        Exit codes: 0 dump written, 1 the file is not a readable presentation (the dump ends with an [error] section),
        2 usage error or the file cannot be read.
        """;

    /// <summary>Runs the command line.</summary>
    /// <param name="args">The arguments after the script name.</param>
    /// <param name="output">The console output.</param>
    /// <param name="error">The console error output.</param>
    /// <returns>The exit code: 0, 1 or 2.</returns>
    internal static int Run(string[] args, TextWriter output, TextWriter error)
    {
        string? path = null;
        string? outputPath = null;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--help" or "-h":
                    output.WriteLine(Usage);
                    return 0;
                case "--output" when i + 1 < args.Length:
                    outputPath = args[++i];
                    break;
                case var option when option.StartsWith("--", StringComparison.Ordinal):
                    error.WriteLine($"Unknown or incomplete argument: {option}");
                    return ExitUsage;
                default:
                    if (path is not null)
                    {
                        error.WriteLine("Only one file can be dumped at a time.");
                        return ExitUsage;
                    }

                    path = args[i];
                    break;
            }
        }

        if (path is null)
        {
            error.WriteLine(Usage);
            return ExitUsage;
        }

        try
        {
            using FileStream source = File.OpenRead(path);
            if (outputPath is null)
            {
                return Dump(source, Path.GetFileName(path), output) ? 0 : 1;
            }

            using var writer = new StreamWriter(outputPath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return Dump(source, Path.GetFileName(path), writer) ? 0 : 1;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error.WriteLine($"Cannot read or write a file: {exception.Message}");
            return ExitUsage;
        }
    }

    /// <summary>Writes the dump of a presentation.</summary>
    /// <param name="source">The seekable bytes of the compound file; the caller disposes it.</param>
    /// <param name="fileName">The name printed in the <c>file</c> line, and the extension that decides the format; no directory should be in it.</param>
    /// <param name="writer">The destination; it receives LF line endings whatever its <see cref="TextWriter.NewLine"/> is.</param>
    /// <returns><see langword="true"/> when the dump is complete; <see langword="false"/> when an <c>[error]</c> section ended it.</returns>
    internal static bool Dump(Stream source, string fileName, TextWriter writer)
    {
        var text = new DumpText(writer);
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(ResourceLimits.Server, reporter);

        text.Line("PptDump " + FormatVersion);
        text.Line("file: " + fileName);

        bool complete = true;
        try
        {
            using var file = CompoundFile.Open(source, scope);
            var set = PptStreamSet.Open(file, fileName, reporter);
            text.Line("format: " + set.Format);
            WriteStreams(text, set);

            byte[] document = ReadAll(set.PowerPointDocument);
            byte[]? currentUser = set.CurrentUser is null ? null : ReadAll(set.CurrentUser);
            var classifier = new RecordClassifier(reporter);

            long? currentEdit = WriteCurrentUser(text, currentUser);
            WriteUserEdits(text, document, currentEdit);
            WriteRecords(text, "PowerPoint Document", document, reporter, classifier, ref complete);
            if (set.Pictures is not null)
            {
                WriteRecords(text, "Pictures", ReadAll(set.Pictures), reporter, classifier, ref complete);
            }
        }
        catch (PowerSharpException exception)
        {
            WriteError(text, exception);
            complete = false;
        }

        WriteDiagnostics(text, sink);
        return complete;
    }

    // ---- [streams] ----

    private static void WriteStreams(DumpText text, PptStreamSet set)
    {
        text.Line("[streams]");
        text.Line("root class=" + FormatGuid(set.RootClassId));
        foreach (CfbEntry entry in set.File.Root.Entries)
        {
            WriteEntry(text, entry, 0, RoleOf(entry, set));
        }

        WriteAbsent(text, PptStreamSet.CurrentUserName, set.CurrentUser);
        WriteAbsent(text, PptStreamSet.PicturesName, set.Pictures);
        WriteAbsent(text, PptStreamSet.SummaryInformationName, set.SummaryInformation);
        WriteAbsent(text, PptStreamSet.DocumentSummaryInformationName, set.DocumentSummaryInformation);
    }

    private static void WriteAbsent(DumpText text, string name, CfbStreamEntry? stream)
    {
        if (stream is null)
        {
            text.Line("absent " + Quote(name));
        }
    }

    private static string RoleOf(CfbEntry entry, PptStreamSet set)
    {
        if (ReferenceEquals(entry, set.PowerPointDocument))
        {
            return "document";
        }

        if (ReferenceEquals(entry, set.CurrentUser))
        {
            return "current-user";
        }

        if (ReferenceEquals(entry, set.Pictures))
        {
            return "pictures";
        }

        if (ReferenceEquals(entry, set.SummaryInformation))
        {
            return "summary-information";
        }

        return ReferenceEquals(entry, set.DocumentSummaryInformation) ? "document-summary-information" : "preserved";
    }

    private static void WriteEntry(DumpText text, CfbEntry entry, int depth, string? role)
    {
        string indent = new(' ', depth * 2);
        string roleText = role is null ? string.Empty : " role=" + role;
        if (entry is CfbStorage storage)
        {
            text.Line(indent + "storage " + Quote(entry.Name) + " class=" + FormatGuid(entry.ClassId) + roleText);
            foreach (CfbEntry child in storage.Entries)
            {
                WriteEntry(text, child, depth + 1, null);
            }

            return;
        }

        text.Line(indent + "stream " + Quote(entry.Name) + " length=" + LengthOf((CfbStreamEntry)entry) + roleText);
    }

    private static string LengthOf(CfbStreamEntry stream)
    {
        try
        {
            return stream.Length.ToString(CultureInfo.InvariantCulture);
        }
        catch (PowerSharpException exception)
        {
            return "error(" + exception.Code.Value + ")";
        }
    }

    // ---- [current-user] ----

    // Returns offsetToCurrentEdit, or null when the stream is absent or too short to hold it.
    private static long? WriteCurrentUser(DumpText text, byte[]? data)
    {
        text.Line("[current-user]");
        if (data is null)
        {
            text.Line("absent");
            return null;
        }

        text.Line("length: " + data.Length.ToString(CultureInfo.InvariantCulture));
        if (!RecordHeader.TryRead(data, out RecordHeader header))
        {
            text.Line("truncated: no record header");
            return null;
        }

        text.Line("header: " + DescribeHeader(header));
        var cursor = new Cursor(data, RecordHeader.Size);
        long? currentEdit;
        if (!cursor.TryReadUInt32(out uint size))
        {
            text.Line("truncated: size");
            return null;
        }

        text.Line("size: " + Hex(size, 8));
        if (!cursor.TryReadUInt32(out uint token))
        {
            text.Line("truncated: headerToken");
            return null;
        }

        string tokenName = token switch
        {
            0xE391C05F => " (plain)",
            0xF3D1C4DF => " (encrypted)",
            _ => " (unknown)",
        };
        text.Line("headerToken: " + Hex(token, 8) + tokenName);
        if (!cursor.TryReadUInt32(out uint offset))
        {
            text.Line("truncated: offsetToCurrentEdit");
            return null;
        }

        currentEdit = offset;
        text.Line("offsetToCurrentEdit: " + Hex(offset, 8));
        if (!cursor.TryReadUInt16(out ushort nameLength) || !cursor.TryReadUInt16(out ushort finalVersion)
            || !cursor.TryReadByte(out byte major) || !cursor.TryReadByte(out byte minor) || !cursor.TryReadUInt16(out _))
        {
            text.Line("truncated: user name fields");
            return currentEdit;
        }

        text.Line("lenUserName: " + nameLength.ToString(CultureInfo.InvariantCulture));
        text.Line("docFinalVersion: " + Hex(finalVersion, 4));
        text.Line("majorVersion: " + major.ToString(CultureInfo.InvariantCulture));
        text.Line("minorVersion: " + minor.ToString(CultureInfo.InvariantCulture));
        if (!cursor.TryReadBytes(nameLength, out ReadOnlySpan<byte> ansi))
        {
            text.Line("truncated: ansiUserName");
            return currentEdit;
        }

        text.Line("ansiUserName: " + Quote(Encoding.Latin1.GetString(ansi)));
        if (!cursor.TryReadUInt32(out uint release))
        {
            text.Line("truncated: relVersion");
            return currentEdit;
        }

        text.Line("relVersion: " + release.ToString(CultureInfo.InvariantCulture));
        if (cursor.TryReadBytes(nameLength * 2, out ReadOnlySpan<byte> unicode))
        {
            text.Line("unicodeUserName: " + Quote(Encoding.Unicode.GetString(unicode)));
        }
        else
        {
            text.Line("unicodeUserName: absent");
        }

        return currentEdit;
    }

    // ---- [user-edits] and [persist-directory] ----

    private readonly record struct UserEdit(
        long Offset,
        RecordHeader Header,
        uint LastSlideIdRef,
        ushort Version,
        byte MinorVersion,
        byte MajorVersion,
        uint OffsetLastEdit,
        uint OffsetPersistDirectory,
        uint DocPersistIdRef,
        uint PersistIdSeed,
        ushort LastView,
        ushort Unused,
        uint? EncryptSessionPersistIdRef);

    private static void WriteUserEdits(DumpText text, byte[] document, long? currentEdit)
    {
        text.Line("[user-edits]");
        long start;
        if (currentEdit is long named && named != 0 && TryReadUserEdit(document, named, out _, out _))
        {
            start = named;
            text.Line("start: " + Hex(start, 8) + " (offsetToCurrentEdit)");
        }
        else
        {
            string why = currentEdit is null ? "no usable Current User" : "offsetToCurrentEdit " + Hex(currentEdit.Value, 8) + " is not a UserEditAtom";
            text.Line("start: none (" + why + ")");
            long? recovered = ScanForUserEdit(text, document);
            if (recovered is null)
            {
                text.Line("count: 0");
                text.Line("[persist-directory]");
                text.Line("empty");
                return;
            }

            start = recovered.Value;
            text.Line("start: " + Hex(start, 8) + " (recovery scan)");
        }

        var edits = new List<UserEdit>();
        var visited = new HashSet<long>();
        long offset = start;
        string end;
        while (true)
        {
            if (offset == 0)
            {
                end = "offsetLastEdit 0";
                break;
            }

            if (edits.Count >= PptLimits.Default.MaxUserEdits)
            {
                end = "limit of " + PptLimits.Default.MaxUserEdits.ToString(CultureInfo.InvariantCulture) + " user edits";
                break;
            }

            if (!visited.Add(offset))
            {
                end = "cycle at " + Hex(offset, 8);
                break;
            }

            if (!TryReadUserEdit(document, offset, out UserEdit edit, out string? problem))
            {
                end = problem ?? "invalid user edit";
                break;
            }

            edits.Add(edit);
            WriteUserEdit(text, document, edits.Count - 1, edit);
            offset = edit.OffsetLastEdit;
        }

        text.Line("count: " + edits.Count.ToString(CultureInfo.InvariantCulture));
        text.Line("chain end: " + end);
        WriteMergedDirectory(text, document, edits);
    }

    private static bool TryReadUserEdit(byte[] document, long offset, out UserEdit edit, out string? problem)
    {
        edit = default;
        problem = null;
        if (offset < 0 || offset > document.Length - RecordHeader.Size)
        {
            problem = "offset " + Hex(offset, 8) + " is outside the stream";
            return false;
        }

        _ = RecordHeader.TryRead(document.AsSpan((int)offset), out RecordHeader header);
        if (header.Type != UserEditType)
        {
            problem = "no UserEditAtom at " + Hex(offset, 8) + " (type " + Hex(header.Type, 4) + ")";
            return false;
        }

        long bodyLength = Math.Min(header.Length, document.Length - offset - RecordHeader.Size);
        if (bodyLength < UserEditMinimumLength)
        {
            problem = "UserEditAtom at " + Hex(offset, 8) + " is truncated";
            return false;
        }

        ReadOnlySpan<byte> body = document.AsSpan((int)offset + RecordHeader.Size, (int)bodyLength);
        uint? encrypt = bodyLength >= UserEditEncryptedLength ? BinaryPrimitives.ReadUInt32LittleEndian(body[28..]) : null;
        edit = new UserEdit(
            offset,
            header,
            BinaryPrimitives.ReadUInt32LittleEndian(body),
            BinaryPrimitives.ReadUInt16LittleEndian(body[4..]),
            body[6],
            body[7],
            BinaryPrimitives.ReadUInt32LittleEndian(body[8..]),
            BinaryPrimitives.ReadUInt32LittleEndian(body[12..]),
            BinaryPrimitives.ReadUInt32LittleEndian(body[16..]),
            BinaryPrimitives.ReadUInt32LittleEndian(body[20..]),
            BinaryPrimitives.ReadUInt16LittleEndian(body[24..]),
            BinaryPrimitives.ReadUInt16LittleEndian(body[26..]),
            encrypt);
        return true;
    }

    // Lists the UserEditAtom headers a byte scan finds and returns the highest one whose persist directory starts with a persist directory atom.
    private static long? ScanForUserEdit(DumpText text, byte[] document)
    {
        ReadOnlySpan<byte> pattern = [0x00, 0x00, 0xF5, 0x0F];
        var candidates = new List<(long Offset, bool Valid)>();
        int from = 0;
        while (from < document.Length - RecordHeader.Size && candidates.Count < PptLimits.Default.MaxUserEdits)
        {
            int found = document.AsSpan(from).IndexOf(pattern);
            if (found < 0)
            {
                break;
            }

            long position = from + found;
            from = (int)position + 1;
            if (position > document.Length - RecordHeader.Size)
            {
                break;
            }

            _ = RecordHeader.TryRead(document.AsSpan((int)position), out RecordHeader header);
            if (header.Length is not (UserEditMinimumLength or UserEditEncryptedLength) || !TryReadUserEdit(document, position, out UserEdit edit, out _))
            {
                continue;
            }

            candidates.Add((position, HasDirectoryHeader(document, edit.OffsetPersistDirectory)));
        }

        text.Line("recovery scan: " + candidates.Count.ToString(CultureInfo.InvariantCulture) + " candidates");
        long? selected = null;
        foreach ((long offset, bool valid) in candidates)
        {
            text.Line("  candidate " + Hex(offset, 8) + " directory=" + (valid ? "valid" : "invalid"));
            if (valid)
            {
                selected = offset;
            }
        }

        return selected;
    }

    private static bool HasDirectoryHeader(byte[] document, long offset)
    {
        return offset >= 0
            && offset <= document.Length - RecordHeader.Size
            && RecordHeader.TryRead(document.AsSpan((int)offset), out RecordHeader header)
            && header.Type == PersistDirectoryType;
    }

    private static void WriteUserEdit(DumpText text, byte[] document, int index, UserEdit edit)
    {
        text.Line("edit " + index.ToString(CultureInfo.InvariantCulture) + " offset=" + Hex(edit.Offset, 8));
        text.Line("  header: " + DescribeHeader(edit.Header));
        text.Line("  lastSlideIdRef: " + edit.LastSlideIdRef.ToString(CultureInfo.InvariantCulture));
        text.Line("  version: " + edit.Version.ToString(CultureInfo.InvariantCulture));
        text.Line("  minorVersion: " + edit.MinorVersion.ToString(CultureInfo.InvariantCulture));
        text.Line("  majorVersion: " + edit.MajorVersion.ToString(CultureInfo.InvariantCulture));
        text.Line("  offsetLastEdit: " + Hex(edit.OffsetLastEdit, 8));
        text.Line("  offsetPersistDirectory: " + Hex(edit.OffsetPersistDirectory, 8));
        text.Line("  docPersistIdRef: " + edit.DocPersistIdRef.ToString(CultureInfo.InvariantCulture));
        text.Line("  persistIdSeed: " + edit.PersistIdSeed.ToString(CultureInfo.InvariantCulture));
        text.Line("  lastView: " + edit.LastView.ToString(CultureInfo.InvariantCulture));
        text.Line("  unused: " + edit.Unused.ToString(CultureInfo.InvariantCulture));
        text.Line("  encryptSessionPersistIdRef: " + (edit.EncryptSessionPersistIdRef is uint session ? session.ToString(CultureInfo.InvariantCulture) : "absent"));

        if (!TryReadDirectory(document, edit.OffsetPersistDirectory, out RecordHeader header, out List<(uint Id, uint Count, uint[] Offsets)>? groups, out string? problem))
        {
            text.Line("  persist directory: " + problem);
            return;
        }

        text.Line("  persist directory: offset=" + Hex(edit.OffsetPersistDirectory, 8) + " " + DescribeHeader(header));
        foreach ((uint id, uint count, uint[] offsets) in groups!)
        {
            text.Line("    entry persistId=" + id.ToString(CultureInfo.InvariantCulture) + " count=" + count.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < offsets.Length; i++)
            {
                text.Line("      " + (id + (uint)i).ToString(CultureInfo.InvariantCulture) + " -> " + Hex(offsets[i], 8));
            }
        }
    }

    // Reads a PersistDirectoryAtom: groups of a persistId (20 bits) and a count (12 bits), then count offsets. A group that does not fit in the
    // atom ends the list, and the offsets that do fit are kept.
    private static bool TryReadDirectory(
        byte[] document,
        long offset,
        out RecordHeader header,
        out List<(uint Id, uint Count, uint[] Offsets)>? groups,
        out string? problem)
    {
        header = default;
        groups = null;
        problem = null;
        if (offset < 0 || offset > document.Length - RecordHeader.Size)
        {
            problem = "offset " + Hex(offset, 8) + " is outside the stream";
            return false;
        }

        _ = RecordHeader.TryRead(document.AsSpan((int)offset), out header);
        if (header.Type != PersistDirectoryType)
        {
            problem = "no PersistDirectoryAtom at " + Hex(offset, 8) + " (type " + Hex(header.Type, 4) + ")";
            return false;
        }

        long bodyLength = Math.Min(header.Length, document.Length - offset - RecordHeader.Size);
        var cursor = new Cursor(document.AsSpan((int)offset + RecordHeader.Size, (int)bodyLength).ToArray(), 0);
        groups = [];
        while (cursor.TryReadUInt32(out uint packed))
        {
            uint id = packed & 0xFFFFF;
            uint count = packed >> 20;
            var offsets = new List<uint>();
            for (uint i = 0; i < count && cursor.TryReadUInt32(out uint target); i++)
            {
                offsets.Add(target);
            }

            groups.Add((id, count, [.. offsets]));
        }

        return true;
    }

    private static void WriteMergedDirectory(DumpText text, byte[] document, List<UserEdit> edits)
    {
        text.Line("[persist-directory]");
        var merged = new SortedDictionary<uint, (uint Offset, int Edit)>();
        for (int e = 0; e < edits.Count; e++)
        {
            if (!TryReadDirectory(document, edits[e].OffsetPersistDirectory, out _, out List<(uint Id, uint Count, uint[] Offsets)>? groups, out _))
            {
                continue;
            }

            foreach ((uint id, _, uint[] offsets) in groups!)
            {
                for (int i = 0; i < offsets.Length; i++)
                {
                    merged.TryAdd(id + (uint)i, (offsets[i], e));
                }
            }
        }

        if (merged.Count == 0)
        {
            text.Line("empty");
            return;
        }

        foreach ((uint id, (uint target, int edit)) in merged)
        {
            text.Line(id.ToString(CultureInfo.InvariantCulture) + " -> " + Hex(target, 8) + " edit=" + edit.ToString(CultureInfo.InvariantCulture) + " record=" + DescribeRecordAt(document, target));
        }
    }

    private static string DescribeRecordAt(byte[] document, long offset)
    {
        if (offset > document.Length - RecordHeader.Size)
        {
            return "outside the stream";
        }

        _ = RecordHeader.TryRead(document.AsSpan((int)offset), out RecordHeader header);
        return TypeName(header.Type);
    }

    // ---- [records ...] ----

    private static void WriteRecords(DumpText text, string stream, byte[] data, DiagnosticsReporter reporter, RecordClassifier classifier, ref bool complete)
    {
        text.Line("[records " + stream + "]");
        var reader = new RecordReader(new ReadOnlySequence<byte>(data), reporter, stream);
        try
        {
            WriteTree(text, reader, classifier, reader.Root(), RecordTypeTable.RootParent);
        }
        catch (PowerSharpException exception)
        {
            WriteError(text, exception);
            complete = false;
        }

        text.Line("records: " + reader.RecordCount.ToString(CultureInfo.InvariantCulture));
    }

    private static void WriteTree(DumpText text, RecordReader reader, RecordClassifier classifier, RecordReader.RecordWalk walk, ushort parentType)
    {
        foreach (RecordEntry record in walk)
        {
            WriteRecord(text, reader, classifier, record, parentType);
            if (record.Header.IsContainer)
            {
                WriteTree(text, reader, classifier, reader.Children(record), record.Header.Type);
            }
        }
    }

    private static void WriteRecord(DumpText text, RecordReader reader, RecordClassifier classifier, in RecordEntry record, ushort parentType)
    {
        RecordHeader header = record.Header;
        var line = new StringBuilder();
        line.Append(' ', (record.Depth - 1) * 2);
        line.Append(Hex(record.Offset, 8)).Append(' ').Append(DescribeHeader(header));

        RecordPlacement placement = classifier.Classify(record, parentType);
        switch (placement)
        {
            case RecordPlacement.Unknown:
                line.Append(" unknown");
                break;
            case RecordPlacement.Misplaced:
                line.Append(" misplaced");
                break;
        }

        if (RecordTypeTable.TryGet(header.Type, out RecordTypeInfo info) && !RecordClassifier.CheckVersionAndInstance(reader, record, info))
        {
            line.Append(" mismatch(expected");
            if (info.ExpectedVersion is int version)
            {
                line.Append(" ver=").Append(version.ToString(CultureInfo.InvariantCulture));
            }

            if (info.ExpectedInstance is int instance && header.Instance != instance)
            {
                line.Append(" inst=").Append(instance.ToString(CultureInfo.InvariantCulture));
            }

            line.Append(')');
        }

        if (record.IsClamped)
        {
            line.Append(" clamped(body=").Append(record.BodyLength.ToString(CultureInfo.InvariantCulture)).Append(')');
        }

        text.Line(line.ToString());
    }

    // The name of the type, the type, and the three header fields: "RT_Document type=0x03E8 ver=15 inst=0 len=20".
    private static string DescribeHeader(RecordHeader header)
    {
        return TypeName(header.Type)
            + " type=" + Hex(header.Type, 4)
            + " ver=" + header.Version.ToString(CultureInfo.InvariantCulture)
            + " inst=" + header.Instance.ToString(CultureInfo.InvariantCulture)
            + " len=" + header.Length.ToString(CultureInfo.InvariantCulture);
    }

    private static string TypeName(ushort type)
    {
        return RecordTypeTable.TryGet(type, out RecordTypeInfo info) ? info.GetName() : "(unknown)";
    }

    // ---- [diagnostics] and [error] ----

    private static void WriteDiagnostics(DumpText text, CollectingDiagnosticsSink sink)
    {
        text.Line("[diagnostics]");
        if (sink.Diagnostics.Count == 0)
        {
            text.Line("none");
            return;
        }

        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            var line = new StringBuilder();
            line.Append(diagnostic.Code.Value).Append(' ').Append(diagnostic.Severity);
            if (diagnostic.Location is { PartName: { } part })
            {
                line.Append(' ').Append(Quote(part));
                if (diagnostic.Location.ByteOffset is long offset)
                {
                    line.Append(" @").Append(Hex(offset, 8));
                }
            }

            text.Line(line.ToString());
        }
    }

    private static void WriteError(DumpText text, PowerSharpException exception)
    {
        text.Line("[error]");
        text.Line(exception.Code.Value + ": " + exception.Message);
    }

    // ---- helpers ----

    private static byte[] ReadAll(CfbStreamEntry stream)
    {
        using Stream input = stream.OpenRead();
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Hex(long value, int width)
    {
        return "0x" + value.ToString("X" + width.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private static string FormatGuid(Guid value)
    {
        return value == Guid.Empty ? "none" : value.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
    }

    // A name or text in double quotes, with everything outside printable ASCII, the quote and the backslash as \uXXXX, so that the dump is ASCII.
    private static string Quote(string value)
    {
        var builder = new StringBuilder(value.Length + 2);
        builder.Append('"');
        foreach (char c in value)
        {
            if (c is >= ' ' and <= '~' and not '"' and not '\\')
            {
                builder.Append(c);
            }
            else
            {
                builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
            }
        }

        return builder.Append('"').ToString();
    }

    // Writes lines with LF endings, whatever the writer's NewLine is.
    private sealed class DumpText
    {
        private readonly TextWriter _writer;

        internal DumpText(TextWriter writer)
        {
            _writer = writer;
        }

        internal void Line(string text)
        {
            _writer.Write(text);
            _writer.Write('\n');
        }
    }

    // A forward-only little-endian reader that never reads past the end.
    private struct Cursor
    {
        private readonly byte[] _data;
        private int _position;

        internal Cursor(byte[] data, int position)
        {
            _data = data;
            _position = position;
        }

        internal bool TryReadBytes(int count, out ReadOnlySpan<byte> bytes)
        {
            if (count < 0 || count > _data.Length - _position)
            {
                bytes = default;
                return false;
            }

            bytes = _data.AsSpan(_position, count);
            _position += count;
            return true;
        }

        internal bool TryReadByte(out byte value)
        {
            if (!TryReadBytes(1, out ReadOnlySpan<byte> bytes))
            {
                value = 0;
                return false;
            }

            value = bytes[0];
            return true;
        }

        internal bool TryReadUInt16(out ushort value)
        {
            if (!TryReadBytes(2, out ReadOnlySpan<byte> bytes))
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt16LittleEndian(bytes);
            return true;
        }

        internal bool TryReadUInt32(out uint value)
        {
            if (!TryReadBytes(4, out ReadOnlySpan<byte> bytes))
            {
                value = 0;
                return false;
            }

            value = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            return true;
        }
    }
}
