// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Embedding;

/// <summary>
/// Puts a signed manifest into a finished file by its format (spec 40 FR-ENH-161, FR-ENH-162): JPEG and PNG files and packages of the PPTX family. A PDF file gets its manifest while it is
/// exported, and any other file gets a sidecar (<see cref="SidecarWriter"/>).
/// </summary>
public static class ProvenanceEmbedder
{
    /// <summary>Tells whether <see cref="Embed"/> knows the format of a file. It looks at the first bytes only.</summary>
    /// <param name="asset">The file.</param>
    /// <returns><see langword="true"/> for JPEG and PNG files and for ZIP archives, which a package of the PPTX family is.</returns>
    public static bool CanEmbed(ReadOnlyMemory<byte> asset)
    {
        return FormatOf(asset) is not ManifestLocation.None;
    }

    /// <summary>Signs a manifest for a file and embeds it. A manifest that the file already has becomes an ingredient of the new one.</summary>
    /// <param name="asset">The file.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <returns>The file with the manifest.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> or <paramref name="signer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value, or the manifest already has a data hash.</exception>
    /// <exception cref="FormatException">The file has another format or is damaged, or it has a manifest that cannot be read and so could not be kept.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static byte[] Embed(ReadOnlyMemory<byte> asset, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        switch (FormatOf(asset))
        {
            case ManifestLocation.Png:
                return PngEmbedder.Embed(asset.Span, manifest, signer, options);
            case ManifestLocation.Jpeg:
                return JpegEmbedder.Embed(asset.Span, manifest, signer, options);
            case ManifestLocation.Pptx:
                using (MemoryStream package = ManifestReader.Open(asset))
                using (var output = new MemoryStream())
                {
                    ProvenancePart.Embed(package, output, manifest, signer, options);
                    return output.ToArray();
                }

            default:
                throw new FormatException("A manifest cannot be put into a finished file of this format. Write a sidecar with SidecarWriter; a PDF file gets its manifest when it is exported.");
        }
    }

    private static ManifestLocation FormatOf(ReadOnlyMemory<byte> asset)
    {
        ReadOnlySpan<byte> start = asset.Span;
        return start.StartsWith((ReadOnlySpan<byte>)[0x89, (byte)'P', (byte)'N', (byte)'G']) ? ManifestLocation.Png
            : start.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]) ? ManifestLocation.Jpeg
            : start.StartsWith("PK\u0003\u0004"u8) ? ManifestLocation.Pptx
            : ManifestLocation.None;
    }
}
