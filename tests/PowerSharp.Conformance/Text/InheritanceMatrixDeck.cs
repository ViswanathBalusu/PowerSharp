// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Text;

/// <summary>
/// The inheritance-matrix deck (T11.23.03, TR-TXT-004), built in memory: a new presentation with one slide whose placeholders, layout, master and presentation styles
/// are replaced by markup that declares distinct values on the levels of chapter 11 section 6.1.1. The paragraph level of a paragraph selects how many levels declare
/// a value for it: index 0 master style (or default style), 1 master placeholder, 2 layout placeholder, 3 list style of the shape, 4 <c>a:pPr</c>, 5 <c>a:rPr</c>,
/// 8 none (built-in defaults).
/// </summary>
internal static class InheritanceMatrixDeck
{
    private static readonly XNamespace s_a = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Namespaces = "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    // One entry per declaring level: list style, master placeholder, layout, shape list style, a:pPr, a:rPr, master text style (title, body), default text style, other style.
    private static readonly Values s_master = new(1400, 0, "dbl", "sngStrike", "small", 80, 1000, "Cambria", "110000", "ctr", 100000, -100000, 90000, 100, 200, "110000", "111111", "1");
    private static readonly Values s_masterPlaceholder = new(2400, 0, "heavy", "dblStrike", "none", 120, 2000, "Consolas", "220000", "r", 200000, -200000, 95000, 300, 400, "120000", "222222", "2");
    private static readonly Values s_layout = new(2800, 1, "dotted", "noStrike", "all", 160, 3000, "Georgia", "330000", "just", 300000, -300000, 105000, 500, 600, "130000", "333333", "3");
    private static readonly Values s_shape = new(3200, 0, "dash", "sngStrike", "small", 200, 4000, "Tahoma", "440000", "ctr", 400000, -150000, 115000, 700, 800, "140000", "444444", "4");
    private static readonly Values s_paragraph = new(3600, 1, "wavy", "dblStrike", "none", 240, 5000, "Verdana", "550000", "r", 500000, -250000, 125000, 900, 1000, "150000", "555555", "5");
    private static readonly Values s_run = new(4100, 0, "sng", "noStrike", "all", 280, 6000, "Arial", "660000", null, 0, 0, 0, 0, 0, null, null, null);
    private static readonly Values s_default = new(1600, 1, "dotDash", "dblStrike", "all", 40, 500, "Times New Roman", "770000", "r", 250000, -50000, 85000, 1100, 1200, "160000", "666666", "9");

    /// <summary>Builds the package.</summary>
    internal static byte[] Build()
    {
        byte[] blank;
        using (var presentation = Presentation.Create())
        {
            presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
            using var saved = new MemoryStream();
            presentation.Save(saved, DocumentFormat.Pptx);
            blank = saved.ToArray();
        }

        var parts = new List<(string Name, byte[] Content)>();
        using (var archive = new ZipArchive(new MemoryStream(blank), ZipArchiveMode.Read))
        {
            foreach (ZipArchiveEntry entry in archive.Entries)
            {
                using Stream stream = entry.Open();
                using var content = new MemoryStream();
                stream.CopyTo(content);
                parts.Add((entry.FullName, content.ToArray()));
            }
        }

        string layout = LayoutOfSlide(parts);
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, byte[] content) in parts)
            {
                byte[] bytes = name switch
                {
                    "ppt/presentation.xml" => Edit(content, static root => Replace(root, s_p + "defaultTextStyle", "<p:defaultTextStyle>" + Levels(static _ => s_default, 7, true) + "</p:defaultTextStyle>")),
                    "ppt/slideMasters/slideMaster1.xml" => Edit(content, static root =>
                    {
                        Replace(root.Element(s_p + "cSld")!, s_p + "spTree", Tree(
                            Shape(2, "title", "type=\"title\"", 0, string.Empty, Levels(static _ => s_masterPlaceholder, 5, false, from: 1), "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>"),
                            Shape(3, "body", "type=\"body\" idx=\"1\"", 1, "lIns=\"11111\" tIns=\"22222\" rIns=\"33333\" anchor=\"ctr\"><a:normAutofit/", Levels(static _ => s_masterPlaceholder, 5, false, from: 1), "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>")));
                        Replace(root, s_p + "txStyles", "<p:txStyles><p:titleStyle>" + Levels(static _ => s_master, 7, false) + "</p:titleStyle><p:bodyStyle>" + Levels(static _ => s_master, 7, true)
                            + "</p:bodyStyle><p:otherStyle>" + Levels(static _ => s_master, 7, false) + "</p:otherStyle></p:txStyles>");
                    }),
                    _ when name == layout => Edit(content, static root => Replace(root.Element(s_p + "cSld")!, s_p + "spTree", Tree(
                        Shape(2, "title", "type=\"title\"", 0, string.Empty, Levels(static _ => s_layout, 5, false, from: 2), "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>"),
                        Shape(3, "body", "type=\"body\" idx=\"1\"", 1, "tIns=\"44444\" wrap=\"none\" lIns=\"55555\"><a:spAutoFit/", Levels(static _ => s_layout, 5, false, from: 2), "<a:p><a:endParaRPr lang=\"en-US\"/></a:p>")))),
                    "ppt/slides/slide1.xml" => Edit(content, static root => Replace(root.Element(s_p + "cSld")!, s_p + "spTree", Tree(
                        Shape(2, "title", "type=\"title\"", 0, string.Empty, Levels(static _ => s_shape, 5, true, from: 3), Cases(0, 1, 2, 3, 4, 5, 8)),
                        Shape(3, "body", "type=\"body\" idx=\"1\"", 1, "lIns=\"66666\" anchor=\"b\"", Levels(static _ => s_shape, 5, true, from: 3), Cases(0, 1, 2, 3, 4, 5, 8)),
                        TextBox(4, "box", Levels(static _ => s_shape, 5, true, from: 3), Cases(0, 3, 4, 5, 8), string.Empty),
                        TextBox(5, "fontRef", Levels(static _ => s_shape, 5, true, from: 3), Cases(0, 3, 4, 5), "<p:style><a:lnRef idx=\"0\"><a:srgbClr val=\"000000\"/></a:lnRef><a:fillRef idx=\"0\"><a:srgbClr val=\"000000\"/></a:fillRef><a:effectRef idx=\"0\"><a:srgbClr val=\"000000\"/></a:effectRef><a:fontRef idx=\"major\"><a:srgbClr val=\"ABCDEF\"/></a:fontRef></p:style>"),
                        Table()))),
                    "docProps/core.xml" => Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(content), @"\d{4}-\d\d-\d\dT\d\d:\d\d:\d\dZ", "2026-01-01T00:00:00Z")),
                    _ => content,
                };

                // A new slide gets a random p14:creationId, which would make two builds differ.
                if (name == "ppt/slides/slide1.xml")
                {
                    bytes = Encoding.UTF8.GetBytes(System.Text.RegularExpressions.Regex.Replace(Encoding.UTF8.GetString(bytes), "creationId val=\"[0-9]+\"", "creationId val=\"1\""));
                }

                ZipArchiveEntry entry = archive.CreateEntry(name, CompressionLevel.Optimal);
                entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
                using Stream stream = entry.Open();
                stream.Write(bytes);
            }
        }

        return output.ToArray();
    }

    /// <summary>Gets a part of the package as XML.</summary>
    internal static XDocument Part(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using Stream stream = archive.GetEntry(name)!.Open();
        return XDocument.Load(stream);
    }

    private static string LayoutOfSlide(List<(string Name, byte[] Content)> parts)
    {
        var relationships = XDocument.Load(new MemoryStream(parts.Single(static part => part.Name == "ppt/slides/_rels/slide1.xml.rels").Content));
        string target = relationships.Root!.Elements().Select(static element => (string)element.Attribute("Target")!).Single(static value => value.Contains("slideLayout", StringComparison.Ordinal));
        return "ppt/slideLayouts/" + target[(target.LastIndexOf('/') + 1)..];
    }

    private static byte[] Edit(byte[] content, Action<XElement> change)
    {
        var document = XDocument.Load(new MemoryStream(content));
        change(document.Root!);
        using var output = new MemoryStream();
        using (var writer = System.Xml.XmlWriter.Create(output, new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
        {
            document.Save(writer);
        }

        return output.ToArray();
    }

    private static void Replace(XElement parent, XName name, string markup)
    {
        XElement replacement = XElement.Parse("<x " + Namespaces + ">" + markup + "</x>").Elements().Single();
        parent.Element(name)!.ReplaceWith(replacement);
    }

    private static string Tree(params string[] shapes)
    {
        return "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + string.Concat(shapes) + "</p:spTree>";
    }

    private static string Shape(int id, string name, string placeholder, int row, string bodyAttributes, string listStyle, string paragraphs)
    {
        // bodyAttributes may end in "><a:child/", which makes the body properties an element with a child.
        string body = bodyAttributes.Contains('>', StringComparison.Ordinal) ? "<a:bodyPr " + bodyAttributes + "></a:bodyPr>" : "<a:bodyPr " + bodyAttributes + "/>";
        return string.Create(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"/><p:cNvSpPr/><p:nvPr><p:ph {placeholder}/></p:nvPr></p:nvSpPr>")
            + string.Create(CultureInfo.InvariantCulture, $"<p:spPr><a:xfrm><a:off x=\"457200\" y=\"{200000 + (row * 2500000)}\"/><a:ext cx=\"8000000\" cy=\"2400000\"/></a:xfrm></p:spPr>")
            + "<p:txBody>" + body + "<a:lstStyle>" + listStyle + "</a:lstStyle>" + paragraphs + "</p:txBody></p:sp>";
    }

    private static string TextBox(int id, string name, string listStyle, string paragraphs, string style)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"{name}\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr>")
            + "<p:spPr><a:xfrm><a:off x=\"457200\" y=\"5200000\"/><a:ext cx=\"5000000\" cy=\"1200000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr>"
            + style + "<p:txBody><a:bodyPr wrap=\"square\"/><a:lstStyle>" + listStyle + "</a:lstStyle>" + paragraphs + "</p:txBody></p:sp>";
    }

    private static string Table()
    {
        static string Cell(string listStyle, string run)
        {
            return "<a:tc><a:txBody><a:bodyPr/><a:lstStyle>" + listStyle + "</a:lstStyle><a:p><a:r><a:rPr lang=\"en-US\"" + run + "/><a:t>cell</a:t></a:r></a:p></a:txBody><a:tcPr/></a:tc>";
        }

        string row = "<a:tr h=\"370840\">";
        return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"6\" name=\"table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"6000000\" y=\"5200000\"/><a:ext cx=\"3000000\" cy=\"741680\"/></p:xfrm><a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/table\">"
            + "<a:tbl><a:tblPr firstRow=\"1\"><a:tableStyleId>{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}</a:tableStyleId></a:tblPr><a:tblGrid><a:gridCol w=\"1500000\"/><a:gridCol w=\"1500000\"/></a:tblGrid>"
            + row + Cell(string.Empty, string.Empty) + Cell(string.Empty, " b=\"0\" sz=\"2000\"") + "</a:tr>"
            + row + Cell(string.Empty, string.Empty) + Cell("<a:lvl1pPr><a:defRPr sz=\"2200\" b=\"1\"/></a:lvl1pPr>", string.Empty) + "</a:tr>"
            + "</a:tbl></a:graphicData></a:graphic></p:graphicFrame>";
    }

    private static string Cases(params int[] indices)
    {
        var text = new StringBuilder();
        foreach (int index in indices)
        {
            text.Append("<a:p>");
            text.Append(index switch
            {
                4 or 5 => Level("pPr", s_paragraph, index, true),
                _ => string.Create(CultureInfo.InvariantCulture, $"<a:pPr lvl=\"{index}\"/>"),
            });
            text.Append("<a:r>").Append(index == 5 ? RunProperties("rPr", s_run) : "<a:rPr lang=\"en-US\"/>");
            text.Append(CultureInfo.InvariantCulture, $"<a:t>level {index}</a:t></a:r></a:p>");
        }

        return text.ToString();
    }

    private static string Levels(Func<int, Values> values, int last, bool bullets, int from = 0)
    {
        var text = new StringBuilder();
        for (int index = from; index < last || (from == 0 && index < 7); index++)
        {
            text.Append(Level(string.Create(CultureInfo.InvariantCulture, $"lvl{index + 1}pPr"), values(index), -1, bullets));
        }

        return text.ToString();
    }

    private static string Level(string element, Values v, int level, bool bullets)
    {
        string lvl = level >= 0 ? string.Create(CultureInfo.InvariantCulture, $" lvl=\"{level}\"") : string.Empty;
        string bullet = bullets
            ? string.Create(CultureInfo.InvariantCulture, $"<a:buClr><a:srgbClr val=\"{v.BulletColor}\"/></a:buClr><a:buSzPct val=\"{v.BulletSize}\"/><a:buFont typeface=\"Arial\"/><a:buChar char=\"{v.Bullet}\"/>")
            : string.Empty;
        return string.Create(CultureInfo.InvariantCulture, $"<a:{element}{lvl} marL=\"{v.MarginLeft}\" indent=\"{v.Indent}\" algn=\"{v.Align}\"><a:lnSpc><a:spcPct val=\"{v.LineSpacing}\"/></a:lnSpc>")
            + string.Create(CultureInfo.InvariantCulture, $"<a:spcBef><a:spcPts val=\"{v.SpaceBefore}\"/></a:spcBef><a:spcAft><a:spcPts val=\"{v.SpaceAfter}\"/></a:spcAft>")
            + bullet + RunProperties("defRPr", v) + "</a:" + element + ">";
    }

    private static string RunProperties(string element, Values v)
    {
        return string.Create(CultureInfo.InvariantCulture, $"<a:{element} lang=\"en-US\" sz=\"{v.Size}\" b=\"{v.Bold}\" i=\"{v.Bold}\" u=\"{v.Underline}\" strike=\"{v.Strike}\" cap=\"{v.Caps}\" spc=\"{v.Spacing}\" baseline=\"{v.Baseline}\">")
            + string.Create(CultureInfo.InvariantCulture, $"<a:solidFill><a:srgbClr val=\"{v.Color}\"/></a:solidFill><a:latin typeface=\"{v.Font}\"/></a:{element}>");
    }

    private sealed record Values(
        int Size, int Bold, string Underline, string Strike, string Caps, int Spacing, int Baseline, string Font, string Color,
        string? Align, int MarginLeft, int Indent, int LineSpacing, int SpaceBefore, int SpaceAfter, string? BulletSize, string? BulletColor, string? Bullet);
}
