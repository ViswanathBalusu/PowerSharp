// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Pictures;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;
using F = PowerSharp.Tests.Formats.Ppt.Drawing.DrawingFixture;

namespace PowerSharp.Tests.Formats.Ppt.Pictures;

/// <summary>The crop and the colors of a picture (T22.11.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class BlipPropertiesMapperTests
{
    [TestMethod]
    [Requirement("FR-PPT-178")]
    public void Crop_IsTheSourceRectangle()
    {
        PictureFill picture = Map((0x0100, 0x4000), (0x0101, 0x8000), (0x0102, 0x2000), (0x0103, -0x4000));

        Assert.AreEqual(new RelativeRect(new Ratio(12500), new Ratio(25000), new Ratio(-25000), new Ratio(50000)), picture.SourceRect);
        Assert.AreEqual(new StretchMode(null), picture.Mode);
        Assert.IsNull(Map().SourceRect);
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    [DataRow(0x4000, 0x10000, 50000, 0)]
    [DataRow(-0x8000, 0x10000, -100000, 0)]
    [DataRow(0, 0x8000, 0, -50000)]
    [DataRow(0, 0x20000, 0, 50000)]
    [DataRow(0x7FFFFFFF, 0, 100000, -100000)]
    public void BrightnessAndContrast_AreALuminance(int brightness, int contrast, int bright, int contrasted)
    {
        Assert.AreEqual(new LuminanceEffect(new Ratio(bright), new Ratio(contrasted)), Map((0x0109, brightness), (0x0108, contrast)).Blip.Effects.Single());
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    public void GrayBiLevelAndTransparentColor_AreEffects()
    {
        Assert.IsInstanceOfType<GrayscaleEffect>(Map((0x013F, 0x00040004)).Blip.Effects.Single());
        Assert.AreEqual(new BiLevelEffect(new Ratio(50000)), Map((0x013F, 0x00020002)).Blip.Effects.Single());
        var red = ColorSpec.FromSrgb(255, 0, 0);
        Assert.AreEqual(new ColorChangeEffect(red, red.AddTransform(ColorTransform.Alpha(Ratio.Zero))), Map((0x0107, 0xFF)).Blip.Effects.Single());
        Assert.IsEmpty(Map((0x0107, -1), (0x0108, 0x10000), (0x013F, 0x00060000)).Blip.Effects);
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    public void ContrastCurve_IsMonotonicAndInvertible()
    {
        int last = int.MinValue;
        for (int value = 0; value <= 0x200000; value += 0x1000)
        {
            int units = ContrastCurve.ToModel(value).Units;
            Assert.IsGreaterThan(last, units);
            last = units;
            Assert.IsLessThanOrEqualTo(Math.Max(1, value / 1500), Math.Abs(ContrastCurve.FromModel(new Ratio(units)) - value));
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    [DataRow(-100, 0)]
    [DataRow(-90, 6554)]
    [DataRow(-80, 13107)]
    [DataRow(-70, 19661)]
    [DataRow(-60, 26214)]
    [DataRow(-50, 32768)]
    [DataRow(-40, 39322)]
    [DataRow(-30, 45875)]
    [DataRow(-20, 52429)]
    [DataRow(-10, 58982)]
    [DataRow(0, 65536)]
    [DataRow(10, 72818)]
    [DataRow(20, 81920)]
    [DataRow(30, 93623)]
    [DataRow(40, 109227)]
    [DataRow(50, 131072)]
    [DataRow(60, 163840)]
    [DataRow(70, 218453)]
    [DataRow(80, 327680)]
    [DataRow(90, 655360)]
    [DataRow(100, 0x7FFFFFFF)]
    public void ContrastPoints_AreTheOnesOfPowerPoint(int percent, int stored)
    {
        // The values that PowerPoint writes into a .ppt file for the contrast of a picture; one unit of rounding is allowed.
        Assert.AreEqual(percent * 1000, ContrastCurve.ToModel(stored).Units, 1);
        Assert.IsLessThanOrEqualTo(1, Math.Abs(ContrastCurve.FromModel(new Ratio(percent * 1000)) - (long)stored));
    }

    [TestMethod]
    [Requirement("FR-PPT-178")]
    public void Recolor_IsADuotoneOrAReplacement_AndTheAtomStays()
    {
        byte[] two = Recolor(0x01, (4, 0), (0xFFFF, 0x1234));
        Assert.AreEqual(new DuotoneEffect(ColorSpec.FromScheme(SchemeColor.Accent1), ColorSpec.FromSrgb(0x12, 0, 0)), BlipPropertiesMapper.MapRecolor(two, None()));
        Assert.AreEqual(new ColorReplaceEffect(ColorSpec.FromScheme(SchemeColor.Accent1)), BlipPropertiesMapper.MapRecolor(Recolor(0x01, (4, 0)), None()));
        Assert.IsNull(BlipPropertiesMapper.MapRecolor(Recolor(0x00, (4, 0)), None()));
        Assert.IsNull(BlipPropertiesMapper.MapRecolor([1, 0, 9], None()));

        byte[] atom = PptRecords.Atom(0x0FE7, two);
        var fixture = F.Load(F.ShapeRecord(75, 2049, F.HaveTypeFlag, [(0x0104, 1)], F.ClientData(atom)));
        Assert.IsInstanceOfType<DuotoneEffect>(((PictureFrame)fixture.Shapes[0]).Fill.Blip.Effects.Single());
        CollectionAssert.AreEqual(atom, fixture.Shapes[0].Preserved.Single().Data.ToArray());
    }

    // The atom of [MS-PPT] 2.7.9: flags, the numbers of colors and fills, a color, and entries of 44 bytes with the target behind the flags.
    private static byte[] Recolor(ushort flags, params (ushort Index, ushort Red)[] entries)
    {
        byte[] body = new byte[12 + (44 * entries.Length)];
        BinaryPrimitives.WriteUInt16LittleEndian(body, flags);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), (ushort)entries.Length);
        for (int i = 0; i < entries.Length; i++)
        {
            Span<byte> entry = body.AsSpan(12 + (44 * i));
            entry[0] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(entry[2..], entries[i].Red);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[8..], entries[i].Index);
        }

        return body;
    }

    private static OfficeArtProperties None()
    {
        return F.Format(75, false).Properties;
    }

    private static PictureFill Map(params (ushort Id, object Value)[] properties)
    {
        return BlipPropertiesMapper.Map(F.Format(75, false, properties));
    }
}
