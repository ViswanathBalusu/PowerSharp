// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgDetectionTests
{
    public static IEnumerable<object[]> Prologs
    {
        get
        {
            yield return ["bare-root", "<svg/>"];
            yield return ["root-with-space", "<svg width=\"1\"/>"];
            yield return ["root-with-newline", "<svg\nwidth=\"1\"/>"];
            yield return ["root-with-tab", "<svg\twidth=\"1\"/>"];
            yield return ["root-closing-bracket", "<svg></svg>"];
            yield return ["leading-whitespace", " \r\n\t<svg/>"];
            yield return ["xml-declaration", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"no\"?>\n<svg/>"];
            yield return ["comment", "<!-- generator: x -->\n<svg/>"];
            yield return ["comment-with-markup", "<!-- <svg> --><svg/>"];
            yield return ["comment-with-dashes", "<!-- a - b -- c ->  --><svg/>"];
            yield return ["processing-instruction", "<?xml-stylesheet href=\"a.css\"?><svg/>"];
            yield return ["doctype", "<!DOCTYPE svg PUBLIC \"-//W3C//DTD SVG 1.1//EN\" \"http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd\"><svg/>"];
            yield return ["doctype-system-with-bracket", "<!DOCTYPE svg SYSTEM \"a]>b.dtd\"><svg/>"];
            yield return ["doctype-internal-subset", "<!DOCTYPE svg [ <!ENTITY e \"a>b\"> <!-- ] > --> <?pi ] ?> ]><svg/>"];
            yield return ["doctype-nested-subset-brackets", "<!DOCTYPE svg [ <!ENTITY e \"[[\"> ]><svg/>"];
            yield return ["everything", "<?xml version=\"1.0\"?><!--c--><!DOCTYPE svg><?pi?>\n<!--d--><svg/>"];
            yield return ["prefixed-root", "<svg:svg xmlns:svg=\"http://www.w3.org/2000/svg\"/>"];
            yield return ["prefixed-root-defaulting", "<s:svg/>"];
        }
    }

    public static string CaseName(System.Reflection.MethodInfo method, object[] data)
    {
        return method.Name + " (" + data[0] + ")";
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    [DynamicData(nameof(Prologs), DynamicDataDisplayName = nameof(CaseName))]
    public void DetectFormat_PrologBeforeTheRoot_StillFindsSvg(string name, string text)
    {
        Assert.IsNotNull(name);

        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(Encoding.UTF8.GetBytes(text)));
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(WithBom(Encoding.UTF8.GetBytes(text), 0xEF, 0xBB, 0xBF)));
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(WithBom(Encoding.Unicode.GetBytes(text), 0xFF, 0xFE)));
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(WithBom(Encoding.BigEndianUnicode.GetBytes(text), 0xFE, 0xFF)));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void DetectFormat_Utf16WithoutByteOrderMark_IsNotSvg()
    {
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(Encoding.Unicode.GetBytes("<svg/>")));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void DetectFormat_Utf16WithOddLength_IgnoresTheDanglingByte()
    {
        byte[] bytes = [.. WithBom(Encoding.Unicode.GetBytes("<svg/>"), 0xFF, 0xFE), 0x20];

        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(bytes));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes.AsSpan(0, 7)));
    }

    [TestMethod]
    [Requirement("FR-IMG-173")]
    public void TryFindRoot_ReportsWhereTheAttributesStart()
    {
        byte[] utf8 = Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?>\n<s:svg width=\"1\"/>");
        byte[] utf16 = WithBom(Encoding.Unicode.GetBytes("<svg width=\"1\"/>"), 0xFF, 0xFE);

        Assert.IsTrue(SvgRootScanner.TryFindRoot(utf8, out SvgTextEncoding encoding8, out int offset8));
        Assert.AreEqual(SvgTextEncoding.Utf8, encoding8);
        Assert.AreEqual(" width=\"1\"/>", Encoding.UTF8.GetString(utf8.AsSpan(offset8)));

        Assert.IsTrue(SvgRootScanner.TryFindRoot(utf16, out SvgTextEncoding encoding16, out int offset16));
        Assert.AreEqual(SvgTextEncoding.Utf16LittleEndian, encoding16);
        Assert.AreEqual(" width=\"1\"/>", Encoding.Unicode.GetString(utf16.AsSpan(offset16)));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    [Requirement("FR-IMG-173")]
    public void DetectFormat_RootNameEndingAtTheLast64KiBByte_IsSvg()
    {
        byte[] atLimit = SvgAfterComment(commentBytes: 65_536 - "<!---->".Length - "<svg ".Length);
        byte[] pastLimit = SvgAfterComment(commentBytes: 65_536 - "<!---->".Length - "<svg ".Length + 1);

        Assert.AreEqual(65_536, Encoding.UTF8.GetString(atLimit).IndexOf(' ', Encoding.UTF8.GetString(atLimit).IndexOf("<svg", StringComparison.Ordinal)) + 1);
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(atLimit));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(pastLimit));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_RootFarBeyondTheWindowInALargeInput_IsNotFound()
    {
        byte[] bytes = SvgAfterComment(commentBytes: 4 * 1024 * 1024);

        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipWithSvgRoot_IsSvgForEveryCompressionLevel()
    {
        string text = BuildLargeSvg(20_000);
        foreach (CompressionLevel level in new[] { CompressionLevel.NoCompression, CompressionLevel.Fastest, CompressionLevel.Optimal, CompressionLevel.SmallestSize })
        {
            byte[] gzip = ImageFixtures.GzipBytes(Encoding.UTF8.GetBytes(text), level);

            Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(gzip), level.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipWithSvgAfterAProlog_IsSvg()
    {
        string text = "﻿<?xml version=\"1.0\"?>\n<!-- " + new string('x', 3000) + " -->\n<!DOCTYPE svg [ <!ENTITY e \"a>b\"> ]>\n<svg width=\"2\"/>";

        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(ImageFixtures.Gzip(text)));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipHeaderWithOptionalFields_IsSvg()
    {
        byte[] deflated = RawDeflate(Encoding.UTF8.GetBytes(ImageFixtures.SvgText));
        byte[] trailer = new byte[8];
        byte[] extra = [0x03, 0x00, 0xAA, 0xBB, 0xCC];

        foreach (int flags in new[] { 0x00, 0x02, 0x04, 0x08, 0x10, 0x1E })
        {
            List<byte> bytes = [0x1F, 0x8B, 0x08, (byte)flags, 0, 0, 0, 0, 0, 0xFF];
            if ((flags & 0x04) != 0)
            {
                bytes.AddRange(extra);
            }

            if ((flags & 0x08) != 0)
            {
                bytes.AddRange("image.svg\0"u8.ToArray());
            }

            if ((flags & 0x10) != 0)
            {
                bytes.AddRange("a comment\0"u8.ToArray());
            }

            if ((flags & 0x02) != 0)
            {
                bytes.AddRange(new byte[] { 0x12, 0x34 });
            }

            bytes.AddRange(deflated);
            bytes.AddRange(trailer);

            Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(bytes.ToArray()), "flags " + flags);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipWithOverlappingBackReferences_DecodesTheRun()
    {
        // The comment is one repeated byte, which deflate stores as a match whose distance is smaller than its length.
        string text = "<!--" + new string('a', 30_000) + "--><svg/>";

        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(ImageFixtures.Gzip(text)));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipRootBeyond64KiBInflated_IsNotSvg()
    {
        string within = "<!--" + new string('a', 65_000) + "--><svg/>";
        string beyond = "<!--" + new string('a', 66_000) + "--><svg/>";

        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(ImageFixtures.Gzip(within)));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(ImageFixtures.Gzip(beyond)));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_TruncatedGzip_UsesWhatWasDecoded()
    {
        // About 100 KB of noisy text after the root: the first deflate block is far longer than the cut.
        Random random = TestRandom.CreateWithSeed(7);
        StringBuilder text = new(ImageFixtures.SvgText.Replace("</svg>", string.Empty, StringComparison.Ordinal));
        while (text.Length < 100_000)
        {
            text.Append((char)('a' + random.Next(26)));
        }

        byte[] gzip = ImageFixtures.Gzip(text.ToString());

        Assert.IsGreaterThan(5000, gzip.Length);
        Assert.AreEqual(ImageFormat.Svg, ImageSniffer.DetectFormat(gzip.AsSpan(0, 3000)));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(gzip.AsSpan(0, 12)), "too few bytes to reach the root");
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void DetectFormat_GzipDecompressionBomb_StopsAtTheOutputLimit()
    {
        byte[] gzip = ImageFixtures.GzipBytes(new byte[64 * 1024 * 1024], CompressionLevel.SmallestSize);

        Assert.IsLessThan(200_000, gzip.Length);
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(gzip));
    }

    [TestMethod]
    [Requirement("FR-IMG-174")]
    public void Inflate_ReportsInvalidHeadersAndStopsAtTheOutputSize()
    {
        byte[] output = new byte[16];
        byte[] gzip = ImageFixtures.GzipBytes(Encoding.UTF8.GetBytes(new string('z', 100)), CompressionLevel.Optimal);

        Assert.AreEqual(-1, GzipPrefix.Inflate([], output));
        Assert.AreEqual(-1, GzipPrefix.Inflate(new byte[] { 0x1F, 0x8B, 0x08 }, output));
        Assert.AreEqual(16, GzipPrefix.Inflate(gzip, output));
        Assert.AreEqual(new string('z', 16), Encoding.ASCII.GetString(output));
        Assert.AreEqual(0, GzipPrefix.Inflate(gzip, []));
    }

    private static byte[] WithBom(byte[] text, params byte[] bom)
    {
        return [.. bom, .. text];
    }

    private static byte[] SvgAfterComment(int commentBytes)
    {
        return Encoding.UTF8.GetBytes("<!--" + new string('c', commentBytes) + "--><svg width=\"1\"/>");
    }

    private static string BuildLargeSvg(int elements)
    {
        StringBuilder text = new("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"100\" height=\"100\">");
        Random random = TestRandom.CreateWithSeed(11);
        for (int i = 0; i < elements; i++)
        {
            text.Append("<rect x=\"").Append(random.Next(100)).Append("\" y=\"").Append(random.Next(100)).Append("\" width=\"1\" height=\"1\"/>");
        }

        return text.Append("</svg>").ToString();
    }

    private static byte[] RawDeflate(byte[] data)
    {
        using MemoryStream output = new();
        using (DeflateStream deflate = new(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }
}
