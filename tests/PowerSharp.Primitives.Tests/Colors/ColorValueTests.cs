// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Primitives.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class ColorValueTests
{
    [TestMethod]
    [Requirement("FR-CORE-142")]
    public void ColorValueTypes_AreValueTypes()
    {
        Assert.IsTrue(typeof(Rgb24).IsValueType);
        Assert.IsTrue(typeof(Rgba32).IsValueType);
        Assert.IsTrue(typeof(ColorF).IsValueType);
        Assert.IsTrue(typeof(ScRgbValue).IsValueType);
        Assert.IsTrue(typeof(HslValue).IsValueType);
    }

    [TestMethod]
    [Requirement("FR-CORE-142")]
    public void ValueRecords_SameComponents_AreEqual()
    {
        Assert.AreEqual(new Rgb24(1, 2, 3), new Rgb24(1, 2, 3));
        Assert.AreNotEqual(new Rgb24(1, 2, 3), new Rgb24(1, 2, 4));
        Assert.AreEqual(new Rgba32(1, 2, 3, 4), new Rgba32(1, 2, 3, 4));
        Assert.AreNotEqual(new Rgba32(1, 2, 3, 4), new Rgba32(1, 2, 3, 5));
        Assert.AreEqual(new ColorF(0.25f, 0.5f, 0.75f, 1f), new ColorF(0.25f, 0.5f, 0.75f, 1f));
        Assert.AreNotEqual(new ColorF(0.25f, 0.5f, 0.75f, 1f), new ColorF(0.25f, 0.5f, 0.75f, 0.5f));
        Assert.AreEqual(new ScRgbValue(Ratio.One, Ratio.Zero, Ratio.One), new ScRgbValue(Ratio.One, Ratio.Zero, Ratio.One));
        Assert.AreEqual(new HslValue(Angle.Quarter, Ratio.One, Ratio.Zero), new HslValue(Angle.Quarter, Ratio.One, Ratio.Zero));
        Assert.AreNotEqual(new HslValue(Angle.Quarter, Ratio.One, Ratio.Zero), new HslValue(Angle.Half, Ratio.One, Ratio.Zero));
    }

    [TestMethod]
    [Requirement("FR-CORE-142")]
    public void Defaults_AreBlackAndTransparentZero()
    {
        Assert.AreEqual(new Rgb24(0, 0, 0), default(Rgb24));
        Assert.AreEqual(new Rgba32(0, 0, 0, 0), default(Rgba32));
        Assert.AreEqual(new ColorF(0, 0, 0, 0), default(ColorF));
        Assert.AreEqual(Ratio.Zero, default(ScRgbValue).R);
        Assert.AreEqual(Angle.Zero, default(HslValue).Hue);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    [DataRow("4472C4", 0x44, 0x72, 0xC4)]
    [DataRow("4472c4", 0x44, 0x72, 0xC4)]
    [DataRow("000000", 0, 0, 0)]
    [DataRow("ffFFff", 255, 255, 255)]
    [DataRow("09afAF", 0x09, 0xAF, 0xAF)]
    public void TryParseHex_SixDigits_ReturnsTheColor(string text, int r, int g, int b)
    {
        Assert.IsTrue(Rgb24.TryParseHex(text.AsSpan(), out Rgb24 value));
        Assert.AreEqual(new Rgb24((byte)r, (byte)g, (byte)b), value);
    }

    [TestMethod]
    [Requirement("FR-CORE-133")]
    [DataRow("")]
    [DataRow("fff")]
    [DataRow("12345")]
    [DataRow("1234567")]
    [DataRow("12345G")]
    [DataRow("#12345")]
    [DataRow("12 456")]
    [DataRow("１２３４５６")]
    [DataRow("-12345")]
    public void TryParseHex_OtherText_ReturnsFalseAndDefault(string text)
    {
        Assert.IsFalse(Rgb24.TryParseHex(text.AsSpan(), out Rgb24 value));
        Assert.AreEqual(default, value);
    }

    [TestMethod]
    [Requirement("SR-CORE-001")]
    public void ToHex_AnyColor_IsSixUppercaseDigits()
    {
        Assert.AreEqual("4472C4", new Rgb24(0x44, 0x72, 0xC4).ToHex());
        Assert.AreEqual("000000", default(Rgb24).ToHex());
        Assert.AreEqual("FFFFFF", new Rgb24(255, 255, 255).ToHex());
        Assert.AreEqual("0A0B0C", new Rgb24(10, 11, 12).ToHex());
    }

    [TestMethod]
    [Requirement("SR-CORE-001")]
    public void ToHex_AllRedGreenBlueSteps_RoundTripsThroughTryParseHex()
    {
        for (int r = 0; r < 256; r += 5)
        {
            for (int g = 0; g < 256; g += 7)
            {
                for (int b = 0; b < 256; b += 11)
                {
                    Rgb24 color = new((byte)r, (byte)g, (byte)b);

                    Assert.IsTrue(Rgb24.TryParseHex(color.ToHex().AsSpan(), out Rgb24 parsed));
                    Assert.AreEqual(color, parsed);
                }
            }
        }
    }
}
