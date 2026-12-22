// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Security;

/// <summary>
/// The digital signatures of a presentation: those of the document it was loaded from, verified when first read, and the requests that the next
/// save computes (spec 32 section 3.3).
/// </summary>
/// <remarks>The signatures are those of the file as it was loaded; edits of the model do not change what they report.</remarks>
public sealed class SignatureCollection : IReadOnlyList<DigitalSignature>
{
    private readonly List<SignatureRequest> _queued = [];
    private IReadOnlyList<DigitalSignature>? _loaded;

    internal SignatureCollection()
    {
    }

    /// <summary>Gets the number of signatures of the loaded document.</summary>
    public int Count => Loaded.Count;

    /// <summary>Gets what the document was loaded from, or nothing for a new presentation.</summary>
    internal Func<PptxSourcePackage?>? Source { get; set; }

    /// <summary>Gets the VBA project signatures that the VBA half reports (FR-SEC-174).</summary>
    internal Func<IReadOnlyList<VbaSignatureResult>>? VbaSignatures { get; set; }

    /// <summary>Gets what computes the queued signatures; a save with requests and no signer is refused. The presentation sets <see cref="PackageSigner"/>.</summary>
    internal ISignatureSigner? Signer { get; set; }

    /// <summary>Gets the requests of the next save, in the order they were added.</summary>
    internal IReadOnlyList<SignatureRequest> Queued => _queued;

    private IReadOnlyList<DigitalSignature> Loaded => _loaded ??= Verify();

    /// <summary>Gets a signature of the loaded document, verified with the default options.</summary>
    /// <param name="index">The index.</param>
    public DigitalSignature this[int index] => Loaded[index];

    /// <summary>
    /// Queues a signature that the save computes over the final bytes of the package (FR-SEC-140, FR-SEC-164). The private key is checked when the
    /// presentation is saved.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public void Add(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _queued.Add(request);
    }

    /// <summary>Verifies the signatures of the loaded document (FR-SEC-119).</summary>
    /// <param name="options">The options, or <see langword="null"/> for system trust with offline revocation.</param>
    /// <returns>The signatures and their outcomes; empty for a presentation without signatures.</returns>
    public IReadOnlyList<DigitalSignature> Verify(VerificationOptions? options = null)
    {
        var results = new List<DigitalSignature>();
        if (Source?.Invoke() is { } source)
        {
            results.AddRange(SignatureVerifier.Verify(source.Package, options, source.Scope));
        }

        foreach (VbaSignatureResult vba in VbaSignatures?.Invoke() ?? [])
        {
            results.Add(VbaSignatureAdapter.ToSignature(vba));
        }

        return results;
    }

    /// <inheritdoc/>
    public IEnumerator<DigitalSignature> GetEnumerator()
    {
        return Loaded.GetEnumerator();
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }
}
