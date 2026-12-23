// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using static PowerSharp.Primitives.Tests.ImageFixtures;

namespace PowerSharp.Primitives.Tests;

/// <summary>
/// The robustness and allocation suite of the header sniffers (T14.07.04, FR-IMG-172, FR-IMG-176, NFR-IMG-008): every
/// truncation, seeded mutation and random tail of the corpus, hostile field values, cycles and floods in each container
/// format, streams that return short reads, end early, throw or never end, the read-byte accounting of streams that cannot
/// seek, the allocation of the span path and a time bound. Every input must end without an exception, with a result that
/// passes <see cref="AssertSound"/>, and with the same answer from the span and from the seekable stream.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SnifferRobustnessTests
{
    private const long WindowBytes = 64 * 1024;

    private static readonly SniffOptions s_small = new() { MaxFrames = 8, MaxTiffPages = 8, MaxIfdEntries = 64, MaxScanBytes = 128 * 1024 };

    // Field values that break arithmetic: zero, one, the signed and unsigned maxima and the sign bit.
    private static readonly uint[] s_hostile32 = [0, 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, 0x00010000, 0x0000FFFF];

    private static readonly ushort[] s_hostile16 = [0, 1, 0x7FFF, 0x8000, 0xFFFF];

    // ---------------------------------------------------------------------------------------------------------------
    // Truncation, mutation, random data
    // ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void EveryPrefix_OfEveryCorpusFixture_GivesASoundResultFromEveryEntryPoint()
    {
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int length = 0; length <= bytes.Length; length++)
            {
                RunAll(name + " prefix " + length, bytes[..length], null, strictForward: true);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void PrefixesAroundTheWindowBounds_OfLongInputs_GiveASoundResultFromEveryEntryPoint()
    {
        // Inputs longer than the 64 KiB window: the cut falls inside the skipped data, at the window edge and just beyond it.
        byte[][] inputs =
        [
            PngImage(40, 30, 8, 2, 0, PngChunk("iCCP", new byte[70_000]), PngPhys(2835, 2835, 1)),
            JpegImage(JpegPadding(65_000), JpegPadding(65_000), JpegFrame(0xC0, 8, 7, 9, 3)),
            Concat(Ascii("<!--"), new byte[WindowBytes + 100], Ascii("--><svg width=\"1\" height=\"1\"/>")),
            Gzip(new string(' ', 70_000) + "<svg width=\"5\" height=\"5\"/>"),
            TiffRgb(false, false, 3, 20, 20, TagBytes(700, new byte[70_000])),
            GifImage(8, 8, 20_000),
        ];

        foreach (byte[] bytes in inputs)
        {
            foreach (long length in CutPoints(bytes.Length))
            {
                RunAll("length " + length, bytes[..(int)length], null, strictForward: false);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void SeededMutations_OfEveryCorpusFixture_GiveASoundResultFromEveryEntryPoint()
    {
        Random random = TestRandom.CreateWithSeed(14_070_401);
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int round = 0; round < 250; round++)
            {
                byte[] mutated = Corrupt(random, bytes);
                // A forward-only stream cannot go back to a field that a damaged offset points behind, so it may know less than a span.
                RunAll(name + " round " + round, mutated, round % 2 == 0 ? s_small : null, strictForward: false);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void ValidHeadersFollowedByRandomTails_GiveASoundResultFromEveryEntryPoint()
    {
        Random random = TestRandom.CreateWithSeed(14_070_402);
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int round = 0; round < 40; round++)
            {
                // Keep a random part of the header and replace the rest with noise, sometimes more than the 64 KiB window.
                int keep = random.Next(0, bytes.Length + 1);
                int tail = round % 10 == 0 ? random.Next(60_000, 90_000) : random.Next(0, 600);
                byte[] data = new byte[keep + tail];
                bytes.AsSpan(0, keep).CopyTo(data);
                random.NextBytes(data.AsSpan(keep));
                RunAll(name + " round " + round, data, s_small, strictForward: false);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void RandomBytes_GiveASoundResultFromEveryEntryPoint()
    {
        Random random = TestRandom.CreateWithSeed(14_070_403);
        for (int round = 0; round < 3000; round++)
        {
            byte[] data = new byte[random.Next(0, 300)];
            random.NextBytes(data);
            RunAll("round " + round, data, s_small, strictForward: true);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void HostileFieldValues_AtEveryOffsetOfEveryFixture_GiveASoundResult()
    {
        // Each 16-bit and 32-bit field of each fixture, in both byte orders, is set to a value that breaks arithmetic: this reaches
        // huge sizes, counts, offsets and lengths, and the cycles they make, in every container format.
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            byte[] work = (byte[])bytes.Clone();
            for (int offset = 0; offset + 2 <= bytes.Length; offset++)
            {
                foreach (ushort value in s_hostile16)
                {
                    foreach (bool bigEndian in new[] { false, true })
                    {
                        Span<byte> field = work.AsSpan(offset, 2);
                        if (bigEndian)
                        {
                            BinaryPrimitives.WriteUInt16BigEndian(field, value);
                        }
                        else
                        {
                            BinaryPrimitives.WriteUInt16LittleEndian(field, value);
                        }

                        SpanOnly(name + " u16 at " + offset, work, s_small);
                        field.Clear();
                        bytes.AsSpan(offset, 2).CopyTo(field);
                    }
                }

                if (offset + 4 > bytes.Length)
                {
                    continue;
                }

                foreach (uint value in s_hostile32)
                {
                    foreach (bool bigEndian in new[] { false, true })
                    {
                        Span<byte> field = work.AsSpan(offset, 4);
                        if (bigEndian)
                        {
                            BinaryPrimitives.WriteUInt32BigEndian(field, value);
                        }
                        else
                        {
                            BinaryPrimitives.WriteUInt32LittleEndian(field, value);
                        }

                        SpanOnly(name + " u32 at " + offset, work, s_small);
                        bytes.AsSpan(offset, 4).CopyTo(field);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void HostileFieldValues_AcrossEntryPoints_AgreeOnASample()
    {
        // The exhaustive test above runs on spans; a seeded sample of the same overwrites goes through both stream kinds.
        Random random = TestRandom.CreateWithSeed(14_070_404);
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int round = 0; round < 150; round++)
            {
                byte[] work = (byte[])bytes.Clone();
                if (bytes.Length >= 4)
                {
                    int offset = random.Next(0, bytes.Length - 3);
                    uint value = s_hostile32[random.Next(s_hostile32.Length)];
                    if (random.Next(2) == 0)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(work.AsSpan(offset, 4), value);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(work.AsSpan(offset, 4), value);
                    }
                }

                RunAll(name + " round " + round, work, s_small, strictForward: false);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Hostile structures: cycles, floods and huge declared sizes
    // ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-IMG-172")]
    [Requirement("FR-IMG-176")]
    public void TiffDirectoryChains_WithCycles_StopAtTheRepeat()
    {
        foreach (bool bigTiff in new[] { false, true })
        {
            foreach (bool bigEndian in new[] { false, true })
            {
                string label = (bigTiff ? "bigtiff " : "tiff ") + (bigEndian ? "be" : "le");
                byte[] twoPages = TiffRgb(bigEndian, bigTiff, 2, 10, 10);
                int first = bigTiff ? 16 : 8;
                int second = first + DirectorySize(twoPages, first, bigTiff, bigEndian);

                // The first directory points to itself.
                byte[] selfLoop = SetNext(twoPages, first, first, bigTiff, bigEndian);
                Assert.AreEqual(1, RunAll(label + " self", selfLoop, null, strictForward: true)!.FrameCount, label);

                // The second directory points back to the first.
                byte[] backToFirst = SetNext(twoPages, second, first, bigTiff, bigEndian);
                Assert.AreEqual(2, RunAll(label + " back", backToFirst, null, strictForward: true)!.FrameCount, label);

                // The second directory points to itself.
                byte[] secondLoop = SetNext(twoPages, second, second, bigTiff, bigEndian);
                Assert.AreEqual(2, RunAll(label + " second", secondLoop, null, strictForward: true)!.FrameCount, label);

                // A pointer into the middle of an entry reads garbage as a directory header and must end quietly.
                byte[] misaligned = SetNext(twoPages, first, first + 3, bigTiff, bigEndian);
                _ = RunAll(label + " misaligned", misaligned, null, strictForward: true);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void TiffPageChain_LongerThanTheCap_IsCountedUpToMaxTiffPages()
    {
        byte[] tiff = Tiff(false, false, 20_000, TagLong(false, 256, 10), TagLong(false, 257, 10));

        Assert.AreEqual(10_000, RunAll("default", tiff, null, strictForward: false)!.FrameCount);
        Assert.AreEqual(5_000, RunAll("5000", tiff, new SniffOptions { MaxTiffPages = 5_000 }, strictForward: false)!.FrameCount);
        Assert.AreEqual(1, RunAll("1", tiff, new SniffOptions { MaxTiffPages = 1 }, strictForward: false)!.FrameCount);

        // A forward-only stream pays 30 bytes per directory against a budget of 64 KiB plus 16 bytes per page: it counts fewer pages here.
        Assert.IsTrue(SniffHarness.Stream(tiff, seekable: false)!.FrameCount > 5_000);

        // A lower MaxFrames does not apply to TIFF pages.
        Assert.AreEqual(200, RunAll("frames", tiff, new SniffOptions { MaxFrames = 3, MaxTiffPages = 200 }, strictForward: false)!.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void TiffDirectories_WithHostileCountsAndOffsets_NeverThrow()
    {
        byte[] valid = TiffRgb(false, false, 1, 10, 10);
        byte[] validBig = TiffRgb(false, true, 1, 10, 10);
        foreach (ushort count in new ushort[] { 0, 1, 255, 4_096, 4_097, 65_535 })
        {
            byte[] counted = (byte[])valid.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(counted.AsSpan(8), count);
            _ = RunAll("count " + count, counted, null, strictForward: false);
        }

        foreach (ulong count in new ulong[] { 0, 1, 4_097, 0xFFFFFFFF, 0x7FFFFFFFFFFFFFFF, ulong.MaxValue })
        {
            byte[] counted = (byte[])validBig.Clone();
            BinaryPrimitives.WriteUInt64LittleEndian(counted.AsSpan(16), count);
            _ = RunAll("big count " + count, counted, null, strictForward: false);
        }

        foreach (uint offset in new uint[] { 0, 1, 7, 8, 9, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF })
        {
            byte[] moved = (byte[])valid.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(moved.AsSpan(4), offset);
            _ = RunAll("first directory at " + offset, moved, null, strictForward: false);
        }

        // Every entry of the first directory: type, count and value offset set to extremes.
        int entries = BinaryPrimitives.ReadUInt16LittleEndian(valid.AsSpan(8));
        foreach (uint hostile in s_hostile32)
        {
            for (int entry = 0; entry < entries; entry++)
            {
                byte[] work = (byte[])valid.Clone();
                int at = 10 + (12 * entry);
                BinaryPrimitives.WriteUInt32LittleEndian(work.AsSpan(at + 4), hostile);
                _ = RunAll("entry " + entry + " count " + hostile, work, null, strictForward: false);
                work = (byte[])valid.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(work.AsSpan(at + 8), hostile);
                _ = RunAll("entry " + entry + " value " + hostile, work, null, strictForward: false);
                work = (byte[])valid.Clone();
                BinaryPrimitives.WriteUInt16LittleEndian(work.AsSpan(at + 2), (ushort)hostile);
                _ = RunAll("entry " + entry + " type " + hostile, work, null, strictForward: false);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void IsoBmffBoxes_WithoutProgressOrWithHugeSizes_NeverThrowAndAreBounded()
    {
        byte[] ftyp = IsoBox("ftyp", Ascii("avif"), U32(true, 0), Ascii("avif"), Ascii("mif1"));
        byte[] free = IsoBox("free");
        byte[] zeroes = new byte[200_000];

        // A flood of tiny boxes inside meta, with and without the real content behind it.
        byte[] flood = Repeat(free, 100_000);
        _ = RunAll("flood", Concat(ftyp, IsoFullBox("meta", 0, 0, flood)), null, strictForward: false);

        // Box headers that cannot advance: size 0 (to the end), size 1 with a large size that is small, huge or wrapping, sizes 2 to 7.
        foreach (uint size in new uint[] { 0, 1, 2, 3, 4, 7, 8, 9, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF })
        {
            byte[] box = Concat(U32(true, size), Ascii("free"), zeroes);
            _ = RunAll("child size " + size, Concat(ftyp, IsoFullBox("meta", 0, 0, box, box)), null, strictForward: false);
            _ = RunAll("top size " + size, Concat(ftyp, box), null, strictForward: false);
        }

        foreach (ulong large in new ulong[] { 0, 8, 15, 16, 17, 0x7FFFFFFFFFFFFFFF, 0x8000000000000000, ulong.MaxValue })
        {
            byte[] box = Concat(U32(true, 1), Ascii("meta"), U64(true, large), zeroes);
            _ = RunAll("large size " + large, Concat(ftyp, box), null, strictForward: false);
            byte[] iprp = Concat(U32(true, 1), Ascii("iprp"), U64(true, large), zeroes);
            _ = RunAll("large iprp " + large, Concat(ftyp, IsoFullBox("meta", 0, 0, iprp)), null, strictForward: false);
        }

        // A deeply repeated item property association: 2^32 - 1 entries declared, 255 associations each, in 200 KB of data.
        byte[] association = new byte[200_000];
        BinaryPrimitives.WriteUInt32BigEndian(association, 0xFFFFFFFF);
        for (int i = 4; i + 3 < association.Length; i += 3)
        {
            association[i] = 0;
            association[i + 1] = 1;
            association[i + 2] = 0xFF;
        }

        byte[] ipma = IsoBox("ipma", Concat([0, 0, 0, 0], association));
        byte[] ipco = IsoBox("ipco", Repeat(IsoIspe(10, 10), 1000));
        byte[] iprpBox = IsoBox("iprp", ipco, ipma);
        byte[] pitm = IsoFullBox("pitm", 0, 0, [0, 1]);
        _ = RunAll("ipma flood", Concat(ftyp, IsoFullBox("meta", 0, 0, pitm, iprpBox)), null, strictForward: false);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Gif_WithMoreFramesOrBlocksThanTheCaps_IsCountedUpToTheCap()
    {
        byte[] frames = GifImage(10, 10, 100_000);
        Assert.AreEqual(1_000, RunAll("100000 frames", frames, null, strictForward: false)!.FrameCount);
        Assert.AreEqual(8, RunAll("small cap", frames, s_small, strictForward: false)!.FrameCount);

        // Extension blocks without a frame: bounded by the block cap, and by the 64 KiB read budget on a stream.
        byte[] extensions = Concat(GifImage(10, 10, 0, trailer: false), Repeat([0x21, 0xFE, 0x00], 1_500_000), GifImage(10, 10, 1)[(13 + 6)..]);
        Watch(() => RunAll("extensions", extensions, null, strictForward: false), 2_000);

        // One endless sub-block chain (length 1, 16 MiB): the walk ends at the scan bound.
        byte[] chain = new byte[16 * 1024 * 1024];
        byte[] head = GifImage(10, 10, 0, trailer: false);
        head.CopyTo(chain, 0);
        chain[head.Length] = 0x2C;
        chain[head.Length + 9] = 0;
        chain[head.Length + 10] = 2;
        for (int i = head.Length + 11; i + 1 < chain.Length; i += 2)
        {
            chain[i] = 1;
            chain[i + 1] = 0x55;
        }

        Watch(() => RunAll("sub-block chain", chain, null, strictForward: false), 2_000);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Jpeg_WithSegmentsThatDoNotAdvanceOrNeverEnd_IsRejectedWithinTheBounds()
    {
        byte[] sof = JpegFrame(0xC0, 8, 33, 22, 3);

        // Empty segments, segments with an impossible length (0 and 1), fill bytes, and a missing marker.
        _ = ExpectNo("5000 empty segments", JpegImage(Repeat(JpegSegment(0xFE, []), 5_000), sof));
        _ = ExpectNo("length 0", JpegImage(Repeat([0xFF, 0xE0, 0x00, 0x00], 6_000), sof));
        _ = ExpectNo("length 1", JpegImage(Repeat([0xFF, 0xE0, 0x00, 0x01], 6_000), sof));
        _ = ExpectNo("fill bytes", JpegImage(Repeat([0xFF], 100_000), sof));
        _ = ExpectNo("no marker prefix", Concat([0xFF, 0xD8], Repeat([0x12], 100_000), sof));
        _ = ExpectNo("standalone markers", JpegImage(Repeat([0xFF, 0xD0], 100_000), sof));

        // The first frame marker lies behind 40 KiB, 100 KiB and 17 MiB of segments.
        byte[] near = JpegImage(JpegPadding(40_000), sof);
        byte[] far = JpegImage(JpegPadding(65_000), JpegPadding(40_000), sof);
        Assert.AreEqual(33, RunAll("near", near, new SniffOptions { MaxScanBytes = 64 * 1024 }, strictForward: true)!.PixelWidth);
        _ = ExpectNo("far with a small scan bound", far, new SniffOptions { MaxScanBytes = 64 * 1024 });
        Assert.AreEqual(33, RunAll("far", far, null, strictForward: true)!.PixelWidth);

        List<byte[]> segments = [];
        for (int i = 0; i < 260; i++)
        {
            segments.Add(JpegPadding(65_000));
        }

        segments.Add(sof);
        byte[] beyondSixteenMiB = JpegImage([.. segments]);
        Watch(() => ExpectNo("17 MiB of segments", beyondSixteenMiB), 2_000);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void HugeDeclaredSizes_AreRejectedOrCappedWithoutOverflow()
    {
        // Pixel sizes and counts at the limits of their integer types.
        foreach (uint size in new uint[] { 0, 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF })
        {
            _ = RunAll("png " + size, PngImage(size, size, 8, 2, 0), null, strictForward: true);
            _ = RunAll("png actl " + size, PngImage(1, 1, 8, 2, 0, PngActl(size)), null, strictForward: true);
            _ = RunAll("png phys " + size, PngImage(1, 1, 8, 2, 0, PngPhys(size, size, 1)), null, strictForward: true);
            _ = RunAll("tiff " + size, TiffRgb(false, false, 1, size, size), null, strictForward: true);
            _ = RunAll("bigtiff " + size, TiffRgb(true, true, 1, size, size), null, strictForward: true);
            _ = RunAll("avif " + size, IsoImage("avif", 1, [IsoIspe(size, size)], IsoAssociation(1, 1)), null, strictForward: true);
            _ = RunAll("jxl " + size, JxlCodestream(size, size), null, strictForward: true);
        }

        foreach (int size in new[] { int.MinValue, int.MinValue + 1, -1, 0, 1, int.MaxValue })
        {
            foreach (uint header in new uint[] { 12, 16, 40, 52, 56, 64, 108, 124 })
            {
                _ = RunAll("bmp " + header + " " + size, BmpImage(header, size, size, 24, 0, size, size), null, strictForward: true);
                _ = RunAll("bmp width " + header + " " + size, BmpImage(header, size, 1, 8), null, strictForward: true);
                _ = RunAll("bmp height " + header + " " + size, BmpImage(header, 1, size, 8), null, strictForward: true);
            }

            _ = RunAll("emf " + size, EmfHeader([size, size, size, size], [size, size, size, size], size, size, size, size, size, size), null, strictForward: true);
            _ = RunAll("emf extremes", EmfHeader([int.MinValue, int.MinValue, int.MaxValue, int.MaxValue], [int.MinValue, int.MinValue, int.MaxValue, int.MaxValue], 1, 1, 1, 1, 1, 1), null, strictForward: true);
            _ = RunAll("emf unit " + size, EmfHeader([0, 0, 10, 10], [0, 0, 100, 100], size, size, 1, 1), null, strictForward: true);
        }

        foreach (short value in new short[] { short.MinValue, -1, 0, 1, short.MaxValue })
        {
            foreach (ushort inch in new ushort[] { 0, 1, 1440, ushort.MaxValue })
            {
                _ = RunAll("wmf " + value + " " + inch, WmfPlaceableImage(value, value, short.MinValue, short.MaxValue, inch), null, strictForward: true);
                _ = RunAll("wmf standard " + value, WmfRecords((0x0103, [(ushort)value]), (0x020C, [(ushort)value, (ushort)value])), null, strictForward: true);
            }
        }

        foreach (ushort transfer in new ushort[] { 0, 16, 18, 65_535 })
        {
            _ = RunAll("avif depth " + transfer, IsoImage("avif", 1, [IsoIspe(8, 8), IsoPixi(255, 255), IsoColrNclx(transfer, 0)], IsoAssociation(1, 1, 2, 3)), null, strictForward: true);
        }

        foreach (uint ratio in new uint[] { 0, 1, 7 })
        {
            foreach (int orientation in new[] { 0, 1, 7, 8, 255 })
            {
                _ = RunAll("jxl " + ratio + " " + orientation, JxlCodestream(0x3FFFFFFF, 0x3FFFFFFF, (int)ratio, orientation, animated: true), null, strictForward: true);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void FloodsOfChunks_AreBoundedByTheirCaps()
    {
        // PNG: 100,000 empty chunks after the header, and chunk lengths at and beyond the end of any address space.
        byte[] png = PngHeaderOnly(5, 6, 8, 2, Repeat(PngChunk("tEXt"), 100_000));
        Assert.AreEqual(5, RunAll("png flood", png, null, strictForward: false)!.PixelWidth);
        foreach (uint length in new uint[] { 0x7FFFFFFF, 0x80000000, 0xFFFFFFF0, 0xFFFFFFFF })
        {
            byte[] lying = PngHeaderOnly(5, 6, 8, 2, Concat(U32(true, length), Ascii("iCCP"), new byte[64]), PngPhys(1, 1, 1));
            _ = RunAll("png length " + length, lying, null, strictForward: true);
        }

        // WebP: chunk sizes that overflow, RIFF sizes that lie, 100,000 chunks and 100,000 animation frames.
        foreach (uint size in new uint[] { 0, 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFE, 0xFFFFFFFF })
        {
            _ = RunAll("webp chunk " + size, Concat(Ascii("RIFF"), U32(false, size), Ascii("WEBP"), Ascii("VP8X"), U32(false, size), new byte[100]), null, strictForward: true);
            _ = RunAll("webp riff " + size, Concat(Ascii("RIFF"), U32(false, size), Ascii("WEBP"), RiffChunk("VP8 ", new byte[40])), null, strictForward: true);
        }

        byte[] canvas = [0x02, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        byte[] webp = RiffWebP(RiffChunk("VP8X", canvas), Repeat(RiffChunk("ANMF", new byte[16]), 100_000));
        _ = RunAll("webp frames", webp, null, strictForward: false);
        Assert.IsTrue(RunAll("webp small cap", webp, s_small, strictForward: false)?.FrameCount <= 8);

        // WMF: records of 0, 1 and 2 words (which cannot advance), a record that spans the address space, and 100,000 records.
        byte[] wmfHeader = WmfRecords()[..^6];
        foreach (uint words in new uint[] { 0, 1, 2, 3, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF })
        {
            byte[] record = Concat(U32(false, words), U16(false, 0x020C), new byte[8]);
            _ = RunAll("wmf record " + words, Concat(wmfHeader, Repeat(record, 10)), null, strictForward: true);
        }

        byte[] small = Concat(U32(false, 3), U16(false, 0x0001));
        _ = RunAll("wmf flood", Concat(wmfHeader, Repeat(small, 100_000), Concat(U32(false, 5), U16(false, 0x020C), [8, 0, 8, 0])), null, strictForward: false);

        // JPEG XL: a container of 100,000 tiny boxes, boxes with huge sizes, and codestreams of constant bits.
        byte[] jxlSignature = JxlContainer(JxlCodestream(8, 8))[..12];
        _ = RunAll("jxl boxes", Concat(jxlSignature, Repeat(IsoBox("free"), 100_000)), null, strictForward: false);
        foreach (uint size in new uint[] { 0, 1, 7, 8, 0x80000000, 0xFFFFFFFF })
        {
            _ = RunAll("jxl box " + size, Concat(jxlSignature, U32(true, size), Ascii("jxlc"), U64(true, size), new byte[100]), null, strictForward: true);
        }

        foreach (byte fill in new byte[] { 0x00, 0x55, 0xAA, 0xFF })
        {
            _ = RunAll("jxl bits " + fill, Concat([0xFF, 0x0A], Repeat([fill], 200)), null, strictForward: true);
        }

        // ICO and CUR: the maximum directory of 65,535 entries.
        var entries = new (int, int, int)[65_535];
        Array.Fill(entries, (16, 16, 8));
        byte[] ico = IconImage(1, entries);
        Assert.AreEqual(1_000, RunAll("ico", ico, null, strictForward: false)!.FrameCount);
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    [Requirement("FR-IMG-176")]
    public void HostileXml_GivesASoundResultFromEveryEntryPoint()
    {
        string many = string.Concat(Enumerable.Repeat(" a=\"1\"", 100_000));
        string[] documents =
        [
            "<svg" + many + "/>",
            "<svg width=\"" + new string('9', 70_000) + "\" height=\"5\"/>",
            "<svg width=\"1e999999999\" height=\"1E-999999999\" viewBox=\"1e400 1e400 1e400 1e400\"/>",
            "<svg width=\"-1\" height=\"-0\" viewBox=\"0 0 0 0\"/>",
            "<svg width=\"0.000000000000000000000000000000000000000000000001cm\" height=\"1e308in\"/>",
            "<svg width=\"NaN\" height=\"Infinity\" viewBox=\"NaN NaN Infinity -Infinity\"/>",
            "<!--" + new string('-', 70_000),
            "<?xml " + new string('x', 70_000),
            "<![CDATA[" + new string('x', 70_000),
            "<!DOCTYPE svg [" + string.Concat(Enumerable.Repeat("<!ENTITY a \"&a;&a;&a;&a;\">", 2_000)) + "]><svg width=\"&a;\" height=\"&a;\"/>",
            "<!DOCTYPE svg " + string.Concat(Enumerable.Repeat("[", 30_000)) + "<svg/>",
            string.Concat(Enumerable.Repeat("<a>", 30_000)) + "<svg/>",
            string.Concat(Enumerable.Repeat("<!-- -->", 9_000)) + "<svg width=\"2\" height=\"2\"/>",
            new string(' ', 70_000) + "<svg width=\"2\" height=\"2\"/>",
            "<svg width='1" + new string('\'', 10) + " height=\"2\"/>",
            "<svg width=\"1\" width=\"2\" width=\"3\" height=\"2\" viewBox=\"1,2;3 4\"/>",
            "<svg:svg xmlns:svg=\"u\" svg:width=\"3\" width=\"4\" height=\"5\"/>",
            "<svg" + new string('\0', 5_000) + "/>",
            "﻿﻿<svg/>",
        ];

        foreach (string document in documents)
        {
            Watch(() => RunAll("utf8 " + document[..Math.Min(24, document.Length)], Encoding.UTF8.GetBytes(document), null, strictForward: false), 2_000);
            Watch(() => RunAll("utf16", Utf16(document[..Math.Min(40_000, document.Length)], bigEndian: false, bom: true), null, strictForward: false), 2_000);
            Watch(() => RunAll("utf16 be", Utf16(document[..Math.Min(40_000, document.Length)], bigEndian: true, bom: false), null, strictForward: false), 2_000);
        }

        // Odd lengths, lone byte-order marks and half characters.
        foreach (byte[] bytes in new byte[][] { [0xFF, 0xFE], [0xFE, 0xFF], [0xFF, 0xFE, 0x3C], [0xFE, 0xFF, 0x00], [0xEF, 0xBB, 0xBF], [0xEF, 0xBB], [0x3C, 0x00, 0x73], [0x00, 0x3C, 0x00, 0x73, 0x00] })
        {
            _ = RunAll("odd", bytes, null, strictForward: true);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    [Requirement("FR-IMG-176")]
    public void GzipBombs_AreInflatedOnlyUpToTheSvgWindow()
    {
        // 16 MiB of zeros compress to about 16 KB; a sniffer that inflated it all would take 16 MiB of memory and visible time.
        byte[] zeros = new byte[16 * 1024 * 1024];
        byte[] bomb = GzipBytes(zeros, CompressionLevel.Fastest);
        Assert.AreEqual(ImageFormat.Unknown, Watch(() => ImageSniffer.DetectFormat(bomb), 2_000));
        _ = Watch(() => RunAll("bomb", bomb, null, strictForward: true), 2_000);

        // A real root element first, then the bomb: still an SVG, still bounded.
        byte[] svg = Ascii("<svg width=\"30\" height=\"20\">");
        svg.CopyTo(zeros, 0);
        byte[] svgBomb = GzipBytes(zeros, CompressionLevel.Fastest);
        ImageInfo? info = Watch(() => RunAll("svg bomb", svgBomb, null, strictForward: true), 2_000);
        Assert.IsNotNull(info);
        Assert.AreEqual(ImageFormat.Svg, info.Format);

        long before = GC.GetAllocatedBytesForCurrentThread();
        _ = ImageSniffer.TryIdentify(svgBomb, out _);
        _ = ImageSniffer.TryIdentify(svgBomb, out _);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.IsLessThan(1_000_000, allocated, "the inflater must not grow with the expanded size");

        // Headers with every flag set and not enough bytes, and field lengths that point past the data.
        foreach (byte flags in new byte[] { 0x01, 0x02, 0x04, 0x08, 0x10, 0x1E, 0xFF })
        {
            foreach (byte[] tail in new byte[][] { [], [0xFF, 0xFF], [0xFF, 0xFF, 0x41, 0x42], new byte[100], Repeat([0x41], 70_000) })
            {
                _ = RunAll("gzip flags " + flags, Concat([0x1F, 0x8B, 0x08, flags, 0, 0, 0, 0, 0, 3], tail), null, strictForward: false);
            }
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Streams: short reads, early ends, failures, endless data
    // ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void Streams_ThatReturnOneByteAtATime_GiveTheSpanResult()
    {
        Random random = TestRandom.CreateWithSeed(14_070_405);
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int round = 0; round < 6; round++)
            {
                byte[] data = round == 0 ? bytes : Corrupt(random, bytes);
                foreach (bool seekable in new[] { true, false })
                {
                    // Reads that return everything are the reference for the same kind of stream.
                    ImageInfo? expected = SniffHarness.Stream(data, seekable);
                    foreach (int chunk in new[] { 1, 3, 7 })
                    {
                        using HostileStream stream = new(data, seekable) { MaxPerRead = chunk };
                        Assert.AreEqual(expected is not null, ImageSniffer.TryIdentify(stream, out ImageInfo? actual), name + " round " + round + " chunk " + chunk);
                        Assert.AreEqual(expected, actual, name + " round " + round + " chunk " + chunk);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Streams_ThatEndEarlierThanTheirLengthSays_NeverThrow()
    {
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            foreach (long end in new long[] { 0, 1, 2, 3, 8, 12, 13, 30, 64, 65, bytes.Length / 2, bytes.Length - 1 })
            {
                if (end < 0 || end > bytes.Length)
                {
                    continue;
                }

                foreach (bool seekable in new[] { true, false })
                {
                    using HostileStream stream = new(bytes, seekable) { EndsAt = end };
                    if (ImageSniffer.TryIdentify(stream, out ImageInfo? info))
                    {
                        AssertSound(name + " end " + end, info, SniffOptions.Default);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Streams_ThatThrow_SurfaceTheirOwnExceptionAndKeepTheirPosition()
    {
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int failOn = 1; failOn <= 4; failOn++)
            {
                foreach (bool seekable in new[] { true, false })
                {
                    using HostileStream stream = new(Concat(new byte[3], bytes), seekable);
                    if (seekable)
                    {
                        stream.Position = 3;
                    }
                    else
                    {
                        _ = stream.Read(new byte[3], 0, 3);
                    }

                    stream.ResetReadCount();
                    stream.FailOnRead = failOn;

                    try
                    {
                        _ = ImageSniffer.TryIdentify(stream, out _);
                    }
                    catch (IOException)
                    {
                        // The failure of the medium is the caller's to handle; anything else is a bug.
                    }

                    if (seekable)
                    {
                        Assert.AreEqual(3, stream.Position, name + " failing read " + failOn);
                    }
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void Streams_AtOrBeyondTheirEnd_AreRejected()
    {
        foreach ((string _, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            using MemoryStream stream = new(bytes);
            stream.Position = bytes.Length;
            Assert.IsFalse(ImageSniffer.TryIdentify(stream, out _));
            Assert.AreEqual(bytes.Length, stream.Position);
            stream.Position = bytes.Length + 1000;
            Assert.IsFalse(ImageSniffer.TryIdentify(stream, out _));
            Assert.AreEqual(bytes.Length + 1000, stream.Position);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void ForwardStream_OfATruncatedTiff_KeepsTheFieldsBeforeTheCut()
    {
        // The value of BitsPerSample lies behind the cut: the failed skip must not drop the entries that were read before it.
        byte[] tiff = TiffRgb(false, false, 1, 600, 400, TagShort(false, 274, 6));
        byte[] cut = tiff[..(10 + (12 * 5) - 2)];

        ImageInfo expected = SniffHarness.Read(cut, streamMayDiffer: false);
        Assert.AreEqual(600, expected.PixelWidth);
        Assert.AreEqual(ImageColorType.Rgb, expected.ColorType);
        Assert.AreEqual(expected, SniffHarness.Stream(cut, seekable: false));
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void EndlessStreams_AreReadOnlyWithinTheirByteLimits()
    {
        // A header followed by data that never ends: a stream that cannot seek must stop at the limit of its format.
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            foreach (SniffOptions? options in new SniffOptions?[] { null, s_small })
            {
                SniffOptions limits = options ?? SniffOptions.Default;
                using HostileStream stream = new(bytes, seekable: false) { EndlessFill = 0x00 };
                _ = ImageSniffer.TryIdentify(stream, out ImageInfo? info, options);
                ImageFormat format = ImageSniffer.DetectFormat(bytes);
                Assert.IsTrue(stream.BytesRead <= ReadLimit(format, limits), name + " read " + stream.BytesRead);
                if (info is not null)
                {
                    AssertSound(name, info, limits);
                }
            }
        }

        // Endless fill bytes behind a JPEG header: the scan bound ends the walk.
        foreach (long scanBound in new long[] { 64 * 1024, 1024 * 1024 })
        {
            using HostileStream stream = new(Concat([0xFF, 0xD8, 0xFF, 0xE0], U16(true, 2)), seekable: false) { EndlessFill = 0xFF };
            Assert.IsFalse(ImageSniffer.TryIdentify(stream, out _, new SniffOptions { MaxScanBytes = scanBound }));
            Assert.IsTrue(stream.BytesRead <= scanBound, "read " + stream.BytesRead);
        }

        // A header that declares a gigantic skip on a stream of 4 TiB that can seek: the seek happens, the data is not read.
        byte[] jpeg = Concat([0xFF, 0xD8, 0xFF, 0xE1, 0xFF, 0xFF], new byte[100]);
        using HostileStream huge = new(jpeg, seekable: true) { VirtualLength = 4L * 1024 * 1024 * 1024 * 1024 };
        Assert.IsFalse(ImageSniffer.TryIdentify(huge, out _));
        Assert.IsTrue(huge.BytesRead < 256 * 1024, "read " + huge.BytesRead);

        // A TIFF whose first directory is 4 GiB into a sparse stream: found by seeking, without reading what lies between.
        byte[] tiff = Tiff(false, false, 1, TagLong(false, 256, 10), TagLong(false, 257, 10));
        byte[] far = (byte[])tiff.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(far.AsSpan(4), 0xFFFFFF00);
        using HostileStream sparse = new(far, seekable: true) { VirtualLength = 0x1_0000_0100L };
        Assert.IsFalse(ImageSniffer.TryIdentify(sparse, out _));
        Assert.IsTrue(sparse.BytesRead < 64 * 1024, "read " + sparse.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void ReadAccounting_OfEveryHostileInput_StaysWithinTheLimitOfItsFormat()
    {
        foreach ((string name, byte[] bytes, SniffOptions? options) in HostileInputs())
        {
            SniffOptions limits = options ?? SniffOptions.Default;
            ImageFormat format = ImageSniffer.DetectFormat(bytes.AsSpan(0, (int)Math.Min(bytes.Length, 1024 * 1024)));
            foreach (bool seekable in new[] { true, false })
            {
                using ReadCountingStream stream = new(bytes, seekable);
                _ = ImageSniffer.TryIdentify(stream, out _, options);
                Assert.IsTrue(stream.BytesRead <= ReadLimit(format, limits), name + " seekable " + seekable + " read " + stream.BytesRead);
            }
        }

        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            ImageFormat format = ImageSniffer.DetectFormat(bytes);
            foreach (bool seekable in new[] { true, false })
            {
                using ReadCountingStream stream = new(bytes, seekable);
                _ = ImageSniffer.TryIdentify(stream, out _);
                Assert.IsTrue(stream.BytesRead <= Math.Min(bytes.Length, ReadLimit(format, SniffOptions.Default)), name + " seekable " + seekable + " read " + stream.BytesRead);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    public void SeekableStreams_AreNotReadFarBeyondTheHeader()
    {
        // A seekable stream reaches fields far into the file by seeking: the bytes read stay near the size of the headers.
        byte[] png = PngImage(50, 60, 8, 2, 0, PngChunk("iCCP", new byte[3_000_000]), PngPhys(2835, 2835, 1));
        byte[] jpeg = JpegImage(JpegPadding(65_000), JpegPadding(65_000), JpegPadding(65_000), JpegFrame(0xC0, 8, 7, 9, 3));
        byte[] gif = GifImage(8, 8, 5);

        foreach (byte[] bytes in new[] { png, jpeg, gif })
        {
            using ReadCountingStream stream = new(bytes, seekable: true);
            Assert.IsTrue(ImageSniffer.TryIdentify(stream, out _));
            Assert.IsTrue(stream.BytesRead < 8 * 1024, "read " + stream.BytesRead);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Allocation
    // ---------------------------------------------------------------------------------------------------------------
    // The runtime itself allocates now and then on the calling thread (tiered compilation, pool trimming). A reader that
    // allocates does so on every call, so each measurement is the fewest bytes of several repeats.

    [TestMethod]
    [Requirement("FR-IMG-176")]
    [Requirement("NFR-IMG-008")]
    public void SpanPath_AllocatesExactlyTheResultOnSuccess()
    {
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            Assert.IsTrue(ImageSniffer.TryIdentify(bytes, out ImageInfo? first), name);

            long resultSize = ResultSize(first);
            long allocated = FewestBytes(bytes, null, out bool identified);

            Assert.IsTrue(identified, name);
            Assert.IsGreaterThan(0, resultSize, name);
            Assert.AreEqual(resultSize, allocated, name + " allocated " + allocated + " for a result of " + resultSize);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    [Requirement("NFR-IMG-008")]
    public void SpanPath_AllocatesNothingForInputsItRejects()
    {
        // Prefixes of every fixture and mutations of it: whatever the answer is, a "no" costs no allocation.
        Random random = TestRandom.CreateWithSeed(14_070_406);
        List<byte[]> inputs = [];
        foreach ((string _, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int length = 0; length < bytes.Length; length += 3)
            {
                inputs.Add(bytes[..length]);
            }

            for (int round = 0; round < 20; round++)
            {
                inputs.Add(Corrupt(random, bytes));
            }
        }

        foreach (byte[] input in inputs)
        {
            long allocated = FewestBytes(input, null, out bool identified);
            if (identified)
            {
                Assert.IsLessThanOrEqualTo(160, allocated, "an identified input allocated " + allocated + " bytes");
            }
            else
            {
                Assert.AreEqual(0, allocated, "a rejected input allocated " + allocated + " bytes");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void SpanPath_AllocatesNothingForHostileInputs()
    {
        foreach ((string name, byte[] bytes, SniffOptions? options) in HostileInputs())
        {
            long allocated = FewestBytes(bytes, options, out bool identified);

            Assert.IsTrue(identified ? allocated <= 160 : allocated == 0, name + " allocated " + allocated);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_AllocatesNothingForTheCorpusAndItsPrefixes()
    {
        List<byte[]> inputs = [];
        foreach ((string _, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int length = 0; length <= bytes.Length; length += 5)
            {
                inputs.Add(bytes[..length]);
            }
        }

        foreach (byte[] input in inputs)
        {
            _ = ImageSniffer.DetectFormat(input);
        }

        long fewest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            foreach (byte[] input in inputs)
            {
                _ = ImageSniffer.DetectFormat(input);
            }

            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0, fewest);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void StreamPath_AllocatesNoMoreThanTheResultOnceThePoolIsWarm()
    {
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            using MemoryStream stream = new(bytes);
            Assert.IsTrue(ImageSniffer.TryIdentify(stream, out ImageInfo? first), name);
            for (int warmUp = 0; warmUp < 3; warmUp++)
            {
                _ = ImageSniffer.TryIdentify(stream, out _);
            }

            long resultSize = ResultSize(first);
            long fewest = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                _ = ImageSniffer.TryIdentify(stream, out _);
                fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
            }

            Assert.IsLessThanOrEqualTo(resultSize, fewest, name + " allocated " + fewest + " for a result of " + resultSize);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void RepeatedSniffs_AllocateTheSameEveryTime()
    {
        // No growth with the number of calls: 2,000 sniffs of one input allocate 2,000 results and nothing else.
        byte[] png = PngImage(640, 480, 8, 6, 0, PngPhys(2835, 2835, 1));
        Assert.IsTrue(ImageSniffer.TryIdentify(png, out ImageInfo? one));
        long resultSize = ResultSize(one);

        long fewest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 2_000; i++)
            {
                _ = ImageSniffer.TryIdentify(png, out _);
            }

            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(2_000 * resultSize, fewest);
    }

    // The fewest bytes a span sniff allocated in several repeats, after the code has run a few times.
    private static long FewestBytes(byte[] bytes, SniffOptions? options, out bool identified)
    {
        identified = false;
        for (int warmUp = 0; warmUp < 2; warmUp++)
        {
            identified = ImageSniffer.TryIdentifyWithOptions(bytes, out _, options);
        }

        long fewest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            bool ok = ImageSniffer.TryIdentifyWithOptions(bytes, out ImageInfo? info, options);
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
            Assert.AreEqual(ok, info is not null);
            Assert.AreEqual(identified, ok);
        }

        return fewest;
    }

    // The size of a result object: the bytes a copy of it takes.
    private static long ResultSize(ImageInfo? info)
    {
        long fewest = long.MaxValue;
        for (int round = 0; round < 7; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            ImageInfo copy = info! with { };
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
            GC.KeepAlive(copy);
        }

        return fewest;
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Time
    // ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DoNotParallelize] // It measures time: the tests of other classes must not take the processors meanwhile.
    [Requirement("NFR-IMG-008")]
    public void SpanSniff_OfTheCorpus_IsFast()
    {
        // NFR-IMG-008: under 20 microseconds per image on a span.
        List<(string Name, byte[] Bytes)> corpus = [.. SniffBoundsTests.Corpus()];

        // Run the sniffers long enough for the JIT to move them to optimized code before anything is measured.
        long warmUpStart = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(warmUpStart).TotalMilliseconds < 400)
        {
            foreach ((string _, byte[] bytes) in corpus)
            {
                _ = ImageSniffer.TryIdentify(bytes, out _);
            }
        }

        // One batch of 300 sniffs that is not disturbed shows the real time, so a fixture is measured until a batch is fast
        // enough; only a machine that is too busy for any clean batch within the shared time budget fails.
        long deadline = Stopwatch.GetTimestamp() + (6 * Stopwatch.Frequency);
        foreach ((string name, byte[] bytes) in corpus)
        {
            double best = double.MaxValue;
            while (best >= 20 && Stopwatch.GetTimestamp() < deadline)
            {
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < 300; i++)
                {
                    _ = ImageSniffer.TryIdentify(bytes, out _);
                }

                best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalMicroseconds / 300);
            }

            Assert.IsLessThan(20, best, name + " took " + best + " microseconds");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-172")]
    [Requirement("FR-IMG-176")]
    public void HostileInputs_EndWithASoundResultFromEveryEntryPointInTime()
    {
        var total = Stopwatch.StartNew();
        foreach ((string name, byte[] bytes, SniffOptions? options) in HostileInputs())
        {
            var each = Stopwatch.StartNew();
            _ = RunAll(name, bytes, options, strictForward: false);
            Assert.IsLessThan(2_000, each.ElapsedMilliseconds, name + " took " + each.ElapsedMilliseconds + " ms");
        }

        Assert.IsLessThan(6_000, total.ElapsedMilliseconds);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void SniffingTheCorpus_ThroughEveryEntryPoint_NeedsNoMoreThanTheStatedTime()
    {
        // 3,000 sniffs of each kind in the time of a few milliseconds each: a quadratic reader would not pass.
        var watch = Stopwatch.StartNew();
        foreach ((string name, byte[] bytes) in SniffBoundsTests.Corpus())
        {
            for (int i = 0; i < 100; i++)
            {
                _ = ImageSniffer.TryIdentify(bytes, out _);
                _ = SniffHarness.Stream(bytes, seekable: true);
                _ = SniffHarness.Stream(bytes, seekable: false);
            }

            Assert.IsLessThan(5_000, watch.ElapsedMilliseconds, name);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>The hostile inputs of the structural tests, built one at a time so that the large ones do not pile up.</summary>
    private static IEnumerable<(string Name, byte[] Bytes, SniffOptions? Options)> HostileInputs()
    {
        byte[] sof = JpegFrame(0xC0, 8, 33, 22, 3);
        yield return ("tiff 20000 pages", Tiff(false, false, 20_000, TagLong(false, 256, 10), TagLong(false, 257, 10)), null);
        yield return ("bigtiff 5000 pages", Tiff(true, true, 5_000, TagLong(true, 256, 10), TagLong(true, 257, 10)), null);
        yield return ("gif 100000 frames", GifImage(10, 10, 100_000), null);
        yield return ("gif extension flood", Concat(GifImage(10, 10, 0, trailer: false), Repeat([0x21, 0xFE, 0x00], 600_000)), null);
        yield return ("png flood", PngHeaderOnly(5, 6, 8, 2, Repeat(PngChunk("tEXt"), 100_000)), null);
        yield return ("png 3 MB profile", PngImage(5, 6, 8, 2, 0, PngChunk("iCCP", new byte[3_000_000]), PngPhys(1, 1, 1)), null);
        yield return ("jpeg 5000 empty segments", JpegImage(Repeat(JpegSegment(0xFE, []), 5_000), sof), null);
        yield return ("jpeg fill bytes", JpegImage(Repeat([0xFF], 200_000), sof), null);
        yield return ("jpeg 200 KB of segments", JpegImage(JpegPadding(65_000), JpegPadding(65_000), JpegPadding(65_000), sof), new SniffOptions { MaxScanBytes = 64 * 1024 });
        yield return ("jpeg 3 MB of segments", JpegImage(Repeat(JpegPadding(65_000), 50), sof), null);
        yield return ("webp 100000 frames", RiffWebP(RiffChunk("VP8X", new byte[10]), Repeat(RiffChunk("ANMF", new byte[16]), 100_000)), null);
        yield return ("wmf 100000 records", Concat(WmfRecords()[..^6], Repeat(Concat(U32(false, 3), U16(false, 1)), 100_000)), null);
        yield return ("ico 65535 entries", IconImage(1, Enumerable.Repeat((16, 16, 8), 65_535).ToArray()), null);
        yield return ("jxl 100000 boxes", Concat(JxlContainer(JxlCodestream(8, 8))[..12], Repeat(IsoBox("free"), 100_000)), null);
        yield return ("avif 100000 boxes", Concat(IsoBox("ftyp", Ascii("avif"), U32(true, 0), Ascii("avif")), IsoFullBox("meta", 0, 0, Repeat(IsoBox("free"), 100_000))), null);
        yield return ("svg 100000 attributes", Encoding.UTF8.GetBytes("<svg" + string.Concat(Enumerable.Repeat(" a=\"1\"", 100_000)) + "/>"), null);
        yield return ("svg long number", Encoding.UTF8.GetBytes("<svg width=\"" + new string('9', 70_000) + "\"/>"), null);
        yield return ("svg unterminated comment", Encoding.UTF8.GetBytes("<!--" + new string('-', 70_000)), null);
        yield return ("svgz bomb", GzipBytes(new byte[8 * 1024 * 1024], CompressionLevel.Fastest), null);
        yield return ("random 100 KB behind png", Concat(PngImage(1, 1, 8, 2, 0)[..33], RandomBytes(100_000)), null);
        yield return ("random 100 KB behind tiff", Concat([0x49, 0x49, 0x2A, 0x00, 0x08, 0x00, 0x00, 0x00], RandomBytes(100_000)), null);
        yield return ("random 100 KB behind jpeg", Concat([0xFF, 0xD8, 0xFF], RandomBytes(100_000)), new SniffOptions { MaxScanBytes = 64 * 1024 });
        yield return ("zeros 1 MB", new byte[1024 * 1024], null);
    }

    private static byte[] RandomBytes(int length)
    {
        byte[] bytes = new byte[length];
        TestRandom.CreateWithSeed(14_070_407).NextBytes(bytes);
        return bytes;
    }

    private static byte[] Repeat(byte[] unit, int times)
    {
        byte[] result = new byte[unit.Length * times];
        for (int i = 0; i < times; i++)
        {
            unit.CopyTo(result, i * unit.Length);
        }

        return result;
    }

    /// <summary>The cut points of a long input: the start, around the window bounds and the end.</summary>
    private static IEnumerable<long> CutPoints(int length)
    {
        foreach (long point in new long[] { 0, 1, 5, 12, 100, 4_096, 32_767, 32_768, 65_534, 65_535, 65_536, 65_537, 65_600, 70_000, 131_072, length - 1, length })
        {
            if (point >= 0 && point <= length)
            {
                yield return point;
            }
        }
    }

    private static int DirectorySize(byte[] tiff, int directory, bool bigTiff, bool bigEndian)
    {
        long count = bigTiff
            ? (bigEndian ? (long)BinaryPrimitives.ReadUInt64BigEndian(tiff.AsSpan(directory)) : (long)BinaryPrimitives.ReadUInt64LittleEndian(tiff.AsSpan(directory)))
            : (bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(tiff.AsSpan(directory)) : BinaryPrimitives.ReadUInt16LittleEndian(tiff.AsSpan(directory)));
        return bigTiff ? (int)(8 + (count * 20) + 8) : (int)(2 + (count * 12) + 4);
    }

    // Sets the next-directory offset of the directory at the given offset.
    private static byte[] SetNext(byte[] tiff, int directory, long next, bool bigTiff, bool bigEndian)
    {
        byte[] copy = (byte[])tiff.Clone();
        int size = DirectorySize(tiff, directory, bigTiff, bigEndian);
        Span<byte> field = copy.AsSpan(directory + size - (bigTiff ? 8 : 4));
        if (bigTiff)
        {
            if (bigEndian)
            {
                BinaryPrimitives.WriteUInt64BigEndian(field, (ulong)next);
            }
            else
            {
                BinaryPrimitives.WriteUInt64LittleEndian(field, (ulong)next);
            }
        }
        else if (bigEndian)
        {
            BinaryPrimitives.WriteUInt32BigEndian(field, (uint)next);
        }
        else
        {
            BinaryPrimitives.WriteUInt32LittleEndian(field, (uint)next);
        }

        return copy;
    }

    // A seeded corruption of a header: bit flips, boundary values, a hostile field, a deletion, an insertion, a repeat, a cut.
    private static byte[] Corrupt(Random random, byte[] source)
    {
        byte[] bytes = (byte[])source.Clone();
        if (bytes.Length == 0)
        {
            return bytes;
        }

        switch (random.Next(7))
        {
            case 0:
                for (int i = 0, flips = 1 + random.Next(3); i < flips; i++)
                {
                    bytes[random.Next(bytes.Length)] ^= (byte)(1 << random.Next(8));
                }

                return bytes;
            case 1:
                for (int i = 0, changes = 1 + random.Next(4); i < changes; i++)
                {
                    bytes[random.Next(bytes.Length)] = random.Next(4) switch
                    {
                        0 => 0x00,
                        1 => 0xFF,
                        2 => 0x80,
                        _ => (byte)random.Next(256),
                    };
                }

                return bytes;
            case 2:
                if (bytes.Length >= 4)
                {
                    Span<byte> field = bytes.AsSpan(random.Next(bytes.Length - 3), 4);
                    uint value = s_hostile32[random.Next(s_hostile32.Length)];
                    if (random.Next(2) == 0)
                    {
                        BinaryPrimitives.WriteUInt32BigEndian(field, value);
                    }
                    else
                    {
                        BinaryPrimitives.WriteUInt32LittleEndian(field, value);
                    }
                }

                return bytes;
            case 3:
                {
                    int start = random.Next(bytes.Length);
                    int length = random.Next(1, Math.Min(32, bytes.Length - start) + 1);
                    return [.. bytes.AsSpan(0, start), .. bytes.AsSpan(start + length)];
                }

            case 4:
                {
                    byte[] noise = new byte[random.Next(1, 33)];
                    random.NextBytes(noise);
                    int at = random.Next(bytes.Length + 1);
                    return [.. bytes.AsSpan(0, at), .. noise, .. bytes.AsSpan(at)];
                }

            case 5:
                {
                    int start = random.Next(bytes.Length);
                    int length = random.Next(1, Math.Min(64, bytes.Length - start) + 1);
                    return [.. bytes, .. bytes.AsSpan(start, length)];
                }

            default:
                return bytes[..random.Next(bytes.Length + 1)];
        }
    }

    // The most bytes the sniffer may read from a stream that cannot seek (FR-IMG-172): 64 KiB, except JPEG up to the scan
    // bound and TIFF, whose directory chain is walked with a budget that grows with the page cap.
    private static long ReadLimit(ImageFormat format, SniffOptions options)
    {
        return format switch
        {
            ImageFormat.Jpeg => Math.Max(options.MaxScanBytes, WindowBytes),
            ImageFormat.Tiff => WindowBytes + (options.MaxTiffPages * 16L),
            _ => WindowBytes,
        };
    }

    private static T Watch<T>(Func<T> action, long limitMilliseconds)
    {
        var watch = Stopwatch.StartNew();
        T result = action();
        Assert.IsLessThan(limitMilliseconds, watch.ElapsedMilliseconds, "took " + watch.ElapsedMilliseconds + " ms");
        return result;
    }

    // Asserts that the input is not identified by any entry point.
    private static ImageInfo? ExpectNo(string label, byte[] data, SniffOptions? options = null)
    {
        ImageInfo? info = RunAll(label, data, options, strictForward: false);
        Assert.IsNull(info, label);
        return info;
    }

    // Runs the three entry points: they must not throw, must produce sound results, and the span and the seekable stream must
    // agree. The forward-only stream agrees too when the data fits the window it can read (strictForward).
    private static ImageInfo? RunAll(string label, byte[] data, SniffOptions? options, bool strictForward)
    {
        SniffOptions limits = options ?? SniffOptions.Default;
        ImageInfo? fromSpan = SniffHarness.Span(data, options);
        ImageInfo? seekable = SniffHarness.Stream(data, seekable: true, options);
        ImageInfo? forward = SniffHarness.Stream(data, seekable: false, options);
        Assert.AreEqual(fromSpan, seekable, label + ": seekable stream differs from span");
        if (strictForward)
        {
            Assert.AreEqual(fromSpan, forward, label + ": forward stream differs from span");
        }

        foreach (ImageInfo? info in new[] { fromSpan, seekable, forward })
        {
            if (info is not null)
            {
                AssertSound(label, info, limits);
            }
        }

        return fromSpan;
    }

    private static void SpanOnly(string label, byte[] data, SniffOptions options)
    {
        if (ImageSniffer.TryIdentifyWithOptions(data, out ImageInfo? info, options))
        {
            AssertSound(label, info, options);
        }
    }

    // What every result must satisfy whatever the input was: values inside their documented ranges.
    private static void AssertSound(string label, ImageInfo info, SniffOptions options)
    {
        Assert.IsTrue(info.Format is not ImageFormat.Unknown and not ImageFormat.Dib && Enum.IsDefined(info.Format), label + ": format " + info.Format);
        Assert.IsTrue(info.PixelWidth >= 0 && info.PixelHeight >= 0, label + ": negative size");
        if (info.Format is ImageFormat.Png or ImageFormat.Jpeg or ImageFormat.Gif or ImageFormat.Bmp or ImageFormat.Tiff or ImageFormat.Icon
            or ImageFormat.Cursor or ImageFormat.WebP or ImageFormat.Avif or ImageFormat.Heic or ImageFormat.JpegXl)
        {
            Assert.IsTrue(info.PixelWidth > 0 && info.PixelHeight > 0, label + ": raster without a size");
        }

        Assert.IsTrue(IsDensity(info.DpiX) && IsDensity(info.DpiY), label + ": density " + info.DpiX + " x " + info.DpiY);
        Assert.AreEqual(info.DpiX == 0, info.DpiY == 0, label + ": one density only");
        Assert.IsTrue(info.BitsPerSample is >= 0 and <= 255, label + ": bits");
        Assert.IsTrue(info.SamplesPerPixel is >= 0 and <= 257, label + ": samples");
        int frameLimit = info.Format == ImageFormat.Tiff ? options.MaxTiffPages : options.MaxFrames;
        Assert.IsTrue(info.FrameCount >= 0 && info.FrameCount <= frameLimit, label + ": frames " + info.FrameCount);
        Assert.IsTrue(info.FrameCount > 0 || info.IsAnimated, label + ": no frames in a still image");
        Assert.IsTrue(Enum.IsDefined(info.Orientation), label + ": orientation");
        Assert.IsTrue(Enum.IsDefined(info.ColorType), label + ": colour type");
        if (info.VectorSizePoints is { } size)
        {
            Assert.IsTrue(size.IsFinite && size.Width > 0 && size.Height > 0, label + ": vector size " + size);
        }
    }

    private static bool IsDensity(double value)
    {
        return value == 0 || (double.IsFinite(value) && value >= 1 && value <= 100_000);
    }

    /// <summary>
    /// A read-only stream over a buffer with the faults of real media: short reads, an end before the declared length, a failing
    /// read, endless data after the buffer and a virtual length far beyond it.
    /// </summary>
    private sealed class HostileStream : Stream
    {
        private readonly byte[] _data;
        private readonly bool _seekable;
        private long _position;
        private int _reads;

        internal HostileStream(byte[] data, bool seekable)
        {
            _data = data;
            _seekable = seekable;
        }

        /// <summary>Gets or sets the most bytes a read returns.</summary>
        internal int MaxPerRead { get; set; } = int.MaxValue;

        /// <summary>Gets or sets the position at which reads return nothing although the length says more.</summary>
        internal long EndsAt { get; set; } = long.MaxValue;

        /// <summary>Gets or sets the number of the read that throws an <see cref="IOException"/>; 0 for none.</summary>
        internal int FailOnRead { get; set; }

        /// <summary>Gets or sets the byte that follows the buffer without end; null for no fill.</summary>
        internal byte? EndlessFill { get; set; }

        /// <summary>Gets or sets the length reported beyond the buffer, which reads as zeros; 0 for the length of the buffer.</summary>
        internal long VirtualLength { get; set; }

        /// <summary>Gets the number of bytes returned by reads.</summary>
        internal long BytesRead { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek => _seekable;

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                if (!_seekable)
                {
                    throw new NotSupportedException();
                }

                return VirtualLength > 0 ? VirtualLength : _data.Length;
            }
        }

        public override long Position
        {
            get => _seekable ? _position : throw new NotSupportedException();
            set => Seek(value, SeekOrigin.Begin);
        }

        internal void ResetReadCount()
        {
            _reads = 0;
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            _reads++;
            if (FailOnRead > 0 && _reads == FailOnRead)
            {
                throw new IOException("The medium failed.");
            }

            long end = EndlessFill is not null ? long.MaxValue : (VirtualLength > 0 ? VirtualLength : _data.Length);
            end = Math.Min(end, EndsAt);
            long wanted = Math.Min(Math.Min(count, MaxPerRead), end - _position);
            if (wanted <= 0)
            {
                return 0;
            }

            for (int i = 0; i < wanted; i++)
            {
                long at = _position + i;
                buffer[offset + i] = at < _data.Length ? _data[at] : EndlessFill ?? 0;
            }

            _position += wanted;
            BytesRead += wanted;
            return (int)wanted;
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            if (!_seekable)
            {
                throw new NotSupportedException();
            }

            long target = origin switch
            {
                SeekOrigin.Begin => offset,
                SeekOrigin.Current => _position + offset,
                _ => Length + offset,
            };
            ArgumentOutOfRangeException.ThrowIfNegative(target);
            _position = target;
            return _position;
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
