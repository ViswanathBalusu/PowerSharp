// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Text;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Text;

[TestClass]
public sealed class InlineImageConverterTests
{
    private const string Inline = "<draw:frame text:anchor-type=\"as-char\" svg:width=\"1cm\" svg:height=\"0.5cm\"><draw:image xlink:href=\"Pictures/a.png\"/></draw:frame>";

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void ImageInText_IsAPictureBesideTheShape()
    {
        using var run = OdfPackageRun.Open(("Pictures/a.png", TestPng.Create(4, 2), "image/png"));
        _ = run.Shape(
            OdfPackageRun.Frame("<draw:text-box><text:p>one</text:p><text:p>four" + Inline + "more</text:p></draw:text-box>")
            + "<draw:rect svg:x=\"9cm\" svg:y=\"9cm\" svg:width=\"1cm\" svg:height=\"1cm\"/>");
        ShapeCollection shapes = run.Read.Presentation.Slides[0].Shapes.Shapes;
        Assert.HasCount(3, shapes);
        var box = (AutoShape)shapes[0];
        var picture = (PictureFrame)shapes[1];
        Assert.AreEqual("fourmore", string.Concat(box.TextBody!.Paragraphs[1].Runs.Select(static run => run.Text)));

        // The insets, four characters of half their size, and one line of 1.2 times its size, from the corner of the box.
        long size = (box.TextBody.Paragraphs[1].Runs.First().Properties.Size ?? new Length(18 * 12_700)).Emu;
        long left = box.TextBody.Properties.InsetLeft?.Emu ?? 91_440;
        long top = box.TextBody.Properties.InsetTop?.Emu ?? 45_720;
        Assert.AreEqual((OdfReadRun.Cm(1) + left + (2 * size), OdfReadRun.Cm(2) + top + (size * 12 / 10), OdfReadRun.Cm(1), OdfReadRun.Cm(0.5)), OdfReadRun.Box(picture));
        Assert.AreEqual(1, run.Read.Count("PS2325"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void ImageInAGroup_StaysInTheGroup()
    {
        using var run = OdfPackageRun.Open(("Pictures/a.png", TestPng.Create(4, 2), "image/png"));
        var group = (GroupShape)run.Shape("<draw:g><draw:rect svg:x=\"1cm\" svg:y=\"1cm\" svg:width=\"5cm\" svg:height=\"2cm\"><text:p>" + Inline + "</text:p></draw:rect></draw:g>");
        Assert.HasCount(2, group.Shapes);
        Assert.IsInstanceOfType<PictureFrame>(group.Shapes[1]);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    public void OtherFrameInText_IsKept()
    {
        using var run = OdfPackageRun.Open();
        var shape = (AutoShape)run.Shape(OdfPackageRun.Frame("<draw:text-box><text:p>a<draw:frame><draw:text-box/></draw:frame>b</text:p></draw:text-box>"));
        Assert.IsInstanceOfType<PreservedInline>(shape.TextBody!.Paragraphs[0].Items[1]);
        Assert.AreEqual(0, run.Read.Count("PS2325"));
    }

    // 10 pt text in a body 60 pt wide without insets: 12 characters to a line of 12 pt.
    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-259")]
    [DataRow(0, 0, 0, 0)]
    [DataRow(0, 13, 5, 12)]
    [DataRow(1, 0, 0, 36, DisplayName = "after a paragraph of 25 characters")]
    [DataRow(1, 25, 5, 60)]
    public void Position_FollowsTheCharacters(int paragraph, int characters, int x, int y)
    {
        var body = new TextBody();
        body.Properties.InsetLeft = body.Properties.InsetTop = body.Properties.InsetRight = body.Properties.InsetBottom = Length.Zero;
        body.Paragraphs[0].AppendRun(new string('a', 25)).Properties.Size = Length.FromPoints(10);
        body.AddParagraph(new Paragraph()).AppendRun(new string('b', 30)).Properties.Size = Length.FromPoints(10);
        Point2D place = InlineImageConverter.GetPosition(body, body.Paragraphs[paragraph], characters, new Size2D(Length.FromPoints(60), Length.FromPoints(100)));
        Assert.AreEqual(new Point2D(Length.FromPoints(x), Length.FromPoints(y)), place);
    }
}
