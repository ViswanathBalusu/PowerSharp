// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Conformance.Corpora;

/// <summary>The corpus of the picture chapter (T14.25.01, TR-IMG-014) and the decks that hold what no file of the store does.</summary>
internal static class PictureDecks
{
    private const string Rectangle = "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>";
    private const string Office2010 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Embedded = "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"/>";
    private const string Stretch = "<a:stretch><a:fillRect/></a:stretch>";
    private const string UnknownList = "<a:extLst><a:ext uri=\"{0A1B2C3D-0000-4000-8000-000000000001}\"><x:note xmlns:x=\"urn:powersharp:test\" value=\"1\"/></a:ext></a:extLst>";
    private const string LocalDpi = "<a:ext uri=\"{28A0092B-C50C-407E-A947-70E740481C1C}\"><a14:useLocalDpi xmlns:a14=\"" + Office2010 + "\" val=\"0\"/></a:ext>";
    private const string Vector = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"40\" height=\"20\"><rect width=\"40\" height=\"20\" fill=\"#2f6fab\"/></svg>";

    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_r = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private static readonly XNamespace s_relationships = "http://schemas.openxmlformats.org/package/2006/relationships";

    // The signature of a JPEG XR file and a few bytes more.
    private static readonly byte[] s_hdPhoto = [0x49, 0x49, 0xBC, 0x01, 0x08, 0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00];

    // The properties of the shape are of chapters 9 and 10, the media of 15.
    private static readonly HashSet<string> s_stops = new(
        [
            "a:extLst", "p:extLst", "p:spPr", "p:style", "a:hlinkClick", "a:hlinkHover", "p:ph", "p:custDataLst", "a:audioCd", "a:wavAudioFile", "a:audioFile", "a:videoFile", "a:quickTimeFile", "a:tile", "a:alphaBiLevel", "a:alphaCeiling",
            "a:alphaFloor", "a:alphaInv", "a:alphaMod", "a:alphaModFix", "a:alphaRepl", "a:biLevel", "a:blur", "a:clrChange", "a:clrRepl", "a:duotone", "a:fillOverlay", "a:grayscl", "a:hsl", "a:lum", "a:tint",
        ],
        StringComparer.Ordinal);

    /// <summary>Gets the corpus.</summary>
    public static FeatureCorpus Corpus { get; } = new FeatureCorpus
    {
        Area = "pictures",
        Generator = "tests/PowerSharp.Conformance/Corpora/PictureDecks.cs",
        SchemaCases = static () => SchemaCases.Walk(["p:pic CT_Picture"], s_stops),
        Cases =
        [
            "crop:inside", "crop:negative", "crop:fill-rectangle", "link:only", "link:with-embedded-copy", "asvg:svgBlip@r:embed", "asvg:svgBlip@r:link", "a14:imgLayer@r:embed", "a14:imgEffect", "a14:useLocalDpi@val=0", "placeholder:filled",
            "placeholder:empty", "parts:duplicate", "parts:shared", "poster:video", "poster:audio", "fill:missing", "a:buBlip/a:blip", "p:pic/p:style", "p:pic/p:extLst", "a:blip/a:extLst", "a:picLocks/a:extLst",
        ],
        Scan = Scan,
        ScanPackage = ScanPackage,
    }
        .With("pictures-frames", Frames)
        .With("pictures-parts", Parts)
        .With("pictures-without-fill", WithoutFill, "PS1423");

    private static void Scan(string part, XElement root, HashSet<string> tokens)
    {
        foreach (XElement picture in root.Descendants(s_p + "pic"))
        {
            XElement? properties = picture.Element(s_p + "nvPicPr")?.Element(s_p + "nvPr");
            if (properties?.Element(s_p + "ph") is not null)
            {
                tokens.Add("placeholder:filled");
            }

            XElement? fill = picture.Element(s_p + "blipFill");
            if (fill is null)
            {
                tokens.Add("fill:missing");
                continue;
            }

            if (properties?.Element(s_a + "videoFile") is not null && fill.Element(s_a + "blip")?.Attribute(s_r + "embed") is not null)
            {
                tokens.Add("poster:video");
            }

            if (properties?.Elements().Any(static media => media.Name.LocalName is "audioFile" or "wavAudioFile") == true && fill.Element(s_a + "blip")?.Attribute(s_r + "embed") is not null)
            {
                tokens.Add("poster:audio");
            }

            string[] crop = Sides(fill.Element(s_a + "srcRect"));
            if (crop.Any(static side => !side.StartsWith('-')))
            {
                tokens.Add("crop:inside");
            }

            if (crop.Any(static side => side.StartsWith('-')))
            {
                tokens.Add("crop:negative");
            }

            if (Sides(fill.Element(s_a + "stretch")?.Element(s_a + "fillRect")).Length > 0)
            {
                tokens.Add("crop:fill-rectangle");
            }
        }

        foreach (XElement blip in root.Descendants(s_a + "blip").Where(static blip => blip.Attribute(s_r + "link") is not null))
        {
            tokens.Add(blip.Attribute(s_r + "embed") is null ? "link:only" : "link:with-embedded-copy");
        }

        if (part.StartsWith("ppt/slides/", StringComparison.Ordinal) && root.Descendants(s_p + "sp").Any(static shape => (string?)shape.Descendants(s_p + "ph").FirstOrDefault()?.Attribute("type") == "pic"))
        {
            tokens.Add("placeholder:empty");
        }
    }

    // Two image parts with the same bytes, and one part that two relationships of different parts lead to.
    private static void ScanPackage(byte[] package, HashSet<string> tokens)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/media/image", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            if (!hashes.Add(Convert.ToHexString(SHA256.HashData(stream))))
            {
                tokens.Add("parts:duplicate");
            }
        }

        var targets = new HashSet<string>(StringComparer.Ordinal);
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/slides/_rels/", StringComparison.Ordinal)))
        {
            using Stream stream = entry.Open();
            string[] images =
            [
                .. XDocument.Load(stream).Root!.Elements(s_relationships + "Relationship").Where(static relationship => ((string)relationship.Attribute("Type")!).EndsWith("/image", StringComparison.Ordinal) && relationship.Attribute("TargetMode") is null)
                    .Select(static relationship => (string)relationship.Attribute("Target")!).Distinct(),
            ];
            if (images.Any(image => !targets.Add(image[(image.LastIndexOf('/') + 1)..])))
            {
                tokens.Add("parts:shared");
            }
        }
    }

    private static string[] Sides(XElement? rectangle)
    {
        return rectangle is null ? [] : [.. rectangle.Attributes().Where(static side => !side.IsNamespaceDeclaration && side.Value is not ("0" or "0%")).Select(static side => side.Value)];
    }

    private static byte[] Frames()
    {
        const string Locks = "<a:picLocks noGrp=\"1\" noSelect=\"1\" noRot=\"1\" noChangeAspect=\"1\" noMove=\"1\" noResize=\"1\" noEditPoints=\"1\" noAdjustHandles=\"1\" noChangeArrowheads=\"1\" noChangeShapeType=\"1\" noCrop=\"1\">" + UnknownList + "</a:picLocks>";
        const string Style = "<p:style><a:lnRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:schemeClr val=\"accent1\"/></a:effectRef><a:fontRef idx=\"minor\"/></p:style>";
        const string PresentationList = "<p:extLst><p:ext uri=\"{0A1B2C3D-0000-4000-8000-000000000001}\"><x:note xmlns:x=\"urn:powersharp:test\" value=\"1\"/></p:ext></p:extLst>";
        var pictures = new List<string>
        {
            Picture(2, Embedded + "<a:srcRect l=\"10000\" t=\"20000\" r=\"30000\" b=\"40000\"/>" + Stretch),
            Picture(3, Embedded + "<a:srcRect l=\"-10000\" t=\"-20000\" r=\"-30000\" b=\"-40000\"/>" + Stretch),
            Picture(4, Embedded + "<a:srcRect/><a:stretch><a:fillRect l=\"10000\" t=\"-20000\" r=\"30000\" b=\"-40000\"/></a:stretch>"),
            Picture(5, Embedded + "<a:stretch/>"),
            Picture(6, Embedded),
            Picture(7, "<a:blip r:link=\"rIdLinked\"/>" + Stretch),
            Picture(8, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\" r:link=\"rIdLinked\"/>" + Stretch),
            Picture(9, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"><a:extLst>" + LocalDpi + "<a:ext uri=\"{96DAC541-7B7A-43D3-8B79-37D633B846F1}\"><asvg:svgBlip xmlns:asvg=\"http://schemas.microsoft.com/office/drawing/2016/SVG/main\" r:embed=\"rIdVector\" r:link=\"rIdLinked\"/></a:ext></a:extLst></a:blip>" + Stretch),
            Picture(10, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\"><a:extLst><a:ext uri=\"{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}\"><a14:imgProps xmlns:a14=\"" + Office2010 + "\"><a14:imgLayer r:embed=\"rIdLayer\"><a14:imgEffect><a14:artisticBlur radius=\"10\"/></a14:imgEffect></a14:imgLayer></a14:imgProps></a:ext></a:extLst></a:blip>" + Stretch),
            Picture(11, Embedded + Stretch, "<p:cNvPicPr preferRelativeResize=\"0\">" + Locks + UnknownList + "</p:cNvPicPr>", after: Style + PresentationList, descriptions: " descr=\"A description\" title=\"A title\" hidden=\"1\"", application: "<p:nvPr isPhoto=\"1\" userDrawn=\"1\"/>", fillAttributes: " dpi=\"0\" rotWithShape=\"1\""),
        };
        pictures.AddRange(DrawingValues.Compressions.Select(static (state, i) => Picture(20 + i, "<a:blip r:embed=\"" + FixtureDeck.Picture + "\" cstate=\"" + state + "\"/>" + Stretch)));
        string bullet = FixtureDeck.Shape(30, text: "<p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:pPr marL=\"285750\" indent=\"-285750\"><a:buBlip>" + Embedded + "</a:buBlip></a:pPr><a:r><a:t>Picture bullet</a:t></a:r></a:p></p:txBody>");
        var deck = new FixtureDeck();
        OpcPart slide = deck.Slide(string.Concat(pictures) + bullet);
        slide.AddRelationship(FixtureDeck.OfficeRelationship + "image", "file:///C:/Pictures/linked%20picture.png", OpcTargetMode.External, "rIdLinked");
        deck.Attach(slide, "rIdVector", FixtureDeck.OfficeRelationship + "image", "/ppt/media/image2.svg", "image/svg+xml", Encoding.UTF8.GetBytes(Vector));
        deck.Attach(slide, "rIdLayer", "http://schemas.microsoft.com/office/2007/relationships/hdphoto", "/ppt/media/hdphoto1.wdp", "image/vnd.ms-photo", s_hdPhoto);
        return deck.Build();
    }

    // Placeholders on the slide and its layout, and image parts that are the same picture twice or belong to two slides.
    private static byte[] Parts()
    {
        const string Holder = "<p:sp><p:nvSpPr><p:cNvPr id=\"20\" name=\"Picture Placeholder\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr><p:nvPr><p:ph type=\"pic\" idx=\"13\"/></p:nvPr></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"1000000\" y=\"1000000\"/><a:ext cx=\"3000000\" cy=\"2000000\"/></a:xfrm></p:spPr>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/><a:p/></p:txBody></p:sp>";
        const string Application = "<p:nvPr><p:ph type=\"pic\" idx=\"13\"/></p:nvPr>";
        var deck = new FixtureDeck();
        deck.Replace(MinimalPptx.SlideLayoutPartName, "</p:spTree>", Holder + "</p:spTree>");
        string filled = Picture(2, Embedded + Stretch, "<p:cNvPicPr><a:picLocks noGrp=\"1\"/></p:cNvPicPr>", application: Application).Replace(FixtureDeck.Transform(2) + Rectangle, string.Empty, StringComparison.Ordinal);
        OpcPart first = deck.Slide(filled + Picture(3, "<a:blip r:embed=\"rIdCopy\"/>" + Stretch));
        deck.Attach(first, "rIdCopy", FixtureDeck.OfficeRelationship + "image", "/ppt/media/image2.png", "image/png", FixtureDeck.Png);
        deck.Slide(Picture(2, Embedded + Stretch) + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Picture Placeholder\"/><p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr>" + Application + "</p:nvSpPr><p:spPr/></p:sp>");
        return deck.Build();
    }

    private static byte[] WithoutFill()
    {
        var deck = new FixtureDeck();
        deck.Slide(Picture(2, string.Empty).Replace("<p:blipFill></p:blipFill>", string.Empty, StringComparison.Ordinal));
        return deck.Build();
    }

    /// <summary>A picture frame.</summary>
    public static string Picture(int id, string fill, string properties = "<p:cNvPicPr/>", string after = "", string descriptions = "", string application = "<p:nvPr/>", string fillAttributes = "")
    {
        return "<p:pic><p:nvPicPr><p:cNvPr id=\"" + FixtureDeck.Text(id) + "\" name=\"Picture " + FixtureDeck.Text(id) + "\"" + descriptions + "/>" + properties + application + "</p:nvPicPr><p:blipFill" + fillAttributes + ">" + fill + "</p:blipFill><p:spPr>"
            + FixtureDeck.Transform(id) + Rectangle + "</p:spPr>" + after + "</p:pic>";
    }
}
