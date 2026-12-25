// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Formats.Odf.Crypto;

namespace PowerSharp.Formats.Odf.Manifest;

/// <summary>What reading <c>META-INF/manifest.xml</c> found (FR-ODP-003, FR-ODP-004).</summary>
internal enum OdfManifestStatus
{
    /// <summary>The manifest was read to its end.</summary>
    Parsed,

    /// <summary>The package has no readable <c>META-INF/manifest.xml</c>.</summary>
    Missing,

    /// <summary>The manifest is not well-formed XML or its root is not <c>manifest:manifest</c>; the entries read before the damage are kept in <see cref="OdfManifestParse.Entries"/> but are not trusted.</summary>
    Malformed,
}

/// <summary>
/// The result of reading <c>META-INF/manifest.xml</c> as it stands, before it is compared with the ZIP archive (<see cref="ManifestReader.Parse"/>).
/// </summary>
/// <param name="Status">What was found.</param>
/// <param name="Version">The value of <c>manifest:version</c> of the root element, or <see langword="null"/>.</param>
/// <param name="Entries">The entries in document order; a second entry for a path is dropped with PS2306.</param>
/// <param name="ErrorLine">For <see cref="OdfManifestStatus.Malformed"/> the one-based line of the damage, when known.</param>
/// <param name="ErrorColumn">For <see cref="OdfManifestStatus.Malformed"/> the one-based column of the damage, when known.</param>
internal sealed record OdfManifestParse(
    OdfManifestStatus Status,
    string? Version,
    ImmutableArray<ManifestEntry> Entries,
    int? ErrorLine = null,
    int? ErrorColumn = null)
{
    /// <summary>Gets the session keys that the manifest holds for OpenPGP recipients (FR-ODP-349).</summary>
    public ImmutableArray<OdfPgpKeyInfo> EncryptedKeys { get; init; } = [];

    /// <summary>
    /// Gets the media type of the root entry (<c>manifest:full-path</c> <c>/</c>), trimmed, or <see langword="null"/> when there is no such entry or it has
    /// none. It is available for a malformed manifest as far as the root entry was read (FR-ODP-002).
    /// </summary>
    public string? RootMediaType
    {
        get
        {
            foreach (ManifestEntry entry in Entries)
            {
                if (entry.IsRoot)
                {
                    string trimmed = entry.MediaType.Trim();
                    return trimmed.Length == 0 ? null : trimmed;
                }
            }

            return null;
        }
    }
}

/// <summary>
/// The manifest of an ODF package after it was compared with the ZIP archive: the entries to use for the package, whether they were read or
/// reconstructed, and the paths that the manifest lists but the archive lacks (FR-ODP-003, FR-ODP-004, FR-ODP-007).
/// </summary>
/// <remarks>
/// Every file of the archive that is not <c>mimetype</c> or under <c>META-INF/</c> has an entry in <see cref="Entries"/>: the listed ones as the
/// manifest has them, the unlisted ones inferred (<see cref="ManifestEntry.IsInferred"/>), so a writer keeps them. Listed entries without a file
/// are not in <see cref="Entries"/>; <see cref="AbsentPaths"/> names them.
/// </remarks>
internal sealed class OdfManifest
{
    private readonly Dictionary<string, ManifestEntry> _byPath;

    public OdfManifest(string? version, bool isReconstructed, ImmutableArray<ManifestEntry> entries, ImmutableArray<string> absentPaths)
    {
        Version = version;
        IsReconstructed = isReconstructed;
        Entries = entries;
        AbsentPaths = absentPaths;
        _byPath = new Dictionary<string, ManifestEntry>(entries.Length, StringComparer.Ordinal);
        ImmutableArray<ManifestEntry>.Builder subdocuments = ImmutableArray.CreateBuilder<ManifestEntry>();
        foreach (ManifestEntry entry in entries)
        {
            _byPath.TryAdd(entry.FullPath, entry);
            if (entry.SubdocumentKind != OdfSubdocumentKind.None)
            {
                subdocuments.Add(entry);
            }

            if (entry.IsEncrypted)
            {
                IsEncrypted = true;
            }
        }

        Subdocuments = subdocuments.ToImmutable();
    }

    /// <summary>Gets the value of <c>manifest:version</c> of the root element, or <see langword="null"/> when the manifest had none or was reconstructed.</summary>
    public string? Version { get; }

    /// <summary>Gets a value indicating whether the manifest was missing or malformed and the entries were made from the ZIP archive (PS2302).</summary>
    public bool IsReconstructed { get; }

    /// <summary>Gets the session keys that the manifest holds for OpenPGP recipients (FR-ODP-349); empty when the package has none.</summary>
    public ImmutableArray<OdfPgpKeyInfo> EncryptedKeys { get; init; } = [];

    /// <summary>Gets the entries: those of the manifest in its order (a root that the manifest lacks is inferred and comes first), then the inferred ones in archive order.</summary>
    public ImmutableArray<ManifestEntry> Entries { get; }

    /// <summary>Gets the paths that the manifest lists and the archive does not have (PS2303), in manifest order.</summary>
    public ImmutableArray<string> AbsentPaths { get; }

    /// <summary>Gets the directories whose media type is an OpenDocument type: the subdocuments, to be read on demand (FR-ODP-007).</summary>
    public ImmutableArray<ManifestEntry> Subdocuments { get; }

    /// <summary>Gets a value indicating whether any entry has encryption data (FR-ODP-340).</summary>
    public bool IsEncrypted { get; }

    /// <summary>Gets the root entry (<c>/</c>), which is always present: an inferred one stands in when the manifest has none.</summary>
    public ManifestEntry Root => _byPath[ManifestEntry.RootPath];

    /// <summary>Finds an entry by its exact path (<c>Pictures/image1.png</c>, <c>Object 1/</c>, or <c>/</c>).</summary>
    /// <param name="fullPath">The path as <c>manifest:full-path</c> spells it.</param>
    /// <param name="entry">The entry when found.</param>
    /// <returns><see langword="true"/> when the manifest has the entry.</returns>
    public bool TryGetEntry(string fullPath, [NotNullWhen(true)] out ManifestEntry? entry)
    {
        ArgumentNullException.ThrowIfNull(fullPath);
        return _byPath.TryGetValue(fullPath, out entry);
    }
}
