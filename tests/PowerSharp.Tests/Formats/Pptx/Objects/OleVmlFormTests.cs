// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Vml;
using PowerSharp.Objects;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Objects;

/// <summary>The VML form of embedded objects (T15.07.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-MED-025")]
[Requirement("FR-MED-091")]
public sealed class OleVmlFormTests
{
    private const string Part = "ppt/drawings/vmlDrawing1.vml";
    private const string VmlType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/vmlDrawing";
    private const string ContentType = "application/vnd.openxmlformats-officedocument.vmlDrawing";
    private const string Style = "position:absolute;left:1pt;top:2pt;width:3pt;height:4pt;z-index:2";
    private const string Moved = "position:absolute;left:72pt;top:36.5pt;width:144pt;height:100pt;z-index:2";
    private const string Vml =
        "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"\r\n xmlns:o=\"urn:schemas-microsoft-com:office:office\">\r\n <o:shapelayout v:ext=\"edit\"/>\n"
        + " <v:shape id=\"_x0000_s1025\" style='" + Style + "'/>\r <v:shape id=\"_x0000_s1026\" type=\"#_x0000_t75\"\n  style='" + Style + "' o:ole=\"\">\n  <v:imagedata o:title=\"caf\u00E9 &amp; more\"/></v:shape>\n</xml>";

    private static byte[] Deck(string vml, string spid = "_x0000_s1026")
    {
        return ObjectDecks.Edit(
            OleObjectReaderTests.Deck(attributes: $"spid=\"{spid}\""),
            static slide => slide,
            ObjectDecks.Relationship("rIdVml", VmlType, "../drawings/vmlDrawing1.vml"),
            (Part, ContentType, Encoding.UTF8.GetBytes(vml)));
    }

    private static byte[] Move(Presentation presentation)
    {
        OleObjectWriterTests.Frames(presentation)[0].Transform = new DeclaredTransform(
            new Point2D(Length.FromPoints(72), Length.FromPoints(36.5)),
            new Size2D(Length.FromPoints(144), Length.FromPoints(100)),
            null,
            null,
            null);
        return ObjectDecks.Save(presentation);
    }

    [TestMethod]
    public void AMovedObject_MovesItsVmlShapeAndNothingElse()
    {
        byte[] saved = Move(ObjectDecks.Load(Deck(Vml)));

        int second = Vml.LastIndexOf(Style, StringComparison.Ordinal);
        Assert.AreEqual(string.Concat(Vml.AsSpan(0, second), Moved, Vml.AsSpan(second + Style.Length)), ObjectDecks.Text(saved, Part));
        XElement[] objects = [.. OleObjectWriterTests.Objects(saved)];
        Assert.HasCount(2, objects);
        Assert.IsTrue(Array.TrueForAll(objects, static element => element.Attribute("spid")!.Value == "_x0000_s1026"));
        Assert.Contains(VmlType, ObjectDecks.Text(saved, ObjectDecks.Slide1Relationships));
    }

    [TestMethod]
    public void AnObjectThatDidNotMove_LeavesThePartAsItIs()
    {
        Presentation presentation = ObjectDecks.Load(Deck(Vml));
        OleObjectWriterTests.Frames(presentation)[0].ObjectName = "Other";

        Assert.AreEqual(Vml, ObjectDecks.Text(ObjectDecks.Save(presentation), Part));
    }

    [TestMethod]
    public void AMovedClone_LeavesTheShapeOfItsOriginal()
    {
        Presentation presentation = ObjectDecks.Load(Deck(Vml));
        _ = presentation.Slides[0].Shapes.Shapes.InsertClone(0, OleObjectWriterTests.Frames(presentation)[0]);

        Assert.AreEqual(Vml, ObjectDecks.Text(Move(presentation), Part));
    }

    [TestMethod]
    [DataRow("<xml><p>unclosed</xml>")]
    [DataRow("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"_x0000_s1026\"/></xml>")]
    [DataRow("<xml xmlns:v=\"urn:schemas-microsoft-com:vml\"><v:shape id=\"other\" style=\"left:1pt\"/></xml>")]
    [DataRow("<!DOCTYPE xml [<!ENTITY a \"b\">]><xml/>")]
    [DataRow("")]
    public void APartWithoutTheShape_IsKept(string vml)
    {
        byte[] saved = Move(ObjectDecks.Load(Deck(vml)));

        Assert.AreEqual(vml, ObjectDecks.Text(saved, Part));
        Assert.AreEqual("144", (long.Parse(OleObjectWriterTests.Objects(saved).Last().Descendants(XName.Get("ext", "http://schemas.openxmlformats.org/drawingml/2006/main")).Single().Attribute("cx")!.Value, System.Globalization.CultureInfo.InvariantCulture) / 12_700).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    [DataRow("", "left:1pt;top:2pt;width:3pt;height:4.5pt")]
    [DataRow("position:absolute", "position:absolute;left:1pt;top:2pt;width:3pt;height:4.5pt")]
    [DataRow("position:absolute;", "position:absolute;left:1pt;top:2pt;width:3pt;height:4.5pt")]
    [DataRow("margin-left:9in; margin-top:8pt;WIDTH:7px;height:6pt;mso-wrap-style:tight", "margin-left:1pt; margin-top:2pt;WIDTH:3pt;height:4.5pt;mso-wrap-style:tight")]
    [DataRow("left:0;margin-left:9pt;top:0;margin-top:8pt;width:1;height:2", "left:1pt;margin-left:0;top:2pt;margin-top:0;width:3pt;height:4.5pt")]
    public void SetFrame_ChangesTheFourLengths(string style, string expected)
    {
        var frame = new Rect2D(new Point2D(Length.FromPoints(1), Length.FromPoints(2)), new Size2D(Length.FromPoints(3), Length.FromPoints(4.5)));

        Assert.AreEqual(expected, VmlDrawingPart.SetFrame(style, frame));
    }
}
