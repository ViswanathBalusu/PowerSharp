// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Fuzz.Targets;

namespace PowerSharp.Fuzz.Scene;

/// <summary>
/// The seeds of <see cref="SceneBuildFuzzTarget"/>: decks of one slide that lead to the parts of scene construction, each below the length that the engine keeps. The fixture decks of the scene
/// tests are larger than that, so their contents are written here in short.
/// </summary>
internal static class SceneSeedPackages
{
    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Solid = "<a:solidFill>" + Red + "</a:solidFill>";
    private const string Accent = "<a:schemeClr val=\"accent1\"><a:lumMod val=\"50000\"/><a:alpha val=\"40000\"/></a:schemeClr>";
    private const string Rectangle = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Linear = "<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Accent + "</a:gs></a:gsLst><a:lin ang=\"2700000\" scaled=\"1\"/><a:tileRect r=\"-50000\"/></a:gradFill>";

    /// <summary>Gets tokens that the shape seeds do not use: extreme numbers and other fills, lines, effects and text settings.</summary>
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "27273042316900", "-27273042329600", "2147483647", "-2147483648", "21600000", "<a:noFill/>", "<a:grpFill/>", "<a:path path=\"rect\"/>", "<a:prstDash val=\"sysDashDotDot\"/>",
        "<a:custDash><a:ds d=\"0\" sp=\"0\"/></a:custDash>", "<a:softEdge rad=\"2147483647\"/>", "<a:reflection/>", "<a:blur rad=\"0\"/>", "<a:normAutofit fontScale=\"1000\"/>", "<a:spAutoFit/>",
        "vert=\"eaVert\"", "numCol=\"16\"", "rtl=\"1\"", "flipH=\"1\"", "rot=\"-1\"", "prst=\"cloudCallout\"", "prst=\"textCircle\"", "gridSpan=\"3\"", "rowSpan=\"99\"", "hMerge=\"1\"", "hidden=\"1\"",
    ];

    /// <summary>Creates the seeds.</summary>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Create()
    {
        return
        [
            // Fills, lines and a background.
            Deck(
                Shape(2, Rectangle + Linear + "<a:ln w=\"38100\" cap=\"rnd\" cmpd=\"thickThin\">" + Solid + "<a:prstDash val=\"dash\"/><a:round/><a:headEnd type=\"triangle\"/></a:ln>")
                + Shape(3, "<a:prstGeom prst=\"star5\"><a:avLst><a:gd name=\"adj\" fmla=\"val 20000\"/></a:avLst></a:prstGeom><a:pattFill prst=\"dkHorz\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Accent + "</a:bgClr></a:pattFill>", turn: " rot=\"2700000\" flipV=\"1\"")
                + Connector(4),
                "<p:bg><p:bgPr>" + Linear + "<a:effectLst/></p:bgPr></p:bg>"),

            // A path of its own.
            Deck(Shape(2, "<a:custGeom><a:avLst/><a:gdLst><a:gd name=\"m\" fmla=\"*/ w 1 2\"/></a:gdLst><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"100\" h=\"100\" fill=\"darken\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo>"
                + "<a:cubicBezTo><a:pt x=\"10\" y=\"90\"/><a:pt x=\"90\" y=\"90\"/><a:pt x=\"100\" y=\"0\"/></a:cubicBezTo><a:arcTo wR=\"20\" hR=\"10\" stAng=\"0\" swAng=\"5400000\"/><a:close/></a:path></a:pathLst></a:custGeom>" + Solid)),

            // Groups with a scale, in each other.
            Deck(Group(2, Shape(3, Rectangle + "<a:grpFill/>") + Group(4, Shape(5, "<a:prstGeom prst=\"ellipse\"/>" + Solid)))),

            // Effects and three dimensions.
            Deck(
                Shape(2, Rectangle + Solid + "<a:effectLst><a:glow rad=\"63500\">" + Red + "</a:glow><a:innerShdw blurRad=\"50800\" dist=\"25400\" dir=\"5400000\">" + Accent + "</a:innerShdw><a:outerShdw blurRad=\"40000\" dist=\"23000\" dir=\"5400000\" sx=\"90000\" kx=\"1200000\" algn=\"b\">" + Red + "</a:outerShdw>"
                    + "<a:reflection blurRad=\"6350\" stA=\"50000\" endPos=\"50000\" dir=\"5400000\" sy=\"-100000\"/></a:effectLst>")
                + Shape(3, Rectangle + Solid + "<a:scene3d><a:camera prst=\"perspectiveFront\"><a:rot lat=\"600000\" lon=\"1200000\" rev=\"0\"/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d extrusionH=\"76200\" prstMaterial=\"metal\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>")),

            // Text: bullets, tabs, fields, columns, both directions and a warp.
            Deck(
                Shape(2, Rectangle, "<a:bodyPr numCol=\"2\" spcCol=\"91440\" anchor=\"ctr\"><a:normAutofit fontScale=\"70000\" lnSpcReduction=\"20000\"/></a:bodyPr><a:p><a:pPr marL=\"342900\" indent=\"-342900\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buFont typeface=\"Arial\"/><a:buAutoNum type=\"arabicPeriod\"/></a:pPr>"
                    + "<a:r><a:rPr sz=\"2800\" b=\"1\" u=\"wavy\" strike=\"sngStrike\" baseline=\"30000\" spc=\"300\"><a:ln>" + Solid + "</a:ln>" + Linear + "</a:rPr><a:t>One\ttwo</a:t></a:r><a:br/><a:fld id=\"{B6F15528-21DE-4FAA-801E-634DDDAF4B2B}\" type=\"slidenum\"><a:t>1</a:t></a:fld></a:p>"
                    + "<a:p><a:pPr algn=\"just\" rtl=\"1\"><a:buChar char=\"-\"/></a:pPr><a:r><a:t>\u05D0\u05D1 12 \u0628\u0627</a:t></a:r></a:p>")
                + Shape(3, Rectangle, "<a:bodyPr vert=\"vert270\"><a:prstTxWarp prst=\"textWave1\"><a:avLst/></a:prstTxWarp></a:bodyPr><a:p><a:r><a:t>Warp</a:t></a:r></a:p>")),

            // A table with merged cells.
            Deck("<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"4000000\" cy=\"800000\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl>"
                + "<a:tblPr firstRow=\"1\" bandRow=\"1\"/><a:tblGrid><a:gridCol w=\"2000000\"/><a:gridCol w=\"2000000\"/></a:tblGrid><a:tr h=\"400000\">" + Cell("A", " gridSpan=\"2\"", "<a:lnB w=\"12700\">" + Solid + "</a:lnB>" + Solid) + Cell(string.Empty, " hMerge=\"1\"", string.Empty) + "</a:tr>"
                + "<a:tr h=\"400000\">" + Cell("B", string.Empty, "<a:lnTlToBr>" + Solid + "</a:lnTlToBr>") + Cell("C", string.Empty, string.Empty) + "</a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>"),

            // A picture whose file is missing, and a shape filled with it.
            Deck("<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"P\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" r:embed=\"rId9\"><a:duotone>" + Red + Accent + "</a:duotone></a:blip><a:srcRect l=\"-10000\" r=\"20000\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill>"
                + "<p:spPr>" + Transform(string.Empty) + Rectangle + "</p:spPr></p:pic>" + Shape(3, Rectangle + "<a:blipFill><a:blip/><a:tile tx=\"1\" ty=\"1\" sx=\"10000\" sy=\"10000\" flip=\"xy\" algn=\"ctr\"/></a:blipFill>")),
        ];
    }

    private static ReadOnlyMemory<byte> Deck(string shapes, string background = "")
    {
        byte[] seed = PptxSeedPackages.WithShapes(shapes, background);
        return seed.Length <= ZipFuzz.SeedLimit
            ? seed
            : throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A scene seed has {seed.Length} bytes, more than the {ZipFuzz.SeedLimit} that the engine keeps."));
    }

    private static string Transform(string turn)
    {
        return "<a:xfrm" + turn + "><a:off x=\"914400\" y=\"914400\"/><a:ext cx=\"3000000\" cy=\"2000000\"/></a:xfrm>";
    }

    private static string Shape(int id, string properties, string text = "<a:bodyPr/><a:p/>", string turn = "")
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr>{Transform(turn)}{properties}</p:spPr><p:txBody>{text}</p:txBody></p:sp>");
    }

    private static string Connector(int id)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"{id}\" name=\"L\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr>{Transform(string.Empty)}<a:prstGeom prst=\"bentConnector3\"/><a:ln w=\"12700\">{Solid}<a:tailEnd type=\"arrow\"/></a:ln></p:spPr></p:cxnSp>");
    }

    private static string Group(int id, string shapes)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"{id}\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm rot=\"600000\"><a:off x=\"0\" y=\"0\"/><a:ext cx=\"4000000\" cy=\"3000000\"/><a:chOff x=\"100000\" y=\"0\"/><a:chExt cx=\"8000000\" cy=\"3000000\"/></a:xfrm>{Solid}</p:grpSpPr>{shapes}</p:grpSp>");
    }

    private static string Cell(string text, string attributes, string properties)
    {
        return "<a:tc" + attributes + "><a:txBody><a:bodyPr/><a:p><a:r><a:t>" + text + "</a:t></a:r></a:p></a:txBody><a:tcPr>" + properties + "</a:tcPr></a:tc>";
    }
}
