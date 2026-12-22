// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Writes the pages of a loaded presentation with the page mappers and <see cref="PageShapeWriters"/>, part by part and without the package saver, and compares each with the XML of the source part
/// (T21.22.03). The relationships of a part are those of its source, with their identifiers, and the images and sounds are where they were.
/// </summary>
internal static class PageRoundTrip
{
    private const string AudioType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/audio";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Loads a package as <see cref="Presentation.Load(Stream, LoadOptions?)"/> does.</summary>
    public static Presentation Load(byte[] package, LoadOptions? options = null)
    {
        return PptxPresentationLoader.Load(new MemoryStream(package, writable: false), DocumentFormat.Pptx, options ?? new LoadOptions());
    }

    /// <summary>Gets the pages that were loaded, with their source, in the order of their parts.</summary>
    public static IReadOnlyList<KeyValuePair<SlideBase, SourcePage>> PagesOf(Presentation presentation)
    {
        return [.. presentation.SourcePackage!.Pages.OrderBy(static page => page.Value.Part.Name.Value, StringComparer.Ordinal)];
    }

    /// <summary>Writes one page, and returns its XML in the Transitional names.</summary>
    /// <param name="page">The page.</param>
    /// <param name="relationships">The relationships of the part that was written, which are those of the source and what the writers added.</param>
    /// <param name="asNewPage">Writes the shapes without what their read kept, as those of a page that was not loaded.</param>
    public static byte[] Write(SlideBase page, out RelationshipCollection relationships, bool asNewPage = false)
    {
        Presentation presentation = page.Presentation!;
        PptxSourcePackage source = presentation.SourcePackage!;
        SourcePage kept = source.Pages[page];
        PartName name = kept.Part.Name;
        relationships = new RelationshipCollection(name);
        foreach (Relationship relationship in kept.Part.Part.Relationships)
        {
            _ = relationships.Add(ToTransitional(relationship.Type), relationship.Target, relationship.TargetMode, relationship.Id);
        }

        RelationshipCollection written = relationships;
        var blips = new RelationshipBlipWriteHost(written, static image => image.PartName is { } part ? PartName.Parse(part) : null);
        var hyperlinks = new RelationshipHyperlinkHost(
            written,
            new HyperlinkPartBindings
            {
                PartOfSlide = slide => source.Pages.TryGetValue(slide, out SourcePage? target) ? target.Part.Name : null,
                AddAudio = sound => written.Where(static r => string.Equals(r.Type, AudioType, StringComparison.Ordinal)).Select(static r => r.ResolvedTarget!.Value).First(),
            });
        var options = new PageWriteOptions
        {
            Layout = kept.Layout,
            BlipHost = blips,
            ShapeTree = new PageShapeWriters(blips, hyperlinks, asNewPage ? null : kept.Readers).ShapeTree,
        };
        using var output = new MemoryStream();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        switch (page)
        {
            case Slide slide:
                SlidePartMapper.Write(slide, output, scope, name.Value, options);
                break;
            case SlideLayout layout:
                SlideLayoutPartMapper.Write(layout, output, scope, name.Value, options);
                break;
            case SlideMaster master:
                SlideMasterPartRelationships plan = SlideMasterPartMapper.PlanRelationships(
                    master,
                    [.. written],
                    name,
                    layout => source.Pages.TryGetValue(layout, out SourcePage? target) ? target.Part.Name : PartName.Parse("/ppt/slideLayouts/new.xml"),
                    written.FirstOrDefault(static r => r.Type.EndsWith("/theme", StringComparison.Ordinal))?.ResolvedTarget ?? PartName.Parse("/ppt/theme/new.xml"));
                SlideMasterPartMapper.Write(master, plan, output, scope, name.Value, options);
                break;
            case NotesSlide notes:
                NotesSlidePartMapper.Write(notes, output, scope, name.Value, options);
                break;
            case NotesMaster notesMaster:
                NotesMasterPartMapper.Write(notesMaster, output, scope, name.Value, options);
                break;
            case HandoutMaster handout:
                HandoutMasterPartMapper.Write(handout, output, scope, name.Value, options);
                break;
            default:
                throw new InvalidOperationException("No mapper for " + page.GetType().Name);
        }

        return output.ToArray();
    }

    /// <summary>Gets the XML of the part that a page was read from.</summary>
    public static XElement ReadSource(SlideBase page)
    {
        using Stream content = page.Presentation!.SourcePackage!.Pages[page].Part.Part.OpenRead();
        XElement root = Parse(content);
        foreach (XElement element in root.DescendantsAndSelf())
        {
            element.Name = XName.Get(element.Name.LocalName, ToTransitional(element.Name.NamespaceName));
            XAttribute[] attributes = [.. element.Attributes()];
            element.ReplaceAttributes(attributes.Select(static a => a.IsNamespaceDeclaration
                ? new XAttribute(a.Name, ToTransitional(a.Value))
                : new XAttribute(XName.Get(a.Name.LocalName, ToTransitional(a.Name.NamespaceName)), ToTransitional(a.Value))));
        }

        return root;
    }

    /// <summary>Writes every page of a presentation and returns every difference from its source part.</summary>
    public static IReadOnlyList<string> FindDifferences(Presentation presentation)
    {
        var differences = new List<string>();
        foreach ((SlideBase page, SourcePage source) in PagesOf(presentation))
        {
            byte[] written = Write(page, out RelationshipCollection relationships);
            XElement expected = ReadSource(page);
            // Write gives no plan of the customer data, which the saver makes with the custom XML parts; its list is checked by the tests of the saver and the properties fixture.
            expected.Element(XName.Get("cSld", P))?.Descendants(XName.Get("custDataLst", P)).Remove();
            AddEmptyBackgroundEffects(expected);
            AddEmptyListStyles(expected);
            XElement actual = Parse(new MemoryStream(written, writable: false));
            RemoveSummaryZoomFallbacks(expected);
            RemoveSummaryZoomFallbacks(actual);
            foreach (string difference in Compare(expected, source.Part.Part.Relationships, actual, relationships))
            {
                differences.Add(source.Part.Name.Value + " " + difference);
            }
        }

        return differences;
    }

    // Write has no edit check of the saver, so it generates the fallback of a summary zoom anew (SR-MED-063). The saver keeps the fallback of an unchanged zoom as it was read.
    private static void RemoveSummaryZoomFallbacks(XElement page)
    {
        XNamespace compatibility = Mc;
        foreach (XElement block in page.Descendants(compatibility + "AlternateContent").ToArray())
        {
            if (block.Elements(compatibility + "Choice").Descendants().Any(static element => element.Name.LocalName == "summaryZm"))
            {
                block.Elements(compatibility + "Fallback").Remove();
            }
        }
    }

    // The writer adds the empty list style that PowerPoint writes to a text body without one (SR-TXT-120); LibreOffice writes none.
    private static void AddEmptyListStyles(XElement page)
    {
        XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
        foreach (XElement body in page.Descendants(XName.Get("txBody", P)).Concat(page.Descendants(drawing + "txBody")).ToArray())
        {
            if (body.Element(drawing + "lstStyle") is null)
            {
                body.Element(drawing + "bodyPr")?.AddAfterSelf(new XElement(drawing + "lstStyle"));
            }
        }
    }

    // The writer adds the empty effect list that PowerPoint writes to a background without effects (SR-FMT-041); LibreOffice writes none.
    private static void AddEmptyBackgroundEffects(XElement page)
    {
        XNamespace drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
        XElement? properties = page.Element(XName.Get("cSld", P))?.Element(XName.Get("bg", P))?.Element(XName.Get("bgPr", P));
        if (properties?.Elements().FirstOrDefault() is { } fill && properties.Element(drawing + "effectLst") is null && properties.Element(drawing + "effectDag") is null)
        {
            fill.AddAfterSelf(new XElement(drawing + "effectLst"));
        }
    }

    /// <summary>
    /// Compares two parts element by element: names, attributes as a set, text and the order of children, each exactly as written. Prefixes, namespace declarations and white space between elements do
    /// not count, a relationship identifier stands for what it leads to, and the Strict names for the Transitional ones.
    /// </summary>
    public static IReadOnlyList<string> Compare(XElement expected, RelationshipCollection expectedRelationships, XElement actual, RelationshipCollection actualRelationships)
    {
        var differences = new List<string>();
        Compare(expected, expectedRelationships, actual, actualRelationships, Short(expected.Name), differences);
        return differences;
    }

    private static void Compare(XElement expected, RelationshipCollection expectedRelationships, XElement actual, RelationshipCollection actualRelationships, string path, List<string> differences)
    {
        if (expected.Name != actual.Name)
        {
            differences.Add(path + ": expected " + Short(expected.Name) + ", actual " + Short(actual.Name));
            return;
        }

        SortedDictionary<string, string> e = Attributes(expected, expectedRelationships);
        SortedDictionary<string, string> a = Attributes(actual, actualRelationships);
        foreach (string key in e.Keys.Union(a.Keys, StringComparer.Ordinal))
        {
            string? left = e.GetValueOrDefault(key);
            string? right = a.GetValueOrDefault(key);
            if (!string.Equals(left, right, StringComparison.Ordinal))
            {
                differences.Add(path + "/@" + key + ": expected " + (left ?? "(absent)") + ", actual " + (right ?? "(absent)"));
            }
        }

        List<XElement> left2 = [.. expected.Elements()];
        List<XElement> right2 = [.. actual.Elements()];
        if (left2.Count == 0 && right2.Count == 0)
        {
            if (!string.Equals(expected.Value, actual.Value, StringComparison.Ordinal))
            {
                differences.Add(path + "/text(): expected \"" + expected.Value + "\", actual \"" + actual.Value + "\"");
            }

            return;
        }

        if (!left2.Select(static x => x.Name).SequenceEqual(right2.Select(static x => x.Name)))
        {
            differences.Add(path + ": expected children " + Names(left2) + ", actual " + Names(right2));
            return;
        }

        for (int i = 0; i < left2.Count; i++)
        {
            string child = path + "/" + Short(left2[i].Name) + "[" + i.ToString(CultureInfo.InvariantCulture) + "]";
            Compare(left2[i], expectedRelationships, right2[i], actualRelationships, child, differences);
        }
    }

    private static SortedDictionary<string, string> Attributes(XElement element, RelationshipCollection relationships)
    {
        var result = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (XAttribute attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                continue;
            }

            string value = attribute.Value;
            if (string.Equals(attribute.Name.NamespaceName, R, StringComparison.Ordinal) && relationships.GetById(value) is { } relationship)
            {
                value = ToTransitional(relationship.Type) + " " + relationship.TargetMode + " " + (relationship.ResolvedTarget?.Value ?? relationship.Target);
            }
            else if (attribute.Name.LocalName is "Ignorable" or "Requires" or "MustUnderstand")
            {
                // Prefixes stand for their namespaces.
                value = string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(prefix => element.GetNamespaceOfPrefix(prefix)?.NamespaceName ?? "?" + prefix).Order(StringComparer.Ordinal));
            }

            result[Short(attribute.Name)] = FromPercent(value);
        }

        return result;
    }

    // ISO/IEC 29500-1 and -4: the namespaces and relationship types of a page part in the two conformance classes.
    private static string ToTransitional(string name)
    {
        return name
            .Replace("http://purl.oclc.org/ooxml/officeDocument/relationships", R, StringComparison.Ordinal)
            .Replace("http://purl.oclc.org/ooxml/presentationml/main", P, StringComparison.Ordinal)
            .Replace("http://purl.oclc.org/ooxml/drawingml/", "http://schemas.openxmlformats.org/drawingml/2006/", StringComparison.Ordinal);
    }

    // A Strict percentage (ST_Percentage, "16.664%") in the 1/1000 percent of the Transitional form; the numbers of the decks have at most three decimals.
    private static string FromPercent(string value)
    {
        return value.EndsWith('%') && decimal.TryParse(value.AsSpan(0, value.Length - 1), NumberStyles.Float, CultureInfo.InvariantCulture, out decimal percent)
            ? decimal.Truncate(percent * 1000).ToString(CultureInfo.InvariantCulture)
            : value;
    }

    private static string Names(List<XElement> elements)
    {
        return "[" + string.Join(" ", elements.Select(static x => Short(x.Name))) + "]";
    }

    private static string Short(XName name)
    {
        return name.NamespaceName switch
        {
            "" => name.LocalName,
            P => "p:" + name.LocalName,
            "http://schemas.openxmlformats.org/drawingml/2006/main" => "a:" + name.LocalName,
            R => "r:" + name.LocalName,
            Mc => "mc:" + name.LocalName,
            "http://schemas.microsoft.com/office/powerpoint/2010/main" => "p14:" + name.LocalName,
            "http://schemas.microsoft.com/office/drawing/2010/main" => "a14:" + name.LocalName,
            _ => "{" + name.NamespaceName + "}" + name.LocalName,
        };
    }

    private static XElement Parse(Stream content)
    {
        using var reader = XmlReader.Create(content, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }
}
