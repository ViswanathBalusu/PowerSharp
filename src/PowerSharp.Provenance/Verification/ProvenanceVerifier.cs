// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Verification;

/// <summary>
/// Checks the C2PA manifest of a PNG file, a JPEG file, a PDF file, a package of the PPTX family or a sidecar (spec 40 FR-ENH-164, FR-ENH-408, T40.24.01): the hashes of its assertions, the signature of its claim and that
/// it belongs to the bytes of the file. The active manifest is checked and the ones of its ingredients are not.
/// </summary>
/// <remarks>
/// The input can come from anybody. Whatever it is, the methods give a result: a manifest that is damaged, too large or beyond what they know is <see cref="ManifestStatus.Invalid"/>
/// with a reason. They open no connection: time-stamps and revocation are not checked, and a certificate that is not valid any more is therefore not trusted.
/// </remarks>
public static class ProvenanceVerifier
{
    private const string FirstClaimLabel = "c2pa.claim";
    private const string Self = "self#jumbf=";
    private const int MaxCertificates = 16;
    private const int MaxSourceTypeLength = 128;

    /// <summary>Checks the manifest that a file has inside.</summary>
    /// <param name="asset">The PNG, JPEG or PDF file or the package. Any other file gives <see cref="ManifestStatus.None"/>.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public static VerificationResult Verify(ReadOnlyMemory<byte> asset, ProvenanceVerifierOptions? options = null)
    {
        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        return Judge(ManifestReader.Extract(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize), assertion => assertion.Verify(asset.Span), options);
    }

    /// <summary>Checks the manifest that a file has inside. A package of the PPTX family is read in parts, so it can be larger than the memory.</summary>
    /// <param name="asset">The file: readable and seekable. It is read from its start and not closed.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="asset"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="asset"/> cannot be read or sought, or an option has an invalid value.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static VerificationResult VerifyStream(Stream asset, ProvenanceVerifierOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        if (!asset.CanRead || !asset.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(asset));
        }

        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        if (!ZipManifest.IsZip(asset))
        {
            return asset.Length > Array.MaxLength ? new VerificationResult(ManifestStatus.None, ManifestLocation.None) : Verify(ManifestReader.ReadAll(asset), options);
        }

        return Judge(
            ZipManifest.Find(asset, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize),
            assertion =>
            {
                asset.Position = 0;
                return assertion.Verify(asset);
            },
            options);
    }

    private static VerificationResult Judge(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus> bind, ProvenanceVerifierOptions options)
    {
        return found.Location switch
        {
            ManifestLocation.None => new VerificationResult(ManifestStatus.None, ManifestLocation.None),
            ManifestLocation.Sidecar => new VerificationResult(ManifestStatus.Invalid, ManifestLocation.Sidecar, "This is a sidecar; its file is needed to check it."),
            _ => found.Store is null
                ? new VerificationResult(ManifestStatus.Invalid, found.Location, found.Error)
                : Check(found, bind, options),
        };
    }

    /// <summary>Checks the manifest that lies beside a file.</summary>
    /// <param name="asset">The file, of any format.</param>
    /// <param name="manifestStore">The bytes of the <c>.c2pa</c> file.</param>
    /// <param name="options">The anchors, the limits and the clock, or <see langword="null"/> for the default ones.</param>
    /// <returns>The result.</returns>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public static VerificationResult VerifySidecar(ReadOnlyMemory<byte> asset, ReadOnlyMemory<byte> manifestStore, ProvenanceVerifierOptions? options = null)
    {
        options ??= ProvenanceVerifierOptions.Default;
        options.Validate();
        ManifestReader.Extraction found = ManifestReader.Extract(manifestStore, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize);
        return found is { Location: ManifestLocation.Sidecar, Store: not null }
            ? Check(found, assertion => assertion.Verify(asset.Span), options)
            : new VerificationResult(ManifestStatus.Invalid, ManifestLocation.Sidecar, found.Location == ManifestLocation.Sidecar ? found.Error : "The sidecar is not a manifest store.");
    }

    private static VerificationResult Check(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus> bind, ProvenanceVerifierOptions options)
    {
        try
        {
            return new Verification(found, bind, options).Run();
        }
        catch (InvalidManifestException exception)
        {
            return new VerificationResult(ManifestStatus.Invalid, found.Location, exception.Message);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or ArgumentException or InvalidOperationException or NotSupportedException or OverflowException)
        {
            // The framework refuses some damaged keys and certificates only when they are used. Its text can quote the input.
            return new VerificationResult(ManifestStatus.Invalid, found.Location, "The manifest has a certificate, a key or a value that cannot be used.");
        }
    }

    /// <summary>Ends a check. It never leaves this class.</summary>
    private sealed class InvalidManifestException(string reason) : Exception(reason);

    private sealed class Verification(ManifestReader.Extraction found, Func<DataHashAssertion, DataHashStatus> bind, ProvenanceVerifierOptions options)
    {
        private readonly CborDecodeOptions _cbor = CborDecodeOptions.FromEnhancementLimits(options.Limits);

        public VerificationResult Run()
        {
            if (!JumbfReader.TryRead(found.Store, JumbfReaderOptions.FromEnhancementLimits(options.Limits), out IReadOnlyList<JumbfBox> boxes, out string? error))
            {
                throw new InvalidManifestException("The manifest store cannot be read: " + error);
            }

            JumbfBox manifest = boxes is [{ IsSuperbox: true, Label: ManifestStoreWriter.StoreLabel } store] && store.Children.LastOrDefault(static box => box.IsSuperbox) is { } active
                ? active
                : throw new InvalidManifestException("The manifest store has no manifest.");
            RequireType(boxes[0], C2paContentTypes.ManifestStore);
            RequireType(manifest, C2paContentTypes.Manifest);
            JumbfBox claimBox = Single(manifest, Claim.Label) ?? Single(manifest, FirstClaimLabel) ?? throw new InvalidManifestException("The manifest has no claim.");
            RequireType(claimBox, C2paContentTypes.Claim);
            JumbfBox signatureBox = Single(manifest, C2paLabels.Signature) ?? throw new InvalidManifestException("The manifest has no signature.");
            RequireType(signatureBox, C2paContentTypes.ClaimSignature);
            JumbfBox assertions = Single(manifest, C2paLabels.AssertionStore) ?? throw new InvalidManifestException("The manifest has no assertions.");
            RequireType(assertions, C2paContentTypes.AssertionStore);
            ReadOnlyMemory<byte> claimBytes = ContentOf(claimBox, "claim");
            CborValue claim = Decode(claimBytes, "claim");
            if (claim.Kind != CborKind.Map || TextOf(claim, "signature") is not { } signatureUri || !Names(signatureUri, manifest, C2paLabels.Signature))
            {
                throw new InvalidManifestException("The claim does not name its signature.");
            }

            // The signature first: nothing else of the manifest means anything without it.
            (ProvenanceSigningAlgorithm algorithm, X509Certificate2Collection certificates) = CheckSignature(ContentOf(signatureBox, "signature"), claimBytes.Span);
            try
            {
                List<JumbfBox> declared = CheckAssertions(claim, manifest, assertions);
                bool hasUncoveredBytes = CheckBinding(declared);
                (SignerTrust trust, string? reason) = CheckTrust(certificates);
                return new VerificationResult(ManifestStatus.Valid, found.Location)
                {
                    Trust = trust,
                    TrustReason = reason,
                    Signer = MessageText.Sanitize(certificates[0].Subject),
                    Algorithm = algorithm,
                    ClaimGenerator = GeneratorOf(claim),
                    Title = TextOf(claim, "dc:title") is { } title ? MessageText.Sanitize(title) : null,
                    DigitalSourceTypes = SourceTypesOf(declared),
                    HasUncoveredBytes = hasUncoveredBytes,
                };
            }
            finally
            {
                foreach (X509Certificate2 certificate in certificates)
                {
                    certificate.Dispose();
                }
            }
        }

        // Nothing signs the boxes around the claim, so another reader could take a box of another type for something else.
        private static void RequireType(JumbfBox box, Guid type)
        {
            if (box.Description?.TypeUuid != type)
            {
                throw new InvalidManifestException("A box of the manifest has a wrong or unknown type: " + MessageText.Sanitize(box.Label) + ".");
            }
        }

        private static JumbfBox? Single(JumbfBox parent, string label)
        {
            JumbfBox? result = null;
            foreach (JumbfBox child in parent.Children)
            {
                if (string.Equals(child.Label, label, StringComparison.Ordinal))
                {
                    // Two boxes of a name would let one be checked and the other be read.
                    result = result is null ? child : throw new InvalidManifestException("The manifest has two boxes with the name " + label + ".");
                }
            }

            return result;
        }

        private static ReadOnlyMemory<byte> ContentOf(JumbfBox box, string what)
        {
            return box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox content) ? content.Payload : throw new InvalidManifestException("The " + what + " has no CBOR content.");
        }

        private static string? TextOf(CborValue map, string key)
        {
            return map.Kind == CborKind.Map && map.TryGetValue(key, out CborValue? value) && value.Kind == CborKind.TextString ? value.TextValue : null;
        }

        // A URI of the manifest itself is relative to it, or absolute with its label.
        private static bool Names(string uri, JumbfBox manifest, string path)
        {
            return uri.StartsWith(Self, StringComparison.Ordinal)
                && (uri.AsSpan(Self.Length).SequenceEqual(path)
                    || uri.AsSpan(Self.Length).SequenceEqual("/" + ManifestStoreWriter.StoreLabel + "/" + manifest.Label + "/" + path));
        }

        private static string? GeneratorOf(CborValue claim)
        {
            if (claim.TryGetValue("claim_generator_info", out CborValue? info))
            {
                // One map in the second version of the claim, a list of them in the first.
                CborValue? first = info.Kind == CborKind.Array && info.Items.Count > 0 ? info.Items[0] : info;
                if (TextOf(first, "name") is { } name)
                {
                    return MessageText.Sanitize(TextOf(first, "version") is { } version ? name + "/" + version : name);
                }
            }

            return TextOf(claim, "claim_generator") is { } text ? MessageText.Sanitize(text) : null;
        }

        private CborValue Decode(ReadOnlyMemory<byte> data, string what)
        {
            return CborCodec.TryDecode(data, _cbor, out CborValue? value, out string? error) ? value : throw new InvalidManifestException("The " + what + " cannot be read: " + error);
        }

        // Every assertion of the store has to be in the claim with its hash, and every one of the claim in the store.
        private static List<JumbfBox> CheckAssertions(CborValue claim, JumbfBox manifest, JumbfBox assertions)
        {
            string claimAlgorithm = TextOf(claim, "alg") ?? Claim.HashAlgorithm;
            var declared = new List<JumbfBox>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (string list in new[] { "created_assertions", "gathered_assertions", "assertions" })
            {
                if (!claim.TryGetValue(list, out CborValue? items))
                {
                    continue;
                }

                if (items.Kind != CborKind.Array)
                {
                    throw new InvalidManifestException("The claim has a wrong list of assertions.");
                }

                foreach (CborValue item in items.Items)
                {
                    if (TextOf(item, "url") is not { } url || !item.TryGetValue("hash", out CborValue? hash) || hash.Kind != CborKind.ByteString)
                    {
                        throw new InvalidManifestException("The claim has a wrong list of assertions.");
                    }

                    string label = url[(url.LastIndexOf('/') + 1)..];
                    if (!Names(url, manifest, C2paLabels.AssertionStore + "/" + label) || Single(assertions, label) is not { IsSuperbox: true } box)
                    {
                        throw new InvalidManifestException("The claim names an assertion that is not there.");
                    }

                    if (!seen.Add(label))
                    {
                        throw new InvalidManifestException("The claim names an assertion twice.");
                    }

                    if (!DataHashing.TryGetAlgorithm(TextOf(item, "alg") ?? claimAlgorithm, out HashAlgorithmName algorithm))
                    {
                        throw new InvalidManifestException("The hash algorithm of an assertion is not supported.");
                    }

                    if (!CryptographicOperations.FixedTimeEquals(CryptographicOperations.HashData(algorithm, HashedUri.ContentOf(box)), hash.ByteStringValue.Span))
                    {
                        throw new InvalidManifestException("An assertion was changed: " + MessageText.Sanitize(label) + ".");
                    }

                    declared.Add(box);
                }
            }

            return declared.Count == assertions.Children.Count ? declared : throw new InvalidManifestException("The manifest has an assertion that the claim does not name.");
        }

        private bool CheckBinding(List<JumbfBox> declared)
        {
            JumbfBox box = declared.SingleOrDefault(static box => box.Label == DataHashBinding.AssertionLabel)
                ?? throw new InvalidManifestException("The manifest is not bound to the bytes of the file by a data hash, the only binding that is supported.");
            if (!DataHashAssertion.TryParse(Decode(ContentOf(box, "data hash"), "data hash"), out DataHashAssertion? assertion))
            {
                throw new InvalidManifestException("The data hash cannot be read.");
            }

            switch (bind(assertion))
            {
                case DataHashStatus.Valid:
                    return assertion.Exclusions.Any(range => !found.Covers(range));
                case DataHashStatus.HashMismatch:
                    throw new InvalidManifestException("The file was changed after it was signed.");
                case DataHashStatus.InvalidExclusions:
                    throw new InvalidManifestException("The data hash leaves out bytes that the file does not have.");
                default:
                    throw new InvalidManifestException("The algorithm of the data hash is not supported.");
            }
        }

        private List<string> SourceTypesOf(List<JumbfBox> declared)
        {
            var types = new List<string>();
            foreach (JumbfBox box in declared)
            {
                if (box.Label is not { } label || !label.StartsWith("c2pa.actions", StringComparison.Ordinal))
                {
                    continue;
                }

                CborValue content = Decode(ContentOf(box, "list of actions"), "list of actions");
                if (content.Kind == CborKind.Map && content.TryGetValue("actions", out CborValue? actions) && actions.Kind == CborKind.Array)
                {
                    foreach (CborValue action in actions.Items)
                    {
                        if (TextOf(action, "digitalSourceType") is { } type && CleanSourceType(type) is var clean && !types.Contains(clean, StringComparer.Ordinal))
                        {
                            types.Add(clean);
                        }
                    }
                }
            }

            return types;
        }

        // The URIs that count are longer than what a message keeps of a text, so they are kept whole.
        private static string CleanSourceType(string type)
        {
            return type is DigitalSourceTypes.TrainedAlgorithmicMedia or DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia
                ? type
                : type.Length <= MaxSourceTypeLength ? MessageText.Escape(type) : MessageText.Sanitize(type);
        }

        private (ProvenanceSigningAlgorithm Algorithm, X509Certificate2Collection Certificates) CheckSignature(ReadOnlyMemory<byte> signature, ReadOnlySpan<byte> claim)
        {
            CborValue cose = Decode(signature, "signature");
            if (cose.Kind == CborKind.Tag && cose.TagNumber == CoseSign1.Tag)
            {
                cose = cose.TagContent;
            }

            if (cose is not { Kind: CborKind.Array, Items: [{ Kind: CborKind.ByteString } header, { Kind: CborKind.Map } unprotectedHeader, { Kind: CborKind.Null }, { Kind: CborKind.ByteString } value] })
            {
                throw new InvalidManifestException("The signature is not a COSE signature without its payload.");
            }

            CborValue protectedHeader = Decode(header.ByteStringValue, "header of the signature");
            if (protectedHeader.Kind != CborKind.Map || !protectedHeader.TryGetValue(CoseSign1.AlgorithmLabel, out CborValue? id) || id.Kind != CborKind.Integral || !TryGetAlgorithm(id.IntegerValue, out ProvenanceSigningAlgorithm algorithm))
            {
                throw new InvalidManifestException("The algorithm of the signature is not supported.");
            }

            // The padding is the only part of the store that nothing signs and nobody reads.
            if (unprotectedHeader.TryGetValue(CoseSignatureParts.PadLabel, out CborValue? pad) && pad.Kind == CborKind.ByteString && pad.ByteStringValue.Span.ContainsAnyExcept((byte)0))
            {
                throw new InvalidManifestException("The padding of the signature has content.");
            }

            X509Certificate2Collection certificates = ReadCertificates(protectedHeader, unprotectedHeader);
            byte[] signed = CoseSign1.EncodeSignatureStructure(header.ByteStringValue.ToArray(), claim);
            return IsSignedBy(certificates[0], algorithm, signed, value.ByteStringValue.Span)
                ? (algorithm, certificates)
                : throw new InvalidManifestException("The signature does not fit the claim.");
        }

        private static X509Certificate2Collection ReadCertificates(CborValue protectedHeader, CborValue unprotectedHeader)
        {
            // The first versions of C2PA had the chain in the unprotected header.
            if (!protectedHeader.TryGetValue(CoseSign1.X5ChainLabel, out CborValue? chain) && !unprotectedHeader.TryGetValue(CoseSign1.X5ChainLabel, out chain) && !unprotectedHeader.TryGetValue("x5chain", out chain))
            {
                throw new InvalidManifestException("The signature has no certificate.");
            }

            IReadOnlyList<CborValue> items = chain.Kind == CborKind.Array ? chain.Items : [chain];
            if (items.Count is 0 or > MaxCertificates || items.Any(static item => item.Kind != CborKind.ByteString))
            {
                throw new InvalidManifestException("The list of certificates is wrong.");
            }

            var certificates = new X509Certificate2Collection();
            try
            {
                foreach (CborValue item in items)
                {
                    _ = certificates.Add(X509CertificateLoader.LoadCertificate(item.ByteStringValue.Span));
                }
            }
            catch (CryptographicException)
            {
                throw new InvalidManifestException("A certificate cannot be read.");
            }

            return certificates;
        }

        private static bool TryGetAlgorithm(long id, out ProvenanceSigningAlgorithm algorithm)
        {
            foreach (ProvenanceSigningAlgorithm candidate in Enum.GetValues<ProvenanceSigningAlgorithm>())
            {
                if (CoseSign1.GetCoseAlgorithmId(candidate) == id)
                {
                    algorithm = candidate;
                    return true;
                }
            }

            algorithm = default;
            return false;
        }

        private static bool IsSignedBy(X509Certificate2 certificate, ProvenanceSigningAlgorithm algorithm, byte[] data, ReadOnlySpan<byte> signature)
        {
            HashAlgorithmName hash = algorithm switch
            {
                ProvenanceSigningAlgorithm.ES256 or ProvenanceSigningAlgorithm.PS256 => HashAlgorithmName.SHA256,
                ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => HashAlgorithmName.SHA384,
                _ => HashAlgorithmName.SHA512,
            };
            if (algorithm is ProvenanceSigningAlgorithm.PS256 or ProvenanceSigningAlgorithm.PS384 or ProvenanceSigningAlgorithm.PS512)
            {
                using RSA? rsa = certificate.GetRSAPublicKey();
                return rsa is { KeySize: >= 2048 } && rsa.VerifyData(data, signature, hash, RSASignaturePadding.Pss);
            }

            using ECDsa? ecdsa = certificate.GetECDsaPublicKey();
            return ecdsa is not null && ecdsa.VerifyData(data, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        private (SignerTrust Trust, string? Reason) CheckTrust(X509Certificate2Collection certificates)
        {
            if (options.TrustAnchors.Count == 0)
            {
                return (SignerTrust.NotChecked, null);
            }

            if (certificates[0].Extensions.OfType<X509KeyUsageExtension>().Any(static usage => (usage.KeyUsages & X509KeyUsageFlags.DigitalSignature) == 0))
            {
                return (SignerTrust.Untrusted, "The certificate is not one for signatures.");
            }

            using var chain = new X509Chain();
            X509ChainPolicy policy = chain.ChainPolicy;
            policy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            policy.RevocationMode = X509RevocationMode.NoCheck;
            policy.DisableCertificateDownloads = true;
            policy.VerificationTimeIgnored = false;
            policy.VerificationTime = options.TimeProvider.GetUtcNow().LocalDateTime;
            foreach (ReadOnlyMemory<byte> anchor in options.TrustAnchors)
            {
                _ = policy.CustomTrustStore.Add(X509CertificateLoader.LoadCertificate(anchor.Span));
            }

            policy.ExtraStore.AddRange(certificates);
            try
            {
                if (chain.Build(certificates[0]))
                {
                    return (SignerTrust.Trusted, null);
                }

                bool isTime = chain.ChainStatus.Any(static status => status.Status == X509ChainStatusFlags.NotTimeValid);
                return (SignerTrust.Untrusted, isTime ? "A certificate is not valid at the time of the check." : "The certificate does not lead to a trust anchor.");
            }
            finally
            {
                foreach (X509ChainElement element in chain.ChainElements)
                {
                    element.Certificate.Dispose();
                }

                foreach (X509Certificate2 anchor in policy.CustomTrustStore)
                {
                    anchor.Dispose();
                }
            }
        }
    }
}
