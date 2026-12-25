// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>3D models (T15.13.03). The markup follows the schema of [MS-ODRAWXML] section 5.29 and the structure that PowerPoint writes.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-200")]
[Requirement("SR-MED-080")]
[Requirement("SR-MED-081")]
[Requirement("IR-MED-002")]
public sealed class Model3DMappingTests
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Am3d = "http://schemas.microsoft.com/office/drawing/2017/model3d";
    private const string ModelType = "http://schemas.microsoft.com/office/2017/06/relationships/model3d";
    private const string ModelPart = "ppt/media/model3d1.glb";
    private const string Perspective = "<am3d:perspective fov=\"2700000\"/>";
    private static readonly XNamespace s_m = Am3d;
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    // A binary glTF file of one JSON chunk without a mesh.
    private static readonly byte[] s_glb = Glb("{\"asset\":{\"version\":\"2.0\"}}  ");

    private static byte[] Glb(string json)
    {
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

    private static byte[] Deck(string camera = Perspective, string target = "../media/model3d1.glb")
    {
        string model = $"<am3d:model3d r:embed=\"rIdModel\"><am3d:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"3000\" cy=\"2000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></am3d:spPr>"
            + $"<am3d:camera><am3d:pos x=\"1\" y=\"-2\" z=\"81469202\"/><am3d:up dx=\"0\" dy=\"36000000\" dz=\"5\"/><am3d:lookAt x=\"7\" y=\"8\" z=\"9\"/>{camera}</am3d:camera>"
            + "<am3d:trans><am3d:meterPerModelUnit n=\"250000\" d=\"1000000\"/><am3d:preTrans dx=\"11\" dy=\"-12\" dz=\"13\"/><am3d:scale><am3d:sx n=\"1500000\" d=\"1000000\"/><am3d:sy n=\"2\" d=\"1\"/><am3d:sz n=\"1\" d=\"2\"/></am3d:scale><am3d:rot ax=\"1800000\" ay=\"2400000\" az=\"-600000\"/><am3d:postTrans dx=\"14\" dy=\"15\" dz=\"16\"/></am3d:trans>"
            + "<am3d:attrSrcUrl r:id=\"rIdLink\"/><am3d:raster rName=\"Office3DRenderer\" rVer=\"16.0.8326\"><am3d:blip r:embed=\"rIdPoster\"/></am3d:raster><am3d:extLst><a:ext uri=\"{X}\"/></am3d:extLst><am3d:objViewport viewportSz=\"4242\"/>"
            + "<am3d:ambientLight><am3d:clr><a:scrgbClr r=\"50000\" g=\"50000\" b=\"50000\"/></am3d:clr><am3d:illuminance n=\"500000\" d=\"1000000\"/></am3d:ambientLight>"
            + "<am3d:ptLight rad=\"3\"><am3d:clr><a:srgbClr val=\"FF8000\"/></am3d:clr><am3d:intensity n=\"9765625\" d=\"1000000\"/><am3d:pos x=\"21\" y=\"22\" z=\"23\"/></am3d:ptLight>"
            + "<am3d:spotLight enabled=\"0\" rad=\"4\" spotAng=\"1200000\"><am3d:clr><a:srgbClr val=\"0000FF\"/></am3d:clr><am3d:intensity n=\"2\" d=\"1\"/><am3d:pos x=\"31\" y=\"32\" z=\"33\"/><am3d:lookAt x=\"34\" y=\"35\" z=\"36\"/></am3d:spotLight></am3d:model3d>";
        string shape = $"<mc:AlternateContent xmlns:mc=\"{Mc}\"><mc:Choice xmlns:am3d=\"{Am3d}\" Requires=\"am3d\"><p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"3D Model 3\" descr=\"Cube\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"2000\"/></p:xfrm>"
            + $"<a:graphic><a:graphicData uri=\"{Am3d}\">{model}</a:graphicData></a:graphic></p:graphicFrame></mc:Choice><mc:Fallback><p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"3D Model 3\" descr=\"Cube\"/><p:cNvPicPr><a:picLocks noGrp=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>"
            + "<p:blipFill><a:blip r:embed=\"rIdPoster\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"2000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic></mc:Fallback></mc:AlternateContent>";
        return ObjectDecks.WithShapes(
            ObjectDecks.Plain(out _, out _),
            shape,
            ObjectDecks.Relationship("rIdModel", ModelType, target) + ObjectDecks.Relationship("rIdPoster", ObjectDecks.ImageType, "../media/poster1.png")
                + ObjectDecks.Relationship("rIdLink", "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink", "https://example.com/cube", isExternal: true),
            (ModelPart, "model/gltf.binary", s_glb),
            ("ppt/media/poster1.png", "image/png", ObjectDecks.Png));
    }

    private static Model3DFrame Model(Presentation presentation, int slide = 0)
    {
        return presentation.Slides[slide].Shapes.Shapes.OfType<Model3DFrame>().Single();
    }

    private static XElement Element(byte[] deck)
    {
        return ObjectDecks.Xml(deck, ObjectDecks.Slide1).Descendants(s_m + "model3d").Single();
    }

    private static string Values(XElement? element)
    {
        return string.Join(' ', element!.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration).Select(static attribute => attribute.Name.LocalName + "=" + attribute.Value));
    }

    private static Point3D Point(long x, long y, long z)
    {
        return new Point3D(new Length(x), new Length(y), new Length(z));
    }

    private static Vector3D Vector(long x, long y, long z)
    {
        return new Vector3D(new Length(x), new Length(y), new Length(z));
    }

    private static void AssertSameBlock(byte[] expected, byte[] actual)
    {
        var name = XName.Get("AlternateContent", Mc);
        Assert.AreEqual(ObjectDecks.Canonical(expected, ObjectDecks.Slide1, name), ObjectDecks.Canonical(actual, ObjectDecks.Slide1, name));
    }

    [TestMethod]
    public void Model_IsReadWithItsViewPosterAndPart()
    {
        Presentation presentation = ObjectDecks.Load(Deck());

        Model3DFrame frame = Model(presentation);

        Assert.AreEqual((ShapeKind.Model3D, "3D Model 3", "Cube", 4u), (frame.Kind, frame.Name, frame.AltText, frame.Id));
        Model3DView view = frame.View;
        Assert.AreEqual((Point(1, -2, 81469202), Vector(0, 36000000, 5), Point(7, 8, 9)), (view.CameraPosition, view.CameraUp, view.LookAt));
        Assert.AreEqual(45.0, view.FieldOfView!.Value.Degrees);
        Assert.AreEqual((30.0, 40.0, -10.0), (view.ModelRotation.Latitude.Degrees, view.ModelRotation.Longitude.Degrees, view.ModelRotation.Revolution.Degrees));
        Assert.AreEqual((new Scale3D(1.5, 2, 0.5), 0.25), (view.ModelScale, view.MetersPerModelUnit));
        Assert.AreEqual((Vector(11, -12, 13), Vector(14, 15, 16)), (view.PreTranslation, view.PostTranslation));
        Assert.AreEqual(("Office3DRenderer 16.0.8326", new Length(4242)), (frame.PosterRenderer, frame.ViewportSize));
        Assert.IsNotNull(frame.Poster?.Blip.Image);
        Assert.AreEqual(1, presentation.Images.Count);
        using Stream content = presentation.Blobs.Get(frame.Model).OpenRead();
        using var copy = new MemoryStream();
        content.CopyTo(copy);
        CollectionAssert.AreEqual(s_glb, copy.ToArray());
        Assert.AreEqual(0, frame.Info.Meshes);
    }

    [TestMethod]
    public void Lights_AreReadInFileOrder()
    {
        IReadOnlyList<Model3DLight> lights = Model(ObjectDecks.Load(Deck())).Lights;

        Assert.AreEqual("Ambient Point Spot", string.Join(' ', lights.Select(static light => light.Kind)));
        Assert.AreEqual((true, 0.5), (lights[0].IsEnabled, lights[0].Strength));
        Assert.IsNotNull(lights[0].Color);
        Assert.AreEqual<(double, Point3D?, Length?)>((9.765625, Point(21, 22, 23), new Length(3)), (lights[1].Strength, lights[1].Position, lights[1].Radius));
        Assert.AreEqual<(bool, Point3D?, double?)>((false, Point(34, 35, 36), 20), (lights[2].IsEnabled, lights[2].LookAt, lights[2].Angle?.Degrees));
    }

    [TestMethod]
    [DataRow("<am3d:orthographic><am3d:sz n=\"3\" d=\"2\"/></am3d:orthographic>", 1.5)]
    [DataRow("<am3d:orthographic/>", 1.0)]
    public void OrthographicCamera_HasNoFieldOfView(string camera, double size)
    {
        Model3DView view = Model(ObjectDecks.Load(Deck(camera))).View;

        Assert.IsNull(view.FieldOfView);
        Assert.AreEqual(size, view.OrthographicSize);
    }

    [TestMethod]
    public void UneditedModel_IsWrittenAsItWas_WhenItsSlideChanges()
    {
        byte[] deck = Deck();
        Presentation presentation = ObjectDecks.Load(deck);
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(default, new Size2D(new Length(100), new Length(100))), "new");

        byte[] saved = ObjectDecks.Save(presentation);

        AssertSameBlock(deck, saved);
        CollectionAssert.AreEqual(s_glb, ObjectDecks.Part(saved, ModelPart));
    }

    [TestMethod]
    public void EditedView_ChangesOnlyItsElements_AndKeepsTheFallback()
    {
        byte[] deck = Deck();
        Presentation presentation = ObjectDecks.Load(deck);
        Model3DFrame frame = Model(presentation);
        Model3DView view = frame.View with
        {
            CameraPosition = Point(4, 5, 6),
            FieldOfView = null,
            OrthographicSize = 0.75,
            ModelRotation = new Rotation3D(Angle.FromDegrees(15), Angle.FromDegrees(0), Angle.FromDegrees(-90)),
            ModelScale = new Scale3D(1.25, 2, 0.5),
        };
        frame.View = view;

        byte[] saved = ObjectDecks.Save(presentation);

        XElement before = Element(deck);
        XElement after = Element(saved);
        XElement camera = after.Element(s_m + "camera")!;
        Assert.AreEqual("x=4 y=5 z=6", Values(camera.Element(s_m + "pos")));
        Assert.AreEqual("pos up lookAt orthographic", string.Join(' ', camera.Elements().Select(static element => element.Name.LocalName)));
        Assert.AreEqual("n=750000 d=1000000", Values(camera.Descendants(s_m + "sz").Single()));
        XElement transform = after.Element(s_m + "trans")!;
        Assert.AreEqual("ax=900000 ay=0 az=-5400000", Values(transform.Element(s_m + "rot")));
        Assert.AreEqual("n=1250000 d=1000000", Values(transform.Descendants(s_m + "sx").Single()));
        Assert.AreEqual("dx=11 dy=-12 dz=13", Values(transform.Element(s_m + "preTrans")));
        foreach (XElement element in before.Elements().Where(static element => element.Name.LocalName is not ("camera" or "trans" or "raster" or "attrSrcUrl")))
        {
            Assert.IsTrue(XNode.DeepEquals(Bare(element), Bare(after.Element(element.Name)!)), element.Name.LocalName);
        }

        Assert.AreEqual(ObjectDecks.Canonical(deck, ObjectDecks.Slide1, s_p + "pic"), ObjectDecks.Canonical(saved, ObjectDecks.Slide1, s_p + "pic"));
        Assert.AreEqual(view, Model(ObjectDecks.Load(saved)).View);
        CollectionAssert.AreEqual(s_glb, ObjectDecks.Part(saved, ModelPart));
    }

    // Without the namespace declarations, whose place may differ.
    private static XElement Bare(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static attribute => attribute.IsNamespaceDeclaration).Remove();
        return copy;
    }

    [TestMethod]
    public void NewPoster_IsWrittenInTheModelAndItsFallback()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        Model3DFrame frame = Model(presentation);
        byte[] other = [.. ObjectDecks.Png, 0];
        frame.Poster = new PictureFill(new Blip(presentation.Images.Add(other).Reference), null, new StretchMode(null));

        byte[] saved = ObjectDecks.Save(presentation);

        XElement slide = ObjectDecks.Xml(saved, ObjectDecks.Slide1);
        XElement raster = slide.Descendants(s_m + "raster").Single();
        string id = raster.Element(s_m + "blip")!.Attribute(s_r + "embed")!.Value;
        XElement picture = slide.Descendants(s_p + "pic").Single();
        Assert.AreEqual(id, picture.Descendants(s_a + "blip").Single().Attribute(s_r + "embed")!.Value);
        Assert.AreEqual("id=4 name=3D Model 3 descr=Cube", Values(picture.Descendants(s_p + "cNvPr").Single()));
        Assert.AreEqual("x=1000 y=2000 cx=3000 cy=2000", string.Join(' ', picture.Descendants(s_a + "xfrm").Single().Elements().Select(Values)));
        string target = ObjectDecks.Xml(saved, ObjectDecks.Slide1Relationships).Elements().Single(relationship => relationship.Attribute("Id")!.Value == id).Attribute("Target")!.Value;
        CollectionAssert.AreEqual(other, ObjectDecks.Part(saved, target.Replace("../", "ppt/", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void ResizedFrame_ResizesTheModel()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        Model3DFrame frame = Model(presentation);
        frame.Transform = frame.Transform! with { Extent = new Size2D(new Length(600), new Length(400)) };

        XElement size = Element(ObjectDecks.Save(presentation)).Element(s_m + "spPr")!.Descendants(s_a + "ext").Single();

        Assert.AreEqual("cx=600 cy=400", Values(size));
    }

    [TestMethod]
    public void CloneOnAnotherSlide_KeepsTheModel()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        Model3DFrame copy = presentation.Slides[2].Shapes.Shapes.InsertClone(0, Model(presentation));
        copy.View = copy.View with { LookAt = Point(70, 80, 90) };

        byte[] saved = ObjectDecks.Save(presentation);

        Presentation again = ObjectDecks.Load(saved);
        Assert.AreEqual(Point(70, 80, 90), Model(again, 2).View.LookAt);
        Assert.AreEqual(Point(7, 8, 9), Model(again).View.LookAt);
        Assert.AreEqual(Model(again).Model, Model(again, 2).Model);
        Assert.IsNotNull(Model(again, 2).Poster?.Blip.Image);
        Assert.ContainsSingle(ObjectDecks.PartNames(saved).Where(static name => name.EndsWith(".glb", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void CloneInAnotherPresentation_TakesTheModelAlong()
    {
        Presentation target = ObjectDecks.Load(ObjectDecks.Plain(out _, out _));
        _ = target.Slides[0].Shapes.Shapes.InsertClone(0, Model(ObjectDecks.Load(Deck())));

        byte[] saved = ObjectDecks.Save(target);

        Model3DFrame read = Model(ObjectDecks.Load(saved));
        Assert.AreEqual(Point(7, 8, 9), read.View.LookAt);
        Assert.IsNotNull(read.Poster?.Blip.Image);
        string part = Assert.ContainsSingle(ObjectDecks.PartNames(saved).Where(static name => name.EndsWith(".glb", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(s_glb, ObjectDecks.Part(saved, part));
    }

    [TestMethod]
    public void ModelWithoutItsPart_IsReportedAndKept()
    {
        byte[] deck = Deck(target: "../media/missing.glb");
        var sink = new CollectingDiagnosticsSink();
        Presentation presentation = ObjectDecks.Load(deck, sink);

        _ = Assert.ContainsSingle(presentation.Slides[0].Shapes.Shapes.OfType<UnknownGraphicFrame>());
        Assert.ContainsSingle(sink.Diagnostics.Where(static item => item.Code.ToString() == "PS1510"));
        _ = presentation.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(default, new Size2D(new Length(100), new Length(100))), "new");
        AssertSameBlock(deck, ObjectDecks.Save(presentation));
    }

    [TestMethod]
    public void InvalidViews_AreRefused()
    {
        Model3DFrame frame = Model(ObjectDecks.Load(Deck()));

        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.View = frame.View with { MetersPerModelUnit = 0 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.View = frame.View with { OrthographicSize = -1 });
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.View = frame.View with { ModelScale = new Scale3D(double.NaN, 1, 1) });
    }

    [TestMethod]
    public void PowerPointDeck_HasTheViewsSetInPowerPoint()
    {
        byte[] deck = ObjectDecks.Fixture("model3d-views");
        Presentation presentation = ObjectDecks.Load(deck);
        Model3DFrame[] frames = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes.OfType<Model3DFrame>())];

        Assert.HasCount(2, frames);
        Assert.AreEqual(default, frames[0].View.ModelRotation);
        Rotation3D turned = frames[1].View.ModelRotation;
        Assert.AreEqual((30.0, 40.0, 10.0), (turned.Latitude.Degrees, turned.Longitude.Degrees, turned.Revolution.Degrees));
        foreach (Model3DFrame frame in frames)
        {
            Assert.AreEqual("45", frame.View.FieldOfView!.Value.Degrees.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual((1, 1), (frame.Info.Meshes, frame.Info.Materials));
            Assert.IsNotNull(frame.Poster?.Blip.Image);
        }
    }
}
