// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;

namespace PowerSharp.Tests.Shapes;

/// <summary>
/// Tests that a clone loses nothing (T09.08.06, FR-SHP-253): for every shape kind, a shape that has every property group the file format gives it is read from a deck, cloned and written, and the XML of the
/// clone is the XML of the original apart from the IDs. The original is compared with the file first, so that both cannot lose the same thing.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SHP-253")]
[Requirement("FR-SHP-024")]
public sealed class ShapeCloneXmlTests
{
    private const string A = NewShapeXml.A;
    private const string P = NewShapeXml.P;
    private const string CreationId = "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}";
    private const string Ext = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext>";
    private const string Creation = "<a:ext uri=\"{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}\"><a16:creationId xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" id=\"{11111111-2222-3333-4444-555555555555}\"/></a:ext>";
    private const string Decorative = "<a:ext uri=\"{C183D7F6-B498-43B3-948B-1728B52AA6E4}\"><adec:decorative xmlns:adec=\"http://schemas.microsoft.com/office/drawing/2017/decorative\" val=\"0\"/></a:ext>";
    private const string ShapeExtensions = "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000001}\"><x:first/></p:ext><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000002}\"><x:second r:embed=\"rId11\"/></p:ext></p:extLst>";
    private const string Frame = "<a:off x=\"914400\" y=\"457200\"/><a:ext cx=\"1828800\" cy=\"685800\"/>";
    private const string Xfrm = "<a:xfrm rot=\"1800000\" flipH=\"1\" flipV=\"0\">" + Frame + "</a:xfrm>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"><a:alpha val=\"50000\"/></a:srgbClr></a:solidFill>";
    private const string Accent = "<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill>";
    private const string Line = "<a:ln w=\"25400\" cap=\"rnd\">" + Accent + "<a:prstDash val=\"dash\"/><a:round/><a:headEnd type=\"oval\"/><a:tailEnd type=\"triangle\" w=\"lg\" len=\"med\"/></a:ln>";
    private const string Effects = "<a:effectLst><a:glow rad=\"101600\">" + "<a:srgbClr val=\"00FF00\"/></a:glow><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:prstClr val=\"black\"/></a:outerShdw></a:effectLst>";
    private const string Scene = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d>";
    private const string ThreeD = Scene + "<a:sp3d extrusionH=\"76200\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>";
    private const string SpPrExtensions = "<a:extLst>" + Ext + "</a:extLst>";
    private const string Style =
        "<p:style><a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
        + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></a:fontRef></p:style>";
    private const string Text =
        "<a:bodyPr rot=\"60000\" vertOverflow=\"clip\" horzOverflow=\"clip\" vert=\"vert270\" wrap=\"square\" lIns=\"0\" numCol=\"2\" spcCol=\"1000\" anchor=\"ctr\" anchorCtr=\"1\" x:mark=\"1\"><a:prstTxWarp prst=\"textArchUp\"><a:avLst/></a:prstTxWarp>"
        + "<a:normAutofit fontScale=\"92500\" lnSpcReduction=\"10000\"/></a:bodyPr><a:lstStyle><a:lvl1pPr marL=\"0\" algn=\"ctr\"><a:defRPr sz=\"2400\"/></a:lvl1pPr></a:lstStyle>"
        + "<a:p><a:pPr marL=\"342900\" indent=\"-342900\" algn=\"just\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buFont typeface=\"Arial\"/><a:buChar char=\"-\"/><a:tabLst><a:tab pos=\"1000\" algn=\"r\"/></a:tabLst></a:pPr>"
        + "<a:r><a:rPr lang=\"en-US\" sz=\"1800\" b=\"1\">" + Red + "<a:latin typeface=\"+mn-lt\"/><a:hlinkClick r:id=\"rId13\" tooltip=\"go\"/><a:extLst>" + Ext + "</a:extLst></a:rPr><a:t>Hello </a:t></a:r>"
        + "<a:br><a:rPr lang=\"en-US\" sz=\"900\"/></a:br><a:r><a:t> two  spaces </a:t></a:r><a:endParaRPr lang=\"en-US\" sz=\"1800\"/></a:p>"
        + "<a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId11\"/></a:buBlip></a:pPr><a:r><a:t>picture bullet</a:t></a:r></a:p><a:p/>";

    private const string Cell =
        "<a:tc id=\"c1\"><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr algn=\"r\"/><a:r><a:rPr lang=\"en-US\" b=\"1\"><a:hlinkClick r:id=\"rId13\"/></a:rPr><a:t>cell</a:t></a:r></a:p></a:txBody><a:tcPr marL=\"45720\" marR=\"1\" marT=\"2\" marB=\"3\" "
        + "vert=\"vert\" anchor=\"b\" anchorCtr=\"1\" horzOverflow=\"overflow\"><a:lnL w=\"100\">" + Red + "</a:lnL><a:lnR w=\"200\"><a:noFill/></a:lnR><a:lnT w=\"300\"/><a:lnB w=\"400\"/><a:lnTlToBr w=\"500\"/><a:lnBlToTr w=\"600\"/>" + Accent
        + "<a:extLst>" + Ext + "</a:extLst></a:tcPr></a:tc>";

    /// <summary>Gets one shape of each kind with every property group of the kind.</summary>
    internal static IReadOnlyDictionary<string, string> Kinds { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["auto shape"] = "<p:sp useBgFill=\"1\"><p:nvSpPr>" + NonVisual() + "<p:cNvSpPr><a:spLocks noGrp=\"1\" noTextEdit=\"1\"/><a:extLst>" + Ext + "</a:extLst></p:cNvSpPr>" + Application() + "</p:nvSpPr><p:spPr bwMode=\"gray\">" + Xfrm
            + "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>" + Red + Line + Effects + ThreeD + SpPrExtensions + "</p:spPr>" + Style + "<p:txBody>" + Text + "</p:txBody>" + ShapeExtensions + "</p:sp>",
        ["text box"] = "<p:sp><p:nvSpPr>" + NonVisual() + "<p:cNvSpPr txBox=\"1\"/>" + Application() + "</p:nvSpPr><p:spPr>" + Xfrm + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom><a:noFill/></p:spPr><p:txBody>" + Text + "</p:txBody></p:sp>",
        ["freeform"] = "<p:sp><p:nvSpPr>" + NonVisual() + "<p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + Xfrm + "<a:custGeom><a:avLst><a:gd name=\"adj\" fmla=\"val 7\"/></a:avLst><a:gdLst><a:gd name=\"g\" fmla=\"*/ w 1 2\"/></a:gdLst>"
            + "<a:ahLst><a:ahXY gdRefX=\"adj\" minX=\"0\" maxX=\"9\"><a:pos x=\"g\" y=\"t\"/></a:ahXY></a:ahLst><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"g\" y=\"t\"/></a:cxn></a:cxnLst><a:rect l=\"l\" t=\"t\" r=\"g\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"50\" fill=\"darken\" "
            + "stroke=\"0\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"100\" y=\"50\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom></p:spPr></p:sp>",
        ["shape without geometry"] = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
        ["connector"] = "<p:cxnSp><p:nvCxnSpPr>" + NonVisual() + "<p:cNvCxnSpPr><a:cxnSpLocks noMove=\"1\"/></p:cNvCxnSpPr>" + Application() + "</p:nvCxnSpPr><p:spPr bwMode=\"auto\">" + Xfrm
            + "<a:prstGeom prst=\"bentConnector3\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 40000\"/></a:avLst></a:prstGeom>" + Line + Effects + SpPrExtensions + "</p:spPr>" + Style + ShapeExtensions + "</p:cxnSp>",
        ["picture"] = "<p:pic><p:nvPicPr>" + NonVisual() + "<p:cNvPicPr preferRelativeResize=\"0\"><a:picLocks noChangeAspect=\"1\" noCrop=\"1\"/></p:cNvPicPr>" + Application() + "</p:nvPicPr>"
            + "<p:blipFill dpi=\"96\" rotWithShape=\"1\"><a:blip r:embed=\"rId10\" cstate=\"print\"><a:lum bright=\"20000\"/><a:extLst>" + Ext + "</a:extLst></a:blip><a:srcRect l=\"10000\" t=\"5000\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
            + "<p:spPr bwMode=\"auto\">" + Xfrm + "<a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom>" + Red + Line + Effects + ThreeD + SpPrExtensions + "</p:spPr>" + Style + ShapeExtensions + "</p:pic>",
        ["table"] = "<p:graphicFrame bwMode=\"gray\"><p:nvGraphicFramePr>" + NonVisual() + "<p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\" noDrilldown=\"1\"/></p:cNvGraphicFramePr>" + Application() + "</p:nvGraphicFramePr><p:xfrm>" + Frame + "</p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + AreaDecks.TableUri + "\"><a:tbl><a:tblPr firstRow=\"1\" bandRow=\"1\" lastCol=\"0\">" + Red + Effects + "<a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId><a:extLst>" + Ext + "</a:extLst></a:tblPr>"
            + "<a:tblGrid><a:gridCol w=\"2000000\">" + GridId("9D8B030D-6E8A-4147-A177-3AD203B41FA5", "colId", 7) + "</a:gridCol><a:gridCol w=\"3000000\"/></a:tblGrid><a:tr h=\"370840\">" + Cell.Replace("<a:tc id", "<a:tc gridSpan=\"2\" id", StringComparison.Ordinal)
            + Cell.Replace("<a:tc id", "<a:tc hMerge=\"1\" id", StringComparison.Ordinal) + GridId("0D108BD9-81ED-4DB2-BD59-A6C34878D82A", "rowId", 8) + "</a:tr><a:tr h=\"370841\">" + Cell.Replace("<a:tc id", "<a:tc rowSpan=\"1\" id", StringComparison.Ordinal)
            + Cell + "</a:tr></a:tbl></a:graphicData></a:graphic>" + ShapeExtensions + "</p:graphicFrame>",
        ["unknown graphic frame"] = "<p:graphicFrame bwMode=\"gray\"><p:nvGraphicFramePr>" + NonVisual() + "<p:cNvGraphicFramePr><a:graphicFrameLocks noResize=\"1\"/></p:cNvGraphicFramePr>" + Application() + "</p:nvGraphicFramePr><p:xfrm>" + Frame + "</p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"urn:test:other\"><x:other r:id=\"rId11\"/></a:graphicData></a:graphic>" + ShapeExtensions + "</p:graphicFrame>",
        ["ink"] = "<p:contentPart p14:bwMode=\"auto\" r:id=\"rId12\"><p14:nvContentPartPr><p14:cNvPr id=\"2\" name=\"Ink\" descr=\"d\"/><p14:cNvContentPartPr><a14:cpLocks noGrp=\"1\"/></p14:cNvContentPartPr><p14:nvPr/></p14:nvContentPartPr>"
            + "<p14:xfrm rot=\"60000\"><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></p14:xfrm></p:contentPart>",
        ["unknown shape"] = "<x:gadget r:id=\"rId11\"><x:nv><x:cNvPr name=\"a &gt; b\" id=\"2\"/></x:nv><x:more r:id=\"rId10\">text</x:more></x:gadget>",
        ["group"] = "<p:grpSp><p:nvGrpSpPr>" + NonVisual() + "<p:cNvGrpSpPr><a:grpSpLocks noUngrp=\"1\"/></p:cNvGrpSpPr>" + Application() + "</p:nvGrpSpPr><p:grpSpPr bwMode=\"white\"><a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"10\" y=\"20\"/>"
            + "<a:ext cx=\"3000\" cy=\"4000\"/><a:chOff x=\"1\" y=\"2\"/><a:chExt cx=\"300\" cy=\"400\"/></a:xfrm>" + Red + Effects + Scene + SpPrExtensions + "</p:grpSpPr><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"In\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:grpFill/></p:spPr></p:sp>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"4\" name=\"Inner\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/><p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"5\" name=\"C\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp></p:grpSp>" + ShapeExtensions + "</p:grpSp>",
    };

    public static IEnumerable<object[]> KindNames => Kinds.Keys.Select(static kind => new object[] { kind });

    // cNvPr with every attribute, both links and the extensions of the model and an unknown one.
    private static string NonVisual()
    {
        return "<p:cNvPr id=\"2\" name=\" Näme \" descr=\"alt\" hidden=\"1\" title=\"\"><a:hlinkClick r:id=\"rId13\" tooltip=\"tip\"/><a:hlinkHover r:id=\"rId13\"/><a:extLst>" + Creation + Decorative + Ext + "</a:extLst></p:cNvPr>";
    }

    private static string Application()
    {
        return "<p:nvPr isPhoto=\"1\" userDrawn=\"1\"><p:extLst><p:ext uri=\"{CCCCCCCC-0000-0000-0000-000000000001}\"><x:app/></p:ext></p:extLst></p:nvPr>";
    }

    private static string GridId(string uri, string element, int value)
    {
        return "<a:extLst><a:ext uri=\"{" + uri + "}\"><a16:" + element + " xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" val=\"" + value + "\"/></a:ext></a:extLst>";
    }

    // Takes out what a clone has of its own: the shape IDs and the creation IDs.
    private static XElement WithoutIds(XElement shape)
    {
        var copy = new XElement(shape);
        foreach (XElement element in copy.DescendantsAndSelf().Where(static e => e.Name.LocalName == "cNvPr").ToArray())
        {
            element.SetAttributeValue("id", null);
            XElement? list = element.Element(XName.Get("extLst", A));
            list?.Elements().Where(static e => (string?)e.Attribute("uri") == CreationId).Remove();
            if (list is { HasElements: false })
            {
                list.Remove();
            }
        }

        // The order of extensions has no meaning, and the reader keeps it beside the model.
        foreach (XElement list in copy.Descendants().Where(static e => e.Name.LocalName == "extLst").ToArray())
        {
            list.ReplaceNodes(list.Elements().OrderBy(static e => (string?)e.Attribute("uri"), StringComparer.Ordinal).ToArray());
        }

        return copy;
    }

    private static XElement[] ShapesOf(XElement page)
    {
        return [.. page.Descendants(XName.Get("spTree", P)).Single().Elements().Skip(2)];
    }

    [TestMethod]
    [DynamicData(nameof(KindNames))]
    public void TheCloneOfAShape_IsWrittenAsTheOriginal_ApartFromTheIds(string kind)
    {
        using Presentation deck = PageRoundTrip.Load(AreaDecks.BuildSlide(Kinds[kind]));
        SlideBase page = PageRoundTrip.PagesOf(deck).Select(static p => p.Key).OfType<Slide>().First();
        Shape original = page.Shapes.Shapes.Single();
        XElement source = ShapesOf(PageRoundTrip.ReadSource(page)).Single();

        Shape clone = page.Shapes.Shapes.InsertClone(1, original);

        Assert.AreSame(original.GetType(), clone.GetType());
        XElement read = ShapesOf(XElement.Load(new MemoryStream(PageRoundTrip.Write(page, out RelationshipCollection kept))))[0];
        string[] lost = [.. PageRoundTrip.Compare(source, kept, read, kept)];
        Assert.IsEmpty(lost, "The original is as in the file: " + string.Join("\n", lost));

        // Without what the readers keep beside the model, which only they can copy (IShapeCloneListener): both are written from the model alone.
        XElement[] written = ShapesOf(XElement.Load(new MemoryStream(PageRoundTrip.Write(page, out RelationshipCollection relationships, asNewPage: true))));
        string[] differences = [.. PageRoundTrip.Compare(WithoutIds(written[0]), relationships, WithoutIds(written[1]), relationships)];
        if (original is PowerSharp.Objects.InkShape)
        {
            // The clone has an ink part of its own.
            differences = [.. differences.Where(static d => !d.StartsWith("p:contentPart/@r:id:", StringComparison.Ordinal))];
        }

        Assert.IsEmpty(differences, string.Join("\n", differences));
    }
}
