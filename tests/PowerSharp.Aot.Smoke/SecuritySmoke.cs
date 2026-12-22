// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Signatures;
using PowerSharp.Smoke.Scenarios;

namespace PowerSharp.Aot.Smoke;

/// <summary>
/// The security steps of the NativeAOT smoke app (T32.13.05, NFR-SEC-005): encrypt and decrypt with a password and with a certificate, then sign
/// a <c>SignedInfo</c> and verify it with the library, which canonicalizes it with <c>System.Security.Cryptography.Xml</c>. The library has no
/// signing yet, so the app signs the canonical bytes itself.
/// </summary>
internal static class SecuritySmoke
{
    private const string Dsig = "http://www.w3.org/2000/09/xmldsig#";

    public static bool Run(ISmokeHost host)
    {
        return Step(host, "security-decrypt", Decrypt) && Step(host, "security-signature", Signature);
    }

    private static bool Step(ISmokeHost host, string name, Action action)
    {
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            action();
            host.WriteLine(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"SMOKE {name} PASS {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:0}"));
            return true;
        }
#pragma warning disable CA1031 // The smoke app reports any failure of a step.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            host.WriteLine("SMOKE " + name + " FAIL " + exception);
            return false;
        }
    }

    private static X509Certificate2 Certificate(RSA rsa)
    {
        var request = new CertificateRequest("CN=PowerSharp Smoke", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        return request.CreateSelfSigned(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2035, 1, 1, 0, 0, 0, TimeSpan.Zero));
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }

    private static void Decrypt()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var blobs = new BlobStore();
        using var rsa = RSA.Create(2048);
        using X509Certificate2 certificate = Certificate(rsa);
        byte[] plain = new byte[9000];
        plain.AsSpan().Fill(7);
        BlobId id = blobs.Add(new MemoryStream(plain));
        var parameters = new AgileEncryptionParameters(EncryptionCipherAlgorithm.Aes, EncryptionCipherChaining.Cbc, EncryptionHashAlgorithm.Sha512, 256, 100);
        var file = new MemoryStream();
        EncryptedContainerWriter.WriteAgile(blobs.Get(id), parameters, "smoke", file, scope, RandomSource.System, [certificate]);

        BlobId byCertificate = CertificateKeyEncryptor.Decrypt(new MemoryStream(file.ToArray()), certificate, blobs, scope);
        Require(byCertificate == id, "The certificate did not give the package back.");

        using var compound = CompoundFile.Open(new MemoryStream(file.ToArray()), scope);
        var info = new MemoryStream();
        using (Stream stream = compound.Root.GetStream("EncryptionInfo")!.OpenRead())
        {
            stream.CopyTo(info);
        }

        AgileEncryptionInfo agile = EncryptionInfoReader.Read(info.ToArray(), scope).Agile!;
        using var verifier = new AgilePasswordVerifier(agile, scope);
        using var password = SecretValue.FromChars("smoke");
        Require(verifier.Verify(password), "The password was not accepted.");
        using Stream package = compound.Root.GetStream("EncryptedPackage")!.OpenRead();
        using var integrity = DataIntegrityVerifier.Create(agile, verifier.PackageKey, scope);
        Require(EncryptedPackageReader.DecryptAgile(package, agile, verifier.PackageKey, blobs, scope, integrity: integrity) == id, "The password did not give the package back.");
    }

    private static void Signature()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var rsa = RSA.Create(2048);
        using X509Certificate2 certificate = Certificate(rsa);
        const string ObjectText = "<Object xmlns=\"" + Dsig + "\" Id=\"o\">signed</Object>";
        string digest = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(ObjectText)));
        string signedInfo = "<SignedInfo xmlns=\"" + Dsig + "\">"
            + "<CanonicalizationMethod Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"></CanonicalizationMethod>"
            + "<SignatureMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#rsa-sha256\"></SignatureMethod>"
            + "<Reference URI=\"#o\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"></DigestMethod><DigestValue>" + digest + "</DigestValue></Reference>"
            + "</SignedInfo>";
        string value = Convert.ToBase64String(rsa.SignData(Encoding.UTF8.GetBytes(signedInfo), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
        var document = new XmlDocument { PreserveWhitespace = true, XmlResolver = null };
        using (var reader = XmlReader.Create(
            new StringReader("<Signature xmlns=\"" + Dsig + "\">" + signedInfo + "<SignatureValue>" + value + "</SignatureValue>" + ObjectText + "</Signature>"),
            new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
        {
            document.Load(reader);
        }

        var signature = new LocatedSignature(Packaging.Opc.PartName.Parse("/_xmlsignatures/sig1.xml"), document, []);
        SignedInfoVerification result = SignedInfoVerifier.Verify(signature, ReferenceGuard.Create(signature), certificate, scope);
        Require(result.Status == SignedInfoStatus.Found && result.SignatureValue == SignatureValueStatus.Valid && result.References.All(static r => r.Status == SignedInfoReferenceStatus.Valid), "The signature did not verify: " + result.Status + " " + result.SignatureValue);
    }
}
