// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Export.Svg.Emf;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Tests.Emf;

/// <summary>The header record against [MS-EMF] section 2.3.4.2 (T29.13.01, FR-SVG-110 to FR-SVG-112).</summary>
[TestClass]
public sealed class EmfHeaderWriterTests
{
    [TestMethod]
    public void EmptyFile_IsTheHeaderAndTheEnd()
    {
        // 200 x 120 points at 96 DPI: 266.7 x 160 pixels, 70.556 x 42.333 mm, on a device of five inches.
        int[] header =
        [
            1, 136, 0, 0, 266, 159, 0, 0, 7056, 4233, 0x464D4520, 0x00010000, 156, 2, 1, 14, 108, 0, 480, 480, 127, 127, 0, 0, 0, 127_000, 127_000,
        ];
        int[] end = [14, 20, 0, 16, 20];
        byte[] expected = [.. Words(header), .. Encoding.Unicode.GetBytes("PowerSharp\0T\0\0"), .. Words(end)];

        var writer = new EmfRecordWriter();
        EmfHeaderWriter.Begin(writer, new EmfDevice(new SizeF(200f, 120f), 96), "T");
        EmfHeaderWriter.Complete(writer);
        Assert.AreEqual(Convert.ToHexString(expected), Convert.ToHexString(writer.Data.Written));
    }

    [TestMethod]
    [DataRow(72f, 2540)]
    [DataRow(0.01f, 1)]
    [DataRow(960f, 33867)]
    [DataRow(539.9f, 19046)]
    public void Frame_IsRoundedToHundredthsOfAMillimetre(float points, int expected)
    {
        Assert.AreEqual(expected, EmfDevice.ToFrame(points));
    }

    [TestMethod]
    [DataRow(960f, 540f, 600, 9000, 6000, 381, 254)]
    [DataRow(360f, 361f, 96, 480, 960, 127, 254)]
    public void Device_HasWholeMillimetresAndHoldsThePage(float width, float height, int dpi, int x, int y, int mmX, int mmY)
    {
        var writer = new EmfRecordWriter();
        EmfHeaderWriter.Begin(writer, new EmfDevice(new SizeF(width, height), dpi), string.Empty);
        int[] sizes = [.. Enumerable.Range(0, 4).Select(i => BinaryPrimitives.ReadInt32LittleEndian(writer.Data.Written[(72 + (4 * i))..]))];
        EmfFile.AreEqual([x, y, mmX, mmY], sizes);
    }

    [TestMethod]
    public void Title_LosesNulsAndIsCutBetweenCharacters()
    {
        var writer = new EmfRecordWriter();
        EmfHeaderWriter.Begin(writer, new EmfDevice(new SizeF(72f, 72f), 96), "a\0b" + new string('x', 1020) + "\U0001F600");
        ReadOnlySpan<byte> data = writer.Data.Written;
        string text = Encoding.Unicode.GetString(data.Slice(108, 2 * BinaryPrimitives.ReadInt32LittleEndian(data[60..])));
        Assert.AreEqual("PowerSharp\0a b" + new string('x', 1020) + "\0\0", text);
        Assert.AreEqual(0, data.Length % 4);
    }

    [TestMethod]
    public void Counts_AreThoseOfTheFile()
    {
        // EmfFile checks the bytes, the records and the handles of every file it reads.
        using var scene = new EmfScene();
        scene.Fill(EmfScene.Rectangle(10f, 10f, 50f, 50f), 0xFF0000);
        scene.Stroke(EmfScene.Rectangle(10f, 10f, 50f, 50f), new Graphics.Paths.StrokeStyle(2f), 0x0000FF);
        EmfFile file = scene.Write();
        Assert.AreEqual(scene.Result!.EmfPlusRecords, file.Plus.Count);

        // Without the header, the comments and the end.
        Assert.AreEqual(scene.Result.GdiRecords, file.Records.Count(r => r.Type is not (1 or 14 or EmfFile.Comment)));
        Assert.AreEqual(file.Bytes.Length, scene.Result.Summary.BytesWritten);
    }

    private static byte[] Words(int[] values)
    {
        byte[] result = new byte[4 * values.Length];
        Buffer.BlockCopy(values, 0, result, 0, result.Length);
        return result;
    }
}
