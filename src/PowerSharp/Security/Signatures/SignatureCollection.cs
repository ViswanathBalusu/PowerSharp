// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    private readonly SignatureEdits _edits;

    private readonly VerifiedCache _verified = new();

    /// <summary>Initializes the collection.</summary>
    /// <param name="edits">What a caller adds and removes, which the settings own.</param>
    internal SignatureCollection(SignatureEdits edits)
    {
        _edits = edits;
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
    internal IReadOnlyList<SignatureRequest> Queued => _edits.State.Queued;

    /// <summary>Gets whether <see cref="Clear"/> was called: the save writes no signature of the loaded package, not even one that cannot be read.</summary>
    internal bool IsCleared => Removals.IsCleared;

    /// <summary>Gets whether signatures of the loaded ODF or binary file are left that the caller did not remove; a save that cannot keep them reports them.</summary>
    internal bool LeavesFileSignatures => !IsCleared && (Removals.Places.Count == 0 || Loaded.Any(static signature => IsOfFile(signature)));

    /// <summary>Gets whether every signature of the loaded ODF or binary file is still wanted.</summary>
    internal bool KeepsFileSignatures => !IsCleared && Removals.Places.Count == 0;

    private SignatureRemovals Removals => _edits.State.Removals;

    private IReadOnlyList<DigitalSignature> Loaded
    {
        get
        {
            if (_verified.Signatures is null || !ReferenceEquals(_verified.For, Removals))
            {
                _verified.Signatures = Verify();
                _verified.For = Removals;
            }

            return _verified.Signatures;
        }
    }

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
        _edits.Change(_edits.State.Queued.Add(request), Removals);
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
        if (IsOfFile(signature) && _verified.Places.TryGetValue(signature, out object? place) && !Removals.Places.Contains((int)place))
        {
            Keep([.. Loaded.Where(loaded => !(_verified.Places.TryGetValue(loaded, out object? other) && (int)other == (int)place))], Removals with { Places = Removals.Places.Add((int)place) });
            return;
        }

        if (IsOfFile(signature) || signature.Part is not { } part || !Contains(signature))
        {
            throw new ArgumentException("The signature is not a package signature of this presentation, or it was removed before.", nameof(signature));
        }

        Keep([.. Loaded.Where(loaded => loaded.Part != part)], Removals with { Parts = Removals.Parts.Add(part) });

        // The signatures that stay were verified, so they are not verified again.
        void Keep(IReadOnlyList<DigitalSignature> rest, SignatureRemovals removals)
        {
            _edits.Change(_edits.State.Queued, removals);
            _verified.Signatures = rest;
            _verified.For = removals;
        }
    }

    /// <summary>
    /// Removes every signature of the loaded package, also those that cannot be read, and the requests that <see cref="Add"/> queued (FR-SEC-162):
    /// the next saves write no signature part, no relationship to one and no origin part. The signature of a VBA project is part of the project and
    /// stays with it.
    /// </summary>
    public void Clear()
    {
        _edits.Change([], Removals with { IsCleared = true });
    }

    /// <summary>Gets whether a signature part of the loaded package was removed.</summary>
    internal bool RemovesParts => !Removals.Parts.IsEmpty;

    /// <summary>Gets whether a signature part of the loaded package was removed.</summary>
    /// <param name="part">The part.</param>
    /// <returns>Whether it was.</returns>
    internal bool IsRemoved(PartName part)
    {
        return IsCleared || Removals.Parts.Contains(part);
    }

    /// <summary>Gets the name by which an operation removes a signature: its part in a package, else its place in the file. It stays the same when others are removed.</summary>
    /// <param name="signature">A signature that this collection or <see cref="Verify"/> returned.</param>
    /// <returns>The name, or <see langword="null"/> for the signature of a VBA project.</returns>
    internal string? IdOf(DigitalSignature signature)
    {
        return signature.Part is { } part ? part.Value
            : _verified.Places.TryGetValue(signature, out object? place) ? string.Create(CultureInfo.InvariantCulture, $"signature{(int)place + 1}")
            : null;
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
                if (signature.Part is not { } part || !Removals.Parts.Contains(part))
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
                if (!Removals.Places.Contains(place))
                {
                    _verified.Places.Add(signature, place);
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

    // What was read of the file, which can be read again.
    private sealed class VerifiedCache
    {
        // The signatures of an ODF or a binary file are in no part of their own, so the place in the list says which one was removed.
        internal ConditionalWeakTable<DigitalSignature, object> Places { get; } = [];

        internal IReadOnlyList<DigitalSignature>? Signatures { get; set; }

        // The removals that the signatures were read for: a rollback brings others back.
        internal SignatureRemovals? For { get; set; }
    }
}
