// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.Formats.Odf;

/// <summary>A file of an ODF package that the model does not use and that is kept for the next save (spec 23 FR-ODP-393).</summary>
/// <param name="Path">The path in the package.</param>
/// <param name="MediaType">The media type of the manifest, possibly empty.</param>
/// <param name="Id">The content in the blob store of the presentation.</param>
internal sealed record OdfKeptFile(string Path, string MediaType, BlobId Id);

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

    /// <summary>Gets the number of signature files, which a save of the changed document does not keep.</summary>
    public int SignatureFiles { get; init; }
}
