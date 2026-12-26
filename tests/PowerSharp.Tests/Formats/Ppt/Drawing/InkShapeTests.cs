// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using PowerSharp.Tests.Formats.Ppt.Writer;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>
/// Ink annotations of PowerPoint 2003 whose strokes are not read (FR-PPT-157): they stay what they look like, and the ink goes back into the file. The records are
/// written after [MS-ODRAW] 2.2.52 (<c>IMsoInkData</c>), 2.3.26.1 (<c>pInkData</c>) and 2.3.26.3 (<c>Ink Boolean Properties</c>); no file of PowerPoint 2003 was at hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InkShapeTests
{
    private const ushort Picture = 0x0104;
    private const ushort InkData = 0x0700;
    private const ushort InkBooleans = 0x073F;

    // fInkAnnotation and fRenderInk with their fUse bits.
    private const uint Annotation = 0x90009000;

    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void InkWithAPreview_IsAPicture_AndKeepsItsInk()
    {
        byte[] ink = Ink();
        byte[] png = BlipRecords.PatternPng(0x8040201008040201);
        DrawingFixture fixture = BlipStoreReaderTests.Load(
            [BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, png))],
            null,
            F.Shape(75, (Picture, 1), (InkData, ink), (InkBooleans, unchecked((int)Annotation))));

        var picture = (PictureFrame)fixture.Shapes.Single();
        CollectionAssert.AreEqual(png, BlipStoreReaderTests.Bytes(fixture, picture.Fill!.Blip.Image!.Value));
        AssertHasInk(picture, ink);

        AssertHasInk((PictureFrame)WrittenPpt.Write(fixture.Presentation).Presentation.Slides[0].Shapes.Shapes.Single(), ink);
    }

    /// <summary>Without a picture the path of the shape is the preview.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void InkWithAPathOnly_KeepsThePathAndItsInk()
    {
        byte[] ink = Ink();
        byte[] points = F.Array16(3, 8, F.Numbers(0, 0, 100, 50, 200, 0));
        var fixture = F.Load(F.Shape(0, (0x0142, 200), (0x0143, 50), (0x0145, points), (InkData, ink), (InkBooleans, unchecked((int)Annotation))));

        var shape = (AutoShape)fixture.Shapes.Single();
        Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        AssertHasInk(shape, ink);

        AssertHasInk(WrittenPpt.Write(fixture.Presentation).Presentation.Slides[0].Shapes.Shapes.Single(), ink);
    }

    /// <summary>Data that is shorter than it says is kept as it is.</summary>
    [TestMethod]
    [Requirement("FR-PPT-157")]
    public void DamagedInk_IsKeptToo()
    {
        byte[] ink = Ink()[..22];

        AssertHasInk(F.Load(F.Shape(1, (InkData, ink), (InkBooleans, unchecked((int)Annotation)))).Shapes.Single(), ink);
    }

    private static void AssertHasInk(Shape shape, byte[] ink)
    {
        byte[] kept = shape.Preserved.Single(static payload => payload.LocalName == PowerSharp.Formats.Ppt.Drawing.PreservedRecords.UnmappedPropertiesName).Data.ToArray();
        WrittenRecord table = WrittenRecord.Parse(kept).Single();
        Assert.AreEqual(RecordType.OfficeArtFOPT, table.Type);
        Dictionary<ushort, byte[]> values = [];
        int data = table.Instance * 6;
        for (int i = 0; i < table.Instance; i++)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(table.Body.AsSpan(i * 6));
            byte[] value = table.Body[((i * 6) + 2)..((i * 6) + 6)];
            if ((id & 0x8000) != 0)
            {
                int length = BinaryPrimitives.ReadInt32LittleEndian(value);
                value = table.Body[data..(data + length)];
                data += length;
            }

            values.Add((ushort)(id & 0x3FFF), value);
        }

        CollectionAssert.AreEqual(ink, values[InkData]);
        Assert.AreEqual(Annotation, BinaryPrimitives.ReadUInt32LittleEndian(values[InkBooleans]));
    }

    // CLSID_InkDisp, cbBlob and the serialized ink, whose content no test reads.
    private static byte[] Ink()
    {
        byte[] strokes = [.. Enumerable.Range(0, 40).Select(static i => (byte)(i * 5))];
        return [.. new Guid("937C1A34-151D-4610-9CA6-A8CC9BDB5D83").ToByteArray(), .. PptRecords.U32((uint)strokes.Length), .. strokes];
    }
}
