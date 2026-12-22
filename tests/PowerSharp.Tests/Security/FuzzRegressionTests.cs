// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Irm;
using PowerSharp.Security.Rc4;
using PowerSharp.Security.Risk;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Security;

/// <summary>
/// Replays the regression seeds of the security fuzzers (T32.13.04, FR-SEC-235): each seed goes to the parser of its target, which reads it or
/// refuses it through the error model; no other exception may escape.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-235")]
[Requirement("TR-SEC-007")]
public sealed class FuzzRegressionTests
{
    private static readonly string[] s_targets = ["crypt-session", "cryptoapi-signature", "data-spaces", "encryption-info", "label-info", "ole-native", "signature-xml"];

    private static string SeedRoot
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "fuzz", "Security", "seeds");
        }
    }

    [TestMethod]
    public void EveryTargetHasSeeds()
    {
        CollectionAssert.AreEquivalent(s_targets, Directory.GetDirectories(SeedRoot).Select(Path.GetFileName).ToArray());
    }

    [TestMethod]
    public void EverySeed_IsReadOrRefusedThroughTheErrorModel()
    {
        int replayed = 0;
        foreach (string target in s_targets)
        {
            foreach (string file in Directory.GetFiles(Path.Combine(SeedRoot, target), "*.bin").Order(StringComparer.Ordinal))
            {
                try
                {
                    Replay(target, File.ReadAllBytes(file));
                }
                catch (PowerSharpException)
                {
                }

                replayed++;
            }
        }

        Assert.IsGreaterThanOrEqualTo(s_targets.Length, replayed);
    }

    private static void Replay(string target, byte[] input)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        switch (target)
        {
            case "encryption-info":
                _ = EncryptionInfoReader.TryRead(input, scope);
                break;
            case "crypt-session":
                _ = CryptSessionReader.Read(input, scope.Diagnostics);
                break;
            case "cryptoapi-signature":
                _ = CryptoApiSignatureReader.Read(input);
                break;
            case "data-spaces":
                using (var file = CompoundFile.Open(new MemoryStream(input, writable: false), scope))
                {
                    _ = IrmDetector.Detect(file.Root, scope);
                }

                break;
            case "ole-native":
                _ = Ole10NativeReader.Read(new MemoryStream(input, writable: false));
                break;
            case "label-info":
                using (OpcPackage labels = Open(Labels(input), scope))
                {
                    _ = OoxmlLabelScanner.Read(labels, scope, out _);
                }

                break;
            default:
                using (OpcPackage signed = Open(Signed(input), scope))
                {
                    var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
                    _ = SignatureVerifier.Verify(signed, new VerificationOptions { ChainPolicy = policy }, scope);
                }

                break;
        }
    }

    private static OpcPackage Open(byte[] package, OperationScope scope)
    {
        return OpcPackage.Open(new MemoryStream(package, writable: false), new PackageReadOptions(), scope);
    }

    private static byte[] Labels(byte[] input)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels", "docMetadata/LabelInfo.xml");
        builder.AddPart("/docMetadata/LabelInfo.xml", "application/vnd.ms-office.classificationlabels+xml", input);
        return builder.Build();
    }

    private static byte[] Signed(byte[] input)
    {
        var builder = new OpcBuilder();
        builder.AddPackageRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin", "_xmlsignatures/origin.sigs");
        var origin = new PowerSharp.Testing.Builders.OpcPart("/_xmlsignatures/origin.sigs", "application/vnd.openxmlformats-package.digital-signature-origin", []);
        origin.AddRelationship("http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature", "sig1.xml");
        builder.AddPart(origin);
        builder.AddPart("/_xmlsignatures/sig1.xml", "application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml", input);
        return builder.Build();
    }
}
