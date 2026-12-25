// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Disclosure;
using PowerSharp.Formats.Pptx.CustomParts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Operations;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Agent;

/// <summary>Signs every file that a deck is saved or exported to with what <c>addProvenance</c> stated (spec 40 FR-ENH-160, T40.23.05).</summary>
/// <param name="signer">The signer of the host.</param>
/// <param name="assertions">What the manifests state.</param>
/// <param name="title">The title of the files, or <see langword="null"/>.</param>
/// <param name="options">The clock, the time-stamp client and the limits of the host.</param>
internal sealed class DeckSealer(IProvenanceSigner signer, IReadOnlyList<ManifestAssertion> assertions, string? title, ProvenanceEmbeddingOptions options) : IPackageSealer
{
    /// <inheritdoc/>
    public void Seal(Stream package, ISealingSpool prepared, Stream output, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(prepared);
        package.Position = 0;
        Stream? opened = null;
        try
        {
            ProvenancePart.Embed(package, prepared.Writer, () => opened = prepared.OpenRead(), output, Describe(SHA256.HashData(package)), signer, options, scope);
        }
        finally
        {
            opened?.Dispose();
        }
    }

    /// <summary>Signs an exported file: with the manifest inside when the format has a place for it, and beside it otherwise.</summary>
    /// <param name="presentation">The deck, whose own manifest becomes an ingredient.</param>
    /// <param name="file">The file.</param>
    /// <returns>The file with the manifest, or the content of the sidecar.</returns>
    internal (byte[] Content, bool IsSidecar) SealExport(Presentation presentation, ReadOnlyMemory<byte> file)
    {
        ProvenanceManifest manifest = Describe(SHA256.HashData(file.Span));
        ProvenanceEmbeddingOptions effective = WithParent(presentation);

        // An archive with something else in it, such as an ODP file, has no place for the part.
        return ProvenanceEmbedder.CanEmbed(file) && !file.Span.StartsWith("PK"u8)
            ? (ProvenanceEmbedder.Embed(file, manifest, signer, effective), false)
            : (SidecarWriter.Write(file, manifest, signer, effective), true);
    }

    /// <summary>Reserves the space in a file that is not written yet.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="format">The media type of the file.</param>
    /// <param name="contentHash">A SHA-256 of what the file will have, from which the manifest gets its identifiers.</param>
    /// <returns>The placeholder and what completes it.</returns>
    internal ReservedManifest Reserve(Presentation presentation, string format, ReadOnlySpan<byte> contentHash)
    {
        return new ReservedManifest(Describe(contentHash), signer, format, WithParent(presentation));
    }

    /// <summary>Reads the manifest store that the deck was loaded with.</summary>
    /// <param name="presentation">The deck.</param>
    /// <param name="maxSize">The most bytes to read.</param>
    /// <returns>The store, or <see langword="null"/> when there is none. A longer one is cut off, so that no reader accepts it.</returns>
    internal static byte[]? ReadStore(Presentation presentation, int maxSize)
    {
        if (!PowerSharpPartTypes.HasProvenance(presentation) || !presentation.PreservedPartsOrNull!.TryGetPart(PowerSharpPartTypes.ProvenancePart, out PreservedPart? part))
        {
            return null;
        }

        using Stream content = part!.OpenRead();
        using var store = new MemoryStream();
        byte[] buffer = new byte[81_920];
        int count;
        while (store.Length <= maxSize && (count = content.Read(buffer)) > 0)
        {
            store.Write(buffer, 0, count);
        }

        return store.ToArray();
    }

    private ProvenanceEmbeddingOptions WithParent(Presentation presentation)
    {
        return options with { ParentManifest = ReadStore(presentation, (int)Math.Min(options.Limits.MaxManifestBytes, Array.MaxLength / 2)) };
    }

    private ProvenanceManifest Describe(ReadOnlySpan<byte> contentHash)
    {
        return new ProvenanceManifest(contentHash, assertions, title);
    }
}
