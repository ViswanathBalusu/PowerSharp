// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Pptx.Fonts;

/// <summary>The parts that a save adds for the embedded fonts that no part of the source holds.</summary>
internal sealed class EmbeddedFontListPlan
{
    private readonly Dictionary<(EmbeddedFont Font, int Style), PartName> _names = [];

    /// <summary>Gets the parts in the order of their first reference (SR-LYT-006, SR-LYT-016).</summary>
    public List<(PartName Name, IBlobSource Data)> Parts { get; } = [];

    internal void Add(EmbeddedFont font, int style, PartName name, IBlobSource data)
    {
        _names.Add((font, style), name);
        Parts.Add((name, data));
    }

    internal PartName? Find(EmbeddedFont font, int style)
    {
        return _names.TryGetValue((font, style), out PartName name) ? name : null;
    }
}

/// <summary>
/// Maps the embedded font list, <c>p:presentation/p:embeddedFontLst</c>, to <see cref="PresentationFonts.EmbeddedFonts"/> and back (spec 12 SR-LYT-001 to SR-LYT-004, SR-LYT-007, SR-LYT-011).
/// </summary>
/// <remarks>
/// The element of the source also stays with the settings of the presentation as preserved content, and a save writes it as it was while the list is the one that was read. So whatever the model does
/// not hold, such as an entry without its parts, survives. Only a list that was changed is written from the model.
/// </remarks>
internal static class EmbeddedFontListMapper
{
    private const string P = PptxNames.PresentationMl;
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string FontRelationshipType = R + "/font";
    private const string ObfuscatedContentType = "application/vnd.openxmlformats-officedocument.obfuscatedFont";
    private const string EntryName = "embeddedFont";

    // The styles of an entry in schema order, which is that of EmbeddedFont.GetData.
    private static readonly string[] s_styles = ["regular", "bold", "italic", "boldItalic"];

    /// <summary>Reads the entries from the preserved element of the presentation part.</summary>
    /// <param name="context">The read context of the load.</param>
    /// <param name="presentation">The presentation, whose settings hold the preserved content of its part.</param>
    /// <param name="main">The presentation part, whose relationships lead to the font parts.</param>
    /// <param name="findData">Returns the data of a font part, or <see langword="null"/> when the package does not have the part.</param>
    /// <param name="findPart">Returns the part of a name, or <see langword="null"/> when the package has none.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Read(PptxReadContext context, Presentation presentation, OpcPart main, Func<OpcPart, IBlobSource?> findData, Func<PartName, OpcPart?> findPart)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(main);
        ArgumentNullException.ThrowIfNull(findData);
        ArgumentNullException.ThrowIfNull(findPart);
        PreservedPayload? list = presentation.Settings.Preserved?.FirstOrDefault(static payload =>
            payload is { Kind: PreservedKind.Element, LocalName: PptxNames.EmbeddedFontLst, NamespaceUri: P, Element: null, Text: not null });
        if (list is null)
        {
            return;
        }

        using var content = new MemoryStream(Encoding.UTF8.GetBytes(WithNamespaces(list)));
        using PptxPartReader reader = context.OpenStream(content, main.Name.Value);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == EntryName && reader.NamespaceURI == P)
            {
                ReadEntry(context, presentation, main, reader, findData, findPart);
            }
        }
    }

    /// <summary>Plans the parts of the fonts that have data but no relationship yet.</summary>
    /// <param name="fonts">The fonts of the presentation.</param>
    /// <param name="names">The part names of the save.</param>
    /// <returns>The plan.</returns>
    public static EmbeddedFontListPlan Plan(PresentationFonts fonts, PartNameAllocator names)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(names);
        var plan = new EmbeddedFontListPlan();
        if (!fonts.IsAsRead)
        {
            foreach (EmbeddedFont font in fonts.EmbeddedFonts)
            {
                for (int style = 0; style < s_styles.Length; style++)
                {
                    if (font.GetRelationshipId(style) is null && font.GetData(style) is { } data)
                    {
                        plan.Add(font, style, names.Allocate(PartKind.EmbeddedFont), data);
                    }
                }
            }
        }

        return plan;
    }

    /// <summary>Writes the list of a presentation whose fonts are not those that were read, and nothing when it has none.</summary>
    /// <param name="writer">The writer of the presentation part, with <c>p:presentation</c> open.</param>
    /// <param name="fonts">The fonts of the presentation.</param>
    /// <param name="relationships">The relationships of the presentation part in the saved package.</param>
    /// <param name="plan">The plan of the new parts, or <see langword="null"/> when there are none.</param>
    /// <exception cref="InvalidOperationException">A font has data without a part in the plan.</exception>
    public static void Write(PptxXmlWriter writer, PresentationFonts fonts, PresentationPartRelationships relationships, EmbeddedFontListPlan? plan)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(fonts);
        ArgumentNullException.ThrowIfNull(relationships);
        if (fonts.IsAsRead || fonts.EmbeddedFonts.Count == 0)
        {
            return;
        }

        writer.StartElement("p", PptxNames.EmbeddedFontLst);
        foreach (EmbeddedFont font in fonts.EmbeddedFonts)
        {
            writer.StartElement("p", EntryName);
            TextWriteSupport.WriteFont(writer, "p", "font", font.Font);
            for (int style = 0; style < s_styles.Length; style++)
            {
                string? id = font.GetRelationshipId(style);
                if (id is null && font.GetData(style) is not null
                    && (plan?.Find(font, style) is not { } part || !relationships.TryGetId(part, out id)))
                {
                    throw new InvalidOperationException("The relationships of the presentation part were planned without the part of an embedded font.");
                }

                if (id is not null)
                {
                    writer.StartElement("p", s_styles[style]);
                    writer.WriteAttribute("r:id", id);
                    writer.EndElement();
                }
            }

            writer.EndElement();
        }

        writer.EndElement();
    }

    private static void ReadEntry(
        PptxReadContext context,
        Presentation presentation,
        OpcPart main,
        PptxPartReader reader,
        Func<OpcPart, IBlobSource?> findData,
        Func<PartName, OpcPart?> findPart)
    {
        TextFont? font = null;
        string?[] ids = new string?[s_styles.Length];
        string?[] names = new string?[s_styles.Length];
        var data = new IBlobSource?[s_styles.Length];
        bool isObfuscated = false;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (reader.Read() && reader.Depth > depth)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.Depth != depth + 1 || reader.NamespaceURI != P)
                {
                    continue;
                }

                int style = Array.IndexOf(s_styles, reader.LocalName);
                if (style < 0)
                {
                    font ??= reader.LocalName == "font" ? TextReadSupport.ReadFont(context, reader, new PptxValueReader(context, reader)) : null;
                    continue;
                }

                ids[style] = reader.GetAttribute("id", R);
                OpcPart? part = main.Relationships.FirstOrDefault(relationship => relationship.Id == ids[style]) is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } link
                    && StrictNameTranslator.TranslateRelationshipType(link.Type) == FontRelationshipType
                        ? findPart(target)
                        : null;
                names[style] = part?.Name.Value;
                data[style] = part is not null && PptxPartTable.Get(PartKind.EmbeddedFont).ContentTypes.Contains(part.ContentType, StringComparer.OrdinalIgnoreCase) ? findData(part) : null;
                if (data[style] is null)
                {
                    context.Scope.Diagnostics.Report(
                        DiagnosticDescriptors.EmbeddedFontDataUndecodableOrMissing,
                        new DiagnosticLocation(PartName: main.Name.Value),
                        deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"embeddedFont:{presentation.Fonts.EmbeddedFonts.Count}:{style}"));
                }

                isObfuscated |= part is not null && string.Equals(part.ContentType, ObfuscatedContentType, StringComparison.OrdinalIgnoreCase);
            }
        }

        // The schema requires p:font. An entry without it says nothing about any font; it stays in the preserved element.
        if (font is not null)
        {
            presentation.Fonts.LoadEmbeddedFont(new EmbeddedFont(font, data[0], data[1], data[2], data[3], isObfuscated) { RelationshipIds = ids, PartNames = names });
        }
    }

    // The text of a payload uses prefixes that are declared around it.
    private static string WithNamespaces(PreservedPayload payload)
    {
        var text = new StringBuilder("<list");
        foreach (PreservedNamespace declared in payload.Namespaces)
        {
            _ = text.Append(" xmlns").Append(declared.Prefix.Length == 0 ? string.Empty : ":").Append(declared.Prefix).Append("=\"").Append(SecurityElement.Escape(declared.NamespaceUri)).Append('"');
        }

        return text.Append('>').Append(payload.Text).Append("</list>").ToString();
    }
}
