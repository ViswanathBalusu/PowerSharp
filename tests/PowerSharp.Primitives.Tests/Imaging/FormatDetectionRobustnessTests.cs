// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Text;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatDetectionRobustnessTests
{
    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_EveryPrefixOfEveryFixture_NeverThrows()
    {
        foreach ((string name, byte[] bytes, ImageFormat format) in ImageFixtures.Valid())
        {
            for (int length = 0; length <= bytes.Length; length++)
            {
                ImageFormat detected = ImageSniffer.DetectFormat(bytes.AsSpan(0, length));

                // A cut-off file type box naming only the generic mif1 brand cannot show the avif brand that follows it.
                bool genericBrand = name == "avif-mif1-major" && detected == ImageFormat.Heic;

                Assert.IsTrue(detected == ImageFormat.Unknown || detected == format || genericBrand, name + " prefix " + length + " gave " + detected);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_EveryPrefixOfLongerFixtures_NeverThrows()
    {
        byte[][] inputs =
        [
            ImageFixtures.Pict(512),
            ImageFixtures.PictAt512(),
            ImageFixtures.Gzip(new string('a', 5000) + ImageFixtures.SvgText),
            ImageFixtures.GzipBytes(Encoding.UTF8.GetBytes(ImageFixtures.SvgText), System.IO.Compression.CompressionLevel.NoCompression),
        ];

        foreach (byte[] bytes in inputs)
        {
            for (int length = 0; length <= bytes.Length; length++)
            {
                _ = ImageSniffer.DetectFormat(bytes.AsSpan(0, length));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_MutatedFixtures_NeverThrowsAndReturnsADefinedFormat()
    {
        Random random = TestRandom.CreateWithSeed(20_261_211);
        List<byte[]> fixtures = [];
        foreach ((string _, byte[] bytes, ImageFormat _) in ImageFixtures.Valid())
        {
            fixtures.Add(bytes);
        }

        fixtures.Add(ImageFixtures.Gzip(new string('q', 3000) + ImageFixtures.SvgText));
        foreach (byte[] fixture in fixtures)
        {
            for (int round = 0; round < 300; round++)
            {
                byte[] mutated = (byte[])fixture.Clone();
                int changes = 1 + random.Next(4);
                for (int i = 0; i < changes; i++)
                {
                    mutated[random.Next(mutated.Length)] = (byte)random.Next(256);
                }

                int length = random.Next(3) == 0 ? random.Next(mutated.Length + 1) : mutated.Length;
                ImageFormat detected = ImageSniffer.DetectFormat(mutated.AsSpan(0, length));

                Assert.IsTrue(Enum.IsDefined(detected));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_RandomBytes_NeverThrows()
    {
        Random random = TestRandom.CreateWithSeed(99);
        byte[] bytes = new byte[300];
        for (int round = 0; round < 2000; round++)
        {
            random.NextBytes(bytes);
            _ = ImageSniffer.DetectFormat(bytes.AsSpan(0, random.Next(bytes.Length + 1)));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_RandomDeflateAfterAValidGzipHeader_NeverThrows()
    {
        Random random = TestRandom.CreateWithSeed(5);
        byte[] bytes = new byte[2000];
        byte[] header = [0x1F, 0x8B, 0x08, 0x00, 0, 0, 0, 0, 0, 0xFF];
        for (int round = 0; round < 3000; round++)
        {
            random.NextBytes(bytes);
            header.CopyTo(bytes, 0);

            _ = ImageSniffer.DetectFormat(bytes.AsSpan(0, random.Next(10, bytes.Length + 1)));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_ManyEmptyStoredGzipBlocks_FinishesWithoutSvg()
    {
        // Each block is 3 header bits padded to a byte, then LEN = 0 and NLEN = 0xFFFF: a loop-shaped input that grows no output.
        List<byte> bytes = [0x1F, 0x8B, 0x08, 0x00, 0, 0, 0, 0, 0, 0xFF];
        for (int i = 0; i < 20_000; i++)
        {
            bytes.AddRange(new byte[] { 0x00, 0x00, 0x00, 0xFF, 0xFF });
        }

        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes.ToArray()));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_GzipWithBackReferenceBeforeTheStart_IsRejectedQuietly()
    {
        // Fixed-Huffman block (BFINAL=1, BTYPE=01) whose first symbol is a length code, so its distance reaches back past the output start.
        byte[] bytes = [0x1F, 0x8B, 0x08, 0x00, 0, 0, 0, 0, 0, 0xFF, 0x03, 0x02, 0x00, 0x00, 0x00, 0x00];

        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_GzipWithReservedBlockTypeOrBadDynamicTables_IsRejectedQuietly()
    {
        byte[] header = [0x1F, 0x8B, 0x08, 0x00, 0, 0, 0, 0, 0, 0xFF];
        byte[][] bodies =
        [
            [0x07],                                       // BTYPE = 3
            [0x05, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],   // dynamic: HLIT = 31 (more than 286 length codes)
            [0x05, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00],   // dynamic with empty code-length code
            [0x05, 0xE0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF],
            [0x01, 0x05, 0x00, 0x00, 0x00],               // stored with a wrong complement
        ];

        foreach (byte[] body in bodies)
        {
            Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat([.. header, .. body]));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_HostileIsoBmffSizes_NeverThrows()
    {
        foreach (uint size in new uint[] { 0, 1, 15, 16, 17, 20, 64, 65, 0x7FFFFFFF, 0x80000000, uint.MaxValue })
        {
            byte[] bytes = ImageFixtures.WithU32Be(ImageFixtures.Ftyp("isom", "isom", "mp41", "avif", "heic"), 0, size);

            _ = ImageSniffer.DetectFormat(bytes);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_HostileIconDirectories_NeverThrows()
    {
        foreach (int count in new[] { 1, 2, 3, 4, 255, 256, 65_535 })
        {
            byte[] bytes = new byte[64];
            bytes[2] = 1;
            bytes[4] = (byte)(count & 0xFF);
            bytes[5] = (byte)(count >> 8);
            for (int entry = 0; entry < 3; entry++)
            {
                bytes[6 + (16 * entry) + 8] = 1;
                bytes[6 + (16 * entry) + 12] = 0xFF;
                bytes[6 + (16 * entry) + 13] = 0xFF;
                bytes[6 + (16 * entry) + 14] = 0xFF;
                bytes[6 + (16 * entry) + 15] = 0xFF;
            }

            Assert.AreEqual(ImageFormat.Icon, ImageSniffer.DetectFormat(bytes), "count " + count);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    [Timeout(30_000, CooperativeCancellation = true)]
    public void DetectFormat_HostileXmlStructures_FinishInLinearTime()
    {
        string[] pieces = ["<!--", "<?", "<!DOCTYPE [", "[", "\"", "'", "<!ENTITY ", "<", "-->", "?>", "]>"];
        Random random = TestRandom.CreateWithSeed(31);
        var watch = Stopwatch.StartNew();
        for (int round = 0; round < 200; round++)
        {
            StringBuilder text = new();
            while (text.Length < 70_000)
            {
                text.Append(pieces[random.Next(pieces.Length)]);
            }

            _ = ImageSniffer.DetectFormat(Encoding.UTF8.GetBytes(text.ToString()));
        }

        foreach (string repeated in new[] { "<!--", "<?", "<!DOCTYPE svg [<!--", "<!DOCTYPE svg [<?", "<!DOCTYPE svg \"", "<!DOCTYPE svg [[[[[[[[", "<", "<<<<<<<<", "<!<!<!<!" })
        {
            Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat(repeated, 20_000)))), repeated);
        }

        Assert.IsLessThan(10_000, watch.ElapsedMilliseconds);
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_RootNameLongerThanAnyRealName_IsNotSvg()
    {
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(Encoding.UTF8.GetBytes("<" + new string('a', 300) + ":svg/>")));
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(Encoding.UTF8.GetBytes("<" + new string('a', 200) + ":svg/>")));
    }

    [TestMethod]
    [Requirement("FR-IMG-176")]
    public void DetectFormat_SpanInput_AllocatesNothing()
    {
        List<byte[]> inputs = [];
        foreach ((string _, byte[] bytes, ImageFormat _) in ImageFixtures.Valid())
        {
            inputs.Add(bytes);
        }

        foreach ((string _, byte[] bytes) in ImageFixtures.NearMisses())
        {
            inputs.Add(bytes);
        }

        inputs.Add(ImageFixtures.Pict(512));
        for (int warmUp = 0; warmUp < 3; warmUp++)
        {
            DetectAll(inputs);
        }

        long fewest = long.MaxValue;
        for (int round = 0; round < 5; round++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            DetectAll(inputs);
            fewest = Math.Min(fewest, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.AreEqual(0, fewest);
    }

    private static void DetectAll(List<byte[]> inputs)
    {
        for (int i = 0; i < inputs.Count; i++)
        {
            _ = ImageSniffer.DetectFormat(inputs[i]);
        }
    }
}
