// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// Classifies a package as Strict or Transitional (ECMA-376-1:2016 clause 2, spec 06 section 4.13, FR-PKG-300, FR-PKG-303, FR-PKG-308) and
/// names the value syntax that follows from the class.
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule.</b> A package is Strict when the root element of its main document part is in a Strict namespace, or carries the attribute
/// <c>conformance="strict"</c> (no namespace, the value compared case-sensitively as the schema's enumeration is); otherwise it is Transitional.
/// A Strict namespace is every namespace in the family <c>http://purl.oclc.org/ooxml/</c> (<see cref="OoxmlNamespaces.IsStrictFamily"/>), so a main part of
/// WordprocessingML or SpreadsheetML is classified as well as one of PresentationML. Packages of the 1st edition (ECMA-376:2006) have no Strict
/// namespace and no <c>conformance</c> attribute, and are Transitional (FR-PKG-308); so is a root with <c>conformance="transitional"</c>.
/// </para>
/// <para>
/// <b>The main part</b> is the target of the first internal package relationship of the officeDocument type, in either spelling. When it cannot
/// be read as XML, or does not exist, there is no evidence in the part and the type of that relationship decides: Strict for the Strict spelling,
/// Transitional otherwise. When the part can be read, its root decides, even when the relationship type disagrees, because the value syntax
/// belongs to the content.
/// </para>
/// </remarks>
public static class ConformanceDetector
{
    private const string ConformanceAttribute = "conformance";
    private const string StrictValue = "strict";
    private const string OfficeDocumentName = "officeDocument";

    /// <summary>Classifies a package from the root element of its main part (FR-PKG-300).</summary>
    /// <param name="rootNamespaceUri">The namespace URI of the root element, or <see langword="null"/> or empty when it has none.</param>
    /// <param name="conformanceAttribute">The value of the <c>conformance</c> attribute of the root element, or <see langword="null"/> when it has none.</param>
    /// <returns><see cref="ConformanceClass.Strict"/> for a Strict root namespace or <c>conformance="strict"</c>, otherwise <see cref="ConformanceClass.Transitional"/>.</returns>
    public static ConformanceClass Classify(string? rootNamespaceUri, string? conformanceAttribute)
    {
        return OoxmlNamespaces.IsStrictFamily(rootNamespaceUri) || string.Equals(conformanceAttribute, StrictValue, StringComparison.Ordinal)
            ? ConformanceClass.Strict
            : ConformanceClass.Transitional;
    }

    /// <summary>
    /// Reads the root element of a main part and classifies it (FR-PKG-300). Nothing after the start tag of the root is read.
    /// </summary>
    /// <param name="mainPart">The content of the main part, positioned at its start. The method does not close it.</param>
    /// <param name="scope">The operation, which gives the XML limits and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <returns>The class, or <see langword="null"/> when the stream has no root element or is not well-formed XML before it, so that it gives no evidence.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mainPart"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The part exceeds an XML limit (PS0511).</exception>
    public static ConformanceClass? DetectFromMainPart(Stream mainPart, OperationScope scope, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(mainPart);
        ArgumentNullException.ThrowIfNull(scope);
        try
        {
            using XmlReader reader = SafeXml.CreateReader(mainPart, SafeXmlReaderOptions.Default, scope, partName);
            return reader.MoveToContent() == XmlNodeType.Element
                ? Classify(reader.NamespaceURI, reader.GetAttribute(ConformanceAttribute))
                : null;
        }
        catch (XmlException)
        {
            return null;
        }
        catch (CorruptDocumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// Classifies a package from the type of its main document relationship alone: Strict for the Strict spelling of the officeDocument type,
    /// Transitional for the Transitional spelling and when there is none.
    /// </summary>
    /// <param name="packageRelationships">The package relationships.</param>
    /// <returns>The class that the type implies.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="packageRelationships"/> is <see langword="null"/>.</exception>
    public static ConformanceClass DetectFromRelationships(RelationshipCollection packageRelationships)
    {
        ArgumentNullException.ThrowIfNull(packageRelationships);
        Relationship? main = FindMainRelationship(packageRelationships);
        return main is not null && IsStrictType(main) ? ConformanceClass.Strict : ConformanceClass.Transitional;
    }

    /// <summary>The value syntax that readers pass to the value codecs of chapter 04 for a package of the class (FR-PKG-303).</summary>
    /// <param name="conformance">The conformance class.</param>
    /// <returns><see cref="OoxmlValueSyntax.Strict"/> for Strict, <see cref="OoxmlValueSyntax.Transitional"/> for Transitional.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public static OoxmlValueSyntax GetValueSyntax(ConformanceClass conformance)
    {
        return conformance switch
        {
            ConformanceClass.Transitional => OoxmlValueSyntax.Transitional,
            ConformanceClass.Strict => OoxmlValueSyntax.Strict,
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The conformance class is not a member of ConformanceClass."),
        };
    }

    /// <summary>
    /// Classifies a package: by the root of its main part when that gives evidence, otherwise by the type of the main document relationship
    /// (FR-PKG-300).
    /// </summary>
    /// <param name="packageRelationships">The package relationships.</param>
    /// <param name="openPart">Opens the content of a part, or returns <see langword="null"/> when there is no such part.</param>
    /// <param name="scope">The operation, which gives the XML limits and the diagnostics.</param>
    /// <returns>The class.</returns>
    internal static ConformanceClass Detect(RelationshipCollection packageRelationships, Func<PartName, Stream?> openPart, OperationScope scope)
    {
        Relationship? main = FindMainRelationship(packageRelationships);
        if (main is null)
        {
            return ConformanceClass.Transitional;
        }

        if (main.ResolvedTarget is { } name)
        {
            using Stream? content = openPart(name);
            if (content is not null && DetectFromMainPart(content, scope, name.Value) is { } fromRoot)
            {
                return fromRoot;
            }
        }

        return IsStrictType(main) ? ConformanceClass.Strict : ConformanceClass.Transitional;
    }

    // The first internal package relationship whose type is officeDocument, as the Transitional or the Strict type says it.
    private static Relationship? FindMainRelationship(IEnumerable<Relationship> packageRelationships)
    {
        foreach (Relationship relationship in packageRelationships)
        {
            if (relationship.TargetMode == TargetMode.Internal && IsOfficeDocument(relationship))
            {
                return relationship;
            }
        }

        return null;
    }

    private static bool IsOfficeDocument(Relationship relationship)
    {
        string type = relationship.OriginalType ?? relationship.Type;
        return IsOfficeDocumentType(type, OoxmlNamespaces.TransitionalRelationshipTypePrefix)
            || IsOfficeDocumentType(type, OoxmlNamespaces.StrictRelationshipTypePrefix);
    }

    private static bool IsStrictType(Relationship relationship)
    {
        return IsOfficeDocumentType(relationship.OriginalType ?? relationship.Type, OoxmlNamespaces.StrictRelationshipTypePrefix);
    }

    private static bool IsOfficeDocumentType(string type, string prefix)
    {
        return type.Length == prefix.Length + OfficeDocumentName.Length
            && type.StartsWith(prefix, StringComparison.Ordinal)
            && type.EndsWith(OfficeDocumentName, StringComparison.Ordinal);
    }
}
