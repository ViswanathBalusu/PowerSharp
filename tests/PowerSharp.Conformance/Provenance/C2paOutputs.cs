// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Conversion;
using PowerSharp.Imaging;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Conformance.Provenance;

/// <summary>Files with C2PA manifests, signed by a chain of test certificates that is made for the run.</summary>
internal static class C2paOutputs
{
    private static readonly Lazy<(X509Certificate2 Root, X509Certificate2 Leaf)> s_certificates = new(CreateCertificates);

    public static ProvenanceManifest Manifest { get; } = new(
        SHA256.HashData([40, 22, 6]),
        [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia, new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero))])],
        "Test picture");

    public static IProvenanceSigner Signer => new X509ProvenanceSigner(s_certificates.Value.Leaf);

    /// <summary>Gets the anchor for the trust settings of a validator, in PEM.</summary>
    public static string RootPem => s_certificates.Value.Root.ExportCertificatePem();

    public static byte[] Png()
    {
        return PngEmbedder.Embed(Picture(static (image, stream) => image.Encode(stream, new PngEncoderOptions())), Manifest, Signer);
    }

    public static byte[] Jpeg()
    {
        return JpegEmbedder.Embed(Picture(static (image, stream) => image.Encode(stream, new JpegEncoderOptions())), Manifest, Signer);
    }

    /// <summary>Signs the signed picture once more, so that the first manifest is an ingredient of the second.</summary>
    public static byte[] PngTwice()
    {
        return PngEmbedder.Embed(Png(), Manifest, Signer);
    }

    public static (byte[] File, byte[] Sidecar) Svg()
    {
        byte[] file = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"4\" height=\"3\"><rect width=\"4\" height=\"3\"/></svg>");
        return (file, SidecarWriter.Write(file, Manifest, Signer));
    }

    public static byte[] Pdf()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        using var output = new MemoryStream();
        _ = PdfProvenance.Export(deck, output, null, Manifest, Signer);
        return output.ToArray();
    }

    private static byte[] Picture(Action<RasterImage, Stream> encode)
    {
        using var image = RasterImage.Create(64, 48, PixelFormat.Rgba32);
        for (int y = 0; y < image.Height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < row.Length; x++)
            {
                row[x] = x % 4 == 3 ? byte.MaxValue : (byte)((x * 3) + (y * 5));
            }
        }

        using var stream = new MemoryStream();
        encode(image, stream);
        return stream.ToArray();
    }

    // What C2PA asks of a signing certificate: not one of an authority, for digital signatures, with a purpose, and with the identifiers of its key and of its issuer.
    private static (X509Certificate2 Root, X509Certificate2 Leaf) CreateCertificates()
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        using var rootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var rootRequest = new CertificateRequest("CN=PowerSharp test root, O=PowerSharp tests", rootKey, HashAlgorithmName.SHA256);
        rootRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, critical: true));
        rootRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, critical: true));
        var rootKeyId = new X509SubjectKeyIdentifierExtension(rootRequest.PublicKey, critical: false);
        rootRequest.CertificateExtensions.Add(rootKeyId);
        X509Certificate2 root = rootRequest.CreateSelfSigned(now.AddDays(-2), now.AddDays(3));

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=PowerSharp test signer, O=PowerSharp tests", key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, critical: true));
        request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, critical: true));
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.4")], critical: false));
        request.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(request.PublicKey, critical: false));
        request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromSubjectKeyIdentifier(rootKeyId));
        using X509Certificate2 certificate = request.Create(root, now.AddDays(-1), now.AddDays(2), [1, 2, 3, 4, 5, 6, 7, 8]);
        return (root, certificate.CopyWithPrivateKey(key));
    }
}
