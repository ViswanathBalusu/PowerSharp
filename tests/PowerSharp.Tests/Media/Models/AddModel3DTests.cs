// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Media.Models;

/// <summary>The expected views are those that PowerPoint 16.0 build 20625 gave the same models when it added them.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-206")]
[Requirement("FR-MED-208")]
[Requirement("IR-MED-003")]
public sealed class AddModel3DTests
{
    private const string Am3d = "http://schemas.microsoft.com/office/drawing/2017/model3d";
    private static readonly XNamespace s_m = Am3d;
    private static readonly string[] s_children = ["spPr", "camera", "trans", "raster", "objViewport", "ambientLight", "ptLight", "ptLight", "ptLight"];

    private static readonly Rect2D s_bounds = new(new Point2D(new Length(1_270_000), new Length(1_270_000)), new Size2D(new Length(3_810_000), new Length(3_810_000)));

    internal static byte[] Glb(string min, string max)
    {
        string json = "{\"asset\":{\"version\":\"2.0\"},\"scene\":0,\"scenes\":[{\"nodes\":[0]}],\"nodes\":[{\"mesh\":0}],\"meshes\":[{\"primitives\":[{\"attributes\":{\"POSITION\":0}}]}],"
            + $"\"accessors\":[{{\"componentType\":5126,\"count\":3,\"type\":\"VEC3\",\"min\":[{min}],\"max\":[{max}]}}]}}";
        byte[] text = Encoding.ASCII.GetBytes(json.PadRight((json.Length + 3) / 4 * 4));
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("glTF"u8);
        writer.Write(2);
        writer.Write(20 + text.Length);
        writer.Write(text.Length);
        writer.Write("JSON"u8);
        writer.Write(text);
        writer.Flush();
        return stream.ToArray();
    }

    private static (Presentation Presentation, Model3DFrame Frame) Add(byte[] glb)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        return (presentation, slide.Shapes.Shapes.AddModel3D(new MemoryStream(glb), s_bounds));
    }

    [TestMethod]
    [DataRow("0,0,0", "1,1,0", 66_519_324L, -18_000_000L, -18_000_000L, 0L, 1.0, 5_832_096L)]
    [DataRow("10,20,0", "20,25,4", 55_852_470L, -54_000_000L, -81_000_000L, -7_200_000L, 0.1, 4_265_615L)]
    public void View_IsThatOfPowerPoint(string min, string max, long distance, long x, long y, long z, double meters, long viewport)
    {
        (_, Model3DFrame frame) = Add(Glb(min, max));

        Model3DView view = frame.View;
        Assert.AreEqual((double)distance, view.CameraPosition.Z.Emu, 10);
        Assert.AreEqual((x, y, z), (view.PreTranslation.Dx.Emu, view.PreTranslation.Dy.Emu, view.PreTranslation.Dz.Emu));
        Assert.AreEqual(meters, view.MetersPerModelUnit, 1e-9);
        Assert.AreEqual((double)viewport, frame.ViewportSize!.Value.Emu, 10);
    }

    [TestMethod]
    public void Save_WritesTheBlockWithTheModelAndAPicture()
    {
        byte[] glb = Glb("0,0,0", "1,1,0");
        (Presentation presentation, Model3DFrame added) = Add(glb);

        byte[] saved = ObjectDecks.Save(presentation);

        CollectionAssert.AreEqual(glb, ObjectDecks.Part(saved, "ppt/media/model3d1.glb"));
        StringAssert.Contains(ObjectDecks.Text(saved, "[Content_Types].xml"), "model/gltf-binary", StringComparison.Ordinal);
        XElement slide = ObjectDecks.Xml(saved, ObjectDecks.Slide1);
        XNamespace mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
        XElement block = slide.Descendants(mc + "AlternateContent").Single();
        Assert.AreEqual("am3d", block.Element(mc + "Choice")!.Attribute("Requires")!.Value);
        Assert.HasCount(1, block.Element(mc + "Fallback")!.Descendants(XName.Get("pic", "http://schemas.openxmlformats.org/presentationml/2006/main")));
        CollectionAssert.AreEqual(
            s_children,
            block.Descendants(s_m + "model3d").Single().Elements().Select(static element => element.Name.LocalName).ToArray());

        // PowerPoint does not open a camera without a point to look at.
        Assert.AreEqual(1, block.Descendants(s_m + "lookAt").Count());

        Presentation loaded = ObjectDecks.Load(saved);
        Model3DFrame read = loaded.Slides[0].Shapes.Shapes.OfType<Model3DFrame>().Single();
        Assert.AreEqual(added.View, read.View);
        Assert.AreEqual(added.Lights.Count, read.Lights.Count);
        Assert.IsNotNull(read.Poster);
        CollectionAssert.AreEqual(saved, ObjectDecks.Save(presentation));
        CollectionAssert.AreEqual(glb, ObjectDecks.Part(ObjectDecks.Save(loaded), "ppt/media/model3d1.glb"));
    }

    [TestMethod]
    public void DataThatIsNoGlb_IsRefused()
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[^1]);
        int count = slide.Shapes.Shapes.Count;

        _ = Assert.ThrowsExactly<ArgumentException>(() => slide.Shapes.Shapes.AddModel3D(new MemoryStream([1, 2, 3]), s_bounds));

        Assert.AreEqual(count, slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void AnimationOfAModel_StaysThroughAnEdit()
    {
        const string Timing =
            "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" nodeType=\"tmRoot\"/></p:par></p:tnLst><p:extLst><p:ext uri=\"{X}\"><a3:anim3d xmlns:a3=\"http://schemas.microsoft.com/office/drawing/2018/animation/model3d\" spid=\"2\"/></p:ext></p:extLst></p:timing>";
        (Presentation created, _) = Add(Glb("0,0,0", "1,1,0"));
        byte[] deck = ObjectDecks.Edit(ObjectDecks.Save(created), slide => slide.Replace("</p:sld>", Timing + "</p:sld>", StringComparison.Ordinal), string.Empty);
        Presentation loaded = ObjectDecks.Load(deck);
        Model3DFrame frame = loaded.Slides[0].Shapes.Shapes.OfType<Model3DFrame>().Single();
        frame.View = frame.View with { MetersPerModelUnit = 2 };

        byte[] saved = ObjectDecks.Save(loaded);

        var timing = XName.Get("timing", "http://schemas.openxmlformats.org/presentationml/2006/main");
        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, timing), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, timing));
    }
}
