// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Security.Cryptography;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of <see cref="PptLimits"/>, of the depth and count limits of <see cref="RecordReader"/> and of <see cref="PayloadRange"/>
/// (T22.01.03, FR-PPT-015, FR-PPT-016, FR-PPT-430, FR-PPT-431). The default values are the literals of FR-PPT-430; the streams are written
/// byte by byte from the layout of [MS-PPT] 2.3.1; the digest of a blip is computed with <see cref="SHA256"/> over the bytes the test wrote.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-015")]
[Requirement("FR-PPT-016")]
[Requirement("FR-PPT-430")]
[Requirement("FR-PPT-431")]
public sealed class PptLimitsTests
{
    private const ushort PngBlip = 0xF01E;
    private const ushort SoundDataBlob = 0x07E7;
    private const ushort ExternalOleObjectStg = 0x1011;
    private const ushort FontEmbedDataBlob = 0x0FB8;
    private const ushort BinaryTagDataBlob = 0x138B;
    private const ushort SomeContainer = 0x03E8;
    private const ushort SomeAtom = 0x0FA0;
    private const int TenMebibytes = 10 * 1024 * 1024;

    private static readonly int[] s_expectedDepths = [1, 1, 2];
    private static readonly string[] s_limitCodes = ["PS0511"];
    private static readonly string[] s_shortRecordCodes = ["PS2204"];

    private sealed class Run
    {
        public Run(byte[] source, PptLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Reader = new RecordReader(new ReadOnlySequence<byte>(source), new DiagnosticsReporter(Sink), null, limits);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public RecordReader Reader { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static byte[] Header(int version, int instance, int type, uint length)
    {
        int word = (instance << 4) | version;
        return
        [
            (byte)word, (byte)(word >> 8),
            (byte)type, (byte)(type >> 8),
            (byte)length, (byte)(length >> 8), (byte)(length >> 16), (byte)(length >> 24),
        ];
    }

    private static byte[] Atom(int type, int bodyLength)
    {
        return [.. Header(0, 0, type, (uint)bodyLength), .. new byte[bodyLength]];
    }

    private static byte[] Container(int type, params byte[][] children)
    {
        byte[] body = [.. children.SelectMany(static c => c)];
        return [.. Header(0xF, 0, type, (uint)body.Length), .. body];
    }

    // A chain of containers, each holding the next, innermost first: depth 1 is the outermost container.
    private static byte[] Chain(int containers)
    {
        byte[] current = [];
        for (int i = 0; i < containers; i++)
        {
            current = Container(SomeContainer, current);
        }

        return current;
    }

    // Walks the whole tree the way a caller that recurses does and returns the deepest record seen.
    private static int Descend(RecordReader reader, RecordReader.RecordWalk walk)
    {
        int deepest = 0;
        foreach (RecordEntry record in walk)
        {
            deepest = Math.Max(deepest, record.Depth);
            deepest = Math.Max(deepest, Descend(reader, reader.Children(record)));
        }

        return deepest;
    }

    private static byte[] PictureStream(int bodyLength, out int bodyOffset)
    {
        // An OfficeArtBlipPNG header whose recLen is the body length, then the body.
        byte[] stream = new byte[RecordHeader.Size + bodyLength];
        Header(0, 0x6E0, PngBlip, (uint)bodyLength).CopyTo(stream, 0);
        for (int i = 0; i < bodyLength; i++)
        {
            stream[RecordHeader.Size + i] = (byte)((i * 31) + 7);
        }

        bodyOffset = RecordHeader.Size;
        return stream;
    }

    private static PayloadRange RangeOf(byte[] stream)
    {
        var run = new Run(stream);
        foreach (RecordEntry record in run.Reader.Root())
        {
            Assert.IsTrue(PayloadRange.TryCreate(record, out PayloadRange range));
            return range;
        }

        throw new AssertFailedException("The stream has no record.");
    }

    // ---- The defaults of FR-PPT-430 ----

    [TestMethod]
    public void Default_CarriesTheLimitsOfFrPpt430()
    {
        var limits = new PptLimits();

        Assert.AreEqual(64, limits.MaxRecordDepth);
        Assert.AreEqual(5_000_000, limits.MaxRecordCount);
        Assert.AreEqual(4096, limits.MaxUserEdits);
        Assert.AreEqual(1_048_575, limits.MaxPersistObjects);
        Assert.AreEqual(16_777_216, limits.MaxTextAtomCharacters);
        Assert.AreEqual(100_000, limits.MaxShapesPerDrawing);
        Assert.AreEqual(64, limits.MaxGroupDepth);
        Assert.AreEqual(65_535, limits.MaxBlipEntries);
        Assert.AreEqual(1_073_741_824L, limits.MaxDecompressedBlobBytes);
        Assert.AreEqual(1000, limits.MaxZlibExpansionRatio);
        Assert.AreEqual(100_000, limits.MaxTimingNodesPerSlide);
        Assert.AreEqual(32, limits.MaxTimingDepth);
        Assert.AreEqual(10_000, limits.MaxPropertiesPerPropertySet);
        Assert.AreEqual(limits, PptLimits.Default);
        limits.Validate();
    }

    [TestMethod]
    public void From_TakesTheFiveCatalogLimitsFromTheServerPresetAsTheDefaults()
    {
        Assert.AreEqual(PptLimits.Default, PptLimits.From(ResourceLimits.Server));
    }

    [TestMethod]
    public void From_TakesTheCatalogLimitsOfTheUntrustedPreset()
    {
        var limits = PptLimits.From(ResourceLimits.Untrusted);

        // The Untrusted column of spec 05 section 8.1.
        Assert.AreEqual(32, limits.MaxRecordDepth);
        Assert.AreEqual(32, limits.MaxGroupDepth);
        Assert.AreEqual(10_000, limits.MaxTimingNodesPerSlide);
        Assert.AreEqual(10_000, limits.MaxShapesPerDrawing);
        Assert.AreEqual(1_048_576, limits.MaxTextAtomCharacters);
        Assert.AreEqual(5_000_000, limits.MaxRecordCount, "A limit that only chapter 22 registers keeps its default.");
        limits.Validate();
    }

    [TestMethod]
    public void From_SaturatesALimitThatDoesNotFitAnInt()
    {
        var limits = PptLimits.From(ResourceLimits.Server with { MaxTextLength = 10_000_000_000L });

        Assert.AreEqual(int.MaxValue, limits.MaxTextAtomCharacters);
    }

    [TestMethod]
    public void From_RejectsNull()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PptLimits.From(null!));
    }

    // ---- Validation ----

    [TestMethod]
    [DataRow(nameof(PptLimits.MaxRecordDepth), 0)]
    [DataRow(nameof(PptLimits.MaxRecordCount), 0)]
    [DataRow(nameof(PptLimits.MaxUserEdits), -1)]
    [DataRow(nameof(PptLimits.MaxPersistObjects), 0)]
    [DataRow(nameof(PptLimits.MaxTextAtomCharacters), 0)]
    [DataRow(nameof(PptLimits.MaxShapesPerDrawing), 0)]
    [DataRow(nameof(PptLimits.MaxGroupDepth), 0)]
    [DataRow(nameof(PptLimits.MaxBlipEntries), 0)]
    [DataRow(nameof(PptLimits.MaxDecompressedBlobBytes), 0)]
    [DataRow(nameof(PptLimits.MaxZlibExpansionRatio), 0)]
    [DataRow(nameof(PptLimits.MaxTimingNodesPerSlide), 0)]
    [DataRow(nameof(PptLimits.MaxTimingDepth), 0)]
    [DataRow(nameof(PptLimits.MaxPropertiesPerPropertySet), -5)]
    public void Validate_RejectsALimitThatIsNotPositiveAndNamesIt(string name, int value)
    {
        PptLimits limits = name switch
        {
            nameof(PptLimits.MaxRecordDepth) => PptLimits.Default with { MaxRecordDepth = value },
            nameof(PptLimits.MaxRecordCount) => PptLimits.Default with { MaxRecordCount = value },
            nameof(PptLimits.MaxUserEdits) => PptLimits.Default with { MaxUserEdits = value },
            nameof(PptLimits.MaxPersistObjects) => PptLimits.Default with { MaxPersistObjects = value },
            nameof(PptLimits.MaxTextAtomCharacters) => PptLimits.Default with { MaxTextAtomCharacters = value },
            nameof(PptLimits.MaxShapesPerDrawing) => PptLimits.Default with { MaxShapesPerDrawing = value },
            nameof(PptLimits.MaxGroupDepth) => PptLimits.Default with { MaxGroupDepth = value },
            nameof(PptLimits.MaxBlipEntries) => PptLimits.Default with { MaxBlipEntries = value },
            nameof(PptLimits.MaxDecompressedBlobBytes) => PptLimits.Default with { MaxDecompressedBlobBytes = value },
            nameof(PptLimits.MaxZlibExpansionRatio) => PptLimits.Default with { MaxZlibExpansionRatio = value },
            nameof(PptLimits.MaxTimingNodesPerSlide) => PptLimits.Default with { MaxTimingNodesPerSlide = value },
            nameof(PptLimits.MaxTimingDepth) => PptLimits.Default with { MaxTimingDepth = value },
            _ => PptLimits.Default with { MaxPropertiesPerPropertySet = value },
        };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(limits.Validate);

        Assert.AreEqual(name, exception.ParamName);
    }

    [TestMethod]
    public void Reader_RejectsInvalidLimitsWhenItIsCreated()
    {
        PptLimits limits = PptLimits.Default with { MaxRecordCount = 0 };

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => new Run([], limits));

        Assert.AreEqual("MaxRecordCount", exception.ParamName);
    }

    // ---- The depth limit (FR-PPT-015) ----

    [TestMethod]
    public void RecordDepth_AContainerChainAtTheDefaultLimitIsRead()
    {
        var run = new Run(Chain(64));

        int deepest = Descend(run.Reader, run.Reader.Root());

        Assert.AreEqual(64, deepest);
        Assert.AreEqual(64, run.Reader.RecordCount);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void RecordDepth_AContainerOneLevelBeyondTheDefaultLimitStopsTheLoad()
    {
        var run = new Run(Chain(65));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Descend(run.Reader, run.Reader.Root()));

        Assert.AreEqual("MaxRecordDepth", exception.LimitId.Name);
        Assert.AreEqual(64, exception.ConfiguredValue);
        Assert.AreEqual(65, exception.ObservedValue);
        CollectionAssert.AreEqual(s_limitCodes, run.Codes, "The limit is reported before the exception is thrown.");
        Assert.AreEqual(64, run.Reader.RecordCount, "The record that is too deep is refused before it is counted.");
    }

    [TestMethod]
    public void RecordDepth_FollowsAConfiguredLimitAndNamesTheOffsetOfTheRecord()
    {
        var run = new Run(Chain(4), PptLimits.Default with { MaxRecordDepth = 3 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Descend(run.Reader, run.Reader.Root()));

        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);

        // Chain(4): the fourth container starts after three headers of 8 bytes.
        Assert.IsNotNull(exception.Location);
        Assert.AreEqual(24L, exception.Location.ByteOffset);
        Assert.AreEqual("PowerPoint Document", exception.Location.PartName);
    }

    [TestMethod]
    public void RecordDepth_AtomsOfAFlatStreamAreAtDepthOneAndTheirChildrenAreEmpty()
    {
        byte[] stream = [.. Atom(SomeAtom, 4), .. Container(SomeContainer, Atom(SomeAtom, 2))];
        var run = new Run(stream);

        var depths = new List<int>();
        foreach (RecordEntry record in run.Reader.Root())
        {
            depths.Add(record.Depth);
            foreach (RecordEntry child in run.Reader.Children(record))
            {
                depths.Add(child.Depth);
            }
        }

        CollectionAssert.AreEqual(s_expectedDepths, depths);
    }

    [TestMethod]
    public void RecordDepth_AWalkOfARangeStartsAtDepthOne()
    {
        byte[] stream = [.. Atom(SomeAtom, 4), .. Atom(SomeAtom, 4)];
        var run = new Run(stream, PptLimits.Default with { MaxRecordDepth = 1 });

        RecordEntry only = default;
        foreach (RecordEntry record in run.Reader.Walk(12, 24))
        {
            only = record;
        }

        Assert.AreEqual(1, only.Depth);
        Assert.AreEqual(12L, only.Offset);
    }

    // ---- The count limit (FR-PPT-015) ----

    [TestMethod]
    public void RecordCount_RecordsUpToTheLimitAreRead()
    {
        byte[] stream = [.. Atom(SomeAtom, 0), .. Atom(SomeAtom, 0), .. Atom(SomeAtom, 0)];
        var run = new Run(stream, PptLimits.Default with { MaxRecordCount = 3 });

        int read = 0;
        foreach (RecordEntry unused in run.Reader.Root())
        {
            read++;
        }

        Assert.AreEqual(3, read);
        Assert.AreEqual(3, run.Reader.RecordCount);
        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void RecordCount_TheRecordAfterTheLimitStopsTheLoad()
    {
        byte[] stream = [.. Atom(SomeAtom, 0), .. Atom(SomeAtom, 0), .. Atom(SomeAtom, 0), .. Atom(SomeAtom, 0)];
        var run = new Run(stream, PptLimits.Default with { MaxRecordCount = 3 });

        int read = 0;
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            foreach (RecordEntry unused in run.Reader.Root())
            {
                read++;
            }
        });

        Assert.AreEqual(3, read);
        Assert.AreEqual("MaxRecordCount", exception.LimitId.Name);
        Assert.AreEqual(3, exception.ConfiguredValue);
        Assert.AreEqual(4, exception.ObservedValue);
        Assert.AreEqual(24L, exception.Location?.ByteOffset);
        CollectionAssert.AreEqual(s_limitCodes, run.Codes);
    }

    [TestMethod]
    public void RecordCount_CountsEveryWalkOfTheReader()
    {
        // One container with two children: three records over two walks.
        byte[] stream = Container(SomeContainer, Atom(SomeAtom, 0), Atom(SomeAtom, 0));
        var run = new Run(stream, PptLimits.Default with { MaxRecordCount = 2 });

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => Descend(run.Reader, run.Reader.Root()));

        Assert.AreEqual(3, exception.ObservedValue);
    }

    [TestMethod]
    public void RecordCount_TrailingBytesTooShortForAHeaderAreNotRecords()
    {
        byte[] stream = [.. Atom(SomeAtom, 0), 1, 2, 3];
        var run = new Run(stream, PptLimits.Default with { MaxRecordCount = 1 });

        int read = 0;
        foreach (RecordEntry unused in run.Reader.Root())
        {
            read++;
        }

        Assert.AreEqual(1, read);
        CollectionAssert.AreEqual(s_shortRecordCodes, run.Codes, "The short tail is PS2204, not a limit.");
    }

    // ---- Lengths from the file (FR-PPT-431) ----

    [TestMethod]
    public void BufferLength_AcceptsALengthWithinTheStreamAndTheLimit()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());

        Assert.IsTrue(PptLimits.TryGetBufferLength(reporter, PptLimits.TextAtomCharactersId, 100, 100, 100, null, out int length));
        Assert.AreEqual(100, length);
        Assert.IsTrue(PptLimits.TryGetBufferLength(reporter, PptLimits.TextAtomCharactersId, 100, 0, 0, null, out length));
        Assert.AreEqual(0, length);
    }

    [TestMethod]
    [DataRow(101L, 100L)]
    [DataRow(4_000_000_000L, 12L)]
    [DataRow(-1L, 100L)]
    [DataRow(1L, -4L)]
    public void BufferLength_RefusesALengthBeyondTheStreamWithoutAllocatingOrThrowing(long declared, long remaining)
    {
        var sink = new CollectingDiagnosticsSink();

        bool ok = PptLimits.TryGetBufferLength(new DiagnosticsReporter(sink), PptLimits.TextAtomCharactersId, 1000, declared, remaining, null, out int length);

        Assert.IsFalse(ok);
        Assert.AreEqual(0, length);
        Assert.AreEqual(0, sink.Diagnostics.Count, "Damage is the caller's PS2204, not a limit.");
    }

    [TestMethod]
    public void BufferLength_ALengthWithinTheStreamButAboveTheLimitStopsTheLoad()
    {
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => PptLimits.TryGetBufferLength(reporter, PptLimits.TextAtomCharactersId, 16_777_216, 16_777_217, 20_000_000, null, out _));

        Assert.AreEqual("MaxTextAtomCharacters", exception.LimitId.Name);
        Assert.AreEqual(16_777_216L, exception.ConfiguredValue);
        Assert.AreEqual(16_777_217L, exception.ObservedValue);
        CollectionAssert.AreEqual(s_limitCodes, sink.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void BufferLength_ALengthBeyondWhatAnArrayCanHoldIsRefusedEvenWhenTheLimitAllowsIt()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        long declared = (long)Array.MaxLength + 1;

        bool ok = PptLimits.TryGetBufferLength(reporter, PptLimits.DecompressedBlobBytesId, long.MaxValue, declared, long.MaxValue, null, out int length);

        Assert.IsFalse(ok);
        Assert.AreEqual(0, length);
    }

    // ---- Which records become ranges (FR-PPT-016) ----

    [TestMethod]
    [DataRow(PngBlip, (int)PayloadKind.Blip)]
    [DataRow((ushort)0xF018, (int)PayloadKind.Blip)]
    [DataRow((ushort)0xF117, (int)PayloadKind.Blip)]
    [DataRow(SoundDataBlob, (int)PayloadKind.Sound)]
    [DataRow(ExternalOleObjectStg, (int)PayloadKind.Storage)]
    [DataRow(FontEmbedDataBlob, (int)PayloadKind.FontData)]
    [DataRow(BinaryTagDataBlob, (int)PayloadKind.BinaryTagData)]
    public void TryGetKind_RecognisesThePayloadBearingTypes(ushort type, int expected)
    {
        Assert.IsTrue(PayloadRange.TryGetKind(type, out PayloadKind kind));
        Assert.AreEqual((PayloadKind)expected, kind);
    }

    [TestMethod]
    [DataRow((ushort)0xF017)]
    [DataRow((ushort)0xF118)]
    [DataRow(SomeAtom)]
    [DataRow(SomeContainer)]
    [DataRow((ushort)0x0000)]
    public void TryGetKind_RejectsOtherTypes(ushort type)
    {
        Assert.IsFalse(PayloadRange.TryGetKind(type, out _));
    }

    [TestMethod]
    [DataRow(SoundDataBlob)]
    [DataRow(ExternalOleObjectStg)]
    [DataRow(FontEmbedDataBlob)]
    [DataRow(BinaryTagDataBlob)]
    [DataRow(PngBlip)]
    public void TryCreate_OnlyABodyLargerThan64KibIsARange(ushort type)
    {
        byte[] atBoundary = Atom(type, 65_536);
        byte[] aboveBoundary = Atom(type, 65_537);

        Assert.IsFalse(PayloadRange.TryCreate(OnlyRecord(atBoundary), out _), "64 KiB itself is copied.");
        Assert.IsTrue(PayloadRange.TryCreate(OnlyRecord(aboveBoundary), out PayloadRange range));
        Assert.AreEqual(type, range.Type);
        Assert.AreEqual(0L, range.HeaderOffset);
        Assert.AreEqual(8L, range.Offset);
        Assert.AreEqual(65_537L, range.Length);
        Assert.AreEqual(8L + 65_537L, range.EndOffset);
    }

    [TestMethod]
    public void TryCreate_KeepsTheInstanceOfTheRecord()
    {
        // The range keeps recInstance (0x6E0 here) for the picture reader, which tells the BLIP layout from it.
        byte[] stream = PictureStream(70_000, out int bodyOffset);

        PayloadRange range = RangeOf(stream);

        Assert.AreEqual(PayloadKind.Blip, range.Kind);
        Assert.AreEqual(0x6E0, range.Instance);
        Assert.AreEqual(bodyOffset, range.Offset);
        Assert.AreEqual(70_000L, range.Length);
    }

    [TestMethod]
    public void TryCreate_NeverReachesBeyondTheStreamWhenTheStatedLengthOverrunsIt()
    {
        // A sound blob that states 3 GB but has 70,000 bytes left in the stream: the range is the 70,000 bytes (FR-PPT-013, FR-PPT-431).
        byte[] stream = [.. Header(0, 0, SoundDataBlob, 3_000_000_000u), .. new byte[70_000]];
        var run = new Run(stream);

        PayloadRange range = default;
        foreach (RecordEntry record in run.Reader.Root())
        {
            Assert.IsTrue(PayloadRange.TryCreate(record, out range));
        }

        Assert.AreEqual(70_000L, range.Length);
        Assert.AreEqual(stream.Length, range.EndOffset);
        CollectionAssert.AreEqual(s_shortRecordCodes, run.Codes);
    }

    [TestMethod]
    public void TryCreate_ASmallPayloadAndAnOtherRecordAreNotRanges()
    {
        Assert.IsFalse(PayloadRange.TryCreate(OnlyRecord(Atom(PngBlip, 1000)), out PayloadRange range));
        Assert.AreEqual(default(PayloadRange), range);
        Assert.IsFalse(PayloadRange.TryCreate(OnlyRecord(Atom(SomeAtom, 100_000)), out _));
    }

    // ---- Registration without a copy (FR-PPT-016) ----

    [TestMethod]
    public void Register_ATenMebibyteBlipLeavesTheMemoryCountersUnchanged()
    {
        byte[] stream = PictureStream(TenMebibytes, out int bodyOffset);
        PayloadRange range = RangeOf(stream);
        byte[] expectedDigest = SHA256.HashData(stream.AsSpan(bodyOffset, TenMebibytes));
        using var store = new BlobStore();

        BlobId id = range.Register(store, () => new MemoryStream(stream, writable: false));

        CollectionAssert.AreEqual(expectedDigest, DigestOf(id));
        Assert.AreEqual(0L, store.MemoryBytes, "The blip is not copied into memory.");
        Assert.AreEqual(0L, store.TemporaryFileBytes);
        Assert.AreEqual(0, store.TemporaryFileCount);
        Assert.AreEqual(0L, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(0L, store.Metrics.GetBytesRead(BlobBackingKind.TemporaryFile));
        Assert.IsTrue(store.TryGetBackingKind(id, out BlobBackingKind kind));
        Assert.AreEqual(BlobBackingKind.PackageRange, kind);
        Assert.AreEqual((long)TenMebibytes, store.Get(id).Length);
    }

    [TestMethod]
    public void Register_WithAKnownIdReadsNothingUntilTheBlipIsRead()
    {
        byte[] stream = PictureStream(TenMebibytes, out int bodyOffset);
        PayloadRange range = RangeOf(stream);
        var id = new BlobId(SHA256.HashData(stream.AsSpan(bodyOffset, TenMebibytes)));
        using var store = new BlobStore();

        BlobId registered = range.Register(store, id, () => new MemoryStream(stream, writable: false));

        Assert.AreEqual(id, registered);
        Assert.AreEqual(0L, store.MemoryBytes);
        Assert.AreEqual(0L, store.Metrics.TotalBytesRead, "Registering reads no payload byte (NFR-ARC-002).");
        Assert.AreEqual(0L, store.Metrics.TotalReadOperations);

        using (Stream blip = store.Get(id).OpenRead())
        {
            byte[] firstBytes = new byte[16];
            blip.ReadExactly(firstBytes);

            CollectionAssert.AreEqual(stream.AsSpan(bodyOffset, 16).ToArray(), firstBytes);
        }

        Assert.AreEqual(16L, store.Metrics.GetBytesRead(BlobBackingKind.PackageRange), "The bytes are counted when they are read.");
        Assert.AreEqual(0L, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(0L, store.MemoryBytes, "Reading a range does not make the store hold it.");
    }

    [TestMethod]
    public void Register_ReadsTheBodyOfTheRecordAndNotItsHeader()
    {
        byte[] stream = PictureStream(70_000, out int bodyOffset);
        PayloadRange range = RangeOf(stream);
        using var store = new BlobStore();

        BlobId id = range.Register(store, () => new MemoryStream(stream, writable: false));

        using Stream blip = store.Get(id).OpenRead();
        using var copy = new MemoryStream();
        blip.CopyTo(copy);
        CollectionAssert.AreEqual(stream.AsSpan(bodyOffset).ToArray(), copy.ToArray());
    }

    [TestMethod]
    public void Register_AnEqualPayloadInTwoRecordsIsStoredOnce()
    {
        byte[] first = PictureStream(70_000, out _);
        byte[] second = PictureStream(70_000, out _);
        using var store = new BlobStore();

        BlobId one = RangeOf(first).Register(store, () => new MemoryStream(first, writable: false));
        BlobId two = RangeOf(second).Register(store, () => new MemoryStream(second, writable: false));

        Assert.AreEqual(one, two);
        Assert.AreEqual(1, store.Count);
    }

    [TestMethod]
    public void Register_RangeOfAPicturesStreamOfACompoundFileReadsFromTheFile()
    {
        byte[] pictures = PictureStream(TenMebibytes, out int bodyOffset);
        var file = CompoundFile.Create();
        file.Root.AddStream("PowerPoint Document").SetContent(new byte[] { 1, 2, 3, 4 });
        file.Root.AddStream("Pictures").SetContent(pictures);
        byte[] saved;
        using (var saveScope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink())))
        using (var output = new MemoryStream())
        {
            file.Save(output, new CfbWriteOptions(), saveScope);
            saved = output.ToArray();
        }

        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        using var scope = new OperationScope(ResourceLimits.Server, reporter);
        using var source = new MemoryStream(saved, writable: false);
        using var opened = CompoundFile.Open(source, scope);
        var set = PptStreamSet.Open(opened, "deck.ppt", reporter);
        Assert.IsNotNull(set.Pictures);
        using var store = new BlobStore();

        // The record header is read from the first bytes of the stream; the body is registered as a range of the stream of the file.
        byte[] head = new byte[RecordHeader.Size];
        using (Stream first = set.OpenPictures())
        {
            first.ReadExactly(head);
        }

        Assert.IsTrue(RecordHeader.TryRead(head, out RecordHeader header));
        var record = new RecordEntry(header, 0, header.Length);
        Assert.IsTrue(PayloadRange.TryCreate(record, out PayloadRange range));
        BlobId id = range.Register(store, set.Pictures.OpenRead);

        CollectionAssert.AreEqual(SHA256.HashData(pictures.AsSpan(bodyOffset)), DigestOf(id));
        Assert.AreEqual(0L, store.MemoryBytes);
        Assert.AreEqual(0L, store.Metrics.GetBytesRead(BlobBackingKind.Memory));
        Assert.AreEqual(0, sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Register_RejectsNullArguments()
    {
        PayloadRange range = RangeOf(PictureStream(70_000, out _));
        using var store = new BlobStore();

        Assert.ThrowsExactly<ArgumentNullException>(() => range.Register(null!, () => new MemoryStream()));
        Assert.ThrowsExactly<ArgumentNullException>(() => range.Register(store, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => range.Register(null!, BlobId.Compute([1]), () => new MemoryStream()));
        Assert.ThrowsExactly<ArgumentNullException>(() => range.Register(store, BlobId.Compute([1]), null!));
    }

    private static RecordEntry OnlyRecord(byte[] stream)
    {
        var run = new Run(stream);
        foreach (RecordEntry record in run.Reader.Root())
        {
            return record;
        }

        throw new AssertFailedException("The stream has no record.");
    }

    // The 32 digest bytes of an id, from its 64-digit text form, so that the comparison does not use the code under test to hash.
    private static byte[] DigestOf(BlobId id)
    {
        return Convert.FromHexString(id.ToString());
    }
}
