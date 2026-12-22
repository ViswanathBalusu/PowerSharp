// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics.Debug;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Metafiles.Emf;

/// <summary>Tests of the EMF record reader, the header, the device context and the object table (T14.05.01, spec 14 section 6.7.1).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-390")]
[Requirement("FR-IMG-391")]
[Requirement("FR-IMG-392")]
[Requirement("FR-IMG-393")]
[Requirement("FR-IMG-407")]
public sealed class EmfReaderTests
{
    private const int Red = 0x0000FF;
    private const int Green = 0x00FF00;
    private const int Blue = 0xFF0000;

    [TestMethod]
    public void Frame_BecomesPointsAndPlacesDevicePixels()
    {
        // Frame 25.4 mm x 50.8 mm = 72 pt x 144 pt; a pixel is 0.254 mm = 0.72 pt.
        byte[] data = new EmfBuilder { Frame = [0, 0, 2540, 5080] }.NoPen().Brush(1, Red).Rectangle(10, 20, 50, 60).ToArray();
        using var image = new MetafileSampler(data);

        Assert.AreEqual(72f, image.Image.Size.Width, 0.001f);
        Assert.AreEqual(144f, image.Image.Size.Height, 0.001f);
        string text = DisplayListTextWriter.ToText(image.Image.Content);
        StringAssert.Contains(text, "[0.72 0 0 0.72 0 0]");
        StringAssert.Contains(text, "Solid rgba(1 0 0 1)");
        Assert.AreEqual("FF0000", image.At(30, 40));
        Assert.AreEqual("FFFFFF", image.At(5, 40));
    }

    [TestMethod]
    public void Frame_OriginMovesThePicture()
    {
        byte[] data = new EmfBuilder { Frame = [254, 508, 2794, 3048] }.NoPen().Brush(1, Red).Rectangle(10, 20, 50, 60).ToArray();
        using var image = new MetafileSampler(data);

        // The corner of the frame is the pixel (10, 20).
        Assert.AreEqual("FF0000", image.At(1, 1));
        Assert.AreEqual("FF0000", image.At(39, 39));
        Assert.AreEqual("FFFFFF", image.At(41, 20));
    }

    [TestMethod]
    public void RecordSize_ThatIsNotAMultipleOf4_IsSkippedWithADiagnostic()
    {
        byte[] odd = EmfBuilder.Bytes(43, 26, 0, 0, 100, 100, 0);
        byte[] data = new EmfBuilder().NoPen().Brush(1, Red).Raw(odd).Rectangle(10, 10, 20, 20).ToArray();
        using var image = new MetafileSampler(data);

        CollectionAssert.Contains(image.Codes, "PS1408");
        Assert.AreEqual("FFFFFF", image.At(50, 50));
        Assert.AreEqual("FF0000", image.At(15, 15));
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(0)]
    [DataRow(1 << 30)]
    public void RecordSize_ThatLeavesTheData_EndsPlaybackWithWhatWasDrawn(int size)
    {
        byte[] data = new EmfBuilder().NoPen().Brush(1, Red).Rectangle(10, 10, 20, 20).Raw(EmfBuilder.Bytes(43, size, 0, 0, 100, 100)).ToArray();
        using var image = new MetafileSampler(data);

        CollectionAssert.Contains(image.Codes, "PS1408");
        Assert.AreEqual("FF0000", image.At(15, 15));
        Assert.AreEqual("FFFFFF", image.At(50, 50));
    }

    [TestMethod]
    public void MissingEndRecord_StillDraws()
    {
        using var image = new MetafileSampler(new EmfBuilder().NoPen().Brush(1, Red).Rectangle(10, 10, 20, 20).ToArray(withEnd: false));
        Assert.AreEqual("FF0000", image.At(15, 15));
    }

    [TestMethod]
    public void TruncatedHeader_IsRefused()
    {
        byte[] data = new EmfBuilder().ToArray()[..60];
        Assert.ThrowsExactly<ImageDecodeException>(() => new MetafileSampler(data));
    }

    [TestMethod]
    public void EveryTruncation_EndsOrIsRefused()
    {
        byte[] data = new EmfBuilder().NoPen().Brush(1, Red).Font(2, -20, "Arial").Text(5, 5, "ab", dx: [10, 10]).Rectangle(10, 10, 20, 20).ToArray();
        for (int length = 0; length < data.Length; length++)
        {
            try
            {
                using var image = new MetafileSampler(data[..length]);
            }
            catch (ImageDecodeException)
            {
                // A header without its fields.
            }
        }
    }

    [TestMethod]
    public void SaveAndRestore_RelativeAndAbsolute()
    {
        // Levels: 1 red, 2 green, 3 blue. Restoring -1 gives blue, then level 1 gives red.
        EmfBuilder builder = new EmfBuilder().NoPen()
            .Brush(1, Red).Record(33).Brush(2, Green).Record(33).Brush(3, Blue).Record(33).Brush(4, 0);
        byte[] data = builder.Rectangle(0, 0, 10, 10).Record(34, -1).Rectangle(10, 0, 20, 10).Record(34, 1).Rectangle(20, 0, 30, 10).ToArray();
        using var image = new MetafileSampler(data);

        Assert.AreEqual("000000", image.At(5, 5));
        Assert.AreEqual("0000FF", image.At(15, 5));
        Assert.AreEqual("FF0000", image.At(25, 5));
    }

    [TestMethod]
    public void Restore_WithoutSave_ChangesNothing()
    {
        using var image = new MetafileSampler(new EmfBuilder().NoPen().Brush(1, Red).Record(34, -1).Record(34, 5).Rectangle(0, 0, 10, 10).ToArray());
        Assert.AreEqual("FF0000", image.At(5, 5));
    }

    [TestMethod]
    [DataRow(0x80000000u, "FFFFFF")]
    [DataRow(0x80000001u, "C0C0C0")]
    [DataRow(0x80000002u, "808080")]
    [DataRow(0x80000003u, "404040")]
    [DataRow(0x80000004u, "000000")]
    [Requirement("FR-IMG-393")]
    public void StockBrushes(uint handle, string expected)
    {
        byte[] data = new EmfBuilder().NoPen().Brush(1, Red).Rectangle(0, 0, 50, 50).Select(handle).Rectangle(0, 0, 50, 50).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual(expected, image.At(25, 25));
    }

    [TestMethod]
    public void SelectionOfAnEmptyEntry_KeepsTheObject_AndDeletionRestoresTheDefault()
    {
        byte[] data = new EmfBuilder().NoPen().Brush(1, Red).Select(9).Rectangle(0, 0, 40, 10).Record(40, 1).Select(1).Rectangle(20, 0, 30, 10).ToArray();
        using var image = new MetafileSampler(data);
        Assert.AreEqual("FF0000", image.At(5, 5));

        // [MS-EMF] section 2.3.8.3: the default object takes the place of a selected one that is deleted; that brush is white.
        Assert.AreEqual("FFFFFF", image.At(25, 5));
    }

    [TestMethod]
    public void HandleBeyondTheHeader_IsNotCreated()
    {
        using var image = new MetafileSampler(new EmfBuilder { Handles = 3 }.NoPen().Brush(1, Red).Brush(3, Green).Rectangle(0, 0, 10, 10).ToArray());
        Assert.AreEqual("FF0000", image.At(5, 5));
        CollectionAssert.Contains(image.Codes, "PS1408");
    }

    [TestMethod]
    [Requirement("FR-IMG-394")]
    public void RecordLimit_StopsOrFails()
    {
        var builder = new EmfBuilder();
        for (int i = 0; i < 20; i++)
        {
            _ = builder.Record(23, 0, 0);
        }

        byte[] data = builder.NoPen().Brush(1, Red).Rectangle(0, 0, 10, 10).ToArray();
        ImageLimits limits = ImageLimits.Default with { MaxMetafileRecords = 10 };
        using var clamped = new MetafileSampler(data, limits: limits);
        Assert.AreEqual("FFFFFF", clamped.At(5, 5));
        CollectionAssert.Contains(clamped.Codes, "PS1416");
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => new MetafileSampler(data, limits: limits with { Action = LimitAction.Fail }));
    }

    [TestMethod]
    public void RecordsWithoutEffect_AreIgnored_AndFloodFillIsReported()
    {
        // SETICMMODE 98, SETCOLORSPACE 100, GLSRECORD 102, SETLAYOUT with the normal value 115, and then EXTFLOODFILL 53.
        using var quiet = new MetafileSampler(new EmfBuilder().Record(98, 1).Record(100, 1).Record(102, 0).Record(115, 0).ToArray());
        Assert.IsEmpty(quiet.Codes);

        using var flood = new MetafileSampler(new EmfBuilder().Record(53, 1, 1, 0, 0).Record(53, 2, 2, 0, 0).ToArray());
        Assert.AreEqual("PS1409", string.Join(" ", flood.Codes));
        StringAssert.Contains(flood.Sink.Diagnostics[0].Message, "flood fill");
    }
}
