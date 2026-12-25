// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Themes;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// The relationships of the elements that fills, lines, effects, 3D and backgrounds keep as raw XML (T10.26.03, SR-FMT-038, SR-IMG-017): in the part that is written they lead to what they led to in the part that
/// was read. Slide 2 has relationships of its own under the identifiers of slide 1, so an identifier that is copied leads to the wrong target.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-FMT-038")]
[Requirement("SR-IMG-017")]
public sealed class KeptRelationshipTests
{
    private const string P = RepairDeck.P;
    private const string A = RepairDeck.A;
    private const string R = RepairDeck.R;
    private const string ImageType = R + "/image";
    private const string HdPhotoType = "http://schemas.microsoft.com/office/2007/relationships/hdphoto";

    // An image, an internal relationship that is no image, a hyperlink and a linked image.
    private const string Kept = "<x:kept r:embed=\"rId10\" r:id=\"rId12\"><x:inner r:id=\"rId13\" r:link=\"rId16\"/></x:kept>";
    private const string Ext = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\">" + Kept + "</a:ext>";
    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";
    private const string Stretch = "<a:stretch><a:fillRect/></a:stretch>";
    private const string Sketch = "<a:ext uri=\"{C807C97D-BFC1-408E-A445-0C87EB9F89A2}\"><ask:lineSketchStyleProps xmlns:ask=\"http://schemas.microsoft.com/office/drawing/2018/sketchyshapes\" sd=\"7\">"
        + "<ask:type><ask:lineSketchScribble/></ask:type><a:extLst>" + Ext + "</a:extLst></ask:lineSketchStyleProps></a:ext>";

    private static readonly Dictionary<string, string> s_properties = new(StringComparer.Ordinal)
    {
        ["solid fill"] = "<a:solidFill>" + Red + Kept + "</a:solidFill>",
        ["gradient fill"] = "<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Red + Kept + "</a:gs><a:gs pos=\"100000\">" + Blue + "</a:gs></a:gsLst><a:lin ang=\"0\">" + Kept + "</a:lin></a:gradFill>",
        ["pattern fill"] = "<a:pattFill prst=\"pct5\"><a:fgClr>" + Red + "</a:fgClr><a:bgClr>" + Blue + "</a:bgClr>" + Kept + "</a:pattFill>",
        ["picture fill"] = "<a:blipFill><a:blip r:embed=\"rId11\"/><a:stretch><a:fillRect/>" + Kept + "</a:stretch>" + Kept + "</a:blipFill>",
        ["blip"] = "<a:blipFill><a:blip r:embed=\"rId11\">" + Kept + "<a:extLst>" + Ext + "</a:extLst></a:blip>" + Stretch + "</a:blipFill>",
        ["blip effect"] = "<a:blipFill><a:blip r:embed=\"rId11\"><a:duotone>" + Red + Blue + Kept + "</a:duotone><a:fillOverlay blend=\"mult\"><a:solidFill>" + Red + Kept + "</a:solidFill></a:fillOverlay></a:blip>" + Stretch + "</a:blipFill>",
        ["blip container"] = "<a:blipFill><a:blip r:embed=\"rId11\"><a:alphaMod><a:cont>" + Kept + "</a:cont></a:alphaMod></a:blip>" + Stretch + "</a:blipFill>",
        ["two image layers"] = "<a:blipFill><a:blip r:embed=\"rId11\"><a:extLst><a:ext uri=\"{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}\"><a14:imgProps><a14:imgLayer r:embed=\"rId14\"><a14:imgEffect>"
            + "<a14:saturation sat=\"0\"/></a14:imgEffect></a14:imgLayer><a14:imgLayer r:embed=\"rId15\"/></a14:imgProps></a:ext></a:extLst></a:blip>" + Stretch + "</a:blipFill>",
        ["line"] = "<a:ln w=\"9525\"><a:solidFill>" + Red + Kept + "</a:solidFill><a:prstDash val=\"dash\">" + Kept + "</a:prstDash><a:round>" + Kept + "</a:round><a:headEnd type=\"oval\">" + Kept + "</a:headEnd>" + Kept
            + "<a:extLst>" + Ext + "</a:extLst></a:ln>",
        ["line sketch"] = "<a:ln w=\"9525\"><a:extLst>" + Sketch + "</a:extLst></a:ln>",
        ["effect list"] = "<a:effectLst><a:fillOverlay blend=\"over\"><a:solidFill>" + Red + Kept + "</a:solidFill></a:fillOverlay><a:glow rad=\"9\">" + Red + Kept + "</a:glow>" + Kept + "</a:effectLst>",
        ["effect graph"] = "<a:effectDag><a:fill><a:blipFill><a:blip r:embed=\"rId11\"/>" + Stretch + "</a:blipFill></a:fill>" + Kept + "</a:effectDag>",
        ["scene"] = "<a:scene3d><a:camera prst=\"orthographicFront\">" + Kept + "</a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/>" + Kept + "</a:scene3d>",
        ["3D format"] = "<a:sp3d><a:bevelT w=\"9\">" + Kept + "</a:bevelT>" + Kept + "</a:sp3d>",
    };

    private static readonly string s_border = "<a:solidFill>" + Red + Kept + "</a:solidFill><a:prstDash val=\"dash\">" + Kept + "</a:prstDash><a:round>" + Kept + "</a:round>" + Kept;

    private static string CellTable => "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"2\" name=\"T\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr/><a:tblGrid><a:gridCol w=\"9\"/></a:tblGrid><a:tr h=\"9\"><a:tc><a:txBody><a:bodyPr/><a:p/></a:txBody><a:tcPr>"
        + "<a:lnL w=\"9525\">" + s_border + "</a:lnL><a:lnBlToTr w=\"9525\">" + s_border + "</a:lnBlToTr><a:cell3D><a:bevel w=\"9\">" + Kept + "</a:bevel><a:lightRig rig=\"threePt\" dir=\"t\">" + Kept + "</a:lightRig></a:cell3D>"
        + s_properties["solid fill"] + "</a:tcPr></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";

    public static IEnumerable<object[]> Properties => s_properties.Keys.Select(static name => new object[] { name });

    [TestMethod]
    [DynamicData(nameof(Properties))]
    public void KeptElements_OfAShape_LeadToTheSameTargets_AfterAnEdit_AClone_AndAMove(string name)
    {
        using Presentation deck = Load(Shape(s_properties[name]), string.Empty);
        (XElement source, RelationshipCollection read) = PropertiesOf(deck.Slides[0]);
        Shape original = deck.Slides[0].Shapes.Shapes[0];
        original.Name = "Edited";
        _ = deck.Slides[1].Shapes.Shapes.InsertClone(0, original);

        using (Presentation saved = SaveAndLoad(deck))
        {
            foreach (Slide page in new[] { saved.Slides[0], saved.Slides[1] })
            {
                (XElement written, RelationshipCollection relationships) = PropertiesOf(page);
                AssertSame(source, read, written, relationships);
            }
        }

        deck.Slides[1].Shapes.Shapes.Clear();
        original.MoveTo(deck.Slides[1].Shapes.Shapes, 0);
        using (Presentation saved = SaveAndLoad(deck))
        {
            (XElement written, RelationshipCollection relationships) = PropertiesOf(saved.Slides[1]);
            AssertSame(source, read, written, relationships);
        }
    }

    [TestMethod]
    [DataRow("<p:bgPr shadeToTitle=\"0\"><a:solidFill>" + Red + Kept + "</a:solidFill><a:effectLst/><p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\">" + Kept + "</p:ext></p:extLst></p:bgPr>")]
    [DataRow("<p:bgRef idx=\"1001\">" + Red + Kept + "</p:bgRef>")]
    public void KeptElements_OfABackground_LeadToTheSameTargets_InAnotherPart(string content)
    {
        using Presentation deck = Load(string.Empty, "<p:bg>" + content + "</p:bg>");
        Slide slide = deck.Slides[0];
        XElement source = PageRoundTrip.ReadSource(slide).Descendants(XName.Get("bg", P)).Single();
        RelationshipCollection read = RelationshipsOf(slide);
        var relationships = new RelationshipCollection(PartName.Parse(RepairDeck.Slide2));
        _ = relationships.Add(ImageType, "../media/other.png", TargetMode.Internal, "rId10");
        var host = new RelationshipBlipWriteHost(relationships, static image => PartName.Parse(image.PartName!));

        using var stream = new MemoryStream();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        CommonSlideDataMapper.Write(slide, PageSchema.Slide, static _ => { }, stream, scope, RepairDeck.Slide2, new PageWriteOptions { BlipHost = host });

        XElement written = XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray()).TrimStart('\uFEFF')).Descendants(XName.Get("bg", P)).Single();
        foreach (XElement element in source.Descendants().Concat(written.Descendants()))
        {
            // A new part does not have the internal relationship, which only a clone or a moved shape brings along.
            element.Attributes(XName.Get("id", R)).Where(attribute => element.Name.LocalName == "kept").Remove();
        }

        AssertSame(source, read, written, relationships);
    }

    [TestMethod]
    [Requirement("FR-IMG-047")]
    [Requirement("FR-IMG-049")]
    public void TheImages_OfKeptElements_AreUsed_AndReplaced()
    {
        using Presentation deck = Load(Shape(s_properties["line"]), "<p:bg><p:bgRef idx=\"1001\">" + Red + Kept + "</p:bgRef></p:bg>");
        Slide slide = deck.Slides[0];
        PresentationImage image = deck.Images.Single(static image => image.Usages.Any(static usage => usage.Kind == ImageUsageKind.Preserved));
        CollectionAssert.AreEquivalent(new List<ModelNode> { slide.Background, slide.Shapes.Shapes[0] }, image.Usages.Select(static usage => usage.Node).ToList());

        PresentationImage replacement = deck.Images.Add(Png(9));
        deck.Images.ReplaceEverywhere(image, replacement);

        using Presentation saved = SaveAndLoad(deck);
        XElement[] kept = [.. PropertiesOf(saved.Slides[0]).Properties.Descendants(XName.Get("kept", "urn:test:x"))];
        Assert.HasCount(6, kept);
        foreach (XElement element in kept)
        {
            string id = (string)element.Attribute(XName.Get("embed", R))!;
            using Stream content = saved.SourcePackage!.Pages[saved.Slides[0]].Part.Outgoing.Single(edge => edge.Relationship.Id == id).Target!.Part.OpenRead();
            byte[] bytes = new byte[Png(9).Length];
            content.ReadExactly(bytes);
            CollectionAssert.AreEqual(Png(9), bytes);
        }
    }

    [TestMethod]
    public void AnElement_ThatIsNotWritten_AddsNoRelationship()
    {
        using Presentation deck = Load(Shape(s_properties["solid fill"]), string.Empty);
        var clone = (AutoShape)deck.Slides[1].Shapes.Shapes.InsertClone(0, deck.Slides[0].Shapes.Shapes[0]);
        clone.Format.Fill = Fill.None;

        using Presentation saved = SaveAndLoad(deck);

        Assert.IsFalse(PageRoundTrip.ReadSource(saved.Slides[1]).Descendants(XName.Get("kept", "urn:test:x")).Any());
        Assert.IsFalse(RelationshipsOf(saved.Slides[1]).GetByType(R + "/customXml").Any());
    }

    [TestMethod]
    public void KeptElements_OfATableCell_LeadToTheSameTargets_AfterAnEdit_AndAClone()
    {
        using Presentation deck = Load(CellTable, string.Empty);
        XElement source = CellOf(deck.Slides[0]);
        RelationshipCollection read = RelationshipsOf(deck.Slides[0]);
        Shape original = deck.Slides[0].Shapes.Shapes[0];
        original.Name = "Edited";
        _ = deck.Slides[1].Shapes.Shapes.InsertClone(0, original);

        using Presentation saved = SaveAndLoad(deck);

        AssertSame(source, read, CellOf(saved.Slides[0]), RelationshipsOf(saved.Slides[0]));
        AssertSame(source, read, CellOf(saved.Slides[1]), RelationshipsOf(saved.Slides[1]));
    }

    [TestMethod]
    [Requirement("FR-IMG-047")]
    public void TheImages_OfKeptElements_OfATableCell_AreUsed()
    {
        using Presentation deck = Load(CellTable, string.Empty);
        XElement source = CellOf(deck.Slides[0]);
        RelationshipCollection read = RelationshipsOf(deck.Slides[0]);
        PresentationImage image = deck.Images.Single(static image => image.Usages.Any(static usage => usage.Kind == ImageUsageKind.Preserved));
        _ = deck.Slides[1].Shapes.Shapes.InsertClone(0, deck.Slides[0].Shapes.Shapes[0]);
        deck.Slides[0].Shapes.Shapes.Clear();

        Assert.IsFalse(deck.Images.Remove(image), "The clone still uses the image.");
        using (Presentation saved = SaveAndLoad(deck))
        {
            AssertSame(source, read, CellOf(saved.Slides[1]), RelationshipsOf(saved.Slides[1]));
        }

        deck.Slides[1].Shapes.Shapes.Clear();
        Assert.IsTrue(deck.Images.Remove(image));
    }

    [TestMethod]
    public void KeptElements_OfTheStylesOfATheme_LeadToTheSameTargets_AfterAnEdit()
    {
        using Presentation deck = LoadThemes();
        (XElement source, RelationshipCollection read) = ThemeOf(deck, 0);
        FormatScheme formats = deck.Masters[0].Theme.Formats;
        formats.SetLineStyle(0, formats.LineStyles[0] with { Width = new Length(12_700) });
        EffectStyle effects = formats.EffectStyles[0];
        formats.SetEffectStyle(0, effects with { Effects = ((EffectList)effects.Effects!) with { Glow = null } });

        using Presentation saved = SaveAndLoad(deck);

        (XElement written, RelationshipCollection relationships) = ThemeOf(saved, 0);
        XElement line = First(source, "lnStyleLst");
        line.SetAttributeValue("w", "12700");
        AssertSame(line, read, First(written, "lnStyleLst"), relationships);
        First(source, "effectStyleLst").Descendants(XName.Get("glow", A)).Remove();
        AssertSame(First(source, "effectStyleLst"), read, First(written, "effectStyleLst"), relationships);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "read before it joins the theme")]
    [DataRow(false, DisplayName = "not read")]
    [Requirement("FR-THM-080")]
    public void TheRelationships_OfAnObjectDefault_LeadToTheSameTargets_InAThemeWithOtherRelationships(bool isRead)
    {
        using Presentation deck = LoadThemes();
        (XElement source, RelationshipCollection read) = ThemeOf(deck, 0);
        PowerSharp.Themes.ShapeDefaults copy = deck.Masters[0].Theme.ObjectDefaults.Shape!.Clone();
        if (isRead)
        {
            Assert.IsNotNull(copy.Format.Line);
        }

        deck.Masters[1].Theme.ObjectDefaults.Shape = copy;

        using Presentation saved = SaveAndLoad(deck);

        (XElement written, RelationshipCollection relationships) = ThemeOf(saved, 1);
        AssertSame(First(source, "spDef"), read, First(written, "spDef"), relationships);
        AssertSame(ThemeOf(deck, 1).Theme.Descendants(XName.Get("lnDef", A)).Single(), ThemeOf(deck, 1).Relationships, written.Descendants(XName.Get("lnDef", A)).Single(), relationships);
    }

    private static XElement CellOf(SlideBase page)
    {
        return PageRoundTrip.ReadSource(page).Descendants(XName.Get("tcPr", A)).Single();
    }

    // The first entry of a list, or the shape properties of an object default.
    private static XElement First(XElement theme, string list)
    {
        return theme.Descendants(XName.Get(list, A)).Single().Elements().First();
    }

    private static (XElement Theme, RelationshipCollection Relationships) ThemeOf(Presentation deck, int master)
    {
        PartGraphNode node = deck.SourcePackage!.Pages[deck.Masters[master]].Part.Outgoing.Single(static edge => edge.Relationship.Type.EndsWith("/theme", StringComparison.Ordinal)).Target!;
        using Stream content = node.Part.OpenRead();
        return (XElement.Load(content), node.Part.Relationships);
    }

    // Two themes that have relationships of their own under the same identifiers.
    private static Presentation LoadThemes()
    {
        const string KeptImage = "<x:kept r:embed=\"rId10\"><x:inner r:link=\"rId16\"/></x:kept>";
        const string Line = "<a:ln w=\"9525\"><a:solidFill>" + Red + KeptImage + "</a:solidFill><a:round>" + KeptImage + "</a:round></a:ln>";
        const string ThreeD = "<a:scene3d><a:camera prst=\"orthographicFront\">" + KeptImage + "</a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/></a:scene3d><a:sp3d><a:bevelT w=\"9\">" + KeptImage + "</a:bevelT></a:sp3d>";
        const string Rest = "</a:fillStyleLst><a:lnStyleLst>" + Line + "<a:ln/><a:ln/></a:lnStyleLst><a:effectStyleLst><a:effectStyle><a:effectLst><a:glow rad=\"9\">" + Red + "</a:glow></a:effectLst>" + ThreeD
            + "</a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst><a:bgFillStyleLst><a:noFill/><a:noFill/><a:noFill/></a:bgFillStyleLst>"
            + "</a:fmtScheme></a:themeElements><a:objectDefaults>";
        const string Start = "<a:theme xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"urn:test:x\" name=\"T\"><a:themeElements><a:fmtScheme name=\"S\"><a:fillStyleLst><a:noFill/><a:noFill/><a:noFill/>" + Rest;
        const string Properties = "<a:spPr><a:blipFill><a:blip r:embed=\"rId10\"/>" + Stretch + "</a:blipFill>" + Line + ThreeD + "</a:spPr><a:bodyPr/><a:lstStyle/>";
        const string End = "</a:objectDefaults></a:theme>";
        OpcBuilder builder = new RepairDeck()
            .With(RepairDeck.Theme1, Start + "<a:spDef>" + Properties + "</a:spDef>" + End)
            .With(RepairDeck.Theme2, Start + "<a:lnDef>" + Properties + "</a:lnDef>" + End)
            .Build();
        foreach ((string part, string number) in new[] { (RepairDeck.Theme1, "1"), (RepairDeck.Theme2, "2") })
        {
            BuilderPart theme = builder.Parts.Single(candidate => candidate.PartName == part);
            _ = theme.AddRelationship(ImageType, "../media/image" + number + ".png", id: "rId10");
            _ = theme.AddRelationship(ImageType, "https://example.com/linked" + number + ".png", OpcTargetMode.External, "rId16");
        }

        _ = builder.AddPart("/ppt/media/image1.png", "image/png", Png(1));
        _ = builder.AddPart("/ppt/media/image2.png", "image/png", Png(2));
        return PageRoundTrip.Load(builder.Build());
    }

    private static string Shape(string properties)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>"
            + properties + "</p:spPr></p:sp>";
    }

    private static Presentation Load(string shapes, string background)
    {
        const string Start = "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\" xmlns:x=\"urn:test:x\"><p:cSld>";
        const string Root = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
        OpcBuilder builder = new RepairDeck()
            .With(RepairDeck.Slide1, Start + background + "<p:spTree>" + Root + shapes + "</p:spTree></p:cSld></p:sld>")
            .With(RepairDeck.Slide2, Start + "<p:spTree>" + Root + "</p:spTree></p:cSld></p:sld>")
            .Build();
        BuilderPart first = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide1);
        _ = first.AddRelationship(ImageType, "../media/image1.png", id: "rId10");
        _ = first.AddRelationship(ImageType, "../media/image2.png", id: "rId11");
        _ = first.AddRelationship(R + "/customXml", "../data/data1.xml", id: "rId12");
        _ = first.AddRelationship(R + "/hyperlink", "https://example.com/one", OpcTargetMode.External, "rId13");
        _ = first.AddRelationship(HdPhotoType, "../media/hdphoto1.wdp", id: "rId14");
        _ = first.AddRelationship(HdPhotoType, "../media/hdphoto2.wdp", id: "rId15");
        _ = first.AddRelationship(ImageType, "https://example.com/linked.png", OpcTargetMode.External, "rId16");
        BuilderPart second = builder.Parts.Single(static part => part.PartName == RepairDeck.Slide2);
        for (int i = 10; i <= 16; i++)
        {
            _ = second.AddRelationship(R + "/hyperlink", "https://example.com/two" + i.ToString(CultureInfo.InvariantCulture), OpcTargetMode.External, "rId" + i.ToString(CultureInfo.InvariantCulture));
        }

        _ = builder.AddPart("/ppt/media/image1.png", "image/png", Png(1));
        _ = builder.AddPart("/ppt/media/image2.png", "image/png", Png(2));
        _ = builder.AddPart("/ppt/media/hdphoto1.wdp", "image/vnd.ms-photo", Png(3));
        _ = builder.AddPart("/ppt/media/hdphoto2.wdp", "image/vnd.ms-photo", Png(4));
        _ = builder.AddPart("/ppt/data/data1.xml", "application/xml", "<data/>");
        return PageRoundTrip.Load(builder.Build());
    }

    private static Presentation SaveAndLoad(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return PageRoundTrip.Load(output.ToArray());
    }

    private static RelationshipCollection RelationshipsOf(SlideBase page)
    {
        return page.Presentation!.SourcePackage!.Pages[page].Part.Part.Relationships;
    }

    private static (XElement Properties, RelationshipCollection Relationships) PropertiesOf(SlideBase page)
    {
        return (PageRoundTrip.ReadSource(page).Descendants(XName.Get("spTree", P)).Single().Descendants(XName.Get("spPr", P)).Single(), RelationshipsOf(page));
    }

    private static void AssertSame(XElement expected, RelationshipCollection expectedRelationships, XElement actual, RelationshipCollection actualRelationships)
    {
        IReadOnlyList<string> differences = PageRoundTrip.Compare(expected, expectedRelationships, actual, actualRelationships);
        Assert.IsEmpty(differences, string.Join("\n", differences));
    }

    // The signature and header of a PNG of one row, told apart by its width.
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
