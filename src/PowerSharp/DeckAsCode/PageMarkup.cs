// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Linq;

namespace PowerSharp.DeckAsCode;

/// <summary>Takes the members of a page file out of the markup of the page, and puts them back.</summary>
internal static class PageMarkup
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly Dictionary<string, string> s_none = [];

    /// <summary>Gets the content type that a page file does not name.</summary>
    public static string ContentTypeOf(CodePageKind kind)
    {
        return "application/vnd.openxmlformats-officedocument." + kind switch
        {
            CodePageKind.Slide => "presentationml.slide+xml",
            CodePageKind.Layout => "presentationml.slideLayout+xml",
            CodePageKind.Master => "presentationml.slideMaster+xml",
            _ => "theme+xml",
        };
    }

    /// <summary>Fills a page file.</summary>
    public static void Take(PageDocumentContract page, XElement root)
    {
        IDictionary<string, string> scope = page.Namespaces ?? s_none;
        var rest = new XElement(root);
        if (page.Kind == CodePageKind.Theme)
        {
            page.Name = rest.Attribute("name")?.Value;
            rest.SetAttributeValue("name", null);
        }
        else
        {
            if (rest.Element(s_p + "cSld") is { } content)
            {
                page.Name = content.Attribute("name")?.Value;
                content.SetAttributeValue("name", null);
                if (content.Element(s_p + "spTree") is { } tree)
                {
                    var code = new ShapeCode(scope);
                    XElement[] shapes = [.. tree.Elements().Where(ShapeCode.IsShape)];
                    page.Shapes = [.. shapes.Select(code.Write)];
                    shapes.Remove();
                }
            }

            if (page.Kind == CodePageKind.Slide && rest.Attribute("show")?.Value == "0")
            {
                page.Hidden = true;
                rest.SetAttributeValue("show", null);
            }
        }

        page.Markup = MarkupText.Write(rest, scope);
        if (MarkupText.Canonical(Build(page, null)) != MarkupText.Canonical(root))
        {
            // An unusual page, such as one with something between its shapes, is kept as it is.
            (page.Name, page.Shapes, page.Hidden) = (null, null, null);
            page.Markup = MarkupText.Write(root, scope);
        }
    }

    /// <summary>Builds the root element of a page.</summary>
    /// <param name="page">The file.</param>
    /// <param name="path">The path of the file for errors, or <see langword="null"/> when it was just written.</param>
    public static XElement Build(PageDocumentContract page, string? path)
    {
        IDictionary<string, string> scope = page.Namespaces ?? s_none;
        XElement root = At(path, "/markup", () => MarkupText.Read(page.Markup, scope));
        Declare(root, scope);
        if (page.Name is { } name)
        {
            _ = At(path, "/name", () => XmlConvert.VerifyXmlChars(name));
        }

        if (page.Kind == CodePageKind.Theme)
        {
            Set(root, "name", page.Name);
            return root;
        }

        XElement? content = root.Element(s_p + "cSld");
        if (page.Name is not null && content is not null)
        {
            Set(content, "name", page.Name);
        }

        if (page.Hidden is { } hidden)
        {
            root.SetAttributeValue("show", hidden ? "0" : null);
        }

        if (page.Shapes is { Count: > 0 } shapes)
        {
            XElement tree = content?.Element(s_p + "spTree") ?? throw DeckAsCodeException.Create(path, "/shapes", "The markup has no p:spTree that the shapes belong into.");
            var code = new ShapeCode(scope);
            var elements = new XElement[shapes.Count];
            for (int i = 0; i < elements.Length; i++)
            {
                elements[i] = At(path, "/shapes/" + i.ToString(CultureInfo.InvariantCulture), () => MarkupText.Verify(code.Read(shapes[i])));
            }

            if (tree.Element(s_p + "grpSpPr") is { } properties)
            {
                properties.AddAfterSelf(elements);
            }
            else
            {
                tree.AddFirst(elements);
            }
        }

        return root;
    }

    /// <summary>Declares the prefixes of a file on the root of its part, which prefixes in the values of attributes need too.</summary>
    public static void Declare(XElement root, IDictionary<string, string> scope)
    {
        foreach ((string prefix, string value) in scope)
        {
            XName name = prefix.Length == 0 ? "xmlns" : XNamespace.Xmlns + prefix;
            if (root.Attribute(name) is null && (prefix.Length > 0 || root.Name.NamespaceName == value))
            {
                root.SetAttributeValue(name, value);
            }
        }
    }

    /// <summary>Runs something that reads text of a file, and says where it is when it is wrong.</summary>
    public static T At<T>(string? path, string pointer, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception exception) when (exception is XmlException or FormatException or ArgumentException or InvalidOperationException or OverflowException)
        {
            throw DeckAsCodeException.Create(path, pointer, exception.Message, exception);
        }
    }

    private static void Set(XElement element, string name, string? value)
    {
        if (value is not null)
        {
            element.SetAttributeValue(name, value);
        }
    }
}

/// <summary>Takes the members of <c>deck.json</c> out of the markup of the presentation, and puts them back.</summary>
internal static class DeckMarkup
{
    private static readonly XNamespace s_p = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XName s_id = XName.Get("id", "http://schemas.openxmlformats.org/officeDocument/2006/relationships");
    private static readonly string[] s_before = ["sldMasterIdLst", "notesMasterIdLst", "handoutMasterIdLst"];

    /// <summary>Fills the file of the deck.</summary>
    public static void Take(DeckDocumentContract deck, XElement root)
    {
        var rest = new XElement(root);
        if (rest.Element(s_p + "sldSz") is { } size && long.TryParse(size.Attribute("cx")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long width)
            && long.TryParse(size.Attribute("cy")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out long height))
        {
            (deck.SlideWidth, deck.SlideHeight) = (width, height);
            size.SetAttributeValue("cx", null);
            size.SetAttributeValue("cy", null);
        }

        if (rest.Element(s_p + "sldIdLst") is { } list)
        {
            deck.Slides = [.. list.Elements(s_p + "sldId").Select(static entry => uint.TryParse(entry.Attribute("id")?.Value, NumberStyles.None, CultureInfo.InvariantCulture, out uint id) ? id : 0)];
            list.Remove();
        }

        string whole = deck.Markup;
        deck.Markup = MarkupText.Write(rest, deck.Namespaces!);
        if (MarkupText.Canonical(Build(deck)) != MarkupText.Canonical(root))
        {
            (deck.SlideWidth, deck.SlideHeight, deck.Slides) = (null, null, null);
            deck.Markup = whole;
        }
    }

    /// <summary>Builds the root element of the presentation part.</summary>
    public static XElement Build(DeckDocumentContract deck)
    {
        IDictionary<string, string> scope = deck.Namespaces ?? new Dictionary<string, string>();
        XElement root = PageMarkup.At(DeckCode.DeckFile, "/markup", () => MarkupText.Read(deck.Markup, scope));
        PageMarkup.Declare(root, scope);
        if (root.Element(s_p + "sldSz") is { } size && deck is { SlideWidth: { } width, SlideHeight: { } height })
        {
            size.SetAttributeValue("cx", width);
            size.SetAttributeValue("cy", height);
        }

        if (deck.Slides is not { } slides)
        {
            return root;
        }

        var list = new XElement(s_p + "sldIdLst");
        for (int i = 0; i < slides.Count; i++)
        {
            string key = DeckCode.KeyOf(CodePageKind.Slide, slides[i]);
            string relationship = (deck.Relationships ?? []).FirstOrDefault(item => item.Page == key)?.Id
                ?? throw DeckAsCodeException.Create(DeckCode.DeckFile, "/slides/" + i.ToString(CultureInfo.InvariantCulture), "No relationship of the deck leads to " + key + ".");
            list.Add(new XElement(s_p + "sldId", new XAttribute("id", slides[i]), new XAttribute(s_id, relationship)));
        }

        if (root.Elements().LastOrDefault(static element => element.Name.Namespace == s_p && s_before.Contains(element.Name.LocalName)) is { } before)
        {
            before.AddAfterSelf(list);
        }
        else
        {
            root.AddFirst(list);
        }

        return root;
    }
}
