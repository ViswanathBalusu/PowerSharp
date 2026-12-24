// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Tests.Imaging;

/// <summary>Tests of the image type and the PNG files of the harnesses (T36.04.01; FR-TST-140).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TST-140")]
public sealed class TestPngTests
{
    // 5 x 5 pixels, 8-bit RGB, one row with each of the five filters, a tEXt chunk; made with the zlib module of Python.
    private const string RgbFile = "iVBORw0KGgoAAAANSUhEUgAAAAUAAAAFCAIAAAACDbGyAAAAA3RFWHRhAGLcSaI7AAAATElEQVR4nGNgYGDQYGYIYGOo4GRYwMPAyG4E5HPDEROQz27EzW4kxm6kyG6kw8yXwiAhLSYhLSMhrSghrc4CkmfmZmcWY2dWZGfWAQAfHQbc4+6LDQAAAABJRU5ErkJggg==";

    [TestMethod]
    public void WriteThenRead_GivesTheSamePixels()
    {
        var image = new RgbaImage(37, 19);
        for (int i = 0; i < image.Pixels.Length; i++)
        {
            image.Pixels[i] = (byte)((i * 31) ^ (i >> 3));
        }

        RgbaImage read = TestPng.Read(TestPng.Write(image));

        Assert.AreEqual((37, 19), (read.Width, read.Height));
        CollectionAssert.AreEqual(image.Pixels, read.Pixels);
    }

    [TestMethod]
    public void Read_RgbFileWithEveryFilter()
    {
        RgbaImage image = TestPng.Read(Convert.FromBase64String(RgbFile));

        Assert.AreEqual((5, 5), (image.Width, image.Height));
        for (int y = 0; y < 5; y++)
        {
            for (int x = 0; x < 5; x++)
            {
                Assert.AreEqual(((byte)((x * 40) + (y * 7)), (byte)((x * 3) + (y * 50)), (byte)(x * y * 11), (byte)255), image[x, y]);
            }
        }
    }

    [TestMethod]
    public void Read_WrongCrc_Fails()
    {
        byte[] file = Convert.FromBase64String(RgbFile);
        file[^20] ^= 1; // inside the IDAT chunk

        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => _ = TestPng.Read(file)).Message, "CRC");
    }

    [TestMethod]
    [DataRow(12, (byte)1, "interlaced")]
    [DataRow(9, (byte)4, "color type 4")]
    [DataRow(8, (byte)16, "bit depth 16")]
    public void Read_OtherForm_IsRefusedWithAMessage(int headerByte, byte value, string message)
    {
        byte[] file = Convert.FromBase64String(RgbFile);
        file[16 + headerByte] = value;
        BinaryPrimitives.WriteUInt32BigEndian(file.AsSpan(29), ZipCrc32.Compute(file.AsSpan(12, 17)));

        StringAssert.Contains(Assert.ThrowsExactly<InvalidDataException>(() => _ = TestPng.Read(file)).Message, message);
    }

    // 3 x 2 pixels with a palette of three colors, of which the second is half transparent, made with the zlib module of Python.
    [TestMethod]
    public void Read_PaletteFile()
    {
        byte[] file = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAMAAACqqpYoAAAACVBMVEX/AAAAgAABAgPRNwwWAAAAAnRSTlP/gAgPs2oAAAAQSURBVHicY2BgZGJgYmQAAAAgAAcdK3CgAAAAAElFTkSuQmCC");

        RgbaImage image = TestPng.Read(file);

        Assert.AreEqual((3, 2), (image.Width, image.Height));
        Assert.AreEqual(((byte)255, (byte)0, (byte)0, (byte)255), image[0, 0]);
        Assert.AreEqual(((byte)0, (byte)128, (byte)0, (byte)128), image[1, 0]);
        Assert.AreEqual(((byte)1, (byte)2, (byte)3, (byte)255), image[2, 0]);
        Assert.AreEqual(((byte)1, (byte)2, (byte)3, (byte)255), image[0, 1]);
        Assert.AreEqual(((byte)255, (byte)0, (byte)0, (byte)255), image[2, 1]);
    }

    // 9 x 2 pixels: the entry of a pixel is (x + y) modulo the size of the palette, whose entry i is (10 i, 5 i, 255 - i). The rows have the filters Sub and Up. Made with the zlib module of
    // Python. PowerPoint exports slides of few colors in this form.
    [TestMethod]
    [DataRow(1, "iVBORw0KGgoAAAANSUhEUgAAAAkAAAACAQMAAACwmGSQAAAABlBMVEUAAP8KBf5RhxG2AAAADklEQVR4nGMMXc0U2gAABZEB2VIkS0IAAAAASUVORK5CYII=", DisplayName = "1 bit")]
    [DataRow(2, "iVBORw0KGgoAAAANSUhEUgAAAAkAAAACAgMAAAD3OB5AAAAADFBMVEUAAP8KBf4UCv0eD/y+8Z8oAAAAEElEQVR4nGOUZnjKFBjoAAAHIwHmuLwAJAAAAABJRU5ErkJggg==", DisplayName = "2 bit")]
    [DataRow(4, "iVBORw0KGgoAAAANSUhEUgAAAAkAAAACBAMAAAB4eOvgAAAAMFBMVEUAAP8KBf4UCv0eD/woFPsyGfo8HvlGI/hQKPdaLfZkMvVuN/R4PPOCQfKMRvGWS/AdDImnAAAAEklEQVR4nGNkVFJSkmQSBAIBAAVyANifxJ+TAAAAAElFTkSuQmCC", DisplayName = "4 bit")]
    public void Read_PaletteFileWithPackedPixels(int depth, string file)
    {
        RgbaImage image = TestPng.Read(Convert.FromBase64String(file));

        Assert.AreEqual((9, 2), (image.Width, image.Height));
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 9; x++)
            {
                int entry = (x + y) % (1 << depth);
                Assert.AreEqual(((byte)(entry * 10), (byte)(entry * 5), (byte)(255 - entry), (byte)255), image[x, y]);
            }
        }
    }

    [TestMethod]
    public void Read_CutFile_Fails()
    {
        byte[] file = Convert.FromBase64String(RgbFile);
        for (int length = 0; length < file.Length; length++)
        {
            byte[] cut = file[..length];
            _ = Assert.ThrowsExactly<InvalidDataException>(() => _ = TestPng.Read(cut));
        }
    }

    [TestMethod]
    public void Over_CompositesWithStraightAlpha()
    {
        var image = new RgbaImage(3, 1);
        image[0, 0] = (200, 100, 0, 0);
        image[1, 0] = (200, 100, 0, 51); // a fifth
        image[2, 0] = (200, 100, 0, 255);

        RgbaImage white = image.Over(255);
        RgbaImage black = image.Over(0);

        Assert.AreEqual(((byte)255, (byte)255, (byte)255, (byte)255), white[0, 0]);
        Assert.AreEqual(((byte)244, (byte)224, (byte)204, (byte)255), white[1, 0]);
        Assert.AreEqual(((byte)40, (byte)20, (byte)0, (byte)255), black[1, 0]);
        Assert.AreEqual(((byte)200, (byte)100, (byte)0, (byte)255), black[2, 0]);
    }

    [TestMethod]
    public void FromPremultiplied_DividesByAlpha()
    {
        var image = RgbaImage.FromPremultiplied(2, 1, [40, 20, 0, 51, 7, 8, 9, 255]);

        Assert.AreEqual(((byte)200, (byte)100, (byte)0, (byte)51), image[0, 0]);
        Assert.AreEqual(((byte)7, (byte)8, (byte)9, (byte)255), image[1, 0]);
    }
}
