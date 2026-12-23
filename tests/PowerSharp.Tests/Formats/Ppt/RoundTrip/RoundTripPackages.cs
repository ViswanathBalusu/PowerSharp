// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Tests.Formats.Ppt.Document;
using PowerSharp.Tests.Formats.Ppt.Text;

namespace PowerSharp.Tests.Formats.Ppt.RoundTrip;

/// <summary>Writes the packages and records that PowerPoint 2007 and later keep in PPT files.</summary>
internal static class RoundTripPackages
{
    internal const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    internal const string Extensions = "http://schemas.microsoft.com/office/2006/relationships/";
    internal const string Namespaces =
        "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" "
        + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";

    private const string TreeHead =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>";

    private const string ContentTypes =
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
        + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/></Types>";

    internal static byte[] Zip(params (string Name, string Text)[] entries)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", ContentTypes);
            foreach ((string name, string text) in entries)
            {
                Write(zip, name, text);
            }
        }

        return stream.ToArray();
    }

    internal static string Rels(params (string Type, string Target)[] relationships)
    {
        var text = new StringBuilder("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        int id = 1;
        foreach ((string type, string target) in relationships)
        {
            _ = text.Append("<Relationship Id=\"rId").Append(id++).Append("\" Type=\"").Append(type).Append("\" Target=\"").Append(target).Append("\"/>");
        }

        return text.Append("</Relationships>").ToString();
    }

    /// <summary>A RoundTripTheme12Atom.</summary>
    internal static byte[] Theme(string content)
    {
        return PptRecords.Atom(
            0x040E,
            Zip(
                ("_rels/.rels", Rels((Relations + "officeDocument", "theme/theme/themeManager.xml"))),
                ("theme/theme/themeManager.xml", "<a:themeManager " + Namespaces + "/>"),
                ("theme/theme/_rels/themeManager.xml.rels", Rels((Relations + "theme", "theme1.xml"))),
                ("theme/theme/theme1.xml", content)));
    }

    internal static string ThemeXml(string name, string accent1)
    {
        var text = new StringBuilder("<a:theme " + Namespaces + " name=\"" + name + "\"><a:themeElements><a:clrScheme name=\"C\">");
        string[] slots = ["dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink"];
        string[] colors = ["000000", "FFFFFF", "112233", "EEEEEE", accent1, "202020", "303030", "404040", "505050", "606060", "0000FF", "800080"];
        for (int i = 0; i < slots.Length; i++)
        {
            _ = text.Append("<a:" + slots[i] + "><a:srgbClr val=\"" + colors[i] + "\"/></a:" + slots[i] + ">");
        }

        const string Fill = "<a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill>";
        return text.Append("</a:clrScheme><a:fontScheme name=\"F\"><a:majorFont><a:latin typeface=\"Georgia\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont>")
            .Append("<a:minorFont><a:latin typeface=\"Verdana\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme><a:fmtScheme name=\"S\"><a:fillStyleLst>")
            .Append(Fill + Fill + Fill)
            .Append("</a:fillStyleLst><a:lnStyleLst><a:ln w=\"6350\">" + Fill + "</a:ln><a:ln w=\"12700\">" + Fill + "</a:ln><a:ln w=\"19050\">" + Fill + "</a:ln></a:lnStyleLst>")
            .Append("<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>")
            .Append("<a:bgFillStyleLst>" + Fill + Fill + Fill + "</a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>")
            .ToString();
    }

    /// <summary>A RoundTripContentMasterInfo12Atom with a layout that has a title and one content placeholder.</summary>
    internal static byte[] Layout(ushort number, string name, string more = "")
    {
        string xml = "<p:sldLayout " + Namespaces + " preserve=\"1\"><p:cSld name=\"" + name + "\"><p:spTree>" + TreeHead
            + Placeholder(2, "Title 1", "type=\"title\"") + Placeholder(3, "Content 2", "idx=\"1\"") + more
            + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>";
        return Layout(number, ("drs/slideLayouts/slideLayout1.xml", xml));
    }

    internal static byte[] Layout(ushort number, (string Name, string Text) part)
    {
        return PptRecords.Atom(0x041E, Zip(("_rels/.rels", Rels((Relations + "slideLayout", part.Name))), part), number);
    }

    internal static string Placeholder(int id, string name, string marker)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + Number(id) + "\" name=\"" + name + "\"/><p:cNvSpPr/><p:nvPr><p:ph " + marker
            + "/></p:nvPr></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:endParaRPr/></a:p></p:txBody></p:sp>";
    }

    /// <summary>A RoundTripOArtTextStyles12Atom (or the one of notes masters).</summary>
    internal static byte[] TextStyles(string content, ushort type = 0x0423)
    {
        return PptRecords.Atom(
            type,
            Zip(
                ("_rels/.rels", Rels((Relations + "slideMaster", "drs/slideMasters/slideMaster1.xml"))),
                ("drs/slideMasters/slideMaster1.xml", "<p:txStyles " + Namespaces + ">" + content + "</p:txStyles>")));
    }

    /// <summary>The package of a metroBlob.</summary>
    internal static byte[] Metro(string shape, string downRevision = "")
    {
        return Zip(
            ("_rels/.rels", Rels((Extensions + "shapeXml", "drs/shapexml.xml"), (Extensions + "downRev", "drs/downrev.xml"))),
            ("drs/shapexml.xml", shape),
            ("drs/downrev.xml", "<a:downRevStg " + Namespaces + ">" + downRevision + "</a:downRevStg>"));
    }

    internal static byte[] Number32(ushort type, uint value)
    {
        return PptRecords.Atom(type, PptRecords.U32(value));
    }

    /// <summary>A RoundTripContentMasterId12Atom.</summary>
    internal static byte[] LayoutLink(uint master, int number)
    {
        return PptRecords.Atom(0x0422, new ByteWriter().U32(master).U16(number, 0).ToArray());
    }

    private static string Number(int value)
    {
        return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Write(ZipArchive zip, string name, string text)
    {
        using Stream stream = zip.CreateEntry(name).Open();
        stream.Write(Encoding.UTF8.GetBytes(text));
    }
}
