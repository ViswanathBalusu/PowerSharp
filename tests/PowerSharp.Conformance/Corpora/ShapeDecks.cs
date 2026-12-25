// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the shape chapter (T09.18.01, TR-SHP-004, TR-SHP-007) and the decks that hold what no file of the store does.</summary>
internal static class ShapeDecks
{
    private static readonly string[] s_kindsWithoutFrame = ["text-box", "unknown-frame", "unknown-element"];
    private static readonly string[] s_pathFills = ["none", "norm", "lighten", "lightenLess", "darken", "darkenLess"];

    private const string Locks = " noGrp=\"1\" noSelect=\"1\" noRot=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\" noEditPoints=\"1\" noAdjustHandles=\"1\" noChangeArrowheads=\"1\" noChangeShapeType=\"1\"";
    private const string Rectangle = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Unknown = " uri=\"{0A1B2C3D-0000-4000-8000-000000000001}\"><x:note xmlns:x=\"urn:powersharp:test\" value=\"1\"/>";
    private const string DrawingList = "<a:extLst><a:ext" + Unknown + "</a:ext></a:extLst>";
    private const string PresentationList = "<p:extLst><p:ext" + Unknown + "</p:ext></p:extLst>";
    private const string Ink = "<inkml:ink xmlns:inkml=\"http://www.w3.org/2003/InkML\"><inkml:definitions><inkml:context xml:id=\"ctx0\"/><inkml:brush xml:id=\"br0\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/></inkml:brush></inkml:definitions>"
        + "<inkml:trace contextRef=\"#ctx0\" brushRef=\"#br0\">0 0, 10 10, 20 5</inkml:trace></inkml:ink>";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_mc = Compatibility;

    // Fills, lines, effects and 3D are of chapter 10, pictures of 14, text of 11, media and objects of 15.
    private static readonly HashSet<string> s_stops = new(
        [
            "a:extLst", "p:extLst", "p:txBody", "a:solidFill", "a:gradFill", "a:blipFill", "a:pattFill", "a:noFill", "a:grpFill", "a:ln", "a:effectLst", "a:effectDag", "a:scene3d", "a:sp3d", "p:custDataLst", "a:hlinkClick",
            "a:hlinkHover", "a:graphicData", "p:ph", "a:audioCd", "a:wavAudioFile", "a:audioFile", "a:videoFile", "a:quickTimeFile", "a:scrgbClr", "a:srgbClr", "a:hslClr", "a:sysClr", "a:schemeClr", "a:prstClr", "p:blipFill",
        ],
        StringComparer.Ordinal);

    private static readonly Dictionary<string, string> s_frames = new(StringComparer.Ordinal)
    {
        ["http://schemas.openxmlformats.org/drawingml/2006/table"] = "table",
        ["http://schemas.openxmlformats.org/drawingml/2006/chart"] = "chart",
        ["http://schemas.microsoft.com/office/drawing/2014/chartex"] = "extended-chart",
        ["http://schemas.openxmlformats.org/drawingml/2006/diagram"] = "diagram",
        ["http://schemas.openxmlformats.org/presentationml/2006/ole"] = "object",
        ["http://schemas.microsoft.com/office/drawing/2017/model3d"] = "model",
        ["http://schemas.microsoft.com/office/powerpoint/2016/slidezoom"] = "slide-zoom",
        ["http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom"] = "section-zoom",
        ["http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom"] = "summary-zoom",
    };

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "shapes",
        Generator = "tests/PowerSharp.Conformance/Corpora/ShapeDecks.cs",
        SchemaCases = static () => SchemaCases.Walk(["p:spTree CT_GroupShape"], s_stops),
        Cases = [.. Cases()],
        Scan = Scan,
    }
        .With("shapes-compatibility", CompatibilityMarkup)
        .With("shapes-custom-geometry", CustomGeometry)
        .With("shapes-duplicate-ids-alternate-content", static () => Duplicates(Alternate(5, "One") + Alternate(5, "Two")), "PS0902")
        .With("shapes-duplicate-ids-animation", static () => Duplicates(FixtureDeck.Shape(5) + FixtureDeck.Shape(5), Appear(5)), "PS0902")
        .With("shapes-duplicate-ids-connector", static () => Duplicates(FixtureDeck.Shape(5) + FixtureDeck.Shape(5) + Connector(6, "<a:stCxn id=\"5\" idx=\"0\"/><a:endCxn id=\"5\" idx=\"2\"/>")), "PS0902")
        .With("shapes-duplicate-ids-group", static () => Duplicates(FixtureDeck.Shape(5) + Group(6, FixtureDeck.Shape(5) + Group(7, FixtureDeck.Shape(5)))), "PS0902")
        .With("shapes-duplicate-ids-root", static () => Duplicates(FixtureDeck.Shape(5) + FixtureDeck.Shape(5) + FixtureDeck.Shape(5)), "PS0902")
        .With("shapes-kinds", Kinds)
        .With("shapes-presets", Presets)
        .With("shapes-transforms", Transforms);

    private static IEnumerable<string> Cases()
    {
        foreach (string kind in s_kindsWithoutFrame.Concat(s_frames.Values))
        {
            yield return "kind:" + kind;
        }

        foreach (string attribute in new[] { "noGrp", "noSelect", "noRot", "noChangeAspect", "noMove", "noResize", "noEditPoints", "noAdjustHandles", "noChangeArrowheads", "noChangeShapeType" })
        {
            yield return "a14:cpLocks@" + attribute;
        }

        yield return "p:contentPart/p14:nvContentPartPr";
        yield return "p:contentPart/p14:xfrm";
        yield return "p:contentPart@p14:bwMode";

        foreach (string transform in new[] { "full", "none", "only-offset", "only-extent", "negative-rotation", "more-than-one-turn", "flipped", "rotated-and-flipped", "group-without-child-space", "zero-child-extent" })
        {
            yield return "transform:" + transform;
        }

        yield return "group:three-deep";
        yield return "group:empty";
        foreach (string form in new[] { "supported-choice", "only-fallback-supported", "several-choices", "no-fallback", "in-group" })
        {
            yield return "alternate-content:" + form;
        }

        foreach (string place in new[] { "root", "group", "alternate-content", "connector", "animation" })
        {
            yield return "duplicate-id:" + place;
        }

        yield return "geometry:formula-in-adjustment";

        // Extensions of a shape (SR-SHP-021 to SR-SHP-026, SR-SHP-036, SR-SHP-074).
        foreach (string token in new[] { "a16:creationId@id", "a16:predDERef@pred", "adec:decorative@val=0", "adec:decorative@val=1", "extension:unknown" })
        {
            yield return token;
        }

        foreach (string owner in new[] { "p:sp", "p:grpSp", "p:cxnSp", "p:pic", "p:graphicFrame", "p:nvPr" })
        {
            yield return owner + "/p:extLst";
        }

        foreach (string owner in new[] { "a:spLocks", "a:grpSpLocks", "a:cxnSpLocks", "a:picLocks", "a:graphicFrameLocks", "p:cNvSpPr", "p:cNvGrpSpPr", "p:cNvCxnSpPr", "p:cNvPicPr", "p:cNvGraphicFramePr" })
        {
            yield return owner + "/a:extLst";
        }

        yield return "a:avLst/a:gd";
    }

    private static void Scan(string part, XElement root, HashSet<string> tokens)
    {
        if (!part.StartsWith("ppt/slide", StringComparison.Ordinal))
        {
            return;
        }

        foreach (XElement element in root.Descendants())
        {
            string? parent = element.Parent?.Name.LocalName;
            switch (element.Name.LocalName)
            {
                case "cNvSpPr" when (string?)element.Attribute("txBox") is "1" or "true":
                    tokens.Add("kind:text-box");
                    break;
                case "graphicData":
                    tokens.Add("kind:" + (s_frames.GetValueOrDefault((string?)element.Attribute("uri") ?? string.Empty) ?? "unknown-frame"));
                    break;
                case "ext" when element.Attribute("uri") is not null && element.Elements().Any(static child => child.Name.NamespaceName == "urn:powersharp:test"):
                    tokens.Add("extension:unknown");
                    break;
                case "spTree" when element.Elements().Any(static child => child.Name.NamespaceName == "urn:powersharp:test"):
                    tokens.Add("kind:unknown-element");
                    break;
                case "spPr" when parent is "sp" or "pic" or "cxnSp" && element.Element(s_a + "xfrm") is null:
                    tokens.Add("transform:none");
                    break;
                case "xfrm" when parent is "spPr" or "grpSpPr" or "graphicFrame":
                    ScanTransform(element, parent == "grpSpPr", tokens);
                    break;
                case "grpSp":
                    if (element.Ancestors(s_p + "grpSp").Count() >= 2)
                    {
                        tokens.Add("group:three-deep");
                    }

                    if (element.Elements().All(static child => child.Name.LocalName is "nvGrpSpPr" or "grpSpPr" or "extLst"))
                    {
                        tokens.Add("group:empty");
                    }

                    break;
                case "gd" when parent == "avLst" && element.Ancestors(s_a + "prstGeom").Any() && !((string?)element.Attribute("fmla") ?? "val").StartsWith("val", StringComparison.Ordinal):
                    tokens.Add("geometry:formula-in-adjustment");
                    break;
                case "AlternateContent" when element.Ancestors(s_p + "spTree").Any() && parent is "spTree" or "grpSp":
                    ScanAlternateContent(element, parent == "grpSp", tokens);
                    break;
                default:
                    break;
            }
        }

        if (root.Descendants(s_p + "spTree").FirstOrDefault() is { } tree)
        {
            ScanDuplicates(tree, root, tokens);
        }
    }

    private static void ScanTransform(XElement transform, bool isGroup, HashSet<string> tokens)
    {
        bool hasOffset = transform.Element(s_a + "off") is not null;
        bool hasExtent = transform.Element(s_a + "ext") is not null;
        tokens.Add(hasOffset ? hasExtent ? "transform:full" : "transform:only-offset" : hasExtent ? "transform:only-extent" : "transform:empty");
        bool isFlipped = (string?)transform.Attribute("flipH") is "1" or "true" || (string?)transform.Attribute("flipV") is "1" or "true";
        long rotation = long.Parse((string?)transform.Attribute("rot") ?? "0", CultureInfo.InvariantCulture);
        if (isFlipped)
        {
            tokens.Add("transform:" + (rotation == 0 ? "flipped" : "rotated-and-flipped"));
        }

        if (rotation < 0)
        {
            tokens.Add("transform:negative-rotation");
        }

        if (rotation > 21_600_000)
        {
            tokens.Add("transform:more-than-one-turn");
        }

        if (isGroup && hasOffset && transform.Element(s_a + "chOff") is null)
        {
            tokens.Add("transform:group-without-child-space");
        }

        if (isGroup && transform.Parent!.Parent!.Name.LocalName == "grpSp" && transform.Element(s_a + "chExt") is { } child && ((string?)child.Attribute("cx") == "0" || (string?)child.Attribute("cy") == "0"))
        {
            tokens.Add("transform:zero-child-extent");
        }
    }

    private static void ScanAlternateContent(XElement alternate, bool isInGroup, HashSet<string> tokens)
    {
        XElement[] choices = [.. alternate.Elements(s_mc + "Choice")];
        bool isSupported = choices.Any(static choice => ((string?)choice.Attribute("Requires"))?.Split(' ').All(static prefix => prefix != "x") == true);
        tokens.Add("alternate-content:" + (isSupported ? "supported-choice" : "only-fallback-supported"));
        if (choices.Length > 1)
        {
            tokens.Add("alternate-content:several-choices");
        }

        if (alternate.Element(s_mc + "Fallback") is null)
        {
            tokens.Add("alternate-content:no-fallback");
        }

        if (isInGroup)
        {
            tokens.Add("alternate-content:in-group");
        }
    }

    private static void ScanDuplicates(XElement tree, XElement root, HashSet<string> tokens)
    {
        // The branches of one shape have the same ID on purpose: a second shape is one that is not in the same AlternateContent.
        var owners = new Dictionary<string, List<XElement>>(StringComparer.Ordinal);
        foreach (XElement properties in tree.Descendants(s_p + "cNvPr"))
        {
            XElement shape = properties.Ancestors(s_mc + "AlternateContent").LastOrDefault() ?? properties.Parent!.Parent!;
            List<XElement> shapes = owners.TryGetValue((string)properties.Attribute("id")!, out List<XElement>? known) ? known : owners[(string)properties.Attribute("id")!] = [];
            if (!shapes.Contains(shape))
            {
                shapes.Add(shape);
            }
        }

        foreach ((string id, List<XElement> shapes) in owners.Where(static pair => pair.Value.Count > 1))
        {
            tokens.Add("duplicate-id:" + (shapes.Any(static shape => shape.Name.LocalName == "AlternateContent") ? "alternate-content" : shapes.Any(static shape => shape.Parent!.Name.LocalName == "grpSp") ? "group" : "root"));
            if (tree.Descendants().Any(end => end.Name.LocalName is "stCxn" or "endCxn" && (string?)end.Attribute("id") == id))
            {
                tokens.Add("duplicate-id:connector");
            }

            if (root.Descendants(s_p + "spTgt").Any(target => (string?)target.Attribute("spid") == id))
            {
                tokens.Add("duplicate-id:animation");
            }
        }
    }

    private static byte[] Presets()
    {
        // Every preset has a:avLst: the writer always writes it, as PowerPoint does (spec 09, open question 22).
        var deck = new FixtureDeck();
        deck.Slide(string.Concat(DrawingValues.Shapes.Select(static (preset, i) => FixtureDeck.Shape(i + 2, geometry: "<a:prstGeom prst=\"" + preset + "\"><a:avLst/></a:prstGeom>")))
            + FixtureDeck.Shape(500, geometry: "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 25000\"/></a:avLst></a:prstGeom>")
            + FixtureDeck.Shape(501, geometry: "<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"*/ w 1 40\"/></a:avLst></a:prstGeom>"));
        return deck.Build();
    }

    private static byte[] CustomGeometry()
    {
        const string Point = "<a:pt x=\"0\" y=\"0\"/>";
        const string Geometry = "<a:custGeom><a:avLst><a:gd name=\"adj1\" fmla=\"val 25000\"/><a:gd name=\"adj2\" fmla=\"val 5400000\"/></a:avLst><a:gdLst><a:gd name=\"x1\" fmla=\"*/ w adj1 100000\"/><a:gd name=\"y1\" fmla=\"+- h 0 x1\"/></a:gdLst>"
            + "<a:ahLst><a:ahXY gdRefX=\"adj1\" minX=\"0\" maxX=\"50000\" gdRefY=\"adj1\" minY=\"0\" maxY=\"50000\"><a:pos x=\"x1\" y=\"t\"/></a:ahXY>"
            + "<a:ahPolar gdRefR=\"adj1\" minR=\"0\" maxR=\"50000\" gdRefAng=\"adj2\" minAng=\"0\" maxAng=\"21599999\"><a:pos x=\"r\" y=\"y1\"/></a:ahPolar></a:ahLst>"
            + "<a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"r\" y=\"vc\"/></a:cxn><a:cxn ang=\"adj2\"><a:pos x=\"hc\" y=\"b\"/></a:cxn></a:cxnLst><a:rect l=\"x1\" t=\"0\" r=\"r\" b=\"y1\"/>";
        const string Path = "<a:moveTo>" + Point + "</a:moveTo><a:lnTo><a:pt x=\"x1\" y=\"0\"/></a:lnTo><a:arcTo wR=\"100\" hR=\"x1\" stAng=\"0\" swAng=\"adj2\"/><a:quadBezTo>" + Point + "<a:pt x=\"50\" y=\"60\"/></a:quadBezTo>"
            + "<a:cubicBezTo>" + Point + "<a:pt x=\"10\" y=\"20\"/><a:pt x=\"30\" y=\"40\"/></a:cubicBezTo><a:close/>";
        string paths = string.Concat(s_pathFills.Select(static fill => "<a:path w=\"100\" h=\"100\" fill=\"" + fill + "\" stroke=\"0\" extrusionOk=\"0\">" + Path + "</a:path>"));
        var deck = new FixtureDeck();
        deck.Slide(FixtureDeck.Shape(2, geometry: Geometry + "<a:pathLst>" + paths + "</a:pathLst></a:custGeom>")
            + FixtureDeck.Shape(3, geometry: "<a:custGeom><a:pathLst/></a:custGeom>")
            + FixtureDeck.Shape(4, geometry: "<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path>" + Path + "</a:path></a:pathLst></a:custGeom>"));
        return deck.Build();
    }

    // Each kind of shape with every lock, every attribute of its properties and an extension at each place that takes one.
    private static byte[] Kinds()
    {
        const string Style = "<p:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef>"
            + "<a:fontRef idx=\"none\"/></p:style>";
        const string Creation = "<a:ext uri=\"{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}\"><a16:creationId xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" id=\"{5C0A0D01-3E2B-4A59-9C61-7D3E1F00A00";
        string Named(int id, string list)
        {
            return "<p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"Kind " + FixtureDeck.Text(id) + "\" descr=\"A description\" title=\"A title\" hidden=\"1\">" + list + "</p:cNvPr>";
        }

        string Extensions(int id, int decorative)
        {
            return "<a:extLst>" + Creation + FixtureDeck.Text(id) + "}\"/></a:ext><a:ext uri=\"{C183D7F6-B498-43B3-948B-1728B52AA6E4}\"><adec:decorative xmlns:adec=\"http://schemas.microsoft.com/office/drawing/2017/decorative\" val=\""
                + FixtureDeck.Text(decorative) + "\"/></a:ext><a:ext uri=\"{147F2762-F138-4A5C-976F-8EAC2B608ADB}\"><a16:predDERef xmlns:a16=\"http://schemas.microsoft.com/office/drawing/2014/main\" pred=\"{5C0A0D01-3E2B-4A59-9C61-7D3E1F00A001}\"/></a:ext><a:ext"
                + Unknown + "</a:ext></a:extLst>";
        }

        const string Application = "<p:nvPr isPhoto=\"1\" userDrawn=\"1\">" + PresentationList + "</p:nvPr>";
        var shapes = new StringBuilder();
        shapes.Append("<p:sp useBgFill=\"1\"><p:nvSpPr>").Append(Named(2, Extensions(2, 1))).Append("<p:cNvSpPr txBox=\"1\"><a:spLocks").Append(Locks).Append(" noTextEdit=\"1\">").Append(DrawingList).Append("</a:spLocks>").Append(DrawingList)
            .Append("</p:cNvSpPr>").Append(Application).Append("</p:nvSpPr><p:spPr bwMode=\"auto\">").Append(FixtureDeck.Transform(2)).Append(Rectangle).Append("</p:spPr>").Append(Style)
            .Append("<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody>").Append(PresentationList).Append("</p:sp>");
        shapes.Append("<p:grpSp><p:nvGrpSpPr>").Append(Named(3, Extensions(3, 0)))
            .Append("<p:cNvGrpSpPr><a:grpSpLocks noGrp=\"1\" noUngrp=\"1\" noSelect=\"1\" noRot=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\">").Append(DrawingList).Append("</a:grpSpLocks>").Append(DrawingList).Append("</p:cNvGrpSpPr>")
            .Append(Application).Append("</p:nvGrpSpPr><p:grpSpPr>").Append(FixtureDeck.Transform(3)).Append("</p:grpSpPr>").Append(FixtureDeck.Shape(4)).Append(PresentationList).Append("</p:grpSp>");
        shapes.Append("<p:cxnSp><p:nvCxnSpPr>").Append(Named(5, Extensions(5, 0))).Append("<p:cNvCxnSpPr><a:cxnSpLocks").Append(Locks).Append('>').Append(DrawingList).Append("</a:cxnSpLocks><a:stCxn id=\"2\" idx=\"0\"/><a:endCxn id=\"4\" idx=\"2\"/>")
            .Append(DrawingList).Append("</p:cNvCxnSpPr>").Append(Application).Append("</p:nvCxnSpPr><p:spPr>").Append(FixtureDeck.Transform(5)).Append("<a:prstGeom prst=\"bentConnector3\"><a:avLst><a:gd name=\"adj1\" fmla=\"val 40000\"/></a:avLst></a:prstGeom></p:spPr>")
            .Append(Style).Append(PresentationList).Append("</p:cxnSp>");
        shapes.Append("<p:pic><p:nvPicPr>").Append(Named(6, Extensions(6, 0))).Append("<p:cNvPicPr preferRelativeResize=\"0\"><a:picLocks").Append(Locks).Append(" noCrop=\"1\">").Append(DrawingList).Append("</a:picLocks>").Append(DrawingList).Append("</p:cNvPicPr>")
            .Append(Application).Append("</p:nvPicPr><p:blipFill><a:blip r:embed=\"").Append(FixtureDeck.Picture).Append("\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr>").Append(FixtureDeck.Transform(6)).Append(Rectangle).Append("</p:spPr>")
            .Append(Style).Append(PresentationList).Append("</p:pic>");
        int id = 7;
        foreach (string mode in DrawingValues.BlackWhiteModes)
        {
            shapes.Append("<p:graphicFrame bwMode=\"").Append(mode).Append("\"><p:nvGraphicFramePr>").Append(Named(id, string.Empty))
                .Append("<p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\" noDrilldown=\"1\" noSelect=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\">").Append(DrawingList).Append("</a:graphicFrameLocks>").Append(DrawingList).Append("</p:cNvGraphicFramePr>")
                .Append(Application).Append("</p:nvGraphicFramePr>").Append(FixtureDeck.Transform(id).Replace("a:xfrm", "p:xfrm", StringComparison.Ordinal))
                .Append("<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"900000\"/></a:tblGrid><a:tr h=\"370840\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p/></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic>")
                .Append(PresentationList).Append("</p:graphicFrame>");
            id++;
            shapes.Append(FixtureDeck.Shape(id, properties: " bwMode=\"" + mode + "\""));
            id++;
            shapes.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"").Append(FixtureDeck.Text(id)).Append("\" name=\"Empty group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr bwMode=\"").Append(mode).Append("\"/></p:grpSp>");
            id++;
        }

        var deck = new FixtureDeck();
        deck.Slide(shapes.ToString());
        return deck.Build();
    }

    private static byte[] Transforms()
    {
        string Shape(int id, string transform)
        {
            return FixtureDeck.Shape(id).Replace(FixtureDeck.Transform(id), transform, StringComparison.Ordinal);
        }

        const string Offset = "<a:off x=\"-100000\" y=\"200000\"/>";
        const string Extent = "<a:ext cx=\"900000\" cy=\"600000\"/>";
        string noChildSpace = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"20\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr>" + FixtureDeck.Transform(20) + "</p:grpSpPr>" + FixtureDeck.Shape(21) + "</p:grpSp>";
        string zeroChildSpace = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"22\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm rot=\"-900000\" flipV=\"1\">" + Offset + Extent + "<a:chOff x=\"5\" y=\"-6\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>"
            + FixtureDeck.Shape(23) + "</p:grpSp>";
        var deck = new FixtureDeck();
        deck.Slide(
            Shape(2, string.Empty)
            + Shape(3, "<a:xfrm>" + Offset + "</a:xfrm>")
            + Shape(4, "<a:xfrm>" + Extent + "</a:xfrm>")
            + Shape(5, "<a:xfrm/>")
            + Shape(6, "<a:xfrm rot=\"-5400000\">" + Offset + Extent + "</a:xfrm>")
            + Shape(7, "<a:xfrm rot=\"27000000\">" + Offset + Extent + "</a:xfrm>")
            + Shape(8, "<a:xfrm flipH=\"1\" flipV=\"0\">" + Offset + Extent + "</a:xfrm>")
            + Shape(9, "<a:xfrm rot=\"2700000\" flipH=\"0\" flipV=\"1\">" + Offset + Extent + "</a:xfrm>")
            + Group(10, Group(11, Group(12, FixtureDeck.Shape(13)) + FixtureDeck.Shape(14)) + FixtureDeck.Shape(15))
            + noChildSpace + zeroChildSpace);
        return deck.Build();
    }

    private static byte[] CompatibilityMarkup()
    {
        const string ContentPart = "<p:contentPart xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" p14:bwMode=\"auto\" r:id=\"rIdInk\"><p14:nvContentPartPr><p14:cNvPr id=\"40\" name=\"Ink\"/><p14:cNvContentPartPr>"
            + "<a14:cpLocks xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\"" + Locks + "/></p14:cNvContentPartPr><p14:nvPr/></p14:nvContentPartPr><p14:xfrm><a:off x=\"100000\" y=\"100000\"/><a:ext cx=\"200000\" cy=\"200000\"/></p14:xfrm></p:contentPart>";
        const string InkPicture = "<p:pic><p:nvPicPr><p:cNvPr id=\"40\" name=\"Ink\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"100000\" y=\"100000\"/>"
            + "<a:ext cx=\"200000\" cy=\"200000\"/></a:xfrm>" + Rectangle + "</p:spPr></p:pic>";
        const string UnknownFrame = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"41\" name=\"Unknown frame\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"900000\" cy=\"900000\"/></p:xfrm><a:graphic>"
            + "<a:graphicData uri=\"urn:powersharp:test\"><x:thing xmlns:x=\"urn:powersharp:test\" a=\"1\"><x:inner>text</x:inner></x:thing></a:graphicData></a:graphic></p:graphicFrame>";
        string several = Alternate("<mc:Choice xmlns:x=\"urn:powersharp:test\" Requires=\"x\">" + FixtureDeck.Shape(42) + "</mc:Choice><mc:Choice xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" Requires=\"p14\">" + FixtureDeck.Shape(42) + "</mc:Choice>", FixtureDeck.Shape(42));
        string onlyFallback = Alternate("<mc:Choice xmlns:x=\"urn:powersharp:test\" Requires=\"x\"><x:thing/></mc:Choice>", FixtureDeck.Shape(43));
        string noFallback = Alternate("<mc:Choice xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" Requires=\"p14\">" + FixtureDeck.Shape(44) + "</mc:Choice>", null);
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(
            Alternate("<mc:Choice xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" Requires=\"p14\">" + ContentPart + "</mc:Choice>", InkPicture)
            + several + onlyFallback + noFallback + Group(45, Alternate(46, "In a group")) + "<x:shape xmlns:x=\"urn:powersharp:test\" a=\"1\"/>",
            rootAttributes: " xmlns:mc=\"" + Compatibility + "\" xmlns:x=\"urn:powersharp:test\" mc:Ignorable=\"x\"");
        deck.Attach(slide, "rIdInk", FixtureDeck.OfficeRelationship + "customXml", "/ppt/ink/ink1.xml", "application/inkml+xml", Encoding.UTF8.GetBytes(Ink));
        deck.Slide("<p:contentPart r:id=\"rIdInk\"/>").AddRelationship(FixtureDeck.OfficeRelationship + "customXml", "/ppt/ink/ink1.xml", id: "rIdInk");
        deck.Slide(UnknownFrame);
        return deck.Build();
    }

    private static byte[] Duplicates(string shapes, string timing = "")
    {
        var deck = new FixtureDeck();
        deck.Slide(shapes, timing: timing);
        return deck.Build();
    }

    private static string Alternate(int id, string name)
    {
        string shape = FixtureDeck.Shape(id).Replace("name=\"Shape " + FixtureDeck.Text(id) + "\"", "name=\"" + name + "\"", StringComparison.Ordinal);
        return Alternate("<mc:Choice xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" Requires=\"p14\">" + shape + "</mc:Choice>", shape);
    }

    private static string Alternate(string choices, string? fallback)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Compatibility + "\">" + choices + (fallback is null ? string.Empty : "<mc:Fallback>" + fallback + "</mc:Fallback>") + "</mc:AlternateContent>";
    }

    private static string Group(int id, string children)
    {
        return "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"Group " + FixtureDeck.Text(id) + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"6000000\" cy=\"6000000\"/>"
            + "<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"12000000\" cy=\"6000000\"/></a:xfrm></p:grpSpPr>" + children + "</p:grpSp>";
    }

    private static string Connector(int id, string ends)
    {
        return "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"Connector\"/><p:cNvCxnSpPr>" + ends + "</p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr>" + FixtureDeck.Transform(id)
            + "<a:prstGeom prst=\"straightConnector1\"><a:avLst/></a:prstGeom></p:spPr></p:cxnSp>";
    }

    // The Appear effect on a click, as short as the schema allows.
    private static string Appear(int shape)
    {
        string target = "<p:tgtEl><p:spTgt spid=\"" + FixtureDeck.Text(shape) + "\"/></p:tgtEl>";
        return "<p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"><p:childTnLst><p:seq concurrent=\"1\" nextAc=\"seek\"><p:cTn id=\"2\" dur=\"indefinite\" nodeType=\"mainSeq\"><p:childTnLst>"
            + "<p:par><p:cTn id=\"3\" fill=\"hold\"><p:stCondLst><p:cond delay=\"indefinite\"/></p:stCondLst><p:childTnLst><p:par><p:cTn id=\"4\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
            + "<p:par><p:cTn id=\"5\" presetID=\"1\" presetClass=\"entr\" presetSubtype=\"0\" fill=\"hold\" grpId=\"0\" nodeType=\"clickEffect\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst><p:childTnLst>"
            + "<p:set><p:cBhvr><p:cTn id=\"6\" dur=\"1\" fill=\"hold\"><p:stCondLst><p:cond delay=\"0\"/></p:stCondLst></p:cTn>" + target + "<p:attrNameLst><p:attrName>style.visibility</p:attrName></p:attrNameLst></p:cBhvr><p:to><p:strVal val=\"visible\"/></p:to></p:set>"
            + "</p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn></p:par></p:childTnLst></p:cTn><p:prevCondLst><p:cond evt=\"onPrev\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:prevCondLst>"
            + "<p:nextCondLst><p:cond evt=\"onNext\" delay=\"0\"><p:tgtEl><p:sldTgt/></p:tgtEl></p:cond></p:nextCondLst></p:seq></p:childTnLst></p:cTn></p:par></p:tnLst></p:timing>";
    }
}
