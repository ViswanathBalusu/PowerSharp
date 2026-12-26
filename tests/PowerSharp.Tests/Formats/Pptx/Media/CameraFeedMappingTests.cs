// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using System.Xml.Linq;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.Media;

/// <summary>Camera feeds, known by the cameo placeholder type of [MS-PPTX] 2.22 (T15.14.01, FR-MED-220, SR-MED-090).</summary>
[TestClass]
public sealed class CameraFeedMappingTests
{
    private static readonly XNamespace s_p232 = "http://schemas.microsoft.com/office/powerpoint/2023/02/main";

    [TestMethod]
    public void ACameoPlaceholderPicture_IsACameraFeed_AndItsMarkerIsKept()
    {
        byte[] package = ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("cameo"));

        using Presentation presentation = ObjectDecks.Load(package);
        CameraFeedFrame camera = presentation.Slides[0].Shapes.Shapes.OfType<CameraFeedFrame>().Single();
        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual(ShapeKind.CameraFeed, camera.Kind);
        Assert.IsTrue(camera.IsCameo);
        Assert.AreEqual("Camera", camera.Name);
        XElement marker = ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(s_p232 + "cameo").Single();
        Assert.AreEqual(s_p232 + "type", marker.Parent!.Name);
        using Presentation again = ObjectDecks.Load(saved);
        Assert.HasCount(1, again.Slides[0].Shapes.Shapes.OfType<CameraFeedFrame>());
    }

    [TestMethod]
    public void APlaceholderPictureOfAnotherType_StaysAPicture()
    {
        using Presentation presentation = ObjectDecks.Load(ObjectDecks.WithShapes(ObjectDecks.Plain(out _, out _), Picture("unknown")));

        PictureFrame picture = presentation.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();

        Assert.AreEqual(ShapeKind.Picture, picture.Kind);
        Assert.IsFalse(picture.IsCameo);
    }

    internal static string Picture(string type)
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"20\" name=\"Camera\"/><p:cNvPicPr/><p:nvPr><p:ph type=\"body\" idx=\"10\"><p:extLst>"
            + "<p:ext uri=\"{00000000-0000-0000-0000-000000000232}\"><p232:phTypeExt xmlns:p232=\"" + s_p232.NamespaceName + "\"><p232:type><p232:" + type + "/></p232:type></p232:phTypeExt></p:ext>"
            + "</p:extLst></p:ph></p:nvPr></p:nvPicPr><p:blipFill><a:blip/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
    }
}
