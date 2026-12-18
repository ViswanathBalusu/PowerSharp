// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;
using ImageInterpolation = PowerSharp.Graphics.Images.ImageInterpolation;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the rendering hints (T14.19.06, FR-IMG-527; spec 14 section 6.9.6): <c>shape-rendering: crispEdges</c> turns antialiasing off
/// for the clips that the display list lets a hint reach (<c>PushClip</c> has the flag, a fill or stroke has none), and
/// <c>image-rendering: pixelated</c> selects nearest-neighbour sampling. The tests assert the flags that are emitted, in the canonical
/// text of docs/formats/psdl-text.md (a clip written <c>aliased</c> is not antialiased, one written <c>antialias</c> is).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-527")]
public sealed class SvgRenderingHintTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private static string Render(string body, string rootAttributes = "width=\"100\" height=\"100\" overflow=\"visible\"")
    {
        string xml = $"<svg xmlns=\"{Ns}\" {rootAttributes}>{body}</svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        new SvgRenderTree(document, new SvgRenderOptions(), new DiagnosticsReporter(new CollectingDiagnosticsSink())).Render(builder);
        string[] lines = DisplayListTextWriter.ToText(builder.Build()).Split('\n');
        return string.Join('\n', lines[4..]);
    }

    private static SvgStyle StyleOf(string attributes, string rootAttributes = "")
    {
        string xml = $"<svg xmlns=\"{Ns}\" {rootAttributes}><rect id=\"r\" {attributes}/></svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var cascade = Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None));
        return cascade.GetStyle(document.GetElementById("r")!);
    }

    // ---- shape-rendering on clips ----

    [TestMethod]
    public void ClipPath_OfACrispChild_PushesAClipWithoutAntialiasing()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" shape-rendering=\"crispEdges\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.StartsWith("path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z\nPushClip path1 NonZero aliased\n", actual);
    }

    [TestMethod]
    public void ClipPath_OfAnOrdinaryChild_KeepsAntialiasing()
    {
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\" shape-rendering=\"geometricPrecision\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.StartsWith("path1 = M 10 10 L 30 10 L 30 30 L 10 30 Z\nPushClip path1 NonZero antialias\n", actual);
    }

    [TestMethod]
    public void ClipPath_InheritsTheHintFromItsAncestors()
    {
        // shape-rendering is inherited, so it reaches the children of the clipPath from the root.
        string actual = Render(
            "<clipPath id=\"c\"><rect x=\"10\" y=\"10\" width=\"20\" height=\"20\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>",
            "width=\"100\" height=\"100\" overflow=\"visible\" shape-rendering=\"crispEdges\"");
        Assert.Contains("PushClip path1 NonZero aliased\n", actual);
    }

    [TestMethod]
    public void ClipPath_OfCombinedRectangles_IsCrispOnlyWhenAllChildrenAre()
    {
        const string Crisp = "shape-rendering=\"crispEdges\"";
        string both = Render(
            $"<clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" {Crisp}/><rect x=\"20\" y=\"0\" width=\"10\" height=\"10\" {Crisp}/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.Contains("PushClip path1 NonZero aliased\n", both);
        string mixed = Render(
            $"<clipPath id=\"c\"><rect x=\"0\" y=\"0\" width=\"10\" height=\"10\" {Crisp}/><rect x=\"20\" y=\"0\" width=\"10\" height=\"10\"/></clipPath>"
            + "<rect width=\"50\" height=\"50\" clip-path=\"url(#c)\"/>");
        Assert.Contains("PushClip path1 NonZero antialias\n", mixed);
    }

    // ---- shape-rendering on viewport clips ----

    [TestMethod]
    public void RootViewport_WithCrispEdges_ClipsWithoutAntialiasing()
    {
        string crisp = Render(string.Empty, "width=\"100\" height=\"100\" shape-rendering=\"crispEdges\"");
        Assert.StartsWith("path1 = M 0 0 L 100 0 L 100 100 L 0 100 Z\nPushClip path1 NonZero aliased\n", crisp);
        string ordinary = Render(string.Empty, "width=\"100\" height=\"100\"");
        Assert.StartsWith("path1 = M 0 0 L 100 0 L 100 100 L 0 100 Z\nPushClip path1 NonZero antialias\n", ordinary);
    }

    [TestMethod]
    public void NestedSvg_WithCrispEdges_ClipsWithoutAntialiasing()
    {
        string actual = Render(
            "<svg x=\"10\" y=\"10\" width=\"20\" height=\"20\" shape-rendering=\"crispEdges\"><rect width=\"5\" height=\"5\"/></svg>");
        Assert.Contains("PushClip path1 NonZero aliased\n", actual);
    }

    // ---- the keyword ----

    [TestMethod]
    [DataRow("crispEdges", false)]
    [DataRow("CRISPEDGES", false)]
    [DataRow("auto", true)]
    [DataRow("optimizeSpeed", true)]
    [DataRow("geometricPrecision", true)]
    [DataRow("nonsense", true)]
    public void IsAntialiased_OnlyCrispEdgesTurnsItOff(string value, bool expected)
    {
        Assert.AreEqual(expected, SvgRenderingHints.IsAntialiased(StyleOf($"shape-rendering=\"{value}\"")));
    }

    [TestMethod]
    public void IsAntialiased_DefaultsToTrue()
    {
        Assert.IsTrue(SvgRenderingHints.IsAntialiased(StyleOf(string.Empty)));
    }

    // ---- image-rendering ----

    [TestMethod]
    [DataRow("pixelated", ImageInterpolation.Nearest)]
    [DataRow("crisp-edges", ImageInterpolation.Nearest)]
    [DataRow("optimizeSpeed", ImageInterpolation.Nearest)]
    [DataRow("auto", ImageInterpolation.Bilinear)]
    [DataRow("optimizeQuality", ImageInterpolation.Bicubic)]
    [DataRow("high-quality", ImageInterpolation.HighQuality)]
    public void GetInterpolation_ReadsImageRendering(string value, ImageInterpolation expected)
    {
        Assert.AreEqual(expected, SvgRenderingHints.GetInterpolation(StyleOf($"image-rendering=\"{value}\"")));
    }

    [TestMethod]
    public void GetInterpolation_InheritsAndTheImagePlacementCarriesIt()
    {
        SvgStyle inherited = StyleOf(string.Empty, "image-rendering=\"pixelated\"");
        Assert.AreEqual(ImageInterpolation.Nearest, SvgRenderingHints.GetInterpolation(inherited));

        string xml = $"<svg xmlns=\"{Ns}\" style=\"image-rendering: pixelated\"><image id=\"i\" href=\"x.png\" width=\"10\" height=\"10\"/></svg>";
        var document = SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
        var cascade = Cascade.Create(document, null, new CancellationCheckpoint(CancellationToken.None));
        SvgElement image = document.GetElementById("i")!;
        SvgImagePlacement placement = SvgImageElement.Place(image, cascade.GetStyle(image), new SvgLengthContext(16.0, 100.0, 100.0), 4.0, 4.0);
        Assert.AreEqual(ImageInterpolation.Nearest, placement.Interpolation);
    }
}
