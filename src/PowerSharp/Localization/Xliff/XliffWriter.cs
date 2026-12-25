// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Enhancements;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Values;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Localization;

/// <summary>
/// Writes the segmentation of a deck as an XLIFF 2.1 document (spec 40 FR-ENH-140, TR-ENH-008): the <c>xliff</c> root with the core
/// namespace, one <c>file</c>, a <c>group</c> per slide and per optional group, a <c>unit</c> per translation unit with its
/// <c>originalData</c> and one <c>segment</c> that holds the <c>source</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Content.</b> The source of a unit is built from the text and inline codes of <see cref="InlineCodeMapper"/> (never from
/// <see cref="XliffUnit.Text"/>): text nodes, <c>pc</c> spans and <c>ph</c> placeholders whose <c>dataRefStart</c> or <c>dataRef</c> point at the
/// <c>data</c> entries of the unit. No <c>target</c> is written; <c>trgLang</c> only announces the language that a translation tool
/// should produce. A deck without text gives a file with one empty group, because a file needs a unit or a group. The core namespace of XLIFF 2.1 is the one of XLIFF 2.0, <c>urn:oasis:names:tc:xliff:document:2.0</c>.
/// </para>
/// <para>
/// <b>Languages.</b> <c>srcLang</c> is <see cref="XliffOptions.SourceLanguage"/>; without it, the language tag that most characters of
/// the exported runs declare (ties go to the tag that sorts first), then the language of the core properties of the deck when it is
/// a well-formed tag, then <c>en</c>.
/// </para>
/// <para>
/// <b>Bytes.</b> The output is that of <see cref="SafeXml.CreateWriter"/>: UTF-8 without a byte order mark, the declaration without
/// <c>standalone</c>, nothing indented, so equal decks give equal bytes in every culture. Attributes are written in a fixed order. The
/// <c>file</c> carries <c>xml:space="preserve"</c> so that a tool keeps the white space of the runs. A character that XML 1.0 forbids
/// (a control character in a comment) is written as <c>cp</c>, as XLIFF defines it; an unpaired surrogate becomes U+FFFD.
/// </para>
/// </remarks>
internal static class XliffWriter
{
    internal const string Namespace = "urn:oasis:names:tc:xliff:document:2.0";

    internal const string Version = "2.1";

    private const string FallbackLanguage = "en";
    private const string FileId = "f1";
    private const string EmptyGroupId = "empty";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const char Replacement = '\uFFFD';

    private static readonly SafeXmlWriterOptions s_options = new(WriteDeclaration: true, Standalone: false);

    /// <summary>Writes a deck as XLIFF 2.1.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="output">The stream that receives the document. It is not closed.</param>
    /// <param name="options">The options.</param>
    /// <param name="notesOf">
    /// Returns the notes page of a slide, or <see langword="null"/> for a slide without one; <see langword="null"/> for <see cref="Slide.Notes"/>.
    /// </param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="notesOf"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> cannot be written, or a language tag of <paramref name="options"/> is not a well-formed BCP 47 tag.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The deck has more units than <see cref="EnhancementLimits.MaxXliffUnits"/>, or inline codes nest deeper than
    /// <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/> (PS0511).
    /// </exception>
    internal static void Write(Presentation presentation, Stream output, XliffOptions options, Func<Slide, NotesSlide?>? notesOf = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        if (options.SourceLanguage is { } declaredSource && !LanguageTag.IsWellFormed(declaredSource))
        {
            throw new ArgumentException("The source language is not a well-formed BCP 47 tag.", nameof(options));
        }

        if (options.TargetLanguage is { } declaredTarget && !LanguageTag.IsWellFormed(declaredTarget))
        {
            throw new ArgumentException("The target language is not a well-formed BCP 47 tag.", nameof(options));
        }

        XliffSegmentation segmentation = XliffSegmenter.Segment(presentation, options, notesOf);

        // The content is mapped before the first byte is written, so a deck that breaks a limit leaves the stream untouched.
        var content = new Dictionary<XliffUnit, InlineCodedText>(segmentation.UnitCount);
        foreach (XliffUnit unit in segmentation.EnumerateUnits())
        {
            content.Add(unit, InlineCodeMapper.Map(unit, options));
        }

        string sourceLanguage = options.SourceLanguage ?? DominantLanguage(segmentation) ?? DocumentLanguage(presentation) ?? FallbackLanguage;

        Write(segmentation, content, null, sourceLanguage, options.TargetLanguage, output);
    }

    /// <summary>Writes units with their translations, for <see cref="XliffImporter"/>. Units without a translation are left out.</summary>
    /// <param name="segmentation">The segmentation of the deck.</param>
    /// <param name="content">The content of the units.</param>
    /// <param name="targets">The translations, made of the codes of the units and of copies of them.</param>
    /// <param name="targetLanguage">The language of the translations, a well-formed tag.</param>
    /// <param name="output">The stream that receives the document. It is not closed.</param>
    internal static void WriteTranslations(
        XliffSegmentation segmentation,
        IReadOnlyDictionary<XliffUnit, InlineCodedText> content,
        IReadOnlyDictionary<XliffUnit, IReadOnlyList<InlineNode>> targets,
        string targetLanguage,
        Stream output)
    {
        Write(segmentation, content, targets, DominantLanguage(segmentation) ?? FallbackLanguage, targetLanguage, output);
    }

    private static void Write(
        XliffSegmentation segmentation,
        IReadOnlyDictionary<XliffUnit, InlineCodedText> content,
        IReadOnlyDictionary<XliffUnit, IReadOnlyList<InlineNode>>? targets,
        string sourceLanguage,
        string? targetLanguage,
        Stream output)
    {
        using XmlWriter xml = SafeXml.CreateWriter(output, s_options);
        xml.WriteStartElement("xliff", Namespace);
        xml.WriteAttributeString("xmlns", Namespace);
        xml.WriteAttributeString("version", Version);
        xml.WriteAttributeString("srcLang", sourceLanguage);
        if (targetLanguage is not null)
        {
            xml.WriteAttributeString("trgLang", targetLanguage);
        }

        xml.WriteStartElement("file", Namespace);
        xml.WriteAttributeString("id", FileId);
        xml.WriteAttributeString("xml", "space", XmlNamespace, "preserve");
        foreach (XliffGroup slide in segmentation.Slides)
        {
            WriteGroup(xml, slide, content, targets);
        }

        // A file has to have a unit or a group (XLIFF 2.1 section 4.2.2.2), also when the deck has no text.
        if (segmentation.Slides.Count == 0)
        {
            xml.WriteStartElement("group", Namespace);
            xml.WriteAttributeString("id", EmptyGroupId);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.Flush();
    }

    // The tag that most characters of the exported runs declare; null when no exported run declares a well-formed tag.
    private static string? DominantLanguage(XliffSegmentation segmentation)
    {
        var weights = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var spellings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (XliffUnit unit in segmentation.EnumerateUnits())
        {
            if (unit.Body is not { } body)
            {
                continue;
            }

            foreach (int index in unit.ParagraphIndexes)
            {
                foreach (Run run in body.Paragraphs[index].Runs)
                {
                    if (run.Properties.Language is { } tag && run.Text.Length > 0 && LanguageTag.IsWellFormed(tag))
                    {
                        weights[tag] = weights.GetValueOrDefault(tag) + run.Text.Length;
                        _ = spellings.TryAdd(tag, tag);
                    }
                }
            }
        }

        string? best = null;
        long bestWeight = 0;
        foreach ((string tag, long weight) in weights)
        {
            if (weight > bestWeight || (weight == bestWeight && string.CompareOrdinal(spellings[tag], best) < 0))
            {
                best = spellings[tag];
                bestWeight = weight;
            }
        }

        return best;
    }

    private static string? DocumentLanguage(Presentation presentation)
    {
        string? tag = presentation.ExistingProperties?.Core.Language;
        return tag is not null && LanguageTag.IsWellFormed(tag) ? tag : null;
    }

    private static void WriteGroup(
        XmlWriter xml, XliffGroup group, IReadOnlyDictionary<XliffUnit, InlineCodedText> content, IReadOnlyDictionary<XliffUnit, IReadOnlyList<InlineNode>>? targets)
    {
        xml.WriteStartElement("group", Namespace);
        xml.WriteAttributeString("id", group.Id);
        xml.WriteAttributeString("type", GroupType(group.Kind));
        foreach (XliffUnit unit in group.Units)
        {
            IReadOnlyList<InlineNode>? target = null;
            if (targets is null || targets.TryGetValue(unit, out target))
            {
                WriteUnit(xml, unit, content[unit], target);
            }
        }

        foreach (XliffGroup child in group.Groups)
        {
            WriteGroup(xml, child, content, targets);
        }

        xml.WriteEndElement();
    }

    private static string GroupType(XliffGroupKind kind)
    {
        return kind switch
        {
            XliffGroupKind.Notes => "ps:notes",
            XliffGroupKind.Comments => "ps:comments",
            XliffGroupKind.AltText => "ps:alt-text",
            XliffGroupKind.ChartText => "ps:chart-text",
            _ => "ps:slide",
        };
    }

    private static void WriteUnit(XmlWriter xml, XliffUnit unit, InlineCodedText coded, IReadOnlyList<InlineNode>? target)
    {
        xml.WriteStartElement("unit", Namespace);
        xml.WriteAttributeString("id", unit.Id);
        if (coded.Data.Count > 0)
        {
            xml.WriteStartElement("originalData", Namespace);
            foreach (InlineData data in coded.Data)
            {
                xml.WriteStartElement("data", Namespace);
                xml.WriteAttributeString("id", data.Id);
                WriteText(xml, data.Value);
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        xml.WriteStartElement("segment", Namespace);
        xml.WriteStartElement("source", Namespace);
        WriteNodes(xml, coded.Nodes);
        xml.WriteEndElement();
        if (target is not null)
        {
            xml.WriteStartElement("target", Namespace);
            WriteNodes(xml, target);
            xml.WriteEndElement();
        }

        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    // The depth of the recursion is the nesting of paired codes, which InlineCodeMapper has bounded by the nesting limit.
    private static void WriteNodes(XmlWriter xml, IReadOnlyList<InlineNode> nodes)
    {
        foreach (InlineNode node in nodes)
        {
            if (node is InlineText text)
            {
                WriteText(xml, text.Text);
            }
            else if (node is InlineCode code)
            {
                WriteCode(xml, code);
            }
        }
    }

    // Attribute order: id, copyOf, type, subType, canCopy, canDelete, canReorder, the data reference, equivalent text, display text. A flag is
    // written only when it is "no", which is what the default of XLIFF leaves to say.
    private static void WriteCode(XmlWriter xml, InlineCode code)
    {
        xml.WriteStartElement(code.IsPlaceholder ? "ph" : "pc", Namespace);
        xml.WriteAttributeString("id", code.Id);
        if (code.CopyOf is { } copyOf)
        {
            xml.WriteAttributeString("copyOf", copyOf);
        }

        xml.WriteAttributeString("type", code.Type);
        if (code.SubType is { } subType)
        {
            xml.WriteAttributeString("subType", Sanitize(subType));
        }

        if (!code.CanCopy)
        {
            xml.WriteAttributeString("canCopy", "no");
        }

        if (!code.CanDelete)
        {
            xml.WriteAttributeString("canDelete", "no");
        }

        if (!code.CanReorder)
        {
            xml.WriteAttributeString("canReorder", "no");
        }

        if (code.DataRef is { } dataRef)
        {
            xml.WriteAttributeString(code.IsPlaceholder ? "dataRef" : "dataRefStart", dataRef);
        }

        if (code.EquivalentText is { } equivalent)
        {
            xml.WriteAttributeString(code.IsPlaceholder ? "equiv" : "equivStart", Sanitize(equivalent));
        }

        if (code.Display is { } display)
        {
            xml.WriteAttributeString(code.IsPlaceholder ? "disp" : "dispStart", Sanitize(display));
        }

        if (!code.IsPlaceholder)
        {
            WriteNodes(xml, code.Children);
        }

        xml.WriteEndElement();
    }

    // Writes text that may hold a character that XML 1.0 forbids: the character becomes a cp element (XLIFF 2.1 section 4.3.4.2),
    // an unpaired surrogate U+FFFD. Everything else is the writer's escaping.
    private static void WriteText(XmlWriter xml, string text)
    {
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                i++;
                continue;
            }

            if (!IsForbidden(c))
            {
                continue;
            }

            if (i > start)
            {
                xml.WriteString(text.Substring(start, i - start));
            }

            if (char.IsSurrogate(c))
            {
                xml.WriteString(new string(Replacement, 1));
            }
            else
            {
                xml.WriteStartElement("cp", Namespace);
                xml.WriteAttributeString("hex", ((int)c).ToString("X4", CultureInfo.InvariantCulture));
                xml.WriteEndElement();
            }

            start = i + 1;
        }

        if (start < text.Length)
        {
            xml.WriteString(start == 0 ? text : text.Substring(start));
        }
    }

    // An attribute cannot hold a cp element, so a forbidden character is replaced.
    private static string Sanitize(string value)
    {
        StringBuilder? builder = null;
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                _ = builder?.Append(c).Append(value[i + 1]);
                i++;
                continue;
            }

            if (IsForbidden(c))
            {
                builder ??= new StringBuilder(value.Length).Append(value, 0, i);
                _ = builder.Append(Replacement);
            }
            else
            {
                _ = builder?.Append(c);
            }
        }

        return builder?.ToString() ?? value;
    }

    // A character that XML 1.0 does not allow, without the surrogates (the callers pair them first).
    internal static bool IsForbidden(char c)
    {
        return (c < ' ' && c is not ('\t' or '\n' or '\r')) || c is '\uFFFE' or '\uFFFF' || char.IsSurrogate(c);
    }
}
