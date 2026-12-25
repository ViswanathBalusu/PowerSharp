// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>Decks whose masters, notes master and presentation part have given text styles, and the comparison of a part before and after a save (T11.04.01, T11.04.02).</summary>
internal static class TextStyleDeck
{
    public const string Extension = "<a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:thing v=\"1\"/></a:ext>";

    private const string Tree =
        "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";

    private const string ClrMap =
        "<p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/>";

    /// <summary>Gives nine levels, the size of level n (from 1) being <paramref name="firstSize"/> less 100 n, with properties of every group of the paragraph mapping.</summary>
    public static string NineLevels(int firstSize)
    {
        return string.Concat(Enumerable.Range(1, 9).Select(level =>
            $"<a:lvl{level}pPr marL=\"{level * 1000}\" indent=\"-{level * 100}\" algn=\"ctr\" rtl=\"0\"><a:lnSpc><a:spcPct val=\"90000\"/></a:lnSpc><a:spcBef><a:spcPts val=\"{level * 100}\"/></a:spcBef>"
            + $"<a:buFont typeface=\"Arial\"/><a:buChar char=\"-\"/><a:tabLst><a:tab pos=\"914400\" algn=\"l\"/></a:tabLst><a:defRPr sz=\"{firstSize - (level * 100)}\" b=\"1\" kern=\"1200\">"
            + $"<a:solidFill><a:schemeClr val=\"tx1\"/></a:solidFill><a:latin typeface=\"+mn-lt\"/></a:defRPr></a:lvl{level}pPr>"));
    }

    /// <summary>Gives the XML of a page part with shapes and the elements behind <c>p:clrMap</c> or the layout list.</summary>
    public static string Page(string root, string shapes, string behind, string layouts = "")
    {
        return Open(root) + "<p:cSld>" + Tree + shapes + "</p:spTree></p:cSld>" + (root is "sldMaster" or "notesMaster" ? ClrMap : string.Empty) + layouts + behind + "</p:" + root + ">";
    }

    public static string Master(string textStyles, string shapes = "")
    {
        return Page(
            "sldMaster", shapes, textStyles, "<p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/><p:sldLayoutId id=\"2147483650\" r:id=\"rId2\"/></p:sldLayoutIdLst>");
    }

    public static string Placeholder(string type, string body, int id = 2)
    {
        return $"<p:sp><p:nvSpPr><p:cNvPr id=\"{id}\" name=\"S{id}\"/><p:cNvSpPr/><p:nvPr>{(type.Length == 0 ? string.Empty : "<p:ph type=\"" + type + "\"/>")}</p:nvPr></p:nvSpPr><p:spPr/>"
            + "<p:txBody><a:bodyPr/><a:lstStyle/>" + body + "</p:txBody></p:sp>";
    }

    public static string Paragraph(int level, string text)
    {
        return $"<a:p><a:pPr lvl=\"{level}\"/><a:r><a:t>{text}</a:t></a:r></a:p>";
    }

    public static Presentation Load(byte[] package)
    {
        return Presentation.Load(new MemoryStream(package, writable: false), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    public static byte[] Save(Presentation presentation)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    public static byte[] Build(params (string Part, string Xml)[] parts)
    {
        var deck = new RepairDeck();
        foreach ((string part, string xml) in parts)
        {
            _ = deck.With(part, xml);
        }

        return deck.Build().Build();
    }

    public static string Part(byte[] package, string name)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry(name.TrimStart('/'))!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>Gives a child of the root of a part as text without namespace declarations, or null when there is none.</summary>
    public static string? Child(string part, string localName)
    {
        XElement? child = XDocument.Parse(part, LoadOptions2).Root!.Elements().SingleOrDefault(element => element.Name.LocalName == localName);
        return child is null ? null : Describe(child);
    }

    public static string Children(string part)
    {
        return string.Join(' ', XDocument.Parse(part).Root!.Elements().Select(static element => element.Name.LocalName));
    }

    public static Length[] Sizes(Slide slide, string name)
    {
        var shape = (AutoShape)slide.Shapes.Shapes.Single(shape => shape.Name == name);
        return [.. shape.TextBody!.Paragraphs.Select(static paragraph => paragraph.Runs.First().GetEffective().Size)];
    }

    private static System.Xml.Linq.LoadOptions LoadOptions2 => System.Xml.Linq.LoadOptions.PreserveWhitespace;

    private static string Open(string root)
    {
        return "<p:" + root + " xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\" xmlns:x=\"urn:test:x\">";
    }

    private static string Describe(XElement element)
    {
        var text = new StringBuilder();
        _ = text.Append('<').Append(element.Name.LocalName);
        foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
        {
            _ = text.Append(' ').Append(attribute.Name).Append("=\"").Append(attribute.Value).Append('"');
        }

        _ = text.Append('>');
        foreach (XNode node in element.Nodes())
        {
            _ = text.Append(node is XElement child ? Describe(child) : node.ToString());
        }

        return text.Append("</>").ToString();
    }
}
