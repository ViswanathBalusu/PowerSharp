// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Embedding;

/// <summary>
/// Decodes MicroType Express (MTX), the compression of Embedded OpenType font data with <c>TTEMBED_TTCOMPRESSED</c>, to a standard
/// sfnt font (W3C Member Submission "MicroType Express (MTX) Font Format", 2008; chapter 12 sections 3.6 and 6.18.2, FR-LYT-355).
/// </summary>
/// <remarks>
/// <para>
/// The data starts with a 10-byte header: the version (3 for MTX 1.0), the 24-bit copy limit of the compressor and the 24-bit offsets
/// of the second and third block, big-endian. Each of the three blocks is LZCOMP-compressed on its own: the font tables in the Compact
/// Table Format, the push data of the glyph programs and the rest of the glyph programs. The decoder decompresses them and rebuilds the
/// compact tables (<c>glyf</c> from the triplet, push and code streams, <c>loca</c>, <c>cvt </c>, <c>hdmx</c> and <c>VDMX</c>) into a
/// single sfnt font with tables in tag order and fresh checksums. The copy limit only bounds how far the compressor looked back; the
/// decoder keeps the whole history and ignores it.
/// </para>
/// <para>
/// Every size is checked before it is allocated: the decompressed blocks together, and the rebuilt font, may not exceed
/// <c>Font.MaxDecompressedSize</c> (256 MiB, and 100 times the MTX data). Malformed data reports PS1201 and throws
/// <see cref="CorruptDocumentException"/>; a version other than 1 to 3 or a collection throws <see cref="UnsupportedFormatException"/>.
/// A damaged <c>hdmx</c> or <c>VDMX</c> table is left out with PS1202. Output depends only on the input.
/// </para>
/// </remarks>
public static class MtxDecoder
{
    /// <summary>The length of the MicroType Express header in bytes.</summary>
    internal const int HeaderLength = 10;

    /// <summary>The version of MicroType Express 1.0.</summary>
    internal const byte CurrentVersion = 3;

    /// <summary>Decodes MicroType Express data to a standard sfnt font.</summary>
    /// <param name="mtx">The MicroType Express data: the font data of a compressed EOT file after the XOR obfuscation was undone.</param>
    /// <returns>The bytes of the sfnt font.</returns>
    /// <exception cref="CorruptDocumentException">The data is malformed or would decode to more than <c>Font.MaxDecompressedSize</c> (PS1201).</exception>
    /// <exception cref="UnsupportedFormatException">The version is not 1, 2 or 3, or the data holds a font collection (PS1201).</exception>
    public static byte[] Decode(ReadOnlySpan<byte> mtx)
    {
        return Decode(mtx, null);
    }

    /// <summary>Decodes MicroType Express data as <see cref="Decode(ReadOnlySpan{byte})"/> does and delivers its diagnostics to a sink.</summary>
    /// <param name="mtx">The MicroType Express data.</param>
    /// <param name="diagnostics">The sink that receives PS1201 (before the exception) and PS1202, or <see langword="null"/> to discard them.</param>
    /// <returns>The bytes of the sfnt font.</returns>
    /// <exception cref="CorruptDocumentException">The data is malformed or would decode to more than <c>Font.MaxDecompressedSize</c> (PS1201).</exception>
    /// <exception cref="UnsupportedFormatException">The version is not 1, 2 or 3, or the data holds a font collection (PS1201).</exception>
    public static byte[] Decode(ReadOnlySpan<byte> mtx, IDiagnosticsSink? diagnostics)
    {
        var reporter = new DiagnosticsReporter(diagnostics ?? DiagnosticsSinks.Null);
        return Decode(mtx, null, reporter);
    }

    /// <summary>Decodes MicroType Express data for the EOT decoder.</summary>
    /// <param name="mtx">The MicroType Express data.</param>
    /// <param name="name">The name of the font file for diagnostics, or <see langword="null"/>.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The bytes of the sfnt font.</returns>
    /// <exception cref="CorruptDocumentException">The data is malformed or exceeds a limit (PS1201, reported first).</exception>
    /// <exception cref="UnsupportedFormatException">The version is not 1, 2 or 3, or the data holds a collection (PS1201, reported first).</exception>
    internal static byte[] Decode(ReadOnlySpan<byte> mtx, string? name, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        FontFaults.RequireFileSize(reporter, name, mtx.Length);
        if (mtx.Length < HeaderLength)
        {
            FontFaults.ThrowUnusable(reporter, name, 0, "The MicroType Express data is shorter than its 10-byte header.");
        }

        byte version = mtx[0];
        if (version is 0 or > CurrentVersion)
        {
            FontFaults.ThrowUnsupported(
                reporter,
                name,
                0,
                "The MicroType Express version " + version.ToString(CultureInfo.InvariantCulture) + " is not supported; versions 1 to 3 are.");
        }

        int second = ReadUInt24(mtx[4..]);
        int third = ReadUInt24(mtx[7..]);
        if (second < HeaderLength || third < second || third > mtx.Length)
        {
            FontFaults.ThrowUnusable(reporter, name, 4, "The block offsets of the MicroType Express header are not in ascending order inside the data.");
        }

        var context = new MtxContext(reporter, name, mtx.Length);
        bool hasRunLengthFlag = version != 1;
        ReadOnlyMemory<byte> font = Lzcomp.Decompress(mtx[HeaderLength..second], hasRunLengthFlag, context, HeaderLength);
        ReadOnlyMemory<byte> push = Lzcomp.Decompress(mtx[second..third], hasRunLengthFlag, context, second);
        ReadOnlyMemory<byte> code = Lzcomp.Decompress(mtx[third..], hasRunLengthFlag, context, third);
        return CompactTables.Rebuild(font, push.Span, code.Span, context);
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data)
    {
        return (data[0] << 16) | (data[1] << 8) | data[2];
    }
}

/// <summary>The budget and the diagnostics of one MicroType Express font being decoded.</summary>
/// <param name="reporter">The reporter.</param>
/// <param name="name">The name of the font file, or <see langword="null"/>.</param>
/// <param name="compressedLength">The length of the MicroType Express data, which sets <c>Font.MaxDecompressedSize</c>.</param>
internal sealed class MtxContext(DiagnosticsReporter reporter, string? name, long compressedLength)
{
    private long _produced;

    /// <summary>Gets the most bytes that the rebuilt font may have.</summary>
    public long MaxOutput => TextLimits.MaxDecompressedBytes(compressedLength);

    /// <summary>Counts decompressed bytes before they are allocated; reports PS1201 and throws when all of them together exceed the limit.</summary>
    /// <param name="count">The number of bytes about to be allocated.</param>
    public void Produce(long count)
    {
        TextLimits.RequireDecompressedSize(reporter, name, compressedLength, _produced + count);
        _produced += count;
    }

    /// <summary>Requires that the rebuilt font, or a table of it, is within the limit; reports PS1201 and throws when it is not.</summary>
    /// <param name="size">The size in bytes.</param>
    public void RequireOutput(long size)
    {
        TextLimits.RequireDecompressedSize(reporter, name, compressedLength, size);
    }

    /// <summary>Reports PS1201 and throws <see cref="CorruptDocumentException"/>.</summary>
    /// <param name="offset">The offset in the MicroType Express data, or <see langword="null"/>.</param>
    /// <param name="reason">What is wrong, in one sentence.</param>
    [DoesNotReturn]
    public void Fail(long? offset, string reason)
    {
        FontFaults.ThrowUnusable(reporter, name, offset, reason);
    }

    /// <summary>Reports PS1201 and throws <see cref="UnsupportedFormatException"/>.</summary>
    /// <param name="reason">What is not supported, in one sentence.</param>
    [DoesNotReturn]
    public void Unsupported(string reason)
    {
        FontFaults.ThrowUnsupported(reporter, name, null, reason);
    }

    /// <summary>Reports PS1202: a fault that was repaired or a structure that is ignored.</summary>
    /// <param name="offset">The offset, or <see langword="null"/>.</param>
    /// <param name="structure">The structure, such as <c>MTX/hdmx</c>.</param>
    /// <param name="fault">The fault and what was done, in one sentence.</param>
    public void Repair(long? offset, string structure, string fault)
    {
        FontFaults.ReportFault(reporter, name, offset, structure, fault);
    }
}
