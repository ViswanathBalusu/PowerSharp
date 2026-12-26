// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Security.Rc4;

namespace PowerSharp.Formats.Ppt;

/// <summary>What a presentation keeps of the binary file that it was loaded from: the streams and storages of the root that no reader knows (FR-PPT-004), for the next save to a binary format.</summary>
/// <param name="Parts">The streams and storages, whose contents are in the blob store of the presentation.</param>
/// <param name="HasSignatures">Whether the file was signed. A save that writes other bytes does not keep the signatures (<see cref="Writer.BinarySignaturePolicy"/>).</param>
internal sealed record PptSourceDocument(IReadOnlyList<PptPreservedPart> Parts, bool HasSignatures)
{
    private const string XmlSignatures = "_xmlsignatures";
    private const string Signatures = "_signatures";
    private const int MaxNameLength = 31;

    /// <summary>
    /// Gets the loaded file as a whole when it was signed, which an unchanged save writes again (FR-SEC-172); <see langword="null"/> for a file without signatures and for one of
    /// which the load left out content.
    /// </summary>
    public BlobId? SignedFile { get; init; }

    /// <summary>Copies what a file has besides the parts that are read.</summary>
    /// <param name="streams">The streams of the file, which is open.</param>
    /// <param name="blobs">Receives the contents.</param>
    /// <returns>The parts, or <see langword="null"/> when the file has nothing else.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    internal static PptSourceDocument? Read(PptStreamSet streams, BlobStore blobs)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(blobs);
        bool isSigned = false;
        CfbStorage target = CompoundFile.Create().Root;
        var pending = new Stack<(CfbStorage Source, CfbStorage Target)>();
        foreach (PptPreservedPart part in streams.PreservedParts)
        {
            switch (part.Entry.Name)
            {
                case XmlSignatures or Signatures:
                    isSigned = true;
                    break;
                case EncryptedSummaryStream.StreamName:
                    // The properties of an encrypted file; a save writes them anew.
                    break;
                default:
                    Copy(part.Entry, target, pending, blobs);
                    break;
            }
        }

        while (pending.Count > 0)
        {
            (CfbStorage source, CfbStorage copy) = pending.Pop();
            foreach (CfbEntry child in source.Entries)
            {
                Copy(child, copy, pending, blobs);
            }
        }

        var parts = new List<PptPreservedPart>();
        foreach (CfbEntry entry in target.Entries)
        {
            parts.Add(new PptPreservedPart(entry));
        }

        return parts.Count == 0 && !isSigned ? null : new PptSourceDocument(parts, isSigned);
    }

    private static void Copy(CfbEntry source, CfbStorage target, Stack<(CfbStorage Source, CfbStorage Target)> pending, BlobStore blobs)
    {
        // A damaged directory can have names that no compound file can be written with, so there is no place to keep the entry in.
        if (source.Name.Length is 0 or > MaxNameLength || source.Name.AsSpan().ContainsAny("/\\:!\0"))
        {
            return;
        }

        CfbEntry copy;
        if (source is CfbStorage storage)
        {
            CfbStorage added = target.AddStorage(source.Name);
            pending.Push((storage, added));
            copy = added;
        }
        else
        {
            CfbStreamEntry added = target.AddStream(source.Name);
            using (Stream content = ((CfbStreamEntry)source).OpenRead())
            {
                added.SetContent(blobs.Get(blobs.Add(content)));
            }

            copy = added;
        }

        copy.ClassId = source.ClassId;
        copy.StateBits = source.StateBits;
        copy.CreationTimeUtc = source.CreationTimeUtc;
        copy.ModifiedTimeUtc = source.ModifiedTimeUtc;
    }
}
