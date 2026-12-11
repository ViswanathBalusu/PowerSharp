// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-061")]
public sealed class FontProgramAndMetricsTests
{
    [TestMethod]
    public void FontProgram_HoldsFormatBytesAndSha256()
    {
        byte[] bytes = new byte[] { 0, 1, 0, 0, 7, 8, 9 };
        var program = FontProgram.Create(FontProgramFormat.TrueType, bytes);

        Assert.AreEqual(FontProgramFormat.TrueType, program.Format);
        CollectionAssert.AreEqual(bytes, program.Bytes.ToArray());
        Assert.AreEqual(FontFaceIdentity.ContentHashLength, program.ContentHash.Length);
        CollectionAssert.AreEqual(SHA256.HashData(bytes), program.ContentHash.ToArray());
        Assert.IsTrue(program.Bytes.Span.SequenceEqual(bytes), "The program wraps the bytes without copying them.");
    }

    [TestMethod]
    public void FontProgram_AcceptsEveryFormatAndRejectsInvalidInput()
    {
        foreach (FontProgramFormat format in new[] { FontProgramFormat.TrueType, FontProgramFormat.Cff, FontProgramFormat.Cff2, FontProgramFormat.Woff2 })
        {
            Assert.AreEqual(format, FontProgram.Create(format, new byte[] { 1 }).Format);
        }

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FontProgram.Create((FontProgramFormat)4, new byte[] { 1 }));
        Assert.ThrowsExactly<ArgumentException>(() => FontProgram.Create(FontProgramFormat.Cff, ReadOnlyMemory<byte>.Empty));
    }

    [TestMethod]
    public void FontProgram_ToString_IsInvariant()
    {
        var program = FontProgram.Create(FontProgramFormat.Woff2, new byte[] { 1, 2, 3 });

        StringAssert.StartsWith(program.ToString(), "Woff2 3 bytes sha256:");
    }

    [TestMethod]
    public void Metrics_ThreeArgumentConstructorSynthesizesVerticalMetrics()
    {
        var metrics = new FontFaceMetrics(0.9f, -0.3f, 0.05f);

        Assert.AreEqual(0.9f, metrics.Ascender);
        Assert.AreEqual(-0.3f, metrics.Descender);
        Assert.AreEqual(0.05f, metrics.LineGap);
        Assert.AreEqual(0.5f, metrics.VerticalAscender);
        Assert.AreEqual(-0.5f, metrics.VerticalDescender);
        Assert.AreEqual(0f, metrics.VerticalLineGap);
    }

    [TestMethod]
    public void Metrics_SixArgumentConstructorStoresEveryValueAndEqualityIsStructural()
    {
        var metrics = new FontFaceMetrics(1f, -0.25f, 0.1f, 0.6f, -0.4f, 0.2f);

        Assert.AreEqual(0.6f, metrics.VerticalAscender);
        Assert.AreEqual(-0.4f, metrics.VerticalDescender);
        Assert.AreEqual(0.2f, metrics.VerticalLineGap);
        Assert.AreEqual(new FontFaceMetrics(1f, -0.25f, 0.1f, 0.6f, -0.4f, 0.2f), metrics);
        Assert.AreNotEqual(new FontFaceMetrics(1f, -0.25f, 0.1f, 0.6f, -0.4f, 0.3f), metrics);
        Assert.AreEqual("H 1/-0.25/+0.1 V 0.6/-0.4/+0.2", metrics.ToString());
    }

    [TestMethod]
    public void Metrics_RejectNonFiniteValuesAndNegativeGaps()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(float.NaN, -0.2f, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, float.NegativeInfinity, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, -0.2f, -0.01f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, -0.2f, float.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, -0.2f, 0f, float.PositiveInfinity, -0.5f, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, -0.2f, 0f, 0.5f, float.NaN, 0f));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new FontFaceMetrics(0.8f, -0.2f, 0f, 0.5f, -0.5f, -1f));
    }
}
