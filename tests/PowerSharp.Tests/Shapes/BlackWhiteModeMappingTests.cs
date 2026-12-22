// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// The <c>bwMode</c> attribute of <c>p:spPr</c> and <c>p:grpSpPr</c> and the members of <see cref="BlackWhiteMode"/> (T24.13.01, SR-SCN-001,
/// SR-SCN-002). The tokens are those of <c>ST_BlackWhiteMode</c> of ECMA-376.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SCN-001")]
[Requirement("SR-SCN-002")]
public sealed class BlackWhiteModeMappingTests
{
    private const string PresentationNamespace = "http://schemas.openxmlformats.org/presentationml/2006/main";

    private static readonly string[] s_names = ["shape", "picture", "group"];
    private static readonly string[] s_unknown = ["foo", "foo", "foo"];

    [TestMethod]
    [DataRow("clr", BlackWhiteMode.Color)]
    [DataRow("auto", BlackWhiteMode.Automatic)]
    [DataRow("gray", BlackWhiteMode.Gray)]
    [DataRow("ltGray", BlackWhiteMode.LightGray)]
    [DataRow("invGray", BlackWhiteMode.InverseGray)]
    [DataRow("grayWhite", BlackWhiteMode.GrayWhite)]
    [DataRow("blackGray", BlackWhiteMode.BlackGray)]
    [DataRow("blackWhite", BlackWhiteMode.BlackWhite)]
    [DataRow("black", BlackWhiteMode.Black)]
    [DataRow("white", BlackWhiteMode.White)]
    [DataRow("hidden", BlackWhiteMode.Hidden)]
    public void DeclaredMode_IsWrittenAndReadBack(string token, BlackWhiteMode mode)
    {
        byte[] package = Save(mode);

        CollectionAssert.AreEqual(new[] { token, token, token }, Attributes(package));
        using var loaded = Presentation.Load(new MemoryStream(package));
        foreach (Shape shape in Shapes(loaded))
        {
            Assert.AreEqual(mode, shape.BlackWhiteMode, shape.Name);
            Assert.AreEqual(token, shape.BlackWhiteModeToken, shape.Name);
        }
    }

    [TestMethod]
    public void AbsentMode_StaysAbsent()
    {
        byte[] package = Save(mode: null);

        CollectionAssert.AreEqual(new string?[] { null, null, null }, Attributes(package));
        using var loaded = Presentation.Load(new MemoryStream(package));
        foreach (Shape shape in Shapes(loaded))
        {
            Assert.IsNull(shape.BlackWhiteMode, shape.Name);
        }
    }

    [TestMethod]
    public void UnknownToken_IsPreserved()
    {
        using var first = Presentation.Load(new MemoryStream(Save(mode: null)));
        foreach (Shape shape in Shapes(first))
        {
            shape.SetBlackWhiteModeFromToken("foo");
        }

        using var stream = new MemoryStream();
        first.Save(stream, DocumentFormat.Pptx);
        using var second = Presentation.Load(new MemoryStream(stream.ToArray()));
        foreach (Shape shape in Shapes(second))
        {
            Assert.AreEqual(BlackWhiteMode.Unknown, shape.BlackWhiteMode, shape.Name);
        }

        using var again = new MemoryStream();
        second.Save(again, DocumentFormat.Pptx);
        CollectionAssert.AreEqual(s_unknown, Attributes(again.ToArray()));
    }

    // A deck whose slide has an auto shape, a picture and a group, in the order of the names.
    private static byte[] Save(BlackWhiteMode? mode)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        ShapeCollection shapes = slide.Shapes.Shapes;
        foreach (Shape placeholder in shapes.ToArray())
        {
            _ = shapes.Remove(placeholder);
        }

        AutoShape shape = shapes.AddAutoShape(PresetShape.Rectangle, Box(0), "shape");
        shape.Name = "shape";
        byte[] png =
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52,
            0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0x1F, 0x15, 0xC4, 0x89, 0, 0, 0, 0, 0x49, 0x45, 0x4E, 0x44, 0xAE, 0x42, 0x60, 0x82,
        ];
        AutoShape box = shapes.AddAutoShape(PresetShape.Rectangle, Box(100), "box");
        var picture = new PictureFrame { Transform = box.Transform, Fill = new PictureFill(new Blip(presentation.Images.Add(png).Reference)), Name = "picture" };
        _ = shapes.Remove(box);
        shapes.Add(picture);
        GroupShape group = slide.Shapes.Group([shapes.AddAutoShape(PresetShape.Rectangle, Box(200), "a"), shapes.AddAutoShape(PresetShape.Rectangle, Box(300), "b")]);
        group.Name = "group";
        Shape[] all = [shape, picture, group];
        foreach (Shape each in all)
        {
            if (mode is { } declared)
            {
                each.BlackWhiteMode = declared;
            }
        }

        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static Rect2D Box(double x)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(0), Length.FromPoints(50), Length.FromPoints(50));
    }

    private static Shape[] Shapes(Presentation presentation)
    {
        return [.. s_names.Select(name => presentation.Slides[^1].Shapes.Shapes.Single(shape => shape.Name == name))];
    }

    // The bwMode of the properties of the shape, the picture and the group.
    private static string?[] Attributes(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        ZipArchiveEntry entry = zip.Entries.Single(static part => part.FullName.StartsWith("ppt/slides/slide", StringComparison.Ordinal) && part.FullName.EndsWith(".xml", StringComparison.Ordinal));
        using Stream content = entry.Open();
        var tree = XDocument.Load(content);
        XNamespace p = PresentationNamespace;
        return [.. s_names.Select(name =>
        {
            XElement element = tree.Descendants().Single(e => e.Name.LocalName == "cNvPr" && (string?)e.Attribute("name") == name).Parent!.Parent!;
            return (string?)(element.Element(p + "spPr") ?? element.Element(p + "grpSpPr"))!.Attribute("bwMode");
        })];
    }
}
