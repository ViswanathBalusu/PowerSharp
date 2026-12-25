// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.IO;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Benchmarks.Limits;

/// <summary>
/// T05.14.02: the decompression of 16 MB of Deflate data, bare and under <see cref="DecompressionMonitorStream"/> and
/// <see cref="LimitedReadStream"/> (NFR-DIA-005: under 2 % slower).
/// </summary>
internal static class MonitoredStreamBenchmarks
{
    private const int Size = 16 * 1024 * 1024;

    public static IEnumerable<IBenchmark> Create()
    {
        var compressed = new Lazy<byte[]>(Compress);
        yield return Micro.Of("diag.stream.deflate.raw", "diagnostics", () => compressed.Value, static data =>
        {
            using var inflate = new DeflateStream(new MemoryStream(data), CompressionMode.Decompress);
            Drain(inflate);
        }, "NFR-DIA-005");
        yield return Micro.Of("diag.stream.deflate.monitored", "diagnostics", () => compressed.Value, static data =>
        {
            using ResourceBudget budget = BudgetBenchmarks.Budget();
            var counted = new CountingStream(new MemoryStream(data));
            using var monitored = new DecompressionMonitorStream(new DeflateStream(counted, CompressionMode.Decompress), counted, budget, Size);
            using var limited = new LimitedReadStream(monitored, Size, LimitIds.MaxEntryUncompressedBytes, budget.Diagnostics);
            Drain(limited);
        }, "NFR-DIA-005");
    }

    private static void Drain(Stream stream)
    {
        byte[] buffer = new byte[81920];
        long total = 0;
        for (int read; (read = stream.Read(buffer)) > 0;)
        {
            total += read;
        }

        if (total != Size)
        {
            throw new InvalidOperationException("The stream is short.");
        }
    }

    // Text-like data that compresses about three to one, as XML of slides does.
    private static byte[] Compress()
    {
        var random = new Random(1);
        byte[] data = new byte[Size];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)('a' + random.Next(8));
        }

        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }
}
