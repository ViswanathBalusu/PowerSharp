// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Fonts;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Tests.Fonts;

/// <summary>
/// Tests of the subset tag (T27.09.05, FR-PDF-184, FR-PDF-185, spec 27 section 6.9): the six letters are the first six bytes of SHA-256 of
/// the font identity and the glyph set, each modulo 26 added to <c>A</c>.
/// </summary>
/// <remarks>The expected tags are worked out in the tests from the bytes of section 6.9 with the hash function of the platform, not from <see cref="SubsetTag"/>.</remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SubsetTagTests
{
    private static readonly byte[] s_programHash = SHA256.HashData("a font program"u8);

    private static FontFaceIdentity Identity(int faceIndex = 0, byte[]? hash = null)
    {
        return FontFaceIdentity.Create("Synth", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, faceIndex, hash ?? s_programHash);
    }

    // The letters of the first six bytes of the digest of the input.
    private static string Expected(byte[] input)
    {
        byte[] digest = SHA256.HashData(input);
        return new string([.. digest.Take(6).Select(static b => (char)('A' + (b % 26)))]);
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_IsTheFirstSixBytesOfTheHashOfIdentityAndGlyphIds_EachModulo26()
    {
        // content hash, face index 2 (4 bytes), 0 coordinates (2 bytes), glyph IDs 1, 5, 258 (2 bytes each), all big-endian.
        byte[] input = [.. s_programHash, 0, 0, 0, 2, 0, 0, 0, 1, 0, 5, 1, 2];

        string tag = SubsetTag.Compute(Identity(2), default, [1, 5, 258]);

        Assert.AreEqual(Expected(input), tag);
        Assert.AreEqual(SubsetTag.Length, tag.Length);
        Assert.IsTrue(tag.All(static c => c is >= 'A' and <= 'Z'));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_OfAnInstance_HoldsTheCountAndTheNormalizedCoordinates()
    {
        var instance = VariationCoordinates.FromNormalized([8192, -16384, 0]);

        // The trailing zero coordinate is dropped: 2 coordinates, 0x00002000 and -16384 = 0xFFFFC000.
        byte[] input = [.. s_programHash, 0, 0, 0, 0, 0, 2, 0x00, 0x00, 0x20, 0x00, 0xFF, 0xFF, 0xC0, 0x00, 0, 7];

        Assert.AreEqual(Expected(input), SubsetTag.Compute(Identity(), instance, [7]));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_IsDeterministic()
    {
        FontFaceIdentity identity = Identity(1);

        Assert.AreEqual(SubsetTag.Compute(identity, default, [1, 2, 3]), SubsetTag.Compute(Identity(1), default, [1, 2, 3]));
        Assert.AreEqual(SubsetTag.Compute(identity, default, []), SubsetTag.Compute(identity, default, []));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_DiffersForOtherGlyphSets_FaceIndexes_Programs_AndInstances()
    {
        string[] tags =
        [
            SubsetTag.Compute(Identity(), default, [1, 2]),
            SubsetTag.Compute(Identity(), default, [1, 3]),
            SubsetTag.Compute(Identity(), default, [1, 2, 3]),
            SubsetTag.Compute(Identity(), default, []),
            SubsetTag.Compute(Identity(1), default, [1, 2]),
            SubsetTag.Compute(Identity(hash: SHA256.HashData("another font program"u8)), default, [1, 2]),
            SubsetTag.Compute(Identity(), VariationCoordinates.FromNormalized([8192]), [1, 2]),
            SubsetTag.Compute(Identity(), VariationCoordinates.FromNormalized([8192, 100]), [1, 2]),
            SubsetTag.Compute(Identity(), VariationCoordinates.FromNormalized([0, 8192]), [1, 2]),
        ];

        Assert.HasCount(tags.Length, tags.Distinct());
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_DoesNotDependOnDescriptiveFieldsOfTheIdentity()
    {
        var regular = FontFaceIdentity.Create("Synth", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, s_programHash);
        var renamed = FontFaceIdentity.Create("Other family", 700, FontFaceStretch.Condensed, FontFaceStyle.Italic, 0, s_programHash);

        Assert.AreEqual(SubsetTag.Compute(regular, default, [4]), SubsetTag.Compute(renamed, default, [4]));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_OfAnUnsortedList_IsTheTagOfItsSortedSet()
    {
        string expected = SubsetTag.Compute(Identity(), default, [1, 3, 9]);

        Assert.AreEqual(expected, SubsetTag.Compute(Identity(), default, [9, 1, 3]));
        Assert.AreEqual(expected, SubsetTag.Compute(Identity(), default, [3, 3, 1, 9, 9, 1]));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void Tag_CannotReadACoordinateAsTwoGlyphIds()
    {
        // The coordinate 8192 is the bytes 00 00 20 00, which are also the glyph IDs 0 and 8192; the count of coordinates keeps them apart.
        string instance = SubsetTag.Compute(Identity(), VariationCoordinates.FromNormalized([8192]), []);
        string glyphs = SubsetTag.Compute(Identity(), default, [0, 8192]);

        Assert.AreNotEqual(instance, glyphs);
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void BaseFontName_OfASubset_HasTheTagAndAPlusSign()
    {
        string name = SubsetTag.BaseFontName("Synth-Regular", isSubset: true, Identity(), default, [1, 2]);

        Assert.AreEqual(SubsetTag.Compute(Identity(), default, [1, 2]) + "+Synth-Regular", name);
        Assert.AreEqual('+', name[SubsetTag.Length]);
    }

    [TestMethod]
    [Requirement("FR-PDF-185")]
    public void BaseFontName_OfAFullFont_HasNoTag()
    {
        // Embedding = Full, an fsType that forbids subsetting, and a subset replaced by the whole program all come here as isSubset = false.
        Assert.AreEqual("Synth-Regular", SubsetTag.BaseFontName("Synth-Regular", isSubset: false, Identity(), default, [1, 2]));
    }

    [TestMethod]
    [Requirement("FR-PDF-184")]
    public void BaseFontName_RefusesANullName()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => SubsetTag.BaseFontName(null!, isSubset: true, Identity(), default, []));
    }
}
