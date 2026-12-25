// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the formatting chapter (T10.22.01, TR-FMT-001) and the decks that hold what no file of the store does.</summary>
internal static class FormattingDecks
{
    private static readonly string[] s_caps = ["rnd", "sq", "flat"];
    private static readonly string[] s_compounds = ["sng", "dbl", "thickThin", "thinThick", "tri"];
    private static readonly string[] s_alignments = ["ctr", "in"];
    private static readonly string[] s_endSizes = ["sm", "med", "lg"];
    private static readonly string[] s_endSizesWithoutDefault = ["sm", "lg"];
    private static readonly string[] s_sketchTypes = ["None", "Curved", "Freehand", "Scribble"];

    private const string Red = "<a:srgbClr val=\"C00000\"/>";
    private const string Blue = "<a:schemeClr val=\"accent1\"/>";
    private const string Solid = "<a:solidFill>" + Blue + "</a:solidFill>";
    private const string Stops = "<a:gsLst><a:gs pos=\"0\">" + Red + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst>";
    private const string Gradient = "<a:gradFill rotWithShape=\"1\">" + Stops + "<a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>";
    private const string Pattern = "<a:pattFill prst=\"pct25\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr></a:pattFill>";
    private const string Blip = "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/>";
    private const string Picture = "<a:blipFill dpi=\"0\" rotWithShape=\"1\">" + Blip + "<a:srcRect/><a:stretch><a:fillRect/></a:stretch></a:blipFill>";
    private const string Front = "<a:camera prst=\"orthographicFront\"/>";
    private const string Light = "<a:lightRig rig=\"threePt\" dir=\"t\"/>";
    private const string Scene = "<a:scene3d>" + Front + Light + "</a:scene3d>";
    private const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string Office2010 = "http://schemas.microsoft.com/office/drawing/2010/main";

    private static readonly string[] s_containers = ["p:spPr", "p:grpSpPr", "p:bgPr", "a:tcPr", "a:rPr", "a:fillStyleLst", "a:bgFillStyleLst", "a:ln", "c:spPr"];

    // The transform and the geometry are of chapter 9, extension lists are named below.
    private static readonly HashSet<string> s_stops = new(["a:xfrm", "a:custGeom", "a:prstGeom", "a:extLst"], StringComparer.Ordinal);

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "formatting",
        Generator = "tests/PowerSharp.Conformance/Corpora/FormattingDecks.cs",
        SchemaCases = static () => SchemaCases.Walk(["p:spPr CT_ShapeProperties", "p:grpSpPr CT_GroupShapeProperties", "p:bg CT_Background"], s_stops).Where(static name => !IsColorName(name)),
        Cases = [.. Cases()],
    }
        .With("formatting-backgrounds", Backgrounds)
        .With("formatting-containers", Containers)
        .With("formatting-effects", Effects)
        .With("formatting-extensions", Extensions)
        .With("formatting-fills", Fills)
        .With("formatting-lines", Lines)
        .With("formatting-three-d", ThreeD);

    // The names of the preset and system colors are values of chapter 4, whose fixtures have each of them (Primitives/Fixtures/colors-tokens.xml).
    private static bool IsColorName(string name)
    {
        return name.StartsWith("a:prstClr@val=", StringComparison.Ordinal) || name.StartsWith("a:sysClr@val=", StringComparison.Ordinal);
    }

    private static IEnumerable<string> Cases()
    {
        // The same fill, line, effect and 3D elements in each container that chapter 10 names (SR-FMT-003, SR-FMT-105).
        foreach (string container in s_containers)
        {
            foreach (string fill in new[] { "a:noFill", "a:solidFill", "a:gradFill", "a:pattFill" })
            {
                yield return container + "/" + fill;
            }
        }

        foreach (string container in s_containers.Except(["a:ln"]))
        {
            yield return container + "/a:blipFill";
        }

        yield return "p:spPr/a:grpFill";
        yield return "a:tcPr/a:grpFill";
        foreach (string container in new[] { "p:spPr", "p:grpSpPr", "p:bgPr", "a:rPr", "a:effectStyle" })
        {
            yield return container + "/a:effectLst";
        }

        foreach (string container in new[] { "p:spPr", "a:rPr", "a:effectStyle", "a:cont" })
        {
            yield return container + "/a:" + (container == "a:cont" ? "cont" : "effectDag");
        }

        foreach (string container in new[] { "p:spPr", "a:bodyPr", "a:effectStyle" })
        {
            yield return container + "/a:scene3d";
            yield return container + "/a:sp3d";
        }

        yield return "p:grpSpPr/a:scene3d";
        yield return "a:bodyPr/a:flatTx@z";

        // Names that stand for different things in different parents.
        foreach (string effect in new[] { "alphaBiLevel", "alphaCeiling", "alphaFloor", "alphaInv", "alphaMod", "alphaModFix", "alphaRepl", "biLevel", "blur", "clrChange", "clrRepl", "duotone", "fillOverlay", "grayscl", "hsl", "lum", "tint" })
        {
            yield return "a:blip/a:" + effect;
        }

        foreach (string effect in new[] { "blur", "fillOverlay", "glow", "innerShdw", "outerShdw", "prstShdw", "reflection", "softEdge" })
        {
            yield return "a:effectLst/a:" + effect;
        }

        foreach (string token in new[] { "a:gradFill/a:path", "a:path/a:fillToRect", "a:cont/a:xfrm@sx", "a:cont/a:xfrm@tx", "a:camera/a:rot", "a:lightRig/a:rot", "a:extrusionClr/a:srgbClr", "a:contourClr/a:srgbClr" })
        {
            yield return token;
        }

        // Extensions (SR-FMT-033, SR-FMT-055, SR-FMT-110, SR-FMT-111).
        foreach (string token in new[] { "a14:useLocalDpi@val", "a14:imgProps", "a14:imgLayer@r:embed", "a14:imgEffect", "asvg:svgBlip@r:embed", "a14:hiddenFill", "a14:hiddenLine", "a14:hiddenEffects", "a14:hiddenScene3d", "a14:hiddenSp3d", "a14:shadowObscured@val" })
        {
            yield return token;
        }

        yield return "ask:lineSketchStyleProps@sd";
        foreach (string type in s_sketchTypes)
        {
            yield return "ask:lineSketch" + type;
        }

        foreach (string container in new[] { "p:spPr", "p:grpSpPr", "a:ln", "a:blip", "a:scene3d", "a:sp3d", "a:backdrop" })
        {
            yield return container + "/a:extLst";
        }
    }

    private static byte[] Effects()
    {
        // Without the fixtures of content that no schema allows: this corpus is also the one of the schema check.
        EffectFixture[] fixtures = [.. EffectFixtureCatalog.All.Where(IsValid)];
        var deck = new FixtureDeck();
        const int PerSlide = 80;
        foreach (EffectFixture[] some in fixtures.Chunk(PerSlide))
        {
            string shapes = string.Concat(some.Select(static (fixture, i) => FixtureDeck.Shape(i + 2, fixture.Xml)));
            OpcPart slide = deck.Slide(shapes, rootAttributes: " xmlns:a14=\"" + Office2010 + "\" xmlns:mc=\"" + EffectFixtureCatalog.Mc + "\"");
            slide.AddRelationship(FixtureDeck.OfficeRelationship + "image", "../media/effects.png", id: EffectFixtureCatalog.PngId);
            slide.AddRelationship("http://schemas.microsoft.com/office/2007/relationships/hdphoto", "../media/hdphoto1.wdp", id: EffectFixtureCatalog.HdPhotoId);
            slide.AddRelationship(FixtureDeck.OfficeRelationship + "image", EffectFixtureCatalog.LinkTarget, OpcTargetMode.External, EffectFixtureCatalog.LinkId);
        }

        return deck.Add("/ppt/media/effects.png", "image/png", FixtureDeck.Png).Add(EffectFixtureCatalog.HdPhotoPart, "image/vnd.ms-photo", [0x49, 0x49, 0xBC, 0x01, 0x08, 0, 0, 0, 1, 0, 0, 0]).Build();
    }

    private static bool IsValid(EffectFixture fixture)
    {
        if (fixture.Xml.Contains("<x:", StringComparison.Ordinal) || fixture.Xml.Contains("unknown", StringComparison.Ordinal) || fixture.Xml.Contains("artisticFuture", StringComparison.Ordinal))
        {
            return false;
        }

        var root = XElement.Parse("<r " + EffectFixtureCatalog.NamespaceDeclarations + ">" + fixture.Xml + "</r>");
        return root.Descendants().All(static element => element.Name.LocalName switch
        {
            "glow" or "innerShdw" or "outerShdw" or "prstShdw" => element.Elements().Any(static child => child.Name.LocalName.EndsWith("Clr", StringComparison.Ordinal)),
            "imgProps" or "imgEffect" => element.HasElements,
            "imgLayer" => element.HasAttributes,
            _ => true,
        });
    }

    private static byte[] Fills()
    {
        // An a:solidFill without a color is not here: the reader takes it as no fill (spec 10, open question 16).
        var fills = new List<string>
        {
            "<a:noFill/>",
            Gradient,
            "<a:gradFill flip=\"none\">" + Stops + "<a:tileRect/></a:gradFill>",
            "<a:gradFill flip=\"x\" rotWithShape=\"0\">" + Stops + "<a:path path=\"circle\"><a:fillToRect l=\"10000\" t=\"20000\" r=\"90000\" b=\"80000\"/></a:path><a:tileRect l=\"-10000\" t=\"-20000\" r=\"5000\" b=\"6000\"/></a:gradFill>",
            "<a:gradFill flip=\"y\">" + Stops + "<a:path path=\"rect\"><a:fillToRect/></a:path></a:gradFill>",
            "<a:gradFill flip=\"xy\">" + Stops + "<a:path path=\"shape\"/></a:gradFill>",
            "<a:pattFill/>",
            "<a:blipFill>" + Blip + "</a:blipFill>",
            "<a:blipFill dpi=\"150\" rotWithShape=\"0\">" + Blip + "<a:srcRect l=\"10000\" t=\"-20000\" r=\"30000\" b=\"-40000\"/><a:stretch><a:fillRect l=\"-10000\" t=\"20000\" r=\"-30000\" b=\"40000\"/></a:stretch></a:blipFill>",
            "<a:blipFill>" + Blip + "<a:stretch/></a:blipFill>",
            "<a:blipFill><a:blip r:link=\"rIdLinked\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>",
            "<a:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\" r:link=\"rIdLinked\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>",
        };
        fills.AddRange(DrawingValues.Patterns.Select(static pattern => "<a:pattFill prst=\"" + pattern + "\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr></a:pattFill>"));
        fills.AddRange(DrawingValues.Compressions.Select(static state => "<a:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\" cstate=\"" + state + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>"));
        fills.AddRange(DrawingValues.Alignments.Select(static place => "<a:blipFill>" + Blip + "<a:tile tx=\"12700\" ty=\"-12700\" sx=\"50000\" sy=\"200000\" flip=\"x\" algn=\"" + place + "\"/></a:blipFill>"));
        fills.AddRange(DrawingValues.TileFlips.Select(static flip => "<a:blipFill>" + Blip + "<a:tile flip=\"" + flip + "\"/></a:blipFill>"));
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(string.Concat(fills.Select(static (fill, i) => FixtureDeck.Shape(i + 2, fill))));
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "image", "https://example.com/linked.png", OpcTargetMode.External, "rIdLinked");
        return deck.Build();
    }

    private static byte[] Lines()
    {
        var lines = new List<string>
        {
            "<a:ln/>",
            "<a:ln w=\"0\"/>",
            "<a:ln w=\"20116800\"><a:noFill/></a:ln>",
            "<a:ln>" + Gradient + "</a:ln>",
            "<a:ln>" + Pattern + "</a:ln>",
            "<a:ln>" + Solid + "<a:custDash><a:ds d=\"300000\" sp=\"100000\"/><a:ds d=\"100000\" sp=\"50000\"/></a:custDash><a:round/></a:ln>",
            "<a:ln>" + Solid + "<a:custDash/><a:bevel/></a:ln>",
            "<a:ln>" + Solid + "<a:miter lim=\"800000\"/></a:ln>",
            "<a:ln><a:miter/><a:headEnd/><a:tailEnd/></a:ln>",
        };
        lines.AddRange(s_caps.Select(static cap => "<a:ln w=\"38100\" cap=\"" + cap + "\">" + Solid + "</a:ln>"));
        lines.AddRange(s_compounds.Select(static compound => "<a:ln w=\"76200\" cmpd=\"" + compound + "\">" + Solid + "</a:ln>"));
        lines.AddRange(s_alignments.Select(static alignment => "<a:ln w=\"76200\" algn=\"" + alignment + "\">" + Solid + "</a:ln>"));
        lines.AddRange(DrawingValues.Dashes.Select(static dash => "<a:ln>" + Solid + "<a:prstDash val=\"" + dash + "\"/></a:ln>"));
        foreach (string end in DrawingValues.LineEnds)
        {
            lines.AddRange(s_endSizes.Select(size => "<a:ln>" + Solid + "<a:headEnd type=\"" + end + "\" w=\"" + size + "\" len=\"med\"/><a:tailEnd type=\"" + end + "\" w=\"med\" len=\"" + size + "\"/></a:ln>"));
            lines.AddRange(s_endSizesWithoutDefault.Select(size => "<a:ln>" + Solid + "<a:headEnd type=\"" + end + "\" len=\"" + size + "\"/><a:tailEnd type=\"" + end + "\" w=\"" + size + "\"/></a:ln>"));
        }

        var deck = new FixtureDeck();
        deck.Slide(string.Concat(lines.Select(static (line, i) => FixtureDeck.Shape(i + 2, line, "<a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom>"))));
        return deck.Build();
    }

    private static byte[] ThreeD()
    {
        const string Turn = "<a:rot lat=\"600000\" lon=\"1200000\" rev=\"21000000\"/>";
        var formats = new List<string>
        {
            Scene + "<a:sp3d/>",
            "<a:scene3d><a:camera prst=\"perspectiveFront\" fov=\"2700000\" zoom=\"90000\">" + Turn + "</a:camera><a:lightRig rig=\"threePt\" dir=\"t\">" + Turn + "</a:lightRig>"
                + "<a:backdrop><a:anchor x=\"1\" y=\"-2\" z=\"3\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/></a:backdrop></a:scene3d>"
                + "<a:sp3d z=\"-12700\" extrusionH=\"76200\" contourW=\"12700\" prstMaterial=\"metal\"><a:bevelT/><a:bevelB w=\"38100\" h=\"25400\"/><a:extrusionClr>" + Red + "</a:extrusionClr><a:contourClr>" + Red + "</a:contourClr></a:sp3d>",
        };
        formats.AddRange(DrawingValues.Cameras.Select(static camera => "<a:scene3d><a:camera prst=\"" + camera + "\"/>" + Light + "</a:scene3d>"));
        formats.AddRange(DrawingValues.LightRigs.Select(static rig => "<a:scene3d>" + Front + "<a:lightRig rig=\"" + rig + "\" dir=\"t\"/></a:scene3d>"));
        formats.AddRange(DrawingValues.LightDirections.Select(static direction => "<a:scene3d>" + Front + "<a:lightRig rig=\"threePt\" dir=\"" + direction + "\"/></a:scene3d>"));
        formats.AddRange(DrawingValues.Materials.Select(static material => Scene + "<a:sp3d prstMaterial=\"" + material + "\"><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d>"));
        formats.AddRange(DrawingValues.Bevels.Select(static bevel => Scene + "<a:sp3d><a:bevelT w=\"63500\" h=\"25400\" prst=\"" + bevel + "\"/><a:bevelB prst=\"" + bevel + "\"/></a:sp3d>"));
        string body = "<p:txBody><a:bodyPr>" + Scene + "<a:sp3d extrusionH=\"57150\"><a:bevelT w=\"38100\" h=\"38100\"/></a:sp3d></a:bodyPr><a:lstStyle/><a:p><a:r><a:t>3D</a:t></a:r></a:p></p:txBody>";
        string flat = "<p:txBody><a:bodyPr><a:flatTx z=\"63500\"/></a:bodyPr><a:lstStyle/><a:p><a:r><a:t>Flat</a:t></a:r></a:p></p:txBody>";
        var deck = new FixtureDeck();
        deck.Slide(string.Concat(formats.Select(static (format, i) => FixtureDeck.Shape(i + 2, format))) + FixtureDeck.Shape(900, text: body) + FixtureDeck.Shape(901, text: flat));
        return deck.Build();
    }

    private static byte[] Backgrounds()
    {
        const string Properties = "<p:bgPr>" + Solid + "<a:effectLst/></p:bgPr>";
        var backgrounds = new List<string>
        {
            "<p:bg><p:bgPr shadeToTitle=\"1\">" + Gradient + "<a:effectLst/></p:bgPr></p:bg>",
            "<p:bg><p:bgPr><a:noFill/><a:effectLst/></p:bgPr></p:bg>",
            "<p:bg><p:bgPr>" + Pattern + "<a:effectLst><a:blur rad=\"12700\"/></a:effectLst></p:bgPr></p:bg>",
            "<p:bg><p:bgPr>" + Picture + "<a:effectDag type=\"tree\"><a:cont/></a:effectDag></p:bgPr></p:bg>",
        };
        backgrounds.AddRange(DrawingValues.BlackWhiteModes.Select(static mode => "<p:bg bwMode=\"" + mode + "\">" + Properties + "</p:bg>"));
        backgrounds.AddRange(EffectFixtureCatalog.ColorKinds.Select(static color => "<p:bg><p:bgRef idx=\"1001\">" + color.Xml + "</p:bgRef></p:bg>"));
        var deck = new FixtureDeck();
        foreach (string background in backgrounds)
        {
            deck.Slide(string.Empty, background);
        }

        return deck.Build();
    }

    // Each fill, and the effects and lines, in each container.
    private static byte[] Containers()
    {
        const string Table = "http://schemas.openxmlformats.org/drawingml/2006/table";
        string[] fills = ["<a:noFill/>", Solid, Gradient, Picture, Pattern, "<a:grpFill/>"];
        string cells = string.Concat(fills.Select(static fill => "<a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p/></a:txBody><a:tcPr>" + fill + "</a:tcPr></a:tc>"));
        string table = "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"Table\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"100000\" y=\"5500000\"/><a:ext cx=\"6000000\" cy=\"400000\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + Table + "\"><a:tbl><a:tblPr/><a:tblGrid>"
            + string.Concat(Enumerable.Repeat("<a:gridCol w=\"1000000\"/>", fills.Length)) + "</a:tblGrid><a:tr h=\"400000\">" + cells + "</a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        const string Glow = "<a:effectLst><a:glow rad=\"63500\">" + Red + "</a:glow></a:effectLst>";
        const string Graph = "<a:effectDag name=\"root\"><a:cont type=\"tree\" name=\"inner\"><a:cont/><a:glow rad=\"1\">" + Red + "</a:glow><a:xfrm sx=\"90000\" sy=\"80000\" kx=\"60000\" ky=\"-60000\" tx=\"12700\" ty=\"-12700\"/></a:cont></a:effectDag>";
        string runs = string.Concat(fills.Select(static fill => "<a:r><a:rPr lang=\"en-US\"><a:ln w=\"6350\">" + Solid + "</a:ln>" + fill + Glow + "</a:rPr><a:t>x</a:t></a:r>"))
            + "<a:r><a:rPr lang=\"en-US\">" + Graph + "</a:rPr><a:t>y</a:t></a:r>";
        var shapes = new StringBuilder(table);
        int id = 3;
        foreach (string fill in fills)
        {
            string child = FixtureDeck.Shape(id + 1, "<a:grpFill/>");
            shapes.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"").Append(FixtureDeck.Text(id)).Append("\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr bwMode=\"auto\">").Append(GroupTransform(id))
                .Append(fill).Append(Glow).Append(Scene).Append("</p:grpSpPr>").Append(child).Append("</p:grpSp>");
            id += 2;
        }

        shapes.Append(FixtureDeck.Shape(id, Graph, text: "<p:txBody><a:bodyPr/><a:lstStyle/><a:p>" + runs + "</a:p></p:txBody>"));
        foreach (string mode in DrawingValues.BlackWhiteModes)
        {
            id++;
            shapes.Append(FixtureDeck.Shape(id, properties: " bwMode=\"" + mode + "\""));
            id++;
            shapes.Append("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"").Append(FixtureDeck.Text(id)).Append("\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr bwMode=\"").Append(mode).Append("\">")
                .Append(GroupTransform(id)).Append("</p:grpSpPr></p:grpSp>");
        }

        shapes.Append("<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"900\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"6500000\" y=\"5500000\"/><a:ext cx=\"4000000\" cy=\"1000000\"/></p:xfrm>")
            .Append("<a:graphic><a:graphicData uri=\"" + ChartUri + "\"><c:chart xmlns:c=\"" + ChartUri + "\" r:id=\"rIdChart\"/></a:graphicData></a:graphic></p:graphicFrame>");
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes.ToString());
        deck.Attach(slide, "rIdChart", FixtureDeck.OfficeRelationship + "chart", "/ppt/charts/chart1.xml", "application/vnd.openxmlformats-officedocument.drawingml.chart+xml", Encoding.UTF8.GetBytes(Chart(fills[..3].Append(Pattern))));
        deck.Replace(MinimalPptx.ThemePartName, "<a:theme ", "<a:theme xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" ");

        // The lists of a theme hold any number of styles from three on.
        string themeFills = string.Concat(fills[..5]);
        ReplaceList(deck, "fillStyleLst", themeFills.Replace(FixtureDeck.Picture, "rIdThemePicture", StringComparison.Ordinal));
        ReplaceList(deck, "bgFillStyleLst", themeFills.Replace(FixtureDeck.Picture, "rIdThemePicture", StringComparison.Ordinal));
        ReplaceList(deck, "effectStyleLst", "<a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle>" + Glow + Scene + "<a:sp3d><a:bevelT w=\"63500\" h=\"25400\"/></a:sp3d></a:effectStyle><a:effectStyle>" + Graph + "</a:effectStyle>");
        deck.Part(MinimalPptx.ThemePartName).AddRelationship(FixtureDeck.OfficeRelationship + "image", "../media/image1.png", id: "rIdThemePicture");
        return deck.Build();
    }

    // A bar chart with one series for each fill.
    private static string Chart(IEnumerable<string> fills)
    {
        const string Points = "<c:val><c:numLit><c:formatCode>General</c:formatCode><c:ptCount val=\"1\"/><c:pt idx=\"0\"><c:v>1</c:v></c:pt></c:numLit></c:val>";
        string series = string.Concat(fills.Select(static (fill, i) => "<c:ser><c:idx val=\"" + FixtureDeck.Text(i) + "\"/><c:order val=\"" + FixtureDeck.Text(i) + "\"/><c:spPr>" + fill + "<a:ln w=\"9525\">" + Solid + "</a:ln></c:spPr><c:invertIfNegative val=\"0\"/>"
            + Points + "</c:ser>"));
        string Axis(string name, string id, string other, string place)
        {
            return "<c:" + name + "><c:axId val=\"" + id + "\"/><c:scaling><c:orientation val=\"minMax\"/></c:scaling><c:delete val=\"0\"/><c:axPos val=\"" + place + "\"/><c:crossAx val=\"" + other + "\"/></c:" + name + ">";
        }

        return "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><c:chartSpace xmlns:c=\"" + ChartUri + "\" xmlns:a=\"" + EffectFixtureCatalog.A + "\"><c:chart><c:autoTitleDeleted val=\"1\"/><c:plotArea><c:layout/>"
            + "<c:barChart><c:barDir val=\"col\"/><c:grouping val=\"clustered\"/><c:varyColors val=\"0\"/>" + series + "<c:gapWidth val=\"150\"/><c:axId val=\"111\"/><c:axId val=\"222\"/></c:barChart>"
            + Axis("catAx", "111", "222", "b") + Axis("valAx", "222", "111", "l") + "</c:plotArea><c:plotVisOnly val=\"1\"/><c:dispBlanksAs val=\"gap\"/></c:chart></c:chartSpace>";
    }

    private static byte[] Extensions()
    {
        const string Unknown = "<a:ext uri=\"{0A1B2C3D-0000-4000-8000-000000000001}\"><x:note xmlns:x=\"urn:powersharp:test\" value=\"1\"/></a:ext>";
        const string UnknownList = "<a:extLst>" + Unknown + "</a:extLst>";
        string Hidden(string uri, string name, string content, string attributes = "")
        {
            return "<a:ext uri=\"" + uri + "\"><a14:" + name + " xmlns:a14=\"" + Office2010 + "\"" + attributes + ">" + content + "</a14:" + name + "></a:ext>";
        }

        // The URI of a14:hiddenSp3d is not published, and no file of the corpus has the element: this one is a stand-in.
        string hidden = "<a:noFill/><a:ln><a:noFill/></a:ln><a:extLst>" + Hidden("{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}", "hiddenFill", Solid) + Hidden("{91240B29-F687-4F45-9708-019B960494DF}", "hiddenLine", Solid, " w=\"9525\"")
            + Hidden("{AF507438-7753-43E0-B8FC-AC1667EBCBE1}", "hiddenEffects", "<a:effectLst><a:softEdge rad=\"12700\"/></a:effectLst>") + Hidden("{C572A759-6A51-4108-AA02-DFA0A04FC94B}", "hiddenScene3d", Front + Light)
            + Hidden("{0A1B2C3D-0000-4000-8000-000000000002}", "hiddenSp3d", "<a:bevelT w=\"63500\" h=\"25400\"/>", " prstMaterial=\"metal\"") + Hidden("{53640926-AAD7-44D8-BBD7-CCE9431645EC}", "shadowObscured", string.Empty, " val=\"1\"")
            + Unknown + "</a:extLst>";
        var formats = new List<string>
        {
            hidden,
            "<a:ln w=\"12700\">" + Solid + UnknownList + "</a:ln>",
            "<a:blipFill><a:blip r:embed=\"" + FixtureDeck.Picture + "\">" + UnknownList + "</a:blip><a:stretch/></a:blipFill>",
            "<a:scene3d>" + Front + Light + "<a:backdrop><a:anchor x=\"0\" y=\"0\" z=\"0\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/>" + UnknownList + "</a:backdrop>" + UnknownList + "</a:scene3d><a:sp3d>" + UnknownList + "</a:sp3d>",
        };
        formats.AddRange(s_sketchTypes.Select(static (type, i) => "<a:ln w=\"12700\">" + Solid + "<a:extLst><a:ext uri=\"{C807C97D-BFC1-408E-A445-0C87EB9F89A2}\">"
            + "<ask:lineSketchStyleProps xmlns:ask=\"http://schemas.microsoft.com/office/drawing/2018/sketchyshapes\" sd=\"" + FixtureDeck.Text(1_219_033_472L + i) + "\"><a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/>"
            + "<a:pathLst><a:path w=\"100\" h=\"100\"><a:moveTo><a:pt x=\"0\" y=\"1\"/></a:moveTo><a:lnTo><a:pt x=\"100\" y=\"0\"/></a:lnTo></a:path></a:pathLst></a:custGeom><ask:type><ask:lineSketch" + type
            + "/></ask:type></ask:lineSketchStyleProps></a:ext></a:extLst></a:ln>"));
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"50\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr>" + GroupTransform(50) + UnknownList + "</p:grpSpPr></p:grpSp>";
        var deck = new FixtureDeck();
        deck.Slide(string.Concat(formats.Select(static (format, i) => FixtureDeck.Shape(i + 2, format))) + group);
        return deck.Build();
    }

    private static string GroupTransform(int id)
    {
        return FixtureDeck.Transform(id).Replace("</a:xfrm>", "<a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"900000\" cy=\"850000\"/></a:xfrm>", StringComparison.Ordinal);
    }

    private static void ReplaceList(FixtureDeck deck, string name, string content)
    {
        string xml = deck.Part(MinimalPptx.ThemePartName).Xml!;
        int start = xml.IndexOf("<a:" + name + ">", StringComparison.Ordinal);
        int end = xml.IndexOf("</a:" + name + ">", StringComparison.Ordinal);
        deck.Replace(MinimalPptx.ThemePartName, xml[start..end], "<a:" + name + ">" + content);
    }
}
