// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

/// <summary>A node of a probe diagram. Its text can have a font, a size in points and the direction from right to left; each line of it is a paragraph.</summary>
internal sealed record ProbeNode(string Text, IReadOnlyList<ProbeNode> Nodes, bool Assistant = false, string? Font = null, double? Size = null, bool RightToLeft = false);

/// <summary>One slide with one diagram. A definition that is null is left out of the file, and PowerPoint then uses its own one with the identifier of the data model.</summary>
internal sealed record ProbeSlide(string Name, string Data, string? Layout, string? QuickStyle, string? Colors, int[] Frame);

/// <summary>Writes decks with one diagram on each slide, for PowerPoint to lay out and draw. All text in them is ours.</summary>
internal static class ProbeDeck
{
    public const string Layouts = "urn:microsoft.com/office/officeart/";
    public const string QuickStyles = "urn:microsoft.com/office/officeart/2005/8/quickstyle/";
    public const string ColorStyles = "urn:microsoft.com/office/officeart/2005/8/colors/";
    public const string Namespaces = "xmlns:dgm=\"" + Dgm + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\"";
    private const string Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string EmptyText = "<dgm:t><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr lang=\"en-US\"/></a:p></dgm:t>";
    private static readonly (string Part, string ContentType, string Relationship, string Attribute)[] s_parts =
    [
        ("data", "diagramData", "diagramData", "dm"),
        ("layout", "diagramLayout", "diagramLayout", "lo"),
        ("quickStyle", "diagramStyle", "diagramQuickStyle", "qs"),
        ("colors", "diagramColors", "diagramColors", "cs"),
    ];

    public static int[] StandardFrame => [1524000, 1397000, 6096000, 4064000];

    /// <summary>Writes a data model without presentation points. The nodes have the model IDs {00000001-…}, in pre-order.</summary>
    public static string Data(IReadOnlyList<ProbeNode> nodes, string layout, string quickStyle, string colors)
    {
        const string document = "{00000000-0000-4000-8000-000000000001}";
        var points = new StringBuilder();
        var connections = new StringBuilder();
        int count = 0;
        _ = points.Append(CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{document}\" type=\"doc\"><dgm:prSet loTypeId=\"{layout}\" loCatId=\"list\" qsTypeId=\"{quickStyle}\" qsCatId=\"simple\" csTypeId=\"{colors}\" csCatId=\"accent1\"/><dgm:spPr/>{EmptyText}</dgm:pt>");
        Add(document, nodes);
        return $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<dgm:dataModel {Namespaces}><dgm:ptLst>{points}</dgm:ptLst><dgm:cxnLst>{connections}</dgm:cxnLst><dgm:bg/><dgm:whole/></dgm:dataModel>";

        void Add(string parent, IReadOnlyList<ProbeNode> children)
        {
            for (int i = 0; i < children.Count; i++)
            {
                count++;
                string[] ids = [.. Enumerable.Range(1, 4).Select(kind => string.Create(CultureInfo.InvariantCulture, $"{{{kind:X8}-0000-4000-8000-{count:X12}}}"))];
                string type = children[i].Assistant ? " type=\"asst\"" : string.Empty;
                string size = children[i].Size is { } value ? string.Create(CultureInfo.InvariantCulture, $" sz=\"{value * 100:0}\"") : string.Empty;
                string font = children[i].Font is { } name ? $"<a:latin typeface=\"{name}\"/><a:cs typeface=\"{name}\"/>" : string.Empty;
                string direction = children[i].RightToLeft ? "<a:pPr rtl=\"1\"/>" : string.Empty;
                string custom = children[i].Size is null ? "<dgm:prSet/>" : "<dgm:prSet custT=\"1\"/>";
                string text = string.Concat(children[i].Text.Split('\n').Select(line => $"<a:p>{direction}<a:r><a:rPr lang=\"en-US\"{size}>{font}</a:rPr><a:t>{new XText(line)}</a:t></a:r></a:p>"));
                _ = points.Append(CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{ids[0]}\"{type}>{custom}<dgm:spPr/><dgm:t><a:bodyPr/><a:lstStyle/>{text}</dgm:t></dgm:pt>");
                _ = points.Append(CultureInfo.InvariantCulture, $"<dgm:pt modelId=\"{ids[1]}\" type=\"parTrans\" cxnId=\"{ids[3]}\"><dgm:prSet/><dgm:spPr/>{EmptyText}</dgm:pt><dgm:pt modelId=\"{ids[2]}\" type=\"sibTrans\" cxnId=\"{ids[3]}\"><dgm:prSet/><dgm:spPr/>{EmptyText}</dgm:pt>");
                _ = connections.Append(CultureInfo.InvariantCulture, $"<dgm:cxn modelId=\"{ids[3]}\" srcId=\"{parent}\" destId=\"{ids[0]}\" srcOrd=\"{i}\" destOrd=\"0\" parTransId=\"{ids[1]}\" sibTransId=\"{ids[2]}\"/>");
                Add(ids[0], children[i].Nodes);
            }
        }
    }

    /// <summary>Copies a deck with one blank slide and gives it one slide for each diagram.</summary>
    public static void Write(string baseDeck, string output, IReadOnlyList<ProbeSlide> slides)
    {
        var parts = new Dictionary<string, string>(StringComparer.Ordinal);
        using ZipArchive source = ZipFile.OpenRead(baseDeck);
        foreach (string name in (string[])["[Content_Types].xml", "ppt/_rels/presentation.xml.rels", "ppt/presentation.xml", "ppt/slides/slide1.xml", "ppt/slides/_rels/slide1.xml.rels"])
        {
            using var reader = new StreamReader((source.GetEntry(name) ?? throw new InvalidDataException(baseDeck + " has no " + name)).Open());
            parts[name] = reader.ReadToEnd();
        }

        string slideXml = parts["ppt/slides/slide1.xml"];
        string slideRelationships = parts["ppt/slides/_rels/slide1.xml.rels"];
        var types = new StringBuilder();
        var presentationRelationships = new StringBuilder();
        var slideIds = new StringBuilder();
        for (int n = 1; n <= slides.Count; n++)
        {
            ProbeSlide slide = slides[n - 1];
            var relationships = new StringBuilder();
            var attributes = new StringBuilder();
            string?[] contents = [slide.Data, slide.Layout, slide.QuickStyle, slide.Colors];
            for (int i = 0; i < s_parts.Length; i++)
            {
                (string part, string contentType, string relationship, string attribute) = s_parts[i];
                _ = attributes.Append(CultureInfo.InvariantCulture, $" r:{attribute}=\"rId9{i}\"");
                if (contents[i] is { } content)
                {
                    parts[$"ppt/diagrams/{part}{n}.xml"] = content;
                    _ = types.Append(CultureInfo.InvariantCulture, $"<Override PartName=\"/ppt/diagrams/{part}{n}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.drawingml.{contentType}+xml\"/>");
                    _ = relationships.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"rId9{i}\" Type=\"{R}/{relationship}\" Target=\"../diagrams/{part}{n}.xml\"/>");
                }
            }

            string frame = string.Create(CultureInfo.InvariantCulture, $"<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"20\" name=\"{slide.Name}\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr><p:xfrm><a:off x=\"{slide.Frame[0]}\" y=\"{slide.Frame[1]}\"/><a:ext cx=\"{slide.Frame[2]}\" cy=\"{slide.Frame[3]}\"/></p:xfrm><a:graphic><a:graphicData uri=\"{Dgm}\"><dgm:relIds xmlns:dgm=\"{Dgm}\" xmlns:r=\"{R}\"{attributes}/></a:graphicData></a:graphic></p:graphicFrame>");
            parts[$"ppt/slides/slide{n}.xml"] = slideXml.Replace("</p:spTree>", frame + "</p:spTree>", StringComparison.Ordinal);
            parts[$"ppt/slides/_rels/slide{n}.xml.rels"] = slideRelationships.Replace("</Relationships>", relationships + "</Relationships>", StringComparison.Ordinal);
            if (n > 1)
            {
                _ = types.Append(CultureInfo.InvariantCulture, $"<Override PartName=\"/ppt/slides/slide{n}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>");
                _ = presentationRelationships.Append(CultureInfo.InvariantCulture, $"<Relationship Id=\"rId{1000 + n}\" Type=\"{R}/slide\" Target=\"slides/slide{n}.xml\"/>");
                _ = slideIds.Append(CultureInfo.InvariantCulture, $"<p:sldId id=\"{1000 + n}\" r:id=\"rId{1000 + n}\"/>");
            }
        }

        Insert("[Content_Types].xml", "</Types>", types);
        Insert("ppt/_rels/presentation.xml.rels", "</Relationships>", presentationRelationships);
        Insert("ppt/presentation.xml", "</p:sldIdLst>", slideIds);
        using ZipArchive target = new(File.Create(output), ZipArchiveMode.Create);
        foreach (ZipArchiveEntry entry in source.Entries.Where(entry => !parts.ContainsKey(entry.FullName)))
        {
            using Stream from = entry.Open();
            using Stream to = target.CreateEntry(entry.FullName).Open();
            from.CopyTo(to);
        }

        foreach ((string name, string content) in parts)
        {
            using var writer = new StreamWriter(target.CreateEntry(name).Open());
            writer.Write(content);
        }

        void Insert(string name, string before, StringBuilder text)
        {
            parts[name] = parts[name].Replace(before, text + before, StringComparison.Ordinal);
        }
    }
}
