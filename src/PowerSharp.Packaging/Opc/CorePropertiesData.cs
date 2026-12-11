// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Frozen;
using System.Collections.Generic;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The core properties of a package (ECMA-376-2:2021 clause 11, FR-PKG-201 to FR-PKG-203): the fifteen metadata elements of the
/// <c>cp:coreProperties</c> part, as <see cref="CorePropertiesCodec"/> reads and writes them.
/// </summary>
/// <remarks>
/// <para>
/// An element that the part does not have is <see langword="null"/>; an element that is there and empty is the empty string. Text is kept as read,
/// white space included. The two dates that the schema types as <c>dcterms:W3CDTF</c> and the print date that it types as <c>xsd:dateTime</c> are
/// <see cref="W3cDateTime"/> values, which remember their precision, their offset and their fraction digits, so that a date that is not changed
/// is written back character for character (FR-PKG-205).
/// </para>
/// <para>
/// The record is immutable; a change is a <see langword="with"/> expression. Equality of the two collection properties is by reference.
/// </para>
/// </remarks>
public sealed record CorePropertiesData
{
    /// <summary>Gets the name given to the resource (<c>dc:title</c>).</summary>
    public string? Title { get; init; }

    /// <summary>Gets the topic of the content (<c>dc:subject</c>).</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the entity primarily responsible for making the content (<c>dc:creator</c>).</summary>
    public string? Creator { get; init; }

    /// <summary>Gets the keywords (<c>cp:keywords</c>).</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets an explanation of the content (<c>dc:description</c>, which PowerPoint shows as "Comments").</summary>
    public string? Description { get; init; }

    /// <summary>Gets the user who performed the last modification (<c>cp:lastModifiedBy</c>).</summary>
    public string? LastModifiedBy { get; init; }

    /// <summary>Gets the revision number (<c>cp:revision</c>), as text because the schema types it as a string.</summary>
    public string? Revision { get; init; }

    /// <summary>Gets the date and time of the last printing (<c>cp:lastPrinted</c>, <c>xsd:dateTime</c>).</summary>
    public W3cDateTime? LastPrinted { get; init; }

    /// <summary>Gets the date of creation (<c>dcterms:created</c>, <c>dcterms:W3CDTF</c>).</summary>
    public W3cDateTime? Created { get; init; }

    /// <summary>Gets the date of the last modification (<c>dcterms:modified</c>, <c>dcterms:W3CDTF</c>).</summary>
    public W3cDateTime? Modified { get; init; }

    /// <summary>Gets the categorization of the content (<c>cp:category</c>).</summary>
    public string? Category { get; init; }

    /// <summary>Gets the status of the content (<c>cp:contentStatus</c>), for example "Draft" or "Final".</summary>
    public string? ContentStatus { get; init; }

    /// <summary>Gets the unambiguous reference to the resource (<c>dc:identifier</c>).</summary>
    public string? Identifier { get; init; }

    /// <summary>Gets the language of the content (<c>dc:language</c>).</summary>
    public string? Language { get; init; }

    /// <summary>Gets the version number (<c>cp:version</c>).</summary>
    public string? Version { get; init; }

    /// <summary>
    /// Gets the <c>xml:lang</c> that the text elements carried (FR-PKG-202), by the local name of the element: <c>title</c>, <c>subject</c>,
    /// <c>creator</c>, <c>keywords</c>, <c>description</c>, <c>lastModifiedBy</c>, <c>revision</c>, <c>category</c>, <c>contentStatus</c>,
    /// <c>identifier</c>, <c>language</c> and <c>version</c>. An element without <c>xml:lang</c> has no entry. The writer writes the attribute
    /// for each entry whose element is present. The default is empty.
    /// </summary>
    public IReadOnlyDictionary<string, string> ElementLanguages { get; init; } = FrozenDictionary<string, string>.Empty;

    /// <summary>
    /// Gets the elements of the part that the codec does not know (FR-PKG-203), each as a self-contained XML fragment (the namespace
    /// declarations it needs are on it), in document order. The writer writes them after the known elements. A fragment that is not one element
    /// of well-formed XML makes the writer throw <see cref="System.ArgumentException"/>.
    /// </summary>
    public IReadOnlyList<string> PreservedElements { get; init; } = [];
}
