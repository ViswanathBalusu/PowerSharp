// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Namespaces;

/// <summary>
/// The decision, for one save, whether content is left out because only Transitional allows it, and the report of it (spec 06 section 6.9,
/// FR-PKG-305): format writers ask it before they write an element, a relationship or a part, and the answer is <see langword="true"/> only
/// for Strict output and content that the <see cref="TransitionalOnlyContent"/> registry knows. The first omission of each kind reports
/// <c>PS0660</c> (<c>TransitionalOnlyContentDropped</c>); later omissions of the kind report nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Once per kind.</b> One instance serves one save operation and remembers the kinds it reported, across every part: a deck with VML on twenty
/// slides reports <c>PS0660</c> once for <see cref="TransitionalOnlyContent.VmlKind"/>, with the part and the name of the first thing that was left out
/// as the location and the <c>name</c> argument, and the kind as the <c>kind</c> argument (<see cref="OmittedKinds"/> lists them for a result summary).
/// With <see cref="ConformanceClass.Transitional"/> nothing is omitted or reported, so a format writer has one code path for both classes.
/// </para>
/// <para>
/// <b>What the caller does.</b> A <see langword="true"/> answer tells the writer to write nothing for the content: not the element and its children
/// (<see cref="TrySkipElement"/> does that for an element that is being copied from a reader), not the relationship and not the part. Content that is
/// preserved from a package (spec 01 section 6.4) is asked about with <see cref="ShouldOmitElement"/>, given the namespace name and local name of the
/// payload's root element; a Transitional-only element nested inside an element that is kept is not looked for, because the text of a payload is not parsed here. The instance is not thread-safe.
/// </para>
/// </remarks>
public sealed class TransitionalOnlyOmission
{
    private readonly DiagnosticsReporter _diagnostics;
    private readonly TransitionalOnlyContent _registry;
    private readonly HashSet<string> _reported = new(StringComparer.Ordinal);
    private readonly List<string> _kinds = [];

    /// <summary>Initializes a new instance for one save operation.</summary>
    /// <param name="scope">The operation, which gives the diagnostics.</param>
    /// <param name="conformance">The conformance class that is written; only <see cref="ConformanceClass.Strict"/> omits anything.</param>
    /// <param name="registry">The registry of Transitional-only content, or <see langword="null"/> for <see cref="TransitionalOnlyContent.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="conformance"/> is not a member of <see cref="ConformanceClass"/>.</exception>
    public TransitionalOnlyOmission(OperationScope scope, ConformanceClass conformance, TransitionalOnlyContent? registry = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (!Enum.IsDefined(conformance))
        {
            throw new ArgumentOutOfRangeException(nameof(conformance), conformance, "The value is not a member of ConformanceClass.");
        }

        _diagnostics = scope.Diagnostics;
        _registry = registry ?? TransitionalOnlyContent.Default;
        Conformance = conformance;
    }

    /// <summary>Gets the conformance class that is written.</summary>
    public ConformanceClass Conformance { get; }

    /// <summary>Gets the kinds of content that were left out so far and reported, in the order of their first omission.</summary>
    public IReadOnlyList<string> OmittedKinds => _kinds;

    /// <summary>
    /// Tells whether an element, with its content, is left out of the output, and reports the first omission of its kind. An element is
    /// Transitional-only when it or its namespace is registered; an element in no namespace never is.
    /// </summary>
    /// <param name="namespaceUri">The namespace name of the element; <see langword="null"/> or empty for none.</param>
    /// <param name="localName">The local name of the element.</param>
    /// <param name="partName">The part that is written, for the location of the report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for Strict output and a Transitional-only element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    public bool ShouldOmitElement(string? namespaceUri, string localName, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(localName);
        if (Conformance != ConformanceClass.Strict)
        {
            return false;
        }

        string? kind = _registry.FindElementKind(namespaceUri, localName);
        if (kind is null)
        {
            return false;
        }

        ReportOnce(kind, partName, string.IsNullOrEmpty(namespaceUri) ? localName : "{" + namespaceUri + "}" + localName);
        return true;
    }

    /// <summary>
    /// Tells whether a namespace is Transitional-only, for a value that names one, such as the <c>uri</c> of an <c>a:graphicData</c>, whose content is
    /// then left out with the element, and reports the first omission of its kind.
    /// </summary>
    /// <param name="namespaceUri">The namespace name.</param>
    /// <param name="partName">The part that is written, for the location of the report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for Strict output and a Transitional-only namespace.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public bool ShouldOmitNamespace(string namespaceUri, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        if (Conformance != ConformanceClass.Strict)
        {
            return false;
        }

        string? kind = _registry.FindNamespaceKind(namespaceUri);
        if (kind is null)
        {
            return false;
        }

        ReportOnce(kind, partName, namespaceUri);
        return true;
    }

    /// <summary>Tells whether a relationship is left out because its type only Transitional allows, and reports the first omission of its kind.</summary>
    /// <param name="relationshipType">The relationship type, in either spelling.</param>
    /// <param name="partName">The part that owns the relationship, for the location of the report, or <see langword="null"/> for the package.</param>
    /// <returns><see langword="true"/> for Strict output and a Transitional-only relationship type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationshipType"/> is <see langword="null"/>.</exception>
    public bool ShouldOmitRelationship(string relationshipType, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(relationshipType);
        if (Conformance != ConformanceClass.Strict)
        {
            return false;
        }

        string? kind = _registry.FindRelationshipTypeKind(relationshipType);
        if (kind is null)
        {
            return false;
        }

        ReportOnce(kind, partName, relationshipType);
        return true;
    }

    /// <summary>Tells whether a part is left out because its content type only Transitional allows, and reports the first omission of its kind.</summary>
    /// <param name="contentType">The content type of the part.</param>
    /// <param name="partName">The name of the part, for the location of the report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for Strict output and a Transitional-only content type.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contentType"/> is <see langword="null"/>.</exception>
    public bool ShouldOmitPart(string contentType, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        if (Conformance != ConformanceClass.Strict)
        {
            return false;
        }

        string? kind = _registry.FindContentTypeKind(contentType);
        if (kind is null)
        {
            return false;
        }

        ReportOnce(kind, partName, contentType);
        return true;
    }

    /// <summary>
    /// Skips the element that the reader is on, with all its content, when it is Transitional-only, for a format writer that copies the content of a
    /// reader to its output. The reader is then on the node that follows the element, as after <see cref="XmlReader.Skip"/>: the caller looks at that
    /// node before it reads again.
    /// </summary>
    /// <param name="reader">The reader, on the start tag of an element, or anywhere else.</param>
    /// <param name="partName">The part that is written, for the location of the report, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the element was skipped; <see langword="false"/> and the reader unmoved when it is kept or the reader is not on an element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reader"/> is <see langword="null"/>.</exception>
    public bool TrySkipElement(XmlReader reader, string? partName = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        if (reader.NodeType != XmlNodeType.Element || !ShouldOmitElement(reader.NamespaceURI, reader.LocalName, partName))
        {
            return false;
        }

        reader.Skip();
        return true;
    }

    private void ReportOnce(string kind, string? partName, string name)
    {
        if (!_reported.Add(kind))
        {
            return;
        }

        _kinds.Add(kind);
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.TransitionalOnlyContentDropped;
        if (!_diagnostics.IsEnabled(descriptor))
        {
            return;
        }

        _diagnostics.Report(
            descriptor,
            partName is null ? null : new DiagnosticLocation(PartName: MessageText.Sanitize(partName)),
            [
                new KeyValuePair<string, string>("kind", MessageText.Sanitize(kind)),
                new KeyValuePair<string, string>("name", MessageText.Sanitize(name)),
            ],
            deduplicationKey: kind);
    }
}
