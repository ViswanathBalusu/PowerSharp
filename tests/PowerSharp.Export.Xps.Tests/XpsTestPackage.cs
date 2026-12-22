// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Export.Xps.Tests;

/// <summary>Decks of filled shapes, and the checks of a package that do not use the code under test.</summary>
internal static class XpsTestPackage
{
    public static Presentation Deck(int slides)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < slides; i++)
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            foreach (Shape placeholder in slide.Shapes.Shapes.ToArray())
            {
                _ = slide.Shapes.Shapes.Remove(placeholder);
            }

            for (int j = 0; j <= i; j++)
            {
                _ = slide.Shapes.Shapes.AddAutoShape(
                    PresetShape.Rectangle,
                    new Rect2D(Length.FromPoints(20 + (30 * j)), Length.FromPoints(30 + (10 * i)), Length.FromPoints(25), Length.FromPoints(40)));
            }
        }

        return presentation;
    }

    public static Dictionary<string, byte[]> Read(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        return archive.Entries.ToDictionary(
            e => e.FullName,
            e =>
            {
                using Stream stream = e.Open();
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                return copy.ToArray();
            },
            StringComparer.Ordinal);
    }

    /// <summary>Checks the content types and relationships of the package and returns the number of pages of its document.</summary>
    public static int Check(byte[] package)
    {
        Dictionary<string, byte[]> parts = Read(package);
        XElement types = Load(parts["[Content_Types].xml"]);
        foreach (string name in parts.Keys.Where(n => n != "[Content_Types].xml"))
        {
            string extension = name[(name.LastIndexOf('.') + 1)..];
            bool typed = types.Elements().Any(t => (string?)t.Attribute("Extension") == extension || (string?)t.Attribute("PartName") == "/" + name);
            Assert.IsTrue(typed, "No content type for " + name);
        }

        foreach ((string name, byte[] content) in parts)
        {
            if (name.EndsWith(".rels", StringComparison.Ordinal))
            {
                // "a/b/_rels/c.rels" holds the relationships of "a/b/c".
                string source = name.Replace("_rels/", string.Empty, StringComparison.Ordinal)[..^".rels".Length];
                var baseUri = new Uri("http://package/" + source);
                foreach (XElement relationship in Load(content).Elements())
                {
                    string target = new Uri(baseUri, (string)relationship.Attribute("Target")!).AbsolutePath[1..];
                    Assert.IsTrue(parts.ContainsKey(target), name + " targets the missing part " + target);
                }
            }
            else if (IsMarkup(name))
            {
                XElement root = Load(content);
                if (name.EndsWith(".fpage", StringComparison.Ordinal))
                {
                    CheckReferences(parts, name, root);
                }
            }
        }

        XElement sequence = Load(parts["FixedDocumentSequence.fdseq"]);
        string document = ((string)sequence.Elements().Single().Attribute("Source")!).TrimStart('/');
        List<XElement> pages = [.. Load(parts[document]).Elements()];
        foreach (XElement page in pages)
        {
            var source = new Uri(new Uri("http://package/" + document), (string)page.Attribute("Source")!);
            Assert.AreEqual("FixedPage", Load(parts[source.AbsolutePath[1..]]).Name.LocalName);
        }

        return pages.Count;
    }

    // Every font and image of a page is a part that the page has a relationship to (FR-XPS-016).
    private static void CheckReferences(Dictionary<string, byte[]> parts, string name, XElement page)
    {
        var baseUri = new Uri("http://package/" + name);
        string relationships = name.Insert(name.LastIndexOf('/') + 1, "_rels/") + ".rels";
        HashSet<string> related = parts.TryGetValue(relationships, out byte[]? content)
            ? [.. Load(content).Elements().Select(r => new Uri(baseUri, (string)r.Attribute("Target")!).AbsolutePath[1..])]
            : [];
        foreach (XAttribute attribute in page.Descendants().Attributes().Where(a => a.Name.LocalName is "FontUri" or "ImageSource"))
        {
            string target = new Uri(baseUri, attribute.Value).AbsolutePath[1..];
            Assert.IsTrue(parts.ContainsKey(target), name + " uses the missing part " + attribute.Value);
            Assert.IsTrue(related.Contains(target), name + " has no relationship to " + attribute.Value);
        }
    }

    private static bool IsMarkup(string name)
    {
        return name[(name.LastIndexOf('.') + 1)..] is "xml" or "fdseq" or "fdoc" or "fpage" or "dict" or "struct";
    }

    public static XElement Load(byte[] xml)
    {
        return XDocument.Load(new MemoryStream(xml)).Root!;
    }
}
