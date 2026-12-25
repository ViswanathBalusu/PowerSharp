// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security.Signatures;

/// <summary>
/// Tests of <see cref="CryptoApiSignatureReader"/> (T32.09.02, FR-SEC-171). The hash of [MS-OFFCRYPTO] 2.5.1.5 and the structures of 2.5.1.2 and
/// 2.5.1.3 are written out here by hand and signed with the certificate of the tests.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-171")]
public sealed class CryptoApiSignatureReaderTests
{
    // 2026-01-01T00:00:00Z as a FILETIME.
    private const long SignTime = 134116992000000000L;

    private static byte[] Text(string value)
    {
        return Encoding.Unicode.GetBytes(value);
    }

    private static byte[] Stored(long fileTime)
    {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)(fileTime >> 32));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)fileTime);
        return bytes;
    }

    // Root: class identifier; streams Current User (name only), PowerPoint Document, \x05SummaryInformation (sorted as SummaryInformation);
    // storage Data: class identifier, stream a. \x06DataSpaces and _signatures are not hashed.
    private static byte[] Hashed()
    {
        return [
            .. new byte[16],
            .. Text("Current User"),
            .. Text("PowerPoint Document"), 1, 2,
            .. Text("\u0005SummaryInformation"), 3,
            .. Text("Data"), .. new byte[16], .. Text("a"), 4];
    }

    private static byte[] Signature(byte[] data)
    {
        byte[] fileTime = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(fileTime, SignTime);
#pragma warning disable CA5351 // The format defines MD5.
        byte[] final = MD5.HashData([.. MD5.HashData(data), .. fileTime]);
#pragma warning restore CA5351
        using RSA key = RsaCertificate.GetRSAPrivateKey()!;
        byte[] signature = key.SignHash(final, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1);
        Array.Reverse(signature);
        return signature;
    }

    /// <summary>Makes the signature stream of a file.</summary>
    /// <param name="hashed">What is hashed of the file, or <see langword="null"/> for the one of these tests.</param>
    internal static byte[] Structure(byte[]? hashed = null)
    {
        byte[] signature = Signature(hashed ?? Hashed());
        byte[] certificate = RsaCertificate.RawData;
        var info = new MemoryStream();
        var writer = new BinaryWriter(info);
        writer.Write(1); // SignerLength
        writer.Write(1); // IssuerLength
        writer.Write(Stored(SignTime)); // ExpireTime
        writer.Write(Stored(SignTime));
        writer.Write(0x8003);
        writer.Write(signature.Length);
        writer.Write(certificate.Length);
        writer.Write(0); // Version
        writer.Write(0); // SerialNumberSize
        writer.Write(0); // IssuerBlobSize
        writer.Write(0); // Reserved
        writer.Write(Text("s\0"));
        writer.Write(Text("i\0"));
        writer.Write(signature);
        writer.Write(certificate);
        var stream = new MemoryStream();
        var output = new BinaryWriter(stream);
        output.Write(0); // CertificateSize: no intermediate certificates.
        output.Write(0); // Reserved
        output.Write((int)info.Length);
        output.Write(info.ToArray());
        output.Write(0); // EndMarker
        return stream.ToArray();
    }

    private static DigitalSignature Verify(byte[] document, bool allowWeak = true)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Create(CfbVersion.V3);
        file.Root.AddStream("\u0005SummaryInformation").SetContent(new byte[] { 3 });
        file.Root.AddStream("PowerPoint Document").SetContent(document);
        file.Root.AddStream("Current User").SetContent(new byte[] { 9, 9, 9 });
        file.Root.AddStorage("Data").AddStream("a").SetContent(new byte[] { 4 });
        file.Root.AddStorage("\u0006DataSpaces").AddStream("skipped").SetContent(new byte[] { 5 });
        file.Root.AddStream("_signatures").SetContent(Structure());

        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        policy.CustomTrustStore.Add(RsaCertificate);
        var options = new VerificationOptions { ChainPolicy = policy, AllowSha1 = allowWeak, VerificationTime = new DateTimeOffset(2026, 12, 10, 0, 0, 0, TimeSpan.Zero) };
        return CryptoApiSignatureReader.Verify(file.Root, options, scope).Single();
    }

    [TestMethod]
    public void ASignedDocument_VerifiesAndReportsMd5AsWeak()
    {
        DigitalSignature signature = Verify([1, 2]);

        Assert.AreEqual(SignatureKind.BinaryCryptoApi, signature.Kind);
        Assert.AreEqual(SignatureValidity.Valid, signature.Validity, string.Join(", ", signature.Problems));
        Assert.AreEqual(SignatureProblemKind.WeakAlgorithm, signature.Problems.Single().Kind);
        Assert.AreEqual(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), signature.SigningTime);
        Assert.IsTrue(signature.CoversDocument);
    }

    [TestMethod]
    public void AChangedDocument_DoesNotVerify()
    {
        DigitalSignature signature = Verify([1, 3]);

        Assert.AreEqual(SignatureValidity.Invalid, signature.Validity);
        Assert.IsTrue(signature.Problems.Any(problem => problem.Kind == SignatureProblemKind.SignatureValueInvalid));
    }

    [TestMethod]
    public void WithoutWeakAlgorithms_Md5IsInvalid()
    {
        Assert.AreEqual(SignatureValidity.Invalid, Verify([1, 2], allowWeak: false).Validity);
    }

    [TestMethod]
    public void EveryTruncation_IsRefusedWithoutAnException()
    {
        byte[] structure = Structure();
        Assert.HasCount(1, CryptoApiSignatureReader.Read(structure)!);
        for (int length = 0; length < structure.Length; length++)
        {
            Assert.IsNull(CryptoApiSignatureReader.Read(structure.AsSpan(0, length)), "length " + length);
        }

        for (int offset = 0; offset + 4 <= 60; offset += 4)
        {
            byte[] damaged = [.. structure];
            BinaryPrimitives.WriteUInt32LittleEndian(damaged.AsSpan(offset), uint.MaxValue);
            _ = CryptoApiSignatureReader.Read(damaged);
        }
    }
}
