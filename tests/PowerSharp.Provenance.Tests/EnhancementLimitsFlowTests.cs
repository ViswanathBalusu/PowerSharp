using PowerSharp.Enhancements;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Tests;

/// <summary>Tests that the manifest limits of <see cref="EnhancementLimits"/> flow into the CBOR and JUMBF readers (T40.37.01, FR-ENH-408).</summary>
[TestClass]
public sealed class EnhancementLimitsFlowTests
{
    private static byte[] NestedArrays(int depth)
    {
        // 0x81 is an array of one item and 0x80 an empty array: n nested arrays have depth n, the root counting one.
        byte[] bytes = new byte[depth];
        Array.Fill(bytes, (byte)0x81);
        bytes[depth - 1] = 0x80;
        return bytes;
    }

    private static JumbfBox NestedSuperboxes(int depth)
    {
        var box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, "n", requestable: false));
        for (int i = 1; i < depth; i++)
        {
            box = JumbfBox.CreateSuperbox(new JumbfDescription(JumbfContentTypes.Cbor, "n", requestable: false), [box]);
        }

        return box;
    }

    [TestMethod]
    public void CborDecodeOptions_FromDefaults_EqualsTheDocumentedDefaults()
    {
        var options = CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default);

        Assert.AreEqual(16 * 1024 * 1024, options.MaxSize);
        Assert.AreEqual(32, options.MaxDepth);
        Assert.AreEqual(1_000_000, options.MaxItems);
        Assert.IsFalse(options.RequireDeterministic);
    }

    [TestMethod]
    public void JumbfReaderOptions_FromDefaults_EqualsTheDocumentedDefaults()
    {
        var options = JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default);

        Assert.AreEqual(16 * 1024 * 1024, options.MaxSize);
        Assert.AreEqual(32, options.MaxNestingDepth);
        Assert.AreEqual(1_000_000, options.MaxBoxCount);
    }

    [TestMethod]
    public void FromEnhancementLimits_ManifestSizeAboveTheIntegerRange_SaturatesAtInt32MaxValue()
    {
        EnhancementLimits limits = EnhancementLimits.Default with { MaxManifestBytes = 8L * 1024 * 1024 * 1024 };

        Assert.AreEqual(int.MaxValue, CborDecodeOptions.FromEnhancementLimits(limits).MaxSize);
        Assert.AreEqual(int.MaxValue, JumbfReaderOptions.FromEnhancementLimits(limits).MaxSize);
    }

    [TestMethod]
    public void FromEnhancementLimits_Null_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => CborDecodeOptions.FromEnhancementLimits(null!));
        Assert.Throws<ArgumentNullException>(() => JumbfReaderOptions.FromEnhancementLimits(null!));
    }

    [TestMethod]
    public void Cbor_NestingLimitOfTheRecord_BoundsTheDepth()
    {
        var options = CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxCborNestingDepth = 3 });

        Assert.IsTrue(CborCodec.TryDecode(NestedArrays(3), options, out _, out _));
        Assert.IsFalse(CborCodec.TryDecode(NestedArrays(4), options, out _, out string? error));
        Assert.IsNotNull(error);
        Assert.IsTrue(CborCodec.TryDecode(NestedArrays(4), CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default), out _, out _));
    }

    [TestMethod]
    public void Cbor_ItemAndSizeLimitsOfTheRecord_BoundTheInput()
    {
        // An array of ten small integers holds eleven data items and takes eleven bytes.
        byte[] ten = [0x8A, 0, 1, 2, 3, 4, 5, 6, 7, 8, 9];

        var items = CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxCborItems = 10 });
        Assert.IsFalse(CborCodec.TryDecode(ten, items, out _, out _));
        Assert.IsTrue(CborCodec.TryDecode(ten, CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxCborItems = 11 }), out _, out _));

        Assert.IsFalse(CborCodec.TryDecode(ten, CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxManifestBytes = 10 }), out _, out _));
        Assert.IsTrue(CborCodec.TryDecode(ten, CborDecodeOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxManifestBytes = 11 }), out _, out _));
    }

    [TestMethod]
    public void Jumbf_LimitsOfTheRecord_BoundNestingBoxesAndSize()
    {
        byte[] nested = JumbfWriter.Write(NestedSuperboxes(3));
        var depth3 = JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxJumbfNestingDepth = 3 });
        var depth2 = JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxJumbfNestingDepth = 2 });

        Assert.IsTrue(JumbfReader.TryRead(nested, depth3, out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(nested, depth2, out _, out string? error));
        Assert.IsNotNull(error);

        byte[] three = [.. JumbfWriter.Write(JumbfBox.CreateCbor(new byte[] { 0xA0 })), .. JumbfWriter.Write(JumbfBox.CreateCbor(new byte[] { 0xA0 })), .. JumbfWriter.Write(JumbfBox.CreateCbor(new byte[] { 0xA0 }))];
        Assert.IsTrue(JumbfReader.TryRead(three, JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxJumbfBoxCount = 3 }), out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(three, JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxJumbfBoxCount = 2 }), out _, out _));

        Assert.IsTrue(JumbfReader.TryRead(three, JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxManifestBytes = three.Length }), out _, out _));
        Assert.IsFalse(JumbfReader.TryRead(three, JumbfReaderOptions.FromEnhancementLimits(EnhancementLimits.Default with { MaxManifestBytes = three.Length - 1 }), out _, out _));
    }
}
