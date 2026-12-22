// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Encryption;
using PowerSharp.Security.Irm;
using PowerSharp.Security.Rc4;
using PowerSharp.Security.Risk;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Fuzz.Targets;

// The targets of the security parsers (T32.13.04, FR-SEC-235, TR-SEC-007). A parser that refuses its input through the error model ends the run
// with a PowerSharpException, which the oracle accepts; anything else that escapes is a finding. Regression seeds are under seeds/<target> next to
// this file, and tests/PowerSharp.Tests/Security/FuzzRegressionTests.cs replays them.

/// <summary>Base of the security targets: a name, a format, seeds and a parser that reports how many elements it read.</summary>
internal abstract class SecurityFuzzTarget : IFuzzTarget
{
    public abstract string Name { get; }

    public abstract FuzzInputFormat InputFormat { get; }

    public abstract IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    public virtual IReadOnlyList<string> Dictionary => [];

    public bool CheckDeterminism => true;

    public abstract FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope);

    private protected static FuzzRunResult Result(int elements, string outcome)
    {
        return new FuzzRunResult(elements, outcome, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{elements}|{outcome}"));
    }

    // A package around one part, so that the mutator works on the XML of the part and not on the ZIP around it.
    private protected static byte[] Package(string contentTypes, string relationships, params (string Name, byte[] Content)[] parts)
    {
        var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            Add(zip, "[Content_Types].xml", Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">"
                + "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>"
                + "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" + contentTypes + "</Types>"));
            Add(zip, "_rels/.rels", Encoding.UTF8.GetBytes(Relationships(relationships)));
            foreach ((string name, byte[] content) in parts)
            {
                Add(zip, name, content);
            }
        }

        return output.ToArray();
    }

    private protected static string Relationships(string relationships)
    {
        return "<?xml version=\"1.0\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" + relationships + "</Relationships>";
    }

    private static void Add(ZipArchive zip, string name, byte[] content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.NoCompression);
        entry.LastWriteTime = new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using Stream stream = entry.Open();
        stream.Write(content);
    }
}

/// <summary>The <c>EncryptionInfo</c> stream of an encrypted package ([MS-OFFCRYPTO] 2.3).</summary>
internal sealed class EncryptionInfoTarget : SecurityFuzzTarget
{
    public override string Name => "encryption-info";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // Version 4.4 (agile) with its reserved value and the start of the descriptor.
        (byte[])[0x04, 0x00, 0x04, 0x00, 0x40, 0x00, 0x00, 0x00, .. "<?xml version=\"1.0\"?><encryption xmlns=\"http://schemas.microsoft.com/office/2006/encryption\"><keyData saltSize=\"16\"/></encryption>"u8],

        // Version 4.2 (standard) with a header size.
        (byte[])[0x04, 0x00, 0x02, 0x00, 0x24, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00, 0x24, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0x0E, 0x66, 0, 0, 0x04, 0x80, 0, 0],
    ];

    public override IReadOnlyList<string> Dictionary { get; } = ["<encryption", "keyData", "keyEncryptor", "p:encryptedKey", "spinCount=\"", "saltValue=\"", "AES", "SHA512"];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        EncryptionInfoReadResult result = EncryptionInfoReader.TryRead(input.ToArray(), scope);
        return Result(result is null ? 0 : 1, TextInput.Ok);
    }
}

/// <summary>The <c>CryptSession10Container</c> record of an encrypted PPT file ([MS-PPT] 2.3.7).</summary>
internal sealed class CryptSessionTarget : SecurityFuzzTarget
{
    public override string Name => "crypt-session";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        (byte[])[0x02, 0x00, 0x02, 0x00, 0x04, 0x00, 0x00, 0x00, 0x20, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0, 0, 0, 0, 0x01, 0x68, 0, 0, 0x04, 0x80, 0, 0, 0x28, 0, 0, 0, 0x01, 0, 0, 0],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _ = CryptSessionReader.Read(input, scope.Diagnostics);
        return Result(1, TextInput.Ok);
    }
}

/// <summary>The data spaces of a compound file, by which rights management and encryption are told ([MS-OFFCRYPTO] 2.1).</summary>
internal sealed class DataSpacesTarget : SecurityFuzzTarget
{
    public override string Name => "data-spaces";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Cfb;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
        [CfbSeeds.Write(root =>
        {
            DataSpacesWriter.Write(root);
            CfbSeeds.AddStream(root, "EncryptedPackage", CfbSeeds.Pattern(64, 1));
        })];

    public override IReadOnlyList<string> Dictionary { get; } =
        [CfbSeeds.Wide("\u0006DataSpaces"), CfbSeeds.Wide("DataSpaceMap"), CfbSeeds.Wide("TransformInfo"), CfbSeeds.Wide("DRMEncryptedTransform"), CfbSeeds.Wide("\u0006Primary")];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using var file = CompoundFile.Open(stream, scope);
        IrmEvidence evidence = IrmDetector.Detect(file.Root, scope);
        return Result(1, evidence.ToString());
    }
}

/// <summary>An XML signature part of a package (ISO/IEC 29500-2 clause 10), verified against an empty trust store.</summary>
internal sealed class SignatureXmlTarget : SecurityFuzzTarget
{
    private const string Signature = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><Signature xmlns=\"http://www.w3.org/2000/09/xmldsig#\" Id=\"idPackageSignature\"><SignedInfo>"
        + "<CanonicalizationMethod Algorithm=\"http://www.w3.org/TR/2001/REC-xml-c14n-20010315\"/><SignatureMethod Algorithm=\"http://www.w3.org/2001/04/xmldsig-more#rsa-sha256\"/>"
        + "<Reference Type=\"http://www.w3.org/2000/09/xmldsig#Object\" URI=\"#idPackageObject\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/><DigestValue>AAAA</DigestValue></Reference>"
        + "</SignedInfo><SignatureValue>AAAA</SignatureValue><KeyInfo><X509Data><X509Certificate>AAAA</X509Certificate></X509Data></KeyInfo>"
        + "<Object Id=\"idPackageObject\"><Manifest><Reference URI=\"/a.xml?ContentType=application/xml\"><DigestMethod Algorithm=\"http://www.w3.org/2001/04/xmlenc#sha256\"/>"
        + "<DigestValue>AAAA</DigestValue></Reference></Manifest><SignatureProperties><SignatureProperty Id=\"idSignatureTime\" Target=\"#idPackageSignature\">"
        + "<mdssi:SignatureTime xmlns:mdssi=\"http://schemas.openxmlformats.org/package/2006/digital-signature\"><mdssi:Format>YYYY-MM-DDThh:mm:ssTZD</mdssi:Format>"
        + "<mdssi:Value>2026-01-01T00:00:00Z</mdssi:Value></mdssi:SignatureTime></SignatureProperty></SignatureProperties></Object></Signature>";

    public override string Name => "signature-xml";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = [Encoding.UTF8.GetBytes(Signature)];

    public override IReadOnlyList<string> Dictionary { get; } =
        ["<Reference URI=\"#", "<Transforms>", "<Transform Algorithm=\"", "Manifest", "Object Id=\"idOfficeObject\"", "xades:QualifyingProperties", "mdssi:RelationshipReference"];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] package = Package(
            "<Override PartName=\"/_xmlsignatures/origin.sigs\" ContentType=\"application/vnd.openxmlformats-package.digital-signature-origin\"/>"
            + "<Override PartName=\"/_xmlsignatures/sig1.xml\" ContentType=\"application/vnd.openxmlformats-package.digital-signature-xmlsignature+xml\"/>",
            "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/origin\" Target=\"_xmlsignatures/origin.sigs\"/>",
            ("a.xml", "<a/>"u8.ToArray()),
            ("_xmlsignatures/origin.sigs", []),
            ("_xmlsignatures/_rels/origin.sigs.rels", Encoding.UTF8.GetBytes(Relationships(
                "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/digital-signature/signature\" Target=\"sig1.xml\"/>"))),
            ("_xmlsignatures/sig1.xml", input.ToArray()));

        // A trust store of its own with nothing in it: the certificate store of the machine is never read.
        var options = new VerificationOptions
        {
            ChainPolicy = new X509ChainPolicy
            {
                TrustMode = X509ChainTrustMode.CustomRootTrust,
                RevocationMode = X509RevocationMode.NoCheck,
                DisableCertificateDownloads = true,
            },
            VerificationTime = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
        };
        using var stream = new MemoryStream(package, writable: false);
        using var opened = OpcPackage.Open(stream, new PackageReadOptions(), scope);
        IReadOnlyList<DigitalSignature> signatures = SignatureVerifier.Verify(opened, options, scope);
        return Result(signatures.Count, signatures.Count == 0 ? "none" : signatures[0].Validity.ToString());
    }
}

/// <summary>The <c>docMetadata/LabelInfo.xml</c> part of a sensitivity label ([MS-OFFCRYPTO] 2.6.1).</summary>
internal sealed class LabelInfoTarget : SecurityFuzzTarget
{
    public override string Name => "label-info";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Encoding.UTF8.GetBytes(
            "<?xml version=\"1.0\" encoding=\"utf-8\" standalone=\"yes\"?><clbl:labelList xmlns:clbl=\"http://schemas.microsoft.com/office/2020/mipLabelMetadata\">"
            + "<clbl:label id=\"{11111111-1111-1111-1111-111111111111}\" enabled=\"1\" method=\"Standard\" siteId=\"{22222222-2222-2222-2222-222222222222}\" removed=\"0\" /></clbl:labelList>"),
    ];

    public override IReadOnlyList<string> Dictionary { get; } = ["<clbl:label ", "siteId=\"", "method=\"Privileged\"", "contentBits=\"", "removed=\"1\"", "<clbl:extLst>"];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] package = Package(
            "<Override PartName=\"/docMetadata/LabelInfo.xml\" ContentType=\"application/vnd.ms-office.classificationlabels+xml\"/>",
            "<Relationship Id=\"rId1\" Type=\"http://schemas.microsoft.com/office/2020/02/relationships/classificationlabels\" Target=\"docMetadata/LabelInfo.xml\"/>",
            ("docMetadata/LabelInfo.xml", input.ToArray()));
        using var stream = new MemoryStream(package, writable: false);
        using var opened = OpcPackage.Open(stream, new PackageReadOptions(), scope);
        int count = OoxmlLabelScanner.Read(opened, scope, out bool hasLabelPart).Count;
        return Result(count, hasLabelPart ? TextInput.Ok : "none");
    }
}

/// <summary>The <c>\x01Ole10Native</c> stream of an embedded OLE 1.0 package.</summary>
internal sealed class OleNativeTarget : SecurityFuzzTarget
{
    public override string Name => "ole-native";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // Size, type 2, label, source path, 0, 3, temporary path with its length, data with its size.
        (byte[])
        [
            0x2B, 0, 0, 0, 0x02, 0, (byte)'a', 0, (byte)'b', 0, 0, 0, 0x03, 0, 0x02, 0, 0, 0, (byte)'c', 0, 0x04, 0, 0, 0, 1, 2, 3, 4,
            0x02, 0, 0, 0, (byte)'c', 0, 0, 0, 0x02, 0, 0, 0, (byte)'a', 0, 0, 0,
        ],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        Ole10NativePackage? package = Ole10NativeReader.Read(stream);
        return Result(package is null ? 0 : 1, package is null ? "refused" : TextInput.Ok);
    }
}

/// <summary>The <c>_signatures</c> stream of a binary document with CryptoAPI signatures ([MS-OFFCRYPTO] 2.5.1).</summary>
internal sealed class CryptoApiSignatureTarget : SecurityFuzzTarget
{
    public override string Name => "cryptoapi-signature";

    public override FuzzInputFormat InputFormat => FuzzInputFormat.BinaryRecords;

    public override IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        // No intermediate store, reserved, one certificate information with one-byte signature and certificate, end marker.
        (byte[])
        [
            0, 0, 0, 0, 0, 0, 0, 0, 0x3E, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0x03, 0x80, 0, 0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 7, 8, 0, 0, 0, 0,
        ],
    ];

    public override FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        IReadOnlyList<CryptoApiCertificateInfo>? infos = CryptoApiSignatureReader.Read(input);
        return Result(infos?.Count ?? 0, infos is null ? "refused" : TextInput.Ok);
    }
}
