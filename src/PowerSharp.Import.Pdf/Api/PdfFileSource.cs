// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf;

/// <summary>Reads files into memory, where the objects of a file are found by their position (spec 31 FR-IMP-009).</summary>
internal static class PdfFileSource
{
    private const int Block = 81_920;

    /// <summary>Reads the rest of a stream; the limit is checked before each block is kept.</summary>
    /// <param name="pdf">The stream. It is not closed.</param>
    /// <param name="guard">Checks the limit and cancels.</param>
    /// <param name="limits">The limits.</param>
    /// <returns>The file.</returns>
    public static ReadOnlyMemory<byte> Read(Stream pdf, LimitGuard guard, PdfImportLimits limits)
    {
        using MemoryStream buffer = Open(pdf, guard, limits);
        byte[] block = new byte[Block];
        int read;
        while ((read = pdf.Read(block, 0, block.Length)) > 0)
        {
            Keep(buffer, block.AsSpan(0, read), guard, limits);
        }

        return buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
    }

    /// <summary>Reads the rest of a stream like <see cref="Read"/> without blocking.</summary>
    /// <param name="pdf">The stream. It is not closed.</param>
    /// <param name="guard">Checks the limit and cancels.</param>
    /// <param name="limits">The limits.</param>
    /// <param name="ct">A token that cancels.</param>
    /// <returns>The file.</returns>
    public static async ValueTask<ReadOnlyMemory<byte>> ReadAsync(Stream pdf, LimitGuard guard, PdfImportLimits limits, CancellationToken ct)
    {
        using MemoryStream buffer = Open(pdf, guard, limits);
        byte[] block = new byte[Block];
        int read;
        while ((read = await pdf.ReadAsync(block, ct).ConfigureAwait(false)) > 0)
        {
            Keep(buffer, block.AsSpan(0, read), guard, limits);
        }

        return buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
    }

    private static MemoryStream Open(Stream pdf, LimitGuard guard, PdfImportLimits limits)
    {
        long expected = pdf.CanSeek ? Math.Max(0, pdf.Length - pdf.Position) : 0;
        _ = guard.Check(limits[PdfLimitKind.MaxFileBytes], expected);
        return new MemoryStream((int)Math.Min(expected, Array.MaxLength));
    }

    private static void Keep(MemoryStream buffer, ReadOnlySpan<byte> data, LimitGuard guard, PdfImportLimits limits)
    {
        guard.ThrowIfCancellationRequested();
        _ = guard.Check(limits[PdfLimitKind.MaxFileBytes], buffer.Length + data.Length);
        buffer.Write(data);
    }
}
