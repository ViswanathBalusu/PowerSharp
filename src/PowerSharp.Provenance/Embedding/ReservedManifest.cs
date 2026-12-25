// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Embedding;

/// <summary>
/// A manifest for a file that another writer makes, such as the PDF export (spec 40 FR-ENH-161, T40.23.02): that writer puts <see cref="Placeholder"/> into the file as it is, and when the file is
/// complete <see cref="Complete"/> signs its other bytes and writes the store over the placeholder.
/// </summary>
internal sealed class ReservedManifest
{
    private readonly ProvenanceManifest _manifest;
    private readonly IProvenanceSigner _signer;
    private readonly ProvenanceEmbeddingOptions _options;

    /// <summary>Prepares the manifest and measures its space.</summary>
    /// <param name="manifest">What the manifest says.</param>
    /// <param name="signer">Signs the claim.</param>
    /// <param name="format">The media type of the file.</param>
    /// <param name="options">The options.</param>
    internal ReservedManifest(ProvenanceManifest manifest, IProvenanceSigner signer, string format, ProvenanceEmbeddingOptions options)
    {
        _manifest = ManifestPreparation.AddExisting(manifest, null, format, options);
        _signer = signer;
        _options = options;
        Placeholder = Bind(0, ManifestPreparation.Reserve(_manifest, signer, 1, options)).CreatePlaceholder();
    }

    /// <summary>Gets a store of the final size that no reader accepts.</summary>
    internal ReadOnlyMemory<byte> Placeholder { get; }

    /// <summary>Signs a file and puts the store into it.</summary>
    /// <param name="file">The complete file with the placeholder, which is changed.</param>
    /// <exception cref="InvalidOperationException">The file does not have the placeholder exactly once.</exception>
    internal void Complete(Span<byte> file)
    {
        int start = file.IndexOf(Placeholder.Span);
        if (start < 0 || file[(start + 1)..].IndexOf(Placeholder.Span) >= 0)
        {
            throw new InvalidOperationException("The file does not have the space for the manifest exactly once, as it is not when the file is encrypted or its streams are compressed.");
        }

        Bind(start, Placeholder.Length).Complete(file).CopyTo(file[start..]);
        ManifestReader.Extraction written = ManifestReader.Extract(file, Placeholder.Length);
        if (written.Error is not null)
        {
            throw new InvalidOperationException("The file has another manifest beside the new one.");
        }
    }

    private DataHashBinding Bind(long start, int size)
    {
        return new DataHashBinding(_manifest, _signer, start, size, new DataHashBindingOptions { TimeProvider = _options.TimeProvider, TimestampClient = _options.TimestampClient });
    }
}
