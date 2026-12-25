// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Fuzz.Mutators;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The seed packages of the PPTX reader target (T21.18.01): small, conforming presentations that the reader loads without a repair, each below the length that the
/// engine keeps. They are built here from the parts of ECMA-376 part 1 (a presentation, a master, a layout and a slide with their relationships), not read from
/// a file, so they are the same on every platform; the parts are compressed with Deflate to leave room for the mutations that add content.
/// </summary>
internal static class PptxSeedPackages
{
    private const string Namespaces = " xmlns:a=\"" + PptxCatalog.A + "\" xmlns:r=\"" + PptxCatalog.R + "\" xmlns:p=\"" + PptxCatalog.P + "\"";
    private const string NamespacesAp = " xmlns:a=\"" + PptxCatalog.A + "\" xmlns:p=\"" + PptxCatalog.P + "\"";
    private const string NamespacesRp = " xmlns:r=\"" + PptxCatalog.R + "\" xmlns:p=\"" + PptxCatalog.P + "\"";
    private const string NamespacesP = " xmlns:p=\"" + PptxCatalog.P + "\"";
    private const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
    private const string PackageRelationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_templates = new(Create);
    private static readonly Lazy<ReadOnlyMemory<byte>> s_twoSlides = new(CreateTwoSlides);

    /// <summary>Gets the seed packages: a presentation of one slide, one with markup compatibility blocks and a hyperlink, one with notes and comments, and the Strict form of the first.</summary>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Templates => s_templates.Value;

    /// <summary>Gets a presentation of two slides with notes, the least that a load with several threads parses ahead (<see cref="PowerSharp.Formats.Pptx.ParallelSlideParser"/>).</summary>
    public static ReadOnlyMemory<byte> TwoSlides => s_twoSlides.Value;

    /// <summary>Gets the tokens of a PPTX package that the text mutators of the engine insert: part names, content types, relationship types and the MCE directives.</summary>
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "[Content_Types].xml", "_rels/.rels", "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/slideLayouts/slideLayout1.xml", "ppt/slideMasters/slideMaster1.xml",
        "ppt/_rels/presentation.xml.rels", "ppt/slides/_rels/slide1.xml.rels", "ppt/notesSlides/notesSlide1.xml", "docProps/core.xml", "../", "/ppt/",
        Pml + "slide+xml", PptxCatalog.OfficeRelationships + "slide", PptxCatalog.OfficeRelationships + "slideLayout", PptxCatalog.OfficeRelationships + "hyperlink",
        "mc:AlternateContent", "mc:Choice Requires=\"", "mc:Fallback", "mc:Ignorable=\"", "mc:MustUnderstand=\"", "xmlns:mc=\"" + PptxCatalog.Mce + "\"", "TargetMode=\"External\"",
    ];

    /// <summary>Creates a presentation of one slide with a master and a layout.</summary>
    /// <param name="shapes">The markup of the shapes, with the prefixes <c>a</c> and <c>p</c>.</param>
    /// <param name="background">The markup of the background of the slide, or nothing.</param>
    public static byte[] WithShapes(string shapes, string background = "")
    {
        return Package(blocks: false, extras: false, shapes, background);
    }

    private static List<ReadOnlyMemory<byte>> Create()
    {
        List<ReadOnlyMemory<byte>> seeds = [Package(blocks: false, extras: false), Package(blocks: true, extras: false), Package(blocks: false, extras: true), Strict(Package(blocks: false, extras: false))];
        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            if (seed.Length > ZipFuzz.SeedLimit)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A PPTX seed has {seed.Length} bytes, more than the {ZipFuzz.SeedLimit} that the engine keeps (sizes: {string.Join(", ", seeds.Select(static s => s.Length))})."));
            }
        }

        return seeds;
    }

    private static ReadOnlyMemory<byte> CreateTwoSlides()
    {
        List<(string Name, string Text)> parts = [];
        var overrides = new StringBuilder("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"" + Pml + "presentation.main+xml\"/>");
        var ids = new StringBuilder();
        List<(string Id, string Type, string Target, bool External)> relationships = [];
        for (int i = 1; i <= 2; i++)
        {
            string n = i.ToString(CultureInfo.InvariantCulture);
            _ = overrides.Append("<Override PartName=\"/ppt/slides/slide" + n + ".xml\" ContentType=\"" + Pml + "slide+xml\"/><Override PartName=\"/ppt/notesSlides/notesSlide" + n + ".xml\" ContentType=\"" + Pml + "notesSlide+xml\"/>");
            _ = ids.Append(CultureInfo.InvariantCulture, $"<p:sldId id=\"{255 + i}\"").Append(" r:id=\"rId" + n + "\"/>");
            relationships.Add(("rId" + n, "slide", "slides/slide" + n + ".xml", false));
            parts.Add(("ppt/slides/slide" + n + ".xml", "<p:sld" + NamespacesAp + "><p:cSld>" + Tree(Shape(2, "Title", "ctrTitle", "Slide " + n)) + "</p:cSld></p:sld>"));
            parts.Add(("ppt/slides/_rels/slide" + n + ".xml.rels", Rels(("rId1", "notesSlide", "../notesSlides/notesSlide" + n + ".xml", false))));
            parts.Add(("ppt/notesSlides/notesSlide" + n + ".xml", "<p:notes" + NamespacesAp + "><p:cSld>" + Tree(Shape(2, "Notes", "body", "Note " + n)) + "</p:cSld></p:notes>"));
            parts.Add(("ppt/notesSlides/_rels/notesSlide" + n + ".xml.rels", Rels(("rId1", "slide", "../slides/slide" + n + ".xml", false))));
        }

        string types = "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" + overrides + "</Types>";
        parts.InsertRange(0,
        [
            ("[Content_Types].xml", types),
            ("_rels/.rels", Rels(("rId1", "officeDocument", "ppt/presentation.xml", false))),
            ("ppt/presentation.xml", "<p:presentation" + NamespacesRp + "><p:sldIdLst>" + ids + "</p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"6858000\"/></p:presentation>"),
            ("ppt/_rels/presentation.xml.rels", Rels([.. relationships])),
        ]);
        return ZipFuzz.Archive([.. parts.Select(static part => ZipFuzz.Deflated(part.Name, part.Text))]);
    }

    private static byte[] Package(bool blocks, bool extras, string? shapes = null, string background = "")
    {
        // The package of extras holds a slide with notes and comments and no master: a nearly valid package, whose slide has no layout, which keeps it below the length limit.
        bool master = !extras;
        List<(string Name, string Text)> parts = [];
        List<(string Part, string Type)> overrides = [("/ppt/presentation.xml", Pml + "presentation.main+xml"), ("/ppt/slides/slide1.xml", Pml + "slide+xml")];
        if (master)
        {
            overrides.Add(("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml"));
            overrides.Add(("/ppt/slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml"));
        }

        if (extras)
        {
            overrides.Add(("/ppt/notesSlides/notesSlide1.xml", Pml + "notesSlide+xml"));
            overrides.Add(("/ppt/commentAuthors.xml", Pml + "commentAuthors+xml"));
            overrides.Add(("/ppt/comments/comment1.xml", Pml + "comments+xml"));
        }

        var types = new StringBuilder("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
        foreach ((string part, string type) in overrides)
        {
            _ = types.Append("<Override PartName=\"").Append(part).Append("\" ContentType=\"").Append(type).Append("\"/>");
        }

        _ = types.Append("</Types>");
        parts.Add(("[Content_Types].xml", types.ToString()));
        parts.Add(("_rels/.rels", Rels(("rId1", "officeDocument", "ppt/presentation.xml", false))));

        List<(string Id, string Type, string Target, bool External)> presentationRelationships = [];
        string masters = string.Empty;
        if (master)
        {
            masters = "<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>";
            presentationRelationships.Add(("rId1", "slideMaster", "slideMasters/slideMaster1.xml", false));
        }

        presentationRelationships.Add(("rId2", "slide", "slides/slide1.xml", false));
        if (extras)
        {
            presentationRelationships.Add(("rId4", "commentAuthors", "commentAuthors.xml", false));
        }

        parts.Add(("ppt/presentation.xml", "<p:presentation" + NamespacesRp + ">" + masters + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"6858000\"/></p:presentation>"));
        parts.Add(("ppt/_rels/presentation.xml.rels", Rels([.. presentationRelationships])));
        if (master)
        {
            parts.Add(("ppt/slideMasters/slideMaster1.xml", "<p:sldMaster" + NamespacesRp + "><p:cSld><p:spTree/></p:cSld>"
                + "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>"
                + "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>"));
            parts.Add(("ppt/slideMasters/_rels/slideMaster1.xml.rels", Rels(("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml", false))));
            parts.Add(("ppt/slideLayouts/slideLayout1.xml", "<p:sldLayout" + NamespacesP + " type=\"title\"><p:cSld><p:spTree/></p:cSld></p:sldLayout>"));
            parts.Add(("ppt/slideLayouts/_rels/slideLayout1.xml.rels", Rels(("rId1", "slideMaster", "../slideMasters/slideMaster1.xml", false))));
        }

        string body = shapes ?? Shape(2, "Title 1", "ctrTitle", "Hello");
        string slideAttributes = string.Empty;
        List<(string Id, string Type, string Target, bool External)> slideRelationships = [];
        if (master)
        {
            slideRelationships.Add(("rId1", "slideLayout", "../slideLayouts/slideLayout1.xml", false));
        }

        if (blocks)
        {
            // An alternate content block whose choice is an extension shape and whose fallback is a plain one, and a run with a hyperlink.
            slideAttributes = " xmlns:mc=\"" + PptxCatalog.Mce + "\" xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\" mc:Ignorable=\"p14\"";
            body += "<mc:AlternateContent><mc:Choice Requires=\"p14\">" + Shape(3, "Choice", null, "A") + "</mc:Choice><mc:Fallback>" + Shape(4, "Fallback", null, "B") + "</mc:Fallback></mc:AlternateContent>"
                + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"Link\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:p><a:r><a:rPr><a:hlinkClick r:id=\"rId2\"/></a:rPr><a:t>link</a:t></a:r></a:p></p:txBody></p:sp>";
            slideRelationships.Add(("rId2", "hyperlink", "http://example.com/", true));
        }

        if (extras)
        {
            slideRelationships.Add(("rId2", "notesSlide", "../notesSlides/notesSlide1.xml", false));
            slideRelationships.Add(("rId3", "comments", "../comments/comment1.xml", false));
            parts.Add(("ppt/notesSlides/notesSlide1.xml", "<p:notes" + NamespacesAp + "><p:cSld>" + Tree(Shape(2, "Notes", "body", "A note")) + "</p:cSld></p:notes>"));
            parts.Add(("ppt/notesSlides/_rels/notesSlide1.xml.rels", Rels(("rId2", "slide", "../slides/slide1.xml", false))));
            parts.Add(("ppt/commentAuthors.xml", "<p:cmAuthorLst" + NamespacesP + "><p:cmAuthor id=\"0\" name=\"A\" initials=\"A\" lastIdx=\"1\" clrIdx=\"0\"/></p:cmAuthorLst>"));
            parts.Add(("ppt/comments/comment1.xml", "<p:cmLst" + NamespacesP + "><p:cm authorId=\"0\" dt=\"2020-01-01T00:00:00.000\" idx=\"1\"><p:pos x=\"10\" y=\"10\"/><p:text>hi</p:text></p:cm></p:cmLst>"));
        }

        parts.Add(("ppt/slides/slide1.xml", "<p:sld" + (blocks ? Namespaces : NamespacesAp) + slideAttributes + "><p:cSld>" + background + Tree(body) + "</p:cSld></p:sld>"));
        parts.Add(("ppt/slides/_rels/slide1.xml.rels", Rels([.. slideRelationships])));
        return ZipFuzz.Archive([.. parts.Select(static part => ZipFuzz.Deflated(part.Name, part.Text))]);
    }
    private static byte[] Strict(byte[] transitional)
    {
        // The Strict form differs in the namespaces and the relationship types: every text part is rewritten, nothing else changes.
        ZipModel zip = ZipModel.TryParse(transitional)!;
        foreach (ZipEntryModel entry in zip.Entries)
        {
            byte[] content = PptxPackage.ContentOf(entry)!;
            string text = Encoding.UTF8.GetString(content)
                .Replace(PptxCatalog.P, "http://purl.oclc.org/ooxml/presentationml/main", StringComparison.Ordinal)
                .Replace(PptxCatalog.A, "http://purl.oclc.org/ooxml/drawingml/main", StringComparison.Ordinal)
                .Replace(PptxCatalog.R, "http://purl.oclc.org/ooxml/officeDocument/relationships", StringComparison.Ordinal)
                .Replace(PptxCatalog.OfficeRelationships, "http://purl.oclc.org/ooxml/officeDocument/relationships/", StringComparison.Ordinal);
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            entry.SetContent(ZipFuzz.Deflate(bytes), 8, bytes, ZipModel.Crc32(bytes));
        }

        return zip.Write();
    }

    private static string Tree(string shapes)
    {
        return "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + shapes + "</p:spTree>";
    }

    private static string Shape(int id, string name, string? placeholder, string text)
    {
        string nvPr = placeholder is null ? "<p:nvPr/>" : "<p:nvPr><p:ph type=\"" + placeholder + "\"/></p:nvPr>";
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id.ToString(CultureInfo.InvariantCulture) + "\" name=\"" + name + "\"/><p:cNvSpPr/>" + nvPr + "</p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"457200\" y=\"274638\"/><a:ext cx=\"8229600\" cy=\"1143000\"/></a:xfrm></p:spPr>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\"/><a:t>" + text + "</a:t></a:r></a:p></p:txBody></p:sp>";
    }

    private static string Rels(params (string Id, string Type, string Target, bool External)[] relationships)
    {
        var text = new StringBuilder("<Relationships xmlns=\"" + PackageRelationships + "\">");
        foreach ((string id, string type, string target, bool external) in relationships)
        {
            _ = text.Append("<Relationship Id=\"").Append(id).Append("\" Type=\"").Append(PptxCatalog.OfficeRelationships).Append(type).Append("\" Target=\"").Append(target).Append('"')
                .Append(external ? " TargetMode=\"External\"" : string.Empty).Append("/>");
        }

        return text.Append("</Relationships>").ToString();
    }
}
