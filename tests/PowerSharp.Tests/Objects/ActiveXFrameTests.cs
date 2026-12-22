// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-133")]
[Requirement("FR-MED-135")]
[Requirement("SR-MED-043")]
public sealed class ActiveXFrameTests
{
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Vml = "ppt/drawings/vmlDrawing1.vml";

    private const string Drawing =
        "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">"
        + "<v:shape id=\"_x0000_s1025\" style=\"position:absolute;left:10pt;top:20pt;width:30pt;height:40pt\"><v:imagedata o:title=\"a&gt;b\"/></v:shape>"
        + "<v:rect id=\"other\" style=\"position:absolute;left:1pt;top:1pt;width:1pt;height:1pt\"/></xml>";

    // A control of the form of PowerPoint 2007: no picture, the place is that of the VML shape.
    private static byte[] Deck()
    {
        byte[] package = ObjectDecks.Plain(out _, out _);
        return ObjectDecks.Edit(
            package,
            slide => slide.Replace("</p:spTree>", "</p:spTree><p:controls><p:control spid=\"_x0000_s1025\" name=\"Old1\" r:id=\"rIdControl\" imgW=\"381000\" imgH=\"508000\"/></p:controls>", StringComparison.Ordinal),
            ObjectDecks.Relationship("rIdControl", Office + "control", "../activeX/activeX1.xml") + ObjectDecks.Relationship("rIdVml", Office + "vmlDrawing", "../drawings/vmlDrawing1.vml"),
            ("ppt/activeX/activeX1.xml", "application/vnd.ms-office.activeX+xml", Encoding.UTF8.GetBytes(
                "<ax:ocx ax:classid=\"{6BF52A52-394A-11D3-B153-00C04F79FAA6}\" ax:persistence=\"persistPropertyBag\" xmlns:ax=\"http://schemas.microsoft.com/office/2006/activeX\"><ax:ocxPr ax:name=\"URL\" ax:value=\"a\"/></ax:ocx>")),
            (Vml, "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(Drawing)));
    }

    [TestMethod]
    public void FrameOfAControlWithoutPicture_ComesFromTheVmlShape()
    {
        ActiveXControl control = ObjectDecks.Load(Deck()).Slides[0].Controls.Single();

        // Points are 12,700 EMU.
        Assert.AreEqual(
            (127_000L, 254_000L, 381_000L, 508_000L),
            (control.Frame.X.Emu, control.Frame.Y.Emu, control.Frame.Width.Emu, control.Frame.Height.Emu));
    }

    [TestMethod]
    public void ChangedFrame_MovesTheVmlShape()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        ActiveXControl control = presentation.Slides[0].Controls.Single();
        control.Frame = new ShapeFrame(new Length(25_400), new Length(38_100), new Length(50_800), new Length(63_500), default, false, false);

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.AreEqual(
            Drawing.Replace("left:10pt;top:20pt;width:30pt;height:40pt", "left:2pt;top:3pt;width:4pt;height:5pt", StringComparison.Ordinal),
            ObjectDecks.Text(saved, Vml));
    }

    [TestMethod]
    public void RemovedControl_LeavesNoElementPartsOrShape()
    {
        Presentation presentation = ObjectDecks.Load(Deck());
        Slide slide = presentation.Slides[0];
        Assert.IsTrue(slide.Controls.Remove(slide.Controls.Single()));

        byte[] saved = ObjectDecks.Save(presentation);

        Assert.IsFalse(ObjectDecks.PartNames(saved).Any(static name => name.Contains("activeX", StringComparison.Ordinal)));
        Assert.IsFalse(ObjectDecks.Text(saved, ObjectDecks.Slide1Relationships).Contains("control", StringComparison.Ordinal));
        Assert.IsFalse(ObjectDecks.Xml(saved, ObjectDecks.Slide1).Descendants(XName.Get("control", "http://schemas.openxmlformats.org/presentationml/2006/main")).Any());
        string drawing = ObjectDecks.Text(saved, Vml);
        Assert.AreEqual(Drawing[..Drawing.IndexOf("<v:shape", StringComparison.Ordinal)] + Drawing[Drawing.IndexOf("<v:rect", StringComparison.Ordinal)..], drawing);
        Assert.IsEmpty(ObjectDecks.Load(saved).Slides[0].Controls);
    }
}
