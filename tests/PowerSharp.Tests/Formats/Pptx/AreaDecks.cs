// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// One deck for each area whose mapper <see cref="PowerSharp.Formats.Pptx.PageShapeReaders"/> registers (T21.22.03): the first slide of a small package holds shapes of the area, written out here from ECMA-376
/// Part 1 sections 19.3.1 and 20.1 and the Office extensions in the form that the writers produce, so that a save without edits gives the same XML.
/// </summary>
internal static class AreaDecks
{
    public const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";

    private const string Image1 = "/ppt/media/image1.png";
    private const string Image2 = "/ppt/media/image2.png";
    private const string Ink1 = "/ppt/ink/ink1.xml";
    private const string ImageType = RepairDeck.R + "/image";
    private const string InkType = RepairDeck.R + "/customXml";
    private const string InkNs = "http://www.w3.org/2003/InkML";

    private const string Head = "<p:cNvPr id=\"2\" name=\"S\"/>";
    private const string Xfrm = "<a:xfrm><a:off x=\"914400\" y=\"457200\"/><a:ext cx=\"1828800\" cy=\"685800\"/></a:xfrm>";
    private const string Rect = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";
    private const string Accent = "<a:solidFill><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:solidFill>";
    private const string Unknown = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext>";

    private const string Cell = "<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\" b=\"1\"/><a:t>cell</a:t></a:r></a:p><a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId11\"/></a:buBlip></a:pPr><a:r><a:rPr><a:hlinkClick r:id=\"rId13\"/></a:rPr><a:t>link</a:t></a:r></a:p></a:txBody><a:tcPr marL=\"45720\">" + Red + "</a:tcPr></a:tc>";

    private const string Picture =
        "<p:pic><p:nvPicPr><p:cNvPr id=\"4\" name=\"P\" descr=\"alt\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr>"
        + "<p:blipFill><a:blip r:embed=\"rId10\"><a:lum bright=\"20000\"/></a:blip><a:srcRect l=\"10000\" t=\"5000\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
        + "<p:spPr bwMode=\"auto\">" + Xfrm + Rect + "<a:ln w=\"9525\">" + Accent + "</a:ln></p:spPr></p:pic>";

    private const string Ink =
        "<p:contentPart p14:bwMode=\"auto\" r:id=\"rId12\"><p14:nvContentPartPr><p14:cNvPr id=\"5\" name=\"Ink\"/><p14:cNvContentPartPr><a14:cpLocks noGrp=\"1\"/></p14:cNvContentPartPr><p14:nvPr/></p14:nvContentPartPr>"
        + "<p14:xfrm><a:off x=\"1000\" y=\"2000\"/><a:ext cx=\"3000\" cy=\"4000\"/></p14:xfrm></p:contentPart>";

    private const string Math =
        "<a14:m><m:oMathPara xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"><m:oMathParaPr><m:jc m:val=\"centerGroup\"/></m:oMathParaPr>"
        + "<m:oMath><m:f><m:num><m:r><m:t>a</m:t></m:r></m:num><m:den><m:r><m:t>b</m:t></m:r></m:den></m:f></m:oMath></m:oMathPara></a14:m>";

    private const string InlineMath =
        "<a14:m><m:oMath xmlns:m=\"http://schemas.openxmlformats.org/officeDocument/2006/math\"><m:r><m:t>c</m:t></m:r></m:oMath></a14:m>";

    /// <summary>The areas, by name, each with the shapes of its slide.</summary>
    public static IReadOnlyDictionary<string, string> Shapes { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["geometry"] = Sp(Xfrm + "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>")
            + Sp(
                Xfrm + "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"50\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
                + "<a:lnTo><a:pt x=\"100\" y=\"50\"/></a:lnTo><a:close/></a:path></a:pathLst></a:custGeom>",
                id: 3),
        ["transform"] = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"10\" y=\"20\"/><a:ext cx=\"3000\" cy=\"4000\"/>"
            + "<a:chOff x=\"1\" y=\"2\"/><a:chExt cx=\"300\" cy=\"400\"/></a:xfrm>" + Red + "</p:grpSpPr>" + Sp(Xfrm + Rect, id: 3) + "</p:grpSp>"
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"4\" name=\"Other\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"7\" y=\"8\"/><a:ext cx=\"9\" cy=\"10\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"urn:test:other\"><x:other/></a:graphicData></a:graphic></p:graphicFrame>",
        ["fill"] = Sp(
                Xfrm + Rect + "<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"accent1\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"00FF00\"><a:alpha val=\"50000\"/></a:srgbClr></a:gs></a:gsLst>"
                + "<a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>")
            + Sp(Xfrm + Rect + "<a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"rId10\"/><a:srcRect/><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/></a:blipFill>", id: 3)
            + Sp(Xfrm + Rect + "<a:pattFill prst=\"pct5\"><a:fgClr><a:srgbClr val=\"FF0000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill><a:extLst>" + Unknown + "</a:extLst>", id: 4),
        ["line"] = Sp(Xfrm + Rect + "<a:noFill/><a:ln w=\"25400\" cap=\"rnd\">" + Accent + "<a:prstDash val=\"dash\"/><a:round/><a:headEnd type=\"oval\"/><a:tailEnd type=\"triangle\" w=\"lg\" len=\"med\"/></a:ln>"),
        ["connector"] = "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"2\" name=\"C\"/><p:cNvCxnSpPr><a:stCxn id=\"3\" idx=\"1\"/><a:endCxn id=\"4\" idx=\"2\"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr>" + Xfrm
            + "<a:prstGeom prst=\"bentConnector3\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 40000\"/></a:avLst></a:prstGeom><a:ln w=\"12700\"><a:tailEnd type=\"triangle\"/></a:ln></p:spPr>"
            + "<p:style><a:lnRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
            + "<a:fontRef idx=\"minor\"><a:schemeClr val=\"tx1\"/></a:fontRef></p:style></p:cxnSp>" + Sp(Xfrm + Rect, id: 3) + Sp(Xfrm + Rect, id: 4),
        ["effects and 3D"] = Sp(
            Xfrm + Rect + Red + "<a:effectLst><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:prstClr val=\"black\"><a:alpha val=\"40000\"/></a:prstClr></a:outerShdw></a:effectLst>"
            + "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d extrusionH=\"76200\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>"),
        ["picture"] = Picture,
        ["table"] = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"5000000\" cy=\"741680\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl>"
            + "<a:tblPr firstRow=\"1\" bandRow=\"1\"><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"2000000\"/><a:gridCol w=\"3000000\"/></a:tblGrid>"
            + "<a:tr h=\"370840\">" + Cell + Cell + "</a:tr><a:tr h=\"370840\">" + Cell + Cell + "</a:tr></a:tbl></a:graphicData></a:graphic>"
            + "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000001}\"><x:first/></p:ext><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000002}\"><x:second/></p:ext></p:extLst></p:graphicFrame>",
        ["text"] = Sp(
            Xfrm + Rect,
            "<a:bodyPr wrap=\"square\" lIns=\"0\" anchor=\"ctr\"><a:normAutofit fontScale=\"92500\" lnSpcReduction=\"10000\"/></a:bodyPr><a:lstStyle><a:lvl1pPr marL=\"0\" algn=\"ctr\"><a:defRPr sz=\"2400\"/></a:lvl1pPr></a:lstStyle>"
            + "<a:p><a:pPr marL=\"342900\" indent=\"-342900\" algn=\"just\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buFont typeface=\"Arial\"/><a:buChar char=\"-\"/></a:pPr><a:r><a:rPr lang=\"en-US\" sz=\"1800\" b=\"1\">" + Red
            + "<a:latin typeface=\"+mn-lt\"/><a:hlinkClick r:id=\"rId13\" tooltip=\"go\"/></a:rPr><a:t>Hello </a:t></a:r><a:br><a:rPr lang=\"en-US\"/></a:br><a:r><a:t> two  spaces </a:t></a:r>"
            + "<a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:rPr lang=\"en-US\"/><a:t>7</a:t></a:fld><a:endParaRPr lang=\"en-US\" sz=\"1800\"/></a:p>"
            + "<a:p><a:pPr><a:buBlip><a:blip r:embed=\"rId11\"/></a:buBlip></a:pPr><a:r><a:t>picture bullet</a:t></a:r></a:p><a:p/>"),
        ["math"] = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"a14\">" + Sp(Xfrm + Rect, "<a:bodyPr/><a:lstStyle/><a:p>" + Math + "</a:p>")
            + "</mc:Choice><mc:Fallback>" + Sp(Xfrm + Rect + "<a:blipFill><a:blip r:embed=\"rId10\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>", "<a:bodyPr/><a:lstStyle/><a:p><a:r><a:t> </a:t></a:r></a:p>")
            + "</mc:Fallback></mc:AlternateContent>" + Sp(Xfrm + Rect, "<a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>x </a:t></a:r>" + InlineMath + "</a:p>", 3),
        ["ink"] = "<mc:AlternateContent xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\"><mc:Choice Requires=\"p14\">" + Ink + "</mc:Choice><mc:Fallback>" + Picture.Replace("id=\"4\"", "id=\"5\"", StringComparison.Ordinal)
            + "</mc:Fallback></mc:AlternateContent>" + Ink.Replace("id=\"5\"", "id=\"6\"", StringComparison.Ordinal),
    };

    /// <summary>Builds the deck of an area.</summary>
    public static byte[] Build(string area)
    {
        return BuildSlide(Shapes[area]);
    }

    /// <summary>Builds a deck whose first slide has the given shapes; <c>rId10</c> and <c>rId11</c> are images, <c>rId12</c> is ink and <c>rId13</c> an external link.</summary>
    public static byte[] BuildSlide(string shapes)
    {
        return CreateSlide(shapes).Build();
    }

    /// <summary>Makes the builder of <see cref="BuildSlide"/>, to which a test adds what else its shapes refer to.</summary>
    public static OpcBuilder CreateSlide(string shapes)
    {
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\""
            + " xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" xmlns:x=\"urn:test:x\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree></p:cSld></p:sld>";
        OpcBuilder builder = new RepairDeck().With(RepairDeck.Slide1, slide).Build();
        BuilderPart part = builder.Parts.Single(static p => p.PartName == RepairDeck.Slide1);
        _ = part.AddRelationship(ImageType, "../media/image1.png", id: "rId10");
        _ = part.AddRelationship(ImageType, "../media/image2.png", id: "rId11");
        _ = part.AddRelationship(InkType, "../ink/ink1.xml", id: "rId12");
        _ = part.AddRelationship(RepairDeck.R + "/hyperlink", "https://example.com/", OpcTargetMode.External, "rId13");
        _ = builder.AddPart(Image1, "image/png", Png(1));
        _ = builder.AddPart(Image2, "image/png", Png(2));
        _ = builder.AddPart(
            Ink1,
            "application/inkml+xml",
            Encoding.UTF8.GetBytes(
                "<inkml:ink xmlns:inkml=\"" + InkNs + "\"><inkml:definitions><inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"s0\"><inkml:traceFormat>"
                + "<inkml:channel name=\"X\" type=\"integer\" max=\"32767\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" max=\"32767\" units=\"cm\"/></inkml:traceFormat></inkml:inkSource></inkml:context>"
                + "<inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.035\" units=\"cm\"/></inkml:brush></inkml:definitions>"
                + "<inkml:trace contextRef=\"#ctx0\" brushRef=\"#br0\">10 20, 30 40, 50 60</inkml:trace></inkml:ink>"));
        return builder;
    }

    /// <summary>Builds a deck whose first slide has a shape for each preset name, with identifiers from 2 on.</summary>
    public static byte[] BuildPresets(IReadOnlyList<string> presets)
    {
        return BuildSlide(string.Concat(presets.Select(static (preset, i) => Sp(Xfrm + "<a:prstGeom prst=\"" + preset + "\"><a:avLst/></a:prstGeom>", id: i + 2))));
    }

    private static string Sp(string properties, string? text = null, int id = 2)
    {
        return "<p:sp><p:nvSpPr>" + Head.Replace("id=\"2\"", "id=\"" + id + "\"", StringComparison.Ordinal) + "<p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>" + properties + "</p:spPr>"
            + (text is null ? string.Empty : "<p:txBody>" + text + "</p:txBody>") + "</p:sp>";
    }

    // The signature and header of a PNG of one pixel, told apart by its width.
    private static byte[] Png(byte width)
    {
        return
        [
            0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
            0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, width, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, (byte)'I', (byte)'E', (byte)'N', (byte)'D', 0, 0, 0, 0,
        ];
    }
}
