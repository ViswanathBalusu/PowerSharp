// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The memory budget of the PPTX reader and writer for a media-heavy deck (T21.19.03, NFR-PPTX-003): loading and saving a generated 1 GB deck
/// keeps the managed heap under 150 MB, because media parts are never read into memory (FR-ARC-050, FR-PPTX-067: unchanged parts are copied from the
/// source package to the target one in chunks).
/// </summary>
/// <remarks>
/// <para>
/// The deck is generated into a temporary file and deleted when the test ends. Its small parts come from the minimal presentation of the test utilities
/// (literal ECMA-376 XML), and its eight media parts of 128 MiB each are stored entries of deterministic, incompressible-looking bytes that
/// <see cref="ZipArchive"/> streams to the file, so the generator itself never holds a media part in memory. The heap is measured as the peak of
/// <see cref="GC.GetTotalMemory(bool)"/>, sampled every millisecond on another thread, above the heap of a full collection before the load. The
/// figure includes garbage that has not been collected yet, so it is an upper bound of the live heap.
/// </para>
/// <para>
/// The test is in the <see cref="TestCategories.Slow"/> category and runs in the nightly suite. While the presentation-level mapping of E21 has not
/// landed, loading a PPTX throws <see cref="FeatureNotSupportedException"/>; the test then ends as inconclusive before it writes the 1 GB file.
/// </para>
/// </remarks>
[TestClass]
[Requirement("NFR-PPTX-003")]
public sealed class LargeMediaMemoryTests
{
    private const int MediaPartCount = 8;

    private const long MediaPartBytes = 128L * 1024 * 1024;

    private const long HeapBudgetBytes = 150L * 1024 * 1024;

    private const string MediaContentType = "video/mp4";

    private const string VideoRelationshipType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/video";

    private const int ChunkBytes = 1024 * 1024;

    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public void LoadAndSave_GeneratedOneGigabyteMediaDeck_KeepsManagedHeapUnder150Megabytes()
    {
        RequireWiredLoadAndSave();
        using var directory = new TestTempDirectory();
        long required = (2 * MediaPartCount * MediaPartBytes) + (64L * 1024 * 1024);
        long free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(directory.Path))!).AvailableFreeSpace;
        if (free < required)
        {
            Assert.Inconclusive(string.Create(CultureInfo.InvariantCulture, $"The test needs {required / (1024 * 1024)} MB of free disk space for the deck and its saved copy, and the temporary drive has {free / (1024 * 1024)} MB."));
        }

        string source = directory.GetPath("large-media.pptx");
        string target = directory.GetPath("large-media-saved.pptx");
        WriteMediaDeck(source, MediaPartCount, MediaPartBytes);
        Assert.IsGreaterThanOrEqualTo(MediaPartCount * MediaPartBytes, new FileInfo(source).Length, "The generated deck is smaller than its media.");

        long peak = MeasurePeakHeap(() =>
        {
            using var presentation = Presentation.Load(source);
            presentation.Save(target);
        });

        Assert.IsLessThan(HeapBudgetBytes, peak, string.Create(CultureInfo.InvariantCulture, $"The managed heap peaked {peak / (1024 * 1024)} MB above its starting size while loading and saving a {MediaPartCount * MediaPartBytes / (1024 * 1024)} MB media deck; the budget is {HeapBudgetBytes / (1024 * 1024)} MB."));

        // The saved deck carries every media part unchanged: same names, sizes and CRC-32 values as the source (read from the central directories).
        using ZipArchive original = ZipFile.OpenRead(source);
        using ZipArchive saved = ZipFile.OpenRead(target);
        for (int i = 1; i <= MediaPartCount; i++)
        {
            string name = MediaEntryName(i);
            ZipArchiveEntry before = original.GetEntry(name)!;
            ZipArchiveEntry? after = saved.GetEntry(name);
            Assert.IsNotNull(after, $"The saved deck has no entry {name}.");
            Assert.AreEqual(before.Length, after.Length, $"The entry {name} changed its size.");
            Assert.AreEqual(before.Crc32, after.Crc32, $"The entry {name} changed its content.");
        }
    }

    [TestMethod]
    [TestCategory(TestCategories.Determinism)]
    public void WriteMediaDeck_SameParameters_GivesTheSameBytesWithStoredMediaOfTheRequestedSize()
    {
        using var directory = new TestTempDirectory();
        string first = directory.GetPath("first.pptx");
        string second = directory.GetPath("second.pptx");
        const int Parts = 3;
        const long Bytes = 3L * ChunkBytes;

        WriteMediaDeck(first, Parts, Bytes);
        WriteMediaDeck(second, Parts, Bytes);

        Assert.AreEqual(Convert.ToHexString(Sha256(first)), Convert.ToHexString(Sha256(second)), "The generator is not deterministic.");
        using ZipArchive archive = ZipFile.OpenRead(first);
        for (int i = 1; i <= Parts; i++)
        {
            ZipArchiveEntry? entry = archive.GetEntry(MediaEntryName(i));
            Assert.IsNotNull(entry, $"The deck has no entry {MediaEntryName(i)}.");
            Assert.AreEqual(Bytes, entry.Length);
            Assert.AreEqual(Bytes, entry.CompressedLength, "A media entry is compressed, so the memory test would not measure the copy of stored media.");
        }

        // The package parts of the minimal deck are still there, and the content types name the media extension.
        Assert.IsNotNull(archive.GetEntry("ppt/presentation.xml"));
        using var contentTypes = new StreamReader(archive.GetEntry("[Content_Types].xml")!.Open());
        Assert.Contains("video/mp4", contentTypes.ReadToEnd());
    }

    private static void RequireWiredLoadAndSave()
    {
        try
        {
            using var presentation = Presentation.Load(MinimalPptx.Transitional(), new LoadOptions { Format = DocumentFormat.Pptx });
            using var output = new MemoryStream();
            presentation.Save(output, DocumentFormat.Pptx);
        }
        catch (FeatureNotSupportedException exception)
        {
            Assert.Inconclusive("PPTX load or save is not wired end to end yet (the presentation-level mapping of E21, S21.04 onward): " + exception.Message);
        }
    }

    private static string MediaEntryName(int number)
    {
        return string.Create(CultureInfo.InvariantCulture, $"ppt/media/media{number}.mp4");
    }

    /// <summary>
    /// Writes a deck of the minimal presentation plus <paramref name="partCount"/> stored media parts of <paramref name="partBytes"/> bytes each. The
    /// small parts are built with the OPC builder and copied; the media parts are written in chunks, so the generator holds one chunk at a time.
    /// </summary>
    private static void WriteMediaDeck(string path, int partCount, long partBytes)
    {
        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = builder.Parts[IndexOfSlide(builder)];
        for (int i = 1; i <= partCount; i++)
        {
            string name = "/" + MediaEntryName(i);
            builder.AddPart(name, MediaContentType, [(byte)i]);
            slide.AddRelationship(VideoRelationshipType, "../media/" + string.Create(CultureInfo.InvariantCulture, $"media{i}.mp4"), id: string.Create(CultureInfo.InvariantCulture, $"rId{10 + i}"));
        }

        byte[] skeleton = builder.Build();
        byte[] chunk = new byte[ChunkBytes];
        using var input = new ZipArchive(new MemoryStream(skeleton), ZipArchiveMode.Read);
        using var file = new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 16, FileOptions.SequentialScan);
        using var output = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: false);
        foreach (ZipArchiveEntry entry in input.Entries)
        {
            bool media = entry.FullName.StartsWith("ppt/media/", StringComparison.Ordinal);
            ZipArchiveEntry copy = output.CreateEntry(entry.FullName, media ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
            copy.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using Stream destination = copy.Open();
            if (media)
            {
                int number = int.Parse(entry.FullName.AsSpan("ppt/media/media".Length, entry.FullName.Length - "ppt/media/media".Length - ".mp4".Length), CultureInfo.InvariantCulture);
                WriteMedia(destination, number, partBytes, chunk);
            }
            else
            {
                using Stream source = entry.Open();
                source.CopyTo(destination);
            }
        }
    }

    private static int IndexOfSlide(OpcBuilder builder)
    {
        for (int i = 0; i < builder.Parts.Count; i++)
        {
            if (string.Equals(builder.Parts[i].PartName, MinimalPptx.SlidePartName, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new InvalidOperationException("The minimal deck has no slide part.");
    }

    // Deterministic bytes that no compressor shrinks much: a xorshift stream seeded by the part number.
    private static void WriteMedia(Stream destination, int number, long length, byte[] chunk)
    {
        ulong state = 0x9E3779B97F4A7C15UL ^ (ulong)number;
        long remaining = length;
        while (remaining > 0)
        {
            int count = (int)Math.Min(chunk.Length, remaining);
            for (int i = 0; i + 8 <= count; i += 8)
            {
                state ^= state << 13;
                state ^= state >> 7;
                state ^= state << 17;
                BitConverter.TryWriteBytes(chunk.AsSpan(i, 8), state);
            }

            destination.Write(chunk, 0, count);
            remaining -= count;
        }
    }

    private static byte[] Sha256(string path)
    {
        using FileStream stream = File.OpenRead(path);
        return SHA256.HashData(stream);
    }

    /// <summary>Runs <paramref name="action"/> and returns the peak of the managed heap above the heap of a full collection before it, in bytes.</summary>
    private static long MeasurePeakHeap(Action action)
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        long baseline = GC.GetTotalMemory(forceFullCollection: true);
        long peak = baseline;
        using var stop = new ManualResetEventSlim(initialState: false);
        var sampler = new Thread(() =>
        {
            while (!stop.IsSet)
            {
                long now = GC.GetTotalMemory(forceFullCollection: false);
                if (now > Volatile.Read(ref peak))
                {
                    Volatile.Write(ref peak, now);
                }

                Thread.Sleep(1);
            }
        })
        {
            IsBackground = true,
            Name = "heap-sampler",
        };
        sampler.Start();
        try
        {
            action();
        }
        finally
        {
            stop.Set();
            sampler.Join();
        }

        long final = GC.GetTotalMemory(forceFullCollection: false);
        return Math.Max(Volatile.Read(ref peak), final) - baseline;
    }
}
