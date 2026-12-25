// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;

namespace PowerSharp.Provenance.Manifest;

/// <summary>JUMBF content type UUIDs of the C2PA boxes (C2PA technical specification, manifest structure).</summary>
public static class C2paContentTypes
{
    /// <summary>Manifest store (<c>c2pa</c>).</summary>
    public static readonly Guid ManifestStore = new("63327061-0011-0010-8000-00AA00389B71");

    /// <summary>Standard manifest (<c>c2ma</c>).</summary>
    public static readonly Guid Manifest = new("63326D61-0011-0010-8000-00AA00389B71");

    /// <summary>Assertion store (<c>c2as</c>).</summary>
    public static readonly Guid AssertionStore = new("63326173-0011-0010-8000-00AA00389B71");

    /// <summary>Claim (<c>c2cl</c>).</summary>
    public static readonly Guid Claim = new("6332636C-0011-0010-8000-00AA00389B71");

    /// <summary>Claim signature (<c>c2cs</c>).</summary>
    public static readonly Guid ClaimSignature = new("63326373-0011-0010-8000-00AA00389B71");
}

/// <summary>
/// Signs a claim. It receives the claim exactly as it is stored in the claim box (deterministic CBOR) and returns the
/// claim signature: a tagged <c>COSE_Sign1</c> structure (CBOR tag 18) with a <see langword="null"/> payload, because the
/// claim is the detached payload (RFC 9052 section 4.1, C2PA signatures).
/// </summary>
/// <param name="claim">The encoded claim.</param>
/// <returns>The encoded <c>COSE_Sign1</c>.</returns>
/// <remarks>
/// To sign with an <see cref="Signing.IProvenanceSigner"/> (the certificate chain plus the key operation), pass
/// <see cref="Signing.CoseSign1.CreateClaimSigner"/>; any other delegate that returns such a structure works too.
/// </remarks>
public delegate byte[] ClaimSigner(ReadOnlySpan<byte> claim);

/// <summary>The per-manifest state that assertions need while their boxes are built.</summary>
internal sealed class ManifestBuildContext(TimeProvider timeProvider, ClaimGeneratorInfo generator)
{
    private readonly Dictionary<IngredientAssertion, HashedUri> _references = [];
    private readonly Dictionary<IngredientAssertion, NestedManifestReference> _nested = [];

    public TimeProvider TimeProvider { get; } = timeProvider;

    public ClaimGeneratorInfo Generator { get; } = generator;

    public void AddReference(IngredientAssertion ingredient, HashedUri reference)
    {
        _references[ingredient] = reference;
    }

    public void AddNestedManifest(IngredientAssertion ingredient, NestedManifestReference nested)
    {
        _nested[ingredient] = nested;
    }

    public bool TryGetReference(IngredientAssertion ingredient, [NotNullWhen(true)] out HashedUri? reference)
    {
        return _references.TryGetValue(ingredient, out reference);
    }

    public bool TryGetNestedManifest(IngredientAssertion ingredient, [NotNullWhen(true)] out NestedManifestReference? nested)
    {
        return _nested.TryGetValue(ingredient, out nested);
    }
}

/// <summary>Hashed URIs to an ingredient's manifest and to that manifest's claim signature.</summary>
internal sealed record NestedManifestReference(HashedUri Manifest, HashedUri ClaimSignature);

/// <summary>
/// Assembles a <see cref="ProvenanceManifest"/> into a C2PA manifest store in JUMBF: the <c>c2pa</c> superbox that holds
/// the manifests of the ingredients (oldest first) and, last, the active manifest with its assertion store
/// (<c>c2pa.assertions</c>), claim (<c>c2pa.claim.v2</c>) and claim signature (<c>c2pa.signature</c>).
/// </summary>
/// <remarks>
/// <para>
/// The output is deterministic: assertion order is the order given, CBOR is deterministic, identifiers are derived from
/// the inputs and the only clock is the injected <see cref="TimeProvider"/> (used for actions without a time).
/// </para>
/// <para>
/// This type does not bind the claim to the asset's bytes (see <see cref="Binding.DataHashBinding"/>), does not
/// embed the store in a file (see <see cref="Embedding.ProvenanceEmbedder"/>) and does not sign by itself. The claim signature comes from the
/// <see cref="ClaimSigner"/>; without one it is a placeholder <c>COSE_Sign1</c> with an all-zero signature of the reserved
/// size, which a validator rejects.
/// </para>
/// <para>
/// Ingredient assertions with a nested <see cref="IngredientAssertion.Manifest"/> are signed by the same signer. The
/// manifests of an <see cref="IngredientAssertion.ManifestStore"/> are copied byte for byte and keep the signatures they have.
/// </para>
/// </remarks>
public sealed class ManifestStoreWriter
{
    /// <summary>The default size of the placeholder signature in bytes: an ES256 signature (r and s as two 32-byte integers).</summary>
    public const int DefaultPlaceholderSignatureSize = 64;

    /// <summary>The label of the manifest store superbox.</summary>
    public const string StoreLabel = "c2pa";

    private const int MaxIngredientDepth = 16;
    private const ulong CoseSign1Tag = 18;

    private readonly TimeProvider _timeProvider;
    private readonly ClaimSigner? _signer;
    private readonly int _placeholderSignatureSize;

    /// <summary>Initializes a writer.</summary>
    /// <param name="timeProvider">The clock for actions without a time, or <see langword="null"/> for <see cref="TimeProvider.System"/>. Pass a fixed provider for reproducible output.</param>
    /// <param name="signer">Signs each claim, or <see langword="null"/> to write a placeholder signature.</param>
    /// <param name="placeholderSignatureSize">The size of the placeholder signature when there is no signer.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="placeholderSignatureSize"/> is negative.</exception>
    public ManifestStoreWriter(
        TimeProvider? timeProvider = null,
        ClaimSigner? signer = null,
        int placeholderSignatureSize = DefaultPlaceholderSignatureSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(placeholderSignatureSize);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _signer = signer;
        _placeholderSignatureSize = placeholderSignatureSize;
    }

    /// <summary>Builds the manifest store box tree.</summary>
    /// <param name="manifest">The active manifest; its ingredient manifests are stored before it.</param>
    /// <returns>The <c>c2pa</c> superbox.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException">An <see cref="IngredientAssertion.ManifestStore"/> cannot be read.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a C2PA rule (see <see cref="ActionsAssertion"/>), refers to an ingredient that is not one of its assertions, nests ingredients too deeply, or the signer returned something other than a tagged <c>COSE_Sign1</c>.</exception>
    public JumbfBox BuildStore(ProvenanceManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        List<JumbfBox> manifests = [];
        JumbfBox active = BuildManifest(manifest, manifests, 1);
        AddManifest(manifests, active);
        return JumbfBox.CreateSuperbox(
            new JumbfDescription(C2paContentTypes.ManifestStore, StoreLabel, requestable: true),
            manifests);
    }

    /// <summary>Builds the manifest store and serializes it.</summary>
    /// <param name="manifest">The active manifest.</param>
    /// <returns>The JUMBF bytes of the manifest store.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">See <see cref="BuildStore"/>.</exception>
    public byte[] Write(ProvenanceManifest manifest)
    {
        return JumbfWriter.Write(BuildStore(manifest));
    }

    private static void AddManifest(List<JumbfBox> manifests, JumbfBox manifest)
    {
        foreach (JumbfBox existing in manifests)
        {
            if (string.Equals(existing.Label, manifest.Label, StringComparison.Ordinal))
            {
                if (HashedUri.ComputeSuperboxHash(existing).AsSpan().SequenceEqual(HashedUri.ComputeSuperboxHash(manifest)))
                {
                    return;
                }

                throw new InvalidOperationException(
                    $"Two different manifests would share the label '{manifest.Label}'; give them different content hashes, titles or assertions.");
            }
        }

        manifests.Add(manifest);
    }

    private static void ValidateActions(IReadOnlyList<ManifestAssertion> assertions)
    {
        bool firstActionsAssertion = true;
        foreach (ManifestAssertion assertion in assertions)
        {
            if (assertion is not ActionsAssertion actions)
            {
                continue;
            }

            for (int i = 0; i < actions.Actions.Count; i++)
            {
                ManifestAction action = actions.Actions[i];
                bool startsAsset = action.Name is ManifestAction.CreatedName or ManifestAction.OpenedName;
                if (startsAsset && !(firstActionsAssertion && i == 0))
                {
                    throw new InvalidOperationException(
                        $"The action '{action.Name}' is allowed only as the first action of the first actions assertion.");
                }

                if (!startsAsset && firstActionsAssertion && i == 0)
                {
                    throw new InvalidOperationException(
                        $"The first action of the first actions assertion must be '{ManifestAction.CreatedName}' or '{ManifestAction.OpenedName}', not '{action.Name}'.");
                }

                if (action.Name == ManifestAction.CreatedName && string.IsNullOrEmpty(action.DigitalSourceType))
                {
                    throw new InvalidOperationException($"The action '{action.Name}' needs a digital source type.");
                }

                if (action.Name is ManifestAction.OpenedName or ManifestAction.PlacedName && action.Ingredients.Count == 0)
                {
                    throw new InvalidOperationException($"The action '{action.Name}' needs an ingredient.");
                }
            }

            firstActionsAssertion = false;
        }
    }

    private static string[] AssignLabels(IReadOnlyList<ManifestAssertion> assertions)
    {
        // C2PA multiple-instance labels: the first keeps the label, later ones get "__1", "__2", ...
        string[] labels = new string[assertions.Count];
        Dictionary<string, int> counts = new(StringComparer.Ordinal);
        for (int i = 0; i < labels.Length; i++)
        {
            string label = assertions[i].Label;
            counts.TryGetValue(label, out int seen);
            counts[label] = seen + 1;
            labels[i] = seen == 0 ? label : string.Create(CultureInfo.InvariantCulture, $"{label}__{seen}");
        }

        return labels;
    }

    private static string AssertionUri(string label)
    {
        return "self#jumbf=" + C2paLabels.AssertionStore + "/" + label;
    }

    /// <summary>Reads a store that a file had and checks that it has what a reference to it needs.</summary>
    /// <param name="store">The bytes of the store.</param>
    /// <param name="options">The limits, or <see langword="null"/> for the default ones.</param>
    /// <returns>The manifests, the active one last.</returns>
    /// <exception cref="FormatException">The store is damaged, exceeds a limit or has no signed manifest.</exception>
    internal static IReadOnlyList<JumbfBox> ReadManifests(ReadOnlyMemory<byte> store, JumbfReaderOptions? options = null)
    {
        JumbfBox root = JumbfReader.ReadSingle(store, options);
        List<JumbfBox> manifests = [.. root.Children.Where(static box => box.IsSuperbox).Select(static box => box.AsRead())];
        if (root.Description?.TypeUuid != C2paContentTypes.ManifestStore
            || manifests.Count == 0
            || manifests.Any(static box => string.IsNullOrEmpty(box.Label))
            || !manifests[^1].TryGetChildByLabel(C2paLabels.Signature, out _))
        {
            throw new FormatException("The data is not a C2PA manifest store with a signed manifest.");
        }

        return manifests;
    }

    private static NestedManifestReference Refer(JumbfBox manifest)
    {
        _ = manifest.TryGetChildByLabel(C2paLabels.Signature, out JumbfBox signature);
        string url = "self#jumbf=/" + StoreLabel + "/" + manifest.Label;
        return new NestedManifestReference(HashedUri.ForSuperbox(url, manifest), HashedUri.ForSuperbox(url + "/" + C2paLabels.Signature, signature));
    }

    private JumbfBox BuildManifest(ProvenanceManifest manifest, List<JumbfBox> store, int depth)
    {
        if (depth > MaxIngredientDepth)
        {
            throw new InvalidOperationException("The ingredient manifests nest deeper than the limit.");
        }

        IReadOnlyList<ManifestAssertion> assertions = manifest.Assertions;
        ValidateActions(assertions);
        string[] labels = AssignLabels(assertions);
        ManifestBuildContext context = new(_timeProvider, manifest.ClaimGenerator);

        // Ingredient manifests go into the store first (depth first), so the active manifest is last.
        foreach (ManifestAssertion assertion in assertions)
        {
            if (assertion is not IngredientAssertion ingredient)
            {
                continue;
            }

            if (!ingredient.ManifestStore.IsEmpty)
            {
                if (ingredient.Manifest is not null)
                {
                    throw new InvalidOperationException("An ingredient has either a manifest or a manifest store, not both.");
                }

                IReadOnlyList<JumbfBox> existing = ReadManifests(ingredient.ManifestStore, ingredient.ReaderOptions);
                foreach (JumbfBox box in existing)
                {
                    AddManifest(store, box);
                }

                context.AddNestedManifest(ingredient, Refer(existing[^1]));
            }
            else if (ingredient.Manifest is { } nestedManifest)
            {
                JumbfBox nested = BuildManifest(nestedManifest, store, depth + 1);
                AddManifest(store, nested);
                context.AddNestedManifest(ingredient, Refer(nested));
            }
        }

        // Actions refer to ingredient assertions by hashed URI, so ingredients and the rest are built first.
        var boxes = new JumbfBox[assertions.Count];
        var references = new HashedUri[assertions.Count];
        for (int pass = 0; pass < 2; pass++)
        {
            for (int i = 0; i < boxes.Length; i++)
            {
                if ((assertions[i] is ActionsAssertion) != (pass == 1))
                {
                    continue;
                }

                JumbfBox box = assertions[i].Build(labels[i], context);
                var reference = HashedUri.ForSuperbox(AssertionUri(labels[i]), box);
                boxes[i] = box;
                references[i] = reference;
                if (assertions[i] is IngredientAssertion ingredient)
                {
                    context.AddReference(ingredient, reference);
                }
            }
        }

        var assertionStore = JumbfBox.CreateSuperbox(
            new JumbfDescription(C2paContentTypes.AssertionStore, C2paLabels.AssertionStore, requestable: true),
            boxes);
        Claim claim = new(manifest.InstanceId, manifest.ClaimGenerator, references, manifest.Title);
        byte[] claimBytes = claim.Encode();
        var claimBox = JumbfBox.CreateSuperbox(
            new JumbfDescription(C2paContentTypes.Claim, Claim.Label, requestable: true),
            [JumbfBox.CreateCbor(claimBytes)]);
        var signatureBox = JumbfBox.CreateSuperbox(
            new JumbfDescription(C2paContentTypes.ClaimSignature, C2paLabels.Signature, requestable: true),
            [JumbfBox.CreateCbor(Sign(claimBytes))]);

        return JumbfBox.CreateSuperbox(
            new JumbfDescription(C2paContentTypes.Manifest, manifest.Label, requestable: true),
            [assertionStore, claimBox, signatureBox]);
    }

    private byte[] Sign(byte[] claimBytes)
    {
        if (_signer is null)
        {
            return CborCodec.Encode(CreateCoseSign1(new byte[_placeholderSignatureSize]));
        }

        byte[] signature = _signer(claimBytes);
        ArgumentNullException.ThrowIfNull(signature, "signer result");
        if (!CborCodec.TryDecode(signature, null, out CborValue? decoded, out string? error))
        {
            throw new InvalidOperationException("The claim signer returned data that is not well-formed CBOR: " + error);
        }

        if (decoded.Kind != CborKind.Tag
            || decoded.TagNumber != CoseSign1Tag
            || decoded.TagContent is not { Kind: CborKind.Array, Items: { Count: 4 } items }
            || items[3].Kind != CborKind.ByteString
            || items[2].Kind != CborKind.Null)
        {
            throw new InvalidOperationException(
                "The claim signer must return a COSE_Sign1 structure (CBOR tag 18) with a null payload and a byte-string signature.");
        }

        return signature;
    }

    private static CborValue CreateCoseSign1(ReadOnlyMemory<byte> signature)
    {
        return CborValue.CreateTag(
            CoseSign1Tag,
            CborValue.CreateArray(
            [
                CborValue.FromByteString(ReadOnlyMemory<byte>.Empty),
                CborValue.CreateMap([]),
                CborValue.Null,
                CborValue.FromByteString(signature),
            ]));
    }
}

/// <summary>Box labels shared by the manifest classes.</summary>
internal static class C2paLabels
{
    public const string AssertionStore = "c2pa.assertions";
    public const string Signature = "c2pa.signature";
}
