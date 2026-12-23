// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Benchmarks.Raster;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Raster.Output;

/// <summary>The 5-slide dry run of the throughput benchmark (T25.16.05); the sources of the benchmark are compiled into this project.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-RAS-007")]
public sealed class DeckThroughputDryRunTests
{
    [TestMethod]
    public void TheDeck_HasTheShapesPicturesAndGlyphsOfATypicalSlide()
    {
        using Presentation presentation = BenchmarkDeck.Create(2, seed: 7);

        foreach (Slide slide in presentation.Slides)
        {
            Assert.AreEqual(BenchmarkDeck.ShapesPerSlide, slide.Shapes.Shapes.Count);
            Assert.AreEqual(BenchmarkDeck.PicturesPerSlide, slide.Shapes.Shapes.OfType<PowerSharp.Pictures.PictureFrame>().Count());
        }
    }

    [TestMethod]
    public void FiveSlides_AreWritten_AndTimed()
    {
        DeckThroughputResult result = DeckThroughputBenchmarks.Measure(slideCount: 5, width: 480);

        Assert.AreEqual(5, result.Pages);
        Assert.IsGreaterThan(0L, result.Bytes);
        Assert.IsGreaterThan(TimeSpan.Zero, result.Rasterization);
        Assert.IsGreaterThan(TimeSpan.Zero, result.SceneBuilding);
        Assert.IsGreaterThan(0.0, result.PagesPerSecond);
    }
}
