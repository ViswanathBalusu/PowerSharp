// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Color;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-613")]
[Requirement("FR-IMG-614")]
public sealed class SrgbDetectionTests
{
    // The D50 colorants that the common sRGB profiles state.
    private static readonly double[] s_srgb = [0.4361, 0.2225, 0.0139, 0.3851, 0.7169, 0.0971, 0.1431, 0.0606, 0.7141];

    private static byte[] SrgbCurve => IccTestProfile.Parametric(3, 2.4, 1 / 1.055, 0.055 / 1.055, 1 / 12.92, 0.04045);

    private static byte[] SrgbTable(int entries)
    {
        ushort[] table = new ushort[entries];
        for (int i = 0; i < entries; i++)
        {
            double x = i / (double)(entries - 1);
            table[i] = (ushort)System.Math.Round(65535 * (x <= 0.04045 ? x / 12.92 : System.Math.Pow((x + 0.055) / 1.055, 2.4)));
        }

        return IccTestProfile.Curve(table);
    }

    private static bool IsSrgb(double[] colorants, byte[] curve, int major = 4)
    {
        var profile = IccProfile.Parse(IccTestProfile.Rgb(colorants, curve, major));
        Assert.AreEqual(profile.IsSrgbEquivalent, IccTransform.ToSrgb(profile).IsIdentity);
        return profile.IsSrgbEquivalent;
    }

    [TestMethod]
    public void CommonVariantsOfSrgb_AreDetected()
    {
        Assert.IsTrue(IsSrgb(s_srgb, SrgbCurve));
        Assert.IsTrue(IsSrgb(s_srgb, SrgbTable(1024), 2));
        Assert.IsTrue(IsSrgb(s_srgb, SrgbTable(4096), 2));
        Assert.IsTrue(IsSrgb([.. s_srgb.Select(static v => v + 0.001)], SrgbCurve));
    }

    [TestMethod]
    public void NearMisses_AreNotSrgb()
    {
        Assert.IsFalse(IsSrgb(s_srgb, IccTestProfile.Curve(563)), "gamma 2.2");
        Assert.IsFalse(IsSrgb(s_srgb, IccTestProfile.Curve()), "linear");
        Assert.IsFalse(IsSrgb(IccTestProfile.WideGamut, SrgbCurve), "wide gamut");
        Assert.IsFalse(IsSrgb(IccTestProfile.SecondGamut, SrgbCurve), "second gamut");
        Assert.IsFalse(IsSrgb([0.4421, .. s_srgb.Skip(1)], SrgbCurve), "red X off by 0.006");

        // Every colorant is within the tolerance, but the white is not.
        Assert.IsFalse(IsSrgb([.. s_srgb.Select(static (v, i) => i % 3 == 0 ? v + 0.004 : v)], SrgbCurve), "white");
    }

    [TestMethod]
    public void AGrayProfileWithTheSrgbCurve_NeedsNoConversion_ButIsNotSrgb()
    {
        var gray = IccProfile.Parse(IccTestProfile.Gray(SrgbCurve));

        Assert.IsFalse(gray.IsSrgbEquivalent);
        Assert.IsTrue(IccTransform.ToSrgb(gray).IsIdentity);
        Assert.IsFalse(IccTransform.ToSrgb(IccProfile.Parse(IccTestProfile.Gray(IccTestProfile.Curve(461)))).IsIdentity);
    }

    [TestMethod]
    public void ManyThreads_BuildOneTransformOnce()
    {
        var cache = new IccTransformCache(4);
        byte[] data = IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(563));
        int built = 0;
        var transforms = new IccTransform?[64];

        _ = Parallel.For(0, transforms.Length, i =>
            transforms[i] = cache.GetOrCreate(IccProfile.Parse(data), IccRenderingIntent.Perceptual, (profile, used) =>
            {
                _ = Interlocked.Increment(ref built);
                return IccTransform.ToSrgb(profile, used);
            }));

        Assert.AreEqual(1, built);
        Assert.IsTrue(transforms.All(t => ReferenceEquals(t, transforms[0])));
        Assert.AreSame(IccTransform.ToSrgb(IccProfile.Parse(data)), IccTransform.ToSrgb(IccProfile.Parse(data)));
    }

    [TestMethod]
    public void TheCache_DropsTheLeastRecentlyUsedAndTellsIntentsApart()
    {
        var cache = new IccTransformCache(2);
        IccProfile[] profiles = [.. ((ushort[])[500, 520, 540]).Select(static g => IccProfile.Parse(IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(g))))];
        int built = 0;
        void Use(int index, IccRenderingIntent intent = IccRenderingIntent.Perceptual)
        {
            _ = cache.GetOrCreate(profiles[index], intent, (profile, used) =>
            {
                built++;
                return IccTransform.ToSrgb(profile, used);
            });
        }

        Use(0);
        Use(1);
        Use(0);
        Use(2);
        Assert.AreEqual(3, built);
        Assert.AreEqual(2, cache.Count);
        Use(0);
        Assert.AreEqual(3, built, "0 was used after 1");
        Use(1);
        Assert.AreEqual(4, built, "1 was dropped");
        Use(1, IccRenderingIntent.Saturation);
        Assert.AreEqual(5, built);
    }

    // Nothing checks the ID of a header, so two profiles can state the same one.
    [TestMethod]
    public void ProfilesThatStateTheSameId_HaveTheirOwnTransforms()
    {
        byte[] first = IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(563));
        byte[] second = IccTestProfile.Rgb(IccTestProfile.WideGamut, IccTestProfile.Curve(256));
        first[84] = second[84] = 9;

        Assert.AreNotEqual(
            IccTransform.ToSrgb(IccProfile.Parse(first)).ConvertColor([0.5f, 0.5f, 0.5f]),
            IccTransform.ToSrgb(IccProfile.Parse(second)).ConvertColor([0.5f, 0.5f, 0.5f]));
    }
}
