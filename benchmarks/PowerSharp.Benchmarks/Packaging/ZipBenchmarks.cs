// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Benchmarks.Packaging;

/// <summary>
/// T06.14.01: the pre-scan of 100,000 entries (under 100 ms and 64 MB, NFR-PKG-001), the reading of 64 MB of Deflate data (at least 300 MB/s,
/// NFR-PKG-002), the raw copy of it (at least 1 GB/s and under 1 MB allocated, NFR-PKG-003) and a buffered write of it, whose allocations show
/// what the writer holds (NFR-PKG-004). The managed peak of the result is the memory of the pre-scan and of the write.
/// </summary>
internal static class ZipBenchmarks
{
    private const int Entries = 100_000;

    private const int PartBytes = 64 * 1024 * 1024;

    private static readonly ResourceLimits s_limits = ResourceLimits.TrustedDesktop with { MaxPackageEntries = 2 * Entries };

    public static IEnumerable<IBenchmark> Create()
    {
        var many = new Lazy<byte[]>(ManyEntries);
        var one = new Lazy<byte[]>(() => OnePart(Content()));
        var content = new Lazy<byte[]>(Content);

        yield return Micro.Of("pkg.zip.prescan.100k", "packaging", () => many.Value, static zip =>
        {
            using OperationScope scope = Scope();
            using var reader = ZipPackageReader.Open(new MemoryStream(zip), scope);
            if (reader.Entries.Count != Entries)
            {
                throw new InvalidOperationException("The pre-scan lost entries.");
            }
        }, "NFR-PKG-001");

        yield return Micro.Of("pkg.zip.deflate.read.64MB", "packaging", () => one.Value, static zip =>
        {
            using OperationScope scope = Scope();
            using var reader = ZipPackageReader.Open(new MemoryStream(zip), scope);
            using Stream part = reader.OpenEntry(reader.Entries[0]);
            part.CopyTo(Stream.Null, 81920);
        }, "NFR-PKG-002");

        yield return Micro.Of("pkg.zip.rawcopy.64MB", "packaging", () => Tuple.Create(one.Value, new MemoryStream(PartBytes)), static state =>
        {
            state.Item2.SetLength(0);
            using OperationScope scope = Scope();
            using var reader = ZipPackageReader.Open(new MemoryStream(state.Item1), scope);
            using var writer = new DeterministicZipWriter(state.Item2, ZipWriteOptions.Default, scope);
            using RawZipEntry raw = reader.OpenRawEntry(reader.Entries[0]);
            writer.CopyRawEntry(raw);
            writer.Finish();
        }, "NFR-PKG-003");

        yield return Micro.Of("pkg.zip.write.buffered.64MB", "packaging", () => content.Value, static data =>
        {
            using OperationScope scope = Scope();
            using var writer = new DeterministicZipWriter(Stream.Null, ZipWriteOptions.Default with { Mode = ZipWriteMode.Buffered }, scope);
            using (Stream entry = writer.CreateEntry("part.bin"))
            {
                for (int offset = 0; offset < data.Length; offset += 81920)
                {
                    entry.Write(data.AsSpan(offset, Math.Min(81920, data.Length - offset)));
                }
            }

            writer.Finish();
        }, "NFR-PKG-004");
    }

    public static OperationScope Scope()
    {
        return new OperationScope(s_limits, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static byte[] ManyEntries()
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            for (int i = 0; i < Entries; i++)
            {
                _ = zip.CreateEntry(string.Create(CultureInfo.InvariantCulture, $"ppt/slides/slide{i}.xml"), CompressionLevel.NoCompression);
            }
        }

        return output.ToArray();
    }

    private static byte[] Content()
    {
        var random = new Random(1);
        byte[] data = new byte[PartBytes];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)('a' + random.Next(8));
        }

        return data;
    }

    private static byte[] OnePart(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            using Stream entry = zip.CreateEntry("part.bin", CompressionLevel.Optimal).Open();
            entry.Write(data);
        }

        return output.ToArray();
    }
}
