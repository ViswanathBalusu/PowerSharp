// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the object half of chapter 15 (T15.21.01, TR-MED-001) and the decks that hold what no file of the store does.</summary>
internal static class MediaObjectDecks
{
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string Ax = "http://schemas.microsoft.com/office/2006/activeX";
    private const string Ink = "http://www.w3.org/2003/InkML";
    private const string MsInk = "http://schemas.microsoft.com/ink/2010/main";
    private const string Poster = "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/><a:stretch><a:fillRect/></a:stretch>";

    private static readonly string[] s_persistence = ["persistPropertyBag", "persistStream", "persistStreamInit", "persistStorage"];

    private static readonly string[] s_effects = ["bronze", "galaxy", "gold", "lava", "ocean", "rainbowGlitter", "roseGold", "silver"];

    private static readonly string[] s_diagrams = ["orgchart", "cycle", "radial", "stacked", "venn", "bullseye"];

    private static readonly byte[] s_state = [9, 8, 7, 6];

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "objects",
        Generator = "tests/PowerSharp.Conformance/Corpora/MediaObjectDecks.cs",
        Cases =
        [
            "ole:compound-file", "ole:ooxml", "ole:package", "p:oleObj/p:link", "p:link@updateAutomatic=1", "p:oleObj@showAsIcon=1", "p:embed@followColorScheme=full", "p:embed@followColorScheme=textAndBackground", "p:embed@followColorScheme=none", "ole:vml-form",
            .. s_persistence.Select(static kind => "ax:ocx@ax:persistence=" + kind), "ax:ocxPr/ax:font", "ax:ocxPr/ax:picture", .. s_diagrams.Select(static kind => "diagram:" + kind), "pslz:sldZm", "psez:sectionZm", "psuz:summaryZm", "psuz:gridLayout", "psuz:fixedLayout",
            "ink:pen", "ink:highlighter", "ink:rectangle-tip", "ink:pressure", .. s_effects.Select(static effect => "ink:effect-" + effect), "ink:actions", "ink:recorded-times",
        ],
        Scan = Scan,
        ScanPackage = ScanPackage,
    }
        .With("objects-controls", Controls)
        .With("objects-ink", InkDeck)
        .With("objects-legacy-diagrams", LegacyDiagrams)
        .With("objects-ole", OleObjects)
        .With("objects-zooms", Zooms);

    private static void Scan(string part, XElement root, HashSet<string> tokens)
    {
        foreach (XElement group in root.Descendants().Where(static element => element.Name.LocalName == "group"))
        {
            string? kind = (string?)group.Attributes().FirstOrDefault(static attribute => attribute.Name.LocalName == "editas");
            if (kind is not null && kind != "canvas")
            {
                tokens.Add("diagram:" + kind);
            }
        }

        if (tokens.Contains("p:oleObj@progId=Package"))
        {
            tokens.Add("ole:package");
        }

        if (root.Descendants().Any(static element => element.Name.LocalName == "oleObj" && element.Attribute("spid") is not null))
        {
            tokens.Add("ole:vml-form");
        }

        if (root.Name != XName.Get("ink", Ink))
        {
            return;
        }

        XElement[] traces = [.. root.Descendants(XName.Get("trace", Ink))];
        tokens.Add(traces.Length == 0 ? "ink:actions" : "ink:pen");
        if (traces.Any(static trace => trace.Attribute("timeOffset") is not null))
        {
            tokens.Add("ink:recorded-times");
        }

        if (root.Descendants(XName.Get("channel", Ink)).Any(static channel => (string?)channel.Attribute("name") == "F"))
        {
            tokens.Add("ink:pressure");
        }

        foreach (XElement property in root.Descendants(XName.Get("brushProperty", Ink)))
        {
            string text = (string?)property.Attribute("name") + "=" + (string?)property.Attribute("value");
            string? token = text switch
            {
                "rasterOp=maskPen" => "ink:highlighter",
                "tip=rectangle" => "ink:rectangle-tip",
                _ when text.StartsWith("inkEffects=", StringComparison.Ordinal) => "ink:effect-" + s_effects.FirstOrDefault(effect => effect.Equals(text["inkEffects=".Length..], StringComparison.OrdinalIgnoreCase)),
                _ => null,
            };
            if (token is not null)
            {
                tokens.Add(token);
            }
        }
    }

    private static void ScanPackage(byte[] package, HashSet<string> tokens)
    {
        foreach ((string _, byte[] data) in PackageParts.Under(package, "ppt/embeddings/"))
        {
            if (data.AsSpan().StartsWith("PK"u8))
            {
                tokens.Add("ole:ooxml");
            }
            else if (data.AsSpan().StartsWith(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }))
            {
                tokens.Add("ole:compound-file");
            }
        }
    }

    private static string Alternate(string requires, string namespaceName, string choice, string fallback)
    {
        return "<mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Choice xmlns:" + requires + "=\"" + namespaceName + "\" Requires=\"" + requires + "\">" + choice + "</mc:Choice><mc:Fallback>" + fallback + "</mc:Fallback></mc:AlternateContent>";
    }

    private static string Frame(int id, string name, string uri, string content)
    {
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"" + name + "\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>" + FixtureDeck.Transform(id).Replace("a:xfrm", "p:xfrm", StringComparison.Ordinal)
            + "<a:graphic><a:graphicData uri=\"" + uri + "\">" + content + "</a:graphicData></a:graphic></p:graphicFrame>";
    }

    // The Office 2010 form with each color scheme, a linked object, an icon and a document; and the form that points at VML.
    private static byte[] OleObjects()
    {
        const string Uri = "http://schemas.openxmlformats.org/presentationml/2006/ole";
        (string Attributes, string Relationship, string Child)[] objects =
        [
            ("progId=\"Paint.Picture\"", "rIdCompound", "<p:embed followColorScheme=\"full\"/>"),
            ("progId=\"Excel.Sheet.12\"", "rIdWorkbook", "<p:embed followColorScheme=\"textAndBackground\"/>"),
            ("progId=\"Package\" showAsIcon=\"1\"", "rIdCompound", "<p:embed followColorScheme=\"none\"/>"),
            ("progId=\"Excel.Sheet.12\"", "rIdLinked", "<p:link updateAutomatic=\"1\"/>"),
        ];
        string shapes = string.Concat(objects.Select(static (item, i) =>
        {
            string open = "<p:oleObj name=\"Object " + FixtureDeck.Text(2 + i) + "\" r:id=\"" + item.Relationship + "\" imgW=\"900000\" imgH=\"850000\" " + item.Attributes + ">" + item.Child;
            string spid = open.Replace("<p:oleObj ", "<p:oleObj spid=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\" ", StringComparison.Ordinal);
            return Frame(2 + i, "Object " + FixtureDeck.Text(2 + i), Uri, Alternate("v", "urn:schemas-microsoft-com:vml", spid + "</p:oleObj>", open + PictureDecks.Picture(2 + i, Poster) + "</p:oleObj>"));
        }));
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">"
            + string.Concat(objects.Select(static (_, i) => "<v:shape id=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\" style=\"position:absolute;left:0;top:0;width:70pt;height:67pt\"/>")) + "</xml>";
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        deck.Attach(slide, "rIdVml", FixtureDeck.OfficeRelationship + "vmlDrawing", "/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing));
        deck.Attach(slide, "rIdCompound", FixtureDeck.OfficeRelationship + "oleObject", "/ppt/embeddings/oleObject1.bin", "application/vnd.openxmlformats-officedocument.oleObject", CompoundFileBytes.WithStream(1, 2, 3));
        deck.Attach(slide, "rIdWorkbook", FixtureDeck.OfficeRelationship + "package", "/ppt/embeddings/Microsoft_Excel_Worksheet1.xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", [.. "PK"u8, 5, 6, .. new byte[18]]);
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "oleObject", "file:///C:/Books/linked.xlsx", OpcTargetMode.External, "rIdLinked");
        return deck.Build();
    }

    // One control for each form of its state, and the font and the picture that a property bag can hold.
    private static byte[] Controls()
    {
        const string Bag = "<ax:ocxPr ax:name=\"Caption\" ax:value=\"Go\"/><ax:ocxPr ax:name=\"Font\"><ax:font ax:persistence=\"persistPropertyBag\"><ax:ocxPr ax:name=\"Name\" ax:value=\"Arial\"/></ax:font></ax:ocxPr><ax:ocxPr ax:name=\"Picture\"><ax:picture r:id=\"rIdState\"/></ax:ocxPr>";
        string controls = "<p:controls>" + string.Concat(s_persistence.Select(static (kind, i) =>
        {
            string id = FixtureDeck.Text(1 + i);
            string open = "<p:control name=\"Control" + id + "\" r:id=\"rIdControl" + id + "\" imgW=\"900000\" imgH=\"850000\">";
            return Alternate("v", "urn:schemas-microsoft-com:vml", open.Replace("<p:control ", "<p:control spid=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\" ", StringComparison.Ordinal) + "</p:control>", open + PictureDecks.Picture(2 + i, Poster) + "</p:control>");
        })) + "</p:controls>";
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(string.Empty, afterTree: controls);
        for (int i = 0; i < s_persistence.Length; i++)
        {
            string id = FixtureDeck.Text(1 + i);
            string ocx = "<ax:ocx ax:classid=\"{8BD21D40-EC42-11CE-9E0D-00AA006002F3}\" ax:persistence=\"" + s_persistence[i] + "\"" + (i == 0 ? ">" + Bag + "</ax:ocx>" : " r:id=\"rIdState\"/>");
            ocx = ocx.Replace("<ax:ocx ", "<ax:ocx xmlns:ax=\"" + Ax + "\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" ", StringComparison.Ordinal);
            string part = "/ppt/activeX/activeX" + id + ".xml";
            deck.Attach(slide, "rIdControl" + id, FixtureDeck.OfficeRelationship + "control", part, "application/vnd.ms-office.activeX+xml", Encoding.UTF8.GetBytes(ocx));
            deck.Attach(deck.Part(part), "rIdState", i == 0 ? FixtureDeck.OfficeRelationship + "image" : "http://schemas.microsoft.com/office/2006/relationships/activeXControlBinary", i == 0 ? "/ppt/media/picture1.png" : "/ppt/activeX/activeX" + id + ".bin", i == 0 ? "image/png" : "application/vnd.ms-office.activeX", i == 0 ? FixtureDeck.Png : s_state);
        }

        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\">" + string.Concat(s_persistence.Select(static (_, i) => "<v:shape id=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\" style=\"position:absolute;left:0;top:0;width:70pt;height:67pt\"/>")) + "</xml>";
        deck.Attach(slide, "rIdVml", FixtureDeck.OfficeRelationship + "vmlDrawing", "/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing));
        return deck.Build();
    }

    // The markup of ECMA-376 Part 4 for the six diagrams of Office 2003; no file of that Office is at hand.
    private static byte[] LegacyDiagrams()
    {
        string shapes = string.Concat(s_diagrams.Select(static (kind, i) => Frame(
            2 + i,
            "Diagram " + kind,
            "http://schemas.openxmlformats.org/drawingml/2006/compatibility",
            "<com:legacyDrawing xmlns:com=\"http://schemas.openxmlformats.org/drawingml/2006/compatibility\" spid=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\"/>")));
        string drawing = "<xml xmlns:v=\"urn:schemas-microsoft-com:vml\" xmlns:o=\"urn:schemas-microsoft-com:office:office\">"
            + string.Concat(s_diagrams.Select(static (kind, i) => "<v:group id=\"_x0000_s" + FixtureDeck.Text(1026 + i) + "\" editas=\"" + kind + "\" style=\"position:absolute;width:100;height:100\" coordsize=\"100,100\"><v:oval style=\"left:0;top:0;width:10;height:10\"/></v:group>")) + "</xml>";
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        deck.Attach(slide, "rIdVml", FixtureDeck.OfficeRelationship + "vmlDrawing", "/ppt/drawings/vmlDrawing1.vml", "application/vnd.openxmlformats-officedocument.vmlDrawing", Encoding.UTF8.GetBytes(drawing));
        return deck.Build();
    }

    private static byte[] Zooms()
    {
        const string Zoom = "http://schemas.microsoft.com/office/powerpoint/2016/";
        const string Main = "http://schemas.microsoft.com/office/powerpoint/2016/6/main";
        const string Section = "{00000000-0000-4000-8000-000000000011}";
        static string Properties(string prefix, int id)
        {
            return "<" + prefix + ":zmPr id=\"{00000000-0000-4000-8000-0000000000" + FixtureDeck.Text(10 + id) + "}\" returnToParent=\"0\" imageType=\"cover\" transitionDur=\"1500\" showBg=\"0\"><p166:blipFill xmlns:p166=\"" + Main + "\">" + Poster + "</p166:blipFill><p166:spPr xmlns:p166=\"" + Main + "\">"
                + FixtureDeck.Transform(id) + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p166:spPr></" + prefix + ":zmPr>";
        }

        static string Fallback(int id)
        {
            return PictureDecks.Picture(id, Poster).Replace("name=\"Picture " + FixtureDeck.Text(id) + "\"/>", "name=\"Zoom " + FixtureDeck.Text(id) + "\"><a:hlinkClick r:id=\"rIdTarget\" action=\"ppaction://hlinksldjump\"/></p:cNvPr>", StringComparison.Ordinal);
        }

        static string Summary(int id, string layout)
        {
            string content = "<psuz:summaryZm><psuz:summaryZmObj sectionId=\"" + Section + "\" title=\"One\" descr=\"The first\">" + Properties("psuz", id) + "</psuz:summaryZmObj><psuz:" + layout + "/></psuz:summaryZm>";
            string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"Zoom " + FixtureDeck.Text(id) + "\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:grpSp>";
            return Alternate("psuz", Zoom + "summaryzoom", Frame(id, "Zoom " + FixtureDeck.Text(id), Zoom + "summaryzoom", content), group);
        }

        string shapes = Alternate("pslz", Zoom + "slidezoom", Frame(2, "Zoom 2", Zoom + "slidezoom", "<pslz:sldZm><pslz:sldZmObj sldId=\"257\" cId=\"0\">" + Properties("pslz", 2) + "</pslz:sldZmObj></pslz:sldZm>"), Fallback(2))
            + Alternate("psez", Zoom + "sectionzoom", Frame(3, "Zoom 3", Zoom + "sectionzoom", "<psez:sectionZm><psez:sectionZmObj sectionId=\"" + Section + "\">" + Properties("psez", 3) + "</psez:sectionZmObj></psez:sectionZm>"), Fallback(3))
            + Summary(4, "gridLayout") + Summary(5, "fixedLayout");
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "slide", "slide2.xml", id: "rIdTarget");
        deck.Slide(FixtureDeck.Shape(2));
        const string Sections = "<p:extLst><p:ext uri=\"{521415D9-36F7-43E2-AB2F-B90AF26B5E84}\"><p14:sectionLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"><p14:section name=\"All\" id=\"" + Section + "\"><p14:sldIdLst><p14:sldId id=\"256\"/><p14:sldId id=\"257\"/></p14:sldIdLst></p14:section></p14:sectionLst></p:ext></p:extLst>";
        deck.Replace(MinimalPptx.PresentationPartName, "</p:presentation>", Sections + "</p:presentation>");
        return deck.Build();
    }

    // The InkML that Microsoft 365 writes: centimeters with 1000 units, brushes with one property each, and an ink part without traces for the actions.
    private static byte[] InkDeck()
    {
        const string Channels = "<inkml:channel name=\"X\" type=\"integer\" min=\"-2147483648\" max=\"2147483647\" units=\"cm\"/><inkml:channel name=\"Y\" type=\"integer\" min=\"-2147483648\" max=\"2147483647\" units=\"cm\"/>";
        const string Resolution = "<inkml:channelProperty channel=\"X\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/><inkml:channelProperty channel=\"Y\" name=\"resolution\" value=\"1000\" units=\"1/cm\"/>";
        static string Context(bool pressure)
        {
            return "<inkml:context xml:id=\"ctx0\"><inkml:inkSource xml:id=\"inkSrc0\"><inkml:traceFormat>" + Channels + (pressure ? "<inkml:channel name=\"F\" type=\"integer\" max=\"32767\" units=\"dev\"/>" : string.Empty) + "</inkml:traceFormat><inkml:channelProperties>" + Resolution
                + (pressure ? "<inkml:channelProperty channel=\"F\" name=\"resolution\" value=\"0\" units=\"1/dev\"/>" : string.Empty) + "</inkml:channelProperties></inkml:inkSource><inkml:timestamp xml:id=\"ts0\" timeString=\"2026-01-01T00:00:00.000\"/></inkml:context>";
        }

        static string Brush(int id, params (string Name, string Value)[] properties)
        {
            return "<inkml:brush xml:id=\"br" + FixtureDeck.Text(id) + "\"><inkml:brushProperty name=\"width\" value=\"0.05\" units=\"cm\"/><inkml:brushProperty name=\"height\" value=\"0.05\" units=\"cm\"/>"
                + string.Concat(properties.Select(static property => "<inkml:brushProperty name=\"" + property.Name + "\" value=\"" + property.Value + "\"/>")) + "</inkml:brush>";
        }

        static byte[] Part(string body)
        {
            return Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><inkml:ink xmlns:inkml=\"" + Ink + "\" xmlns:msink=\"" + MsInk + "\">" + body + "</inkml:ink>");
        }

        static string Trace(int brush, string points, string more = "")
        {
            return "<inkml:trace contextRef=\"#ctx0\" brushRef=\"#br" + FixtureDeck.Text(brush) + "\"" + more + ">" + points + "</inkml:trace>";
        }

        string effects = string.Concat(s_effects.Select(static (effect, i) => Brush(i, ("color", "#849398"), ("inkEffects", effect.ToLowerInvariant()), ("anchorX", "0"), ("anchorY", "0"), ("scaleFactor", "0.5"))));
        byte[][] parts =
        [
            Part("<inkml:definitions>" + Context(pressure: true) + Brush(0, ("color", "#E71224")) + Brush(1, ("color", "#FFFC00"), ("transparency", "127"), ("tip", "rectangle"), ("rasterOp", "maskPen"), ("ignorePressure", "1"), ("fitToCurve", "1")) + "</inkml:definitions>"
                + Trace(0, "0 0 16000, 100 50 20000, 200 100 24000", " xml:id=\"t0\" timeOffset=\"1200\" duration=\"350\"") + Trace(1, "0 200 16000, 300 200 16000")),
            Part("<inkml:definitions>" + Context(pressure: false) + effects + "</inkml:definitions>" + string.Concat(s_effects.Select(static (_, i) => Trace(i, "0 " + FixtureDeck.Text(i * 100) + ", 500 " + FixtureDeck.Text(i * 100))))),
            Part("<inkml:definitions>" + Context(pressure: false) + Brush(0, ("color", "#E71224")) + "</inkml:definitions><inkml:annotation type=\"actions\">lasso</inkml:annotation>"),
        ];
        string shapes = string.Concat(parts.Select(static (_, i) => Alternate(
            "p14",
            "http://schemas.microsoft.com/office/powerpoint/2010/main",
            "<p:contentPart p14:bwMode=\"auto\" r:id=\"rIdInk" + FixtureDeck.Text(i) + "\"><p14:nvContentPartPr><p14:cNvPr id=\"" + FixtureDeck.Text(2 + i) + "\" name=\"Ink " + FixtureDeck.Text(2 + i) + "\"/><p14:cNvContentPartPr/><p14:nvPr/></p14:nvContentPartPr>" + FixtureDeck.Transform(2 + i).Replace("a:xfrm", "p14:xfrm", StringComparison.Ordinal) + "</p:contentPart>",
            PictureDecks.Picture(2 + i, Poster).Replace("Picture ", "Ink ", StringComparison.Ordinal))));
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(shapes);
        for (int i = 0; i < parts.Length; i++)
        {
            deck.Attach(slide, "rIdInk" + FixtureDeck.Text(i), FixtureDeck.OfficeRelationship + "customXml", "/ppt/ink/ink" + FixtureDeck.Text(i + 1) + ".xml", "application/inkml+xml", parts[i]);
        }

        return deck.Build();
    }
}
