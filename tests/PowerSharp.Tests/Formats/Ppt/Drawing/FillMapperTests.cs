// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Pictures;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Drawing;

/// <summary>Fills (T22.09.02). Colors are red (fore) and blue (back); every expected value was compared with the PPTX file that PowerPoint made of the same properties.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FillMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void Solid_HasColorAndOpacity()
    {
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), Map((0x0181, 0xFF)));
        Assert.AreEqual(
            Fill.Solid(ColorSpec.FromSrgb(255, 0, 0).AddTransform(PowerSharp.Primitives.Colors.ColorTransform.Alpha(new Ratio(50000)))),
            Map((0x0181, 0xFF), (0x0182, 0x8000)));
        Assert.AreEqual(Fill.None, Map((0x0181, 0xFF), (0x01BF, 0x00100000)));
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    [DataRow(0, 0, "0 back, 100000 fore")]
    [DataRow(100, 0, "0 fore, 100000 back")]
    [DataRow(-100, 0, "0 fore, 100000 back")]
    [DataRow(50, 0, "0 fore, 50000 back, 100000 fore")]
    [DataRow(-50, 0, "0 back, 50000 fore, 100000 back")]
    [DataRow(25, 0, "0 fore, 25000 back, 100000 fore")]
    [DataRow(-25, 0, "0 back, 75000 fore, 100000 back")]
    [DataRow(50, -135, "0 back, 50000 fore, 100000 back")]
    [DataRow(100, -135, "0 fore, 100000 back")]
    public void Focus_PlacesTheColors(int focus, int angle, string expected)
    {
        // An angle that is folded into the half turn swaps the halves around a focus inside the shape.
        var fill = (GradientFill)Map((0x0180, 4), (0x0181, 0xFF), (0x0183, 0xFF0000), (0x018B, angle * 65536), (0x018C, focus))!;

        Assert.AreEqual(expected, Describe(fill));
        Assert.AreEqual(false, fill.RotateWithShape);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    [DataRow(0, 90)]
    [DataRow(-45, 315)]
    [DataRow(-90, 0)]
    [DataRow(-135, 45)]
    [DataRow(90, 0)]
    [DataRow(45, 45)]
    public void LinearAngle_CountsFromTheVertical_FoldedIntoAHalfTurn(int stored, int degrees)
    {
        var fill = (GradientFill)Map((0x0180, 4), (0x018B, stored * 65536))!;

        Assert.AreEqual(new LinearShading(new Angle(degrees * 60000), null), fill.Shading);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void ScaledShade_AndPaths()
    {
        Assert.AreEqual(new LinearShading(new Angle(5400000), true), ((GradientFill)Map((0x0180, 7))!).Shading);

        // fillToLeft, Top, Right and Bottom at 25, 50, 75 and 100 percent; right and bottom count from the other side in the model.
        (ushort, object)[] rectangle = [(0x018D, 0x4000), (0x018E, 0x8000), (0x018F, 0xC000), (0x0190, 0x10000)];
        var focus = new RelativeRect(new Ratio(25000), new Ratio(50000), new Ratio(25000), Ratio.Zero);
        Assert.AreEqual(new PathShading(PathShadeKind.Rectangle, focus), ((GradientFill)Map([(0x0180, 5), .. rectangle])!).Shading);
        Assert.AreEqual(new PathShading(PathShadeKind.Shape, focus), ((GradientFill)Map([(0x0180, 6), .. rectangle])!).Shading);
        Assert.AreEqual(new PathShading(PathShadeKind.Rectangle, focus), ((GradientFill)Map([(0x0180, 8), .. rectangle])!).Shading);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void ShadeColors_AreTheStops()
    {
        // MSOSHADECOLOR: a color and a position in 16.16; positions that go back are held.
        byte[] colors = F.Array16(4, 8, F.Numbers(0xFF, 0, 0xFF00, 0x8000, 0x08000004, 0x4000, 0xFF0000, 0x10000));
        var fill = (GradientFill)Map((0x0180, 4), (0x0197, colors))!;

        // The focus 0 lets the colors run from the last to the first.
        Assert.AreEqual("0 50000 50000 100000", string.Join(' ', fill.Stops.Select(static s => s.Position.Units)));
        Assert.AreEqual(ColorSpec.FromScheme(SchemeColor.Accent1), fill.Stops[1].Color);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void RotationWithTheShape_IsAFlag()
    {
        Assert.AreEqual(true, ((GradientFill)Map((0x0180, 4), (0x01BF, 0x00200020))!).RotateWithShape);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void BackgroundFill_ShowsTheSlide()
    {
        MappedFill fill = FillMapper.Map(F.Format(1, false, (0x0180, 9)));

        Assert.IsTrue(fill.UsesBackground);
        Assert.IsNull(fill.Fill);
        Assert.IsTrue(F.Auto(1, (0x0180, 9)).UseBackgroundFill);
    }

    [TestMethod]
    [Requirement("FR-PPT-141")]
    public void TextureAndPicture_DifferInTheMode()
    {
        var tile = (PictureFill)WithStore([PngEntry(PatternPicture(0))], (0x0180, 2), (0x4186, 1), (0x0182, 0x8000));
        var stretch = (PictureFill)WithStore([PngEntry(PatternPicture(0))], (0x0180, 3), (0x4186, 1));

        Assert.AreEqual(TileMode.Default, tile.Mode);
        Assert.AreEqual(new AlphaModulateFixedEffect(new Ratio(50000)), tile.Blip.Effects.Single());
        Assert.AreEqual(new StretchMode(null), stretch.Mode);
        Assert.IsNotNull(stretch.Blip.Image);
        Assert.IsEmpty(stretch.Blip.Effects);
    }

    [TestMethod]
    [Requirement("SR-PPT-051")]
    public void PatternBitmaps_GiveThe48Presets()
    {
        Assert.HasCount(48, PatternMaskTable.Patterns);
        Assert.HasCount(48, PatternMaskTable.Patterns.Distinct());
        byte[][] entries = [.. PatternMaskTable.Patterns.Select(static p => PngEntry(PatternPicture(PatternMasks.Get(p).Foreground)))];
        for (int i = 0; i < 48; i++)
        {
            var fill = (PatternFill)WithStore(entries, (0x0180, 1), (0x0181, 0xFF), (0x0183, 0xFF0000), (0x4186, i + 1));
            Assert.AreEqual(new PatternFill(PatternMaskTable.Patterns[i], ColorSpec.FromSrgb(255, 0, 0), ColorSpec.FromSrgb(0, 0, 255)), fill);
        }
    }

    // The writer has bitmaps for the presets of PowerPoint 2007 too, which are not in the list of PowerPoint. Cross has the cells of LargeGrid.
    [TestMethod]
    [Requirement("SR-PPT-051")]
    [DataRow(PresetPattern.Horizontal, PresetPattern.Horizontal)]
    [DataRow(PresetPattern.Vertical, PresetPattern.Vertical)]
    [DataRow(PresetPattern.DownwardDiagonal, PresetPattern.DownwardDiagonal)]
    [DataRow(PresetPattern.UpwardDiagonal, PresetPattern.UpwardDiagonal)]
    [DataRow(PresetPattern.DiagonalCross, PresetPattern.DiagonalCross)]
    [DataRow(PresetPattern.Cross, PresetPattern.LargeGrid)]
    public void PatternThatPowerPointDoesNotWrite_IsReadByItsCells(PresetPattern written, PresetPattern expected)
    {
        var fill = (PatternFill)WithStore([PngEntry(PatternPicture(PatternMasks.Get(written).Foreground))], (0x0180, 1), (0x0181, 0xFF), (0x0183, 0xFF0000), (0x4186, 1));
        Assert.AreEqual(expected, fill.Pattern);
    }

    [TestMethod]
    [Requirement("SR-PPT-051")]
    public void PatternOfNoPreset_IsATexture()
    {
        var fill = (PictureFill)WithStore([PngEntry(PatternPicture(0xF0000000_00000001))], (0x0180, 1), (0x4186, 1));

        Assert.AreEqual(TileMode.Default, fill.Mode);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromSrgb(255, 0, 0)), Map((0x0180, 1), (0x0181, 0xFF)));
    }

    [TestMethod]
    [Requirement("FR-PPT-140")]
    public void Placeholder_DeclaresItsOwnFillOnly()
    {
        Assert.IsNull(FillMapper.Map(F.Format(1, true)).Fill);
        Assert.IsNull(FillMapper.Map(F.Format(1, true, (0x0181, 0xFF))).Fill);
        Assert.IsNull(FillMapper.Map(F.Format(1, true, (0x01BF, 0x00100010))).Fill);
        Assert.IsNotNull(FillMapper.Map(F.Format(1, true, (0x0181, 0xFF), (0x01BF, 0x00100010))).Fill);
        Assert.AreEqual(Fill.None, FillMapper.Map(F.Format(1, true, (0x01BF, 0x00100000))).Fill);
    }

    private static string Describe(GradientFill fill)
    {
        return string.Join(", ", fill.Stops.Select(static s => FormattableString.Invariant($"{s.Position.Units} {(s.Color.Equals(ColorSpec.FromSrgb(255, 0, 0)) ? "fore" : s.Color.Equals(ColorSpec.FromSrgb(0, 0, 255)) ? "back" : "?")}")));
    }

    private static Fill? Map(params (ushort Id, object Value)[] properties)
    {
        return FillMapper.Map(F.Format(1, false, properties)).Fill;
    }

    private static Fill WithStore(byte[][] entries, params (ushort Id, object Value)[] properties)
    {
        byte[] store = PptRecords.Container(0xF001, (ushort)entries.Length, entries);
        var fixture = F.LoadWith(PptRecords.Join(F.DrawingGroupAtom(), store), F.Drawing([F.Shape(1, properties)]));
        return ((AutoShape)fixture.Shapes[0]).Format.Fill!;
    }

    private static byte[] PngEntry(byte[] png)
    {
        return BlipRecords.Entry(6, BlipRecords.Bitmap(0xF01E, 0x6E0, png));
    }

    private static byte[] PatternPicture(ulong mask)
    {
        return BlipRecords.PatternPng(mask);
    }
}
