// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Testing;

namespace PowerSharp.Samples.Tests;

/// <summary>The rendering samples run without a screen and write their pages (T24.29.02). <c>powersharp-eng run-samples</c> compares what they print.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-SCN-492")]
[Requirement("FR-SCN-403")]
public sealed class RenderingSamplesTests
{
    [TestMethod]
    [DataRow("NotesPages", "notes-1.png notes-2.png notes-3.png")]
    [DataRow("Handouts", "handout-1.png handout-2.png")]
    [DataRow("ShapeImages", "Appearance.png Frame.png Shape.png Slide.png")]
    public void Sample_WritesItsPictures(string sample, string names)
    {
        using var folder = new TestTempDirectory();
        Run(sample, folder.Path);

        string[] files = [.. Directory.GetFiles(folder.Path).Select(Path.GetFileName).Order(StringComparer.Ordinal)!];
        CollectionAssert.AreEqual(names.Split(' '), files);
        foreach (string name in files)
        {
            Assert.IsGreaterThan(0, Imaging.RasterImage.Decode(File.ReadAllBytes(Path.Combine(folder.Path, name))).Width);
        }
    }

    [TestMethod]
    public void TaggedScene_WritesTheStructure()
    {
        using var folder = new TestTempDirectory();
        Run("TaggedScene", folder.Path);

        string structure = File.ReadAllText(Path.Combine(folder.Path, "structure.txt"));
        StringAssert.Contains(structure, "H1");
        StringAssert.Contains(structure, "Figure: A large green dot");
    }

    private static void Run(string sample, string folder)
    {
        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { folder }]);
    }
}
