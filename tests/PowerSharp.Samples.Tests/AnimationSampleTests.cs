// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Reflection;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;

namespace PowerSharp.Samples.Tests;

/// <summary>The animation samples write their files, and the decks are valid against the published schemas (T20.30.02; FR-ARC-091). <c>powersharp-eng run-samples</c> compares what they print.</summary>
[TestClass]
[Requirement("FR-ARC-091")]
public sealed class AnimationSampleTests
{
    [TestMethod]
    [TestCategory(TestCategories.Schema)]
    [DataRow("BuildBullets", "bullets.pptx")]
    [DataRow("ChartBySeries", "chart.pptx")]
    [DataRow("DeckTransitions", "transitions.pptx")]
    public void Deck_IsWrittenAndValid(string sample, string file)
    {
        using var folder = new TestTempDirectory();
        _ = Assembly.Load(sample).EntryPoint!.Invoke(null, [new[] { folder.Path }]);
        byte[] deck = File.ReadAllBytes(Path.Combine(folder.Path, file));

        SchemaAssert.Valid(deck, SchemaAssert.RequireSchemas(), sample);
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void Frames_AreWritten()
    {
        using var folder = new TestTempDirectory();
        _ = Assembly.Load("ExportFrames").EntryPoint!.Invoke(null, [new[] { folder.Path }]);

        Assert.IsGreaterThan(5, Directory.GetFiles(folder.Path, "frame-*.png").Length);
    }
}
