// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Risk;

/// <summary>
/// Computes the <see cref="OleRiskFlags"/> of an OLE object from its signatures, names and storage contents (spec 32 section 4.13, T32.12.02, FR-SEC-210
/// to FR-SEC-212).
/// </summary>
/// <remarks>
/// <para>
/// Nothing is run, activated or written to disk, and at most <see cref="MaxPayloadBytes"/> bytes of a payload are read. What cannot be examined within
/// that, because it is damaged, encrypted, of an unknown form or too large, gets <see cref="OleRiskFlags.NotFullyChecked"/> together with whatever was found
/// before; it is never reported as <see cref="OleRiskFlags.None"/>.
/// </para>
/// <para>
/// An object is looked into one level deep: the part itself, the <c>\1Ole10Native</c> file, or the <c>Package</c> stream in it. Objects that an embedded
/// document embeds in turn are not examined.
/// </para>
/// </remarks>
internal static class OleRiskClassifier
{
    /// <summary>The most bytes that are read of one payload (FR-SEC-212).</summary>
    internal const int MaxPayloadBytes = 64 * 1024;

    private const int SignatureBytes = 20;
    private const int MaxStorageEntries = 4096;

    // The streams of the root storage that hold a document of another format as a whole.
    private static readonly string[] s_documentStreams = ["Package", "EmbeddedOdf", "CONTENTS"];

    /// <summary>Classifies the source of an OLE object.</summary>
    /// <param name="source">The embedded data or the link.</param>
    /// <param name="scope">The operation: limits and cancellation.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags Classify(OleObjectSource source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        switch (source)
        {
            case LinkedOle link:
                return ClassifyLink(link.Target.OriginalString);
            case EmbeddedOle { Data: var data }:
                if (data.Risk is not { } flags)
                {
                    flags = data.Part is { } part ? ClassifyPart(part, scope) : ClassifyStored(data, scope);
                    data.Risk = flags;
                }

                return flags;
            default:
                return OleRiskFlags.NotFullyChecked;
        }
    }

    /// <summary>Classifies the target of a linked object.</summary>
    /// <param name="target">The target as written. It is not opened.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags ClassifyLink(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Length == 0 || target[0] == '#')
        {
            return OleRiskFlags.None;
        }

        // The extension of a path; the host of a URL (example.com) is none. An item of the file may follow behind an exclamation mark.
        string path = target;
        int authority = target.IndexOf("://", StringComparison.Ordinal);
        if (authority >= 0)
        {
            int end = target.AsSpan(authority + 3).IndexOfAny('?', '#');
            string rest = end < 0 ? target[(authority + 3)..] : target.Substring(authority + 3, end);
            int slash = rest.IndexOfAny(['/', '\\']);
            path = slash < 0 ? string.Empty : Uri.UnescapeDataString(rest[slash..]);
        }

        OleRiskFlags flags = OleRiskFlags.LinkedToExternalPath | RiskFileNames.Classify(path);
        for (int item = path.IndexOf('!', StringComparison.Ordinal); item >= 0; item = path.IndexOf('!', item + 1))
        {
            flags |= RiskFileNames.Classify(path[..item]);
        }

        return flags;
    }

    /// <summary>Classifies the bytes of an embedded part.</summary>
    /// <param name="content">The seekable bytes, from position 0. The stream is not closed.</param>
    /// <param name="scope">The operation: limits and cancellation.</param>
    /// <param name="bytesRead">How many bytes were read.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags Classify(Stream content, OperationScope scope, out int bytesRead)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(scope);
        var payload = new RiskReadBudget(content, MaxPayloadBytes);
        OleRiskFlags flags = OleRiskFlags.None;
        Examine(payload, 0, content.Length, isObject: true, scope, ref flags);
        bytesRead = payload.BytesRead;
        return flags;
    }

    /// <summary>
    /// Classifies an object like <see cref="Classify(OleObjectSource, OperationScope)"/> and, when that did not see everything because the directory of a container is
    /// behind the first bytes of its part, once more with the whole part in the blob store. For a removal, which must not miss a program that can be found.
    /// </summary>
    /// <param name="source">The content.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags ClassifyWhole(OleObjectSource source, OperationScope scope)
    {
        OleRiskFlags flags = Classify(source, scope);
        return (flags & OleRiskFlags.NotFullyChecked) != 0 && source is EmbeddedOle { Data: { Part: not null } data } ? flags | ClassifyStored(data, scope) : flags;
    }

    /// <summary>
    /// Classifies a part of the loaded file without the blob store, which reads the whole part for its hash. A compressed part can only be read from its start: of a
    /// container whose directory is behind the first <see cref="MaxPayloadBytes"/> bytes the flags say what those bytes show, and <see cref="OleRiskFlags.NotFullyChecked"/>.
    /// </summary>
    /// <param name="part">The part.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags ClassifyPart(OpcPart part, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(scope);
        using Stream content = part.OpenRead();
        if (content.CanSeek)
        {
            return Classify(content, scope, out _);
        }

        if (part.Length is { } length)
        {
            return ClassifyHead(content, length, scope);
        }

        // Without a length the first bytes tell whether they are all. If not, the end is somewhere behind them.
        byte[] first = new byte[MaxPayloadBytes + 1];
        int read = content.ReadAtLeast(first, first.Length, throwOnEndOfStream: false);
        using var bytes = new MemoryStream(first, 0, read, writable: false);
        return ClassifyHead(bytes, read < first.Length ? read : int.MaxValue, scope);
    }

    /// <summary>Classifies content that can only be read from its start.</summary>
    /// <param name="content">The content.</param>
    /// <param name="length">Its length.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags ClassifyHead(Stream content, long length, OperationScope scope)
    {
        using var stream = new RiskHeadStream(content, length, MaxPayloadBytes);
        OleRiskFlags flags = Classify(stream, scope, out _);
        if (!stream.IsExceeded)
        {
            return flags;
        }

        flags |= OleRiskFlags.NotFullyChecked;
        try
        {
            ReadOnlyMemory<byte> head = stream.ReadHead();
            return flags | (head.Span.StartsWith(CompoundFileSignature) ? RiskHeadScanner.ClassifyCompoundFile(head, length) : RiskHeadScanner.ClassifyArchive(head, scope));
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
        {
            return flags;
        }
    }

    /// <summary>Classifies a packaged file by its names and its first bytes.</summary>
    /// <param name="package">What its header says.</param>
    /// <returns>The flags.</returns>
    internal static OleRiskFlags ClassifyPackage(Ole10NativePackage package)
    {
        return ClassifyNames(package) | ClassifySignature(package.DataPrefix.Span);
    }

    private static OleRiskFlags ClassifyNames(Ole10NativePackage package)
    {
        // The two forms can name different files, and which one a consumer uses is its own affair.
        OleRiskFlags flags = package.IsCut ? OleRiskFlags.NotFullyChecked : OleRiskFlags.None;
        foreach (string? name in (string?[])
            [package.Label, package.SourcePath, package.TemporaryPath, package.UnicodeLabel, package.UnicodeSourcePath, package.UnicodeTemporaryPath])
        {
            flags |= RiskFileNames.Classify(name);
        }

        return flags;
    }

    private static OleRiskFlags ClassifyStored(OleEmbeddedData data, OperationScope scope)
    {
        if (data.Home is not { } home || !home.Blobs.TryGet(data.Data, out IBlobSource? blob))
        {
            return OleRiskFlags.NotFullyChecked;
        }

        using Stream content = blob.OpenRead();
        return Classify(content, scope, out _);
    }

    // Every way out of the readers that is not a result means that something was not seen.
    private static void Examine(RiskReadBudget payload, long start, long length, bool isObject, OperationScope scope, ref OleRiskFlags flags)
    {
        scope.Cancellation.ThrowIfCancellationRequested();
        try
        {
            Span<byte> head = stackalloc byte[(int)Math.Min(length, SignatureBytes)];
            payload.Position = start;
            payload.ReadExactly(head);
            flags |= ClassifySignature(head);
            if (head.StartsWith("PK\u0003\u0004"u8) || head.StartsWith("PK\u0005\u0006"u8) || head.StartsWith("PK\u0007\u0008"u8))
            {
                flags |= ZipRiskScanner.Classify(payload, start, length, scope);
            }
            else if (head.StartsWith(CompoundFileSignature))
            {
                ExamineStorage(payload, start, length, isObject, scope, ref flags);
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or PowerSharpException)
        {
            flags |= OleRiskFlags.NotFullyChecked;
        }
    }

    private static ReadOnlySpan<byte> CompoundFileSignature => [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    // The class identifier of a shell link, behind the size of its header.
    private static ReadOnlySpan<byte> ShellLinkSignature => [0x4C, 0, 0, 0, 0x01, 0x14, 0x02, 0, 0, 0, 0, 0, 0xC0, 0, 0, 0, 0, 0, 0, 0x46];

    private static OleRiskFlags ClassifySignature(ReadOnlySpan<byte> head)
    {
        if (head.StartsWith("MZ"u8) || head.StartsWith("\u007FELF"u8))
        {
            return OleRiskFlags.Executable;
        }

        if (head.StartsWith("Rar!\u001A\u0007"u8) || head.StartsWith((ReadOnlySpan<byte>)[0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C]) || head.StartsWith("MSCF"u8))
        {
            return OleRiskFlags.Archive;
        }

        if (head.StartsWith(ShellLinkSignature))
        {
            return OleRiskFlags.Shortcut;
        }

        // Mach-O of 32 and 64 bits in both byte orders, and its universal files, of which one shares its number with the Java class file.
        return head.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(head) is 0xFEEDFACE or 0xFEEDFACF or 0xCEFAEDFE or 0xCFFAEDFE or 0xCAFEBABE or 0xBEBAFECA or 0xCAFEBABF or 0xBFBAFECA
            ? OleRiskFlags.Executable
            : OleRiskFlags.None;
    }

    private static void ExamineStorage(RiskReadBudget payload, long start, long length, bool isObject, OperationScope scope, ref OleRiskFlags flags)
    {
        // The container is read from position 0; an embedded one needs a stream that starts with it.
        using Stream? window = start == 0 && length == payload.Length ? null : new RiskWindow(payload, start, length);
        using CompoundFile? file = OleEmbeddedData.TryOpen(window ?? payload);
        if (file is null)
        {
            flags |= OleRiskFlags.NotFullyChecked;
            return;
        }

        flags |= ExamineTree(file.Root);

        // An encrypted document shows nothing, and the binary PowerPoint format keeps its VBA project inside of its document stream.
        if (file.Root.GetStream("EncryptedPackage") is not null || file.Root.GetStream("PowerPoint Document") is not null)
        {
            flags |= OleRiskFlags.NotFullyChecked;
        }

        if (!isObject)
        {
            return;
        }

        if (file.Root.GetStream(Ole10NativeStream.Name) is { } native)
        {
            bool isPackage = file.Root.ClassId == Guid.Empty || file.Root.ClassId == PackageObjectWriter.PackageClassId;
            ExamineNative(native, isPackage, payload, scope, ref flags);
        }

        foreach (string name in s_documentStreams)
        {
            if (file.Root.GetStream(name) is { } document)
            {
                ExamineStream(document, payload, 0, null, scope, ref flags);
            }
        }
    }

    private static OleRiskFlags ExamineTree(CfbStorage root)
    {
        OleRiskFlags flags = OleRiskFlags.None;
        var pending = new Stack<CfbStorage>();
        pending.Push(root);
        int entries = 0;
        while (pending.TryPop(out CfbStorage? storage))
        {
            foreach (CfbEntry entry in storage.Entries)
            {
                if (++entries > MaxStorageEntries)
                {
                    return flags | OleRiskFlags.NotFullyChecked;
                }

                if (IsVba(entry))
                {
                    flags |= OleRiskFlags.MacroEnabledDocument;
                }

                if (entry is CfbStorage child)
                {
                    pending.Push(child);
                }
            }
        }

        return flags;
    }

    // [MS-OVBA] 2.2.1: a project has a storage VBA with a stream _VBA_PROJECT; Word keeps it in Macros and Excel in _VBA_PROJECT_CUR.
    private static bool IsVba(CfbEntry entry)
    {
        return entry is CfbStorage
            ? string.Equals(entry.Name, "VBA", StringComparison.OrdinalIgnoreCase) || string.Equals(entry.Name, "_VBA_PROJECT_CUR", StringComparison.OrdinalIgnoreCase)
            : string.Equals(entry.Name, "_VBA_PROJECT", StringComparison.OrdinalIgnoreCase);
    }

    private static void ExamineNative(CfbStreamEntry entry, bool isPackage, RiskReadBudget payload, OperationScope scope, ref OleRiskFlags flags)
    {
        Ole10NativePackage? package;
        using (Stream stream = entry.OpenRead())
        {
            package = Ole10NativeReader.Read(stream);
        }

        if (package is null)
        {
            // The native data of another OLE 1.0 class is its size and its bytes. Of a package that cannot be read the names are not known.
            flags |= isPackage ? OleRiskFlags.NotFullyChecked : OleRiskFlags.None;
            ExamineStream(entry, payload, sizeof(uint), null, scope, ref flags);
            return;
        }

        flags |= ClassifyNames(package);
        ExamineStream(entry, payload, package.DataOffset, package.DataLength, scope, ref flags);
    }

    // The bytes of the entry come through the container and so through the budget of the payload; what is counted twice here is not read twice.
    private static void ExamineStream(CfbStreamEntry entry, RiskReadBudget payload, long start, long? length, OperationScope scope, ref OleRiskFlags flags)
    {
        using Stream stream = entry.OpenRead();
        long available = Math.Max(stream.Length - start, 0);
        Examine(new RiskReadBudget(stream, payload.Remaining), start, Math.Min(length ?? available, available), isObject: false, scope, ref flags);
    }

    // A read-only part of the payload.
    private sealed class RiskWindow(Stream inner, long start, long length) : Stream
    {
        private long _position;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => length;

        public override long Position
        {
            get => _position;
            set
            {
                ArgumentOutOfRangeException.ThrowIfNegative(value);
                _position = value;
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int count = (int)Math.Min(buffer.Length, Math.Max(length - _position, 0));
            if (count == 0)
            {
                return 0;
            }

            inner.Position = start + _position;
            int read = inner.Read(buffer[..count]);
            _position += read;
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = offset + (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? _position : length);
            return _position;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }
    }
}
