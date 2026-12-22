// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>The parts of decorations at words and letters (T24.16.05, FR-SCN-502).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-502")]
public sealed class DecorationSplitterTests
{
    /// <summary>Two dashes, of which the first one crosses the cut at 10.</summary>
    [TestMethod]
    public void Dashes_AreCutWhereTheyCross()
    {
        var path = new PathBuilder()
            .MoveTo(new(0, 0)).LineTo(new(12, 0)).LineTo(new(12, 1)).LineTo(new(0, 1)).Close()
            .MoveTo(new(14, 0)).LineTo(new(20, 0)).LineTo(new(20, 1)).LineTo(new(14, 1)).Close()
            .ToPath();

        TextSegment[] segments = Split(path, false);

        Assert.AreEqual((1, 0f, 10f), Describe(segments[0]));
        Assert.AreEqual((2, 10f, 20f), Describe(segments[1]));
    }

    /// <summary>A line from (0, 0) down to (20, 20) is at (10, 10) where it is cut.</summary>
    [TestMethod]
    public void OpenLines_KeepTheirSlope()
    {
        TextSegment[] segments = Split(new PathBuilder().MoveTo(new(0, 0)).LineTo(new(20, 20)).ToPath(), true);

        CollectionAssert.AreEqual(new Vector2[] { new(0, 0), new(10, 10) }, segments[0].Decorations.Single().Outline.Points.ToArray());
        CollectionAssert.AreEqual(new Vector2[] { new(10, 10), new(20, 20) }, segments[1].Decorations.Single().Outline.Points.ToArray());
    }

    [TestMethod]
    public void ADecorationOfOnePart_IsNotCut()
    {
        var path = new PathBuilder().MoveTo(new(0, 0)).LineTo(new(10, 0)).LineTo(new(10, 1)).LineTo(new(0, 1)).Close().ToPath();

        TextSegment[] segments = Split(path, false);

        Assert.AreSame(path, segments[0].Decorations.Single().Outline);
        Assert.IsEmpty(segments[1].Decorations);
    }

    private static (int Subpaths, float Left, float Right) Describe(TextSegment segment)
    {
        Path outline = segment.Decorations.Single().Outline;
        return (outline.SubpathCount, outline.Bounds.Left, outline.Bounds.Right);
    }

    private static TextSegment[] Split(Path path, bool isHairline)
    {
        TextSegment[] segments =
        [
            new() { Unit = new TextUnit(0, 0, 0..1, null), Line = 0, Left = 0, Right = 10 },
            new() { Unit = new TextUnit(1, 0, 1..2, null), Line = 0, Left = 10, Right = 20 },
        ];
        DecorationSplitter.Split(new TextDecoration(TextDecorationKind.Underline, 0, 0, 0, path) { IsHairline = isHairline }, [.. segments]);
        return segments;
    }
}
