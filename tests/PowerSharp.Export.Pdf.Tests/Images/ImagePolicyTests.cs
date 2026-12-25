// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class ImageCompressionPolicyTests
{
    [TestMethod]
    [Requirement("FR-PDF-147")]
    [Requirement("FR-PDF-148")]
    public void Candidates_FollowTheModeAndTheSource()
    {
        Assert.AreEqual(ImageEncodings.PassThrough, ImageCompressionPolicy.Candidates(PdfImageCompression.Auto, true, true, true));
        Assert.AreEqual(ImageEncodings.Flate, ImageCompressionPolicy.Candidates(PdfImageCompression.Auto, false, false, false));
        Assert.AreEqual(ImageEncodings.Jpeg, ImageCompressionPolicy.Candidates(PdfImageCompression.Jpeg, false, false, true));
        Assert.AreEqual(ImageEncodings.Flate, ImageCompressionPolicy.Candidates(PdfImageCompression.Jpeg, false, false, false));
        Assert.AreEqual(ImageEncodings.None, ImageCompressionPolicy.Candidates(PdfImageCompression.Lossless, false, false, true) & ImageEncodings.Jpeg);
    }

    [TestMethod]
    [Requirement("FR-PDF-148")]
    public void Smallest_TakesTheShortest_AndFlateOnTies()
    {
        Assert.AreEqual(ImageEncodings.Jpeg, ImageCompressionPolicy.Smallest(100, 99, null));
        Assert.AreEqual(ImageEncodings.Flate, ImageCompressionPolicy.Smallest(100, 100, 100));
        Assert.AreEqual(ImageEncodings.PassThrough, ImageCompressionPolicy.Smallest(100, 90, 80));
    }
}

[TestClass]
public sealed class ResolutionPolicyTests
{
    [TestMethod]
    [Requirement("FR-PDF-149")]
    [Requirement("FR-PDF-150")]
    public void Target_ReducesOnlyAboveTheThreshold_InProportion()
    {
        Assert.AreEqual(new Size2I(110, 55), ResolutionPolicy.Target(new Size2I(110, 55), (100, 50)));
        Assert.AreEqual(new Size2I(100, 50), ResolutionPolicy.Target(new Size2I(400, 200), (100, 50)));
        Assert.AreEqual(new Size2I(200, 100), ResolutionPolicy.Target(new Size2I(400, 200), (100, 100)));
        Assert.AreEqual(new Size2I(40, 20), ResolutionPolicy.Target(new Size2I(40, 20), (100, 50)));
    }

    [TestMethod]
    [Requirement("FR-PDF-158")]
    public void Cap_And_BelowOnePixel()
    {
        Assert.AreEqual(new Size2I(100, 50), ResolutionPolicy.Cap(new Size2I(400, 200), 5000, 1000));
        Assert.AreEqual(new Size2I(100, 50), ResolutionPolicy.Cap(new Size2I(400, 200), long.MaxValue, 100));
        Assert.IsTrue(ResolutionPolicy.IsBelowOnePixel((0.001, 5), 300));
        Assert.IsFalse(ResolutionPolicy.IsBelowOnePixel((0.01, 5), 300));
    }
}

[TestClass]
public sealed class ImageDictionaryPolicyTests
{
    [TestMethod]
    [Requirement("FR-PDF-151")]
    public void ColorKey_IsTheColorWithItsTolerance_PerComponent()
    {
        var key = new ColorKeyMask(new ColorF(1f, 0f, 0f, 1f), 10);

        Assert.AreEqual("245 255 0 10 0 10", string.Join(' ', ImageDictionaryPolicy.ColorKey(key, 3)!));
        Assert.IsNull(ImageDictionaryPolicy.ColorKey(key, 1));
    }

    [TestMethod]
    [Requirement("FR-PDF-152")]
    [Requirement("FR-PDF-153")]
    public void Interpolate_IsForbiddenInPdfA_WhichEnlargesByResamplingInstead()
    {
        Assert.IsTrue(ImageDictionaryPolicy.Interpolate(ImageInterpolation.Bilinear, false));
        Assert.IsFalse(ImageDictionaryPolicy.Interpolate(ImageInterpolation.Nearest, false));
        Assert.IsFalse(ImageDictionaryPolicy.Interpolate(ImageInterpolation.Bilinear, true));
        Assert.IsTrue(ImageDictionaryPolicy.NeedsPreResample(ImageInterpolation.Bilinear, true, new Size2I(10, 10), (41, 41)));
        Assert.IsFalse(ImageDictionaryPolicy.NeedsPreResample(ImageInterpolation.Bilinear, true, new Size2I(10, 10), (40, 40)));
        Assert.IsFalse(ImageDictionaryPolicy.NeedsPreResample(ImageInterpolation.Bilinear, false, new Size2I(10, 10), (50, 50)));
    }
}

[TestClass]
public sealed class ImagePlacementWriterTests
{
    [TestMethod]
    [Requirement("FR-PDF-060")]
    public void Matrix_PutsTheFirstRowAtTheTop_AndTheSourcePartOnTheSquare()
    {
        Matrix3x2 whole = ImagePlacementWriter.Matrix(new Matrix3x2(100, 0, 0, 50, 10, 20), new RectangleF(0, 0, 1, 1));
        Matrix3x2 half = ImagePlacementWriter.Matrix(new Matrix3x2(100, 0, 0, 50, 10, 20), new RectangleF(0.5f, 0, 0.5f, 1));

        Assert.AreEqual(new Matrix3x2(100, 0, 0, -50, 10, 70), whole);
        Assert.AreEqual(new Matrix3x2(200, 0, 0, -50, -90, 70), half);
    }
}
