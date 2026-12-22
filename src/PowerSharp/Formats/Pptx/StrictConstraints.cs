// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using PowerSharp.Packaging.Namespaces;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The content that a Transitional document of the PPTX family can hold and a Strict one cannot (spec 21 section 6.9, FR-PPTX-184): what a save as Strict drops with <c>PS2116</c>, or refuses
/// when <see cref="PptxSaveOptions.StrictContent"/> is <see cref="StrictContentPolicy.Fail"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Source.</b> The list is the difference between the schemas of ISO/IEC 29500-4 (Transitional) and ISO/IEC 29500-1 (Strict) for PresentationML, DrawingML, charts, diagrams and the shared
/// types, apart from the values whose syntax alone differs (<see cref="ConformanceValues"/>):
/// </para>
/// <list type="bullet">
/// <item>the attribute <c>spid</c> of <c>p:oleObj</c> and <c>p:control</c>, which names a VML shape;</item>
/// <item>the first-edition form of <c>p:modifyVerifier</c>: its twelve <c>crypt*</c>, <c>algIdExt*</c>, <c>spinCount</c>, <c>saltData</c> and <c>hashData</c> attributes. An element with no other
/// form is dropped as a whole, because an empty one asks for a password that nobody knows;</item>
/// <item><c>p:webPr</c> and <c>p:htmlPubPr</c> of the presentation properties;</item>
/// <item><c>c:legacyDrawingHF</c> of the print settings of a chart;</item>
/// <item>VML and the DrawingML compatibility vocabulary (<see cref="TransitionalOnlyContent.Default"/>): parts, relationships, elements, and the <c>mc:Choice</c> branches that require them. The
/// <c>mc:Fallback</c> of a block that loses its last choice takes the place of the block.</item>
/// </list>
/// <para>
/// <b>Not in the list.</b> Strict requires the picture of a <c>p:oleObj</c>, which Transitional leaves optional. There is nothing to drop, so an object without a picture is written as it is and
/// reported with <c>PS2116</c>, or refused like the rest.
/// </para>
/// </remarks>
internal static class StrictConstraints
{
    private const string Chart = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ModifyVerifier = "modifyVerifier";

    private static readonly FrozenSet<string> s_firstEditionVerifier = FrozenSet.Create(
        StringComparer.Ordinal,
        "algIdExt",
        "algIdExtSource",
        "cryptAlgorithmClass",
        "cryptAlgorithmSid",
        "cryptAlgorithmType",
        "cryptProvider",
        "cryptProviderType",
        "cryptProviderTypeExt",
        "cryptProviderTypeExtSource",
        "hashData",
        "saltData",
        "spinCount");

    private static readonly TransitionalOnlyContent s_registry = TransitionalOnlyContent.Default
        .WithElement("webProperties", PptxNames.PresentationMl, "webPr")
        .WithElement("htmlPublishing", PptxNames.PresentationMl, "htmlPubPr")
        .WithElement("legacyDrawingHF", Chart, "legacyDrawingHF");

    /// <summary>Gets what kind of Transitional-only content an element is.</summary>
    /// <param name="namespaceUri">The Transitional namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict has the element.</returns>
    public static string? FindElement(string namespaceUri, string localName)
    {
        return s_registry.FindElementKind(namespaceUri, localName);
    }

    /// <summary>Gets what kind of Transitional-only content a namespace is, for the <c>Requires</c> of a choice.</summary>
    /// <param name="namespaceUri">The namespace.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict output can hold it.</returns>
    public static string? FindNamespace(string namespaceUri)
    {
        return s_registry.FindNamespaceKind(namespaceUri);
    }

    /// <summary>Gets what kind of Transitional-only content a part is.</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <returns>The kind, or <see langword="null"/> when Strict output can hold the part.</returns>
    public static string? FindPart(string contentType)
    {
        return s_registry.FindContentTypeKind(contentType);
    }

    /// <summary>Tells whether an attribute that is in no namespace exists in Transitional only.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="attribute">The name of the attribute.</param>
    /// <returns><see langword="true"/> when Strict does not have the attribute.</returns>
    public static bool IsTransitionalAttribute(string namespaceUri, string element, string attribute)
    {
        if (!string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            return false;
        }

        return element switch
        {
            "oleObj" or "control" => string.Equals(attribute, "spid", StringComparison.Ordinal),
            ModifyVerifier => s_firstEditionVerifier.Contains(attribute),
            _ => false,
        };
    }

    /// <summary>Tells whether an element is a <c>p:modifyVerifier</c>, which goes when it has the first-edition form only.</summary>
    /// <param name="namespaceUri">The Transitional namespace.</param>
    /// <param name="localName">The local name.</param>
    /// <returns><see langword="true"/> for <c>p:modifyVerifier</c>.</returns>
    public static bool IsModifyVerifier(string namespaceUri, string localName)
    {
        return string.Equals(localName, ModifyVerifier, StringComparison.Ordinal) && string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal);
    }
}
