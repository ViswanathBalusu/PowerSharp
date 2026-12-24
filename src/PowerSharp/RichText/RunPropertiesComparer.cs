// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security;
using System.Text;
using System.Xml;

namespace PowerSharp.RichText;

/// <summary>
/// Structural equality of declared run properties (spec 11 section 6.7, FR-TXT-271 and FR-TXT-273): scalar members by value, fonts and colours
/// by their structural equality, the fill, outline, effects and underline formatting too, hyperlinks by target and action, preserved content (extensions) by canonical XML.
/// Members named in <see cref="Ignored"/> do not count; by default these are the proofing and smart-tag marks.
/// </summary>
internal sealed class RunPropertiesComparer : IEqualityComparer<RunProperties?>
{
    private static readonly XmlReaderSettings s_settings = new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    // In the order of the declaration of the members, which is the order they are compared in.
    private static readonly (string Name, Func<RunProperties, RunProperties, bool> Same)[] s_members =
    [
        (nameof(RunProperties.Size), static (a, b) => a.Size == b.Size),
        (nameof(RunProperties.Bold), static (a, b) => a.Bold == b.Bold),
        (nameof(RunProperties.Italic), static (a, b) => a.Italic == b.Italic),
        (nameof(RunProperties.Underline), static (a, b) => a.Underline == b.Underline && string.Equals(a.UnderlineRawToken, b.UnderlineRawToken, StringComparison.Ordinal)),
        (nameof(RunProperties.Strike), static (a, b) => a.Strike == b.Strike && string.Equals(a.StrikeRawToken, b.StrikeRawToken, StringComparison.Ordinal)),
        (nameof(RunProperties.Caps), static (a, b) => a.Caps == b.Caps && string.Equals(a.CapsRawToken, b.CapsRawToken, StringComparison.Ordinal)),
        (nameof(RunProperties.Spacing), static (a, b) => a.Spacing == b.Spacing),
        (nameof(RunProperties.KerningMinSize), static (a, b) => a.KerningMinSize == b.KerningMinSize),
        (nameof(RunProperties.Baseline), static (a, b) => a.Baseline == b.Baseline),
        (nameof(RunProperties.Language), static (a, b) => string.Equals(a.Language, b.Language, StringComparison.Ordinal)),
        (nameof(RunProperties.AlternateLanguage), static (a, b) => string.Equals(a.AlternateLanguage, b.AlternateLanguage, StringComparison.Ordinal)),
        (nameof(RunProperties.Kumimoji), static (a, b) => a.Kumimoji == b.Kumimoji),
        (nameof(RunProperties.NormalizeHeight), static (a, b) => a.NormalizeHeight == b.NormalizeHeight),
        (nameof(RunProperties.NoProof), static (a, b) => a.NoProof == b.NoProof),
        (nameof(RunProperties.Dirty), static (a, b) => a.Dirty == b.Dirty),
        (nameof(RunProperties.SpellingError), static (a, b) => a.SpellingError == b.SpellingError),
        (nameof(RunProperties.SmartTagClean), static (a, b) => a.SmartTagClean == b.SmartTagClean),
        (nameof(RunProperties.SmartTagId), static (a, b) => a.SmartTagId == b.SmartTagId),
        (nameof(RunProperties.Bookmark), static (a, b) => string.Equals(a.Bookmark, b.Bookmark, StringComparison.Ordinal)),
        (nameof(RunProperties.Latin), static (a, b) => Equals(a.Latin, b.Latin)),
        (nameof(RunProperties.EastAsian), static (a, b) => Equals(a.EastAsian, b.EastAsian)),
        (nameof(RunProperties.ComplexScript), static (a, b) => Equals(a.ComplexScript, b.ComplexScript)),
        (nameof(RunProperties.Symbol), static (a, b) => Equals(a.Symbol, b.Symbol)),
        (nameof(RunProperties.Highlight), static (a, b) => Equals(a.Highlight, b.Highlight)),
        (nameof(RunProperties.ClickHyperlink), static (a, b) => HyperlinkComparer.Instance.Equals(a.ClickHyperlink, b.ClickHyperlink)),
        (nameof(RunProperties.HoverHyperlink), static (a, b) => HyperlinkComparer.Instance.Equals(a.HoverHyperlink, b.HoverHyperlink)),
        (nameof(RunProperties.RightToLeft), static (a, b) => a.RightToLeft == b.RightToLeft),
        (nameof(RunProperties.Fill), static (a, b) => Equals(a.Fill, b.Fill)),
        (nameof(RunProperties.Outline), static (a, b) => Equals(a.Outline, b.Outline)),
        (nameof(RunProperties.Effects), static (a, b) => Equals(a.Effects, b.Effects)),
        (nameof(RunProperties.UnderlineLine), static (a, b) => Equals(a.UnderlineLine, b.UnderlineLine)),
        (nameof(RunProperties.UnderlineFill), static (a, b) => Equals(a.UnderlineFill, b.UnderlineFill)),
    ];

    private RunPropertiesComparer(IReadOnlySet<string> ignored)
    {
        Ignored = ignored;
    }

    /// <summary>Gets the comparer of spec 11 FR-TXT-271, which ignores <c>dirty</c>, <c>err</c>, <c>smtClean</c> and <c>smtId</c>.</summary>
    internal static RunPropertiesComparer Default { get; } = new(ImmutableHashSet.Create(
        StringComparer.Ordinal,
        nameof(RunProperties.Dirty),
        nameof(RunProperties.SpellingError),
        nameof(RunProperties.SmartTagClean),
        nameof(RunProperties.SmartTagId)));

    /// <summary>Gets the names of the properties of <see cref="RunProperties"/> that do not count.</summary>
    internal IReadOnlySet<string> Ignored { get; }

    /// <summary>Makes a comparer that ignores the named properties of <see cref="RunProperties"/>.</summary>
    /// <param name="ignored">Property names, such as <c>Language</c>; empty to compare everything.</param>
    /// <returns>The comparer.</returns>
    /// <exception cref="ArgumentException">A name is not one of a run property.</exception>
    internal static RunPropertiesComparer Ignoring(IEnumerable<string> ignored)
    {
        ArgumentNullException.ThrowIfNull(ignored);
        var names = ignored.ToImmutableHashSet(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (!Array.Exists(s_members, member => string.Equals(member.Name, name, StringComparison.Ordinal)))
            {
                throw new ArgumentException("\"" + name + "\" is not a property of RunProperties.", nameof(ignored));
            }
        }

        return new RunPropertiesComparer(names);
    }

    /// <inheritdoc/>
    public bool Equals(RunProperties? x, RunProperties? y)
    {
        if (x is null || y is null)
        {
            return ReferenceEquals(x, y);
        }

        if (ReferenceEquals(x, y))
        {
            return true;
        }

        foreach ((string name, Func<RunProperties, RunProperties, bool> same) in s_members)
        {
            if (!Ignored.Contains(name) && !same(x, y))
            {
                return false;
            }
        }

        return SamePreserved(x.PreservedOrNull, y.PreservedOrNull);
    }

    /// <summary>Lists the compared properties that differ, in the order of their declaration. Properties that are absent count as declaring nothing.</summary>
    /// <param name="x">The first properties.</param>
    /// <param name="y">The second properties.</param>
    /// <returns>The names of the members of <see cref="RunProperties"/>; what differs only in preserved content is not among them.</returns>
    internal IReadOnlyList<string> DifferencesOf(RunProperties? x, RunProperties? y)
    {
        x ??= new RunProperties();
        y ??= new RunProperties();
        var names = new List<string>();
        foreach ((string name, Func<RunProperties, RunProperties, bool> same) in s_members)
        {
            if (!Ignored.Contains(name) && !same(x, y))
            {
                names.Add(name);
            }
        }

        return names;
    }

    /// <inheritdoc/>
    public int GetHashCode(RunProperties? obj)
    {
        // Only members that are never ignored by default and cheap; equal properties always agree on them.
        return obj is null || Ignored.Count > Default.Ignored.Count
            ? 0
            : HashCode.Combine(obj.Size, obj.Bold, obj.Italic, obj.Language, obj.PreservedOrNull?.Count ?? 0);
    }

    internal static bool SamePreserved(PreservedContent? left, PreservedContent? right)
    {
        int count = left?.Count ?? 0;
        if (count != (right?.Count ?? 0))
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            PreservedPayload a = left![i];
            PreservedPayload b = right![i];
            if (a.IsSameEntryAs(b))
            {
                continue;
            }

            if (a.Anchor != b.Anchor
                || a.Format != b.Format
                || a.Kind != b.Kind
                || !string.Equals(a.NamespaceUri, b.NamespaceUri, StringComparison.Ordinal)
                || !string.Equals(a.LocalName, b.LocalName, StringComparison.Ordinal)
                || !a.Data.Span.SequenceEqual(b.Data.Span)
                || !SameText(a, b))
            {
                return false;
            }
        }

        return true;
    }

    // Equal text is equal content. Else XML elements may differ only in prefixes, attribute order, quoting and namespace declarations.
    private static bool SameText(PreservedPayload a, PreservedPayload b)
    {
        if (string.Equals(a.Text, b.Text, StringComparison.Ordinal))
        {
            return true;
        }

        return a.Kind != PreservedKind.Attribute
            && Canonicalize(a) is { } left
            && Canonicalize(b) is { } right
            && string.Equals(left, right, StringComparison.Ordinal);
    }

    // The expanded names of elements and attributes, the attributes sorted, the values and text escaped; null for text that is not XML.
    private static string? Canonicalize(PreservedPayload payload)
    {
        if (payload.Text is not { } text)
        {
            return null;
        }

        var wrapped = new StringBuilder("<w");
        foreach (PreservedNamespace declaration in payload.Namespaces)
        {
            if (declaration.Prefix is not ("xml" or "xmlns") && declaration.NamespaceUri.Length > 0)
            {
                wrapped.Append(declaration.Prefix.Length == 0 ? " xmlns" : " xmlns:")
                    .Append(declaration.Prefix)
                    .Append("=\"")
                    .Append(SecurityElement.Escape(declaration.NamespaceUri))
                    .Append('"');
            }
        }

        wrapped.Append('>').Append(text).Append("</w>");
        var result = new StringBuilder(text.Length);
        try
        {
            using var reader = XmlReader.Create(new StringReader(wrapped.ToString()), s_settings);
            var attributes = new List<string>();
            while (reader.Read())
            {
                if (reader.Depth == 0)
                {
                    continue;
                }

                switch (reader.NodeType)
                {
                    case XmlNodeType.Element:
                        bool isEmpty = reader.IsEmptyElement;
                        result.Append('<').Append('{').Append(reader.NamespaceURI).Append('}').Append(reader.LocalName);
                        attributes.Clear();
                        while (reader.MoveToNextAttribute())
                        {
                            if (!string.Equals(reader.NamespaceURI, "http://www.w3.org/2000/xmlns/", StringComparison.Ordinal))
                            {
                                attributes.Add(" {" + reader.NamespaceURI + "}" + reader.LocalName + "=\"" + SecurityElement.Escape(reader.Value) + "\"");
                            }
                        }

                        attributes.Sort(StringComparer.Ordinal);
                        foreach (string attribute in attributes)
                        {
                            result.Append(attribute);
                        }

                        // An element written as <a></a> is the same as <a/>.
                        result.Append(isEmpty ? "></>" : ">");
                        break;
                    case XmlNodeType.EndElement:
                        result.Append("</>");
                        break;
                    case XmlNodeType.Text or XmlNodeType.CDATA or XmlNodeType.SignificantWhitespace:
                        result.Append(SecurityElement.Escape(reader.Value));
                        break;
                    default:
                        break;
                }
            }
        }
        catch (XmlException)
        {
            return null;
        }

        return result.ToString();
    }
}
