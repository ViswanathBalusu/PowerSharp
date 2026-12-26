// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Imaging.Tests.Conformance;

/// <summary>
/// The ICC profiles of <c>tests/fixtures/imaging/icc/manifest.json</c> with the colours that Little CMS gives for them (T14.26.04, TR-IMG-009, TR-IMG-026).
/// <c>generate.py</c> beside the manifest writes both without code of PowerSharp.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMG-009")]
[Requirement("TR-IMG-026")]
public sealed class IccConformanceTests
{
    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web);

    private static readonly Lazy<Manifest> s_manifest = new(Load);

    public static IEnumerable<object[]> Profiles => s_manifest.Value.Profiles.Select(static entry => new object[] { entry.Name });

    public static IEnumerable<object[]> References => s_manifest.Value.Profiles.SelectMany(static entry => entry.References.Select(set => new object[] { entry.Name, set.Intent }));

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheCorpus_HasEveryKindOfProfile()
    {
        string[] names = [.. s_manifest.Value.Profiles.Select(static entry => entry.Name)];
        string[] expected =
        [
            "rgb-v2-gamma", "rgb-v2-table", "rgb-v4-para0", "rgb-v4-para1", "rgb-v4-para2", "rgb-v4-para3", "rgb-v4-para4", "gray-v2", "gray-v4",
            "cmyk-v2-lut16", "cmyk-v2-lut8", "cmyk-v4-lutAToB", "rgb-v2-lut16", "rgb-v4-lutAToB",
        ];
        CollectionAssert.AreEquivalent(expected, names);
    }

    [TestMethod]
    [DynamicData(nameof(Profiles))]
    public void Parse_ReportsTheSpacesTheIntentsAndTheId(string name)
    {
        Entry entry = Find(name);
        byte[] data = Convert.FromBase64String(entry.Data);
        Assert.AreEqual(entry.Sha256, Convert.ToHexStringLower(SHA256.HashData(data)));

        var profile = IccProfile.Parse(data);

        Assert.AreEqual(entry.Version, FormattableString.Invariant($"{profile.Version.Major}.{profile.Version.Minor}"));
        Assert.AreEqual(entry.Class switch { "mntr" => IccProfileClass.Display, "prtr" => IccProfileClass.Output, _ => IccProfileClass.Input }, profile.Class);
        Assert.AreEqual(Enum.Parse<IccColorSpace>(entry.ColorSpace, ignoreCase: true), profile.ColorSpace);
        Assert.AreEqual(Enum.Parse<IccColorSpace>(entry.ConnectionSpace, ignoreCase: true), profile.ConnectionSpace);
        Assert.AreEqual(entry.ColorSpace switch { "GRAY" => 1, "CMYK" => 4, _ => 3 }, profile.ComponentCount);
        Assert.AreEqual(Intent(entry.DefaultIntent), profile.DefaultIntent);
        Assert.AreEqual(entry.Id, Convert.ToHexStringLower(profile.Id.Span));
        Assert.AreEqual(name, profile.Description);
        Assert.IsFalse(profile.IsSrgbEquivalent);

        // A table for the colorimetric intent serves the absolute one too; a profile of curves serves all.
        List<IccRenderingIntent> intents = [.. entry.LutIntents.Select(Intent)];
        if (intents.Count == 0)
        {
            intents.AddRange(Enum.GetValues<IccRenderingIntent>());
        }
        else if (intents.Contains(IccRenderingIntent.MediaRelativeColorimetric))
        {
            intents.Add(IccRenderingIntent.IccAbsoluteColorimetric);
        }

        CollectionAssert.AreEquivalent(intents, profile.SupportedIntents.ToList());
    }

    [TestMethod]
    [DynamicData(nameof(References))]
    public void ConvertColor_IsWithinDeltaE1OfTheReference(string name, string intent)
    {
        Entry entry = Find(name);
        var profile = IccProfile.Parse(Convert.FromBase64String(entry.Data));
        var transform = IccTransform.ToSrgb(profile, Intent(intent));
        double[][] colors = entry.References.Single(set => set.Intent == intent).Colors;
        double worst = 0;
        foreach (double[] color in colors)
        {
            ReadOnlySpan<double> reference = color.AsSpan(profile.ComponentCount);
            var expected = new ColorF((float)(reference[0] / 255), (float)(reference[1] / 255), (float)(reference[2] / 255), 1f);

            ColorF actual = transform.ConvertColor([.. color.Take(profile.ComponentCount).Select(static value => (float)(value / 255))]);

            double difference = ColorMetrics.DeltaE2000(expected, actual);
            Assert.IsLessThanOrEqualTo(1.0, difference, $"{string.Join(' ', color)}: {actual}");
            worst = Math.Max(worst, difference);
        }

        Assert.IsGreaterThanOrEqualTo(26, colors.Length);
        TestContext.WriteLine($"{name}, {intent}: {worst:F3}");
    }

    [TestMethod]
    [DynamicData(nameof(References))]
    public void ConvertPixels_GivesTheColoursOfConvertColor(string name, string intent)
    {
        Entry entry = Find(name);
        var profile = IccProfile.Parse(Convert.FromBase64String(entry.Data));
        var transform = IccTransform.ToSrgb(profile, Intent(intent));
        int channels = profile.ComponentCount;
        byte[][] colors = [.. entry.References.Single(set => set.Intent == intent).Colors.Select(color => color.Take(channels).Select(static value => (byte)value).ToArray())];
        PixelFormat format = channels switch { 1 => PixelFormat.Gray8, 4 => PixelFormat.Cmyk32, _ => PixelFormat.Rgb24 };
        byte[] pixels = new byte[3 * colors.Length];
        byte[] wide = new byte[4 * colors.Length];

        transform.ConvertPixels([.. colors.SelectMany(static color => color)], format, pixels, PixelFormat.Rgb24, colors.Length);
        transform.ConvertPixels16([.. colors.SelectMany(static color => color).Select(static value => (ushort)(value * 257))], channels, wide, colors.Length);

        for (int i = 0; i < colors.Length; i++)
        {
            ColorF color = transform.ConvertColor([.. colors[i].Select(static value => value / 255f)]);
            float[] expected = [color.R, color.G, color.B];
            for (int c = 0; c < 3; c++)
            {
                Assert.AreEqual(expected[c] * 255, pixels[(i * 3) + c], 1.01, $"{name}, colour {i}");
                Assert.AreEqual(expected[c] * 255, wide[(i * 4) + c], 1.01, $"{name}, colour {i}");
            }
        }
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(4)]
    public void TheProfilesForSrgb_ParseAgain_AndChangeNoColour(int version)
    {
        IccProfile embedded = version == 2 ? IccProfile.SrgbV2 : IccProfile.Srgb;

        var profile = IccProfile.Parse(embedded.Data.Span);

        Assert.AreEqual(version, profile.Version.Major);
        Assert.AreEqual(IccColorSpace.Rgb, profile.ColorSpace);
        Assert.IsTrue(profile.IsSrgbEquivalent);
        var transform = IccTransform.ToSrgb(profile);
        Assert.IsTrue(transform.IsIdentity);
        byte[] pixels = new byte[3 * 4096];
        TestRandom.Create().NextBytes(pixels);
        byte[] result = new byte[pixels.Length];
        transform.ConvertPixels(pixels, PixelFormat.Rgb24, result, PixelFormat.Rgb24, 4096);
        CollectionAssert.AreEqual(pixels, result);
    }

    private static Entry Find(string name)
    {
        return s_manifest.Value.Profiles.Single(entry => entry.Name == name);
    }

    private static IccRenderingIntent Intent(string name)
    {
        return Enum.Parse<IccRenderingIntent>(name, ignoreCase: true);
    }

    private static Manifest Load()
    {
        string path = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "fixtures", "imaging", "icc", "manifest.json");
        return JsonSerializer.Deserialize<Manifest>(File.ReadAllBytes(path), s_json)!;
    }

    private sealed record Manifest(Entry[] Profiles);

    private sealed record Entry(
        string Name,
        string Version,
        string Class,
        string ColorSpace,
        string ConnectionSpace,
        string DefaultIntent,
        string[] LutIntents,
        string Id,
        string Sha256,
        string Data,
        ReferenceSet[] References);

    private sealed record ReferenceSet(string Intent, double[][] Colors);
}
