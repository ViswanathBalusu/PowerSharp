// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Text;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-061")]
public sealed class FontFaceIdentityTests
{
    private static byte[] Hash(byte seed)
    {
        byte[] hash = new byte[FontFaceIdentity.ContentHashLength];
        Array.Fill(hash, seed);
        return hash;
    }

    private static FontFaceIdentity Make(
        string family = "Calibri",
        int weight = 400,
        FontFaceStretch stretch = FontFaceStretch.Normal,
        FontFaceStyle style = FontFaceStyle.Normal,
        int faceIndex = 0,
        byte seed = 1)
    {
        return FontFaceIdentity.Create(family, weight, stretch, style, faceIndex, Hash(seed));
    }

    [TestMethod]
    public void Create_StoresEveryField()
    {
        FontFaceIdentity identity = Make("Cambria", 700, FontFaceStretch.Condensed, FontFaceStyle.Italic, 2, 9);

        Assert.AreEqual("Cambria", identity.Family);
        Assert.AreEqual(700, identity.Weight);
        Assert.AreEqual(FontFaceStretch.Condensed, identity.Stretch);
        Assert.AreEqual(FontFaceStyle.Italic, identity.Style);
        Assert.AreEqual(2, identity.FaceIndex);
        CollectionAssert.AreEqual(Hash(9), identity.ContentHash.ToArray());
    }

    [TestMethod]
    public void Equality_SameFieldsFromDifferentArraysAreEqualWithEqualHashCodes()
    {
        FontFaceIdentity first = Make();
        FontFaceIdentity second = Make(new string("Calibri".ToCharArray()));

        Assert.IsTrue(first.Equals(second));
        Assert.IsTrue(first == second);
        Assert.IsFalse(first != second);
        Assert.IsTrue(first.Equals((object)second));
        Assert.AreEqual(first.GetHashCode(), second.GetHashCode());
        Assert.AreNotSame(first, second);
    }

    [TestMethod]
    public void Equality_EachFieldAloneBreaksEquality()
    {
        FontFaceIdentity baseline = Make();
        FontFaceIdentity[] others =
        {
            Make(family: "Calibri Light"),
            Make(family: "calibri"),
            Make(weight: 401),
            Make(stretch: FontFaceStretch.Expanded),
            Make(style: FontFaceStyle.Oblique),
            Make(faceIndex: 1),
            Make(seed: 2),
        };

        foreach (FontFaceIdentity other in others)
        {
            Assert.IsFalse(baseline.Equals(other), other.ToString());
            Assert.IsTrue(baseline != other, other.ToString());
        }
    }

    [TestMethod]
    public void Equality_NullAndOtherTypes()
    {
        FontFaceIdentity identity = Make();

        Assert.IsFalse(identity.Equals((FontFaceIdentity?)null));
        Assert.IsFalse(identity.Equals((object?)null));
        Assert.IsFalse(identity.Equals("Calibri"));
        Assert.IsTrue((FontFaceIdentity?)null == (FontFaceIdentity?)null);
        Assert.IsFalse(identity == null);
        Assert.IsTrue(identity != null);
    }

    [TestMethod]
    public void Create_CopiesTheContentHash()
    {
        byte[] hash = Hash(5);
        var identity = FontFaceIdentity.Create("Calibri", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, hash);

        hash[0] = 99;

        Assert.AreEqual(5, identity.ContentHash[0]);
    }

    [TestMethod]
    public void Create_RejectsInvalidArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => Make(family: null!));
        Assert.ThrowsExactly<ArgumentException>(() => Make(family: string.Empty));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(weight: 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(weight: 1001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(stretch: (FontFaceStretch)0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(stretch: (FontFaceStretch)10));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(style: (FontFaceStyle)3));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Make(faceIndex: -1));
        Assert.ThrowsExactly<ArgumentException>(() => FontFaceIdentity.Create("A", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, new byte[31]));
        Assert.ThrowsExactly<ArgumentException>(() => FontFaceIdentity.Create("A", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, new byte[33]));
        Assert.ThrowsExactly<ArgumentException>(() => FontFaceIdentity.Create("A", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, ReadOnlySpan<byte>.Empty));
    }

    [TestMethod]
    public void Create_AcceptsTheWeightLimits()
    {
        Assert.AreEqual(FontFaceIdentity.MinWeight, Make(weight: FontFaceIdentity.MinWeight).Weight);
        Assert.AreEqual(FontFaceIdentity.MaxWeight, Make(weight: FontFaceIdentity.MaxWeight).Weight);
        Assert.AreEqual(400, FontFaceIdentity.RegularWeight);
        Assert.AreEqual(700, FontFaceIdentity.BoldWeight);
    }

    [TestMethod]
    public void ForProgram_UsesTheProgramHash()
    {
        var program = FontProgram.Create(FontProgramFormat.Cff, new byte[] { 1, 2, 3, 4 });
        var identity = FontFaceIdentity.ForProgram("Source", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, program);

        CollectionAssert.AreEqual(program.ContentHash.ToArray(), identity.ContentHash.ToArray());
        Assert.ThrowsExactly<ArgumentNullException>(() => FontFaceIdentity.ForProgram("Source", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, null!));
    }

    [TestMethod]
    public void ToString_IsInvariantAndNamesTheHashPrefix()
    {
        FontFaceIdentity identity = Make("Calibri", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 3, 0xAB);

        Assert.AreEqual("Calibri 400 Normal Normal #3 sha256:abababab", identity.ToString());
    }

    [TestMethod]
    public void Identity_Types_AreImmutable()
    {
        ImmutabilityAssert.IsImmutable(typeof(FontFaceIdentity));
        ImmutabilityAssert.IsImmutable(typeof(FontProgram));
        ImmutabilityAssert.IsImmutable(typeof(FontFaceMetrics));
    }
}
