using System.Formats.Cbor;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Tests.Signing;

/// <summary>Tests of COSE_Sign1 signing through <see cref="IProvenanceSigner"/> (T40.22.04, FR-ENH-166, FR-ENH-403).</summary>
[TestClass]
public sealed class CoseSign1Tests
{
    // CN=PowerSharp test brainpool, a self-signed certificate on brainpoolP256r1 without its private key.
    private const string BrainpoolCertificate =
        "MIIBfjCCASWgAwIBAgIUfz5nJ4M4Cun7GuHqhXZ5JELnRKIwCgYIKoZIzj0EAwIwJDEiMCAGA1UEAwwZUG93ZXJTaGFycCB0ZXN0IGJyYWlucG9vbDAgFw0y"
        + "NjEyMjMxOTQ2NDBaGA8yMTI2MTEyOTE5NDY0MFowJDEiMCAGA1UEAwwZUG93ZXJTaGFycCB0ZXN0IGJyYWlucG9vbDBaMBQGByqGSM49AgEGCSskAwMCCAEB"
        + "BwNCAAQdMb2hIFnmlXBuzX1kuE7jHZ8JccHm2IBAmKYTC8cmYJAncTADcVoSWEO4kj5t5sM28ylEgbklXiS3itsqiyAYozIwMDAdBgNVHQ4EFgQUjJ/ZYrHA"
        + "Bxww8Ib4w2ZQUc/G9W0wDwYDVR0TAQH/BAUwAwEB/zAKBggqhkjOPQQDAgNHADBEAiAKbxvWYs3/BskxhCqySrrENEdxhbZuQ2Yb2FtH3uC9FgIgW7hkM2ld"
        + "FQpdlaMzpXSzPGsGKfAeZU3RmkH6SrfVjtw=";

    private static readonly byte[] s_payload = "the claim bytes"u8.ToArray();
    private static readonly byte[] s_protectedHeaderStart = [0xA2, 0x01, 0x26, 0x18, 0x21];
    private static readonly string[] s_expectedPayloadParameters =
    [
        "IProvenanceSigner.Sign(ReadOnlySpan`1 data)",
        "X509ProvenanceSigner.Sign(ReadOnlySpan`1 data)",
        "CoseSign1.SignDetached(ReadOnlySpan`1 payload)",
    ];

    private static readonly Lazy<X509Certificate2> s_p256 = new(() => CreateEcdsaCertificate(ECCurve.NamedCurves.nistP256, "P-256"));
    private static readonly Lazy<X509Certificate2> s_p384 = new(() => CreateEcdsaCertificate(ECCurve.NamedCurves.nistP384, "P-384"));
    private static readonly Lazy<X509Certificate2> s_p521 = new(() => CreateEcdsaCertificate(ECCurve.NamedCurves.nistP521, "P-521"));
    private static readonly Lazy<X509Certificate2> s_rsa2048 = new(() => CreateRsaCertificate(2048));
    private static readonly Lazy<X509Certificate2> s_rsa3072 = new(() => CreateRsaCertificate(3072));

    [TestMethod]
    [DataRow(ProvenanceSigningAlgorithm.ES256, "P-256", -7L)]
    [DataRow(ProvenanceSigningAlgorithm.ES384, "P-384", -35L)]
    [DataRow(ProvenanceSigningAlgorithm.ES512, "P-521", -36L)]
    [DataRow(ProvenanceSigningAlgorithm.PS256, "RSA-2048", -37L)]
    [DataRow(ProvenanceSigningAlgorithm.PS384, "RSA-2048", -38L)]
    [DataRow(ProvenanceSigningAlgorithm.PS512, "RSA-3072", -39L)]
    [DataRow(ProvenanceSigningAlgorithm.PS256, "RSA-3072", -37L)]
    public void SignDetached_VerifiesWithThePublicKey_ForEachAlgorithm(ProvenanceSigningAlgorithm algorithm, string key, long coseId)
    {
        X509Certificate2 certificate = GetCertificate(key);
        var signer = new X509ProvenanceSigner(certificate, algorithm: algorithm);

        byte[] cose = CoseSign1.SignDetached(signer, s_payload);

        (byte[] protectedHeader, byte[] signature) = ParseCose(cose, out CborValue root);
        Assert.AreEqual(algorithm, signer.Algorithm);
        Assert.AreEqual(coseId, DecodeProtected(protectedHeader)[1].IntegerValue);
        Assert.AreEqual(18UL, root.TagNumber);
        Assert.IsTrue(VerifySignature(certificate, algorithm, SigStructure(protectedHeader, s_payload), signature));
    }

    [TestMethod]
    [DataRow(ProvenanceSigningAlgorithm.ES256, 64)]
    [DataRow(ProvenanceSigningAlgorithm.ES384, 96)]
    [DataRow(ProvenanceSigningAlgorithm.ES512, 132)]
    public void SignDetached_EcdsaSignatures_AreFixedLengthIeeeP1363(ProvenanceSigningAlgorithm algorithm, int length)
    {
        X509Certificate2 certificate = algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 => s_p256.Value,
            ProvenanceSigningAlgorithm.ES384 => s_p384.Value,
            _ => s_p521.Value,
        };
        var signer = new X509ProvenanceSigner(certificate);

        for (int i = 0; i < 8; i++)
        {
            (_, byte[] signature) = ParseCose(CoseSign1.SignDetached(signer, s_payload), out _);

            // r and s are left-padded to the field size, so the length never varies; an ASN.1 DER signature would.
            Assert.HasCount(length, signature);
        }
    }

    [TestMethod]
    [DataRow(ProvenanceSigningAlgorithm.PS256, "RSA-2048", "SHA256")]
    [DataRow(ProvenanceSigningAlgorithm.PS384, "RSA-2048", "SHA384")]
    [DataRow(ProvenanceSigningAlgorithm.PS512, "RSA-3072", "SHA512")]
    public void SignDetached_RsaPssSignatures_UseASaltAsLongAsTheHash(ProvenanceSigningAlgorithm algorithm, string key, string hash)
    {
        X509Certificate2 certificate = GetCertificate(key);
        var signer = new X509ProvenanceSigner(certificate, algorithm: algorithm);
        (byte[] protectedHeader, byte[] signature) = ParseCose(CoseSign1.SignDetached(signer, s_payload), out _);
        byte[] toBeSigned = SigStructure(protectedHeader, s_payload);

        using RSA publicKey = certificate.GetRSAPublicKey()!;
        (int saltLength, int hashLength, bool consistent) = DecodePss(publicKey, new HashAlgorithmName(hash), toBeSigned, signature);

        Assert.IsTrue(consistent, "the EMSA-PSS encoding hashes to the signed message");
        Assert.AreEqual(hashLength, saltLength);
        Assert.HasCount(publicKey.KeySize / 8, signature);
    }

    [TestMethod]
    public void SignDetached_Tampering_BreaksTheSignature()
    {
        X509Certificate2 certificate = s_p256.Value;
        var signer = new X509ProvenanceSigner(certificate);
        (byte[] protectedHeader, byte[] signature) = ParseCose(CoseSign1.SignDetached(signer, s_payload), out _);
        Assert.IsTrue(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, s_payload), signature));

        // A changed payload, a changed protected header and a changed signature all fail.
        byte[] otherPayload = [.. s_payload];
        otherPayload[0] ^= 1;
        Assert.IsFalse(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, otherPayload), signature));

        byte[] otherHeader = [.. protectedHeader];
        otherHeader[^1] ^= 1;
        Assert.IsFalse(VerifySignature(certificate, signer.Algorithm, SigStructure(otherHeader, s_payload), signature));

        byte[] otherSignature = [.. signature];
        otherSignature[10] ^= 1;
        Assert.IsFalse(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, s_payload), otherSignature));

        // Another key does not verify it either.
        Assert.IsFalse(VerifySignature(s_p384.Value, ProvenanceSigningAlgorithm.ES256, SigStructure(protectedHeader, s_payload), signature));
    }

    [TestMethod]
    public void SignDetached_RsaTampering_BreaksTheSignature()
    {
        X509Certificate2 certificate = s_rsa2048.Value;
        var signer = new X509ProvenanceSigner(certificate);
        (byte[] protectedHeader, byte[] signature) = ParseCose(CoseSign1.SignDetached(signer, s_payload), out _);
        Assert.IsTrue(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, s_payload), signature));

        byte[] otherPayload = [.. s_payload];
        otherPayload[^1] ^= 0x80;
        Assert.IsFalse(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, otherPayload), signature));
        byte[] otherSignature = [.. signature];
        otherSignature[100] ^= 1;
        Assert.IsFalse(VerifySignature(certificate, signer.Algorithm, SigStructure(protectedHeader, s_payload), otherSignature));
    }

    [TestMethod]
    public void SignDetached_WithOneCertificate_HasTheDocumentedHeaders()
    {
        X509Certificate2 certificate = s_p256.Value;
        var signer = new X509ProvenanceSigner(certificate);

        byte[] cose = CoseSign1.SignDetached(signer, s_payload);

        // Tag 18, a four-element array: protected (bstr), unprotected (empty map), payload (null, detached), signature (bstr).
        Assert.AreEqual(0xD2, cose[0]);
        Assert.AreEqual(0x84, cose[1]);
        CborValue root = CborCodec.Decode(cose);
        Assert.AreEqual(CborKind.Tag, root.Kind);
        IReadOnlyList<CborValue> items = root.TagContent.Items;
        Assert.AreEqual(CborKind.ByteString, items[0].Kind);
        Assert.AreEqual(CborKind.Map, items[1].Kind);
        Assert.IsEmpty(items[1].Entries);
        Assert.AreEqual(CborKind.Null, items[2].Kind);
        Assert.AreEqual(CborKind.ByteString, items[3].Kind);

        // The protected map is {1: -7, 33: h'<certificate>'} in deterministic order: key 1 before key 33, a single certificate as a byte string.
        byte[] protectedBytes = items[0].ByteStringValue.ToArray();
        CborValue header = CborCodec.Decode(protectedBytes, new CborDecodeOptions { RequireDeterministic = true });
        Assert.HasCount(2, header.Entries);
        Assert.AreEqual(1L, header.Entries[0].Key.IntegerValue);
        Assert.AreEqual(-7L, header.Entries[0].Value.IntegerValue);
        Assert.AreEqual(33L, header.Entries[1].Key.IntegerValue);
        Assert.AreEqual(CborKind.ByteString, header.Entries[1].Value.Kind);
        CollectionAssert.AreEqual(certificate.RawData, header.Entries[1].Value.ByteStringValue.ToArray());
        CollectionAssert.AreEqual(s_protectedHeaderStart, protectedBytes[..5]);

        // The payload is detached: it is nowhere in the structure.
        Assert.AreEqual(-1, cose.AsSpan().IndexOf(s_payload));
    }

    [TestMethod]
    public void SignDetached_WithSeveralCertificates_WritesAnArrayLeafFirst()
    {
        X509Certificate2 leaf = s_p384.Value;
        X509Certificate2[] intermediates = [s_rsa2048.Value, s_p256.Value];
        var signer = new X509ProvenanceSigner(leaf, intermediates);

        (byte[] protectedHeader, _) = ParseCose(CoseSign1.SignDetached(signer, s_payload), out _);

        Dictionary<long, CborValue> header = DecodeProtected(protectedHeader);
        Assert.AreEqual(-35L, header[1].IntegerValue);
        CborValue chain = header[33];
        Assert.AreEqual(CborKind.Array, chain.Kind);
        Assert.HasCount(3, chain.Items);
        CollectionAssert.AreEqual(leaf.RawData, chain.Items[0].ByteStringValue.ToArray());
        CollectionAssert.AreEqual(intermediates[0].RawData, chain.Items[1].ByteStringValue.ToArray());
        CollectionAssert.AreEqual(intermediates[1].RawData, chain.Items[2].ByteStringValue.ToArray());
        Assert.HasCount(3, signer.CertificateChain);
        CollectionAssert.AreEqual(leaf.RawData, signer.CertificateChain[0].ToArray());
    }

    [TestMethod]
    public void SignDetached_Payload_IsPartOfTheSignedDataButNotTheOutput()
    {
        var recorder = new RecordingSigner(new X509ProvenanceSigner(s_p256.Value));

        byte[] cose = CoseSign1.SignDetached(recorder, s_payload);

        Assert.HasCount(1, recorder.Signed);
        CollectionAssert.AreEqual(SigStructure(ParseCose(cose, out _).Item1, s_payload), recorder.Signed[0]);
        Assert.AreEqual(-1, cose.AsSpan().IndexOf(s_payload));
    }

    [TestMethod]
    public void SignDetached_RejectsASignerThatBreaksTheContract()
    {
        X509Certificate2 certificate = s_p256.Value;
        ReadOnlyMemory<byte>[] chain = [certificate.RawData];
        var inner = new X509ProvenanceSigner(certificate);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CoseSign1.SignDetached(null!, s_payload));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CoseSign1.CreateClaimSigner(null!));

        // Unknown algorithm.
        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => CoseSign1.SignDetached(new FakeSigner((ProvenanceSigningAlgorithm)99, chain, data => inner.Sign(data)), s_payload));

        // Empty chain, or entries that are not DER certificates.
        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => CoseSign1.SignDetached(new FakeSigner(ProvenanceSigningAlgorithm.ES256, [], data => inner.Sign(data)), s_payload));
        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => CoseSign1.SignDetached(new FakeSigner(ProvenanceSigningAlgorithm.ES256, [new byte[] { 1, 2, 3 }], data => inner.Sign(data)), s_payload));
        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => CoseSign1.SignDetached(new FakeSigner(ProvenanceSigningAlgorithm.ES256, [default(ReadOnlyMemory<byte>)], data => inner.Sign(data)), s_payload));

        // An ASN.1 DER ECDSA signature instead of r || s, a short signature, an empty one and none at all.
        using ECDsa ecdsa = certificate.GetECDsaPrivateKey()!;
        byte[] der = ecdsa.SignData(s_payload, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence);
        foreach (byte[]? bad in new byte[]?[] { der, new byte[63], [], null })
        {
            byte[]? result = bad;
            _ = Assert.ThrowsExactly<InvalidOperationException>(
                () => CoseSign1.SignDetached(new FakeSigner(ProvenanceSigningAlgorithm.ES256, chain, _ => result!), s_payload));
        }
    }

    [TestMethod]
    public void X509ProvenanceSigner_ChoosesTheAlgorithmByKey()
    {
        Assert.AreEqual(ProvenanceSigningAlgorithm.ES256, new X509ProvenanceSigner(s_p256.Value).Algorithm);
        Assert.AreEqual(ProvenanceSigningAlgorithm.ES384, new X509ProvenanceSigner(s_p384.Value).Algorithm);
        Assert.AreEqual(ProvenanceSigningAlgorithm.ES512, new X509ProvenanceSigner(s_p521.Value).Algorithm);
        Assert.AreEqual(ProvenanceSigningAlgorithm.PS256, new X509ProvenanceSigner(s_rsa2048.Value).Algorithm);
        Assert.AreEqual(ProvenanceSigningAlgorithm.PS384, new X509ProvenanceSigner(s_rsa3072.Value, algorithm: ProvenanceSigningAlgorithm.PS384).Algorithm);
        Assert.HasCount(1, new X509ProvenanceSigner(s_p256.Value).CertificateChain);
    }

    [TestMethod]
    public void X509ProvenanceSigner_RejectsCertificatesAndAlgorithmsThatDoNotFit()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new X509ProvenanceSigner(null!));

        // Public certificate only: no private key to sign with.
        using X509Certificate2 publicOnly = X509CertificateLoader.LoadCertificate(s_p256.Value.RawData);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(publicOnly));
        using X509Certificate2 publicRsa = X509CertificateLoader.LoadCertificate(s_rsa2048.Value.RawData);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(publicRsa));

        // A curve allows one algorithm; an RSA key only the PS algorithms.
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(s_p256.Value, algorithm: ProvenanceSigningAlgorithm.ES384));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(s_p256.Value, algorithm: ProvenanceSigningAlgorithm.PS256));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(s_rsa2048.Value, algorithm: ProvenanceSigningAlgorithm.ES256));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new X509ProvenanceSigner(s_p256.Value, [null!]));

        // C2PA wants at least 2048 bits of RSA.
        using X509Certificate2 weak = CreateRsaCertificate(1024);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(weak));

        // A curve outside P-256, P-384 and P-521. The certificate is a recorded one, because macOS cannot create a key on such a curve.
        using X509Certificate2 brainpool = X509CertificateLoader.LoadCertificate(Convert.FromBase64String(BrainpoolCertificate));
        ArgumentException curve = Assert.ThrowsExactly<ArgumentException>(() => new X509ProvenanceSigner(brainpool));
        Assert.Contains("P-256, P-384 or P-521", curve.Message);
    }

    [TestMethod]
    public void ManifestStore_BuiltWithARealSigner_ContainsAVerifiableSignatureOverTheClaim()
    {
        X509Certificate2 certificate = s_p256.Value;
        var signer = new X509ProvenanceSigner(certificate);
        var writer = new ManifestStoreWriter(new FixedTimeProvider(), CoseSign1.CreateClaimSigner(signer));
        ProvenanceManifest manifest = CreateNestedManifest(out ProvenanceManifest ingredient);

        JumbfBox store = JumbfReader.ReadSingle(writer.Write(manifest));

        // Both the active manifest and the ingredient's own manifest are signed over exactly their stored claim bytes.
        foreach (string label in new[] { manifest.Label, ingredient.Label })
        {
            Assert.IsTrue(store.TryGetChildByLabel(label, out JumbfBox manifestBox));
            Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.claim.v2", out JumbfBox claimBox));
            Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.signature", out JumbfBox signatureBox));
            byte[] claim = claimBox.Children[0].Payload.ToArray();
            byte[] cose = signatureBox.Children[0].Payload.ToArray();

            (byte[] protectedHeader, byte[] signature) = ParseCose(cose, out _);
            Dictionary<long, CborValue> header = DecodeProtected(protectedHeader);
            Assert.AreEqual(-7L, header[1].IntegerValue);
            CollectionAssert.AreEqual(certificate.RawData, header[33].ByteStringValue.ToArray());
            Assert.IsTrue(VerifySignature(certificate, ProvenanceSigningAlgorithm.ES256, SigStructure(protectedHeader, claim), signature), label);

            // The signature is over this claim and no other.
            byte[] otherClaim = [.. claim];
            otherClaim[^1] ^= 1;
            Assert.IsFalse(VerifySignature(certificate, ProvenanceSigningAlgorithm.ES256, SigStructure(protectedHeader, otherClaim), signature), label);
        }
    }

    [TestMethod]
    public void ManifestStore_BuiltWithAnRsaSigner_ContainsAVerifiableSignatureOverTheClaim()
    {
        X509Certificate2 certificate = s_rsa2048.Value;
        var signer = new X509ProvenanceSigner(certificate, algorithm: ProvenanceSigningAlgorithm.PS384);
        var writer = new ManifestStoreWriter(new FixedTimeProvider(), CoseSign1.CreateClaimSigner(signer));
        ProvenanceManifest manifest = CreateNestedManifest(out _);

        JumbfBox store = JumbfReader.ReadSingle(writer.Write(manifest));

        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.claim.v2", out JumbfBox claimBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.signature", out JumbfBox signatureBox));
        (byte[] protectedHeader, byte[] signature) = ParseCose(signatureBox.Children[0].Payload.ToArray(), out _);
        Assert.AreEqual(-38L, DecodeProtected(protectedHeader)[1].IntegerValue);
        Assert.IsTrue(VerifySignature(certificate, ProvenanceSigningAlgorithm.PS384, SigStructure(protectedHeader, claimBox.Children[0].Payload.ToArray()), signature));
    }

    [TestMethod]
    public void ClaimSigner_UsesTheSignerOnEveryCall()
    {
        var recorder = new RecordingSigner(new X509ProvenanceSigner(s_p256.Value));
        ClaimSigner claimSigner = CoseSign1.CreateClaimSigner(recorder);

        byte[] first = claimSigner(s_payload);
        byte[] second = claimSigner("another claim"u8);

        Assert.HasCount(2, recorder.Signed);
        Assert.IsGreaterThan(0, first.Length);
        CollectionAssert.AreNotEqual(first, second);
    }

    [TestMethod]
    public void ApiSurface_OfTheSigningNamespace_TakesNoRawKeyBytes()
    {
        Type[] types = [.. typeof(IProvenanceSigner).Assembly.GetExportedTypes().Where(static t => t.Namespace == "PowerSharp.Provenance.Signing")];
        Assert.IsGreaterThanOrEqualTo(3, types.Length);

        List<string> payloadParameters = [];
        List<string> violations = [];
        foreach (Type type in types)
        {
            BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
            foreach (MethodBase method in type.GetMembers(flags).OfType<MethodBase>().Where(static m => m.IsPublic || m.IsFamily))
            {
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    string where = $"{type.Name}.{method.Name}({parameter.ParameterType.Name} {parameter.Name})";
                    if (IsPayloadParameter(type, method, parameter))
                    {
                        payloadParameters.Add(where);
                    }
                    else if (IsRawKeyMaterial(parameter.ParameterType, parameter.Name))
                    {
                        violations.Add(where);
                    }
                }
            }

            // Public or protected members that return or expose private key material or key objects are as bad as ones that take it.
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                Type? exposed = member switch
                {
                    PropertyInfo p when p.GetMethod is { IsPublic: true } or { IsFamily: true } => p.PropertyType,
                    FieldInfo { IsPublic: true } f => f.FieldType,
                    _ => null,
                };
                if (exposed is not null && (typeof(AsymmetricAlgorithm).IsAssignableFrom(exposed) || exposed == typeof(ECParameters) || exposed == typeof(RSAParameters)))
                {
                    violations.Add($"{type.Name}.{member.Name}");
                }

                if (member.Name.Contains("PrivateKey", StringComparison.OrdinalIgnoreCase))
                {
                    violations.Add($"{type.Name}.{member.Name}");
                }
            }
        }

        // The only byte-typed parameters are the data that is signed: Sign(data) and SignDetached(signer, payload).
        CollectionAssert.AreEquivalent(s_expectedPayloadParameters, payloadParameters, string.Join(" | ", payloadParameters));
        Assert.AreEqual(string.Empty, string.Join(", ", violations), "raw key material in the public API");
    }

    [TestMethod]
    public void ApiSurfaceCheck_RecognizesRawKeyMaterial()
    {
        // The reflection test above is only worth something if its predicate catches what it is meant to catch.
        Assert.IsTrue(IsRawKeyMaterial(typeof(byte[]), "bytes"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(ReadOnlySpan<byte>), "privateKey"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(ReadOnlyMemory<byte>), "key"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(Span<byte>), "x"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(string), "pem"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(char[]), "password"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(IEnumerable<byte[]>), "chain"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(RSAParameters), "parameters"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(ECParameters), "parameters"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(ECDsa), "signingKey"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(RSA), "rsa"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(CngKey), "k"));
        Assert.IsTrue(IsRawKeyMaterial(typeof(int), "privateKey"));
        Assert.IsFalse(IsRawKeyMaterial(typeof(X509Certificate2), "certificate"));
        Assert.IsFalse(IsRawKeyMaterial(typeof(IEnumerable<X509Certificate2>), "intermediateCertificates"));
        Assert.IsFalse(IsRawKeyMaterial(typeof(ProvenanceSigningAlgorithm?), "algorithm"));
        Assert.IsFalse(IsRawKeyMaterial(typeof(IProvenanceSigner), "signer"));
    }

    private static bool IsPayloadParameter(Type type, MethodBase method, ParameterInfo parameter)
    {
        return parameter.ParameterType == typeof(ReadOnlySpan<byte>)
            && ((method.Name == "Sign" && parameter.Name == "data" && type != typeof(CoseSign1))
                || (method.Name == "SignDetached" && parameter.Name == "payload" && type == typeof(CoseSign1)));
    }

    private static bool IsRawKeyMaterial(Type type, string? name)
    {
        if (name is not null
            && (name.Contains("key", StringComparison.OrdinalIgnoreCase)
                || name.Contains("pem", StringComparison.OrdinalIgnoreCase)
                || name.Contains("password", StringComparison.OrdinalIgnoreCase)
                || name.Contains("secret", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        Type effective = Nullable.GetUnderlyingType(type) ?? type;
        if (effective.IsByRef || effective.IsPointer)
        {
            effective = effective.GetElementType()!;
        }

        if (effective == typeof(byte[]) || effective == typeof(char[]) || effective == typeof(string)
            || effective == typeof(ReadOnlySpan<byte>) || effective == typeof(Span<byte>)
            || effective == typeof(ReadOnlyMemory<byte>) || effective == typeof(Memory<byte>)
            || effective == typeof(ReadOnlySpan<char>) || effective == typeof(ReadOnlyMemory<char>)
            || effective == typeof(System.Security.SecureString) || effective == typeof(Stream)
            || effective == typeof(RSAParameters) || effective == typeof(ECParameters) || effective == typeof(DSAParameters)
            || effective == typeof(CngKey)
            || typeof(AsymmetricAlgorithm).IsAssignableFrom(effective))
        {
            return true;
        }

        return effective.IsGenericType && effective.GetGenericArguments().Any(argument => IsRawKeyMaterial(argument, null));
    }

    private static X509Certificate2 GetCertificate(string key)
    {
        return key switch
        {
            "P-256" => s_p256.Value,
            "P-384" => s_p384.Value,
            "P-521" => s_p521.Value,
            "RSA-2048" => s_rsa2048.Value,
            "RSA-3072" => s_rsa3072.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(key)),
        };
    }

    private static X509Certificate2 CreateEcdsaCertificate(ECCurve curve, string name)
    {
        using var key = ECDsa.Create(curve);
        var request = new CertificateRequest("CN=PowerSharp test " + name, key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 CreateRsaCertificate(int bits)
    {
        using var key = RSA.Create(bits);
        var request = new CertificateRequest("CN=PowerSharp test RSA " + bits, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    /// <summary>Splits a tagged COSE_Sign1 into its protected header bytes and signature, checking the shape on the way.</summary>
    private static (byte[] ProtectedHeader, byte[] Signature) ParseCose(byte[] cose, out CborValue root)
    {
        root = CborCodec.Decode(cose);
        Assert.AreEqual(CborKind.Tag, root.Kind);
        Assert.AreEqual(18UL, root.TagNumber);
        IReadOnlyList<CborValue> items = root.TagContent.Items;
        Assert.HasCount(4, items);
        Assert.AreEqual(CborKind.Null, items[2].Kind, "the claim is the detached payload");
        return (items[0].ByteStringValue.ToArray(), items[3].ByteStringValue.ToArray());
    }

    /// <summary>Decodes a protected header map into an integer-keyed lookup.</summary>
    private static Dictionary<long, CborValue> DecodeProtected(byte[] protectedHeader)
    {
        CborValue map = CborCodec.Decode(protectedHeader);
        return map.Entries.ToDictionary(static e => e.Key.IntegerValue, static e => e.Value);
    }

    /// <summary>
    /// RFC 9052 section 4.4, built with <see cref="CborWriter"/> and not with the library's codec:
    /// <c>["Signature1", protected, h'', payload]</c>.
    /// </summary>
    private static byte[] SigStructure(byte[] protectedHeader, byte[] payload)
    {
        var writer = new CborWriter(CborConformanceMode.Ctap2Canonical);
        writer.WriteStartArray(4);
        writer.WriteTextString("Signature1");
        writer.WriteByteString(protectedHeader);
        writer.WriteByteString([]);
        writer.WriteByteString(payload);
        writer.WriteEndArray();
        return writer.Encode();
    }

    private static bool VerifySignature(X509Certificate2 certificate, ProvenanceSigningAlgorithm algorithm, byte[] toBeSigned, byte[] signature)
    {
        HashAlgorithmName hash = algorithm switch
        {
            ProvenanceSigningAlgorithm.ES256 or ProvenanceSigningAlgorithm.PS256 => HashAlgorithmName.SHA256,
            ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => HashAlgorithmName.SHA384,
            _ => HashAlgorithmName.SHA512,
        };
        if (algorithm <= ProvenanceSigningAlgorithm.ES512)
        {
            using ECDsa? ecdsa = certificate.GetECDsaPublicKey();
            return ecdsa is not null
                && ecdsa.VerifyData(toBeSigned, signature, hash, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
        }

        using RSA? rsa = certificate.GetRSAPublicKey();
        return rsa is not null && rsa.VerifyData(toBeSigned, signature, hash, RSASignaturePadding.Pss);
    }

    /// <summary>
    /// Opens an RSASSA-PSS signature with the public key (RFC 8017 section 9.1.2) and reports the salt length found in the
    /// encoded message, the hash length and whether the encoding is consistent with the message.
    /// </summary>
    private static (int SaltLength, int HashLength, bool Consistent) DecodePss(RSA publicKey, HashAlgorithmName hash, byte[] message, byte[] signature)
    {
        RSAParameters parameters = publicKey.ExportParameters(false);
        var modulus = new BigInteger(parameters.Modulus!, isUnsigned: true, isBigEndian: true);
        var exponent = new BigInteger(parameters.Exponent!, isUnsigned: true, isBigEndian: true);
        int modulusBits = publicKey.KeySize;
        int emBits = modulusBits - 1;
        int emLength = (emBits + 7) / 8;

        var encoded = BigInteger.ModPow(new BigInteger(signature, isUnsigned: true, isBigEndian: true), exponent, modulus);
        byte[] em = new byte[emLength];
        byte[] raw = encoded.ToByteArray(isUnsigned: true, isBigEndian: true);
        raw.CopyTo(em, emLength - raw.Length);

        int hashLength = Hash(hash, []).Length;
        Assert.AreEqual(0xBC, em[^1], "trailer field");
        byte[] maskedDb = em[..(emLength - hashLength - 1)];
        byte[] digest = em[(emLength - hashLength - 1)..^1];
        byte[] mask = Mgf1(hash, digest, maskedDb.Length);
        byte[] db = new byte[maskedDb.Length];
        for (int i = 0; i < db.Length; i++)
        {
            db[i] = (byte)(maskedDb[i] ^ mask[i]);
        }

        // The leftmost 8 * emLen - emBits bits are zero.
        db[0] &= (byte)(0xFF >> ((8 * emLength) - emBits));
        int separator = Array.FindIndex(db, static b => b != 0);
        Assert.AreEqual(1, db[separator], "the padding string ends with 0x01");
        byte[] salt = db[(separator + 1)..];

        byte[] expected = Hash(hash, [.. new byte[8], .. Hash(hash, message), .. salt]);
        return (salt.Length, hashLength, expected.AsSpan().SequenceEqual(digest));
    }

    private static byte[] Mgf1(HashAlgorithmName hash, byte[] seed, int length)
    {
        List<byte> output = [];
        for (uint counter = 0; output.Count < length; counter++)
        {
            byte[] c = [(byte)(counter >> 24), (byte)(counter >> 16), (byte)(counter >> 8), (byte)counter];
            output.AddRange(Hash(hash, [.. seed, .. c]));
        }

        return [.. output.Take(length)];
    }

    private static byte[] Hash(HashAlgorithmName hash, byte[] data)
    {
        return hash.Name switch
        {
            "SHA256" => SHA256.HashData(data),
            "SHA384" => SHA384.HashData(data),
            "SHA512" => SHA512.HashData(data),
            _ => throw new ArgumentOutOfRangeException(nameof(hash)),
        };
    }

    private static ProvenanceManifest CreateNestedManifest(out ProvenanceManifest ingredientManifest)
    {
        var generator = new ClaimGeneratorInfo("PowerSharp", "1.2.3");
        DateTimeOffset when = new(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);
        ingredientManifest = new ProvenanceManifest(
            SHA256.HashData([20]),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, when.AddDays(-1))])],
            "original.pptx",
            generator);
        var ingredient = new IngredientAssertion(IngredientRelationship.ParentOf) { Manifest = ingredientManifest };
        return new ProvenanceManifest(
            SHA256.HashData([21]),
            [
                new ActionsAssertion([ManifestAction.Opened(ingredient, when), ManifestAction.Edited(DigitalSourceTypes.HumanEdits, when.AddMinutes(1))]),
                ingredient,
            ],
            "deck.pdf",
            generator);
    }

    private sealed class FakeSigner(ProvenanceSigningAlgorithm algorithm, ReadOnlyMemory<byte>[] chain, Func<byte[], byte[]> sign) : IProvenanceSigner
    {
        public ProvenanceSigningAlgorithm Algorithm { get; } = algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain { get; } = chain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            return sign(data.ToArray());
        }
    }

    private sealed class RecordingSigner(IProvenanceSigner inner) : IProvenanceSigner
    {
        public List<byte[]> Signed { get; } = [];

        public ProvenanceSigningAlgorithm Algorithm => inner.Algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain => inner.CertificateChain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            Signed.Add(data.ToArray());
            return inner.Sign(data);
        }
    }

    private sealed class FixedTimeProvider : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return new DateTimeOffset(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);
        }
    }
}
