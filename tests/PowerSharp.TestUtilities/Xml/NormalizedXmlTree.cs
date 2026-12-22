// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml.Linq;

namespace PowerSharp.Testing.Harness;

/// <summary>
/// An XML document in the form the semantic diff compares (T36.03.01, spec 36 section 6.1 step 2): elements and attributes are keyed by expanded name, namespace
/// declarations are not attributes, and comments, processing instructions and the XML declaration are not content.
/// </summary>
/// <remarks>
/// What is left out of <see cref="Root"/> is not forgotten: prefixes, declarations, the prolog and the whitespace that was dropped stay readable beside the content, so the
/// diff can say which normalization rule accepted a difference in them (FR-TST-092) instead of passing over it in silence.
/// </remarks>
public sealed class NormalizedXmlTree
{
    internal NormalizedXmlTree(NormalizedXmlElement root, string declaration, IReadOnlyList<string> ignoredMarkup)
    {
        Root = root;
        Declaration = declaration;
        IgnoredMarkup = ignoredMarkup;
    }

    /// <summary>Gets the document element.</summary>
    public NormalizedXmlElement Root { get; }

    /// <summary>Gets the content of the XML declaration as written (for example <c>version="1.0" encoding="UTF-8"</c>), or an empty string when there is none.</summary>
    public string Declaration { get; }

    /// <summary>Gets the comments and processing instructions of the whole document in document order, as markup.</summary>
    public IReadOnlyList<string> IgnoredMarkup { get; }
}

/// <summary>A node of a <see cref="NormalizedXmlTree"/>: an element or a run of text.</summary>
public abstract class NormalizedXmlNode
{
    private protected NormalizedXmlNode(NormalizedXmlElement? parent)
    {
        Parent = parent;
    }

    /// <summary>Gets the parent element, or <see langword="null"/> for the document element.</summary>
    public NormalizedXmlElement? Parent { get; }

    // The hash of the content after normalization. The diff uses it to line up children; it never decides that two nodes are equal.
    internal ulong ContentHash { get; set; }
}

/// <summary>A run of text. Text, CDATA sections and character references that follow each other form one run, also across a comment or processing instruction.</summary>
public sealed class NormalizedXmlText : NormalizedXmlNode
{
    internal NormalizedXmlText(NormalizedXmlElement parent, string value)
        : base(parent)
    {
        Value = value;
    }

    /// <summary>Gets the text.</summary>
    public string Value { get; }
}

/// <summary>One attribute that is not a namespace declaration.</summary>
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "It is an XML attribute, not a .NET attribute.")]
public sealed class NormalizedXmlAttribute
{
    internal NormalizedXmlAttribute(XName name, string value)
    {
        Name = name;
        Value = value;
        Canonical = value;
    }

    /// <summary>Gets the expanded name.</summary>
    public XName Name { get; }

    /// <summary>Gets the value as the XML parser reports it (after attribute-value normalization, before any typed normalization).</summary>
    public string Value { get; }

    // Filled by the diff from the tables of its profile.
    internal XmlValueKind Kind { get; set; }

    internal string Canonical { get; set; }

    internal bool IsSchemaDefault { get; set; }
}

/// <summary>An element with its attributes in document order, its child nodes and the namespace declarations it carries.</summary>
public sealed class NormalizedXmlElement : NormalizedXmlNode
{
    // Most elements have no child or one. A large part has some hundred thousand elements, and their memory decides how long a comparison takes.
    private List<NormalizedXmlNode>? _nodes;

    internal NormalizedXmlElement(
        NormalizedXmlElement? parent,
        XName name,
        string prefix,
        NormalizedXmlAttribute[] attributes,
        KeyValuePair<string, string>[] namespaceDeclarations)
        : base(parent)
    {
        Name = name;
        Prefix = prefix;
        Attributes = attributes;
        NamespaceDeclarations = namespaceDeclarations;
    }

    /// <summary>Gets the expanded name.</summary>
    public XName Name { get; }

    /// <summary>Gets the prefix the document uses for the element, or an empty string.</summary>
    public string Prefix { get; }

    /// <summary>Gets the attributes in document order, without namespace declarations.</summary>
    public IReadOnlyList<NormalizedXmlAttribute> Attributes { get; }

    /// <summary>Gets the namespace declarations on this element, as prefix (empty for the default namespace) and URI, in document order.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> NamespaceDeclarations { get; }

    /// <summary>Gets the child nodes: elements and the text that counts (FR-TST-114).</summary>
    public IReadOnlyList<NormalizedXmlNode> Nodes => _nodes ?? (IReadOnlyList<NormalizedXmlNode>)[];

    /// <summary>Gets the number of characters of whitespace between the children that were dropped as insignificant.</summary>
    public int IgnoredWhitespace { get; internal set; }

    internal List<NormalizedXmlNode> MutableNodes => _nodes ??= new(1);

    /// <summary>Finds an attribute by its expanded name.</summary>
    /// <param name="name">The expanded name.</param>
    /// <returns>The attribute, or <see langword="null"/>.</returns>
    public NormalizedXmlAttribute? Attribute(XName name)
    {
        foreach (NormalizedXmlAttribute attribute in Attributes)
        {
            if (attribute.Name == name)
            {
                return attribute;
            }
        }

        return null;
    }

    /// <summary>Finds the namespace a prefix is bound to at this element.</summary>
    /// <param name="prefix">The prefix; empty for the default namespace.</param>
    /// <returns>The namespace URI, or <see langword="null"/> when the prefix is not bound.</returns>
    public string? ResolvePrefix(string prefix)
    {
        if (string.Equals(prefix, "xml", StringComparison.Ordinal))
        {
            return XNamespace.Xml.NamespaceName;
        }

        for (NormalizedXmlElement? element = this; element is not null; element = element.Parent)
        {
            foreach (KeyValuePair<string, string> declaration in element.NamespaceDeclarations)
            {
                if (string.Equals(declaration.Key, prefix, StringComparison.Ordinal))
                {
                    return declaration.Value;
                }
            }
        }

        return prefix.Length == 0 ? string.Empty : null;
    }

    /// <summary>Gets the name and the attributes, for a message.</summary>
    /// <returns>The start tag with expanded names.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"<{Name}{string.Concat(Attributes.Select(static a => $" {a.Name}=\"{a.Value}\""))}>");
    }
}
