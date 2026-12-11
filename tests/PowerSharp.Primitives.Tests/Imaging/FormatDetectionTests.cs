// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FormatDetectionTests
{
    // The 64-byte window of FR-IMG-170 does not reach these: SVG reads 64 KiB, SVGZ inflates, PICT files have a 512-byte header.
    private static readonly HashSet<string> s_beyondTheWindow = ["svg", "svgz", "pict-spec-offset-512", "pict-file"];

    public static IEnumerable<object[]> ValidFixtures
    {
        get
        {
            foreach ((string name, byte[] bytes, ImageFormat format) in ImageFixtures.Valid())
            {
                yield return [name, bytes, format];
            }
        }
    }

    public static IEnumerable<object[]> NearMissFixtures
    {
        get
        {
            foreach ((string name, byte[] bytes) in ImageFixtures.NearMisses())
            {
                yield return [name, bytes];
            }
        }
    }

    public static string FixtureName(System.Reflection.MethodInfo method, object[] data)
    {
        return method.Name + " (" + data[0] + ")";
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    [Requirement("IR-IMG-002")]
    public void ImageFormat_HasTheEighteenMembersOfTheSpec()
    {
        string[] expected =
        [
            "Unknown", "Png", "Jpeg", "Gif", "Bmp", "Dib", "Tiff", "Icon", "Cursor", "Emf", "Wmf", "Svg", "WebP", "Avif", "JpegXl", "Heic", "JpegXr", "Pict",
        ];

        CollectionAssert.AreEqual(expected, Enum.GetNames<ImageFormat>());
        Assert.AreEqual("PowerSharp.Primitives.Imaging", typeof(ImageFormat).Namespace);
        Assert.AreEqual(typeof(ImageFormat).Assembly, typeof(ImageSniffer).Assembly);
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    [DynamicData(nameof(ValidFixtures), DynamicDataDisplayName = nameof(FixtureName))]
    public void DetectFormat_SignatureFixture_ReturnsTheFormat(string name, byte[] bytes, ImageFormat expected)
    {
        Assert.IsNotNull(name);
        Assert.AreEqual(expected, ImageSniffer.DetectFormat(bytes));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_FixtureSet_CoversEveryFormatExceptUnknownAndDib()
    {
        HashSet<ImageFormat> covered = [];
        foreach ((string _, byte[] _, ImageFormat format) in ImageFixtures.Valid())
        {
            covered.Add(format);
        }

        foreach (ImageFormat format in Enum.GetValues<ImageFormat>())
        {
            Assert.AreEqual(format != ImageFormat.Unknown && format != ImageFormat.Dib, covered.Contains(format), format.ToString());
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    [DynamicData(nameof(NearMissFixtures), DynamicDataDisplayName = nameof(FixtureName))]
    public void DetectFormat_NearMissSignature_ReturnsUnknown(string name, byte[] bytes)
    {
        Assert.IsNotNull(name);
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_EmptyInput_ReturnsUnknown()
    {
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(ReadOnlySpan<byte>.Empty));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(default));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_AnyInput_NeverReturnsDib()
    {
        foreach ((string _, byte[] bytes, ImageFormat _) in ImageFixtures.Valid())
        {
            Assert.AreNotEqual(ImageFormat.Dib, ImageSniffer.DetectFormat(bytes));
        }

        // A headerless DIB starts with a BITMAPINFOHEADER: size 40, then width and height.
        byte[] dib = new byte[40];
        dib[0] = 40;
        dib[4] = 8;
        dib[8] = 8;
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(dib));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    [DynamicData(nameof(ValidFixtures), DynamicDataDisplayName = nameof(FixtureName))]
    public void DetectFormat_BinaryFixture_OnlyTheFirst64BytesMatter(string name, byte[] bytes, ImageFormat expected)
    {
        if (s_beyondTheWindow.Contains(name))
        {
            return;
        }

        byte[] padded = new byte[Math.Max(bytes.Length, 64) + 200];
        Array.Fill(padded, (byte)0xFF);
        bytes.AsSpan(0, Math.Min(bytes.Length, 64)).CopyTo(padded);
        if (bytes.Length < 64)
        {
            // The fixture is shorter than the window: the bytes after it are arbitrary.
            Assert.AreEqual(expected, ImageSniffer.DetectFormat(padded));
            return;
        }

        Assert.AreEqual(expected, ImageSniffer.DetectFormat(bytes.AsSpan(0, 64)));
        Assert.AreEqual(expected, ImageSniffer.DetectFormat(padded));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_PictVersionOpcode_IsFoundAtEachDocumentedOffset()
    {
        // Headerless picture (size and frame, then the opcode), the literal chapter offset 512, and Apple's file layout (522).
        Assert.AreEqual(ImageFormat.Pict, ImageSniffer.DetectFormat(ImageFixtures.Pict(0)));
        Assert.AreEqual(ImageFormat.Pict, ImageSniffer.DetectFormat(ImageFixtures.PictAt512()));
        Assert.AreEqual(ImageFormat.Pict, ImageSniffer.DetectFormat(ImageFixtures.Pict(512)));

        // The opcode at any other offset is not a PICT.
        byte[] elsewhere = new byte[600];
        byte[] version = [0x00, 0x11, 0x02, 0xFF];
        version.CopyTo(elsewhere, 100);
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(elsewhere));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_IconDirectory_ChecksOnlyEntriesInsideTheWindow()
    {
        // 300 entries declared, only three present in the first 64 bytes: plausible entries decide.
        byte[] bytes = new byte[64];
        bytes[2] = 1;
        bytes[4] = 0x2C;
        bytes[5] = 0x01;
        for (int i = 0; i < 3; i++)
        {
            Span<byte> entry = bytes.AsSpan(6 + (16 * i), 16);
            entry[4] = 1;
            entry[6] = 32;
            entry[8] = 100;
            entry[12] = 0x00;
            entry[13] = 0x20;
        }

        Assert.AreEqual(ImageFormat.Icon, ImageSniffer.DetectFormat(bytes));

        // An offset below the end of the 300-entry directory (4806) is implausible.
        bytes[6 + 12] = 0x00;
        bytes[6 + 13] = 0x10;
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(bytes));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_IsoBmff_DecisiveMajorBrandWinsThenAvifOverHeic()
    {
        Assert.AreEqual(ImageFormat.Heic, ImageSniffer.DetectFormat(ImageFixtures.Ftyp("heic", "avif")), "a decisive major brand wins");
        Assert.AreEqual(ImageFormat.Avif, ImageSniffer.DetectFormat(ImageFixtures.Ftyp("mif1", "heic", "avif")));
        Assert.AreEqual(ImageFormat.Heic, ImageSniffer.DetectFormat(ImageFixtures.Ftyp("mif1", "miaf")));
        Assert.AreEqual(ImageFormat.Unknown, ImageSniffer.DetectFormat(ImageFixtures.Ftyp("miaf", "miaf")));
    }

    [TestMethod]
    [Requirement("FR-IMG-170")]
    public void DetectFormat_IsoBmffBoxSizeZero_ReadsBrandsToTheEndOfTheInput()
    {
        byte[] bytes = ImageFixtures.WithU32Be(ImageFixtures.Ftyp("msf1", "msf1", "avif"), 0, 0);

        Assert.AreEqual(ImageFormat.Avif, ImageSniffer.DetectFormat(bytes));
    }
}
