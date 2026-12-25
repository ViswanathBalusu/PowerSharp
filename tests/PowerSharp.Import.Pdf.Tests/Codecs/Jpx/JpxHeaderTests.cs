// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Import.Pdf.Codecs.Jpx;
using PowerSharp.Import.Pdf.Tests.Filters;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Codecs.Jpx;

/// <summary>Tests of the boxes and the headers of JPEG 2000 (T31.10.01). The codestream of ITU-T T.800 section J.10 is data of the standard.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-068")]
public sealed class JpxHeaderTests
{
    internal static JpxWork Work(long maxPixels = 1 << 20)
    {
        var context = new FilterTestContext(PdfImportLimits.Default with { MaxImagePixels = maxPixels });
        return new JpxWork(context.Guard, context.Limits);
    }

    private static CodestreamHeader Read(byte[] data)
    {
        var header = CodestreamHeader.Read(data, Work());
        Assert.IsNotNull(header);
        return header;
    }

    [TestMethod]
    public void Codestream_ExampleOfTheStandard()
    {
        CodestreamHeader header = Read(JpxAnnexJ.Codestream);

        Assert.AreEqual(new JpxRectangle(0, 0, 1, 9), header.Image);
        Assert.AreEqual(new JpxComponent(8, false, 1, 1), header.Components.Single());
        JpxCodingDefault coding = header.Parameters.Default!;
        Assert.AreEqual((JpxProgressionOrder.LayerResolutionComponentPosition, 1, false), (coding.Order, coding.Layers, coding.HasComponentTransform));
        Assert.AreEqual((1, 6, 6, JpxBlockStyle.None, true), (coding.Style.Levels, coding.Style.BlockWidthBits, coding.Style.BlockHeightBits, coding.Style.Style, coding.Style.IsReversible));
        JpxQuantization quantization = header.Parameters.DefaultQuantization!;
        Assert.AreEqual(2, quantization.GuardBits);
        Assert.AreSequenceEqual([(8, 0), (9, 0), (9, 0), (10, 0)], quantization.Steps);
        Assert.AreEqual("C7D40C018F0DC8755DC07C21800FB176", Convert.ToHexString(header.Tiles.Single().Parts.Single().Span));
        Assert.IsFalse(header.IsDamaged);
    }

    [TestMethod]
    public void Codestream_TilesAndTileParts()
    {
        var encoder = new JpxEncoder
        {
            Right = 50,
            Bottom = 40,
            Left = 5,
            Top = 7,
            TileWidth = 20,
            TileHeight = 16,
            TileLeft = 2,
            TileTop = 3,
            TileParts = 3,
            Pointers = true,
            Components = [new(8), new(12, true, 2, 1) { Levels = 1 }],
            RegionShift = 14,
        };
        CodestreamHeader header = Read(encoder.Encode(static (_, x, y) => x + y));

        Assert.AreEqual((3, 3), (header.TilesWide, header.TilesHigh));
        Assert.AreEqual(new JpxRectangle(5, 7, 22, 19), header.AreaOf(0));
        Assert.AreEqual(new JpxRectangle(42, 35, 50, 40), header.AreaOf(8));
        Assert.HasCount(9, header.Tiles);
        Assert.HasCount(27, header.TileLengths);
        foreach (JpxTile tile in header.Tiles)
        {
            Assert.HasCount(3, tile.Parts);

            // The lengths of the packets (PLT) add up to the data.
            Assert.AreEqual(tile.Parts.Sum(static part => part.Length), tile.PacketLengths.Sum());
            Assert.AreEqual((2, 1), (header.StyleOf(tile, 0).Levels, header.StyleOf(tile, 1).Levels));
            Assert.AreEqual((8, 12), (header.QuantizationOf(tile, 0)!.Steps[0].Exponent, header.QuantizationOf(tile, 1)!.Steps[0].Exponent));
            Assert.AreEqual(14, header.RegionShiftOf(tile, 1));
        }

        Assert.AreEqual(new JpxComponent(12, true, 2, 1), header.Components[1]);
    }

    [TestMethod]
    public void Codestream_ProgressionChangesAndPrecincts()
    {
        JpxTestVolume[] volumes = [new(0, 0, 1, 2, 1, 1), new(0, 0, 3, 3, 0, 4)];
        foreach (bool inTile in (bool[])[false, true])
        {
            byte[] data = new JpxEncoder { Right = 16, Bottom = 16, Layers = 3, Volumes = [volumes[0]], VolumesInTile = inTile, Precincts = [0x33, 0x54] }
                .Encode(static (_, x, y) => x * y);
            CodestreamHeader header = Read(data);
            JpxProgressionVolume volume = Progression.VolumesOf(header, header.Tiles.Single()).Single();

            Assert.AreEqual(new JpxProgressionVolume(0, 0, 1, 2, 1, JpxProgressionOrder.ResolutionLayerComponentPosition), volume);
            Assert.AreSequenceEqual<byte>([0x33, 0x54, 0x54], header.Parameters.Default!.Style.Precincts);
        }

        // 0 stands for all the components.
        byte[] all = JpxAnnexJ.Codestream;
        byte[] change = JpxEncoder.Segment(0xFF5F, [0, 0, 0, 3, 3, 0, 4]);
        Assert.AreEqual(1, Read([.. all[..45], .. change, .. all[45..]]).Parameters.Volumes.Single().ComponentEnd);
        Assert.AreEqual(4, volumes[1].Order);
    }

    [TestMethod]
    public void Boxes_FileWithPaletteChannelsAndColor()
    {
        byte[] file = JpxEncoder.File(
            JpxAnnexJ.Codestream,
            JpxEncoder.Box("ihdr", [0, 0, 0, 9, 0, 0, 0, 1, 0, 1, 7, 7, 0, 0]),
            JpxEncoder.Box("colr", [3, 0, 0, 1, 2]),
            JpxEncoder.Color(18),
            JpxEncoder.Color(17),
            JpxEncoder.Box("pclr", [0, 2, 2, 7, 0x8B, 10, 0x08, 0x00, 20, 0x07, 0xFF]),
            JpxEncoder.Box("cmap", [0, 0, 1, 1, 0, 0, 0, 0]),
            JpxEncoder.Box("cdef", [0, 2, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 1]));
        var boxes = JpxBoxes.Read(file);

        Assert.IsNotNull(boxes);
        Assert.IsFalse(boxes.IsDamaged);
        Assert.AreSequenceEqual(JpxAnnexJ.Codestream, boxes.Codestream.ToArray());
        Assert.AreEqual(JpxColorSpace.Sycc, boxes.ColorSpace);
        Assert.AreEqual(2, boxes.Palette!.Count);
        Assert.AreSequenceEqual([8, 12], boxes.Palette.Precisions);

        // The second column is signed, so half of its range is added.
        Assert.AreSequenceEqual([10, 0, 20, 0xFFF], boxes.Palette.Values);
        Assert.AreSequenceEqual([new JpxChannel(0, 1), new JpxChannel(0, -1)], boxes.Channels);
        Assert.AreSequenceEqual([new JpxDefinition(0, 1, 0), new JpxDefinition(1, 0, 1)], boxes.Definitions);
    }

    [TestMethod]
    public void Boxes_LongLengthsAndLengthsToTheEnd()
    {
        byte[] profile = [0, 0, 0, 23, .. "colr"u8, 2, 0, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12];
        byte[] header = [0, 0, 0, 1, .. "jp2h"u8, 0, 0, 0, 0, 0, 0, 0, 39, .. profile];
        var boxes = JpxBoxes.Read((byte[])[.. header, 0, 0, 0, 0, .. "jp2c"u8, .. JpxAnnexJ.Codestream]);

        Assert.IsNotNull(boxes);
        Assert.AreEqual(JpxColorSpace.Icc, boxes.ColorSpace);
        Assert.AreEqual("0102030405060708090A0B0C", Convert.ToHexString(boxes.IccProfile.Span));
        Assert.AreSequenceEqual(JpxAnnexJ.Codestream, boxes.Codestream.ToArray());
    }

    [TestMethod]
    public void Codestream_WhatPartOneDoesNotCover_IsRefused()
    {
        byte[] valid = JpxAnnexJ.Codestream;
        const int Capabilities = 6;
        const int TileWidth = 27;
        const int StepY = 44;
        const int Order = 59;
        Assert.AreEqual(0x52, valid[Order - 4]);
        foreach ((int index, byte value) in ((int, byte)[])[
            (Capabilities, 0x80), (TileWidth, 0), (StepY, 0), (Order, 5), (Order + 2, 0), (Order + 3, 2), (Order + 4, 33),
            (Order + 5, 9), (Order + 7, 0x40), (Order + 8, 2)])
        {
            byte[] changed = [.. valid];
            changed[index] = value;
            Assert.IsNull(CodestreamHeader.Read(changed, Work()), $"{index}");
        }

        Assert.IsNull(JpxBoxes.Read("not an image"u8.ToArray()));
        Assert.IsNull(JpxBoxes.Read(default));
    }

    [TestMethod]
    public void Codestream_HugeNumbers_AreNotAllocated()
    {
        // 2^32 - 1 samples in tiles of one sample, and 16384 components whose sizes are missing.
        byte[] tiles = [.. JpxAnnexJ.Codestream];
        tiles.AsSpan(8, 8).Fill(0xFF);
        Assert.IsNull(CodestreamHeader.Read(tiles, Work()));

        byte[] components = [.. JpxAnnexJ.Codestream];
        components[40] = 0x40;
        Assert.IsNull(CodestreamHeader.Read(components, Work()));
    }

    [TestMethod]
    public void Codestream_CutAnywhere_KeepsWhatIsComplete()
    {
        byte[] data = JpxAnnexJ.Codestream;
        for (int length = 0; length < data.Length; length++)
        {
            var header = CodestreamHeader.Read(data.AsMemory(0, length), Work());
            if (length < data.Length - 2)
            {
                Assert.IsTrue(header is null || header.IsDamaged, $"{length}");
            }
        }
    }
}
