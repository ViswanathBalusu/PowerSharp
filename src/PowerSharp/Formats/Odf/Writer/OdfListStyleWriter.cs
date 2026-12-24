// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Writer;

/// <summary>
/// Makes the automatic list styles of text (spec 23 FR-ODP-380): one <c>text:list-style</c> for each distinct combination of bullet configurations
/// that the lists of a document use, with the nine levels that the list reaches, named <c>L1</c>, <c>L2</c> and so on by the
/// <see cref="AutomaticStyleTable"/> and deduplicated by content.
/// </summary>
/// <remarks>
/// <para>
/// <b>Levels.</b> A level is described by an <see cref="OutlineListLevel"/>, the record that the writer of master text styles uses, so a level is
/// written the same way whether it belongs to the outline style of a master or to the automatic list style of a placeholder: a level of
/// <see cref="OutlineListKind.Bullet"/> or <see cref="OutlineListKind.Number"/> or <see cref="OutlineListKind.None"/> with
/// <c>style:list-level-properties</c> in the label-alignment mode (<c>text:list-tab-stop-position</c> and <c>fo:margin-left</c> at the left margin of the
/// level, <c>fo:text-indent</c> the indent of its first line) and, when the label differs from the text, <c>style:text-properties</c> with the label's
/// typeface, size and color.
/// </para>
/// <para>
/// <b>Which levels.</b> A style holds the levels 1 to the deepest level that the list uses. A level that no paragraph of the list uses, and that lies above
/// the deepest one, is written as <c>text:list-level-style-none</c>: the list nests <c>text:list</c> elements level by level, and a level in the
/// middle that has no paragraph still needs a level style that adds no label.
/// </para>
/// <para>The writer is for one save and is not thread-safe.</para>
/// </remarks>
internal sealed class OdfListStyleWriter
{
    /// <summary>The number of levels of a list: ODF lists nest to the level of the model's levels 0 to 8.</summary>
    public const int Levels = 9;

    private readonly AutomaticStyleTable _styles;

    /// <summary>Initializes a writer that adds its list styles to a table.</summary>
    /// <param name="styles">The automatic styles of the part that the lists are written in.</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is <see langword="null"/>.</exception>
    public OdfListStyleWriter(AutomaticStyleTable styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        _styles = styles;
    }

    /// <summary>Gives the name of the automatic list style that has the given levels, adding the style on the first request.</summary>
    /// <param name="levels">The nine levels, from level 1; <see langword="null"/> for a level that the list does not use. At most nine entries, and the level that an entry describes must be its position plus one.</param>
    /// <returns>The name, for example <c>L1</c>; <see langword="null"/> when no level is given.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="levels"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">There are more than nine entries, or an entry describes another level than its position.</exception>
    public string? GetName(IReadOnlyList<OutlineListLevel?> levels)
    {
        ArgumentNullException.ThrowIfNull(levels);
        if (levels.Count > Levels)
        {
            throw new ArgumentException("A list has at most nine levels.", nameof(levels));
        }

        int deepest = -1;
        for (int i = 0; i < levels.Count; i++)
        {
            if (levels[i] is { } level)
            {
                if (level.Level != i + 1)
                {
                    throw new ArgumentException("An entry must describe the level of its position.", nameof(levels));
                }

                deepest = i;
            }
        }

        if (deepest < 0)
        {
            return null;
        }

        var children = new List<OdfStyleElement>(deepest + 1);
        for (int i = 0; i <= deepest; i++)
        {
            children.Add(BuildLevel(levels[i] ?? new OutlineListLevel(i + 1, OutlineListKind.None, null, null, null, null, 1, null, "0cm", "0cm", null, null, null)));
        }

        return _styles.GetName(AutomaticStyleFamily.List, new AutomaticStyleSpec(children: children));
    }

    /// <summary>Builds the level element of a list style.</summary>
    /// <param name="level">The level.</param>
    /// <returns>The element: <c>text:list-level-style-none</c>, <c>-bullet</c> or <c>-number</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="level"/> is <see langword="null"/>.</exception>
    public static OdfStyleElement BuildLevel(OutlineListLevel level)
    {
        ArgumentNullException.ThrowIfNull(level);
        var attributes = new List<OdfStyleAttribute>
        {
            Attribute(OdfNamespace.Text, "level", level.Level.ToString(CultureInfo.InvariantCulture)),
        };
        var children = new List<OdfStyleElement>();
        string name;
        switch (level.Kind)
        {
            case OutlineListKind.None:
                // ODF has no element for a level without a label: it is a number without a format.
                attributes.Add(Attribute(OdfNamespace.Style, "num-format", string.Empty));
                return Element(OdfNamespace.Text, "list-level-style-number", attributes, children);
            case OutlineListKind.Bullet:
                name = "list-level-style-bullet";
                attributes.Add(Attribute(OdfNamespace.Text, "bullet-char", level.BulletChar ?? string.Empty));
                if (level.RelativeSize is not null)
                {
                    attributes.Add(Attribute(OdfNamespace.Text, "bullet-relative-size", level.RelativeSize));
                }

                break;
            default:
                name = "list-level-style-number";
                if (level.NumPrefix is not null)
                {
                    attributes.Add(Attribute(OdfNamespace.Style, "num-prefix", level.NumPrefix));
                }

                if (level.NumSuffix is not null)
                {
                    attributes.Add(Attribute(OdfNamespace.Style, "num-suffix", level.NumSuffix));
                }

                attributes.Add(Attribute(OdfNamespace.Style, "num-format", level.NumFormat ?? "1"));
                if (level.StartValue != 1)
                {
                    attributes.Add(Attribute(OdfNamespace.Text, "start-value", level.StartValue.ToString(CultureInfo.InvariantCulture)));
                }

                // The size of a number is the font size of its label: text:bullet-relative-size is for bullets only.
                break;
        }

        if (level.LabelBox is { } box)
        {
            children.Add(Element(
                OdfNamespace.Style,
                "list-level-properties",
                [Attribute(OdfNamespace.Text, "space-before", box.SpaceBefore), Attribute(OdfNamespace.Text, "min-label-width", box.LabelWidth)],
                []));
        }
        else
        {
            var alignment = new List<OdfStyleAttribute>
            {
                Attribute(OdfNamespace.Text, "label-followed-by", "listtab"),
                Attribute(OdfNamespace.Text, "list-tab-stop-position", level.MarginLeft),
                Attribute(OdfNamespace.Fo, "text-indent", level.TextIndent),
                Attribute(OdfNamespace.Fo, "margin-left", level.MarginLeft),
            };
            var properties = new List<OdfStyleAttribute> { Attribute(OdfNamespace.Text, "list-level-position-and-space-mode", "label-alignment") };
            children.Add(Element(OdfNamespace.Style, "list-level-properties", properties, [Element(OdfNamespace.Style, "list-level-label-alignment", alignment, [])]));
        }

        if (level.Color is not null || level.FontName is not null || level.LabelFontSize is not null)
        {
            var text = new List<OdfStyleAttribute>();
            if (level.FontName is not null)
            {
                text.Add(Attribute(OdfNamespace.Style, "font-name", level.FontName));
            }

            if (level.LabelFontSize is { } size)
            {
                text.Add(Attribute(OdfNamespace.Fo, "font-size", size));
            }

            if (level.Color is not null)
            {
                text.Add(Attribute(OdfNamespace.Fo, "color", level.Color));
            }

            children.Add(Element(OdfNamespace.Style, "text-properties", text, []));
        }

        return Element(OdfNamespace.Text, name, attributes, children);
    }

    private static OdfStyleAttribute Attribute(OdfNamespace ns, string localName, string value)
    {
        return new OdfStyleAttribute(ns, OdfNamespaces.UriOf(ns)!, localName, OdfNamespaces.PrefixOf(ns)!, value);
    }

    private static OdfStyleElement Element(OdfNamespace ns, string localName, IReadOnlyList<OdfStyleAttribute> attributes, IReadOnlyList<OdfStyleElement> children)
    {
        return new OdfStyleElement(OdfNamespaces.UriOf(ns)!, localName, OdfNamespaces.PrefixOf(ns)!, attributes, children, string.Empty);
    }
}
