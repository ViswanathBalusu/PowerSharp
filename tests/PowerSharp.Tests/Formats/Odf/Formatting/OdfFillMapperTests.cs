// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Formatting;

/// <summary>Solid, picture and background fills (T23.07.01).</summary>
[TestClass]
public sealed class OdfFillMapperTests
{
    private const string Bitmap = "draw:fill=\"bitmap\" draw:fill-image-name=\"b\" ";
    private const string Image = "<draw:fill-image draw:name=\"b\" xlink:href=\"Pictures/1.png\"/>";

    // The picture is 381,000 by 190,500 EMU and the shape 1,440,000 by 720,000.
    private static PictureFill ReadPicture(OdfReadRun run, string properties)
    {
        OdfFormatRun.AddPicture(run);
        return (PictureFill)OdfFormatRun.Read(run, Bitmap + properties, Image).Format.Fill!;
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-160")]
    public void SolidFills_HaveTheirColorAndOpacity()
    {
        using var opaque = new OdfReadRun();
        Assert.AreEqual(new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56))), OdfFormatRun.Read(opaque, "draw:fill=\"solid\" draw:fill-color=\"#123456\"").Format.Fill);
        using var half = new OdfReadRun();
        Assert.AreEqual(
            new SolidFill(ColorSpec.FromSrgb(new Rgb24(0x12, 0x34, 0x56)).WithAlpha(new Ratio(40_000))),
            OdfFormatRun.Read(half, "draw:fill=\"solid\" draw:fill-color=\"#123456\" draw:opacity=\"40%\"").Format.Fill);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-160")]
    public void NoFill_IsDeclared_AndNothingIsNot()
    {
        using var none = new OdfReadRun();
        Assert.IsInstanceOfType<NoFill>(OdfFormatRun.Read(none, "draw:fill=\"none\" draw:fill-color=\"#123456\"").Format.Fill);
        using var nothing = new OdfReadRun();
        Assert.IsNull(OdfFormatRun.Read(nothing, "draw:stroke=\"none\"").Format.Fill);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-160")]
    public void AnUnknownFillKind_IsReported()
    {
        using var run = new OdfReadRun();
        Assert.IsInstanceOfType<SolidFill>(OdfFormatRun.Read(run, "draw:fill=\"plaid\" draw:fill-color=\"#123456\"").Format.Fill);
        Assert.AreEqual(1, run.Count("PS2308"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    public void Stretch_FillsTheShape()
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(new StretchMode(null), ReadPicture(run, "style:repeat=\"stretch\"").Mode);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    [DataRow("")]
    [DataRow("style:repeat=\"repeat\"")]
    public void Repeat_TilesFromTheTopLeft_AndIsTheDefault(string repeat)
    {
        using var run = new OdfReadRun();
        Assert.AreEqual(new TileMode(Length.Zero, Length.Zero, Ratio.One, Ratio.One, TileFlip.None, RectAlignment.TopLeft), ReadPicture(run, repeat).Mode);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    [DataRow("top-left", RectAlignment.TopLeft, 0, 0)]
    [DataRow("top", RectAlignment.Top, 1, 0)]
    [DataRow("top-right", RectAlignment.TopRight, 2, 0)]
    [DataRow("left", RectAlignment.Left, 0, 1)]
    [DataRow("center", RectAlignment.Center, 1, 1)]
    [DataRow("right", RectAlignment.Right, 2, 1)]
    [DataRow("bottom-left", RectAlignment.BottomLeft, 0, 2)]
    [DataRow("bottom", RectAlignment.Bottom, 1, 2)]
    [DataRow("bottom-right", RectAlignment.BottomRight, 2, 2)]
    public void ReferencePoints_AlignTilesAndSinglePictures(string point, RectAlignment expected, int column, int row)
    {
        using var tiled = new OdfReadRun();
        Assert.AreEqual(expected, ((TileMode)ReadPicture(tiled, "style:repeat=\"repeat\" draw:fill-image-ref-point=\"" + point + "\"").Mode!).Alignment);

        // The picture takes 26.4583 % of both sides, so 73.5417 % is left, or 36.7708 % on each side of the center.
        int[] before = [0, 36_771, 73_542];
        int[] after = [73_542, 36_771, 0];
        using var single = new OdfReadRun();
        Assert.AreEqual(
            new StretchMode(new RelativeRect(new Ratio(before[column]), new Ratio(before[row]), new Ratio(after[column]), new Ratio(after[row]))),
            ReadPicture(single, "style:repeat=\"no-repeat\" draw:fill-image-ref-point=\"" + point + "\"").Mode);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    public void ASinglePicture_IsCentered_WithoutAReferencePoint()
    {
        using var run = new OdfReadRun();
        var quarter = new Ratio(25_000);
        Assert.AreEqual(
            new StretchMode(new RelativeRect(quarter, quarter, quarter, quarter)),
            ReadPicture(run, "style:repeat=\"no-repeat\" draw:fill-image-width=\"2cm\" draw:fill-image-height=\"50%\"").Mode);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    public void SizesAndOffsets_ScaleAndMoveTheTiles()
    {
        using var run = new OdfReadRun();

        // 2 cm is 720,000 EMU: 188.976 % of the picture. Half of the shape's height is 360,000: also 188.976 %. The offsets are parts of a tile.
        Assert.AreEqual(
            new TileMode(new Length(180_000), new Length(36_000), new Ratio(188_976), new Ratio(188_976), TileFlip.None, RectAlignment.TopLeft),
            ReadPicture(run, "draw:fill-image-width=\"2cm\" draw:fill-image-height=\"50%\" draw:fill-image-ref-point-x=\"25%\" draw:fill-image-ref-point-y=\"10%\"").Mode);
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    [DataRow("0% horizontal", 0)]
    [DataRow("50% horizontal", 1)]
    [DataRow("25% vertical", 1)]
    public void ShiftedRows_AreReported(string offset, int expected)
    {
        using var run = new OdfReadRun();
        _ = ReadPicture(run, "draw:tile-repeat-offset=\"" + offset + "\"");
        Assert.AreEqual(expected, run.Count("PS2325"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    public void ThePicture_IsTheOneTheResourceNames_WithItsOpacity()
    {
        using var run = new OdfReadRun();
        PictureFill fill = ReadPicture(run, "style:repeat=\"stretch\" draw:opacity=\"30%\"");
        Assert.AreEqual(run.Presentation.Images.Single().Reference, fill.Blip.Image);
        Assert.AreEqual(new AlphaModulateFixedEffect(new Ratio(30_000)), fill.Blip.Effects.Single());
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-166")]
    public void AMissingPicture_IsReportedAndLeavesTheColor()
    {
        using var run = new OdfReadRun();
        Assert.IsInstanceOfType<SolidFill>(OdfFormatRun.Read(run, Bitmap + "draw:fill-color=\"#123456\"", Image).Format.Fill);
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-167")]
    [DataRow("draw")]
    [DataRow("loext")]
    public void TheBackgroundAsFill_IsAFlagOfTheShape(string prefix)
    {
        using var run = new OdfReadRun();
        AutoShape shape = OdfFormatRun.Read(run, "draw:fill=\"none\" " + prefix + ":fill-use-slide-background=\"true\"");
        Assert.IsTrue(shape.UseBackgroundFill);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-160")]
    [DataRow("#112233", false)]
    [DataRow("#445566", true)]
    public void APlaceholder_DeclaresOnlyWhatDiffersFromItsMaster(string color, bool expected)
    {
        using var run = new OdfReadRun();
        string frame = "<draw:frame presentation:class=\"title\" presentation:style-name=\"pr1\" svg:width=\"4cm\" svg:height=\"2cm\"><draw:text-box><text:p>x</text:p></draw:text-box></draw:frame>";
        string own = "<style:style style:name=\"pr1\" style:family=\"presentation\" style:parent-style-name=\"Default-title\"><style:graphic-properties draw:fill-color=\"" + color + "\"/></style:style>";
        string master = "<style:style style:name=\"Default-title\" style:family=\"presentation\"><style:graphic-properties draw:fill=\"solid\" draw:fill-color=\"#112233\" draw:textarea-vertical-align=\"middle\"/></style:style>";
        var shape = (AutoShape)run.ReadShapes(frame, own, master).Shapes.Shapes[0];
        Assert.AreEqual(expected, shape.Format.Fill is SolidFill);
        Assert.IsNull(shape.Format.Line);
        Assert.IsNull(shape.TextBody!.Properties.Anchor);
    }
}
