// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Xml;
using PowerSharp.Equations;

namespace PowerSharp.Formats.Pptx.Omml;

/// <summary>
/// The names that rewritten math uses (spec 19 SR-MTH-057, SR-MTH-058, T19.03.03): the prefixes <c>m</c>, <c>a14</c>, <c>a</c> and <c>mc</c>, each declared on the first element that needs it when no
/// ancestor binds the prefix to the same namespace, which is where PowerPoint declares <c>m</c>.
/// </summary>
/// <remarks>
/// The writers write the Transitional namespaces. In a Strict package the <see cref="ConformanceTranslator"/> puts the Strict math namespace in their place in the finished part, as it does for every other
/// vocabulary, so that preserved math and rewritten math come out alike; the namespace of <c>a14:m</c> has no Strict form.
/// </remarks>
internal static class MathNamespaces
{
    /// <summary>The prefix of Office Math.</summary>
    internal const string MathPrefix = "m";

    /// <summary>The prefix of the DrawingML extensions of 2010, which hold <c>a14:m</c>.</summary>
    internal const string ItemPrefix = "a14";

    /// <summary>The prefix of markup compatibility.</summary>
    internal const string MarkupCompatibilityPrefix = "mc";

    /// <summary>The namespace of markup compatibility.</summary>
    internal const string MarkupCompatibility = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>Starts an element of Office Math.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="localName">The local name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal static void Start(XmlWriter writer, string localName)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartElement(MathPrefix, localName, MathReader.MathNamespace);
    }

    /// <summary>Starts the <c>a14:m</c> element.</summary>
    /// <param name="writer">The writer.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal static void StartItem(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteStartElement(ItemPrefix, MathItem.ElementName, MathItem.ElementNamespace);
    }

    /// <summary>Writes an attribute of Office Math on the open element. All attributes of the vocabulary are qualified.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="localName">The local name.</param>
    /// <param name="value">The value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    internal static void Attribute(XmlWriter writer, string localName, string value)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteAttributeString(MathPrefix, localName, MathReader.MathNamespace, value);
    }
}
