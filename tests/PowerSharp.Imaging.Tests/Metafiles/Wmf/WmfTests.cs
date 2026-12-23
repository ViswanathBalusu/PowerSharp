// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using PowerSharp.Graphics.Debug;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Imaging.Tests.Metafiles.Wmf;

/// <summary>Tests of the WMF interpreter (T14.05.08, spec 14 section 6.7.9), with files written by hand from [MS-WMF] section 2.3.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-480")]
[Requirement("FR-IMG-481")]
[Requirement("FR-IMG-482")]
[Requirement("FR-IMG-483")]
[Requirement("FR-IMG-484")]
public sealed class WmfTests
{
    private const int Red = 0x0000FF;
    private const int Blue = 0xFF0000;

    /// <summary>Writes records of 16-bit words. The placeable header states 100 units per inch, so a unit is 0.72 pt.</summary>
    internal sealed class Builder
    {
        private readonly List<byte[]> _records = [];

        internal Builder Record(int function, params object[] values)
        {
            byte[] body = EmfBuilder.Bytes([.. values.Select(v => v is int number ? (short)number : v)]);
            byte[] record = new byte[(6 + body.Length + 1) & ~1];
            BinaryPrimitives.WriteInt32LittleEndian(record, record.Length / 2);
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), (ushort)function);
            body.CopyTo(record, 6);
            _records.Add(record);
            return this;
        }

        internal Builder Raw(byte[] record)
        {
            _records.Add(record);
            return this;
        }

        internal Builder Window(int width = 100, int height = 100)
        {
            return Record(0x0103, 8).Record(0x020B, 0, 0).Record(0x020C, height, width);
        }

        internal Builder Brush(int color)
        {
            return Record(0x02FC, 0, unchecked((uint)color), 0);
        }

        internal Builder NoPen(int slot)
        {
            return Record(0x02FA, 5, 0, 0, 0u).Record(0x012D, slot);
        }

        internal Builder Select(int slot)
        {
            return Record(0x012D, slot);
        }

        internal Builder Rectangle(int left, int top, int right, int bottom)
        {
            return Record(0x041B, bottom, right, top, left);
        }

        internal byte[] ToArray(bool placeable = true, ushort checksumError = 0)
        {
            _ = Record(0);
            int words = 9 + (_records.Sum(r => r.Length) / 2);
            byte[] header = EmfBuilder.Bytes((short)1, (short)9, (short)0x300, words, (short)16, _records.Max(r => r.Length) / 2, (short)0);
            byte[] body = [.. header, .. _records.SelectMany(r => r)];
            if (!placeable)
            {
                return body;
            }

            byte[] place = EmfBuilder.Bytes(0x9AC6CDD7, (short)0, (short)0, (short)0, (short)100, (short)100, (short)100, 0, (short)0);
            ushort sum = checksumError;
            for (int i = 0; i < 20; i += 2)
            {
                sum ^= BinaryPrimitives.ReadUInt16LittleEndian(place.AsSpan(i));
            }

            BinaryPrimitives.WriteUInt16LittleEndian(place.AsSpan(20), sum);
            return [.. place, .. body];
        }
    }

    [TestMethod]
    public void PlaceableHeader_GivesTheSize()
    {
        using var image = new MetafileSampler(new Builder().Window().NoPen(0).Brush(Red).Select(1).Rectangle(10, 20, 50, 60).ToArray());
        Assert.AreEqual(72f, image.Image.Size.Width, 0.001f);
        Assert.AreEqual(72f, image.Image.Size.Height, 0.001f);
        Assert.AreEqual("FF0000 FFFFFF", $"{image.At(12, 22)} {image.At(8, 30)}");
        Assert.IsEmpty(image.Codes);
    }

    [TestMethod]
    public void WrongChecksum_IsReportedAndTolerated()
    {
        using var image = new MetafileSampler(new Builder().Window().NoPen(0).Brush(Red).Select(1).Rectangle(10, 20, 50, 60).ToArray(checksumError: 1));
        Assert.AreEqual("PS1408", string.Join(" ", image.Codes));
        Assert.AreEqual("FF0000", image.At(12, 22));
    }

    [TestMethod]
    public void WithoutPlaceableHeader_TheWindowGivesTheProportions()
    {
        byte[] data = new Builder().Window(200, 100).NoPen(0).Brush(Red).Select(1).Rectangle(0, 0, 100, 100).ToArray(placeable: false);
        using var image = new MetafileSampler(data);
        Assert.AreEqual(2f, image.Image.Size.Width / image.Image.Size.Height, 0.001f);
        float unit = image.Image.Size.Width / 200 / EmfBuilder.PointsPerPixel;
        Assert.AreEqual("FF0000 FFFFFF", $"{image.At(50 * unit, 50 * unit)} {image.At(150 * unit, 50 * unit)}");
    }

    [TestMethod]
    public void Objects_TakeTheLowestFreeSlot()
    {
        // Slots: 0 pen, 1 red, 2 green. After slot 1 is deleted the blue brush takes it, not slot 3.
        byte[] data = new Builder().Window().NoPen(0).Brush(Red).Brush(0x00FF00).Record(0x01F0, 1).Brush(Blue)
            .Select(1).Rectangle(0, 0, 10, 10).Select(2).Rectangle(20, 0, 30, 10).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("0000FF 00FF00", $"{image.At(5, 5)} {image.At(25, 5)}");
    }

    [TestMethod]
    public void EveryCreatedObject_TakesASlot()
    {
        // A palette, a region and a font lie before the brush.
        byte[] data = new Builder().Window().NoPen(0)
            .Record(0x00F7, 0x300, 1, 0x000000FFu)
            .Record(0x06FF, 0, 6, 0u, 22, 1, 2, 0, 0, 9, 9, 2, 0, 9, 0, 9, 2)
            .Record(0x02FB, -10, 0, 0, 0, 400, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, (byte)0, Encoding.ASCII.GetBytes("Arial\0"))
            .Brush(Red).Select(4).Rectangle(0, 0, 10, 10).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000", image.At(5, 5));
    }

    [TestMethod]
    public void Shapes()
    {
        Builder start = new Builder().Window().NoPen(0).Brush(Red).Select(1);
        byte[] data = start
            .Record(0x0418, 30, 30, 10, 10)
            .Record(0x0324, 3, 40, 10, 60, 10, 40, 30)
            .Record(0x0538, 2, 3, 3, 70, 10, 90, 10, 70, 30, 90, 40, 90, 60, 70, 60)
            .Record(0x081A, 40, 25, 60, 40, 80, 50, 40, 10).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000", image.At(20, 20), "ellipse");
        Assert.AreEqual("FFFFFF", image.At(11, 11), "ellipse");
        Assert.AreEqual("FF0000", image.At(45, 15), "polygon");
        Assert.AreEqual("FFFFFF", image.At(58, 28), "polygon");
        Assert.AreEqual("FF0000 FF0000", $"{image.At(75, 15)} {image.At(88, 55)}", "polypolygon");
    }

    [TestMethod]
    [Requirement("RR-IMG-008")]
    public void Pie_InAMirroredWindow_StillGoesAgainstTheClockOnTheDevice()
    {
        // Upwards axis; radials to the right and to the top: the quarter between them is painted.
        byte[] data = new Builder().Record(0x0103, 8).Record(0x020B, 100, 0).Record(0x020C, -100, 100).NoPen(0).Brush(Red).Select(1)
            .Record(0x081A, 95, 50, 50, 95, 10, 90, 90, 10).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000", image.At(65, 35));
        Assert.AreEqual("FFFFFF FFFFFF", $"{image.At(35, 35)} {image.At(65, 65)}");
    }

    [TestMethod]
    [Requirement("TR-IMG-010")]
    public void MonochromeSource_TakesTheColorsOfTheText_OnlyWhenItIsBlackAndWhite()
    {
        // DIBBITBLT 0x0940 with set bits on the left. The text is green and the background blue (measured with GDI).
        foreach (int first in new[] { 0, Red })
        {
            byte[] header = EmfBuilder.Header(8, 1, 1, first, 0xFFFFFF);
            byte[] data = new Builder().Window().Record(0x0209, 0x0000FF00u).Record(0x0201, (uint)Blue)
                .Record(0x0940, 0x00CC0020u, 0, 0, 1, 8, 10, 10, header, 0xF0u).ToArray();
            using var image = new MetafileSampler(data);
            Assert.AreEqual(first == 0 ? "0000FF 00FF00" : "FFFFFF 0000FF", $"{image.At(11.5f, 10.5f)} {image.At(16.5f, 10.5f)}");
        }
    }

    [TestMethod]
    public void EmbeddedEnhancedMetafile_IsDrawnInstead()
    {
        byte[] emf = new EmfBuilder().NoPen().Brush(1, Blue).Rectangle(0, 0, 100, 100).ToArray();
        var builder = new Builder();
        _ = builder.Window().NoPen(0).Brush(Red).Select(1);

        // ESCAPE 0x0626 with META_ESCAPE_ENHANCED_METAFILE 15, cut into two parts: [MS-WMF] section 2.3.6.1.
        int half = emf.Length / 2 & ~1;
        foreach ((int start, int length) in new[] { (0, half), (half, emf.Length - half) })
        {
            byte[] part = EmfBuilder.Bytes(0x43464D57, 1, 0x00010000, (short)0, 0, 2, length, emf.Length - start - length, emf.Length, emf[start..(start + length)]);
            _ = builder.Record(0x0626, 15, part.Length, part);
        }

        byte[] data = builder.Rectangle(0, 0, 100, 100).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("0000FF", image.At(50, 50));
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(2)]
    [DataRow(0x7FFFFFFF)]
    public void DamagedRecordSize_EndsPlayback(int words)
    {
        byte[] data = new Builder().Window().NoPen(0).Brush(Red).Select(1).Rectangle(0, 0, 10, 10).Raw(EmfBuilder.Bytes(words, (short)0x041B, (short)0)).ToArray();
        using var image = new MetafileSampler(data);
        CollectionAssert.Contains(image.Codes, "PS1408");
        Assert.AreEqual("FF0000", image.At(5, 5));
    }

    /// <summary>The previews of OLE objects and controls in the decks of the team: each draws something and reports nothing.</summary>
    [TestMethod]
    [Requirement("TR-IMG-011")]
    [DataRow("team-authored/activex-controls", 3)]
    [DataRow("team-authored/activex-forms-properties", 22)]
    [DataRow("team-authored/ole-embedded", 2)]
    public void PreviewsOfTheCorpus(string id, int count)
    {
        byte[] deck = Corpus.Default.Get(id).ReadAllBytes();
        using var archive = new ZipArchive(new MemoryStream(deck));
        int found = 0;
        foreach (ZipArchiveEntry entry in archive.Entries.Where(e => e.Name.EndsWith(".wmf", StringComparison.Ordinal) || e.Name.EndsWith(".emf", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            using var image = new MetafileSampler(buffer.ToArray(), withFonts: true);
            Assert.IsTrue(image.Image.Size.Width > 0 && image.Image.Size.Height > 0, entry.Name);
            Assert.IsGreaterThan(3, DisplayListTextWriter.ToText(image.Image.Content).Split('\n').Length, entry.Name);
            Assert.IsEmpty(image.Codes, entry.Name + ": " + string.Join(" ", image.Codes));
            found++;
        }

        Assert.AreEqual(count, found);
    }
}
