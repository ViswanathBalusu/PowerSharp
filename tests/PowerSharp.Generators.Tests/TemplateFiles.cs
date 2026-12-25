// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Generators.Reading;

namespace PowerSharp.Generators.Tests;

/// <summary>The smallest packages that have layouts, written by hand so that they can be wrong, and layouts of a deck that PowerSharp writes.</summary>
internal static class TemplateFiles
{
    private const string Main = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Office = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static LayoutInfo Layout(string name, string type, params PlaceholderInfo[] placeholders)
    {
        return new LayoutInfo(name, type, new ValueList<PlaceholderInfo>(placeholders));
    }

    /// <summary>A template with one master that has the layouts.</summary>
    public static byte[] Package(params LayoutInfo[] layouts)
    {
        return Zip(Parts([layouts]));
    }

    /// <summary>The parts of a template with several masters.</summary>
    public static Dictionary<string, string> Parts(LayoutInfo[][] masters)
    {
        var parts = new Dictionary<string, string>
        {
            ["_rels/.rels"] = Relationships([("rId1", "officeDocument", "ppt/presentation.xml")]),
            ["ppt/presentation.xml"] = $"""<p:presentation xmlns:p="{Main}" xmlns:r="{Office}"><p:sldMasterIdLst>{string.Concat(masters.Select(static (_, i) => $"""<p:sldMasterId id="{i + 1}" r:id="rId{i + 1}"/>"""))}</p:sldMasterIdLst></p:presentation>""",
            ["ppt/_rels/presentation.xml.rels"] = Relationships(masters.Select(static (_, i) => ($"rId{i + 1}", "slideMaster", $"slideMasters/slideMaster{i + 1}.xml"))),
        };
        int number = 0;
        for (int m = 0; m < masters.Length; m++)
        {
            int first = number;
            foreach (LayoutInfo layout in masters[m])
            {
                number++;
                parts[$"ppt/slideLayouts/slideLayout{number}.xml"] = Xml(layout);
            }

            int[] own = [.. Enumerable.Range(first + 1, masters[m].Length)];
            parts[$"ppt/slideMasters/slideMaster{m + 1}.xml"] =
                $"""<p:sldMaster xmlns:p="{Main}" xmlns:r="{Office}"><p:sldLayoutIdLst>{string.Concat(own.Select(static n => $"""<p:sldLayoutId id="{n}" r:id="rId{n}"/>"""))}</p:sldLayoutIdLst></p:sldMaster>""";
            parts[$"ppt/slideMasters/_rels/slideMaster{m + 1}.xml.rels"] = Relationships(own.Select(static n => ($"rId{n}", "slideLayout", $"../slideLayouts/slideLayout{n}.xml")));
        }

        return parts;
    }

    public static byte[] Zip(Dictionary<string, string> parts)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach ((string name, string content) in parts)
            {
                using Stream entry = archive.CreateEntry(name).Open();
                entry.Write(Encoding.UTF8.GetBytes(content));
            }
        }

        return stream.ToArray();
    }

    /// <summary>The bytes of a deck that PowerSharp writes.</summary>
    public static byte[] Save(Presentation deck)
    {
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Potx);
        return stream.ToArray();
    }

    private static string Relationships(IEnumerable<(string Id, string Type, string Target)> items)
    {
        return """<Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">"""
            + string.Concat(items.Select(static item => $"""<Relationship Id="{item.Id}" Type="{Office}/{item.Type}" Target="{item.Target}"/>"""))
            + "</Relationships>";
    }

    private static string Xml(LayoutInfo layout)
    {
        string shapes = string.Concat(layout.Placeholders.Items.Select(static (item, i) =>
            $"""<p:sp><p:nvSpPr><p:cNvPr id="{i + 2}" name="{Escape(item.Name)}"/><p:cNvSpPr/><p:nvPr><p:ph type="{item.Type}" idx="{item.Index}"/></p:nvPr></p:nvSpPr><p:spPr/></p:sp>"""));
        return $"""<p:sldLayout xmlns:p="{Main}" type="{layout.Type}"><p:cSld name="{Escape(layout.Name)}"><p:spTree><p:nvGrpSpPr><p:cNvPr id="1" name=""/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>{shapes}</p:spTree></p:cSld></p:sldLayout>""";
    }

    private static string Escape(string text)
    {
        return System.Security.SecurityElement.Escape(text);
    }
}
