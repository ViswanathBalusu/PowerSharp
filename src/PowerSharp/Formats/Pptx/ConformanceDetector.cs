// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PackagingDetector = PowerSharp.Packaging.Namespaces.ConformanceDetector;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// Determines the conformance class a PPTX-family package was written in, from the namespace and the <c>conformance</c> attribute of the root element
/// of its main part, and names it as the <see cref="OoxmlConformance"/> that <c>Presentation.SourceConformance</c> and
/// <c>PresentationInfo.Conformance</c> report (spec 21 section 4.7, FR-PPTX-181).
/// </summary>
/// <remarks>
/// <para>
/// <b>The rule is the packaging rule.</b> The classification itself is the one of chapter 06 (<see cref="PackagingDetector"/>, FR-PKG-300), so the
/// package layer, the inspection and the reader never disagree: a package is Strict when the root of its main part is in a namespace of the Strict
/// family (<c>http://purl.oclc.org/ooxml/…</c>) or has <c>conformance="strict"</c> (no namespace, compared case-sensitively as the schema's enumeration
/// is); every other package is Transitional. The type of the main document relationship decides only when the main part gives no evidence
/// (missing or not well-formed XML).
/// </para>
/// <para>
/// <b>Never <see cref="OoxmlConformance.AsLoaded"/>, never <see cref="OoxmlConformance.Ecma376First"/>.</b> A package read is Strict or
/// Transitional. A file written for ECMA-376 1st edition has the Transitional namespaces and no <c>conformance</c> attribute, which is also what
/// a Transitional file of the 2016 edition looks like, so it cannot be told apart and reads as Transitional (FR-PPTX-180, FR-PKG-308);
/// <see cref="OoxmlConformance.Ecma376First"/> is a class to write, not one that is detected. <see cref="OoxmlConformance.AsLoaded"/> is a save
/// option and names no class at all.
/// </para>
/// </remarks>
internal static class ConformanceDetector
{
    /// <summary>Classifies a package from the root element of its main part (FR-PPTX-181).</summary>
    /// <param name="rootNamespaceUri">The namespace URI of the root element, or <see langword="null"/> or empty when it has none.</param>
    /// <param name="conformanceAttribute">The value of the <c>conformance</c> attribute of the root element, or <see langword="null"/> when it has none.</param>
    /// <returns><see cref="OoxmlConformance.Strict"/> for a Strict root namespace or <c>conformance="strict"</c>, otherwise <see cref="OoxmlConformance.Transitional"/>.</returns>
    public static OoxmlConformance Classify(string? rootNamespaceUri, string? conformanceAttribute)
    {
        return FromClass(PackagingDetector.Classify(rootNamespaceUri, conformanceAttribute));
    }

    /// <summary>
    /// Reads the root element of a main part and classifies it (FR-PPTX-181). Nothing after the start tag of the root is read, and the stream
    /// is not closed.
    /// </summary>
    /// <param name="mainPart">The content of the main part, positioned at its start.</param>
    /// <param name="scope">The operation, which gives the XML limits and the diagnostics.</param>
    /// <param name="partName">The part name that diagnostics name, or <see langword="null"/>.</param>
    /// <returns>The class, or <see langword="null"/> when the stream has no root element or is not well-formed XML before it, so that it gives no evidence.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mainPart"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The part exceeds an XML limit (PS0511).</exception>
    public static OoxmlConformance? DetectFromMainPart(Stream mainPart, OperationScope scope, string? partName = null)
    {
        return PackagingDetector.DetectFromMainPart(mainPart, scope, partName) is { } detected ? FromClass(detected) : null;
    }

    /// <summary>
    /// Determines the class of an open package (FR-PPTX-181): the root of its main part, and the type of the main document relationship when the
    /// part gives no evidence. The class is detected once per package.
    /// </summary>
    /// <param name="package">The package.</param>
    /// <returns><see cref="OoxmlConformance.Strict"/> or <see cref="OoxmlConformance.Transitional"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="package"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The main part exceeds an XML limit (PS0511).</exception>
    public static OoxmlConformance Detect(OpcPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);
        return FromClass(package.Conformance);
    }

    /// <summary>Names a class of the package layer as the class that the presentation reports.</summary>
    /// <param name="conformance">The class of the package layer.</param>
    /// <returns><see cref="OoxmlConformance.Strict"/> or <see cref="OoxmlConformance.Transitional"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public static OoxmlConformance FromClass(ConformanceClass conformance)
    {
        return conformance switch
        {
            ConformanceClass.Transitional => OoxmlConformance.Transitional,
            ConformanceClass.Strict => OoxmlConformance.Strict,
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The conformance class is not a member of ConformanceClass."),
        };
    }

    /// <summary>
    /// Names the class of the package layer that reads the values of a package of a class: Strict for Strict, Transitional for Transitional and for
    /// the first edition, whose values the Transitional syntax reads (FR-PPTX-027).
    /// </summary>
    /// <param name="conformance">A class that a presentation reports or a save writes, but not <see cref="OoxmlConformance.AsLoaded"/>, which names no class.</param>
    /// <returns>The class of the package layer.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is <see cref="OoxmlConformance.AsLoaded"/> or not a member of <see cref="OoxmlConformance"/>.</exception>
    public static ConformanceClass ToClass(OoxmlConformance conformance)
    {
        return conformance switch
        {
            OoxmlConformance.Transitional or OoxmlConformance.Ecma376First => ConformanceClass.Transitional,
            OoxmlConformance.Strict => ConformanceClass.Strict,
            _ => throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "AsLoaded names no conformance class, and the value is not a member of OoxmlConformance."),
        };
    }
}
