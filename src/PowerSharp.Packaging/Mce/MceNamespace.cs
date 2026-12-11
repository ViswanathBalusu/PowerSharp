// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The names of Markup Compatibility and Extensibility (ECMA-376-3:2015, spec 06 section 6.7): the namespace, its attributes and
/// elements, and the two attributes of the XML namespace that the MCE reader carries (FR-PKG-230, FR-PKG-242).
/// </summary>
internal static class MceNamespace
{
    /// <summary>The MCE namespace; the same for Transitional and Strict documents.</summary>
    public const string Uri = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>The prefix that producers conventionally bind to <see cref="Uri"/>.</summary>
    public const string ConventionalPrefix = "mc";

    /// <summary>The XML namespace, bound to the <c>xml</c> prefix by XML itself.</summary>
    public const string XmlUri = "http://www.w3.org/XML/1998/namespace";

    /// <summary>The local name of <c>mc:Ignorable</c>: prefixes of namespaces whose content a consumer may ignore.</summary>
    public const string Ignorable = "Ignorable";

    /// <summary>The local name of <c>mc:ProcessContent</c>: qualified names of ignorable elements whose content is kept.</summary>
    public const string ProcessContent = "ProcessContent";

    /// <summary>The local name of <c>mc:MustUnderstand</c>: prefixes of namespaces that a consumer has to understand.</summary>
    public const string MustUnderstand = "MustUnderstand";

    /// <summary>The local name of <c>mc:PreserveElements</c>: qualified names of ignorable elements an editor keeps.</summary>
    public const string PreserveElements = "PreserveElements";

    /// <summary>The local name of <c>mc:PreserveAttributes</c>: qualified names of ignorable attributes an editor keeps.</summary>
    public const string PreserveAttributes = "PreserveAttributes";

    /// <summary>The local name of <c>mc:AlternateContent</c>.</summary>
    public const string AlternateContent = "AlternateContent";

    /// <summary>The local name of <c>mc:Choice</c>.</summary>
    public const string Choice = "Choice";

    /// <summary>The local name of <c>mc:Fallback</c>.</summary>
    public const string Fallback = "Fallback";

    /// <summary>The local name of the unqualified <c>Requires</c> attribute of <c>mc:Choice</c>.</summary>
    public const string Requires = "Requires";

    /// <summary>The local name of <c>xml:lang</c>.</summary>
    public const string XmlLang = "lang";

    /// <summary>The local name of <c>xml:space</c>.</summary>
    public const string XmlSpace = "space";

    /// <summary>The local part of a qualified name that stands for every name of a namespace (<c>prefix:*</c>).</summary>
    public const string Wildcard = "*";

    /// <summary>Tells whether a namespace name is the MCE namespace.</summary>
    /// <param name="namespaceUri">The namespace name.</param>
    /// <returns><see langword="true"/> for <see cref="Uri"/>.</returns>
    public static bool IsMce(string? namespaceUri)
    {
        return string.Equals(namespaceUri, Uri, StringComparison.Ordinal);
    }

    /// <summary>Tells whether a character is XML white space (space, tab, carriage return, line feed), which separates the tokens of MCE values.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> for XML white space.</returns>
    public static bool IsXmlWhiteSpace(char c)
    {
        return c is ' ' or '\t' or '\r' or '\n';
    }
}
