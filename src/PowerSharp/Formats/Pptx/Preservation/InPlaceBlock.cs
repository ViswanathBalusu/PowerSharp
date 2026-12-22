// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.Formats.Pptx.Preservation;

/// <summary>
/// A preserved <c>mc:AlternateContent</c> block whose selected branch the mappers of the part write as well, as <see cref="BranchTrackingXmlWriter"/> needs it: the text to write, the
/// elements of the selected branch to compare what is written with, and what replaces the block when the content was edited (spec 21 section 6.3, write steps 4, 6 and 7).
/// </summary>
internal sealed class InPlaceBlock
{
    private const string MceUri = PptxNames.MarkupCompatibility;

    // The text comes from an XML reader and has no document type declaration.
    private static readonly XmlReaderSettings s_readerSettings = new()
    {
        ConformanceLevel = ConformanceLevel.Fragment,
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        CheckCharacters = false,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    private readonly Action<XmlWriter, string> _regenerate;
    private readonly Action _reportDropped;
    private readonly List<(string Prefix, string NamespaceUri)> _headDeclarations = [];
    private readonly List<XElement> _branch = [];

    /// <summary>Initializes a block.</summary>
    /// <param name="text">The text of the block as it is written, a well-formed element.</param>
    /// <param name="context">A parser context with the declarations that the text needs from outside.</param>
    /// <param name="selectedChoice">The index of the selected <c>mc:Choice</c>, or <see cref="PreservedMceContext.FallbackChoice"/>.</param>
    /// <param name="regenerate">Writes the block with the content of the selected <c>mc:Choice</c> replaced by the XML it is given, without the other branches.</param>
    /// <param name="reportDropped">Reports that branches of the block are lost (PS2112).</param>
    public InPlaceBlock(string text, XmlParserContext context, int selectedChoice, Action<XmlWriter, string> regenerate, Action reportDropped)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(regenerate);
        ArgumentNullException.ThrowIfNull(reportDropped);
        Text = text;
        SelectedChoice = selectedChoice;
        _regenerate = regenerate;
        _reportDropped = reportDropped;
        ReadBranches(context);
    }

    /// <summary>Gets the settings to read back XML that the library captured or wrote itself.</summary>
    public static XmlReaderSettings ReaderSettings => s_readerSettings;

    /// <summary>Gets the text of the block.</summary>
    public string Text { get; }

    /// <summary>Gets the index of the selected <c>mc:Choice</c>, or <see cref="PreservedMceContext.FallbackChoice"/>.</summary>
    public int SelectedChoice { get; }

    /// <summary>Gets the number of elements of the selected branch; a block whose selected branch has none is written as it is.</summary>
    public int ElementCount => _branch.Count;

    /// <summary>Gets the name of the first element of the selected branch, or <see langword="null"/> when it has none.</summary>
    public XName? FirstElement => _branch.Count == 0 ? null : _branch[0].Name;

    /// <summary>Gets the number of branches that are lost when the block is not written as recorded.</summary>
    public int StaleBranchCount { get; private set; }

    /// <summary>
    /// Tells whether elements are those of the selected branch: the same names, attributes and text, whatever their prefixes and the order of their attributes (write step 4).
    /// </summary>
    /// <param name="elements">The elements.</param>
    /// <returns><see langword="true"/> when they are the same, in the same order.</returns>
    public bool IsContent(List<XElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        if (elements.Count != _branch.Count)
        {
            return false;
        }

        for (int i = 0; i < elements.Count; i++)
        {
            if (!AreEqual(elements[i], _branch[i]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether elements have the names of those of the selected branch, in the same order, so that they can be its content after an edit.</summary>
    /// <param name="elements">The elements.</param>
    /// <returns><see langword="true"/> when the names are the same.</returns>
    public bool HasNamesOfContent(List<XElement> elements)
    {
        ArgumentNullException.ThrowIfNull(elements);
        if (elements.Count != _branch.Count)
        {
            return false;
        }

        for (int i = 0; i < elements.Count; i++)
        {
            if (elements[i].Name != _branch[i].Name)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Tells whether the start tags of the block and of the selected branch leave the prefixes in scope as they are, so that XML written for the place of the block can stand inside it.
    /// </summary>
    /// <param name="lookupNamespace">Gives the namespace that a prefix names where the block is written, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when no prefix in scope is declared again for another namespace.</returns>
    public bool KeepsPrefixes(Func<string, string?> lookupNamespace)
    {
        ArgumentNullException.ThrowIfNull(lookupNamespace);
        foreach ((string prefix, string namespaceUri) in _headDeclarations)
        {
            if (lookupNamespace(prefix) is { } bound && !string.Equals(bound, namespaceUri, StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the block with the content of its selected <c>mc:Choice</c> replaced and reports the branches that are lost (write step 6).</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="content">The content as XML.</param>
    public void Regenerate(XmlWriter writer, string content)
    {
        _regenerate(writer, content);
        ReportDropped();
    }

    /// <summary>Reports the branches that are lost with the block, when it had any besides the selected one.</summary>
    public void ReportDropped()
    {
        if (StaleBranchCount > 0)
        {
            _reportDropped();
        }
    }

    // The elements of the selected branch, the declarations on the block and on the branch, and the number of the other branches. The text was read when the block was planned, so it is
    // well-formed here.
    private void ReadBranches(XmlParserContext context)
    {
        using var reader = XmlReader.Create(new StringReader(Text), s_readerSettings, context);
        _ = reader.MoveToContent();
        var block = (XElement)XNode.ReadFrom(reader);
        int choices = 0;
        int fallbacks = 0;
        XElement? selected = null;
        foreach (XElement branch in block.Elements())
        {
            if (!string.Equals(branch.Name.NamespaceName, MceUri, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.Equals(branch.Name.LocalName, "Choice", StringComparison.Ordinal))
            {
                if (choices++ == SelectedChoice)
                {
                    selected = branch;
                }
            }
            else if (string.Equals(branch.Name.LocalName, "Fallback", StringComparison.Ordinal) && fallbacks++ == 0 && SelectedChoice == PreservedMceContext.FallbackChoice)
            {
                selected = branch;
            }
        }

        StaleBranchCount = SelectedChoice >= 0 ? Math.Max(0, choices - 1) + fallbacks : choices;
        if (selected is null)
        {
            return;
        }

        AddDeclarations(block);
        AddDeclarations(selected);
        _branch.AddRange(selected.Elements());
    }

    private void AddDeclarations(XElement element)
    {
        foreach (XAttribute attribute in element.Attributes())
        {
            if (attribute.IsNamespaceDeclaration)
            {
                _headDeclarations.Add((attribute.Name.Namespace == XNamespace.None ? string.Empty : attribute.Name.LocalName, attribute.Value));
            }
        }
    }

    private static bool AreEqual(XElement left, XElement right)
    {
        if (left.Name != right.Name || CountAttributes(left) != CountAttributes(right))
        {
            return false;
        }

        foreach (XAttribute attribute in left.Attributes())
        {
            if (IsCompared(attribute) && !string.Equals(right.Attribute(attribute.Name)?.Value, attribute.Value, StringComparison.Ordinal))
            {
                return false;
            }
        }

        if (!string.Equals(TextOf(left), TextOf(right), StringComparison.Ordinal))
        {
            return false;
        }

        using IEnumerator<XElement> leftChildren = left.Elements().GetEnumerator();
        using IEnumerator<XElement> rightChildren = right.Elements().GetEnumerator();
        while (leftChildren.MoveNext())
        {
            if (!rightChildren.MoveNext() || !AreEqual(leftChildren.Current, rightChildren.Current))
            {
                return false;
            }
        }

        return !rightChildren.MoveNext();
    }

    private static int CountAttributes(XElement element)
    {
        int count = 0;
        foreach (XAttribute attribute in element.Attributes())
        {
            count += IsCompared(attribute) ? 1 : 0;
        }

        return count;
    }

    // Declarations are not content, and the processed view does not show the markup-compatibility attributes of an element: their tokens go to the root of the part.
    private static bool IsCompared(XAttribute attribute)
    {
        return !attribute.IsNamespaceDeclaration && !string.Equals(attribute.Name.NamespaceName, MceUri, StringComparison.Ordinal);
    }

    // The text of an element itself. White space between child elements is not content; the white space of an element without child elements is.
    private static string TextOf(XElement element)
    {
        StringBuilder? text = null;
        foreach (XNode node in element.Nodes())
        {
            if (node is XText part)
            {
                _ = (text ??= new StringBuilder()).Append(part.Value);
            }
        }

        string value = text?.ToString() ?? string.Empty;
        return element.HasElements && string.IsNullOrWhiteSpace(value) ? string.Empty : value;
    }
}
