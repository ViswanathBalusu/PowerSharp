// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-DLS-002")]
[Requirement("IR-DLS-007")]
public sealed class PremultipliedColorFTests
{
    private const float Epsilon = 1e-6f;

    [TestMethod]
    public void FromRgba8_ToRgba8_RoundTripsAllTwoHundredFiftySixValues()
    {
        for (int value = 0; value <= 255; value++)
        {
            byte b = (byte)value;
            var source = new Rgba32(b, (byte)(255 - b), b, b);

            Rgba32 result = ColorFExtensions.FromRgba8(source).ToRgba8();

            Assert.AreEqual(source, result, $"value {value}");
        }
    }

    [TestMethod]
    public void FromRgba8_MapsEndpointsAndMidValue()
    {
        ColorF black = ColorFExtensions.FromRgba8(new Rgba32(0, 0, 0, 0));
        ColorF white = ColorFExtensions.FromRgba8(new Rgba32(255, 255, 255, 255));
        ColorF mid = ColorFExtensions.FromRgba8(new Rgba32(51, 102, 0, 255));

        Assert.AreEqual(new ColorF(0f, 0f, 0f, 0f), black);
        Assert.AreEqual(new ColorF(1f, 1f, 1f, 1f), white);
        Assert.AreEqual(0.2f, mid.R, Epsilon);
        Assert.AreEqual(0.4f, mid.G, Epsilon);
    }

    [TestMethod]
    public void FromRgba8_MatchesQuantizationOfPrimitives()
    {
        var source = new Rgba32(12, 200, 77, 130);

        Assert.AreEqual(Quantization.ToColorF(source), ColorFExtensions.FromRgba8(source));
    }

    [TestMethod]
    public void ToRgba8_ExactHalf_RoundsAwayFromZero()
    {
        // 0.5 x 255 = 127.5 is the only exactly representable tie of a float component (FR-CORE-198).
        Rgba32 half = new ColorF(0.5f, 0.5f, 0.5f, 0.5f).ToRgba8();

        Assert.AreEqual(new Rgba32(128, 128, 128, 128), half);
    }

    [TestMethod]
    public void ToRgba8_AgreesWithQuantizationForTheTieAndClampCases()
    {
        ColorF[] colors =
        [
            new ColorF(0.5f, 0.25f, 0.75f, 1f),
            new ColorF(-1f, 2f, float.NaN, 0.5f),
            new ColorF(float.PositiveInfinity, float.NegativeInfinity, 0.999f, 0.001f),
        ];

        foreach (ColorF color in colors)
        {
            Assert.AreEqual(Quantization.ToRgba32(color), color.ToRgba8());
        }
    }

    [TestMethod]
    public void ToRgba8_OutOfRangeComponents_ClampToByteRange()
    {
        Rgba32 result = new ColorF(-0.5f, 1.5f, float.NaN, 1f).ToRgba8();

        Assert.AreEqual(new Rgba32(0, 255, 0, 255), result);
    }

    [TestMethod]
    public void Premultiply_AlphaZero_IsTransparentBlack()
    {
        PremultipliedColorF result = new ColorF(0.8f, 0.4f, 0.2f, 0f).Premultiply();

        Assert.AreEqual(new PremultipliedColorF(0f, 0f, 0f, 0f), result);
    }

    [TestMethod]
    public void Premultiply_AlphaOne_LeavesComponentsUnchanged()
    {
        PremultipliedColorF result = new ColorF(0.8f, 0.4f, 0.2f, 1f).Premultiply();

        Assert.AreEqual(new PremultipliedColorF(0.8f, 0.4f, 0.2f, 1f), result);
    }

    [TestMethod]
    public void Premultiply_AlphaOneOver255_ScalesComponents()
    {
        float alpha = 1f / 255f;

        PremultipliedColorF result = new ColorF(1f, 0.5f, 0f, alpha).Premultiply();

        Assert.AreEqual(alpha, result.R, Epsilon);
        Assert.AreEqual(alpha * 0.5f, result.G, Epsilon);
        Assert.AreEqual(0f, result.B);
        Assert.AreEqual(alpha, result.A);
    }

    [TestMethod]
    public void Premultiply_HalfAlpha_HalvesComponents()
    {
        PremultipliedColorF result = new ColorF(1f, 0.5f, 0.25f, 0.5f).Premultiply();

        Assert.AreEqual(new PremultipliedColorF(0.5f, 0.25f, 0.125f, 0.5f), result);
    }

    [TestMethod]
    public void Unpremultiply_AlphaZero_IsTransparentBlack()
    {
        ColorF result = new PremultipliedColorF(0f, 0f, 0f, 0f).Unpremultiply();

        Assert.AreEqual(new ColorF(0f, 0f, 0f, 0f), result);
    }

    [TestMethod]
    public void Unpremultiply_AlphaOne_LeavesComponentsUnchanged()
    {
        ColorF result = new PremultipliedColorF(0.8f, 0.4f, 0.2f, 1f).Unpremultiply();

        Assert.AreEqual(new ColorF(0.8f, 0.4f, 0.2f, 1f), result);
    }

    [TestMethod]
    public void Unpremultiply_AlphaOneOver255_RestoresComponents()
    {
        float alpha = 1f / 255f;
        PremultipliedColorF premultiplied = new ColorF(1f, 0.5f, 0f, alpha).Premultiply();

        ColorF result = premultiplied.Unpremultiply();

        Assert.AreEqual(1f, result.R, Epsilon);
        Assert.AreEqual(0.5f, result.G, Epsilon);
        Assert.AreEqual(0f, result.B);
        Assert.AreEqual(alpha, result.A);
    }

    [TestMethod]
    public void PremultiplyThenUnpremultiply_AllEightBitValuesAtAllAlphas_RestoresTheByte()
    {
        for (int alphaValue = 1; alphaValue <= 255; alphaValue++)
        {
            for (int value = 0; value <= 255; value++)
            {
                var source = new Rgba32((byte)value, (byte)value, (byte)value, (byte)alphaValue);

                Rgba32 result = FromRgba8(source).Premultiply().Unpremultiply().ToRgba8();

                Assert.AreEqual(source, result, $"alpha {alphaValue}, value {value}");
            }
        }
    }

    [TestMethod]
    public void Premultiply_NonFiniteComponent_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(float.NaN, 0f, 0f, 1f).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, float.NaN, 0f, 1f).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, 0f, float.NaN, 1f).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, 0f, 0f, float.NaN).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(float.PositiveInfinity, 0f, 0f, 1f).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, float.NegativeInfinity, 0f, 1f).Premultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, 0f, 0f, float.PositiveInfinity).Premultiply());
    }

    [TestMethod]
    public void Unpremultiply_NonFiniteComponent_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(float.NaN, 0f, 0f, 1f).Unpremultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(0f, float.NaN, 0f, 1f).Unpremultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(0f, 0f, float.NaN, 1f).Unpremultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(0f, 0f, 0f, float.NaN).Unpremultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(0f, 0f, 0f, float.NegativeInfinity).Unpremultiply());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PremultipliedColorF(float.PositiveInfinity, 0f, 0f, 0f).Unpremultiply());
    }

    [TestMethod]
    public void Premultiply_NonFiniteComponent_NamesTheComponent()
    {
        ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ColorF(0f, float.NaN, 0f, 1f).Premultiply());

        StringAssert.Contains(exception.Message, "G");
        Assert.AreEqual("color", exception.ParamName);
    }

    [TestMethod]
    public void EmuToPagePoints_UsesTheLengthHelper()
    {
        // IR-DLS-007: the display list converts EMU through Length.ToPagePoints (emu / 12700.0 in double, one rounding to float).
        Assert.AreEqual(1f, new Length(12700).ToPagePoints());
        Assert.AreEqual((float)(914400L / 12700.0), new Length(914400).ToPagePoints());
        Assert.AreEqual((float)(1L / 12700.0), new Length(1).ToPagePoints());
    }

    private static ColorF FromRgba8(Rgba32 color)
    {
        return ColorFExtensions.FromRgba8(color);
    }
}
