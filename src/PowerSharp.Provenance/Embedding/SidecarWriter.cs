// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Embedding;

/// <summary>
/// Makes the manifest that lies beside a file (spec 40 FR-ENH-161, T40.23.03): the content of a <c>.c2pa</c> file, whose data hash covers every byte of the file. It works for any
/// format, and the file itself does not change.
/// </summary>
public static class SidecarWriter
{
    /// <summary>The file name extension of a sidecar.</summary>
    public const string Extension = ".c2pa";

    /// <summary>Gets the name of the sidecar of a file: the same name with the extension <c>.c2pa</c>, in the same folder.</summary>
    /// <param name="fileName">The name or path of the file, such as <c>deck.svg</c>.</param>
    /// <returns>The name of the sidecar, such as <c>deck.c2pa</c>.</returns>
    /// <exception cref="ArgumentException"><paramref name="fileName"/> is empty or already has that extension.</exception>
    public static string GetFileName(string fileName)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        return Path.GetExtension(fileName.AsSpan()).Equals(Extension, StringComparison.OrdinalIgnoreCase)
            ? throw new ArgumentException("The file is a sidecar itself.", nameof(fileName))
            : Path.ChangeExtension(fileName, Extension);
    }

    /// <summary>Signs a manifest for a file. A manifest that the file has inside becomes an ingredient of the new one, and so does <see cref="ProvenanceEmbeddingOptions.ParentManifest"/>.</summary>
    /// <param name="asset">The whole file, as it will be delivered.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones. <see cref="ProvenanceEmbeddingOptions.ReservedSize"/> has no effect.</param>
    /// <returns>The content of the <c>.c2pa</c> file.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> or <paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value, or the manifest already has a data hash.</exception>
    /// <exception cref="FormatException">The file has a manifest that cannot be read and so could not be named as an ingredient.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static byte[] Write(ReadOnlyMemory<byte> asset, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        options = (options ?? ProvenanceEmbeddingOptions.Default) with { ReservedSize = null };
        options.Validate();
        ManifestReader.Extraction existing = ManifestReader.Extract(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize).OrThrow();
        if (existing.Location == ManifestLocation.Sidecar)
        {
            throw new FormatException("The data is a sidecar itself.");
        }

        manifest = ManifestPreparation.AddExisting(manifest, existing.Store, null, options);

        // Nothing is reserved here; the call ends with the reason when the store would be too large.
        _ = ManifestPreparation.Reserve(manifest, signer, 0, options);
        ProvenanceManifest bound = DataHashBinding.Bind(manifest, SHA256.HashData(asset.Span), []);
        return new ManifestStoreWriter(options.TimeProvider, CoseSign1.CreateClaimSigner(signer, options.TimestampClient)).Write(bound);
    }
}
