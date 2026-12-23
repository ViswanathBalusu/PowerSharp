// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Numerics;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Graphics.Building;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>The object table, large objects and saved states (T29.13.03, FR-SVG-116, FR-SVG-130, FR-SVG-131).</summary>
[TestClass]
public sealed class EmfPlusObjectTableTests
{
    [TestMethod]
    public void Slots_AreReusedByAge()
    {
        var records = new EmfRecordWriter();
        var plus = new EmfPlusCommentWriter(records);
        var table = new EmfPlusObjectTable(plus);
        for (int i = 0; i < 64; i++)
        {
            Assert.AreEqual(i, table.Use(EmfPlusObjectType.Brush, Content(i)));
        }

        // An object that is there is not written again, and becomes the youngest.
        Assert.AreEqual(0, table.Use(EmfPlusObjectType.Brush, Content(0)));
        Assert.AreEqual(64, plus.Records);
        Assert.AreEqual(1, table.Use(EmfPlusObjectType.Brush, Content(64)));
        Assert.AreEqual(2, table.Use(EmfPlusObjectType.Brush, Content(1)));
        Assert.AreEqual(66, plus.Records);

        // The same bytes are another object when the type differs.
        Assert.AreEqual(3, table.Use(EmfPlusObjectType.Pen, Content(0)));
    }

    [TestMethod]
    public void LargeObject_IsCut()
    {
        byte[] image = new byte[200 * 1024];
        new Random(7).NextBytes(image);
        var records = new EmfRecordWriter();
        var plus = new EmfPlusCommentWriter(records);
        plus.Object(EmfPlusObjectType.Image, 5, image);
        plus.Flush();
        Assert.AreEqual(4, plus.Records);
        var read = new List<byte>();
        ReadOnlySpan<byte> data = records.Data.Written;
        for (int at = 0; at < data.Length;)
        {
            int size = BinaryPrimitives.ReadInt32LittleEndian(data[(at + 4)..]);
            for (int p = at + 16; p < at + size;)
            {
                int length = BinaryPrimitives.ReadInt32LittleEndian(data[(p + 4)..]);
                Assert.IsLessThanOrEqualTo(65_520, length);
                Assert.AreEqual(0x4008, BinaryPrimitives.ReadUInt16LittleEndian(data[p..]));

                // Continued, an image, entry 5.
                Assert.AreEqual(0x8505, BinaryPrimitives.ReadUInt16LittleEndian(data[(p + 2)..]));
                Assert.AreEqual(image.Length, BinaryPrimitives.ReadInt32LittleEndian(data[(p + 12)..]));
                read.AddRange(data[(p + 16)..(p + length)]);
                p += length;
            }

            at += size;
        }

        CollectionAssert.AreEqual(image, read);
    }

    [TestMethod]
    public void Transform_IsAScopeOfBothRecordSets()
    {
        using var scene = new EmfScene(white: false);
        scene.Builder.PushTransform(new Matrix3x2(0f, 1f, -1f, 0f, 100f, 20f));
        scene.Fill(EmfScene.Rectangle(0f, 0f, 30f, 40f), 0xFF0000);
        scene.Builder.PopTransform();
        EmfFile file = scene.Write();

        // Multiply before (no flag 0x2000); the GDI matrix is in units of 1/20 point.
        EmfFileRecord plus = file.OfType(0x402C).Single();
        Assert.AreEqual(0, plus.Flags & 0x2000);
        EmfFile.AreEqual([0f, 1f, -1f, 0f, 100f, 20f], Enumerable.Range(0, 6).Select(i => plus.F32(4 * i)).ToArray());
        EmfFileRecord gdi = file.OfType(36).Single();
        EmfFile.AreEqual([0f, 1f, -1f, 0f, 2000f, 400f], Enumerable.Range(0, 6).Select(i => gdi.F32(4 * i)).ToArray());
        Assert.AreEqual(2u, gdi.U32(24));
        Assert.AreEqual(1, file.Count(0x4025));
        Assert.AreEqual(1, file.Count(0x4026));
        Assert.AreEqual(1, file.Count(33));
        Assert.AreEqual(1, file.Count(34));
        Assert.AreEqual(file.OfType(0x4025).Single().U32(0), file.OfType(0x4026).Single().U32(0));
    }

    [TestMethod]
    public void GdiObjects_AreMadeOnceAndDeleted()
    {
        using var scene = new EmfScene(white: false);
        for (int i = 0; i < 100; i++)
        {
            scene.Fill(EmfScene.Rectangle(i, i, 5f, 5f), (uint)(i / 50));
        }

        EmfFile file = scene.Write();
        Assert.AreEqual(2, file.Count(39));
        Assert.AreEqual(2, file.Count(40));
    }

    private static byte[] Content(int value)
    {
        return BitConverter.GetBytes(value);
    }
}
