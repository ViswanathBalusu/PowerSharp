// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-610")]
[Requirement("FR-IMG-622")]
public sealed class IccParserTests
{
    private static byte[] Sample => IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(563));

    [TestMethod]
    public void Version4_Fields_AreExposed()
    {
        byte[] data = Sample;
        data[67] = 1;
        for (int i = 0; i < 16; i++)
        {
            data[84 + i] = (byte)(i + 1);
        }

        var profile = IccProfile.Parse([.. data, 9, 9]);

        Assert.AreEqual(new IccVersion(4, 2, 0), profile.Version);
        Assert.AreEqual("4.2.0", profile.Version.ToString());
        Assert.AreEqual(IccProfileClass.Display, profile.Class);
        Assert.AreEqual(IccColorSpace.Rgb, profile.ColorSpace);
        Assert.AreEqual(IccColorSpace.Xyz, profile.ConnectionSpace);
        Assert.AreEqual(3, profile.ComponentCount);
        Assert.AreEqual(IccRenderingIntent.MediaRelativeColorimetric, profile.DefaultIntent);
        Assert.HasCount(4, profile.SupportedIntents);
        Assert.AreEqual("Test RGB", profile.Description);
        Assert.AreEqual("No copyright", profile.Copyright);
        CollectionAssert.AreEqual(Enumerable.Range(1, 16).Select(static i => (byte)i).ToArray(), profile.Id.ToArray());
        Assert.AreEqual(data.Length, profile.Data.Length);
    }

    [TestMethod]
    public void Version2_Texts_AreRead_AndAZeroIdIsEmpty()
    {
        var profile = IccProfile.Parse(IccTestProfile.Gray(IccTestProfile.Curve(), "XYZ ", 2));

        Assert.AreEqual(2, profile.Version.Major);
        Assert.AreEqual(IccColorSpace.Gray, profile.ColorSpace);
        Assert.AreEqual(1, profile.ComponentCount);
        Assert.AreEqual("Test gray", profile.Description);
        Assert.AreEqual("No copyright", profile.Copyright);
        Assert.AreEqual(0, profile.Id.Length);
    }

    [TestMethod]
    public void LocalizedDescription_PrefersEnglish()
    {
        byte[] data = IccTestProfile.Build("RGB ", "XYZ ", 4, ("desc", IccTestProfile.Localized(("deDE", "Farbe"), ("enGB", "Colour"), ("enUS", "Color"))));

        var profile = IccProfile.Parse(data);

        Assert.AreEqual("Color", profile.Description);
        Assert.IsEmpty(profile.SupportedIntents);
    }

    [TestMethod]
    [DataRow("A2B0", new[] { IccRenderingIntent.Perceptual })]
    [DataRow("B2A1", new[] { IccRenderingIntent.MediaRelativeColorimetric, IccRenderingIntent.IccAbsoluteColorimetric })]
    [DataRow("A2B2", new[] { IccRenderingIntent.Saturation })]
    public void SupportedIntents_FollowTheLutTags(string tag, IccRenderingIntent[] expected)
    {
        var profile = IccProfile.Parse(IccTestProfile.Build("CMYK", "Lab ", 2, (tag, new byte[8])));

        Assert.AreEqual(IccColorSpace.Cmyk, profile.ColorSpace);
        Assert.AreEqual(4, profile.ComponentCount);
        CollectionAssert.AreEqual(expected, profile.SupportedIntents.ToArray());
    }

    [TestMethod]
    [DataRow("2CLR", 2)]
    [DataRow("FCLR", 15)]
    public void NColourSpaces_HaveTheirCount(string space, int count)
    {
        var profile = IccProfile.Parse(IccTestProfile.Build(space, "Lab ", 4));

        Assert.AreEqual(IccColorSpace.NColor, profile.ColorSpace);
        Assert.AreEqual(count, profile.ComponentCount);
    }

    [TestMethod]
    public void OverlappingTags_AreAllowed()
    {
        byte[] data = Sample;
        var whole = IccProfile.Parse(data);

        // Point the offset of the second tag into the first.
        data.AsSpan(128 + 4 + 4, 4).CopyTo(data.AsSpan(128 + 4 + 12 + 4));

        Assert.IsTrue(IccProfile.TryParse(data, out _, out _));
        Assert.IsNotNull(whole.ColorCurves);
    }

    [TestMethod]
    [DataRow(0, 0xFFu)] // size above the data
    [DataRow(8, 0x05000000u)] // version 5
    [DataRow(36, 0u)] // no signature
    [DataRow(128, 0x10000u)] // tag table larger than the profile
    [DataRow(136, 0xFFFFFFF0u)] // tag offset outside
    [DataRow(140, 0xFFFFFFF0u)] // tag size outside
    public void DamagedHeaderOrTable_IsRejected(int offset, uint value)
    {
        byte[] data = Sample;
        IccTestProfile.U32(offset == 0 ? (uint)data.Length + 1 : value).CopyTo(data, offset);

        Assert.IsFalse(IccProfile.TryParse(data, out IccProfile? profile, out string? error));
        Assert.IsNull(profile);
        Assert.IsNotNull(error);
        IccProfileException thrown = Assert.ThrowsExactly<IccProfileException>(() => IccProfile.Parse(data));
        Assert.AreEqual("PS1407", thrown.Code.ToString());
    }

    [TestMethod]
    public void DamagedColourTags_AreRejected()
    {
        byte[][] curves =
        [
            IccTestProfile.Parametric(5, 1),
            IccTestProfile.Parametric(3, 2.4, 1),
            IccTestProfile.Parametric(1, 2.2, 0, 0),
            [.. "curv"u8, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF],
            IccTestProfile.Xyz(1, 1, 1),
            [1, 2, 3],
        ];
        foreach (byte[] curve in curves)
        {
            Assert.IsFalse(IccProfile.TryParse(IccTestProfile.Gray(curve), out _, out _));
        }
    }

    [TestMethod]
    public void AProfileAboveTheLimit_IsRejected()
    {
        byte[] data = new byte[(4 * 1024 * 1024) + 4];
        Sample.CopyTo(data, 0);
        IccTestProfile.U32((uint)data.Length).CopyTo(data, 0);

        Assert.IsFalse(IccProfile.TryParse(data, out _, out string? error));
        Assert.Contains("MaxIccProfileBytes", error);
    }

    [TestMethod]
    public void TruncatedAndMutatedProfiles_NeverThrow()
    {
        var random = new Random(3);
        foreach ((_, byte[] data) in IccTestProfile.Corpus())
        {
            for (int length = 0; length < data.Length; length++)
            {
                Assert.IsFalse(IccProfile.TryParse(data.AsSpan(0, length), out _, out _));
            }

            for (int run = 0; run < 150; run++)
            {
                byte[] copy = [.. data];
                for (int i = random.Next(1, 8); i > 0; i--)
                {
                    int at = random.Next(copy.Length);
                    copy[at] = random.Next(3) == 0 ? (byte)0xFF : (byte)random.Next(256);
                }

                if (IccProfile.TryParse(copy, out IccProfile? profile, out _))
                {
                    MatrixTrcTransform.TryCreate(profile)?.Convert([0.5f, 0.5f, 0.5f]);
                }
            }
        }
    }
}
