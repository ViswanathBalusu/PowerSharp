// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Security;

/// <summary>
/// The digital signatures of a presentation: those of the document it was loaded from, verified when first read, and the requests that the next
/// save computes (spec 32 section 3.3).
/// </summary>
/// <remarks>
/// The signatures are those of the file as it was loaded; edits of the model do not change what they report. <see cref="Remove"/> and <see cref="Clear"/>
/// take signatures out of the collection, and the next saves leave their parts out.
/// </remarks>
public sealed class SignatureCollection : IReadOnlyList<DigitalSignature>
{
    private readonly List<SignatureRequest> _queued = [];
    private readonly HashSet<PartName> _removed = [];

    // The signatures of an ODF or a binary file are in no part of their own, so the place in the list says which one was removed.
    private readonly HashSet<int> _removedPlaces = [];
    private readonly ConditionalWeakTable<DigitalSignature, object> _places = [];
    private IReadOnlyList<DigitalSignature>? _loaded;

    internal SignatureCollection()
    {
    }

    /// <summary>Gets the number of signatures of the loaded document that were not removed.</summary>
    public int Count => Loaded.Count;

    /// <summary>Gets what the document was loaded from, or nothing for a new presentation.</summary>
    internal Func<PptxSourcePackage?>? Source { get; set; }

    /// <summary>Gets what verifies the signatures of the loaded VBA project (FR-SEC-174, FR-VBA-127).</summary>
    internal Func<VerificationOptions?, IReadOnlyList<VbaSignatureResult>>? VbaSignatures { get; set; }

    /// <summary>Gets what verifies the signatures of a loaded ODF package (FR-ODP-360) or binary file (FR-SEC-170, FR-SEC-171), or <see langword="null"/> for another format and a file without any.</summary>
    internal Func<VerificationOptions?, IReadOnlyList<DigitalSignature>>? FileSignatures { get; set; }

    /// <summary>Gets what computes the queued signatures; a save with requests and no signer is refused. The presentation sets <see cref="PackageSigner"/>.</summary>
    internal ISignatureSigner? Signer { get; set; }

    /// <summary>Gets the requests of the next save, in the order they were added.</summary>
    internal IReadOnlyList<SignatureRequest> Queued => _queued;

    /// <summary>Gets whether <see cref="Clear"/> was called: the save writes no signature of the loaded package, not even one that cannot be read.</summary>
    internal bool IsCleared { get; private set; }

    /// <summary>Gets whether signatures of the loaded ODF or binary file are left that the caller did not remove; a save that cannot keep them reports them.</summary>
    internal bool LeavesFileSignatures => !IsCleared && (_removedPlaces.Count == 0 || Loaded.Any(static signature => IsOfFile(signature)));

    /// <summary>Gets whether every signature of the loaded ODF or binary file is still wanted.</summary>
    internal bool KeepsFileSignatures => !IsCleared && _removedPlaces.Count == 0;

    private IReadOnlyList<DigitalSignature> Loaded => _loaded ??= Verify();

    /// <summary>Gets a signature of the loaded document, verified with the default options.</summary>
    /// <param name="index">The index.</param>
    public DigitalSignature this[int index] => Loaded[index];

    /// <summary>
    /// Queues a signature that the save computes over the final bytes of the package (FR-SEC-140, FR-SEC-164), or over the streams of a PPT file (FR-SEC-173). The private key is
    /// checked when the presentation is saved.
    /// </summary>
    /// <remarks>
    /// The signatures that an unchanged PPT file has stay beside the new one, except one of the CryptoAPI, which covers the storage of the others: it is left out and PS3203 is
    /// reported.
    /// </remarks>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    public void Add(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _queued.Add(request);
    }

    /// <summary>
    /// Removes a signature of the loaded document (FR-SEC-162): the next saves leave out its signature part, the relationship to it and the parts that
    /// only it led to; with the last signature the origin part goes too. The other signatures stay valid. An OpenDocument presentation has its signatures in one
    /// file, and those of a PPT file hold only while the file stays as it is. So the next saves leave out all of them, and report the signatures that were not removed.
    /// </summary>
    /// <param name="signature">The signature: one that this collection or <see cref="Verify"/> returned.</param>
    /// <exception cref="ArgumentNullException"><paramref name="signature"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The signature is not one of the loaded package, was removed before, or is the signature of the VBA project, which belongs to the project.
    /// </exception>
    public void Remove(DigitalSignature signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        if (IsOfFile(signature) && _places.TryGetValue(signature, out object? place) && _removedPlaces.Add((int)place))
        {
            _loaded = [.. Loaded.Where(loaded => !(_places.TryGetValue(loaded, out object? other) && (int)other == (int)place))];
            return;
        }

        if (IsOfFile(signature) || signature.Part is not { } part || !Contains(signature))
        {
            throw new ArgumentException("The signature is not a package signature of this presentation, or it was removed before.", nameof(signature));
        }

        _ = _removed.Add(part);
        _loaded = [.. Loaded.Where(loaded => loaded.Part != part)];
    }

    /// <summary>
    /// Removes every signature of the loaded package, also those that cannot be read, and the requests that <see cref="Add"/> queued (FR-SEC-162):
    /// the next saves write no signature part, no relationship to one and no origin part. The signature of a VBA project is part of the project and
    /// stays with it.
    /// </summary>
    public void Clear()
    {
        IsCleared = true;
        _queued.Clear();
        _loaded = null;
    }

    /// <summary>Gets whether a signature part of the loaded package was removed.</summary>
    /// <param name="part">The part.</param>
    /// <returns>Whether it was.</returns>
    internal bool IsRemoved(PartName part)
    {
        return IsCleared || _removed.Contains(part);
    }

    /// <summary>Verifies the signatures of the loaded document (FR-SEC-119).</summary>
    /// <param name="options">The options, or <see langword="null"/> for system trust with offline revocation.</param>
    /// <returns>The signatures that were not removed and their outcomes; empty for a presentation without signatures.</returns>
    public IReadOnlyList<DigitalSignature> Verify(VerificationOptions? options = null)
    {
        var results = new List<DigitalSignature>();
        if (!IsCleared && Source?.Invoke() is { } source)
        {
            foreach (DigitalSignature signature in SignatureVerifier.Verify(source.Package, options, source.Scope))
            {
                if (signature.Part is not { } part || !_removed.Contains(part))
                {
                    results.Add(signature);
                }
            }
        }

        if (!IsCleared && FileSignatures is { } verifyFile)
        {
            int place = 0;
            foreach (DigitalSignature signature in verifyFile(options))
            {
                if (!_removedPlaces.Contains(place))
                {
                    _places.Add(signature, place);
                    results.Add(signature);
                }

                place++;
            }
        }

        foreach (VbaSignatureResult vba in VbaSignatures?.Invoke(options) ?? [])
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

    private static bool IsOfFile(DigitalSignature signature)
    {
        return signature.Kind is SignatureKind.OdfXmlDsig or SignatureKind.BinaryXmlDsig or SignatureKind.BinaryCryptoApi;
    }

    // Verify with other options returns other objects for the same signatures. The certificate and the name of the part tell them from those of another file.
    private bool Contains(DigitalSignature signature)
    {
        return Loaded.Any(loaded => loaded.Kind == signature.Kind
            && loaded.Part == signature.Part
            && string.Equals(loaded.Certificate?.Thumbprint, signature.Certificate?.Thumbprint, StringComparison.Ordinal));
    }
}
