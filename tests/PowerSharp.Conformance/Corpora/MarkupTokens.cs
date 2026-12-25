// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Conformance.Corpora;

/// <summary>
/// Says which markup a package holds, read without the library. A token is <c>a:glow</c> (an element), <c>a:blip/a:lum</c> (an element in its parent), <c>a:glow@rad</c> (an attribute, also behind an element
/// in its parent) or <c>a:ln@cap=rnd</c> (an attribute with its value).
/// </summary>
internal static class MarkupTokens
{
    // Strict names count as the Transitional ones: the case is the same.
    private static readonly Dictionary<string, string> s_prefixes = new(StringComparer.Ordinal)
    {
        ["http://schemas.openxmlformats.org/drawingml/2006/main"] = "a",
        ["http://purl.oclc.org/ooxml/drawingml/main"] = "a",
        ["http://schemas.openxmlformats.org/presentationml/2006/main"] = "p",
        ["http://purl.oclc.org/ooxml/presentationml/main"] = "p",
        ["http://schemas.openxmlformats.org/officeDocument/2006/relationships"] = "r",
        ["http://purl.oclc.org/ooxml/officeDocument/relationships"] = "r",
        ["http://schemas.openxmlformats.org/drawingml/2006/chart"] = "c",
        ["http://purl.oclc.org/ooxml/drawingml/chart"] = "c",
        ["http://schemas.openxmlformats.org/drawingml/2006/diagram"] = "dgm",
        ["http://schemas.openxmlformats.org/markup-compatibility/2006"] = "mc",
        ["http://schemas.microsoft.com/office/drawing/2010/main"] = "a14",
        ["http://schemas.microsoft.com/office/drawing/2014/main"] = "a16",
        ["http://schemas.microsoft.com/office/drawing/2014/chartex"] = "cx",
        ["http://schemas.microsoft.com/office/drawing/2016/SVG/main"] = "asvg",
        ["http://schemas.microsoft.com/office/drawing/2017/decorative"] = "adec",
        ["http://schemas.microsoft.com/office/drawing/2017/model3d"] = "am3d",
        ["http://schemas.microsoft.com/office/drawing/2018/sketchyshapes"] = "ask",
        ["http://schemas.microsoft.com/office/drawing/2021/livefeed"] = "alf",
        ["http://schemas.microsoft.com/office/powerpoint/2010/main"] = "p14",
        ["http://schemas.microsoft.com/office/powerpoint/2012/main"] = "p15",
        ["http://schemas.microsoft.com/office/powerpoint/2016/slidezoom"] = "pslz",
        ["http://schemas.microsoft.com/office/powerpoint/2016/sectionzoom"] = "psez",
        ["http://schemas.microsoft.com/office/powerpoint/2016/summaryzoom"] = "psuz",
        ["http://schemas.microsoft.com/office/2006/activeX"] = "ax",
        ["http://schemas.microsoft.com/office/powerpoint/2017/3/main"] = "p173",
        ["http://schemas.microsoft.com/office/powerpoint/2023/02/main"] = "p232",
        ["http://schemas.openxmlformats.org/drawingml/2006/compatibility"] = "com",
        ["http://www.w3.org/2003/InkML"] = "inkml",
        ["urn:schemas-microsoft-com:vml"] = "v",
        ["urn:schemas-microsoft-com:office:office"] = "o",
    };

    /// <summary>Gives the XML parts of the presentation in a package.</summary>
    public static IEnumerable<(string Part, XElement Root)> Read(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package, writable: false));
        foreach (ZipArchiveEntry entry in zip.Entries.Where(static entry => entry.FullName.StartsWith("ppt/", StringComparison.Ordinal) && Path.GetExtension(entry.FullName) is ".xml" or ".vml"))
        {
            using Stream stream = entry.Open();
            using var reader = XmlReader.Create(stream, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            XElement root;
            try
            {
                root = XDocument.Load(reader).Root!;
            }
            catch (XmlException)
            {
                // Old VML drawings are not always well-formed, and they hold no case.
                continue;
            }

            yield return (entry.FullName, root);
        }
    }

    /// <summary>Gives the tokens of an element and everything in it.</summary>
    public static void Collect(XElement root, HashSet<string> tokens)
    {
        foreach (XElement element in root.DescendantsAndSelf())
        {
            string name = Name(element.Name);
            tokens.Add(name);
            string? inParent = element.Parent is { } parent ? Name(parent.Name) + "/" + name : null;
            if (inParent is not null)
            {
                tokens.Add(inParent);
            }

            foreach (XAttribute attribute in element.Attributes().Where(static attribute => !attribute.IsNamespaceDeclaration))
            {
                string at = "@" + Name(attribute.Name);
                tokens.Add(name + at);
                if (inParent is not null)
                {
                    tokens.Add(inParent + at);
                }

                if (attribute.Value.Length <= 100)
                {
                    tokens.Add(name + at + "=" + attribute.Value);
                }
            }
        }
    }

    /// <summary>The prefix and the local name; a namespace without a prefix here gives <c>?</c>.</summary>
    public static string Name(XName name)
    {
        return name.NamespaceName.Length == 0 ? name.LocalName : s_prefixes.GetValueOrDefault(name.NamespaceName, "?") + ":" + name.LocalName;
    }
}
