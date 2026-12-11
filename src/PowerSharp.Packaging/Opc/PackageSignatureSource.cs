// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;

namespace PowerSharp.Packaging.Opc;

/// <summary>What <see cref="PackageSignatureInfo.Read"/> needs from the package around the signature parts: which parts exist, their relationships and their bytes.</summary>
public sealed class PackageSignatureSource
{
    private readonly Func<PartName, bool> _partExists;
    private readonly Func<PartName, RelationshipCollection?> _getRelationships;
    private readonly Func<PartName, Stream?> _openPart;

    /// <summary>Initializes a source. None of the functions may throw for a part that is not in the package.</summary>
    /// <param name="partExists">Tells whether a part exists in the package.</param>
    /// <param name="getRelationships">Gets the relationships of a part, or <see langword="null"/> when it has none.</param>
    /// <param name="openPart">Opens the decompressed content of a part, or returns <see langword="null"/> when the part does not exist; the caller disposes the stream.</param>
    /// <exception cref="ArgumentNullException">A function is <see langword="null"/>.</exception>
    public PackageSignatureSource(
        Func<PartName, bool> partExists,
        Func<PartName, RelationshipCollection?> getRelationships,
        Func<PartName, Stream?> openPart)
    {
        ArgumentNullException.ThrowIfNull(partExists);
        ArgumentNullException.ThrowIfNull(getRelationships);
        ArgumentNullException.ThrowIfNull(openPart);
        _partExists = partExists;
        _getRelationships = getRelationships;
        _openPart = openPart;
    }

    internal bool PartExists(PartName part)
    {
        return _partExists(part);
    }

    internal RelationshipCollection? GetRelationships(PartName part)
    {
        return _getRelationships(part);
    }

    internal Stream? OpenPart(PartName part)
    {
        return _openPart(part);
    }
}
