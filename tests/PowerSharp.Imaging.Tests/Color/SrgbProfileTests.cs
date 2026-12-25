// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-621")]
[Requirement("TR-IMG-026")]
public sealed class SrgbProfileTests
{
    private static string SourceFile(int version, [CallerFilePath] string path = "")
    {
        return Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "..", "src", "PowerSharp.Imaging", "Color", "Resources", $"sRGB-v{version}.icc");
    }

    [TestMethod]
    [DataRow(4, "ABF3829AFE46500FDCB2146264BE389E78C25AFCD6F645EEB7795D718BAC32FC")]
    [DataRow(2, "7C3A70A1EF60C79CCDA3A1B5FCB16609244D75ABD0764527E7FBE69C464EBB5C")]
    public void TheEmbeddedFile_IsTheOutputOfTheBuilder(int version, string sha256)
    {
        byte[] built = SrgbProfileBuilder.Build(version);
        if (Environment.GetEnvironmentVariable("POWERSHARP_UPDATE_GOLDEN") == "1")
        {
            _ = Directory.CreateDirectory(Path.GetDirectoryName(SourceFile(version))!);
            File.WriteAllBytes(SourceFile(version), built);
        }

        Assert.AreEqual(sha256, Convert.ToHexString(SHA256.HashData(built)));
        CollectionAssert.AreEqual(built, (version == 4 ? IccProfile.Srgb : IccProfile.SrgbV2).Data.ToArray());
    }

    [TestMethod]
    [DataRow(4)]
    [DataRow(2)]
    public void TheProfile_DescribesSrgb(int version)
    {
        IccProfile profile = version == 4 ? IccProfile.Srgb : IccProfile.SrgbV2;

        Assert.AreEqual(new IccVersion(version, 4, 0), profile.Version);
        Assert.AreEqual(IccProfileClass.Display, profile.Class);
        Assert.AreEqual(IccColorSpace.Rgb, profile.ColorSpace);
        Assert.AreEqual(IccColorSpace.Xyz, profile.ConnectionSpace);
        Assert.HasCount(4, profile.SupportedIntents);
        Assert.AreEqual($"PowerSharp sRGB v{version}", profile.Description);
        Assert.AreEqual("Copyright (c) PowerSharp contributors. Licensed under the MIT license.", profile.Copyright);
        Assert.HasCount(9, profile.ChromaticAdaptation!);
        Assert.AreEqual(0, profile.Data.Length % 4);

        // The D50 colorants that the common sRGB profiles state.
        double[] expected = [0.4361, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7141];
        for (int i = 0; i < 3; i++)
        {
            Assert.AreEqual(expected[i * 3], profile.Colorants![i].X, 0.0005);
            Assert.AreEqual(expected[(i * 3) + 1], profile.Colorants[i].Y, 0.0005);
            Assert.AreEqual(expected[(i * 3) + 2], profile.Colorants[i].Z, 0.0005);
        }

        // sRGB 0.5 is linear 0.21404.
        Assert.AreEqual(0.21404f, profile.ColorCurves![0].Evaluate(0.5f), 0.0001f);
        Assert.IsTrue(profile.IsSrgbEquivalent);
        var transform = IccTransform.ToSrgb(profile);
        Assert.IsTrue(transform.IsIdentity);
        Assert.AreEqual(new ColorF(0.1f, 0.5f, 0.9f, 1f), transform.ConvertColor([0.1f, 0.5f, 0.9f]));

        // Without the short cut the profile converts to itself as well.
        (float r, float g, float b) = MatrixTrcTransform.TryCreate(profile)!.Convert([0.1f, 0.5f, 0.9f]);
        Assert.AreEqual(0.1f, r, 0.001f);
        Assert.AreEqual(0.5f, g, 0.001f);
        Assert.AreEqual(0.9f, b, 0.001f);
    }

    [TestMethod]
    public void TheProfileId_IsTheMd5OfTheProfileWithoutFlagsIntentAndId()
    {
        byte[] data = IccProfile.Srgb.Data.ToArray();
        data.AsSpan(44, 4).Clear();
        data.AsSpan(64, 4).Clear();
        data.AsSpan(84, 16).Clear();

#pragma warning disable CA5351 // ICC.1:2022 section 7.2.18 defines the ID as an MD5.
        CollectionAssert.AreEqual(MD5.HashData(data), IccProfile.Srgb.Id.ToArray());
#pragma warning restore CA5351

        // The header of version 2 reserves these bytes.
        Assert.IsTrue(IccProfile.SrgbV2.Id.IsEmpty);
    }
}
