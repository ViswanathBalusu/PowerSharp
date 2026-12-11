// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Text.Tests.Unicode;

/// <summary>
/// Vertical_Orientation (UAX #50) and East_Asian_Width (UAX #11) lookups (T12.03.06, FR-LYT-110, FR-LYT-113). Expected values
/// are lines of eng/unicode/17.0.0/VerticalOrientation.txt and EastAsianWidth.txt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class VerticalOrientationTests
{
    private const int CodeSpace = 0x110000;

    [TestMethod]
    [Requirement("FR-LYT-110")]
    public void Get_ReturnsTheClassOfTheUcd()
    {
        Assert.AreEqual(VerticalOrientationClass.Rotated, VerticalOrientation.Get('A'));
        Assert.AreEqual(VerticalOrientationClass.Rotated, VerticalOrientation.Get(' '));
        Assert.AreEqual(VerticalOrientationClass.Upright, VerticalOrientation.Get(0x00A7));
        Assert.AreEqual(VerticalOrientationClass.Upright, VerticalOrientation.Get(0x4E00));
        Assert.AreEqual(VerticalOrientationClass.Upright, VerticalOrientation.Get(0xFE10));
        Assert.AreEqual(VerticalOrientationClass.TransformedUpright, VerticalOrientation.Get(0x3001));
        Assert.AreEqual(VerticalOrientationClass.TransformedUpright, VerticalOrientation.Get(0x3041));
        Assert.AreEqual(VerticalOrientationClass.TransformedUpright, VerticalOrientation.Get(0xFF01));
        Assert.AreEqual(VerticalOrientationClass.TransformedRotated, VerticalOrientation.Get(0x2018));
        Assert.AreEqual(VerticalOrientationClass.TransformedRotated, VerticalOrientation.Get(0x3008));
        Assert.AreEqual(VerticalOrientationClass.TransformedRotated, VerticalOrientation.Get(0x30FC));
        Assert.AreEqual(VerticalOrientationClass.TransformedRotated, VerticalOrientation.Get(0xFF08));
    }

    [TestMethod]
    [Requirement("FR-LYT-110")]
    public void IsUpright_FollowsTheClassAndTheVerticalAlternate()
    {
        Assert.IsTrue(VerticalOrientation.IsUpright(0x4E00, false));
        Assert.IsTrue(VerticalOrientation.IsUpright(0x4E00, true));
        Assert.IsTrue(VerticalOrientation.IsUpright(0x3001, false), "Tu stands upright with or without an alternate");
        Assert.IsTrue(VerticalOrientation.IsUpright(0x3001, true));
        Assert.IsFalse(VerticalOrientation.IsUpright(0x3008, false), "Tr rotates without an alternate");
        Assert.IsTrue(VerticalOrientation.IsUpright(0x3008, true), "Tr stands upright with an alternate");
        Assert.IsFalse(VerticalOrientation.IsUpright('A', false));
        Assert.IsFalse(VerticalOrientation.IsUpright('A', true), "R always rotates");
    }

    [TestMethod]
    [Requirement("FR-LYT-110")]
    public void UsesVerticalAlternate_IsTrueForTuAndTr()
    {
        Assert.IsTrue(VerticalOrientation.UsesVerticalAlternate(0x3001));
        Assert.IsTrue(VerticalOrientation.UsesVerticalAlternate(0x3008));
        Assert.IsFalse(VerticalOrientation.UsesVerticalAlternate(0x4E00));
        Assert.IsFalse(VerticalOrientation.UsesVerticalAlternate('A'));
    }

    [TestMethod]
    [Requirement("FR-LYT-110")]
    public void EveryCodePoint_MapsToTheGeneratedValueOfTheSameName()
    {
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            Assert.AreEqual(UnicodeData.GetVerticalOrientation(codePoint).ToString(), VerticalOrientation.Get(codePoint).ToString(), FormattableString.Invariant($"U+{codePoint:X4}"));
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-113")]
    public void GetEastAsianWidth_ReturnsTheClassOfTheUcd()
    {
        Assert.AreEqual(UnicodeEastAsianWidth.Narrow, VerticalOrientation.GetEastAsianWidth('A'));
        Assert.AreEqual(UnicodeEastAsianWidth.Narrow, VerticalOrientation.GetEastAsianWidth(' '));
        Assert.AreEqual(UnicodeEastAsianWidth.Wide, VerticalOrientation.GetEastAsianWidth(0x4E00));
        Assert.AreEqual(UnicodeEastAsianWidth.Wide, VerticalOrientation.GetEastAsianWidth(0x3001));
        Assert.AreEqual(UnicodeEastAsianWidth.Fullwidth, VerticalOrientation.GetEastAsianWidth(0xFF21));
        Assert.AreEqual(UnicodeEastAsianWidth.Halfwidth, VerticalOrientation.GetEastAsianWidth(0xFF71));
        Assert.AreEqual(UnicodeEastAsianWidth.Ambiguous, VerticalOrientation.GetEastAsianWidth(0x00A1));
        Assert.AreEqual(UnicodeEastAsianWidth.Ambiguous, VerticalOrientation.GetEastAsianWidth(0x2605));
        Assert.AreEqual(UnicodeEastAsianWidth.Neutral, VerticalOrientation.GetEastAsianWidth(0x0000));
    }

    [TestMethod]
    [Requirement("FR-LYT-113")]
    public void IsEastAsianWide_TreatsAmbiguousByTheContext()
    {
        Assert.IsTrue(VerticalOrientation.IsEastAsianWide(0x4E00, false));
        Assert.IsTrue(VerticalOrientation.IsEastAsianWide(0xFF21, false));
        Assert.IsFalse(VerticalOrientation.IsEastAsianWide(0xFF71, true), "half-width is never wide");
        Assert.IsFalse(VerticalOrientation.IsEastAsianWide('A', true));
        Assert.IsFalse(VerticalOrientation.IsEastAsianWide(0x2605, false));
        Assert.IsTrue(VerticalOrientation.IsEastAsianWide(0x2605, true));
        Assert.IsFalse(VerticalOrientation.IsEastAsianWide(0x0000, true), "neutral is never wide");
    }

    [TestMethod]
    [Requirement("FR-LYT-113")]
    public void EveryCodePoint_HasTheGeneratedEastAsianWidthOfTheSameName()
    {
        for (int codePoint = 0; codePoint < CodeSpace; codePoint++)
        {
            Assert.AreEqual(UnicodeData.GetEastAsianWidth(codePoint).ToString(), VerticalOrientation.GetEastAsianWidth(codePoint).ToString(), FormattableString.Invariant($"U+{codePoint:X4}"));
        }
    }

    [TestMethod]
    public void CodePointOutsideTheCodeSpace_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VerticalOrientation.Get(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VerticalOrientation.IsUpright(0x110000, false));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VerticalOrientation.UsesVerticalAlternate(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VerticalOrientation.GetEastAsianWidth(0x110000));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VerticalOrientation.IsEastAsianWide(-1, true));
    }
}
