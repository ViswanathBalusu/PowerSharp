// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>
/// Fills in the <c>/ByteRange</c> and <c>/Contents</c> of the signatures of a finished file (spec 27 section 6.16 steps 2 to 4). The file is in a spool, in memory
/// or a temporary file, whatever the output is (FR-PDF-468); the values are laid over it when it is read, so nothing is sought and a failed signature leaves no file.
/// </summary>
/// <param name="file">The file, whose placeholders are written.</param>
internal sealed class ByteRangePatcher(PackageSpool file)
{
    private const int ChunkLength = 64 * 1024;

    private readonly List<(long Offset, byte[] Bytes)> _patches = [];

    /// <summary>Gets the length of the file.</summary>
    public long Length => file.Length;

    /// <summary>Sets the byte range to the whole file as it is now, without the contents of the signature.</summary>
    /// <param name="signature">The places of the signature.</param>
    public void PatchRange(in SignaturePlaceholder signature)
    {
        string range = string.Create(CultureInfo.InvariantCulture, $"[0 {signature.ContentsOffset} {signature.ContentsEnd} {file.Length - signature.ContentsEnd}");
        _patches.Add((signature.RangeOffset, Encoding.ASCII.GetBytes(range.PadRight(SignaturePlaceholder.RangeLength - 1) + "]")));
    }

    /// <summary>Hashes what the byte range covers.</summary>
    /// <param name="signature">The places of the signature, whose range is set.</param>
    /// <param name="hash">The hash.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The digest.</returns>
    public byte[] Hash(in SignaturePlaceholder signature, HashAlgorithmName hash, CancellationToken ct)
    {
        using var digest = IncrementalHash.CreateHash(hash);
        using Stream stream = file.OpenRead();
        byte[] buffer = new byte[ChunkLength];
        long position = 0;
        while (position < file.Length)
        {
            ct.ThrowIfCancellationRequested();
            if (position == signature.ContentsOffset)
            {
                position = signature.ContentsEnd;
            }

            long end = position < signature.ContentsOffset ? signature.ContentsOffset : file.Length;
            int count = (int)Math.Min(end - position, buffer.Length);
            Read(stream, position, buffer.AsSpan(0, count));
            digest.AppendData(buffer, 0, count);
            position += count;
        }

        return digest.GetHashAndReset();
    }

    /// <summary>Sets the contents of a signature; the zeros after it stay.</summary>
    /// <param name="signature">The places of the signature.</param>
    /// <param name="contents">The DER structure.</param>
    /// <param name="reporter">Receives <c>PS2738</c>, or <see langword="null"/>.</param>
    /// <exception cref="PdfExportException"><c>PS2738</c>: the structure is larger than the room for it (FR-PDF-467).</exception>
    public void PatchContents(in SignaturePlaceholder signature, ReadOnlySpan<byte> contents, DiagnosticsReporter? reporter)
    {
        if (contents.Length > signature.ReservedBytes)
        {
            PdfExportException.Throw(
                reporter,
                DiagnosticDescriptors.SignatureDoesNotFitReservedSpace,
                string.Create(CultureInfo.InvariantCulture, $"It has {contents.Length} bytes and the room is {signature.ReservedBytes}; set ReservedContentsBytes to at least {contents.Length}."));
        }

        _patches.Add((signature.ContentsOffset + 1, Encoding.ASCII.GetBytes(Convert.ToHexString(contents))));
    }

    /// <summary>Copies the file with its signatures.</summary>
    /// <param name="output">The output.</param>
    /// <param name="ct">A token that cancels the work.</param>
    public void CopyTo(Stream output, CancellationToken ct)
    {
        using Stream stream = file.OpenRead();
        byte[] buffer = new byte[ChunkLength];
        for (long position = 0; position < file.Length; position += buffer.Length)
        {
            ct.ThrowIfCancellationRequested();
            int count = (int)Math.Min(file.Length - position, buffer.Length);
            Read(stream, position, buffer.AsSpan(0, count));
            output.Write(buffer, 0, count);
        }
    }

    /// <summary>Copies the file with its signatures.</summary>
    /// <param name="output">The output, which sees only asynchronous calls.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>A task for the copy.</returns>
    public async Task CopyToAsync(Stream output, CancellationToken ct)
    {
        using Stream stream = file.OpenRead();
        byte[] buffer = new byte[ChunkLength];
        for (long position = 0; position < file.Length; position += buffer.Length)
        {
            int count = (int)Math.Min(file.Length - position, buffer.Length);
            Read(stream, position, buffer.AsSpan(0, count));
            await output.WriteAsync(buffer.AsMemory(0, count), ct).ConfigureAwait(false);
        }
    }

    private void Read(Stream stream, long position, Span<byte> destination)
    {
        stream.Position = position;
        stream.ReadExactly(destination);
        foreach ((long offset, byte[] bytes) in _patches)
        {
            long first = Math.Max(offset, position);
            long end = Math.Min(offset + bytes.Length, position + destination.Length);
            if (first < end)
            {
                bytes.AsSpan((int)(first - offset), (int)(end - first)).CopyTo(destination[(int)(first - position)..]);
            }
        }
    }
}
