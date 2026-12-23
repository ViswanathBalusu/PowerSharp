// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Export.Xps.Navigation;

/// <summary>The outline of the document structure part (spec 28 section 6.7, FR-XPS-093): sections at level 1, slides at level 2.</summary>
internal static class DocumentStructureWriter
{
    private const int MaxTitleLength = 255;

    /// <summary>One entry of the outline.</summary>
    /// <param name="Level">The level, 1 or 2.</param>
    /// <param name="Description">The text.</param>
    /// <param name="Target">The URI of the link target.</param>
    public readonly record struct Entry(int Level, string Description, string Target);

    /// <summary>Lists the entries of the exported slides.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="slides">The zero-based indices of the exported slides, in the order of the file.</param>
    /// <param name="targets">The link targets; a slide without one is left out.</param>
    /// <returns>The entries in the order of the outline.</returns>
    public static IReadOnlyList<Entry> Build(Presentation presentation, IReadOnlyList<int> slides, XpsLinkTargets targets)
    {
        var items = new List<(Slide Slide, Entry Entry)>();
        foreach (int index in slides.Distinct())
        {
            if (targets.GetSlideUri(index) is { } uri)
            {
                Slide slide = presentation.Slides[index];
                items.Add((slide, new Entry(1, Title(slide), uri)));
            }
        }

        if (presentation.Sections.Count == 0)
        {
            return [.. items.Select(static item => item.Entry)];
        }

        var entries = new List<Entry>();
        var placed = new HashSet<Slide>();
        foreach (Section section in presentation.Sections)
        {
            var members = new HashSet<Slide>(section.Slides);
            Entry[] children = [.. items.Where(item => members.Contains(item.Slide) && placed.Add(item.Slide)).Select(static item => item.Entry with { Level = 2 })];
            if (children.Length > 0)
            {
                entries.Add(new Entry(1, Clean(section.Name), children[0].Target));
                entries.AddRange(children);
            }
        }

        // A damaged file can have slides outside every section; they stay reachable.
        entries.AddRange(items.Where(item => !placed.Contains(item.Slide)).Select(static item => item.Entry));
        return entries;
    }

    /// <summary>Writes the part.</summary>
    /// <param name="variant">The variant.</param>
    /// <param name="language">The language of the descriptions, as <see cref="FixedPageWriter.NormalizeLanguage"/> takes it.</param>
    /// <param name="entries">The entries; at least one.</param>
    /// <param name="output">The stream of the part.</param>
    public static void Write(XpsVariant variant, string? language, IReadOnlyList<Entry> entries, Stream output)
    {
        string ns = XpsVariantInfo.Get(variant).DocumentStructureNamespace;
        using XmlWriter xml = SafeXml.CreateWriter(output, SafeXmlWriterOptions.Default);
        xml.WriteStartElement("DocumentStructure", ns);
        xml.WriteStartElement("DocumentStructure.Outline", ns);
        xml.WriteStartElement("DocumentOutline", ns);
        xml.WriteAttributeString("xml", "lang", null, FixedPageWriter.NormalizeLanguage(language));
        foreach (Entry entry in entries)
        {
            xml.WriteStartElement("OutlineEntry", ns);
            xml.WriteAttributeString("OutlineLevel", entry.Level.ToString(CultureInfo.InvariantCulture));
            xml.WriteAttributeString("Description", entry.Description);
            xml.WriteAttributeString("OutlineTarget", entry.Target);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.Flush();
    }

    private static string Title(Slide slide)
    {
        string title = Clean(slide.GetTitle() ?? "");
        return title.Length > 0 ? title : "Slide " + slide.Number.ToString(CultureInfo.InvariantCulture);
    }

    // One line of at most 255 characters, without the characters that XML cannot hold.
    private static string Clean(string text)
    {
        var result = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length && result.Length < MaxTitleLength; i++)
        {
            char character = text[i];
            if (char.IsHighSurrogate(character) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = result.Append(character).Append(text[++i]);
            }
            else if (character is '\r' or '\n' or '\t' or '\v' or '\f' or '\u0085' or '\u2028' or '\u2029')
            {
                if (result.Length > 0 && result[^1] != ' ')
                {
                    _ = result.Append(' ');
                }
            }
            else if (XmlConvert.IsXmlChar(character))
            {
                _ = result.Append(character);
            }
        }

        return result.ToString().Trim();
    }
}
