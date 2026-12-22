// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;

using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;

namespace PowerSharp.Tests.Security;

/// <summary>
/// One breach of every bound of FR-SEC-230 and the size inconsistencies of FR-SEC-231 (T32.13.01). The bound of the timestamp token is breached in
/// <c>XadesVerifierTests.TokenLargerThan64KiB_IsTooLarge</c>. The expected values are the literals of the specification.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-230")]
[Requirement("FR-SEC-231")]
public sealed class SecurityLimitsTests
{
    private sealed class Run : IDisposable
    {
        public Run()
        {
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        }

        public OperationScope Scope { get; }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    [TestMethod]
    public void Limits_AreThoseOfTheSpecification()
    {
        long[] actual =
        [
            SecurityLimits.MaxSpinCount, ResourceLimits.Server.MaxEncryptionSpinCount, EncryptionInfoReader.MaxEncryptionInfoBytes, SecurityLimits.MaxSaltSize,
            SignatureReadLimits.Default.MaxSignatures, SignatureReadLimits.Default.MaxReferences, SignatureReadLimits.Default.MaxPartBytes,
            SignatureVerifier.MaxChainLength, XadesVerifier.MaxTimestampTokenBytes, SecurityLimits.MaxLabelsPerDocument,
        ];
        long[] specified = [10_000_000, 10_000_000, 1_048_576, 65_536, 64, 100_000, 16_777_216, 16, 65_536, 256];

        CollectionAssert.AreEqual(specified, actual);
    }

    [TestMethod]
    public void SpinCountOfIntMaxValue_FailsBeforeAnyHashing()
    {
        var parameters = new AgileCipherParameters(16, 16, 256, 64, EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, [.. new byte[16]]);
        var encryptor = new AgilePasswordKeyEncryptor(int.MaxValue, parameters, [], [], []);
        using var run = new Run();

        // The first attempt pays the compilation; the fastest of the following ones is measured.
        TimeSpan fastest = TimeSpan.MaxValue;
        for (int i = 0; i < 6; i++)
        {
            long start = Stopwatch.GetTimestamp();
            ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
                () => AgileKeyDerivation.DeriveIteratedHash(encryptor, "secret", run.Scope));
            TimeSpan elapsed = Stopwatch.GetElapsedTime(start);
            if (i > 0 && elapsed < fastest)
            {
                fastest = elapsed;
            }

            Assert.AreEqual(10_000_000L, exception.ConfiguredValue);
        }

        Assert.IsLessThan(TimeSpan.FromMilliseconds(10), fastest);
    }

    [TestMethod]
    public void EncryptionInfoAboveOneMebibyte_IsRefused()
    {
        byte[] info = new byte[1_048_577];
        BinaryPrimitives.WriteUInt32LittleEndian(info, 0x0004_0004);
        BinaryPrimitives.WriteUInt32LittleEndian(info.AsSpan(4), 0x40);
        using var run = new Run();

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => EncryptionInfoReader.Read(info, run.Scope));

        Assert.AreEqual("PS3208", exception.Code.ToString());
        Assert.Contains("1048577", exception.Message);
    }

    [TestMethod]
    [DataRow(65_536, false)]
    [DataRow(65_537, true)]
    public void SaltSizeAboveTheBound_IsRefused(int saltSize, bool refused)
    {
        string salt = Convert.ToBase64String(new byte[saltSize]);
        string xml = "<encryption xmlns=\"http://schemas.microsoft.com/office/2006/encryption\"><keyData saltSize=\"" + saltSize
            + "\" blockSize=\"16\" keyBits=\"256\" hashSize=\"64\" cipherAlgorithm=\"AES\" cipherChaining=\"ChainingModeCBC\" hashAlgorithm=\"SHA512\" saltValue=\""
            + salt + "\"/></encryption>";
        byte[] info = [4, 0, 4, 0, 0x40, 0, 0, 0, .. Encoding.UTF8.GetBytes(xml)];
        using var run = new Run();

        EncryptionInfoReadResult result = EncryptionInfoReader.TryRead(info, run.Scope);

        Assert.AreEqual(refused, result.Agile is null);
        Assert.AreEqual(refused ? "PS3208" : null, result.Rejection?.Descriptor.Code.ToString());
    }

    [TestMethod]
    public void SignaturesAboveTheBound_AreRefused()
    {
        using var run = new Run();
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Locate(run, 65, "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"/>"));

        Assert.AreEqual("MaxSignaturesPerPackage", exception.LimitId.Name);
        Assert.AreEqual(64L, exception.ConfiguredValue);
    }

    [TestMethod]
    public void ReferencesAboveTheBound_AreRefused()
    {
        string xml = "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\"><SignedInfo>"
            + string.Concat(Enumerable.Repeat("<Reference URI=\"#a\"/>", 100_001)) + "</SignedInfo></Signature>";
        using var run = new Run();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Locate(run, 1, xml));

        Assert.AreEqual("MaxReferencesPerSignature", exception.LimitId.Name);
    }

    [TestMethod]
    public void SignaturePartAboveTheBound_IsRefused()
    {
        string xml = "<Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\">" + new string(' ', 16 * 1024 * 1024) + "</Signature>";
        using var run = new Run();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Locate(run, 1, xml));

        Assert.AreEqual("MaxSignaturePartBytes", exception.LimitId.Name);
    }

    [TestMethod]
    [DataRow(8, false)]
    [DataRow(15, true)]
    public void ChainLongerThanSixteenCertificates_IsNotTrusted(int intermediates, bool untrusted)
    {
        var time = new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero);
        List<X509Certificate2> chain = [];
        X509Certificate2 issuer = Issue("CN=Limit Root", null, true, 1);
        X509Certificate2 root = issuer;
        for (int i = 0; i < intermediates; i++)
        {
            issuer = Issue("CN=Limit CA " + i, issuer, true, 2 + i);
            chain.Add(issuer);
        }

        // Root, the intermediates and the leaf: 17 certificates are never trusted. A shorter chain is; the platform may stop before 16.
        // (Windows stops at 13.)
        X509Certificate2 leaf = Issue("CN=Limit Leaf", issuer, false, 100);
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
        policy.CustomTrustStore.Add(root);

        ChainProblems problems = SignatureVerifier.EvaluateChain(leaf, policy, time, chain);

        Assert.AreEqual(untrusted, problems.HasFlag(ChainProblems.Untrusted), problems.ToString());
    }

    [TestMethod]
    public void LabelsAboveTheBound_AreRefused()
    {
        var presentation = Presentation.Create();
        SensitivityLabelCollection labels = presentation.Security.SensitivityLabels;
        for (int i = 1; i <= 256; i++)
        {
            _ = labels.Set(new Guid(i, 0, 0, new byte[8]), Guid.Parse("11111111-1111-1111-1111-111111111111"), LabelAssignmentMethod.Standard);
        }

        ResourceLimitExceededException exception = Assert.Throws<ResourceLimitExceededException>(
            () => labels.Set(new Guid(257, 0, 0, new byte[8]), Guid.Parse("11111111-1111-1111-1111-111111111111"), LabelAssignmentMethod.Standard));

        Assert.AreEqual(256L, exception.ConfiguredValue);
    }

    [TestMethod]
    [DataRow(0, 0, false)]
    [DataRow(1, 0, true)]
    [DataRow(-1, 0, true)]
    [DataRow(-16, 0, true)]
    [DataRow(0, 1_000, true)]
    public void EncryptedPackageSizeInconsistencies_RaisePs3208(int bytesAddedOrCut, int declaredExtra, bool damaged)
    {
        using var run = new Run();
        using var blobs = new BlobStore();
        (byte[] stream, AgileEncryptionInfo info, byte[] key) = Encrypt(run.Scope, 100);
        byte[] changed = new byte[stream.Length + bytesAddedOrCut];
        stream.AsSpan(0, Math.Min(stream.Length, changed.Length)).CopyTo(changed);
        BinaryPrimitives.WriteUInt64LittleEndian(changed, (ulong)(100 + declaredExtra));

        foreach (bool seekable in new[] { true, false })
        {
            Stream source = seekable ? new MemoryStream(changed) : new ForwardOnlyStream(changed);
            if (damaged)
            {
                CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
                    () => EncryptedPackageReader.DecryptAgile(source, info, key, blobs, run.Scope));
                Assert.AreEqual("PS3208", exception.Code.ToString());
            }
            else
            {
                _ = EncryptedPackageReader.DecryptAgile(source, info, key, blobs, run.Scope);
            }
        }
    }

    private static (byte[] Stream, AgileEncryptionInfo Info, byte[] Key) Encrypt(OperationScope scope, int size)
    {
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha256, 256, 1);
        using var encryptor = AgileEncryptor.Create(parameters, "secret", RandomSource.System, scope);
        using var blobs = new BlobStore();
        BlobId id = blobs.Add(new MemoryStream(new byte[size]));
        using Stream source = encryptor.CreatePackageSource(blobs.Get(id), scope).OpenRead();
        var bytes = new MemoryStream();
        source.CopyTo(bytes);
        AgileEncryptionInfo info = encryptor.Describe(new AgileDataIntegrity([], []));
        using var verifier = new AgilePasswordVerifier(info, scope);
        using var secret = SecretValue.FromChars("secret");
        Assert.IsTrue(verifier.Verify(secret));
        return (bytes.ToArray(), info, verifier.PackageKey.ToArray());
    }

    private static LocatedSignatures Locate(Run run, int signatures, string xml)
    {
        const string SignatureType = "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument", "ppt/presentation.xml");
        builder.AddPart("/ppt/presentation.xml", "application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml", "<p:presentation xmlns:p=\"urn:p\"/>");
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin", "_xmlsignatures/origin.sigs");
        var origin = new BuilderPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        for (int i = 0; i < signatures; i++)
        {
            origin.AddRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig" + i + ".xml");
        }

        builder.AddPart(origin);
        for (int i = 0; i < signatures; i++)
        {
            builder.AddPart("/_xmlsignatures/sig" + i + ".xml", SignatureType, xml);
        }

        using var source = new MemoryStream(builder.Build(), writable: false);
        using var package = OpcPackage.Open(source, new PackageReadOptions(), run.Scope);
        return OpcSignatureLocator.Locate(package, run.Scope);
    }

    private static X509Certificate2 Issue(string name, X509Certificate2? issuer, bool authority, int serial)
    {
        using var key = RSA.Create(2048);
        var request = new CertificateRequest(name, key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(authority, false, 0, true));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, false));
        var from = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var to = new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);
        if (issuer is null)
        {
            return request.CreateSelfSigned(from, to);
        }

        using X509Certificate2 issued = request.Create(issuer, from, to, BitConverter.GetBytes(serial));
        return issued.CopyWithPrivateKey(key);
    }

    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
