// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

/// <summary>One shape that PowerPoint drew, with what the presentation point behind it says.</summary>
internal sealed record DrawnShape(string Label, int Index, XElement Shape);

/// <summary>One slide of a saved deck: its data model and what PowerPoint drew for it.</summary>
internal sealed record DrawnSlide(string Name, XDocument Data, IReadOnlyList<DrawnShape> Shapes);

/// <summary>
/// Reads what PowerPoint drew for a probe deck: the data model and the cached drawing. It never opens a layout, colors or quick-style part, because
/// PowerPoint adds its own definitions to the file and nobody may read those (docs/smartart/authoring.md).
/// </summary>
internal static class DrawnDeck
{
    public static readonly XNamespace Dgm = "http://schemas.openxmlformats.org/drawingml/2006/diagram";
    public static readonly XNamespace Dsp = "http://schemas.microsoft.com/office/drawing/2008/diagram";
    public static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";

    public static IEnumerable<DrawnSlide> Read(string path)
    {
        using ZipArchive zip = ZipFile.OpenRead(path);
        for (int n = 1; zip.GetEntry($"ppt/slides/slide{n}.xml") is { } entry; n++)
        {
            XElement frame = Load(entry).Descendants(s_p + "graphicFrame").Single();
            string name = (string)frame.Descendants(s_p + "cNvPr").First().Attribute("name")!;
            var targets = Load(zip.GetEntry($"ppt/slides/_rels/slide{n}.xml.rels")!).Root!.Elements()
                .DistinctBy(static relationship => (string)relationship.Attribute("Type")!)
                .ToDictionary(static relationship => ((string)relationship.Attribute("Type")!).Split('/')[^1], static relationship => "ppt/" + ((string)relationship.Attribute("Target")!).Replace("../", string.Empty, StringComparison.Ordinal), StringComparer.Ordinal);
            XDocument data = Load(zip.GetEntry(targets["diagramData"])!);
            var points = data.Descendants(Dgm + "pt").ToDictionary(static point => (string)point.Attribute("modelId")!, static point => point.Element(Dgm + "prSet"), StringComparer.OrdinalIgnoreCase);
            var shapes = new List<DrawnShape>();
            if (targets.TryGetValue("diagramDrawing", out string? drawing))
            {
                foreach (XElement shape in Load(zip.GetEntry(drawing)!).Descendants(Dsp + "sp"))
                {
                    XElement? properties = points.GetValueOrDefault((string?)shape.Attribute("modelId") ?? string.Empty);
                    shapes.Add(new DrawnShape((string?)properties?.Attribute("presStyleLbl") ?? string.Empty, (int?)properties?.Attribute("presStyleIdx") ?? 0, shape));
                }
            }

            yield return new DrawnSlide(name, data, shapes);
        }
    }

    /// <summary>Writes a fill, or the fill of a line, as the slot and its transforms: <c>accent1 tint=70000</c>. Offsets of 0 are left out.</summary>
    public static string? Color(XElement? parent)
    {
        if (parent is null)
        {
            return null;
        }

        XElement? fill = parent.Elements().FirstOrDefault(static element => element.Name.LocalName.EndsWith("Fill", StringComparison.Ordinal));
        return fill is null ? null : fill.Name.LocalName == "solidFill" ? ColorValue(fill.Elements().First()) : fill.Name.LocalName;
    }

    /// <summary>Writes one color element in the form of <see cref="Color"/>.</summary>
    public static string ColorValue(XElement color)
    {
        string text = color.Name.LocalName == "scrgbClr" ? "scrgb " + string.Join(' ', "rgb".Select(name => (string)color.Attribute(name.ToString())!)) : (string)color.Attribute("val")!;
        foreach (XElement transform in color.Elements())
        {
            string value = (string?)transform.Attribute("val") ?? string.Empty;
            if (!transform.Name.LocalName.EndsWith("Off", StringComparison.Ordinal) || value != "0")
            {
                text += " " + transform.Name.LocalName + "=" + value;
            }
        }

        return text;
    }

    /// <summary>Writes an element and its content as one line without namespaces.</summary>
    public static string Compact(XElement element)
    {
        var text = new StringBuilder(element.Name.LocalName);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $" {attribute.Name.LocalName}={attribute.Value}");
        }

        return element.HasElements ? text + "(" + string.Join(", ", element.Elements().Select(Compact)) + ")" : text.ToString();
    }

    private static XDocument Load(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        return XDocument.Load(stream);
    }
}
