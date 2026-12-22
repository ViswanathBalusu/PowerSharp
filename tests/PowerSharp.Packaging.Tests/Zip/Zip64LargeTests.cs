// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Zip;

/// <summary>
/// The Zip64 tests (T06.12.05, TR-PKG-004): an entry above 4 GiB, more than 65,535 entries and each <see cref="Zip64Mode"/>, every archive verified
/// with <see cref="ZipArchive"/>. The small variants lower the threshold of the writer and run everywhere. The tests with an entry above 4 GiB
/// run only when the environment variable <c>POWERSHARP_NIGHTLY</c> is <c>1</c> (the nightly workflow sets it); they keep the archive in a sparse
/// stream that stores only the pages with a byte other than zero, so that they use neither the disk nor gigabytes of memory.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-PKG-004")]
public sealed class Zip64LargeTests
{
    private const long LargeLength = (4L * 1024 * 1024 * 1024) + 12_345;
    private const int ManyEntries = 70_000;

    public TestContext TestContext { get; set; } = null!;

    // ---- small variants ----

    [TestMethod]
    [DataRow(Zip64Mode.IfNecessary, ZipWriteMode.Buffered)]
    [DataRow(Zip64Mode.IfNecessary, ZipWriteMode.Streaming)]
    [DataRow(Zip64Mode.Always, ZipWriteMode.Buffered)]
    [DataRow(Zip64Mode.Always, ZipWriteMode.Streaming)]
    public void SizesAndOffsetsAboveALoweredThreshold_ReadBackThroughZipArchive(Zip64Mode mode, ZipWriteMode writeMode)
    {
        using var output = new MemoryStream();
        Write(output, new ZipWriteOptions { Zip64 = mode, Mode = writeMode, CompressionLevel = 0 }, threshold: 1_000, ("large.bin", 5_000), ("after.bin", 10));

        AssertEntries(output, ("large.bin", 5_000), ("after.bin", 10));
    }

    [TestMethod]
    [DataRow(ZipWriteMode.Buffered)]
    [DataRow(ZipWriteMode.Streaming)]
    public void Never_AnEntryAtTheLoweredThreshold_FailsWithPs0620(ZipWriteMode writeMode)
    {
        var options = new ZipWriteOptions { Zip64 = Zip64Mode.Never, Mode = writeMode, CompressionLevel = 0 };

        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => Write(Stream.Null, options, threshold: 1_000, ("large.bin", 5_000)));

        Assert.AreEqual("PS0620", exception.Code.Value);
    }

    // ---- more than 65,535 entries ----

    [TestMethod]
    [DataRow(Zip64Mode.IfNecessary)]
    [DataRow(Zip64Mode.Always)]
    [Timeout(TestTimeouts.Slow)]
    public void SeventyThousandEntries_ReadBackThroughZipArchive(Zip64Mode mode)
    {
        using var output = new MemoryStream();
        WriteMany(output, mode, ManyEntries);

        output.Position = 0;
        using var zip = new ZipArchive(output, ZipArchiveMode.Read, leaveOpen: true);
        Assert.HasCount(ManyEntries, zip.Entries);
        for (int i = 0; i < ManyEntries; i += 1_111)
        {
            using Stream content = zip.Entries[i].Open();
            using var reader = new StreamReader(content);
            Assert.AreEqual(EntryName(i), zip.Entries[i].FullName);
            Assert.AreEqual(i.ToString(CultureInfo.InvariantCulture), reader.ReadToEnd());
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Never_The65536thEntry_FailsWithPs0620()
    {
        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => WriteMany(Stream.Null, Zip64Mode.Never, ushort.MaxValue + 1));

        Assert.AreEqual("PS0620", exception.Code.Value);
    }

    // ---- entries above 4 GiB (nightly) ----

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [DataRow(Zip64Mode.IfNecessary)]
    [DataRow(Zip64Mode.Always)]
    [Timeout(TestTimeouts.Slow)]
    public void StoredEntryAbove4GiB_Streaming_ReadsBackThroughZipArchive(Zip64Mode mode)
    {
        RequireNightly();
        using var output = new SparseStream();

        // The second entry starts beyond 4 GiB, so its offset needs Zip64 too.
        Write(output, new ZipWriteOptions { Zip64 = mode, Mode = ZipWriteMode.Streaming, CompressionLevel = 0 }, threshold: null, ("large.bin", LargeLength), ("after.bin", 10));

        Assert.IsGreaterThan(LargeLength, output.Length);
        Assert.IsLessThan(64 * 1024 * 1024, output.AllocatedBytes, "The sparse stream stores only what is not zero.");
        AssertEntries(output, ("large.bin", LargeLength), ("after.bin", 10));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void DeflatedEntryAbove4GiB_Buffered_ReadsBackThroughZipArchive()
    {
        RequireNightly();
        using var output = new SparseStream();

        Write(output, new ZipWriteOptions { CompressionLevel = 1 }, threshold: null, ("large.bin", LargeLength), ("after.bin", 10));

        AssertEntries(output, ("large.bin", LargeLength), ("after.bin", 10));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void Never_AnEntryAbove4GiB_FailsWithPs0620()
    {
        RequireNightly();
        var options = new ZipWriteOptions { Zip64 = Zip64Mode.Never, Mode = ZipWriteMode.Streaming, CompressionLevel = 0 };

        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => Write(Stream.Null, options, threshold: null, ("large.bin", LargeLength)));

        Assert.AreEqual("PS0620", exception.Code.Value);
    }

    // ---- helpers ----

    private static void RequireNightly()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("POWERSHARP_NIGHTLY"), "1", StringComparison.Ordinal))
        {
            Assert.Inconclusive("Runs in the nightly workflow only; set POWERSHARP_NIGHTLY=1 to run it.");
        }
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.TrustedDesktop, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    // The content of an entry: zeros, with the last byte 0x5A so that a truncated or shifted entry does not pass.
    private void Write(Stream output, ZipWriteOptions options, long? threshold, params (string Name, long Length)[] entries)
    {
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, options, scope);
        if (threshold is { } value)
        {
            writer.Zip64Threshold = value;
        }

        byte[] zeros = new byte[64 * 1024];
        foreach ((string name, long length) in entries)
        {
            using Stream entry = writer.CreateEntry(name);
            long left = length - 1;
            while (left > 0)
            {
                TestContext.CancellationToken.ThrowIfCancellationRequested();
                int count = (int)Math.Min(left, zeros.Length);
                entry.Write(zeros, 0, count);
                left -= count;
            }

            entry.WriteByte(0x5A);
        }

        writer.Finish();
    }

    private void AssertEntries(Stream archive, params (string Name, long Length)[] expected)
    {
        archive.Position = 0;
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, leaveOpen: true);
        CollectionAssert.AreEqual(expected.Select(static e => e.Name).ToArray(), zip.Entries.Select(static e => e.FullName).ToArray());
        byte[] buffer = new byte[64 * 1024];
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].Length, zip.Entries[i].Length, expected[i].Name);
            using Stream content = zip.Entries[i].Open();
            long read = 0;
            int count;
            while ((count = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                TestContext.CancellationToken.ThrowIfCancellationRequested();
                int zeros = (int)Math.Min(count, expected[i].Length - 1 - read);
                Assert.AreEqual(-1, buffer.AsSpan(0, zeros).IndexOfAnyExcept((byte)0), expected[i].Name);
                read += count;
                if (read == expected[i].Length)
                {
                    Assert.AreEqual((byte)0x5A, buffer[count - 1], expected[i].Name);
                }
            }

            Assert.AreEqual(expected[i].Length, read, expected[i].Name);
        }
    }

    private static string EntryName(int index)
    {
        return string.Create(CultureInfo.InvariantCulture, $"e/{index}");
    }

    private void WriteMany(Stream output, Zip64Mode mode, int count)
    {
        using OperationScope scope = NewScope();
        using var writer = new DeterministicZipWriter(output, new ZipWriteOptions { Zip64 = mode, CompressionLevel = 0 }, scope);
        for (int i = 0; i < count; i++)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            using Stream entry = writer.CreateEntry(EntryName(i));
            entry.Write(System.Text.Encoding.ASCII.GetBytes(i.ToString(CultureInfo.InvariantCulture)));
        }

        writer.Finish();
    }

    /// <summary>A seekable stream that keeps only the 64 KiB pages with a byte other than zero.</summary>
    private sealed class SparseStream : Stream
    {
        private const int PageSize = 64 * 1024;

        private readonly Dictionary<long, byte[]> _pages = [];
        private long _length;

        public long AllocatedBytes => (long)_pages.Count * PageSize;

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get; set; }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                int start = (int)(Position % PageSize);
                int count = Math.Min(PageSize - start, buffer.Length);
                long key = Position / PageSize;
                if (!_pages.TryGetValue(key, out byte[]? page) && buffer[..count].ContainsAnyExcept((byte)0))
                {
                    _pages[key] = page = new byte[PageSize];
                }

                if (page is not null)
                {
                    buffer[..count].CopyTo(page.AsSpan(start));
                }

                buffer = buffer[count..];
                Position += count;
                _length = Math.Max(_length, Position);
            }
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            int start = (int)(Position % PageSize);
            int count = (int)Math.Max(0, Math.Min(Math.Min(PageSize - start, buffer.Length), _length - Position));
            if (_pages.TryGetValue(Position / PageSize, out byte[]? page))
            {
                page.AsSpan(start, count).CopyTo(buffer);
            }
            else
            {
                buffer[..count].Clear();
            }

            Position += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            Position = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => Position + offset,
                _ => _length + offset,
            };
            return Position;
        }

        public override void Flush()
        {
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }
    }
}
