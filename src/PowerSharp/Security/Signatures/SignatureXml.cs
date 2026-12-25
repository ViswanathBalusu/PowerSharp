// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>Helpers of the builders that make the XML of a new signature.</summary>
/// <remarks>
/// Every namespace is declared by an attribute of the tree on the element that introduces it, because the canonical form renders the declarations that
/// the tree holds; what is digested is then what the reader of the written part sees.
/// </remarks>
internal static class SignatureXml
{
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The value of the <c>Id</c> of the signature (SR-SEC-010).</summary>
    internal const string SignatureId = "idPackageSignature";

    /// <summary>The reference to the signature, for the <c>Target</c> of properties.</summary>
    internal const string SignatureTarget = "#" + SignatureId;

    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    /// <summary>Appends an element in the XML-DSig namespace.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The element.</returns>
    internal static XmlElement Dsig(XmlNode parent, string name, string? text = null)
    {
        return Append(parent, string.Empty, name, SignatureAlgorithms.DsigNamespace, text);
    }

    /// <summary>Appends an XML-DSig element with an <c>Algorithm</c>.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="name">The local name.</param>
    /// <param name="algorithm">The algorithm identifier.</param>
    /// <returns>The element.</returns>
    internal static XmlElement Algorithm(XmlNode parent, string name, string algorithm)
    {
        XmlElement element = Dsig(parent, name);
        element.SetAttribute("Algorithm", algorithm);
        return element;
    }

    /// <summary>Appends the <c>DigestMethod</c> and the <c>DigestValue</c>.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="digest">The algorithm.</param>
    /// <param name="value">The digest.</param>
    internal static void Digest(XmlNode parent, DigestAlgorithm digest, byte[] value)
    {
        Algorithm(parent, "DigestMethod", digest.Uri);
        Dsig(parent, "DigestValue", Convert.ToBase64String(value));
    }

    /// <summary>Appends an element.</summary>
    /// <param name="parent">The parent.</param>
    /// <param name="prefix">The prefix; empty for the default namespace.</param>
    /// <param name="name">The local name.</param>
    /// <param name="ns">The namespace.</param>
    /// <param name="text">The text, or <see langword="null"/> for none.</param>
    /// <returns>The element.</returns>
    internal static XmlElement Append(XmlNode parent, string prefix, string name, string ns, string? text = null)
    {
        XmlDocument document = parent as XmlDocument ?? parent.OwnerDocument!;
        XmlElement element = document.CreateElement(prefix, name, ns);
        if (!string.IsNullOrEmpty(text))
        {
            element.AppendChild(document.CreateTextNode(text));
        }

        parent.AppendChild(element);
        return element;
    }

    /// <summary>Makes a new document with one element, which declares its namespace.</summary>
    /// <param name="prefix">The prefix; empty for the default namespace.</param>
    /// <param name="name">The local name.</param>
    /// <param name="ns">The namespace.</param>
    /// <returns>The root element. Its document keeps white space and resolves nothing.</returns>
    internal static XmlElement CreateRoot(string prefix, string name, string ns)
    {
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        XmlElement root = Append(document, prefix, name, ns);
        Declare(root);
        return root;
    }

    /// <summary>Declares the namespace of an element on it.</summary>
    /// <param name="element">The element.</param>
    internal static void Declare(XmlElement element)
    {
        XmlDocument document = element.OwnerDocument;
        XmlAttribute declaration = element.Prefix.Length == 0
            ? document.CreateAttribute("xmlns", XmlnsNamespace)
            : document.CreateAttribute("xmlns", element.Prefix, XmlnsNamespace);
        declaration.Value = element.NamespaceURI;
        element.Attributes.Append(declaration);
    }

    /// <summary>Formats a time as UTC with seconds, valid as <c>xsd:dateTime</c> and as the OPC format <c>YYYY-MM-DDThh:mm:ssTZD</c>.</summary>
    /// <param name="time">The time.</param>
    /// <returns>The text.</returns>
    internal static string Time(DateTimeOffset time)
    {
        return time.UtcDateTime.ToString("yyyy'-'MM'-'dd'T'HH':'mm':'ss'Z'", CultureInfo.InvariantCulture);
    }

    /// <summary>Writes the line ends of a text as LF, the line end of XML.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text without CR.</returns>
    /// <remarks>
    /// Canonical XML renders a CR as a character reference. <see cref="System.Security.Cryptography.Xml.SignedXml"/> loses it when it reads the element
    /// again and then rejects a signature that is right, so a new signature holds none.
    /// </remarks>
    internal static string? LineFeeds(string? text)
    {
        return text?.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }

    /// <summary>Tells whether a text consists of characters that XML 1.0 allows.</summary>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when it can be written.</returns>
    internal static bool IsWritable(string text)
    {
        try
        {
            XmlConvert.VerifyXmlChars(text);
            return true;
        }
        catch (XmlException)
        {
            return false;
        }
    }

    /// <summary>
    /// Copies a signature out of a file that holds several into a document of its own, with the namespace declarations and <c>xml:</c> attributes that it
    /// inherits. Canonical XML writes those in scope on the apex element, wherever they were declared, so the copy has the canonical forms of the original.
    /// </summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <returns>The document, whose root is the copy. It resolves nothing.</returns>
    internal static XmlDocument Detach(XmlElement signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        var copy = (XmlElement)document.ImportNode(signature, deep: true);
        for (XmlNode? node = signature.ParentNode; node is XmlElement ancestor; node = ancestor.ParentNode)
        {
            foreach (XmlAttribute attribute in ancestor.Attributes)
            {
                if (attribute.NamespaceURI is XmlnsNamespace or XmlNamespace && !copy.HasAttribute(attribute.LocalName, attribute.NamespaceURI))
                {
                    _ = copy.SetAttributeNode((XmlAttribute)document.ImportNode(attribute, deep: true));
                }
            }
        }

        _ = document.AppendChild(copy);
        return document;
    }
}
