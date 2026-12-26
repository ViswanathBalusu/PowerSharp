// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Charts;

namespace PowerSharp.Benchmarks.Charts;

/// <summary>Loading a deck whose chart has 10 series of 1,000 points, and reading the chart (NFR-CHM-001, NFR-CHM-002).</summary>
public static class ChartLoadBenchmarks
{
    /// <summary>Measures.</summary>
    /// <returns>Milliseconds and allocated bytes of one load.</returns>
    public static (double Milliseconds, long Bytes) Measure()
    {
        byte[] package = CreatePackage(10, 1000);
        double time = ChartBenchmarkDecks.Median(5, () => Load(package));
        long before = GC.GetAllocatedBytesForCurrentThread();
        Load(package);
        return (time, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    /// <summary>Builds the saved deck.</summary>
    /// <param name="series">The series of its chart; 0 for a slide without a chart.</param>
    /// <param name="points">The points of each series.</param>
    /// <returns>The package.</returns>
    public static byte[] CreatePackage(int series, int points = 1)
    {
        using Presentation source = ChartBenchmarkDecks.Create(1, Math.Max(series, 1), points);
        if (series == 0)
        {
            source.Slides[0].Shapes.Shapes.Clear();
        }

        return ChartBenchmarkDecks.Save(source);
    }

    /// <summary>Loads a deck and reads its chart, if it has one.</summary>
    /// <param name="package">The package.</param>
    public static void Load(byte[] package)
    {
        using var presentation = Presentation.Load(new MemoryStream(package));
        foreach (ChartFrame frame in presentation.Slides[0].Shapes.Descendants().OfType<ChartFrame>())
        {
            _ = frame.Chart.Series.Count;
        }
    }

    /// <summary>Loads a deck, reads its chart, and counts the bytes of the embedded workbook that were read for it (NFR-CHM-002).</summary>
    /// <param name="package">The package.</param>
    /// <returns>The bytes, which must be 0.</returns>
    public static long CountWorkbookBytes(byte[] package)
    {
        ArgumentNullException.ThrowIfNull(package);
        package = MoveWorkbookToFront(package);
        using var zip = new ZipArchive(new MemoryStream(package));
        ZipArchiveEntry workbook = zip.Entries.Single(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal));

        // The local header of 30 bytes, the name and the content; other parts can hold the name too.
        ReadOnlySpan<byte> name = Encoding.ASCII.GetBytes(workbook.FullName);
        int start = package.AsSpan().IndexOf(name);
        while (!package.AsSpan(start - 30, 4).SequenceEqual("PK\u0003\u0004"u8))
        {
            start += name.Length + package.AsSpan(start + name.Length).IndexOf(name);
        }

        start += name.Length;
        using var stream = new WatchedStream(package, start, start + (int)workbook.CompressedLength);
        using var presentation = Presentation.Load(stream);
        _ = ChartBenchmarkDecks.ChartOf(presentation).Series.Count;
        return stream.BytesRead;
    }

    // The search for the end record of the archive reads its last 64 KB, whatever is there. The workbook, which is written last, must not be: the other parts, not compressed, are longer.
    private static byte[] MoveWorkbookToFront(byte[] package)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries.OrderByDescending(static entry => entry.FullName.StartsWith("ppt/embeddings/", StringComparison.Ordinal)))
            {
                using Stream content = entry.Open();
                using Stream copy = target.CreateEntry(entry.FullName, CompressionLevel.NoCompression).Open();
                content.CopyTo(copy);
            }
        }

        return output.ToArray();
    }

    // Counts what is read of one range.
    private sealed class WatchedStream(byte[] content, int start, int end) : Stream
    {
        private readonly MemoryStream _content = new(content, writable: false);

        public long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _content.Length;

        public override long Position
        {
            get => _content.Position;
            set => _content.Position = value;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            long from = _content.Position;
            int read = _content.Read(buffer);
            BytesRead += Math.Max(0, Math.Min(end, from + read) - Math.Max(start, from));
            return read;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _content.Seek(offset, origin);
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
