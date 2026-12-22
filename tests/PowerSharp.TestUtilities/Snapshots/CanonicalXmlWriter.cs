// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Testing.Harness;

namespace PowerSharp.Testing.Snapshots;

/// <summary>
/// The canonical writer of the semantic diff, for snapshots (FR-TST-301): attributes sorted by namespace and local name, the prefixes of the normalization tables
/// (<c>ns1</c>, <c>ns2</c> and so on for other namespaces) declared on the root, and two spaces of indentation. The XML declaration, comments and processing
/// instructions are left out. Text is never changed; an element with text is written on one line with all it contains.
/// </summary>
public static class CanonicalXmlWriter
{
    private static readonly XNamespace s_compatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Gives the canonical form of a document. Writing the canonical form again gives the same text.</summary>
    /// <param name="xml">The document.</param>
    /// <returns>The canonical form, ended by one LF.</returns>
    /// <exception cref="System.Xml.XmlException">The document cannot be read.</exception>
    public static string Write(string xml)
    {
        ArgumentNullException.ThrowIfNull(xml);

        // Whitespace between elements is dropped in every vocabulary, else the indentation of a golden file would be content when it is read again.
        NormalizedXmlTree tree = NormalizedXmlReader.Read(new StringReader(xml), static _ => true);
        SortedSet<string> used = new(StringComparer.Ordinal);
        Collect(tree.Root, used);
        Dictionary<string, string> prefixes = new(StringComparer.Ordinal) { [XNamespace.Xml.NamespaceName] = "xml" };
        HashSet<string> taken = new(StringComparer.Ordinal) { "xml" };
        int unknown = 0;
        foreach (string uri in used)
        {
            if (prefixes.ContainsKey(uri))
            {
                continue;
            }

            string shown = NormalizationProfile.Default.Display(XNamespace.Get(uri) + "x");
            string prefix = shown.StartsWith("Q{", StringComparison.Ordinal) ? string.Empty : shown[..shown.IndexOf(':', StringComparison.Ordinal)];
            while (prefix.Length == 0 || !taken.Add(prefix))
            {
                prefix = "ns" + (++unknown).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }

            prefixes.Add(uri, prefix);
        }

        StringBuilder text = new(xml.Length);
        Element(text, tree.Root, prefixes, depth: 0, indent: true);
        return text.Append('\n').ToString();
    }

    private static void Collect(NormalizedXmlElement element, SortedSet<string> used)
    {
        Add(element.Name.NamespaceName);
        foreach (NormalizedXmlAttribute attribute in element.Attributes)
        {
            Add(attribute.Name.NamespaceName);
            if (NamesPrefixes(element, attribute))
            {
                foreach (string token in Tokens(attribute.Value))
                {
                    Add(element.ResolvePrefix(PrefixOf(token)) ?? string.Empty);
                }
            }
        }

        foreach (NormalizedXmlElement child in element.Nodes.OfType<NormalizedXmlElement>())
        {
            Collect(child, used);
        }

        void Add(string uri)
        {
            if (uri.Length > 0)
            {
                used.Add(uri);
            }
        }
    }

    // The attributes of markup compatibility (ECMA-376 part 3) whose values are lists of prefixes or of prefixed names.
    private static bool NamesPrefixes(NormalizedXmlElement element, NormalizedXmlAttribute attribute)
    {
        return attribute.Name.Namespace == s_compatibility
            || (attribute.Name == "Requires" && element.Name == s_compatibility + "Choice");
    }

    private static string[] Tokens(string value)
    {
        return value.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
    }

    private static string PrefixOf(string token)
    {
        int colon = token.IndexOf(':', StringComparison.Ordinal);
        return colon < 0 ? token : token[..colon];
    }

    private static string Renamed(NormalizedXmlElement element, string value, Dictionary<string, string> prefixes)
    {
        return string.Join(' ', Tokens(value)
            .Select(token =>
            {
                string prefix = PrefixOf(token);
                return element.ResolvePrefix(prefix) is { } uri && prefixes.TryGetValue(uri, out string? renamed) ? renamed + token[prefix.Length..] : token;
            })
            .Order(StringComparer.Ordinal));
    }

    private static string Name(XName name, Dictionary<string, string> prefixes)
    {
        return name.NamespaceName.Length == 0 ? name.LocalName : prefixes[name.NamespaceName] + ":" + name.LocalName;
    }

    private static void Element(StringBuilder text, NormalizedXmlElement element, Dictionary<string, string> prefixes, int depth, bool indent)
    {
        string name = Name(element.Name, prefixes);
        text.Append('<').Append(name);
        if (depth == 0)
        {
            foreach ((string uri, string prefix) in prefixes.Where(static p => p.Value != "xml").OrderBy(static p => p.Value, StringComparer.Ordinal))
            {
                text.Append(" xmlns:").Append(prefix).Append("=\"");
                Escape(text, uri);
                text.Append('"');
            }
        }

        foreach (NormalizedXmlAttribute attribute in element.Attributes
            .OrderBy(static a => a.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(static a => a.Name.LocalName, StringComparer.Ordinal))
        {
            text.Append(' ').Append(Name(attribute.Name, prefixes)).Append("=\"");
            Escape(text, NamesPrefixes(element, attribute) ? Renamed(element, attribute.Value, prefixes) : attribute.Value);
            text.Append('"');
        }

        if (element.Nodes.Count == 0)
        {
            text.Append("/>");
            return;
        }

        text.Append('>');
        bool children = indent && !element.Nodes.Any(static n => n is NormalizedXmlText);
        foreach (NormalizedXmlNode node in element.Nodes)
        {
            if (children)
            {
                text.Append('\n').Append(' ', (depth + 1) * 2);
            }

            if (node is NormalizedXmlElement child)
            {
                Element(text, child, prefixes, depth + 1, children);
            }
            else
            {
                Escape(text, ((NormalizedXmlText)node).Value);
            }
        }

        if (children)
        {
            text.Append('\n').Append(' ', depth * 2);
        }

        text.Append("</").Append(name).Append('>');
    }

    // Line ends and tabs as references, so that the normalization of line ends and of trailing white space in golden files cannot change a value.
    private static void Escape(StringBuilder text, string value)
    {
        foreach (char c in value)
        {
            _ = c switch
            {
                '&' => text.Append("&amp;"),
                '<' => text.Append("&lt;"),
                '>' => text.Append("&gt;"),
                '"' => text.Append("&quot;"),
                '\t' => text.Append("&#x9;"),
                '\n' => text.Append("&#xA;"),
                '\r' => text.Append("&#xD;"),
                _ => text.Append(c),
            };
        }
    }
}
