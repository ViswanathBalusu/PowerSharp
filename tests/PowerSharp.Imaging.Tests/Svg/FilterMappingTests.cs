// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Debug;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Svg;
using PowerSharp.Imaging.Svg.Css;
using PowerSharp.Imaging.Svg.Filters;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Progress;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Svg;

/// <summary>
/// Tests of the mapping of filter chains to display-list effects (T14.19.04, FR-IMG-520; spec 14 section 6.9.10): a blur of
/// <c>SourceGraphic</c> becomes a <see cref="BlurEffect"/> and <c>feDropShadow</c> and the classic shadow chain an
/// <see cref="OuterShadowEffect"/>, drawn as a layer around the content and clipped to the filter region, with no rasterizer; every other
/// graph, and a recognized chain that an effect cannot reproduce here, is evaluated in pixels through the injected rasterizer. Expected
/// values are worked out by hand: the effect radius is twice the standard deviation, the distance and direction come from (dx, dy).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-520")]
public sealed class FilterMappingTests
{
    private const string Ns = "http://www.w3.org/2000/svg";

    private static readonly CancellationToken s_none = CancellationToken.None;

    private static readonly string[] s_ps1410 = ["PS1410"];

    // A 40 × 20 rectangle at (10, 10): the default filter region is x 6, y 8, 48 × 24 user units.
    private const string Square = "<rect x=\"10\" y=\"10\" width=\"40\" height=\"20\"";

    private static SvgDocument Load(string body)
    {
        string xml = $"<svg xmlns=\"{Ns}\" width=\"100\" height=\"100\" overflow=\"visible\">{body}</svg>";
        return SvgDocument.Load(Encoding.UTF8.GetBytes(xml), new SvgLoadOptions());
    }

    private static SvgFilterGraph Graph(string primitives, string attributes = "")
    {
        SvgDocument document = Load($"<defs><filter id=\"f\" {attributes}>{primitives}</filter></defs>");
        var cascade = Cascade.Create(document, new DiagnosticsReporter(new CollectingDiagnosticsSink()), new CancellationCheckpoint(s_none));
        return SvgFilterGraph.Create(document.GetElementById("f")!, cascade);
    }

    private static FilterEffectChain? Recognize(string primitives)
    {
        return FilterEffectMapper.Recognize(Graph(primitives));
    }

    private static SvgFilterEffect Create(string primitives, FilterRegion region, Matrix3x2 transform, bool expected = true)
    {
        FilterEffectChain? chain = Recognize(primitives);
        Assert.IsNotNull(chain);
        Assert.AreEqual(expected, FilterEffectMapper.TryCreate(chain, region, transform, out SvgFilterEffect effect));
        return effect;
    }

    private static readonly FilterRegion s_region = new(6.0, 8.0, 48.0, 24.0, false, null);

    // ---- recognizing chains ----

    [TestMethod]
    public void Recognize_BlurOfSourceGraphic_IsABlur()
    {
        FilterEffectChain? chain = Recognize("<feGaussianBlur stdDeviation=\"3\"/>");
        Assert.IsNotNull(chain);
        Assert.AreEqual(FilterEffectChainKind.Blur, chain.Kind);

        // An explicit in="SourceGraphic" is the same.
        Assert.AreEqual(FilterEffectChainKind.Blur, Recognize("<feGaussianBlur in=\"SourceGraphic\" stdDeviation=\"3\"/>")?.Kind);
    }

    [TestMethod]
    public void Recognize_DropShadowAndTheShadowChains_AreShadows()
    {
        Assert.AreEqual(FilterEffectChainKind.Shadow, Recognize("<feDropShadow dx=\"2\" dy=\"2\"/>")?.Kind);

        // SourceAlpha → blur → offset → merge under SourceGraphic.
        FilterEffectChain? chain = Recognize(
            "<feGaussianBlur in=\"SourceAlpha\" stdDeviation=\"2\" result=\"b\"/><feOffset in=\"b\" dx=\"3\" dy=\"4\" result=\"o\"/>"
            + "<feMerge><feMergeNode in=\"o\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>");
        Assert.IsNotNull(chain);
        Assert.AreEqual(FilterEffectChainKind.Shadow, chain.Kind);
        Assert.IsNotNull(chain.Blur);
        Assert.IsNotNull(chain.Offset);
        Assert.IsNull(chain.Flood);

        // Offset first, then blur, coloured by a flood "in" the result, and SourceGraphic composited over it.
        chain = Recognize(
            "<feOffset in=\"SourceGraphic\" dx=\"3\" dy=\"4\" result=\"o\"/><feGaussianBlur in=\"o\" stdDeviation=\"2\" result=\"b\"/>"
            + "<feFlood flood-color=\"red\" result=\"c\"/><feComposite in=\"c\" in2=\"b\" operator=\"in\" result=\"s\"/>"
            + "<feComposite in=\"SourceGraphic\" in2=\"s\" operator=\"over\"/>");
        Assert.IsNotNull(chain);
        Assert.AreEqual(FilterEffectChainKind.Shadow, chain.Kind);
        Assert.IsNotNull(chain.Flood);

        // Offset alone (a hard shadow).
        Assert.AreEqual(
            FilterEffectChainKind.Shadow,
            Recognize("<feOffset in=\"SourceAlpha\" dx=\"3\" dy=\"4\" result=\"o\"/><feMerge><feMergeNode in=\"o\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>")?.Kind);
    }

    [TestMethod]
    public void Recognize_OtherGraphs_AreNotChains()
    {
        // A subregion clips the result; an edge mode other than none wraps or duplicates; a blur of SourceAlpha alone drops the colour.
        Assert.IsNull(Recognize("<feGaussianBlur stdDeviation=\"3\" x=\"0\"/>"));
        Assert.IsNull(Recognize("<feGaussianBlur stdDeviation=\"3\" edgeMode=\"wrap\"/>"));
        Assert.IsNull(Recognize("<feGaussianBlur in=\"SourceAlpha\" stdDeviation=\"3\"/>"));
        Assert.IsNull(Recognize("<feOffset dx=\"3\"/>"));

        // A shadow from SourceGraphic without a flood would keep the colours of the element.
        Assert.IsNull(Recognize("<feOffset dx=\"3\" result=\"o\"/><feMerge><feMergeNode in=\"o\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>"));

        // A primitive that takes no part, or a merge in the other order (shadow over the element).
        Assert.IsNull(Recognize(
            "<feFlood flood-color=\"red\"/><feOffset in=\"SourceAlpha\" dx=\"3\" result=\"o\"/><feMerge><feMergeNode in=\"o\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>"));
        Assert.IsNull(Recognize("<feOffset in=\"SourceAlpha\" dx=\"3\" result=\"o\"/><feMerge><feMergeNode in=\"SourceGraphic\"/><feMergeNode in=\"o\"/></feMerge>"));

        // Two blurs in the core.
        Assert.IsNull(Recognize(
            "<feGaussianBlur in=\"SourceAlpha\" stdDeviation=\"1\" result=\"a\"/><feGaussianBlur in=\"a\" stdDeviation=\"1\" result=\"b\"/>"
            + "<feMerge><feMergeNode in=\"b\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>"));

        // An unsupported primitive.
        Assert.IsNull(Recognize("<feTurbulence/>"));
    }

    // ---- creating effects ----

    [TestMethod]
    public void Create_Blur_IsABlurEffectOfTwiceTheStandardDeviation()
    {
        SvgFilterEffect effect = Create("<feGaussianBlur stdDeviation=\"3\"/>", s_region, Matrix3x2.Identity);
        BlurEffect blur = Assert.IsInstanceOfType<BlurEffect>(effect.Effect);
        Assert.AreEqual(6f, blur.Radius);
        Assert.IsTrue(blur.GrowBounds);
        Assert.AreEqual(new RectangleF(6f, 8f, 48f, 24f), effect.Region);

        // A uniform scale with rotation keeps a circle a circle: the effect is kept in user units.
        Matrix3x2 rotated = Matrix3x2.CreateRotation(0.5f) * Matrix3x2.CreateScale(3f);
        Assert.AreEqual(6f, Assert.IsInstanceOfType<BlurEffect>(Create("<feGaussianBlur stdDeviation=\"3\"/>", s_region, rotated).Effect).Radius);

        // stdDeviation 0 blurs nothing: no effect, only the clip to the region.
        Assert.IsNull(Create("<feGaussianBlur stdDeviation=\"0\"/>", s_region, Matrix3x2.Identity).Effect);
    }

    [TestMethod]
    public void Create_BlurThatAnEffectCannotReproduce_IsRefused()
    {
        // Different deviations along x and y, or a transform that stretches one axis.
        Create("<feGaussianBlur stdDeviation=\"3 1\"/>", s_region, Matrix3x2.Identity, expected: false);
        Create("<feGaussianBlur stdDeviation=\"3\"/>", s_region, Matrix3x2.CreateScale(2f, 1f), expected: false);
        Create("<feGaussianBlur stdDeviation=\"3\"/>", s_region, new Matrix3x2(1f, 0f, 0.5f, 1f, 0f, 0f), expected: false);
    }

    [TestMethod]
    public void Create_BlurInBoundingBoxUnits_ScalesByTheBox()
    {
        // primitiveUnits objectBoundingBox on a 20 × 20 box: 0.1 is 2 user units, a radius of 4; a 40 × 20 box would make it anisotropic.
        var square = new FilterRegion(0.0, 0.0, 24.0, 24.0, true, new RectangleF(2f, 2f, 20f, 20f));
        Assert.AreEqual(4f, Assert.IsInstanceOfType<BlurEffect>(Create("<feGaussianBlur stdDeviation=\"0.1\"/>", square, Matrix3x2.Identity).Effect).Radius, 1e-5f);
        var wide = new FilterRegion(0.0, 0.0, 48.0, 24.0, true, new RectangleF(4f, 2f, 40f, 20f));
        Create("<feGaussianBlur stdDeviation=\"0.1\"/>", wide, Matrix3x2.Identity, expected: false);
    }

    [TestMethod]
    public void Create_DropShadow_IsAnOuterShadowWithTheFloodColourDistanceAndDirection()
    {
        SvgFilterEffect effect = Create("<feDropShadow dx=\"3\" dy=\"4\" stdDeviation=\"2\" flood-color=\"#ff0000\" flood-opacity=\"0.5\"/>", s_region, Matrix3x2.Identity);
        OuterShadowEffect shadow = Assert.IsInstanceOfType<OuterShadowEffect>(effect.Effect);

        // (3, 4) is 5 long at atan2(4, 3) = 0.927295218 radians below the x axis (y down); the blur radius is 2 × 2.
        Assert.AreEqual(4f, shadow.BlurRadius);
        Assert.AreEqual(5f, shadow.Distance, 1e-6f);
        Assert.AreEqual(0.927295218f, shadow.Direction, 1e-6f);
        Assert.AreEqual(1f, shadow.Color.R);
        Assert.AreEqual(0f, shadow.Color.G);
        Assert.AreEqual(0f, shadow.Color.B);
        Assert.AreEqual(0.5f, shadow.Color.A, 1e-6f);

        // The defaults of feDropShadow: dx = dy = 2, stdDeviation 2, opaque black. (2, 2) is 2√2 long at 45 degrees.
        OuterShadowEffect defaults = Assert.IsInstanceOfType<OuterShadowEffect>(Create("<feDropShadow/>", s_region, Matrix3x2.Identity).Effect);
        Assert.AreEqual(4f, defaults.BlurRadius);
        Assert.AreEqual(2.828427125f, defaults.Distance, 1e-6f);
        Assert.AreEqual(0.785398163f, defaults.Direction, 1e-6f);
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), defaults.Color);
    }

    [TestMethod]
    public void Create_ShadowChain_TakesBlurOffsetAndFlood()
    {
        string chain = "<feGaussianBlur in=\"SourceAlpha\" stdDeviation=\"1.5\" result=\"b\"/><feOffset in=\"b\" dx=\"-6\" dy=\"0\" result=\"o\"/>"
            + "<feFlood flood-color=\"#00ff00\" result=\"c\"/><feComposite in=\"c\" in2=\"o\" operator=\"in\" result=\"s\"/>"
            + "<feMerge><feMergeNode in=\"s\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>";
        OuterShadowEffect shadow = Assert.IsInstanceOfType<OuterShadowEffect>(Create(chain, s_region, Matrix3x2.Identity).Effect);

        // (-6, 0) is 6 long pointing at π; radius 3; green.
        Assert.AreEqual(3f, shadow.BlurRadius);
        Assert.AreEqual(6f, shadow.Distance);
        Assert.AreEqual(MathF.PI, shadow.Direction, 1e-6f);
        Assert.AreEqual(new ColorF(0f, 1f, 0f, 1f), shadow.Color);

        // Without a flood the shadow is opaque black; a shadow chain without a blur is a hard shadow.
        OuterShadowEffect hard = Assert.IsInstanceOfType<OuterShadowEffect>(Create(
            "<feOffset in=\"SourceAlpha\" dx=\"0\" dy=\"2\" result=\"o\"/><feMerge><feMergeNode in=\"o\"/><feMergeNode in=\"SourceGraphic\"/></feMerge>",
            s_region,
            Matrix3x2.Identity).Effect);
        Assert.AreEqual(0f, hard.BlurRadius);
        Assert.AreEqual(2f, hard.Distance);
        Assert.AreEqual(MathF.PI / 2f, hard.Direction, 1e-6f);
        Assert.AreEqual(new ColorF(0f, 0f, 0f, 1f), hard.Color);
    }

    [TestMethod]
    public void IsSimilarity_AcceptsUniformScalesRotationsAndReflections()
    {
        Assert.IsTrue(FilterEffectMapper.IsSimilarity(Matrix3x2.Identity));
        Assert.IsTrue(FilterEffectMapper.IsSimilarity(Matrix3x2.CreateScale(-2f, 2f)));
        Assert.IsTrue(FilterEffectMapper.IsSimilarity(Matrix3x2.CreateRotation(1f) * Matrix3x2.CreateTranslation(5f, 6f)));
        Assert.IsFalse(FilterEffectMapper.IsSimilarity(Matrix3x2.CreateScale(2f, 1f)));
        Assert.IsFalse(FilterEffectMapper.IsSimilarity(Matrix3x2.CreateScale(0f)));
    }

    // ---- through the render tree ----

    private sealed class RecordingRasterizer : IDisplayListRasterizer
    {
        internal int Calls { get; private set; }

        public RasterImage Rasterize(DisplayList list, PixelSize size, CancellationToken ct)
        {
            Calls++;
            return RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32Premultiplied);
        }
    }

    private sealed class RecordingSink : ISvgFilterImageSink
    {
        public ImageId AddImage(DisplayListBuilder builder, RasterImage image, CancellationToken ct)
        {
            byte[] pixels = new byte[image.Width * image.Height * 4];
            return builder.AddImage(ImageResource.CreateRaster(BlobId.Compute(pixels), PowerSharp.Graphics.Images.ImageFormat.Png, new Size2I(image.Width, image.Height)));
        }
    }

    private static string Render(string body, RecordingRasterizer? rasterizer, CollectingDiagnosticsSink? sink = null)
    {
        SvgDocument document = Load(body);
        var builder = new DisplayListBuilder(new SizeF(100f, 100f));
        var options = new SvgRenderOptions
        {
            Filters = rasterizer is null ? null : new SvgFilterSettings { Rasterizer = rasterizer, Images = new RecordingSink() },
        };
        new SvgRenderTree(document, options, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink())).Render(builder);
        string[] lines = DisplayListTextWriter.ToText(builder.Build()).Split('\n');
        return string.Join('\n', lines[4..]);
    }

    private static void AssertOrder(string text, params string[] parts)
    {
        int at = -1;
        foreach (string part in parts)
        {
            int next = text.IndexOf(part, at + 1, StringComparison.Ordinal);
            Assert.IsTrue(next > at, $"'{part}' after position {at} in:\n{text}");
            at = next;
        }
    }

    [TestMethod]
    public void Tree_Blur_IsALayerWithABlurEffectInsideTheRegionClip_WithoutARasterizer()
    {
        var sink = new CollectingDiagnosticsSink();
        string text = Render("<filter id=\"f\"><feGaussianBlur stdDeviation=\"3\"/></filter>" + Square + " filter=\"url(#f)\"/>", null, sink);

        // The region (6, 8, 48 × 24) clips; the layer blurs with radius 6; the rectangle is drawn as a vector inside it.
        AssertOrder(text, "PushClip", "PushLayer", "Blur radius 6", "FillPath", "PopLayer", "PopClip");
        Assert.Contains("M 6 8 L 54 8 L 54 32 L 6 32 Z", text);
        Assert.DoesNotContain("DrawImage", text);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void Tree_DropShadow_IsALayerWithAnOuterShadow_AndTheRasterizerIsNotUsed()
    {
        var rasterizer = new RecordingRasterizer();
        string text = Render("<filter id=\"f\"><feDropShadow dx=\"3\" dy=\"4\" stdDeviation=\"1\"/></filter>" + Square + " filter=\"url(#f)\"/>", rasterizer);
        AssertOrder(text, "PushClip", "PushLayer", "OuterShadow", "blur 2", "distance 5", "FillPath", "PopLayer");
        Assert.AreEqual(0, rasterizer.Calls);
        Assert.DoesNotContain("DrawImage", text);
    }

    [TestMethod]
    public void Tree_OtherGraphsAndUnmappableChains_AreRasterized()
    {
        // An offset alone, an anisotropic blur, and a blur under a transform that stretches one axis: one raster each.
        foreach (string element in new[]
        {
            "<filter id=\"f\"><feOffset dx=\"3\"/></filter>" + Square + " filter=\"url(#f)\"/>",
            "<filter id=\"f\"><feGaussianBlur stdDeviation=\"3 1\"/></filter>" + Square + " filter=\"url(#f)\"/>",
            "<filter id=\"f\"><feGaussianBlur stdDeviation=\"3\"/></filter>" + Square + " transform=\"scale(2 1)\" filter=\"url(#f)\"/>",
        })
        {
            var rasterizer = new RecordingRasterizer();
            string text = Render(element, rasterizer);
            Assert.AreEqual(1, rasterizer.Calls, element);
            Assert.Contains("DrawImage", text);
            Assert.DoesNotContain("Blur radius", text);
        }
    }

    [TestMethod]
    public void Tree_UnmappableChainWithoutARasterizer_IsDrawnUnfilteredWithPs1410()
    {
        var sink = new CollectingDiagnosticsSink();
        string filtered = Render("<filter id=\"f\"><feGaussianBlur stdDeviation=\"3 1\"/></filter>" + Square + " filter=\"url(#f)\"/>", null, sink);
        string plain = Render("<filter id=\"f\"><feGaussianBlur stdDeviation=\"3 1\"/></filter>" + Square + "/>", null);
        Assert.AreEqual(plain, filtered);
        CollectionAssert.AreEqual(s_ps1410, sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value).ToArray());
    }

    [TestMethod]
    public void Tree_MappedFilterThenOpacity_OpacityIsOutsideTheEffect()
    {
        string text = Render("<filter id=\"f\"><feGaussianBlur stdDeviation=\"2\"/></filter>" + Square + " opacity=\"0.5\" filter=\"url(#f)\"/>", null);

        // Opacity acts on the filtered result: its layer comes first, then the clip and the effect layer.
        AssertOrder(text, "opacity", "PushClip", "Blur radius 4", "FillPath");
    }
}
