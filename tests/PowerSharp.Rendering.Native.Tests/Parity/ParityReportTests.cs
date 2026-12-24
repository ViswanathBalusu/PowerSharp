// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Conversion.Tests.Text;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>The report of the parity suite for pictures with known differences (T26.13.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-NAT-002")]
[Requirement("TR-NAT-004")]
public sealed class ParityReportTests
{
    private const int Side = 40;

    // The page of another size has no picture.
    private static readonly string[] s_files = ["parity-report.json", "parity-report.md", "scene_far-0-96-difference.png", "scene_noise-0-96-difference.png"];

    [TestMethod]
    public void Add_EqualPictures_PassWithoutADifference()
    {
        ParityEntry entry = Report().Add("scene:equal", 0, 96, Picture(), Picture());

        Assert.AreEqual(new ParityEntry("scene:equal", 0, 96, 1, 0, entry.Ssim, null, true, null), entry);
        Assert.AreEqual(1.0, entry.Ssim, 1e-9);
    }

    [TestMethod]
    public void Add_OnePixelOff_NamesItAndItsSize()
    {
        ParityEntry entry = Report().Add("scene:one", 3, 72, Picture(), Picture((7, 5, 3)));

        Assert.AreEqual(new ParityPixel(7, 5), entry.FirstDifference);
        Assert.AreEqual(3, entry.MaxDifference);
        Assert.AreEqual(1 - (1.0 / (Side * Side)), entry.ShareWithin2, 1e-12);
        Assert.IsTrue(entry.Passed, entry.Message);
    }

    [TestMethod]
    public void Add_OneFarPixelOrOtherSize_Fails()
    {
        ParityReport report = Report();

        Assert.IsFalse(report.Add("scene:far", 0, 96, Picture(), Picture((1, 0, 17))).Passed);
        ParityEntry size = report.Add("scene:size", 0, 96, Picture(), new RgbaImage(Side, Side + 1));

        Assert.IsFalse(size.Passed);
        Assert.AreEqual((0.0, 0.0, 255), (size.Ssim, size.ShareWithin2, size.MaxDifference));
    }

    [TestMethod]
    public void ToJson_EveryKindOfPage_IsValidAgainstTheSchema()
    {
        ParityReport report = Filled();
        string schema = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "tests", "PowerSharp.Rendering.Native.Tests", "Parity", "parity-report.schema.json");
        using var rules = JsonDocument.Parse(File.ReadAllText(schema));
        using var json = JsonDocument.Parse(report.ToJson());

        IReadOnlyList<string> errors = new JsonSchemaSubset(rules.RootElement).Validate(json.RootElement);

        Assert.IsEmpty(errors, string.Join(Environment.NewLine, errors));
        Assert.AreEqual("linux-x64", json.RootElement.GetProperty("rid").GetString());
        Assert.AreEqual("0123456789abcdef", json.RootElement.GetProperty("commit").GetString());
        Assert.AreEqual(report.Pages.Count, json.RootElement.GetProperty("pages").GetArrayLength());
        JsonElement far = json.RootElement.GetProperty("pages")[1];
        Assert.AreEqual(1, far.GetProperty("firstDifference").GetProperty("x").GetInt32());
        Assert.IsFalse(far.GetProperty("passed").GetBoolean());
    }

    [TestMethod]
    public void ToMarkdown_SeveralPages_HasTheLowestSsimFirst()
    {
        ParityReport report = Filled();

        string[] rows = [.. report.ToMarkdown().Split('\n').Where(static line => line.StartsWith("| scene:", StringComparison.Ordinal))];

        string[] expected = [.. report.Pages.OrderBy(static page => page.Ssim).ThenBy(static page => page.Corpus, StringComparer.Ordinal).Select(static page => page.Corpus)];
        CollectionAssert.AreEqual(expected, rows.Select(static row => row.Split(' ')[1]).ToArray());
        Assert.AreEqual("scene:size", expected[0]);
        StringAssert.Contains(report.ToMarkdown(), "1 of 4 pages passed, 3 failed");
    }

    [TestMethod]
    public void Write_FailingPages_GetAnAmplifiedPicture()
    {
        string folder = Path.Combine(Path.GetTempPath(), "powersharp-parity-" + Guid.NewGuid().ToString("N"));
        try
        {
            IReadOnlyList<string> files = Filled().Write(folder);

            string[] names = [.. files.Select(static file => Path.GetFileName(file)!)];
            CollectionAssert.AreEqual(s_files, names);
            Assert.IsTrue(files.All(File.Exists));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void Amplify_Differences_AreMultipliedAndClamped()
    {
        RgbaImage image = ParityReport.Amplify(Picture(), Picture((0, 0, 3), (1, 0, 17)));

        CollectionAssert.AreEqual(new byte[] { 48, 0, 0, 255, 255, 0, 0, 255, 0, 0, 0, 255 }, image.Pixels[..12]);
    }

    private static ParityReport Report()
    {
        return new ParityReport("linux-x64", "0123456789abcdef");
    }

    private static ParityReport Filled()
    {
        ParityReport report = Report();
        _ = report.Add("scene:equal", 0, 96, Picture(), Picture());
        _ = report.Add("scene:far", 0, 96, Picture(), Picture((1, 0, 17)));
        _ = report.Add("scene:noise", 0, 96, Picture(), Picture([.. Enumerable.Range(0, Side).Select(static i => (i, i, 90))]));
        _ = report.Add("scene:size", 0, 96, Picture(), new RgbaImage(Side, Side + 1));
        return report;
    }

    // Opaque gray, with the red of some pixels raised.
    private static RgbaImage Picture(params (int X, int Y, int Red)[] changes)
    {
        var image = new RgbaImage(Side, Side);
        image.Pixels.AsSpan().Fill(100);
        for (int i = 3; i < image.Pixels.Length; i += 4)
        {
            image.Pixels[i] = byte.MaxValue;
        }

        foreach ((int x, int y, int red) in changes)
        {
            image.Pixels[((y * Side) + x) * 4] += (byte)red;
        }

        return image;
    }
}
