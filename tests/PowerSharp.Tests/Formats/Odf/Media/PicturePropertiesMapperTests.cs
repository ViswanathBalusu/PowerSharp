// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Media;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;

namespace PowerSharp.Tests.Formats.Odf.Media;

[TestClass]
public sealed class PicturePropertiesMapperTests
{
    private const string Image = "<draw:image xlink:href=\"Pictures/a.png\"/>";

    private static PictureFrame Read(OdfPackageRun run, string properties, string attributes = "")
    {
        return (PictureFrame)run.Shape(
            OdfPackageRun.Frame(Image, "draw:style-name=\"gr1\" " + attributes),
            "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties " + properties + "/></style:style>");
    }

    private static OdfPackageRun Open(byte[]? png = null)
    {
        return OdfPackageRun.Open(("Pictures/a.png", png ?? TestPng.Create(40, 20), "image/png"));
    }

    // A PNG with the pHYs chunk of a resolution, put in front of the image data.
    private static byte[] WithDpi(byte[] png, int dpi)
    {
        const int AfterHeader = 33;
        byte[] chunk = new byte[21];
        chunk[3] = 9;
        "pHYs"u8.CopyTo(chunk.AsSpan(4));
        int perMeter = (int)Math.Round(dpi / 0.0254);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(8), perMeter);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(chunk.AsSpan(12), perMeter);
        chunk[16] = 1;
        uint crc = uint.MaxValue;
        foreach (byte value in chunk.AsSpan(4, 13))
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(17), ~crc);
        return [.. png[..AfterHeader], .. chunk, .. png[AfterHeader..]];
    }

    // 40 by 20 pixels are 30 by 15 points at 96 dpi and 15 by 7.5 points at 192 dpi.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-252")]
    [DataRow(0, "rect(1.5pt, 6pt, 3pt, 3pt)", 10_000, 10_000, 20_000, 20_000, DisplayName = "96 dpi without a resolution")]
    [DataRow(192, "rect(1.5pt 6pt 3pt 3pt)", 20_000, 20_000, 40_000, 40_000, DisplayName = "192 dpi, blanks")]
    [DataRow(0, "rect(auto, -3pt, 0cm, auto)", 0, 0, -10_000, 0, DisplayName = "auto and negative")]
    public void Clip_IsMeasuredAgainstTheNaturalSize(int dpi, string clip, int left, int top, int right, int bottom)
    {
        byte[] png = TestPng.Create(40, 20);
        using OdfPackageRun run = Open(dpi == 0 ? png : WithDpi(png, dpi));
        RelativeRect crop = Read(run, "fo:clip=\"" + clip + "\"").Fill.SourceRect!.Value;

        // The resolution in the file is a whole number of pixels per meter, which is off by up to 1 in 7559.
        Assert.AreEqual(left, crop.Left.Units, 5);
        Assert.AreEqual(top, crop.Top.Units, 5);
        Assert.AreEqual(right, crop.Right.Units, 5);
        Assert.AreEqual(bottom, crop.Bottom.Units, 5);
        Assert.AreEqual(string.Empty, string.Join(' ', run.Read.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-252")]
    [DataRow("rect(0cm, 0cm, 0cm, 0cm)", false)]
    [DataRow("auto", false)]
    [DataRow("rect(0cm, 30pt, 0cm, 0cm)", false, DisplayName = "nothing left")]
    [DataRow("rect(1cm, 2cm)", true)]
    [DataRow("rect(", true)]
    [DataRow("rect(1cm, 1cm, 1cm, x)", true)]
    public void Clip_ThatCutsNothingOrIsInvalid_IsNoCrop(string clip, bool invalid)
    {
        using OdfPackageRun run = Open();
        Assert.IsNull(Read(run, "fo:clip=\"" + clip + "\"").Fill.SourceRect);
        Assert.HasCount(invalid ? 1 : 0, run.Read.ShapeCodes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-252")]
    public void ColorSettings_AreEffects()
    {
        using OdfPackageRun run = Open();
        AssertEffects(run, "draw:luminance=\"20%\" draw:contrast=\"-10%\"", new LuminanceEffect(new Ratio(20_000), new Ratio(-10_000)));
        AssertEffects(run, "draw:color-mode=\"greyscale\" draw:image-opacity=\"60%\"", new GrayscaleEffect(), new AlphaModulateFixedEffect(new Ratio(60_000)));
        AssertEffects(run, "draw:color-mode=\"mono\"", new BiLevelEffect(new Ratio(50_000)));
        AssertEffects(run, "draw:color-mode=\"watermark\"", new LuminanceEffect(new Ratio(70_000), new Ratio(-70_000)));
        AssertEffects(run, "draw:color-mode=\"watermark\" draw:luminance=\"50%\" draw:contrast=\"-50%\"", new LuminanceEffect(new Ratio(100_000), new Ratio(-100_000)));
        AssertEffects(run, "draw:color-mode=\"standard\" draw:luminance=\"0%\" draw:contrast=\"0%\" draw:gamma=\"100%\" draw:red=\"0%\" draw:image-opacity=\"100%\" style:mirror=\"none\"");
    }

    private static void AssertEffects(OdfPackageRun shared, string properties, params ImageEffect[] expected)
    {
        _ = shared;
        using OdfPackageRun run = Open();
        CollectionAssert.AreEqual(expected, Read(run, properties).Fill.Blip.Effects.ToArray(), properties);
        Assert.AreEqual(string.Empty, string.Join(' ', run.Read.ShapeCodes), properties);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-252")]
    [DataRow("horizontal", true, null)]
    [DataRow("vertical", null, true)]
    [DataRow("vertical horizontal-on-odd", true, true)]
    public void Mirror_IsAFlip(string mirror, bool? horizontal, bool? vertical)
    {
        using OdfPackageRun run = Open();
        PictureFrame picture = Read(run, "style:mirror=\"" + mirror + "\"");
        Assert.AreEqual(horizontal, picture.DeclaredTransform!.FlipHorizontal);
        Assert.AreEqual(vertical, picture.DeclaredTransform.FlipVertical);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-252")]
    public void GammaChannelsAndInversion_AreKeptAndReported()
    {
        using OdfPackageRun run = Open();
        PictureFrame picture = Read(run, "draw:gamma=\"150%\" draw:red=\"10%\" draw:green=\"0%\" draw:color-inversion=\"true\"");
        string kept = picture.Preserved.Single(static p => p.LocalName == "graphic-properties").Text!;
        Assert.Contains("gamma=\"150%\"", kept);
        Assert.Contains("red=\"10%\"", kept);
        Assert.Contains("color-inversion=\"true\"", kept);
        Assert.DoesNotContain("green", kept);
        Assert.IsEmpty(picture.Fill.Blip.Effects);
        Assert.AreEqual(1, run.Read.Count("PS2325"));
    }
}
