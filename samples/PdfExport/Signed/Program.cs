// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A PDF with a PAdES signature (level B-B) of a test certificate that nobody trusts (IR-PDF-001). A real program loads the certificate that its organization has bought.
// Level B-T and above also need a time-stamp service, which the caller supplies as a callback: the library opens no connection. The first argument is the file to write.

using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

using var presentation = Presentation.Create();
presentation.Properties.Core.Title = "Annual report";
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
_ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Annual report");

using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
var request = new CertificateRequest("CN=Sample signer", key, HashAlgorithmName.SHA256);
request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

using var file = new MemoryStream();
var signature = new PdfSignatureOptions { Signer = PdfSigner.FromCertificate(certificate), Level = PadesLevel.BB, Reason = "Sample" };
_ = presentation.SaveAsPdf(file, new PdfExportOptions { Signature = signature });
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

string text = Encoding.Latin1.GetString(file.ToArray());
Console.WriteLine($"signature {text.Contains("/ByteRange", StringComparison.Ordinal)}, PAdES form {text.Contains("/ETSI.CAdES.detached", StringComparison.Ordinal)}");
