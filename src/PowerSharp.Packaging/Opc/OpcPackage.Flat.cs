// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <content>
/// The construction side of a package that a flat OPC reader fills (T06.05.01; FR-PKG-381): a package with the format
/// <see cref="PackageFormat.FlatOpc"/> whose parts are backed by blobs of the package's blob store, not by entries of an archive.
/// </content>
public sealed partial class OpcPackage
{
    /// <summary>
    /// Creates the empty package that <see cref="FlatOpc.FlatOpcReader"/> fills: no source archive, the format
    /// <see cref="PackageFormat.FlatOpc"/>, and the read operation of the caller as the package's operation.
    /// </summary>
    /// <param name="options">The options of the read; the blob policy is the one of the parts' content.</param>
    /// <param name="scope">The operation of the read.</param>
    /// <returns>The package; the caller disposes it.</returns>
    internal static OpcPackage CreateForFlatRead(PackageReadOptions options, OperationScope scope)
    {
        var archive = new MemoryStream(s_emptyArchive, writable: false);
        var directory = ZipDirectory.Scan(archive, new ZipReadOptions { Recovery = ZipRecoveryMode.Off }, scope);
        return new OpcPackage(new ZipReader(archive, directory, scope), options, scope) { Format = PackageFormat.FlatOpc };
    }

    /// <summary>Makes a part that is not in the package yet; its content is empty until <see cref="OpcPart.OpenWrite"/> replaces it.</summary>
    internal OpcPart CreateFlatPart(PartName name, string contentType)
    {
        return new OpcPart(this, name, contentType, BlobPartContent.Empty, relationshipsEntry: null);
    }

    /// <summary>Appends a part that was read to the package order; this is not an edit, so <see cref="IsModified"/> stays as it was.</summary>
    internal void AddFlatPart(OpcPart part)
    {
        _parts.Add(part);
        _byName.Add(part.Name, part);
    }

    /// <summary>Takes a part that was read out of the package again (a relationships part that belongs to its source part); not an edit.</summary>
    internal void RemoveFlatPart(OpcPart part)
    {
        _ = _parts.Remove(part);
        _ = _byName.Remove(part.Name);
    }

    /// <summary>
    /// Checks that the package can be saved to a stream, as the ZIP save does before it plans the save (T06.05.02): the package is not disposed,
    /// and the stream is not the one that the package reads its parts from.
    /// </summary>
    /// <param name="output">The stream that receives the saved package.</param>
    /// <exception cref="ArgumentException"><paramref name="output"/> is the stream that the package reads from.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    internal void ThrowIfNotSavableTo(Stream output)
    {
        if (_reader.ReadsFrom(output))
        {
            throw new ArgumentException("The output stream is the stream that the package reads its parts from; save to another stream, or to a file through the atomic path save.", nameof(output));
        }

        ThrowIfDisposed();
    }

    /// <summary>Sets the package relationships that were read from <c>/_rels/.rels</c>.</summary>
    internal void SetFlatPackageRelationships(RelationshipCollection relationships)
    {
        Relationships = relationships;
    }
}
