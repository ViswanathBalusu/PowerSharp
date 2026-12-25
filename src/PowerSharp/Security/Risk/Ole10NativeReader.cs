// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;

namespace PowerSharp.Security.Risk;

/// <summary>What a <c>\001Ole10Native</c> stream of an OLE package says. The names are untrusted data of the document (FR-SEC-211).</summary>
/// <param name="Label">The first string: in the observed files the name of the source file. A caption given for the icon is not stored here.</param>
/// <param name="SourcePath">The second string: the full path of the file that was packaged.</param>
/// <param name="TemporaryPath">The path under a temporary folder that the stream names for the data.</param>
/// <param name="DataLength">The length of the packaged file in bytes, checked against the stream.</param>
/// <param name="DataPrefix">The first bytes of the packaged file, at most <see cref="Ole10NativeReader.MaxDataPrefixBytes"/>.</param>
internal sealed record Ole10NativePackage(string Label, string SourcePath, string TemporaryPath, long DataLength, ReadOnlyMemory<byte> DataPrefix)
{
    /// <summary>Gets where the data of the packaged file starts in the stream.</summary>
    public long DataOffset { get; init; }

    /// <summary>Gets the four bytes between the source path and the temporary path, whose meaning is unknown (<c>00 00 03 00</c> in the observed files).</summary>
    public ReadOnlyMemory<byte> UnknownBytes { get; init; }

    /// <summary>Gets the label of the optional Unicode trailer, or <see langword="null"/> without a complete trailer.</summary>
    public string? UnicodeLabel { get; init; }

    /// <summary>Gets the source path of the optional Unicode trailer, or <see langword="null"/> without a complete trailer.</summary>
    public string? UnicodeSourcePath { get; init; }

    /// <summary>Gets the temporary path of the optional Unicode trailer, or <see langword="null"/> without a complete trailer.</summary>
    public string? UnicodeTemporaryPath { get; init; }

    /// <summary>Gets a value that tells whether the trailer was not read, because it lies behind the bytes that may be read.</summary>
    public bool IsCut { get; init; }
}

/// <summary>
/// Reads the <c>\001Ole10Native</c> stream of an OLE 1.0 native package (spec 32 SR-SEC-014): the total size, a 2-byte marker, the file name and the
/// full source path as null-terminated ANSI strings, four unknown bytes, the length-prefixed temporary path (its count includes the terminator), the
/// data size, the data and the optional Unicode trailer (temporary path, label and source path, each a count of UTF-16 code units and the units,
/// without a terminator).
/// </summary>
/// <remarks>
/// <para>
/// The layout is not taken from a specification. It was observed (ADR-0006) in five packages that PowerPoint 16.0 build 20625 (Office 2019) embedded
/// from text files made for the purpose: with and without an icon, empty and 5000 bytes long, with names inside and outside the ANSI code page. The
/// total size was always the stream length less four, the marker <c>02 00</c> (required here; its meaning is unknown), the four unknown bytes
/// <c>00 00 03 00</c>, and nothing followed the trailer. The ANSI strings used the code page of the writing machine (1252), which the stream does not
/// name and which loses other characters; the Unicode trailer kept them.
/// </para>
/// <para>
/// Every length is checked against what the stream still holds before anything is allocated, strings are bounded and only a prefix of the data is
/// read into memory. The stream is hostile input: what does not fit the layout gives <see langword="null"/> and never an exception. A damaged or
/// incomplete Unicode trailer is ignored, because the ANSI values before it are complete. ANSI strings are decoded as Windows-1252.
/// </para>
/// </remarks>
internal static class Ole10NativeReader
{
    /// <summary>The longest name or path that is accepted, in characters.</summary>
    internal const int MaxStringLength = 32_767;

    /// <summary>The most bytes of the packaged file that are kept.</summary>
    internal const int MaxDataPrefixBytes = 4096;

    private const int SizeBytes = sizeof(uint);
    private const ushort PackageType = 2;

    /// <summary>Reads the stream from its current position.</summary>
    /// <param name="stream">The stream; it must be seekable, its length bounds every value. It is not closed.</param>
    /// <returns>The package, or <see langword="null"/> when the stream is truncated or is not a package.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="stream"/> cannot seek.</exception>
    internal static Ole10NativePackage? Read(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if (!stream.CanSeek)
        {
            throw new ArgumentException("The stream must be seekable.", nameof(stream));
        }

        Span<byte> word = stackalloc byte[SizeBytes];
        if (!TryReadUInt32(stream, word, stream.Length - stream.Position, out uint total))
        {
            return null;
        }

        // The total size counts the bytes after its field; everything is checked against it and it against the stream.
        long left = stream.Length - stream.Position;
        if (total > left)
        {
            return null;
        }

        long end = stream.Position + total;
        if (!TryReadExactly(stream, word[..sizeof(ushort)], end - stream.Position)
            || BinaryPrimitives.ReadUInt16LittleEndian(word) != PackageType)
        {
            return null;
        }

        Encoding ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252) ?? Encoding.Latin1;
        string? label = ReadTerminated(stream, ansi, end);
        string? sourcePath = label is null ? null : ReadTerminated(stream, ansi, end);

        // Four bytes of unknown meaning: kept, not interpreted.
        if (sourcePath is null || !TryReadExactly(stream, word, end - stream.Position))
        {
            return null;
        }

        byte[] unknown = word.ToArray();
        string? temporaryPath = ReadPrefixed(stream, word, ansi, 1, end);
        if (temporaryPath is null || !TryReadUInt32(stream, word, end - stream.Position, out uint dataLength) || dataLength > end - stream.Position)
        {
            return null;
        }

        byte[] prefix = new byte[(int)Math.Min(dataLength, MaxDataPrefixBytes)];
        long dataStart = stream.Position;
        if (!TryReadExactly(stream, prefix, end - stream.Position))
        {
            return null;
        }

        stream.Position = dataStart + dataLength;
        var package = new Ole10NativePackage(label!, sourcePath, temporaryPath, dataLength, prefix) { UnknownBytes = unknown, DataOffset = dataStart };

        string? unicodePath, unicodeLabel, unicodeSource;
        try
        {
            unicodePath = ReadPrefixed(stream, word, Encoding.Unicode, sizeof(char), end);
            unicodeLabel = unicodePath is null ? null : ReadPrefixed(stream, word, Encoding.Unicode, sizeof(char), end);
            unicodeSource = unicodeLabel is null ? null : ReadPrefixed(stream, word, Encoding.Unicode, sizeof(char), end);
        }
        catch (RiskReadBudgetException)
        {
            // These names are behind the data. The others are known, and they are worth more than nothing.
            return package with { IsCut = true };
        }

        return unicodeSource is null
            ? package
            : package with { UnicodeTemporaryPath = unicodePath, UnicodeLabel = unicodeLabel, UnicodeSourcePath = unicodeSource };
    }

    private static bool TryReadExactly(Stream stream, Span<byte> buffer, long available)
    {
        return buffer.Length <= available && stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
    }

    private static bool TryReadUInt32(Stream stream, Span<byte> word, long available, out uint value)
    {
        value = 0;
        if (!TryReadExactly(stream, word, available))
        {
            return false;
        }

        value = BinaryPrimitives.ReadUInt32LittleEndian(word);
        return true;
    }

    // A string that ends with a zero byte, within the limit and before the end of the package.
    private static string? ReadTerminated(Stream stream, Encoding encoding, long end)
    {
        var bytes = new MemoryStream();
        while (stream.Position < end && bytes.Length <= MaxStringLength)
        {
            int next = stream.ReadByte();
            if (next < 0)
            {
                return null;
            }

            if (next == 0)
            {
                return encoding.GetString(bytes.GetBuffer(), 0, (int)bytes.Length);
            }

            bytes.WriteByte((byte)next);
        }

        return null;
    }

    // A count of code units and the units; a terminator that the count includes is dropped.
    private static string? ReadPrefixed(Stream stream, Span<byte> word, Encoding encoding, int unitBytes, long end)
    {
        if (!TryReadUInt32(stream, word, end - stream.Position, out uint count) || count > MaxStringLength + 1L)
        {
            return null;
        }

        int length = (int)count * unitBytes;
        if (length > end - stream.Position)
        {
            return null;
        }

        byte[] bytes = new byte[length];
        return TryReadExactly(stream, bytes, end - stream.Position) ? encoding.GetString(bytes).TrimEnd('\0') : null;
    }
}
