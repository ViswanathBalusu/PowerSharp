// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Shapes;

/// <summary>Frames and groups (T23.05.05, FR-ODP-123 to FR-ODP-127) and what is only kept (T23.05.06, FR-ODP-126).</summary>
[TestClass]
public sealed class FrameReaderTests
{
    private const string Box = " svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\">";

    private static readonly ImageReference s_png = new(default(BlobId), "image/png", "Pictures/1.png");
    private static readonly ImageReference s_svg = new(default(BlobId), "image/svg+xml", "Pictures/1.svg");

    private static OdfReadRun Create(ResourceLimits? limits = null)
    {
        var run = new OdfReadRun(limits: limits);
        run.Document.ImageLookup = static href => href switch { "Pictures/1.png" => s_png, "Pictures/1.svg" => s_svg, _ => null };
        return run;
    }

    private static string Image(string href)
    {
        return "<draw:image xlink:href=\"" + href + "\" xlink:type=\"simple\"><text:p/></draw:image>";
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    [DataRow("Pictures/1.svg", "Pictures/1.png", DisplayName = "vector first")]
    [DataRow("Pictures/1.png", "Pictures/1.svg", DisplayName = "raster first")]
    public void SvgAndPng_AreOnePicture(string first, string second)
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes("<draw:frame draw:name=\"pic\"" + Box + Image(first) + Image(second) + "<svg:desc>A picture</svg:desc></draw:frame>");
        PictureFrame picture = Assert.IsInstanceOfType<PictureFrame>(slide.Shapes.Shapes[0]);
        Assert.AreEqual("image/png", picture.Fill.Blip.Image!.Value.ContentType);
        Assert.AreEqual("image/svg+xml", picture.Fill.Blip.SvgImage!.Value.ContentType);
        Assert.AreEqual("pic", picture.Name);
        Assert.AreEqual("A picture", picture.AltText);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(picture));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    public void FurtherAndMissingImages_ArePreserved()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes("<draw:frame" + Box + Image("Pictures/gone.png") + Image("Pictures/1.png") + Image("Pictures/1.png") + "</draw:frame>");
        PictureFrame picture = Assert.IsInstanceOfType<PictureFrame>(slide.Shapes.Shapes[0]);
        Assert.IsNotNull(picture.Fill.Blip.Image);
        Assert.AreEqual(2, picture.Preserved.Count(static p => p.LocalName == "image"));
        Assert.AreEqual(1, run.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    public void ImageOutsideTheDocument_IsALink()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes("<draw:frame" + Box + Image("https://example.com/a.png") + "</draw:frame>");
        Assert.AreEqual("https://example.com/a.png", ((PictureFrame)slide.Shapes.Shapes[0]).Fill.Blip.Link!.AbsoluteUri);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    public void ObjectWithReplacement_WithoutAReader_ShowsTheReplacementAndKeepsTheObject()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes("<draw:frame" + Box + "<draw:object xlink:href=\"./Object 1\"/>" + Image("Pictures/1.png") + "</draw:frame>");
        PictureFrame picture = Assert.IsInstanceOfType<PictureFrame>(slide.Shapes.Shapes[0]);
        Assert.IsNotNull(picture.Fill.Blip.Image);
        Assert.IsTrue(picture.Preserved.Any(static p => p.LocalName == "object" && p.Text!.Contains("Object 1", StringComparison.Ordinal)));
        Assert.AreEqual(1, run.Count("PS2305"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    public void ObjectWithReplacement_WithAReader_HasThePreview()
    {
        using OdfReadRun run = Create();
        run.Document.FrameContentReader = static (reader, _, _) =>
        {
            reader.Skip();
            return new OleObjectFrame(new LinkedOle(new Uri("https://example.com/book.ods"), false));
        };
        Slide slide = run.ReadShapes("<draw:frame draw:name=\"obj\"" + Box + "<draw:object xlink:href=\"./Object 1\"/>" + Image("Pictures/1.png") + "</draw:frame>");
        OleObjectFrame frame = Assert.IsInstanceOfType<OleObjectFrame>(slide.Shapes.Shapes[0]);
        Assert.AreEqual("image/png", frame.Preview!.Blip.Image!.Value.ContentType);
        Assert.AreEqual("obj", frame.Name);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(frame));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-125")]
    public void ChainedTextBox_KeepsItsTextAndIsReported()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes("<draw:frame" + Box + "<draw:text-box draw:chain-next-name=\"next\"><text:p>All of it</text:p></draw:text-box></draw:frame>");
        var shape = (AutoShape)slide.Shapes.Shapes[0];
        Assert.IsTrue(shape.IsTextBox);
        Assert.AreEqual("All of it", OdfReadRun.Text(shape));
        Assert.AreEqual(1, run.Count("PS2325"));
        Assert.IsTrue(shape.Preserved.Any(static p => p.Text?.Contains("next", StringComparison.Ordinal) == true));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-125")]
    public void TextBoxLimits_AreAutofitAndTheHeight()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes(
            "<draw:frame svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\"><draw:text-box fo:min-height=\"2cm\" draw:corner-radius=\"0.5cm\"><text:p>A</text:p></draw:text-box></draw:frame>");
        var shape = (AutoShape)slide.Shapes.Shapes[0];
        Assert.IsInstanceOfType<Autofit.Shape>(shape.TextBody!.Properties.Autofit);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(2)), OdfReadRun.Box(shape));
        var geometry = (PresetGeometry)shape.Geometry!;
        Assert.AreEqual(PresetShape.RoundRectangle, geometry.Preset);
        Assert.AreEqual(25_000, geometry.GetAdjustment("adj"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-123")]
    public void NestedGroups_HaveTheUnionInPageSpace()
    {
        using OdfReadRun run = Create();
        Slide slide = run.ReadShapes(
            "<draw:g draw:name=\"outer\"><svg:title>G</svg:title><draw:rect svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"2cm\" svg:height=\"1cm\"/>"
            + "<draw:g draw:name=\"inner\"><draw:rect draw:name=\"r\" svg:x=\"5cm\" svg:y=\"4cm\" svg:width=\"3cm\" svg:height=\"2cm\"/>"
            + "<draw:line svg:x1=\"4cm\" svg:y1=\"7cm\" svg:x2=\"6cm\" svg:y2=\"7cm\"/></draw:g></draw:g>");
        var outer = (GroupShape)slide.Shapes.Shapes[0];
        var inner = (GroupShape)outer.Shapes[1];
        Assert.AreEqual("G", outer.AltTextTitle);
        AssertSpace(outer, 1, 1, 7, 6);
        AssertSpace(inner, 4, 4, 4, 3);
        Assert.AreEqual((OdfReadRun.Cm(5), OdfReadRun.Cm(4), OdfReadRun.Cm(3), OdfReadRun.Cm(2)), OdfReadRun.Box(inner.Shapes[0]));
        Assert.AreEqual(0, run.ShapeCodes.Length, string.Join(' ', run.ShapeCodes));
    }

    private static void AssertSpace(GroupShape group, double x, double y, double width, double height)
    {
        DeclaredGroupTransform transform = group.DeclaredGroupTransform!;
        Assert.AreEqual(OdfReadRun.Cm(x), transform.Offset!.Value.X.Emu);
        Assert.AreEqual(OdfReadRun.Cm(y), transform.Offset.Value.Y.Emu);
        Assert.AreEqual(OdfReadRun.Cm(width), transform.Extent!.Value.Width.Emu);
        Assert.AreEqual(OdfReadRun.Cm(height), transform.Extent.Value.Height.Emu);
        Assert.AreEqual(transform.Offset, transform.ChildOffset);
        Assert.AreEqual(transform.Extent, transform.ChildExtent);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-123")]
    public void GroupsTooDeep_ArePreservedAndReported()
    {
        using OdfReadRun run = Create(ResourceLimits.Server with { MaxGroupDepth = 2 });
        Slide slide = run.ReadShapes(
            "<draw:g><draw:g><draw:g><draw:rect svg:width=\"1cm\" svg:height=\"1cm\"/></draw:g><draw:rect svg:width=\"1cm\" svg:height=\"1cm\"/></draw:g></draw:g>");
        var second = (GroupShape)((GroupShape)slide.Shapes.Shapes[0]).Shapes[0];
        Assert.HasCount(1, second.Shapes);
        Assert.AreEqual(1, run.Count("PS0911"));
        Assert.IsTrue(slide.Preserved.Any(static p => p.LocalName == "g"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-126")]
    [DataRow("<draw:control draw:name=\"c\" draw:control=\"control1\" svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\"/>", "control", "PS2332")]
    [DataRow("<dr3d:scene draw:name=\"c\" svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\"><dr3d:cube/></dr3d:scene>", "scene", "PS2330")]
    public void ControlsAndScenes_ArePlaceholdersThatKeepTheElement(string xml, string element, string code)
    {
        using OdfReadRun run = Create();
        Shape shape = run.ReadShapes(xml).Shapes.Shapes[0];
        Assert.AreEqual("c", shape.Name);
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(shape));
        Assert.IsTrue(shape.Preserved.Any(p => p.LocalName == element));
        Assert.AreEqual(1, run.Count(code));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-124")]
    [DataRow("<draw:applet draw:code=\"a.class\"/>", "applet")]
    [DataRow("<draw:floating-frame xlink:href=\"https://example.com/\"/>", "floating-frame")]
    public void AppletsAndFloatingFrames_ArePreserved(string content, string element)
    {
        using OdfReadRun run = Create();
        Shape shape = run.ReadShapes("<draw:frame" + Box + content + "</draw:frame>").Shapes.Shapes[0];
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(shape));
        Assert.IsTrue(shape.Preserved.Any(p => p.LocalName == element));
        Assert.AreEqual(1, run.Count("PS2332"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-127")]
    public void PageThumbnail_IsASlideImage()
    {
        using OdfReadRun run = Create();
        Shape shape = run.ReadShapes("<draw:page-thumbnail svg:x=\"1cm\" svg:y=\"2cm\" svg:width=\"4cm\" svg:height=\"3cm\"/>").Shapes.Shapes[0];
        Assert.AreEqual(PlaceholderType.SlideImage, shape.Placeholder!.Value.Type);
    }
}
