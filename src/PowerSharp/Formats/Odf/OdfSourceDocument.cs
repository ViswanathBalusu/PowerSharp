// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Odf.Scripts;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf;

/// <summary>A file of an ODF package that the model does not use and that is kept for the next save (spec 23 FR-ODP-393).</summary>
/// <param name="Path">The path in the package.</param>
/// <param name="MediaType">The media type of the manifest, possibly empty.</param>
/// <param name="Id">The content in the blob store of the presentation.</param>
internal sealed record OdfKeptFile(string Path, string MediaType, BlobId Id);

/// <summary>The template that a document names (<c>meta:template</c>). The model has the name only, which is no address.</summary>
/// <param name="Name">The name, as the properties of the presentation have it.</param>
/// <param name="Address">The address as the file has it, possibly empty.</param>
/// <param name="Target">What the address leads to outside the document, or <see langword="null"/>.</param>
internal sealed record OdfTemplateLink(string Name, string Address, Uri? Target);

/// <summary>
/// What is known about the ODF file that a presentation was loaded from and that has no place in the model: its version and producer, and the files that are kept
/// (spec 23 FR-ODP-012, FR-ODP-393, FR-ODP-500). It does not change after the load.
/// </summary>
internal sealed record OdfSourceDocument
{
    /// <summary>Gets the version that <c>content.xml</c> declares.</summary>
    public OdfDocumentVersion Version { get; init; } = OdfVersions.Default;

    /// <summary>Gets the producer that <c>meta.xml</c> names.</summary>
    public OdfGenerator Generator { get; init; } = OdfGenerator.Unknown;

    /// <summary>Gets where <c>meta.xml</c> says that the template of the document is, or <see langword="null"/> when it names no template.</summary>
    public OdfTemplateLink? Template { get; init; }

    /// <summary>Gets a value indicating whether the markers of PowerSharp were found and used (<see cref="OdpLoadOptions.UseRoundTripMarkers"/>).</summary>
    public bool UsedMarkers { get; init; }

    /// <summary>Gets the namespaces that the parts declare and that no OpenDocument or W3C standard defines: the usual prefix of a known one, else the URI, in ordinal order.</summary>
    public ImmutableArray<string> ForeignNamespaces { get; init; } = [];

    /// <summary>Gets the features that the load approximated, by the element they belong to.</summary>
    public IReadOnlyDictionary<ModelNode, ImmutableArray<string>> Approximated { get; init; } = ImmutableDictionary<ModelNode, ImmutableArray<string>>.Empty;

    /// <summary>Gets the files that are kept, in the order of the package.</summary>
    public ImmutableArray<OdfKeptFile> Files { get; init; } = [];

    /// <summary>Gets the paths and media types of the empty directories that the manifest lists.</summary>
    public ImmutableArray<(string Path, string MediaType)> Directories { get; init; } = [];

    /// <summary>Gets the macros, which are kept as data and never run (FR-ODP-364).</summary>
    public OdfMacros Macros { get; init; } = OdfMacros.Empty;

    /// <summary>Gets the number of signature files besides those of the macros, which a save of the changed document does not keep.</summary>
    public int SignatureFiles { get; init; }

    /// <summary>Gets a value indicating whether the file was encrypted. What was signed is then not what a save writes, whatever the signature refers to.</summary>
    public bool IsEncrypted { get; init; }

    /// <summary>
    /// Gets the whole file of a signed document that a save may write again byte for byte (<see cref="Writer.SignaturePolicy"/>), or <see langword="null"/> when there is no
    /// document signature, the file was encrypted or the load left something out.
    /// </summary>
    public BlobId? SignedFile { get; init; }
}
