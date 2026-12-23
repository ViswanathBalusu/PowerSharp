// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Export.Svg.Emf;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>EMF+ records in comments against [MS-EMFPLUS] sections 2.3.3 and 2.3.5 (T29.13.02, FR-SVG-113, FR-SVG-114, FR-SVG-131).</summary>
[TestClass]
public sealed class EmfPlusCommentWriterTests
{
    [TestMethod]
    [DataRow(EmfMode.Dual, (ushort)1)]
    [DataRow(EmfMode.EmfPlusOnly, (ushort)0)]
    public void Header_HasTheDualFlagOfTheMode(EmfMode mode, ushort flag)
    {
        using var scene = new EmfScene { Options = EmfExportOptions.Default with { ReferenceDpi = 150f } };
        scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0xFF0000);
        EmfFile file = scene.Write(mode);

        // The header is alone in the first record after that of the file.
        Assert.AreEqual(EmfFile.Comment, file.Records[1].Type);
        Assert.AreEqual(4u + 28u, file.Records[1].U32(0));
        EmfFileRecord header = file.Plus[0];
        Assert.AreEqual(0x4001u, header.Type);
        Assert.AreEqual(flag, header.Flags);
        EmfFile.AreEqual([0xDBC01002u, 1u, 150u, 150u], new[] { header.U32(0), header.U32(4), header.U32(8), header.U32(12) });

        // The end of EMF+ is the last record but the end of the file.
        Assert.AreEqual(0x4002u, file.Plus[^1].Type);
        EmfFile.AreEqual([0x4002, 14], file.Order[^2..]);
        Assert.AreEqual(mode == EmfMode.Dual, file.Count(62) > 0);
    }

    [TestMethod]
    public void EmfPlusOnly_HasNoOtherRecords()
    {
        using var scene = new EmfScene();
        scene.Fill(EmfScene.Ellipse(10f, 10f, 50f, 50f), 0xFF0000, 0.5f);
        EmfFile file = scene.Write(EmfMode.EmfPlusOnly);
        Assert.IsTrue(file.Records.All(r => r.Type is 1 or EmfFile.Comment or 14));
    }

    [TestMethod]
    public void GdiOnly_HasNoComments()
    {
        using var scene = new EmfScene();
        scene.Fill(EmfScene.Ellipse(10f, 10f, 50f, 50f), 0xFF0000, 0.5f);
        EmfFile file = scene.Write(EmfMode.GdiOnly);
        Assert.AreEqual(0, file.Count(EmfFile.Comment));
        Assert.AreEqual(0, scene.Result!.EmfPlusRecords);
    }

    [TestMethod]
    public void Records_ShareACommentUntilItIsFull()
    {
        var records = new EmfRecordWriter();
        var plus = new EmfPlusCommentWriter(records);
        for (int i = 0; i < 10_000; i++)
        {
            plus.Write(EmfPlusRecordType.SetInterpolationMode, 3);
        }

        Assert.AreEqual(1, records.Records);
        plus.Flush();
        plus.Flush();
        Assert.AreEqual(2, records.Records);
        Assert.AreEqual(10_000, plus.Records);

        // 5,460 records of 12 bytes are 65,520; the size of the data counts the identifier too.
        ReadOnlySpan<byte> data = records.Data.Written;
        Assert.AreEqual(65_520 + 16, BinaryPrimitives.ReadInt32LittleEndian(data[4..]));
        Assert.AreEqual(65_520 + 4, BinaryPrimitives.ReadInt32LittleEndian(data[8..]));
        Assert.AreEqual((4_540 * 12) + 16, BinaryPrimitives.ReadInt32LittleEndian(data[(65_536 + 4)..]));
    }

    [TestMethod]
    public void AnotherRecord_ComesAfterTheWaitingOnes()
    {
        var records = new EmfRecordWriter();
        var plus = new EmfPlusCommentWriter(records);
        plus.Write(EmfPlusRecordType.Save, 0, 0);
        records.Write(EmfRecordType.SaveDc);
        Assert.AreEqual(2, records.Records);
        Assert.AreEqual(EmfFile.Comment, BinaryPrimitives.ReadUInt32LittleEndian(records.Data.Written));
    }
}
