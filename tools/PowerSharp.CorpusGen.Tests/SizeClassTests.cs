// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.CorpusGen.Tests;

/// <summary>XS to M are generated here; L and XL take hundreds of megabytes and are checked by their description only.</summary>
[TestClass]
public sealed class SizeClassTests
{
    private static readonly int[] s_slides = [1, 10, 50, 300, 2000];
    private static readonly int[] s_pictures = [2, 10, 30, 200, 500];
    private static readonly int[] s_videos = [0, 0, 1, 3, 0];

    [TestMethod]
    public void All_Classes_MatchTheTableOfTheSpec()
    {
        CollectionAssert.AreEqual(s_slides, SizeClasses.All.Select(spec => spec.Slides).ToArray());
        CollectionAssert.AreEqual(s_pictures, SizeClasses.All.Select(spec => spec.Pictures).ToArray());
        CollectionAssert.AreEqual(s_videos, SizeClasses.All.Select(spec => spec.Videos).ToArray());
    }

    [TestMethod]
    [DataRow(SizeClass.XS)]
    [DataRow(SizeClass.S)]
    [DataRow(SizeClass.M)]
    public void Generate_Deck_HasTheSlidesMediaAndSizeOfItsClass(SizeClass size)
    {
        SizeClassSpec spec = SizeClasses.For(size);
        byte[] deck = CorpusGenerator.Generate(size);

        using var presentation = Presentation.Load(deck);
        Shape[] shapes = [.. presentation.Slides.SelectMany(slide => slide.Shapes.Shapes)];
        Assert.AreEqual(spec.Slides, presentation.Slides.Count);
        Assert.IsTrue(presentation.Slides.All(slide => slide.Shapes.Shapes.Count == TypicalSlide.ShapeCount));
        // The videos share one neutral poster picture.
        Assert.AreEqual(spec.Pictures + Math.Min(spec.Videos, 1), presentation.Images.Count);
        Assert.AreEqual(spec.Videos, presentation.Media.Count);
        Assert.AreEqual(spec.Charts, shapes.OfType<ChartFrame>().Count());
        Assert.AreEqual(spec.Tables, shapes.Count(shape => shape.Kind == ShapeKind.Table));
        Assert.AreEqual(spec.SmartArt, shapes.OfType<SmartArtFrame>().Count());
        Assert.AreEqual(spec.Notes ? spec.Slides : 0, presentation.Slides.Count(slide => slide.Notes is not null));
        long target = spec.ApproximateBytes;
        Assert.IsTrue(deck.Length > target * 3 / 4 && deck.Length < target * 5 / 4, $"{size}: {deck.Length} bytes for about {target}");
    }
}
