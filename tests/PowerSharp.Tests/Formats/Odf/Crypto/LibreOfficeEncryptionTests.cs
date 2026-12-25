// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Encryption both ways with LibreOffice (T23.25.05, TR-ODP-009): files that LibreOffice encrypted are read here; the files that PowerSharp encrypts are kept for
/// <c>eng/interop/odp-open-in-libreoffice.sh --password powersharp</c> when <c>POWERSHARP_ODP_OUTPUT</c> names a folder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ODP-009")]
public sealed class LibreOfficeEncryptionTests
{
    private const string Text = "Encrypted by LibreOffice";

    private static byte[] FileOf(string name)
    {
        return name switch
        {
            "blowfish" => LibreOfficeEncryptedFiles.Blowfish,
            "aes-cbc-1.2" => LibreOfficeEncryptedFiles.AesCbc12,
            "aes-cbc-1.3" => LibreOfficeEncryptedFiles.AesCbc13,
            _ => LibreOfficeEncryptedFiles.AesGcmWholePackage,
        };
    }

    private static string TextOf(Presentation presentation)
    {
        return string.Join('|', presentation.Slides.Single().Shapes.Descendants().OfType<AutoShape>().Select(static shape => shape.TextBody is { } body ? AgentText.GetText(body) : string.Empty).Where(static text => text.Length > 0));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)] // The key derivation of AES-GCM files is slow on purpose.
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ODP-341")]
    [Requirement("FR-ODP-348")]
    [DataRow("blowfish")]
    [DataRow("aes-cbc-1.2")]
    [DataRow("aes-cbc-1.3")]
    [DataRow("aes-gcm-whole-package")]
    public void FileOfLibreOffice_OpensWithThePasswordOnly(string name)
    {
        byte[] file = FileOf(name);

        using var presentation = Presentation.Load(new MemoryStream(file), new LoadOptions { Password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password) });

        Assert.AreEqual(Text, TextOf(presentation));
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => Presentation.Load(new MemoryStream(file), new LoadOptions { Password = SecretValue.FromChars("other") }));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(file)));
    }

    [TestMethod]
    [TestCategory(TestCategories.Slow)] // The key derivation of AES-GCM files is slow on purpose.
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ODP-346")]
    [Requirement("FR-ODP-347")]
    [DataRow(OdfVersion.Odf12, OdfCipher.Aes256Cbc)]
    [DataRow(OdfVersion.Odf13, OdfCipher.Aes256Cbc)]
    [DataRow(OdfVersion.Odf14, OdfCipher.Aes256Cbc)]
    [DataRow(OdfVersion.Odf14, OdfCipher.Aes256Gcm)]
    public void FileOfPowerSharp_OpensHereAndIsKeptForLibreOffice(OdfVersion version, OdfCipher cipher)
    {
        using var plain = Presentation.Load(new MemoryStream(LibreOfficeEncryptedFiles.AesCbc13), new LoadOptions { Password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password) });
        using var output = new MemoryStream();
        plain.Security.SetPassword(SecretValue.FromChars(LibreOfficeEncryptedFiles.Password));

        plain.Save(output, DocumentFormat.Odp, new SaveOptions { Odp = new OdpSaveOptions { Version = version, Encryption = new OdfEncryptionOptions { Cipher = cipher } } });

        OdfInteropOutput.Keep("encrypted", $"{version}-{cipher}.odp", output.ToArray());
        using var loaded = Presentation.Load(new MemoryStream(output.ToArray()), new LoadOptions { Password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password) });
        Assert.AreEqual(Text, TextOf(loaded));
    }
}
