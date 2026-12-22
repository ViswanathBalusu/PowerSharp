// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>Theme files that the tests write themselves.</summary>
internal static class ThemeFiles
{
    public static byte[] Thmx(Theme theme)
    {
        using var stream = new MemoryStream();
        theme.Save(stream);
        return stream.ToArray();
    }

    public static byte[] Xml(Theme theme)
    {
        return FormatSchemeRoundTrip.Write(theme);
    }

    /// <summary>A package with one part, which the root relationships name as the main part.</summary>
    public static byte[] Package((string Name, string ContentType, byte[] Content) part, string main)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", Encoding.UTF8.GetBytes(
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Override PartName=\"/" + part.Name + "\" ContentType=\"" + part.ContentType + "\"/></Types>"));
            Add(zip, "_rels/.rels", Encoding.UTF8.GetBytes(
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" "
                + "Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"" + main + "\"/></Relationships>"));
            Add(zip, part.Name, part.Content);
        }

        return stream.ToArray();
    }

    private static void Add(ZipArchive zip, string name, byte[] content)
    {
        using Stream entry = zip.CreateEntry(name).Open();
        entry.Write(content);
    }
}
