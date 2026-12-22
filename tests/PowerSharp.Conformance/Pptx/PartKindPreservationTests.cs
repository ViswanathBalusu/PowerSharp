// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Conformance.Pptx;

/// <summary>
/// The injection test of TR-PPTX-005 on the real part kinds (T21.16.05): unknown elements, attributes, extensions, alternate content and parts go into every anchor of the
/// parts of section 5.2 of chapter 21, and a save that writes every part again gives them back byte for byte. PreservationInjectionTests holds the same rule for the
/// mechanism itself, on synthetic part kinds.
/// </summary>
/// <remarks>
/// The control is the deck as the library writes it: injecting into that text and saving again leaves nothing that the writer could change for another reason. The core
/// properties are left out, because part 2 of ISO/IEC 29500 forbids markup compatibility in them.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("TR-PPTX-005")]
public sealed partial class PartKindPreservationTests
{
    private const string X = "urn:powersharp:test:x";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P = RepairDeck.P;
    private const string A = RepairDeck.A;
    private const string R = RepairDeck.R;
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string Office = "application/vnd.openxmlformats-officedocument.";
    private const string ModernComments = "ppt/comments/modernComment_101_0.xml";
    private const string P188 = "http://schemas.microsoft.com/office/powerpoint/2018/8/main";
    private const string Rel2018 = "http://schemas.microsoft.com/office/2018/10/relationships/";
    private const string ExtensionUri = "{5C0A0D01-3E2B-4A59-9C61-7D3E1F00B002}";

    private static readonly string[] s_kinds = ["element", "attribute", "extension", "alternateContent"];
    private static readonly Lazy<Dictionary<string, byte[]>> s_canonical = new(static () => Save(Deck().Build()));

    // Every part kind of section 5.2 that has XML of its own that the library reads, by the part of the deck that stands for it.
    private static readonly string[] s_modelled =
    [
        "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/slideLayouts/slideLayout1.xml", "ppt/slideMasters/slideMaster1.xml", "ppt/notesSlides/notesSlide1.xml",
        "ppt/notesMasters/notesMaster1.xml", "ppt/handoutMasters/handoutMaster1.xml", "ppt/theme/theme1.xml", "ppt/presProps.xml", "ppt/viewProps.xml",
        "ppt/tableStyles.xml", "ppt/commentAuthors.xml", "ppt/comments/comment1.xml", "ppt/tags/tag1.xml", "docProps/app.xml", "docProps/custom.xml",
        "ppt/theme/themeOverride1.xml", "ppt/authors.xml", ModernComments,
    ];

    // The schemas give these parts no extension list, or one of another namespace.
    private static readonly string[] s_withoutExtensions =
        ["ppt/tags/tag1.xml", "docProps/app.xml", "docProps/custom.xml", "ppt/theme/themeOverride1.xml", "ppt/authors.xml", ModernComments];

    // The known gaps, by the element that owns the anchor: FR-PPTX-100, 101 and 106 are not met there when a part is written again. An unedited part is copied, so its content
    // is safe. The test fails for a loss at any other element, and Gaps_AreAllReal fails for a gap that is closed and still listed.
    private static readonly Dictionary<string, string[]> s_lost = new(StringComparer.Ordinal)
    {
        // Elements that the model reads into a value, which has no node to keep an attribute.
        ["attribute"] =
        [
            "a:buChar", "a:buFont", "a:chExt", "a:chOff", "a:effectLst", "a:ext", "a:gradFill", "a:graphic", "a:gs", "a:gsLst", "a:headEnd", "a:latin", "a:lin", "a:ln", "a:lnSpc", "a:lumMod",
            "a:off", "a:outerShdw", "a:prstClr", "a:prstDash", "a:round", "a:schemeClr", "a:solidFill", "a:spcPct", "a:srgbClr", "a:stCxn", "a:t", "a:tblStyle", "a:tblStyleLst", "p:bgPr",
            "p:cSldViewPr", "p:cViewPr", "p:ext", "p:extLst", "p:handoutMasterId", "p:handoutMasterIdLst", "p:notesMasterId", "p:notesMasterIdLst", "p:notesSz", "p:penClr", "p:pos", "p:present",
            "p:sldAll", "p:sldId", "p:sldIdLst", "p:sldLayoutId", "p:sldLayoutIdLst", "p:sldMasterId", "p:sldMasterIdLst", "p:sldSz", "p:tag", "p:tagLst", "p:text", "Company", "TotalTime", "lpwstr", "property",
        ],
        ["element"] = ["a:tblStyle", "a:tblStyleLst", "p:tagLst", "Properties", "property"],
        ["extension"] = [],
        ["alternateContent"] =
        [
            "a:graphic", "a:tblStyle", "a:tblStyleLst", "a:xfrm", "p:cNvGraphicFramePr", "p:graphicFrame", "p:nvGraphicFramePr", "p:tagLst", "p:xfrm", "Properties", "property",
        ],
    };

    // Elements whose content keeps the payload and not its place among the known children.
    private static readonly string[] s_moved =
    [
        "a:accent1", "a:accent2", "a:accent3", "a:accent4", "a:accent5", "a:accent6", "a:dk1", "a:dk2", "a:folHlink", "a:graphic", "a:hlink", "a:lt1", "a:lt2", "a:p", "p:clrMapOvr", "p:cm", "p:grpSp",
        "p:slideViewPr", "p:spTree", "p188:cm",
    ];

    // Parts of section 5.2 that the library does not write from a model: the source part, its relationship, the name, the content type and the root element.
    private static readonly (string Source, string Relationship, string Name, string ContentType, string Root)[] s_opaque =
    [
        (RepairDeck.Slide1, R + "/slideUpdateInfo", "/ppt/slideUpdateInfo/slideUpdateInfo1.xml", Pml + "slideUpdateInfo+xml", "p:sldSyncPr xmlns:p=\"" + P + "\""),
        (RepairDeck.Slide1, R + "/vmlDrawing", "/ppt/drawings/vmlDrawing1.vml", Office + "vmlDrawing", "xml xmlns:v=\"urn:schemas-microsoft-com:vml\""),
        (RepairDeck.Slide1, R + "/control", "/ppt/activeX/activeX1.xml", "application/vnd.ms-office.activeX+xml", "ax:ocx xmlns:ax=\"http://schemas.microsoft.com/office/2006/activeX\""),
        (RepairDeck.Slide1, R + "/customXml", "/ppt/ink/ink1.xml", "application/inkml+xml", "inkml:ink xmlns:inkml=\"http://www.w3.org/2003/InkML\""),
        (RepairDeck.Slide1, R + "/chart", "/ppt/charts/chart1.xml", Office + "drawingml.chart+xml", "c:chartSpace xmlns:c=\"http://schemas.openxmlformats.org/drawingml/2006/chart\""),
        (RepairDeck.Slide1, R + "/diagramData", "/ppt/diagrams/data1.xml", Office + "drawingml.diagramData+xml", "dgm:dataModel xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\""),
        (RepairDeck.Slide1, X + ":relationship", "/ppt/unknown/part1.xml", "application/x-unknown+xml", "x:root"),
        (RepairDeck.Main, R + "/customXml", "/customXml/item1.xml", "application/xml", "x:root"),
        (RepairDeck.Main, R + "/printerSettings", "/ppt/printerSettings/printerSettings1.bin", Pml + "printerSettings", "x:root"),
        (RepairDeck.Main, "http://schemas.microsoft.com/office/2016/11/relationships/changesInfo", "/ppt/changesInfos/changesInfo1.xml", "application/vnd.ms-powerpoint.changesinfo+xml", "x:root"),
    ];

    public static IEnumerable<(string Part, string Kind)> Cases()
    {
        return s_modelled.SelectMany(static part => s_kinds.Select(kind => (part, kind)))
            .Where(static c => c.kind != "extension" || !s_withoutExtensions.Contains(c.part));
    }

    [TestMethod]
    [DynamicData(nameof(Cases))]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Rewrite_UnknownContentAtEveryAnchor_IsWrittenByteForByte(string part, string kind)
    {
        Outcome outcome = Rewrite(part, kind);

        // Every payload is where it was, or its place is one of the known gaps.
        string[] unexpected =
        [
            .. outcome.Lost.Where(a => !s_lost[kind].Contains(a.Owner)).Select(static a => "lost at " + a),
            .. outcome.Moved.Where(static a => !s_moved.Contains(a.Owner)).Select(static a => "moved from " + a),
        ];
        Assert.IsEmpty(unexpected, string.Join(Environment.NewLine, unexpected));

        // Its text is that of the file. The writer declares the namespace on the payload, so the declarations are left out.
        if (kind != "attribute")
        {
            string written = Declaration().Replace(outcome.Text, string.Empty);
            foreach (string n in outcome.Kept)
            {
                Assert.HasCount(2, written.Split(Payload(kind, n, part), StringSplitOptions.None), "payload " + n);
            }
        }

        // And the known content is what it was.
        Assert.AreEqual(outcome.KnownBefore, outcome.KnownAfter);
    }

    [TestMethod]
    [Timeout(120_000, CooperativeCancellation = true)]
    public void Gaps_AreAllReal()
    {
        (string Kind, Outcome Outcome)[] outcomes = [.. Cases().Select(static c => (c.Kind, Rewrite(c.Part, c.Kind)))];

        foreach (string kind in s_kinds)
        {
            CollectionAssert.AreEquivalent(
                s_lost[kind],
                outcomes.Where(o => o.Kind == kind).SelectMany(static o => o.Outcome.Lost).Select(static a => a.Owner).Distinct().ToArray(),
                kind);
        }

        CollectionAssert.AreEquivalent(s_moved, outcomes.SelectMany(static o => o.Outcome.Moved).Select(static a => a.Owner).Distinct().ToArray());
    }

    [TestMethod]
    [Timeout(60_000, CooperativeCancellation = true)]
    public void Rewrite_PartsWithoutAModel_AreCopied()
    {
        OpcBuilder builder = Deck().Build();
        var expected = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string source, string relationship, string name, string contentType, string root) in s_opaque)
        {
            string tag = root.Split(' ')[0];
            string xml = "<?xml version=\"1.0\"?><" + root + " xmlns:x=\"" + X + "\" x:n='1'><x:u n = \"2\"/><!-- c --><mc:AlternateContent xmlns:mc=\"" + Mc + "\"><mc:Fallback/></mc:AlternateContent></" + tag + ">";
            BuilderPart owner = builder.Parts.First(p => p.PartName == source);
            string target = name.StartsWith("/customXml", StringComparison.Ordinal) ? ".." + name : (source == RepairDeck.Main ? string.Empty : "../") + name["/ppt/".Length..];
            owner.AddRelationship(relationship, target, id: "rIdX" + expected.Count.ToString(CultureInfo.InvariantCulture));
            builder.AddPart(new BuilderPart(name, contentType, xml));
            expected.Add(name[1..], xml);
        }

        Dictionary<string, byte[]> parts = Save(builder);

        string[] changed = [.. expected.Where(e => !parts.TryGetValue(e.Key, out byte[]? bytes) || Encoding.UTF8.GetString(bytes) != e.Value).Select(static e => e.Key)];
        Assert.IsEmpty(changed, string.Join(' ', changed));
    }

    private static Outcome Rewrite(string part, string kind)
    {
        Dictionary<string, byte[]> canonical = s_canonical.Value;
        string injected = Inject(part, Encoding.UTF8.GetString(canonical[part]), kind, out int count);

        Dictionary<string, byte[]> parts = Save(Zip(canonical, part, Encoding.UTF8.GetBytes(injected)));

        Assert.IsTrue(parts.TryGetValue(part, out byte[]? bytes), "The part is gone: " + string.Join(' ', parts.Keys));
        string actual = Encoding.UTF8.GetString(bytes);
        XElement expectedRoot = XDocument.Parse(injected, System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
        XElement actualRoot = XDocument.Parse(actual, System.Xml.Linq.LoadOptions.PreserveWhitespace).Root!;
        Dictionary<string, Anchor> expected = Anchors(expectedRoot, kind);
        Dictionary<string, Anchor> found = Anchors(actualRoot, kind);
        Assert.HasCount(count, expected);
        Assert.IsEmpty(found.Keys.Except(expected.Keys));
        Strip(expectedRoot, kind);
        Strip(actualRoot, kind);
        return new Outcome(
            actual,
            [.. found.Keys],
            [.. expected.Where(e => !found.ContainsKey(e.Key)).Select(static e => e.Value)],
            [.. expected.Where(e => found.TryGetValue(e.Key, out Anchor? a) && a != e.Value).Select(static e => e.Value)],
            expectedRoot.ToString(System.Xml.Linq.SaveOptions.DisableFormatting),
            actualRoot.ToString(System.Xml.Linq.SaveOptions.DisableFormatting));
    }

    private static RepairDeck Deck()
    {
        const string Ns = " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";
        const string Head = "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";
        const string Ext = "<p:extLst><p:ext uri=\"{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}\"><p14:creationId xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" val=\"7\"/></p:ext></p:extLst>";
        const string Body = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Shape\" descr=\"d\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"300\" cy=\"400\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>"
            + "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"112233\"/></a:gs></a:gsLst><a:lin ang=\"0\" scaled=\"0\"/></a:gradFill>"
            + "<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"445566\"/></a:solidFill><a:prstDash val=\"dash\"/><a:round/><a:headEnd type=\"arrow\"/></a:ln>"
            + "<a:effectLst><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\"><a:prstClr val=\"black\"/></a:outerShdw></a:effectLst></p:spPr>"
            + "<p:txBody><a:bodyPr wrap=\"square\"><a:normAutofit/></a:bodyPr><a:lstStyle/><a:p><a:pPr algn=\"ctr\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:buFont typeface=\"Arial\"/><a:buChar char=\"-\"/></a:pPr>"
            + "<a:r><a:rPr lang=\"en-US\" sz=\"1800\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill><a:latin typeface=\"Arial\"/></a:rPr><a:t>text</a:t></a:r><a:br><a:rPr lang=\"en-US\"/></a:br>"
            + "<a:fld id=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3B}\" type=\"slidenum\"><a:rPr lang=\"en-US\"/><a:t>1</a:t></a:fld><a:endParaRPr lang=\"en-US\"/></a:p></p:txBody></p:sp>";
        const string More = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"9\" cy=\"9\"/></a:xfrm></p:grpSpPr>"
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"4\" name=\"Line\"/><p:cNvCxnSpPr><a:stCxn id=\"2\" idx=\"0\"/></p:cNvCxnSpPr><p:nvPr/></p:nvCxnSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></a:xfrm><a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom></p:spPr></p:cxnSp></p:grpSp>"
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"5\" name=\"Table\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"100\" cy=\"100\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\"><a:tbl><a:tblPr firstRow=\"1\"/><a:tblGrid><a:gridCol w=\"100\"/></a:tblGrid><a:tr h=\"100\"><a:tc><a:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></a:txBody><a:tcPr/></a:tc></a:tr></a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
        static string page(string root, string rest, string more = "")
        {
            return "<p:" + root + Ns + "><p:cSld name=\"n\"><p:bg><p:bgPr><a:solidFill><a:srgbClr val=\"FFFFFF\"/></a:solidFill><a:effectLst/></p:bgPr></p:bg><p:spTree>" + Head + Body + more + "</p:spTree>" + Ext + "</p:cSld>" + rest + "</p:" + root + ">";
        }

        const string Map = "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";
        const string Ovr = "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>";
        const string Level = "<a:lvl1pPr algn=\"l\"><a:defRPr sz=\"1800\"/></a:lvl1pPr>";
        return new RepairDeck()
            .With(RepairDeck.Slide1, page("sld", Ovr + "<p:transition spd=\"slow\"><p:fade/></p:transition><p:timing><p:tnLst><p:par><p:cTn id=\"1\" dur=\"indefinite\" restart=\"never\" nodeType=\"tmRoot\"/></p:par></p:tnLst></p:timing>", More))
            .With(RepairDeck.Slide2, page("sld", Ovr).Replace("</p:spTree>", "</p:spTree><p:custDataLst><p:tags r:id=\"rId2\"/></p:custDataLst>", StringComparison.Ordinal))
            .With(RepairDeck.Layout1, page("sldLayout", Ovr + "<p:hf dt=\"0\"/>"))
            .With(RepairDeck.Master1, page("sldMaster", Map + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst><p:txStyles><p:titleStyle>" + Level + "</p:titleStyle><p:bodyStyle>" + Level + "</p:bodyStyle><p:otherStyle>" + Level + "</p:otherStyle></p:txStyles>"))
            .With(RepairDeck.Notes1, page("notes", Ovr))
            .With(RepairDeck.NotesMaster1, page("notesMaster", Map + "<p:notesStyle>" + Level + "</p:notesStyle>"))
            .With(RepairDeck.HandoutMaster1, page("handoutMaster", Map))
            .With(RepairDeck.Comments1, "<p:cmLst xmlns:p=\"" + P + "\"><p:cm authorId=\"0\" dt=\"2026-01-02T03:04:05.000\" idx=\"1\"><p:pos x=\"10\" y=\"10\"/><p:text>note</p:text></p:cm></p:cmLst>")
            .With(RepairDeck.Tags1, "<p:tagLst xmlns:p=\"" + P + "\"><p:tag name=\"A\" val=\"1\"/><p:tag name=\"B\" val=\"2\"/></p:tagLst>")
            .With(RepairDeck.PresProps, "<p:presentationPr" + Ns + "><p:showPr loop=\"1\" showNarration=\"1\"><p:present/><p:sldAll/><p:penClr><a:srgbClr val=\"FF0000\"/></p:penClr></p:showPr><p:clrMru><a:srgbClr val=\"010203\"/></p:clrMru></p:presentationPr>")
            .With(RepairDeck.ViewProps, "<p:viewPr" + Ns + " lastView=\"sldThumbnailView\"><p:normalViewPr><p:restoredLeft sz=\"15620\"/><p:restoredTop sz=\"94660\"/></p:normalViewPr><p:slideViewPr><p:cSldViewPr><p:cViewPr varScale=\"1\"><p:scale><a:sx n=\"1\" d=\"2\"/><a:sy n=\"1\" d=\"2\"/></p:scale><p:origin x=\"0\" y=\"0\"/></p:cViewPr><p:guideLst><p:guide orient=\"horz\" pos=\"2160\"/></p:guideLst></p:cSldViewPr></p:slideViewPr><p:gridSpacing cx=\"76200\" cy=\"76200\"/></p:viewPr>")
            .With(RepairDeck.TableStyles, "<a:tblStyleLst xmlns:a=\"" + A + "\" def=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\"><a:tblStyle styleId=\"{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}\" styleName=\"S\"><a:wholeTbl><a:tcTxStyle b=\"on\"><a:schemeClr val=\"dk1\"/></a:tcTxStyle><a:tcStyle><a:tcBdr><a:left><a:ln w=\"12700\"><a:noFill/></a:ln></a:left></a:tcBdr><a:fill><a:solidFill><a:schemeClr val=\"accent1\"/></a:solidFill></a:fill></a:tcStyle></a:wholeTbl></a:tblStyle></a:tblStyleLst>");
    }

    private static Dictionary<string, byte[]> Save(OpcBuilder builder)
    {
        BuilderPart main = builder.Parts.First(static p => p.PartName == RepairDeck.Main);
        main.AddRelationship(R + "/commentAuthors", "commentAuthors.xml", id: "rId50");
        builder.AddPart(new BuilderPart("/ppt/commentAuthors.xml", Pml + "commentAuthors+xml", "<p:cmAuthorLst xmlns:p=\"" + P + "\"><p:cmAuthor id=\"0\" name=\"Author\" initials=\"A\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>"));
        BuilderPart slide1 = builder.Parts.First(static p => p.PartName == RepairDeck.Slide1);
        slide1.AddRelationship(R + "/themeOverride", "../theme/themeOverride1.xml", id: "rId51");
        builder.AddPart(new BuilderPart("/ppt/theme/themeOverride1.xml", Office + "themeOverride+xml", "<a:themeOverride xmlns:a=\"" + A + "\"><a:fontScheme name=\"F\"><a:majorFont><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"Arial\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme></a:themeOverride>"));
        main.AddRelationship(Rel2018 + "authors", "authors.xml", id: "rId52");
        builder.AddPart(new BuilderPart("/ppt/authors.xml", "application/vnd.ms-powerpoint.authors+xml", "<p188:authorLst xmlns:p188=\"" + P188 + "\"><p188:author id=\"{5C0A0D01-3E2B-4A59-9C61-7D3E1F00D001}\" name=\"Author\" initials=\"A\" userId=\"Author\" providerId=\"None\"/></p188:authorLst>"));
        BuilderPart slide2 = builder.Parts.First(static p => p.PartName == RepairDeck.Slide2);
        slide2.AddRelationship(Rel2018 + "comments", "../comments/modernComment_101_0.xml", id: "rId53");
        builder.AddPart(new BuilderPart("/" + ModernComments, "application/vnd.ms-powerpoint.comments+xml", "<p188:cmLst xmlns:p188=\"" + P188 + "\" xmlns:a=\"" + A + "\" xmlns:pc=\"http://schemas.microsoft.com/office/powerpoint/2013/main/command\"><p188:cm id=\"{5C0A0D01-3E2B-4A59-9C61-7D3E1F00D002}\" authorId=\"{5C0A0D01-3E2B-4A59-9C61-7D3E1F00D001}\" created=\"2026-01-02T03:04:05.000\"><pc:sldMkLst><pc:docMk/><pc:sldMk cId=\"0\" sldId=\"257\"/></pc:sldMkLst><p188:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>note</a:t></a:r></a:p></p188:txBody></p188:cm></p188:cmLst>"));
        builder.AddPackageRelationship(R + "/extended-properties", "docProps/app.xml");
        builder.AddPart(new BuilderPart("/docProps/app.xml", Office + "extended-properties+xml", "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/extended-properties\"><TotalTime>1</TotalTime><Company>C</Company></Properties>"));
        builder.AddPackageRelationship(R + "/custom-properties", "docProps/custom.xml");
        builder.AddPart(new BuilderPart("/docProps/custom.xml", Office + "custom-properties+xml", "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\"><property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"2\" name=\"n\"><vt:lpwstr>v</vt:lpwstr></property></Properties>"));
        return Save(builder.Build());
    }

    private static Dictionary<string, byte[]> Save(byte[] package)
    {
        using var output = new MemoryStream();
        using (var presentation = Presentation.Load(new MemoryStream(package, writable: false)))
        {
            presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Pptx = new PptxSaveOptions { ForceRewrite = true } });
        }

        output.Position = 0;
        using var zip = new ZipArchive(output);
        var parts = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using Stream stream = entry.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            parts.Add(entry.FullName, copy.ToArray());
        }

        return parts;
    }

    private static byte[] Zip(Dictionary<string, byte[]> parts, string replaced, byte[] content)
    {
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] bytes) in parts)
            {
                using Stream entry = zip.CreateEntry(name).Open();
                entry.Write(name == replaced ? content : bytes);
            }
        }

        return output.ToArray();
    }

    // The control has no comments and no CDATA, and its attribute values have no angle brackets, so a tag is what stands between two of them.
    private static string Inject(string part, string xml, string kind, out int count)
    {
        int injected = 0;
        string prefix = Prefix(xml);
        var result = new StringBuilder();
        var open = new Stack<string>();
        int at = 0;
        int number = 0;
        foreach (Match tag in Tag().Matches(xml))
        {
            result.Append(xml, at, tag.Index - at);
            at = tag.Index + tag.Length;
            string text = tag.Value;
            if (text[1] is '?' or '!')
            {
                result.Append(text);
                continue;
            }

            string name = tag.Groups["name"].Value;
            bool isEnd = text[1] == '/';
            bool isEmpty = text[^2] == '/';
            bool isOpaque = open.Any(static n => n.EndsWith(":ext", StringComparison.Ordinal) && n != "a:ext") || open.Contains("p:ext");
            if (!isEnd && kind == "attribute" && !isOpaque)
            {
                injected++;
                int end = isEmpty ? text.TrimEnd('>', '/', ' ').Length : text.Length - 1;
                text = text[..end] + " x:n" + "=\"" + ++number + "\"" + text[end..];
            }

            string parent = open.Count > 0 ? open.Peek() : string.Empty;
            bool isGap = open.Count > 0 && !isOpaque && !parent.EndsWith(":extLst", StringComparison.Ordinal) && !(isEnd && at - tag.Length > 0 && IsTextBefore(xml, tag.Index));
            if (isGap && kind is "element" or "alternateContent" && isGap)
            {
                injected++;
                number++;
                result.Append(Payload(kind, number.ToString(CultureInfo.InvariantCulture), part));
            }

            if (kind == "extension" && isEnd && (name.EndsWith(":extLst", StringComparison.Ordinal) || (open.Count == 1 && !xml.EndsWith("</" + prefix + ":extLst></" + name + ">", StringComparison.Ordinal))))
            {
                injected++;
                string ext = Payload(kind, (++number).ToString(CultureInfo.InvariantCulture), part);
                result.Append(name.EndsWith(":extLst", StringComparison.Ordinal) ? ext : "<" + prefix + ":extLst>" + ext + "</" + prefix + ":extLst>");
            }

            result.Append(text);
            if (isEnd)
            {
                open.Pop();
            }
            else if (!isEmpty)
            {
                open.Push(name);
            }
        }

        result.Append(xml, at, xml.Length - at);
        count = injected;
        string whole = result.ToString();
        int root = RootEnd(whole);
        string add = " xmlns:x=\"" + X + "\"" + (whole.Contains("xmlns:mc=", StringComparison.Ordinal) ? string.Empty : " xmlns:mc=\"" + Mc + "\"");
        return whole.Contains(" mc:Ignorable=\"", StringComparison.Ordinal)
            ? whole.Insert(root, add).Replace(" mc:Ignorable=\"", " mc:Ignorable=\"x ", StringComparison.Ordinal)
            : whole.Insert(root, add + " mc:Ignorable=\"x\"");
    }

    private static bool IsTextBefore(string xml, int index)
    {
        return xml[index - 1] != '>';
    }

    private static string Prefix(string xml)
    {
        return xml.Contains("<a:theme ", StringComparison.Ordinal) || xml.Contains("<a:tblStyleLst ", StringComparison.Ordinal) ? "a" : "p";
    }

    private static int RootEnd(string xml)
    {
        int start = xml.IndexOf('<', Math.Max(0, xml.IndexOf("?>", StringComparison.Ordinal)));
        int end = xml.IndexOf('>', start);
        return xml[end - 1] == '/' ? end - 1 : end;
    }

    // Where a payload stands: the element that owns it, the elements above it and, for an element, how many known elements are in front of it.
    private sealed record Anchor(string Owner, string Path, int Index);

    // What a save made of the injected part: its text, the payloads that are in it, the anchors that lost theirs or gave them another place, and the known content on both sides.
    private sealed record Outcome(string Text, string[] Kept, Anchor[] Lost, Anchor[] Moved, string KnownBefore, string KnownAfter);

    private static Dictionary<string, Anchor> Anchors(XElement root, string kind)
    {
        XNamespace x = X;
        var anchors = new Dictionary<string, Anchor>(StringComparer.Ordinal);
        if (kind == "attribute")
        {
            foreach (XElement element in root.DescendantsAndSelf().Where(e => e.Attribute(x + "n") is not null))
            {
                anchors.Add(element.Attribute(x + "n")!.Value, new Anchor(Name(element), PathOf(element), 0));
            }

            return anchors;
        }

        foreach (XElement payload in Payloads(root, kind))
        {
            XElement parent = payload.Parent!;
            string number = payload.DescendantsAndSelf(x + "u").First().Attribute("n")!.Value;
            anchors.Add(number, new Anchor(Name(parent), PathOf(parent), payload.ElementsBeforeSelf().Count(e => !IsPayload(e, kind))));
        }

        return anchors;
    }

    private static XElement[] Payloads(XElement root, string kind)
    {
        return [.. root.Descendants().Where(e => IsPayload(e, kind))];
    }

    private static bool IsPayload(XElement element, string kind)
    {
        XNamespace x = X;
        return kind switch
        {
            "element" => element.Name == x + "u",
            "alternateContent" => element.Name == XName.Get("AlternateContent", Mc),
            _ => element.Name.LocalName == "ext" && element.Attribute("uri")?.Value == ExtensionUri,
        };
    }

    private static void Strip(XElement root, string kind)
    {
        XNamespace x = X;
        foreach (XElement payload in kind == "attribute" ? [] : Payloads(root, kind))
        {
            XElement parent = payload.Parent!;
            payload.Remove();
            if (kind == "extension" && !parent.HasElements)
            {
                parent.Remove();
            }
        }

        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Attribute(x + "n")?.Remove();
            element.Attributes().Where(static a => a.IsNamespaceDeclaration || a.Name.NamespaceName == Mc).Remove();
        }
    }

    private static string Name(XElement element)
    {
        string prefix = element.Name.NamespaceName switch
        {
            P => "p:",
            A => "a:",
            P188 => "p188:",
            _ => string.Empty,
        };
        return prefix + element.Name.LocalName;
    }

    private static string PathOf(XElement element)
    {
        return string.Join('/', element.AncestorsAndSelf().Reverse().Select(static e => Name(e) + "[" + e.ElementsBeforeSelf(e.Name).Count().ToString(CultureInfo.InvariantCulture) + "]"));
    }

    private static string Payload(string kind, string number, string part)
    {
        string prefix = part is "ppt/tableStyles.xml" || part.StartsWith("ppt/theme/", StringComparison.Ordinal) ? "a" : "p";
        return kind switch
        {
            "element" => "<x:u n=\"" + number + "\">t</x:u>",
            "alternateContent" => "<mc:AlternateContent><mc:Choice Requires=\"x\"><x:u n=\"" + number + "\" /></mc:Choice></mc:AlternateContent>",
            _ => "<" + prefix + ":ext uri=\"" + ExtensionUri + "\"><x:u n=\"" + number + "\" /></" + prefix + ":ext>",
        };
    }

    [GeneratedRegex(" xmlns(:[a-z0-9]+)?=\"[^\"]*\"", RegexOptions.ExplicitCapture)]
    private static partial Regex Declaration();

    [GeneratedRegex("<[/?!]?(?<name>[^\\s/>]*)[^>]*>", RegexOptions.ExplicitCapture)]
    private static partial Regex Tag();
}