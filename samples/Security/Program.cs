// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Encrypt and open a deck, set a password for writing, sign it with a test certificate, verify the signature and set a sensitivity label (FR-SEC-140).
// Passwords and the certificate are made up for each run. A program gets the passwords from its user or its secret store and the certificate from its organization.

using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;

using var password = SecretValue.FromChars(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
using var writePassword = SecretValue.FromChars(Convert.ToHexString(RandomNumberGenerator.GetBytes(16)));
using var key = RSA.Create(2048);
var request = new CertificateRequest("CN=Sample signer", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
request.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

// Encrypt and decrypt.
using var encrypted = new MemoryStream();
using (Presentation presentation = Deck())
{
    presentation.Security.SetPassword(password);
    presentation.Save(encrypted, DocumentFormat.Pptx);
}

encrypted.Position = 0;
using (var opened = Presentation.Load(encrypted, new LoadOptions { Password = password }))
{
    Console.WriteLine($"encrypted: opened with the password, slides {opened.Slides.Count}");
}

// Write protection asks a password before changes are saved. It does not encrypt: everybody can read the file.
using var guarded = new MemoryStream();
using (Presentation presentation = Deck())
{
    presentation.Security.SetWriteProtection(writePassword);
    presentation.Save(guarded, DocumentFormat.Pptx);
}

guarded.Position = 0;
using (var opened = Presentation.Load(guarded))
{
    Console.WriteLine($"write protection: set {opened.Security.WriteProtection is not null}, password accepted {opened.Security.VerifyWriteProtectionPassword(writePassword)}");
}

// A label and a signature. The signature is computed when the deck is saved and covers the content, the label included.
using var signed = new MemoryStream();
using (Presentation presentation = Deck())
{
    var labelId = new Guid("2f1c4b0e-9a51-4d9e-8d3b-6f1f9a7b2c10");
    var siteId = new Guid("7a0d6c52-3f6e-4a2a-9b7a-52c1d8e4f901");
    _ = presentation.Security.SensitivityLabels.Set(labelId, siteId, LabelAssignmentMethod.Privileged, ContentMarkings.Footer);
    presentation.Security.Signatures.Add(new SignatureRequest(certificate));
    presentation.Save(signed, DocumentFormat.Pptx);
}

signed.Position = 0;
using (var opened = Presentation.Load(signed))
{
    // The certificate is trusted for this check only, because nobody else knows it.
    var chain = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck };
    chain.CustomTrustStore.Add(certificate);
    DigitalSignature signature = opened.Security.Signatures.Verify(new VerificationOptions { ChainPolicy = chain })[0];
    Console.WriteLine($"signature: {signature.Validity}, covers the document {signature.CoversDocument}, problems {signature.Problems.Count}");

    // Without that trust the same signature is not valid: the certificate has no trusted root.
    DigitalSignature untrusted = opened.Security.Signatures.Verify()[0];
    Console.WriteLine($"without trust: {untrusted.Validity}, {string.Join(", ", untrusted.Problems.Select(static problem => problem.Kind).Distinct().Order())}");
    Console.WriteLine($"labels: {opened.Security.SensitivityLabels.Count}");
}

static Presentation Deck()
{
    var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Confidential");
    return presentation;
}
