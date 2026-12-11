// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Diagnostics;
using BuilderVersion = PowerSharp.Testing.Builders.CfbVersion;

namespace PowerSharp.Packaging.Tests.Cfb;

/// <summary>
/// The data of the streams of a compound file: the cutoff between the mini stream and regular sectors, short and long chains, limits,
/// laziness and cancellation (T06.04.04, FR-PKG-337, FR-PKG-338, FR-PKG-340, FR-PKG-342, FR-PKG-525).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-337")]
[Requirement("FR-PKG-338")]
[Requirement("FR-PKG-340")]
[Requirement("FR-PKG-342")]
public sealed class CfbStreamTests
{
    private const uint EndOfChain = CfbBuilder.EndOfChain;

    private static byte[] Pattern(int length, int seed = 1)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 7) + (i / 251) + seed) % 251);
        }

        return bytes;
    }

    private static OpenFile Open(
        byte[] bytes,
        ResourceLimits? limits = null,
        Stream? source = null,
        CancellationToken cancellation = default)
    {
        var sink = new RecordingDiagnosticsSink();
        var diagnostics = new DiagnosticsReporter(sink);
        var scope = new OperationScope(limits ?? ResourceLimits.Server, diagnostics, cancellation: cancellation);
        var sectors = CfbSectorReader.Open(source ?? new MemoryStream(bytes), diagnostics);
        var fat = CfbFat.Read(sectors, diagnostics);
        CfbDirectoryEntry root = CfbDirectoryReader.Read(sectors, fat, scope);
        return new OpenFile(new CfbStreamReader(sectors, fat, root, scope), root, sink, scope);
    }

    private static byte[] ReadAll(IBlobSource source)
    {
        using Stream stream = source.OpenRead();
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }

    // ------------------------------------------------------------------ mini stream and regular sectors

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(false, 63)]
    [DataRow(false, 64)]
    [DataRow(false, 65)]
    [DataRow(false, 100)]
    [DataRow(false, 4095)]
    [DataRow(false, 4096)]
    [DataRow(false, 4097)]
    [DataRow(false, 5000)]
    [DataRow(false, 100_000)]
    [DataRow(true, 1)]
    [DataRow(true, 4095)]
    [DataRow(true, 4096)]
    [DataRow(true, 4097)]
    [DataRow(true, 9000)]
    public void Read_StreamAroundTheCutoff_HasItsContent(bool version4, int size)
    {
        var builder = new CfbBuilder(version4 ? BuilderVersion.V4 : BuilderVersion.V3);
        byte[] data = Pattern(size);
        builder.Root.AddStream("Data", data);
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("Data"));

        Assert.AreEqual(size, source.Length);
        CollectionAssert.AreEqual(data, ReadAll(source));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_4095AndFourThousandNinetySixByteStreams_ComeFromTheMiniStreamAndFromSectors()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec below = builder.Root.AddStream("Below", Pattern(4095, 3));
        CfbEntrySpec atCutoff = builder.Root.AddStream("AtCutoff", Pattern(4096, 5));
        CfbLayout layout = builder.BuildLayout();
        using OpenFile file = Open(layout.ToArray());

        // The builder places the stream below the cutoff in the mini stream (its start is a mini sector) and the other in sectors.
        Assert.IsNotEmpty(layout.MiniStreamSectors);
        Assert.AreEqual(0u, layout.GetStartSector(below));
        Assert.AreNotEqual(0u, layout.GetStartSector(atCutoff));
        CollectionAssert.AreEqual(Pattern(4095, 3), ReadAll(file.Reader.Open(file.Entry("Below"))));
        CollectionAssert.AreEqual(Pattern(4096, 5), ReadAll(file.Reader.Open(file.Entry("AtCutoff"))));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ManyMiniStreams_UseAMultiSectorMiniFat()
    {
        var builder = new CfbBuilder();
        var expected = new Dictionary<string, byte[]>();
        for (int i = 0; i < 60; i++)
        {
            string name = "Stream" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            byte[] data = Pattern(1 + ((i * 193) % 4095), i);
            expected[name] = data;
            builder.Root.AddStream(name, data);
        }

        CfbLayout layout = builder.BuildLayout();
        using OpenFile file = Open(layout.ToArray());

        Assert.IsGreaterThan(1, layout.MiniFatSectors.Count, "The test wants a mini FAT of several sectors.");
        Assert.IsGreaterThan(1, layout.MiniStreamSectors.Count);
        foreach (KeyValuePair<string, byte[]> pair in expected)
        {
            CollectionAssert.AreEqual(pair.Value, ReadAll(file.Reader.Open(file.Entry(pair.Key))), pair.Key);
        }

        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_StreamsInStorages_AreFoundThroughTheirEntries()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec storage = builder.Root.AddStorage("Storage");
        storage.AddStream("Inner", Pattern(300));
        using OpenFile file = Open(builder.Build());

        CfbDirectoryEntry inner = file.Root.Children.Single().Children.Single();

        CollectionAssert.AreEqual(Pattern(300), ReadAll(file.Reader.Open(inner)));
    }

    [TestMethod]
    public void Read_StreamLongerThanTheDifatOfTheHeader_ReadsThroughAllFatSectors()
    {
        // About 8 MB: 15,626 sectors need 123 FAT sectors, more than the 109 of the header.
        var builder = new CfbBuilder();
        byte[] data = Pattern(8_000_000);
        builder.Root.AddStream("Big", data);
        CfbLayout layout = builder.BuildLayout();
        using OpenFile file = Open(layout.ToArray());

        IBlobSource source = file.Reader.Open(file.Entry("Big"));

        Assert.IsNotEmpty(layout.DifatSectors);
        CollectionAssert.AreEqual(SHA256.HashData(data), SHA256.HashData(ReadAll(source)));
    }

    [TestMethod]
    public void Open_HeaderWithAnotherCutoff_ReportsItAndStillUsesTheStandardOne()
    {
        var builder = new CfbBuilder { MiniStreamCutoff = 1024 };
        builder.Root.AddStream("Small", Pattern(2000));
        using OpenFile file = Open(builder.Build());

        CollectionAssert.AreEqual(Pattern(2000), ReadAll(file.Reader.Open(file.Entry("Small"))));
        file.Sink.AssertCodes("PS0670");
    }

    // ------------------------------------------------------------------ chains that do not match the size

    [TestMethod]
    public void Open_ZeroSizeStream_IsEmptyWhateverItsStartSectorIs()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Empty", []).StartSector = 123_456;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("Empty"));

        Assert.AreEqual(0, source.Length);
        Assert.IsEmpty(ReadAll(source));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Open_ShortSectorChain_ReadsToTheChainEndWithPS0674()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(6000);
        CfbEntrySpec spec = builder.Root.AddStream("Short", data);
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(spec);
        builder.FatOverrides[start + 4] = EndOfChain;
        using OpenFile file = Open(builder.Build());
        CfbDirectoryEntry entry = file.Entry("Short");

        IBlobSource source = file.Reader.Open(entry);

        Assert.AreEqual(5 * 512, source.Length);
        CollectionAssert.AreEqual(data[..(5 * 512)], ReadAll(source));
        file.Sink.AssertCodes("PS0674");
        Assert.AreEqual($"Directory[{entry.Id}]", file.Sink.Only("PS0674").Location?.RecordPath);
    }

    [TestMethod]
    public void Open_ShortMiniChain_ReadsToTheChainEndWithPS0674()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(300);
        CfbEntrySpec spec = builder.Root.AddStream("Short", data);
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(spec);
        builder.MiniFatOverrides[start + 2] = EndOfChain;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("Short"));

        Assert.AreEqual(3 * 64, source.Length);
        CollectionAssert.AreEqual(data[..(3 * 64)], ReadAll(source));
        file.Sink.AssertCodes("PS0674");
    }

    [TestMethod]
    public void Open_NonEmptyStreamWithoutAChain_IsEmptyWithPS0674()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("NoChain", Pattern(100));
        spec.StartSector = EndOfChain;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("NoChain"));

        Assert.AreEqual(0, source.Length);
        file.Sink.AssertCodes("PS0674");
    }

    [TestMethod]
    public void Open_ChainLongerThanTheSize_IsCutAtTheSizeAndNothingAfterItIsChecked()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(8192);
        CfbEntrySpec spec = builder.Root.AddStream("Long", data);
        spec.Size = 5000;
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(spec);

        // The sectors after the tenth are not looked at: the last one leads back into the chain.
        builder.FatOverrides[start + 15] = start;
        builder.FatOverrides[start + 12] = CfbBuilder.FatSector;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("Long"));

        Assert.AreEqual(5000, source.Length);
        CollectionAssert.AreEqual(data[..5000], ReadAll(source));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Open_MiniChainLongerThanTheSize_IsCutAtTheSize()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(1000);
        builder.Root.AddStream("Long", data).Size = 100;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("Long"));

        Assert.AreEqual(100, source.Length);
        CollectionAssert.AreEqual(data[..100], ReadAll(source));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Open_SectorChainThatLoopsWithinTheSize_IsCorrupt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Loop", Pattern(6000));
        uint start = builder.BuildLayout().GetStartSector(spec);
        builder.FatOverrides[start + 3] = start + 1;
        using OpenFile file = Open(builder.Build());

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Loop")));

        Assert.AreEqual("PS0671", exception.Code.Value);
        file.Sink.AssertCodes("PS0671");
        Assert.AreEqual("FATChain", file.Sink.Only("PS0671").Location?.RecordPath);
    }

    [TestMethod]
    public void Open_SectorChainThroughAFatSector_IsCorrupt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Bad", Pattern(6000));
        uint start = builder.BuildLayout().GetStartSector(spec);
        builder.FatOverrides[start + 1] = CfbBuilder.FatSector;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Bad")));

        file.Sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Open_MiniChainLeavingTheMiniFat_IsCorrupt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Bad", Pattern(1000));
        uint start = builder.BuildLayout().GetStartSector(spec);
        builder.MiniFatOverrides[start + 1] = 99_999;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Bad")));

        file.Sink.AssertCodes("PS0671");
        Assert.AreEqual("MiniFATChain", file.Sink.Only("PS0671").Location?.RecordPath);
    }

    [TestMethod]
    public void Open_MiniChainLoop_IsCorrupt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Loop", Pattern(1000));
        uint start = builder.BuildLayout().GetStartSector(spec);
        builder.MiniFatOverrides[start + 4] = start + 2;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Loop")));

        file.Sink.AssertCodes("PS0671");
    }

    [TestMethod]
    public void Open_MiniStreamWithoutAMiniFat_IsCorruptAndReportsTheHeader()
    {
        var builder = new CfbBuilder { FirstMiniFatSector = CfbBuilder.FreeSector };
        builder.Root.AddStream("Small", Pattern(100));
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Small")));

        file.Sink.AssertCodes("PS0670", "PS0671");
    }

    [TestMethod]
    public void Open_MiniStreamChainShorterThanTheRootSize_IsReportedAndCut()
    {
        var builder = new CfbBuilder();
        byte[] first = Pattern(100, 2);
        builder.Root.AddStream("First", first);
        builder.Root.Size = 100_000;
        using OpenFile file = Open(builder.Build());

        IBlobSource source = file.Reader.Open(file.Entry("First"));

        CollectionAssert.AreEqual(first, ReadAll(source));
        file.Sink.AssertCodes("PS0674");
        Assert.AreEqual("Directory[0]", file.Sink.Only("PS0674").Location?.RecordPath);
    }

    [TestMethod]
    public void Open_MiniStreamBeyondTheRootSize_IsCorrupt()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("A", Pattern(100));
        builder.Root.AddStream("B", Pattern(100));
        builder.Root.Size = 128;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("B")));

        file.Sink.AssertCodes("PS0671");
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void Open_StreamOverTheLimit_FailsBeforeItsChainIsRead()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Pattern(5000));
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbStreamBytes = 4999 };
        using OpenFile file = Open(builder.Build(), limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Reader.Open(file.Entry("Big")));

        Assert.AreEqual("PS0511", exception.Code.Value);
        file.Sink.AssertCodes("PS0511");
    }

    [TestMethod]
    public void Open_StreamAtTheLimit_IsOpened()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Big", Pattern(5000));
        ResourceLimits limits = ResourceLimits.Server with { MaxCfbStreamBytes = 5000 };
        using OpenFile file = Open(builder.Build(), limits);

        IBlobSource source = file.Reader.Open(file.Entry("Big"));

        Assert.AreEqual(5000, source.Length);
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Open_VersionFourStreamWithAHugeDeclaredSize_FailsAtTheLimitWithoutAllocating()
    {
        var builder = new CfbBuilder(BuilderVersion.V4);
        builder.Root.AddStream("Lie", Pattern(5000)).Size = 1UL << 50;
        using OpenFile file = Open(builder.Build(), ResourceLimits.Server with { MaxCfbStreamBytes = 1_000_000 });

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Reader.Open(file.Entry("Lie")));

        file.Sink.AssertCodes("PS0511");
    }

    [TestMethod]
    public void Open_SizeAboveTheRangeOfALong_FailsAtTheLimit()
    {
        var builder = new CfbBuilder(BuilderVersion.V4);
        builder.Root.AddStream("Lie", Pattern(5000)).Size = ulong.MaxValue;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Reader.Open(file.Entry("Lie")));
    }

    [TestMethod]
    public void Open_MiniStreamOverTheLimit_Fails()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Small", Pattern(100));
        using OpenFile file = Open(builder.Build(), ResourceLimits.Server with { MaxCfbStreamBytes = 100 });

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => file.Reader.Open(file.Entry("Small")));

        file.Sink.AssertCodes("PS0511");
    }

    // ------------------------------------------------------------------ ignored sectors

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Read_SectorThatNoChainReaches_IsIgnored(bool version4)
    {
        // A sector that the FAT marks free and that nothing refers to, like a user-defined data sector or the range lock sector.
        var builder = new CfbBuilder(version4 ? BuilderVersion.V4 : BuilderVersion.V3);
        builder.Root.AddStream("Small", Pattern(500));
        builder.Root.AddStream("Large", Pattern(9000));
        builder.Suffix = Enumerable.Repeat((byte)0xAA, version4 ? 4096 : 512).ToArray();
        using OpenFile file = Open(builder.Build());

        CollectionAssert.AreEqual(Pattern(500), ReadAll(file.Reader.Open(file.Entry("Small"))));
        CollectionAssert.AreEqual(Pattern(9000), ReadAll(file.Reader.Open(file.Entry("Large"))));
        file.Sink.AssertNone();
    }

    [TestMethod]
    public void Open_ChainThatEntersAnUnreferencedFreeSector_IsCorrupt()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Bad", Pattern(4096));
        builder.Suffix = new byte[512];
        CfbLayout layout = builder.BuildLayout();
        uint start = layout.GetStartSector(spec);
        uint spare = (uint)((layout.ToArray().Length / 512) - 2);
        builder.FatOverrides[start + 7] = spare;
        spec.Size = 4608;
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => file.Reader.Open(file.Entry("Bad")));

        file.Sink.AssertCodes("PS0671");
    }

    // ------------------------------------------------------------------ laziness

    [TestMethod]
    public void OpenRead_ReadsTheFileOnlyAsFarAsTheCallerReads()
    {
        var builder = new CfbBuilder();
        CfbEntrySpec spec = builder.Root.AddStream("Data", Pattern(10_000));
        CfbLayout layout = builder.BuildLayout();
        long dataStart = layout.SectorOffset(layout.GetStartSector(spec));
        long dataEnd = dataStart + (20 * 512);
        var source = new RecordingStream(layout.ToArray());
        using OpenFile file = Open([], source: source);
        IBlobSource blob = file.Reader.Open(file.Entry("Data"));

        Assert.AreEqual(0, source.ReadsIn(dataStart, dataEnd), "Opening reads the chain of the stream, not its data.");

        using Stream stream = blob.OpenRead();
        Assert.AreEqual(0, source.ReadsIn(dataStart, dataEnd), "Opening a stream reads nothing either.");
        byte[] head = new byte[10];
        Assert.AreEqual(10, stream.Read(head, 0, head.Length));
        CollectionAssert.AreEqual(Pattern(10_000)[..10], head);
        Assert.AreEqual(1, source.ReadsIn(dataStart, dataEnd));

        Assert.AreEqual(10, stream.Read(head, 0, head.Length));
        Assert.AreEqual(1, source.ReadsIn(dataStart, dataEnd), "Reads inside one sector use the cached sector.");

        stream.Position = 5000;
        Assert.AreEqual(10, stream.Read(head, 0, head.Length));
        CollectionAssert.AreEqual(Pattern(10_000)[5000..5010], head);
        Assert.AreEqual(2, source.ReadsIn(dataStart, dataEnd));
    }

    [TestMethod]
    public void OpenRead_ReturnsIndependentStreams()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(900);
        builder.Root.AddStream("Data", data);
        using OpenFile file = Open(builder.Build());
        IBlobSource blob = file.Reader.Open(file.Entry("Data"));

        using Stream first = blob.OpenRead();
        using Stream second = blob.OpenRead();
        byte[] a = new byte[100];
        byte[] b = new byte[100];
        _ = first.Read(a, 0, 100);
        second.Position = 700;
        _ = second.Read(b, 0, 100);

        CollectionAssert.AreEqual(data[..100], a);
        CollectionAssert.AreEqual(data[700..800], b);
        Assert.AreEqual(100, first.Position);
        Assert.AreEqual(800, second.Position);
    }

    [TestMethod]
    public void OpenRead_FromSeveralThreads_ReadsTheSameContent()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Small", Pattern(3000, 1));
        builder.Root.AddStream("Large", Pattern(60_000, 2));
        using OpenFile file = Open(builder.Build());
        IBlobSource small = file.Reader.Open(file.Entry("Small"));
        IBlobSource large = file.Reader.Open(file.Entry("Large"));

        Parallel.For(0, 16, i =>
        {
            IBlobSource blob = i % 2 == 0 ? small : large;
            byte[] expected = i % 2 == 0 ? Pattern(3000, 1) : Pattern(60_000, 2);
            CollectionAssert.AreEqual(expected, ReadAll(blob));
        });
    }

    [TestMethod]
    public void OpenRead_StreamIntoTheBlobStore_StoresTheContent()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(20_000);
        builder.Root.AddStream("Data", data);
        using OpenFile file = Open(builder.Build());
        using var store = new BlobStore();

        using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();
        BlobId id = store.Add(stream);

        Assert.AreEqual(BlobId.Compute(data), id);
        Assert.AreEqual(20_000, store.Get(id).Length);
    }

    // ------------------------------------------------------------------ the stream

    [TestMethod]
    public void Stream_IsReadOnlyAndSeekable()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(2000);
        builder.Root.AddStream("Data", data);
        using OpenFile file = Open(builder.Build());
        using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();

        Assert.IsTrue(stream.CanRead);
        Assert.IsTrue(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.AreEqual(2000, stream.Length);
        Assert.AreEqual(0, stream.Position);
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.Write(new byte[1], 0, 1));
        _ = Assert.ThrowsExactly<NotSupportedException>(() => stream.SetLength(1));
        stream.Flush();

        Assert.AreEqual(1990, stream.Seek(-10, SeekOrigin.End));
        Assert.AreEqual(data[1990], (byte)stream.ReadByte());
        Assert.AreEqual(1992, stream.Seek(1, SeekOrigin.Current));
        Assert.AreEqual(5, stream.Seek(5, SeekOrigin.Begin));
        Assert.AreEqual(data[5], (byte)stream.ReadByte());
        _ = Assert.ThrowsExactly<IOException>(() => stream.Seek(-1, SeekOrigin.Begin));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stream.Position = -1);
    }

    [TestMethod]
    public void Stream_ReadAtOrBeyondTheEnd_ReturnsZero()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(100));
        using OpenFile file = Open(builder.Build());
        using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();
        byte[] buffer = new byte[300];

        Assert.AreEqual(100, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(-1, stream.ReadByte());
        stream.Position = 5000;
        Assert.AreEqual(0, stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(0, stream.Read(buffer, 0, 0));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(63)]
    [DataRow(64)]
    [DataRow(65)]
    [DataRow(511)]
    [DataRow(512)]
    [DataRow(513)]
    [DataRow(1000)]
    public void Stream_ReadInPiecesOfAnySize_GivesTheContent(int piece)
    {
        var builder = new CfbBuilder();
        byte[] mini = Pattern(3000, 4);
        byte[] regular = Pattern(7000, 6);
        builder.Root.AddStream("Mini", mini);
        builder.Root.AddStream("Regular", regular);
        using OpenFile file = Open(builder.Build());

        foreach ((string name, byte[] expected) in new[] { ("Mini", mini), ("Regular", regular) })
        {
            using Stream stream = file.Reader.Open(file.Entry(name)).OpenRead();
            using var output = new MemoryStream();
            byte[] buffer = new byte[piece];
            int read;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                output.Write(buffer, 0, read);
            }

            CollectionAssert.AreEqual(expected, output.ToArray(), name);
        }
    }

    [TestMethod]
    public async Task Stream_ReadAsync_GivesTheContentAndHonoursACancelledToken()
    {
        var builder = new CfbBuilder();
        byte[] data = Pattern(2000);
        builder.Root.AddStream("Data", data);
        using OpenFile file = Open(builder.Build());
        await using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();
        byte[] buffer = new byte[2000];

        int read = await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None);

        Assert.AreEqual(2000, read);
        CollectionAssert.AreEqual(data, buffer);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        _ = await Assert.ThrowsExactlyAsync<TaskCanceledException>(async () => _ = await stream.ReadAsync(buffer.AsMemory(), cancelled.Token));
    }

    [TestMethod]
    public void Stream_AfterDispose_Fails()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(100));
        using OpenFile file = Open(builder.Build());
        Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();

        stream.Dispose();

        Assert.IsFalse(stream.CanRead);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Read(new byte[1], 0, 1));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => stream.Position);
    }

    [TestMethod]
    public void Stream_BufferArguments_AreValidated()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(100));
        using OpenFile file = Open(builder.Build());
        using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => stream.Read(null!, 0, 1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stream.Read(new byte[4], 3, 2));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => stream.Read(new byte[4], -1, 2));
    }

    // ------------------------------------------------------------------ cancellation

    [TestMethod]
    public void OpenRead_Read_ChecksTheCancellationOfTheScope()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(100_000));
        using var cancellation = new CancellationTokenSource();
        using OpenFile file = Open(builder.Build(), cancellation: cancellation.Token);
        using Stream stream = file.Reader.Open(file.Entry("Data")).OpenRead();
        byte[] buffer = new byte[100_000];

        cancellation.Cancel();

        OperationCanceledException exception = Assert.Throws<OperationCanceledException>(() => stream.Read(buffer, 0, buffer.Length));
        Assert.AreEqual(cancellation.Token, exception.CancellationToken);
    }

    [TestMethod]
    public void Open_WhenCancelled_Throws()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(100));
        using var cancellation = new CancellationTokenSource();
        using OpenFile file = Open(builder.Build(), cancellation: cancellation.Token);
        CfbDirectoryEntry entry = file.Entry("Data");

        cancellation.Cancel();

        _ = Assert.Throws<OperationCanceledException>(() => file.Reader.Open(entry));
    }

    // ------------------------------------------------------------------ arguments

    [TestMethod]
    public void Open_StorageEntry_IsRejected()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStorage("Storage");
        using OpenFile file = Open(builder.Build());

        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Reader.Open(file.Root.Children.Single()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => file.Reader.Open(file.Root));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => file.Reader.Open(null!));
    }

    [TestMethod]
    public void Constructor_NotTheRootEntry_IsRejected()
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("Data", Pattern(10));
        using OpenFile file = Open(builder.Build());
        var diagnostics = new DiagnosticsReporter(new RecordingDiagnosticsSink());
        var sectors = CfbSectorReader.Open(new MemoryStream(builder.Build()), diagnostics);
        var fat = CfbFat.Read(sectors, diagnostics);

        _ = Assert.ThrowsExactly<ArgumentException>(() => new CfbStreamReader(sectors, fat, file.Root.Children.Single(), file.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CfbStreamReader(null!, fat, file.Root, file.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CfbStreamReader(sectors, null!, file.Root, file.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CfbStreamReader(sectors, fat, null!, file.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new CfbStreamReader(sectors, fat, file.Root, null!));
    }

    // ------------------------------------------------------------------ helpers

    private sealed class OpenFile : IDisposable
    {
        public OpenFile(CfbStreamReader reader, CfbDirectoryEntry root, RecordingDiagnosticsSink sink, OperationScope scope)
        {
            Reader = reader;
            Root = root;
            Sink = sink;
            Scope = scope;
        }

        public CfbStreamReader Reader { get; }

        public CfbDirectoryEntry Root { get; }

        public RecordingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public CfbDirectoryEntry Entry(string name)
        {
            return Root.Children.Single(child => child.Name == name);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // A seekable stream over bytes that records where each read started.
    private sealed class RecordingStream : Stream
    {
        private readonly MemoryStream _inner;
        private readonly List<long> _reads = [];

        public RecordingStream(byte[] bytes)
        {
            _inner = new MemoryStream(bytes);
        }

        public override bool CanRead => true;

        public override bool CanSeek => true;

        public override bool CanWrite => false;

        public override long Length => _inner.Length;

        public override long Position
        {
            get => _inner.Position;
            set => _inner.Position = value;
        }

        public int ReadsIn(long start, long end)
        {
            return _reads.Count(position => position >= start && position < end);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _reads.Add(_inner.Position);
            return _inner.Read(buffer, offset, count);
        }

        public override int Read(Span<byte> buffer)
        {
            _reads.Add(_inner.Position);
            return _inner.Read(buffer);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            return _inner.Seek(offset, origin);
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
