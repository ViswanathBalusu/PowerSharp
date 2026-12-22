// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Encryption;

/// <summary>
/// Tests of <see cref="CertificateKeyEncryptor"/> (T32.17.01, FR-SEC-030). No Office-made file with a certificate key encryptor is available
/// (PowerPoint does not write one), so the files are written by the library and checked against the .NET primitives.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-030")]
public sealed class CertificateKeyEncryptorTests
{
    private static readonly byte[] s_package = Encoding.UTF8.GetBytes(string.Concat(Enumerable.Repeat("plaintext package ", 600)));

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; } = new();

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    private static X509Certificate2 Certificate(string name)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=" + name, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    private static byte[] Write(Run run, params X509Certificate2[] certificates)
    {
        BlobId id = run.Blobs.Add(new MemoryStream(s_package));
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 10);
        var output = new MemoryStream();
        EncryptedContainerWriter.WriteAgile(run.Blobs.Get(id), parameters, "password", output, run.Scope, RandomSource.System, certificates);
        return output.ToArray();
    }

    private static byte[] Decrypt(Run run, byte[] file, X509Certificate2 certificate)
    {
        BlobId id = CertificateKeyEncryptor.Decrypt(new MemoryStream(file), certificate, run.Blobs, run.Scope);
        using Stream stream = run.Blobs.Get(id).OpenRead();
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static byte[] EncryptionInfoOf(Run run, byte[] file)
    {
        using var compound = CompoundFile.Open(new MemoryStream(file), run.Scope);
        using Stream stream = compound.Root.GetStream("EncryptionInfo")!.OpenRead();
        var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    [TestMethod]
    public void EachCertificate_OpensThePackage_AndThePasswordStillDoes()
    {
        using var run = new Run();
        using X509Certificate2 first = Certificate("first");
        using X509Certificate2 second = Certificate("second");

        byte[] file = Write(run, first, second);

        CollectionAssert.AreEqual(s_package, Decrypt(run, file, first));
        CollectionAssert.AreEqual(s_package, Decrypt(run, file, second));
        AgileEncryptionInfo info = EncryptionInfoReader.Read(EncryptionInfoOf(run, file), run.Scope).Agile!;
        Assert.AreEqual(2, info.CertificateKeyEncryptorCount);
        Assert.HasCount(2, info.CertificateKeyEncryptors);
        using var verifier = new AgilePasswordVerifier(info, run.Scope);
        using var password = SecretValue.FromChars("password");
        Assert.IsTrue(verifier.Verify(password));

        // What the file holds is checked with the .NET primitives: the private key decrypts the package key and the HMAC covers the certificate.
        using RSA rsa = first.GetRSAPrivateKey()!;
        byte[] key = rsa.Decrypt(info.CertificateKeyEncryptors[0].EncryptedKeyValue.ToArray(), RSAEncryptionPadding.Pkcs1);
        CollectionAssert.AreEqual(verifier.PackageKey.ToArray(), key);
        CollectionAssert.AreEqual(HMACSHA512.HashData(key, first.RawData), info.CertificateKeyEncryptors[0].CertVerifier.ToArray());
        CollectionAssert.AreEqual(first.RawData, info.CertificateKeyEncryptors[0].Certificate.ToArray());
    }

    [TestMethod]
    public void OtherCertificate_IsRefusedWithPs3207()
    {
        using var run = new Run();
        using X509Certificate2 mine = Certificate("mine");
        using X509Certificate2 other = Certificate("other");
        byte[] file = Write(run, mine);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => Decrypt(run, file, other));

        Assert.AreEqual("PS3207", exception.Code.ToString());
    }

    [TestMethod]
    public void CertificateWithoutPrivateKey_IsAnArgumentError()
    {
        using var run = new Run();
        using X509Certificate2 mine = Certificate("mine");
        using X509Certificate2 publicOnly = X509CertificateLoader.LoadCertificate(mine.RawData);
        byte[] file = Write(run, mine);

        _ = Assert.ThrowsExactly<ArgumentException>(() => Decrypt(run, file, publicOnly));
    }

    [TestMethod]
    public void TamperedKeyValueOrVerifier_IsRefused()
    {
        using var run = new Run();
        using X509Certificate2 mine = Certificate("mine");
        byte[] file = Write(run, mine);
        AgileEncryptionInfo info = EncryptionInfoReader.Read(EncryptionInfoOf(run, file), run.Scope).Agile!;
        AgileCertificateKeyEncryptor good = info.CertificateKeyEncryptors[0];
        byte[] verifier = good.CertVerifier.ToArray();
        verifier[0] ^= 1;
        byte[] keyValue = good.EncryptedKeyValue.ToArray();
        keyValue[10] ^= 1;

        Assert.IsNull(CertificateKeyEncryptor.TryUnlock(info with { CertificateKeyEncryptors = [good with { CertVerifier = [.. verifier] }] }, mine, run.Scope));
        Assert.IsNull(CertificateKeyEncryptor.TryUnlock(info with { CertificateKeyEncryptors = [good with { EncryptedKeyValue = [.. keyValue] }] }, mine, run.Scope));
    }

    [TestMethod]
    public void DamagedCertificateKeyEncryptor_IsNotListedAndThePasswordPathStays()
    {
        using var run = new Run();
        using X509Certificate2 mine = Certificate("mine");
        byte[] info = EncryptionInfoOf(run, Write(run, mine));
        string xml = Encoding.UTF8.GetString(info.AsSpan(8)).Replace("certVerifier=\"", "certVerifier=\"!", StringComparison.Ordinal);

        AgileEncryptionInfo read = EncryptionInfoReader.Read((byte[])[.. info[..8], .. Encoding.UTF8.GetBytes(xml)], run.Scope).Agile!;

        Assert.AreEqual(1, read.CertificateKeyEncryptorCount);
        Assert.IsEmpty(read.CertificateKeyEncryptors);
        Assert.IsNotNull(read.PasswordKeyEncryptor);
    }
}
