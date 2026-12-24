// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Formats.Pptx.Animation;

/// <summary>The names of the transition and timing markup, and what both mappers do with the payload that a page keeps of it (spec 20 sections 5.1 and 5.8).</summary>
internal static class AnimationXml
{
    public const string PowerPoint2010 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    public const string PowerPoint2012 = "http://schemas.microsoft.com/office/powerpoint/2012/main";
    public const string PowerPoint2015 = "http://schemas.microsoft.com/office/powerpoint/2015/09/main";

    /// <summary>The namespaces of the transitions, which the reader understands so that it reads the transition of the choice and not the one of the fallback (SR-ANI-190).</summary>
    public static readonly string[] Namespaces = [PowerPoint2010, PowerPoint2012, PowerPoint2015];

    public static readonly XNamespace P = PptxNames.PresentationMl;
    public static readonly XNamespace A = PptxNames.DrawingMl;
    public static readonly XNamespace R = PptxNames.Relationships;
    public static readonly XNamespace P14 = PowerPoint2010;
    public static readonly XNamespace Mc = PptxNames.MarkupCompatibility;

    private static readonly XmlReaderSettings s_settings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    /// <summary>Reads the text of an element that this library wrote, which declares every prefix it uses.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The element.</returns>
    public static XElement Parse(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), s_settings);
        return XElement.Load(reader, System.Xml.Linq.LoadOptions.PreserveWhitespace);
    }

    /// <summary>Finds the payload of a page that holds one of its two animation elements: the element, or the alternate content around it.</summary>
    /// <param name="page">The page.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The payload with its loaded XML, or <see langword="null"/> when the page has none.</returns>
    public static (PreservedPayload Payload, XElement Xml)? Find(SlideBase page, string localName)
    {
        return FindPayload(page, localName, out XElement? xml) is { } payload ? (payload, xml ?? GraphicDataXml.Load(payload, null)) : null;
    }

    /// <summary>Finds the payload of a page that holds one of its two animation elements, without loading an element on its own.</summary>
    /// <param name="page">The page.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <returns>The payload, or <see langword="null"/> when the page has none.</returns>
    public static PreservedPayload? FindPayload(SlideBase page, string localName)
    {
        return FindPayload(page, localName, out _);
    }

    private static PreservedPayload? FindPayload(SlideBase page, string localName, out XElement? xml)
    {
        xml = null;
        if (!page.HasPreserved)
        {
            return null;
        }

        // A block stands in the gap behind the last child that the file has, which need not be the gap in front of the place of the element, so all payloads of the page are looked at.
        PreservedPayload? element = null;
        foreach (PreservedPayload payload in page.Preserved)
        {
            if (payload.Kind == PreservedKind.AlternateContent && payload.Text!.Contains(localName, StringComparison.Ordinal))
            {
                XElement block = GraphicDataXml.Load(payload, null);
                if (Branches(block).Any(branch => branch.Elements(P + localName).Any()))
                {
                    xml = block;
                    return payload;
                }
            }
            else if (payload.Kind == PreservedKind.Element
                && string.Equals(payload.LocalName, localName, StringComparison.Ordinal)
                && payload.NamespaceUri is { } uri
                && string.Equals(OoxmlNamespaces.ToTransitional(uri), PptxNames.PresentationMl, StringComparison.Ordinal))
            {
                element ??= payload;
            }
        }

        return element;
    }

    /// <summary>Gets the element that markup compatibility selected, or the one of the first branch when it selected none.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="xml">Its XML.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="isResolved">Whether markup compatibility selected a branch.</param>
    /// <returns>The element with every declaration that is in scope, detached, or <see langword="null"/> when the selected branch has none.</returns>
    public static XElement? Select(PreservedPayload payload, XElement xml, string localName, out bool isResolved)
    {
        isResolved = true;
        if (payload.Kind != PreservedKind.AlternateContent)
        {
            return xml;
        }

        int selected = payload.Mce?.SelectedChoice ?? PreservedMceContext.NoChoice;
        isResolved = selected != PreservedMceContext.NoChoice;
        XElement? branch = selected switch
        {
            >= 0 => xml.Elements(Mc + "Choice").ElementAtOrDefault(selected),
            PreservedMceContext.FallbackChoice => xml.Element(Mc + "Fallback"),
            _ => Branches(xml).FirstOrDefault(candidate => candidate.Elements(P + localName).Any()),
        };
        if (branch?.Element(P + localName) is not { } element)
        {
            return null;
        }

        var copy = new XElement(element);
        foreach (XElement ancestor in element.Ancestors())
        {
            foreach (XAttribute declaration in ancestor.Attributes().Where(static attribute => attribute.IsNamespaceDeclaration))
            {
                if (copy.Attribute(declaration.Name) is null)
                {
                    copy.Add(new XAttribute(declaration));
                }
            }
        }

        return copy;
    }

    /// <summary>Gets the namespaces that the branch around an element requires, as <c>prefix=namespace</c> separated by spaces.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="xml">Its XML.</param>
    /// <returns>The requirements; empty for plain markup and for the fallback.</returns>
    public static string RequirementsOf(PreservedPayload payload, XElement xml)
    {
        int selected = payload.Mce?.SelectedChoice ?? PreservedMceContext.NoChoice;
        if (payload.Kind != PreservedKind.AlternateContent || selected == PreservedMceContext.FallbackChoice)
        {
            return string.Empty;
        }

        XElement? choice = xml.Elements(Mc + "Choice").ElementAtOrDefault(Math.Max(0, selected));
        string requires = choice?.Attribute("Requires")?.Value ?? string.Empty;
        return string.Join(' ', requires.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(prefix => (Prefix: prefix, Uri: choice!.GetNamespaceOfPrefix(prefix)?.NamespaceName))
            .Where(static pair => pair.Uri is not null)
            .Select(static pair => pair.Prefix + "=" + pair.Uri));
    }

    /// <summary>Removes the declarations that nothing in an element uses and, for a page, those that its root has. An element with alternate content of its own keeps all others, because prefixes stand in its values.</summary>
    /// <param name="element">The element.</param>
    /// <param name="forPage">Whether the element is written into a page, whose root declares <c>p</c>, <c>a</c> and <c>r</c>.</param>
    public static void TrimDeclarations(XElement element, bool forPage)
    {
        // A timing has thousands of elements, and hardly any of them declares a namespace.
        var used = new HashSet<string>(StringComparer.Ordinal);
        var declarations = new List<XAttribute>();
        foreach (XElement item in element.DescendantsAndSelf())
        {
            _ = used.Add(item.Name.NamespaceName);
            for (XAttribute? attribute = item.FirstAttribute; attribute is not null; attribute = attribute.NextAttribute)
            {
                if (attribute.IsNamespaceDeclaration)
                {
                    declarations.Add(attribute);
                }
                else
                {
                    _ = used.Add(attribute.Name.NamespaceName);
                }
            }
        }

        bool keepsAll = used.Contains(PptxNames.MarkupCompatibility);
        foreach (XAttribute declaration in declarations)
        {
            bool onRoot = forPage && (declaration.Name.LocalName, declaration.Value) is ("p", PptxNames.PresentationMl) or ("a", PptxNames.DrawingMl) or ("r", PptxNames.Relationships);
            if (onRoot || (!keepsAll && ReferenceEquals(declaration.Parent, element) && !used.Contains(declaration.Value)))
            {
                declaration.Remove();
            }
        }
    }

    /// <summary>Wraps an element in alternate content with one choice and a fallback, which declares the namespaces it requires on the choice as PowerPoint does (SR-ANI-192, SR-ANI-194).</summary>
    /// <param name="element">The element of the choice.</param>
    /// <param name="requires">The prefixes and namespaces that the choice requires, in order.</param>
    /// <param name="fallback">The element of the fallback.</param>
    /// <returns>The block.</returns>
    public static XElement Wrap(XElement element, IReadOnlyList<(string Prefix, string Uri)> requires, XElement fallback)
    {
        foreach ((string prefix, string uri) in requires)
        {
            if (element.Attribute(XNamespace.Xmlns + prefix) is { } declaration && declaration.Value == uri)
            {
                declaration.Remove();
            }
        }

        return new XElement(
            Mc + "AlternateContent",
            new XAttribute(XNamespace.Xmlns + "mc", Mc.NamespaceName),
            new XElement(
                Mc + "Choice",
                requires.Select(static pair => new XAttribute(XNamespace.Xmlns + pair.Prefix, pair.Uri)),
                new XAttribute("Requires", string.Join(' ', requires.Select(static pair => pair.Prefix))),
                element),
            new XElement(Mc + "Fallback", fallback));
    }

    private static IEnumerable<XElement> Branches(XElement block)
    {
        return block.Elements(Mc + "Choice").Concat(block.Elements(Mc + "Fallback"));
    }
}
