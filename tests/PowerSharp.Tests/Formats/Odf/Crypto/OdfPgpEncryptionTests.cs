// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Odf;
using PowerSharp.Tests.Security.OpenPgp;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>Packages that are encrypted to OpenPGP recipients (T23.21.01, FR-ODP-349).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-349")]
public sealed class OdfPgpEncryptionTests
{
    private const string Text = "Encrypted by LibreOffice";

    private static readonly DocumentFormat[] s_documentFormats =
    [
        DocumentFormat.Pptx, DocumentFormat.Pptm, DocumentFormat.Ppsx, DocumentFormat.Ppsm, DocumentFormat.Potx, DocumentFormat.Potm, DocumentFormat.PptxFlatXml,
        DocumentFormat.Ppt, DocumentFormat.Pps, DocumentFormat.Pot, DocumentFormat.Odp, DocumentFormat.Otp, DocumentFormat.Fodp,
    ];

    public static IEnumerable<DocumentFormat> DocumentFormats => s_documentFormats;

    private static byte[] Save(OdfEncryptionOptions encryption, OdfVersion version = OdfVersion.Odf14, DocumentFormat format = DocumentFormat.Odp, string? password = null)
    {
        using var presentation = Presentation.Load(new MemoryStream(LibreOfficeEncryptedFiles.AesCbc13), new LoadOptions { Password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password) });
        presentation.Security.RemovePassword();
        if (password is not null)
        {
            presentation.Security.SetPassword(SecretValue.FromChars(password));
        }

        using var output = new MemoryStream();
        presentation.Save(output, format, new SaveOptions { Odp = new OdpSaveOptions { Version = version, Encryption = encryption } });
        return output.ToArray();
    }

    private static string TextOf(byte[] file, params OpenPgpPrivateKey[] keys)
    {
        using var presentation = Presentation.Load(new MemoryStream(file), new LoadOptions { Odp = new OdpLoadOptions { OpenPgpKeys = keys } });
        Assert.IsFalse(presentation.Security.HasPassword);
        return string.Join('|', presentation.Slides.Single().Shapes.Descendants().OfType<AutoShape>().Select(static shape => shape.TextBody is { } body ? AgentText.GetText(body) : string.Empty).Where(static text => text.Length > 0));
    }

    private static byte[] ChangeManifest(byte[] file, Func<string, string> change)
    {
        using var stream = new MemoryStream();
        stream.Write(file);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = archive.GetEntry("META-INF/manifest.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            entry.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("META-INF/manifest.xml").Open());
            writer.Write(change(xml));
        }

        return stream.ToArray();
    }

    [TestMethod]
    [DataRow("rsa", OdfCipher.Aes256Cbc, OdfVersion.Odf13)]
    [DataRow("nistP256", OdfCipher.Aes256Cbc, OdfVersion.Odf14)]
    [DataRow("nistP384", OdfCipher.Aes256Gcm, OdfVersion.Odf14)]
    public void EveryRecipientOpensThePackage_AndNobodyElse(string kind, OdfCipher cipher, OdfVersion version)
    {
        using var first = OpenPgpTestKey.Create(kind);
        using var second = OpenPgpTestKey.Create();
        using var other = OpenPgpTestKey.Create();

        byte[] file = Save(new OdfEncryptionOptions { Cipher = cipher, OpenPgpRecipients = [first.ForSave, second.ForSave] }, version);

        Assert.AreEqual(Text, TextOf(file, first.ForLoad));
        Assert.AreEqual(Text, TextOf(file, other.ForLoad, second.ForLoad));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => TextOf(file, other.ForLoad));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => TextOf(file));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(file), new LoadOptions { Password = SecretValue.FromChars("password") }));
    }

    [TestMethod]
    public void Manifest_HasTheFormOfTheSchema()
    {
        using var key = OpenPgpTestKey.Create();
        byte[] file = Save(new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] });
        string manifest = string.Empty;

        _ = ChangeManifest(file, xml => manifest = xml);

        Assert.IsLessThan(manifest.IndexOf("<manifest:file-entry", StringComparison.Ordinal), manifest.IndexOf("<manifest:encrypted-key>", StringComparison.Ordinal));
        StringAssert.Contains(manifest, "<manifest:PGPKeyID>" + Convert.ToBase64String(Convert.FromHexString(key.ForSave.KeyId)) + "</manifest:PGPKeyID>", StringComparison.Ordinal);
        StringAssert.Contains(manifest, "<manifest:key-derivation manifest:key-derivation-name=\"PGP\"", StringComparison.Ordinal);
        Assert.DoesNotContain("start-key-generation", manifest, StringComparison.Ordinal);
        Assert.DoesNotContain("manifest:salt", manifest, StringComparison.Ordinal);
        using var archive = new ZipArchive(new MemoryStream(file));
        using var content = new StreamReader(archive.GetEntry("content.xml")!.Open());
        Assert.DoesNotContain("office:document-content", content.ReadToEnd(), StringComparison.Ordinal);
    }

    [TestMethod]
    public void MessageWithALineBreak_IsReadAndADamagedOneIsNot()
    {
        using var key = OpenPgpTestKey.Create();
        byte[] file = Save(new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] });

        byte[] broken = ChangeManifest(file, static xml => Regex.Replace(xml, "(?<=<manifest:CipherValue>.{64})", "\n"));
        byte[] cut = ChangeManifest(file, static xml => Regex.Replace(xml, "(?<=<manifest:CipherValue>.{64})[^<]*", string.Empty));
        byte[] mixed = ChangeManifest(file, static xml => new Regex("manifest:key-derivation-name=\"PGP\"").Replace(xml, "manifest:key-derivation-name=\"PBKDF2\" manifest:iteration-count=\"1000\" manifest:salt=\"AAAAAAAAAAAAAAAAAAAAAA==\"", 1));

        Assert.AreEqual(Text, TextOf(broken, key.ForLoad));
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => TextOf(cut, key.ForLoad));
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => TextOf(mixed, key.ForLoad));
    }

    [TestMethod]
    public void MessageOfAnUnsupportedKind_SaysSo()
    {
        using System.Security.Cryptography.ECDiffieHellman key = OpenPgpVectors.CreateEcdh();
        byte[] publicKey = Convert.FromBase64String(OpenPgpVectors.PublicKey);
        byte[] file = Save(new OdfEncryptionOptions { OpenPgpRecipients = [OpenPgpRecipient.FromPublicKey(publicKey)] });

        byte[] changed = ChangeManifest(file, static xml => Regex.Replace(xml, "(?<=<manifest:CipherValue>)[^<]*", OpenPgpVectors.Ocb));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => TextOf(changed, new OpenPgpPrivateKey(publicKey, key)));
        Assert.AreEqual("PS2336", exception.Code.Value);
    }

    [TestMethod]
    public void SaveThatCannotKeepThePromise_IsRefused()
    {
        using var key = OpenPgpTestKey.Create();
        using var expired = OpenPgpTestKey.Create(lifetime: 1);
        var encryption = new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] };

        _ = Assert.ThrowsExactly<ArgumentException>(() => Save(encryption, password: "password"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Save(encryption, OdfVersion.Odf12));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Save(new OdfEncryptionOptions { OpenPgpRecipients = [expired.ForSave] }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Save(new OdfEncryptionOptions { OpenPgpRecipients = [null!] }));
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Save(encryption, format: DocumentFormat.Fodp));
    }

    [TestMethod]
    public void Inspection_DoesNotAskForAPassword()
    {
        using var key = OpenPgpTestKey.Create();
        byte[] file = Save(new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] });

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        SecurityInspection inspection = SecurityInspector.Inspect(new MemoryStream(file), scope, "deck.odp", new EncryptionServices());

        Assert.IsTrue(inspection.Container.IsEncrypted);
        Assert.IsTrue(inspection.Container.NeedsOpenPgpKey);
        Assert.IsFalse(inspection.IsPasswordProtected);
    }

    private static Presentation Opened(OpenPgpTestKey key)
    {
        return Presentation.Load(
            new MemoryStream(Save(new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] })), new LoadOptions { Odp = new OdpLoadOptions { OpenPgpKeys = [key.ForLoad] } });
    }

    private static byte[] Write(Presentation presentation, DocumentFormat format, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        presentation.Save(output, format, options);
        return output.ToArray();
    }

    private static async Task RefusesAsync(Presentation presentation, DocumentFormat format, SaveOptions? options = null)
    {
        using var output = new MemoryStream();
        FeatureNotSupportedException thrown = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(output, format, options));
        _ = await Assert.ThrowsExactlyAsync<FeatureNotSupportedException>(async () => await presentation.SaveAsync(output, format, options));

        Assert.AreEqual(0L, output.Length);
        Assert.AreEqual(FormatErrorCodes.Write, thrown.Code);
        Assert.Contains("OpenPgpRecipients", thrown.Message);
        Assert.Contains("Security.SetPassword", thrown.Message);
        Assert.Contains("Security.RemovePassword", thrown.Message);
    }

    [TestMethod]
    [DynamicData(nameof(DocumentFormats))]
    public async Task OpenedWithAKey_IsNotSavedAsAPlainDocumentWithoutAWord(DocumentFormat format)
    {
        using var key = OpenPgpTestKey.Create();
        using Presentation presentation = Opened(key);
        Assert.IsFalse(presentation.Security.HasPassword);

        await RefusesAsync(presentation, format);
        await RefusesAsync(presentation, format, new SaveOptions { Slides = [presentation.Slides[0]] });
        if (format is not (DocumentFormat.Odp or DocumentFormat.Otp))
        {
            // The recipients of the options mean nothing to these formats.
            await RefusesAsync(presentation, format, new SaveOptions { Odp = new OdpSaveOptions { Encryption = new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] } } });
        }

        long version = presentation.Version;
        presentation.Security.RemovePassword();
        Assert.AreEqual(version + 1, presentation.Version);
        using var plain = Presentation.Load(new MemoryStream(Write(presentation, format)));
        Assert.HasCount(1, plain.Slides);
        Assert.IsFalse(plain.Security.HasPassword);
        _ = Write(plain, DocumentFormat.Pptx);
    }

    [TestMethod]
    [DynamicData(nameof(DocumentFormats))]
    public void OpenedWithAKey_IsEncryptedWithAPassword(DocumentFormat format)
    {
        using var key = OpenPgpTestKey.Create();
        using Presentation presentation = Opened(key);
        using var password = SecretValue.FromChars("tulip-42");
        presentation.Security.SetPassword(password);

        if (format is DocumentFormat.Fodp or DocumentFormat.PptxFlatXml)
        {
            _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Write(presentation, format));
            return;
        }

        byte[] file = Write(presentation, format);
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(new MemoryStream(file)));
        using var again = Presentation.Load(new MemoryStream(file), new LoadOptions { Password = password });
        Assert.HasCount(1, again.Slides);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Otp)]
    public void OpenedWithAKey_IsEncryptedToTheRecipientsOfTheSave(DocumentFormat format)
    {
        using var key = OpenPgpTestKey.Create();
        using var other = OpenPgpTestKey.Create();
        using Presentation presentation = Opened(key);
        var options = new SaveOptions { Odp = new OdpSaveOptions { Encryption = new OdfEncryptionOptions { OpenPgpRecipients = [other.ForSave] } } };

        byte[] file = Write(presentation, format, options);

        Assert.AreEqual(Text, TextOf(file, other.ForLoad));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => TextOf(file, key.ForLoad));
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        Assert.IsTrue(SecurityInspector.Inspect(new MemoryStream(file), scope, "deck.odp", new EncryptionServices()).Container.NeedsOpenPgpKey);

        // A save does not take the protection away, and an edition without OpenPGP does not get it.
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Write(presentation, format));
        _ = Assert.ThrowsExactly<ArgumentException>(() => Write(presentation, format, options with { Odp = options.Odp with { Version = OdfVersion.Odf12 } }));
    }

    [TestMethod]
    public void AWriterThatDoesNotEncrypt_GetsNoRecipients()
    {
        using var key = OpenPgpTestKey.Create();
        using Presentation presentation = Opened(key);
        var writer = new FakePresentationWriter(DocumentFormat.Odp);
        var options = new SaveOptions { Odp = new OdpSaveOptions { Encryption = new OdfEncryptionOptions { OpenPgpRecipients = [key.ForSave] } } };

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(new MemoryStream(), DocumentFormat.Odp, options, new FormatTable([], [writer])));

        Assert.IsEmpty(writer.Calls);
    }

    [TestMethod]
    public void AnExistingFile_StaysWhenTheSaveIsRefused()
    {
        using var folder = new TestTempDirectory();
        string path = Path.Combine(folder.Path, "deck.pptx");
        File.WriteAllText(path, "before");
        using var key = OpenPgpTestKey.Create();
        using Presentation presentation = Opened(key);

        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(path));

        Assert.AreEqual("before", File.ReadAllText(path));
        Assert.HasCount(1, Directory.GetFiles(folder.Path));
    }

    [TestMethod]
    public void SlidesInAnotherPresentation_DoNotTakeTheProtectionAlong()
    {
        // The same as for a source with a password: the protection belongs to the presentation and not to its slides.
        using var key = OpenPgpTestKey.Create();
        using Presentation source = Opened(key);
        using var protectedSource = Presentation.Load(new MemoryStream(LibreOfficeEncryptedFiles.AesCbc13), new LoadOptions { Password = SecretValue.FromChars(LibreOfficeEncryptedFiles.Password) });
        foreach (Presentation from in new[] { source, protectedSource })
        {
            using var target = Presentation.Create();
            _ = target.Slides.AddClone(from.Slides[0]);

            Assert.IsFalse(target.Security.HasPassword);
            using var saved = Presentation.Load(new MemoryStream(Write(target, DocumentFormat.Pptx)));
            Assert.HasCount(target.Slides.Count, saved.Slides);
        }

        // And slides from elsewhere do not take it away.
        using var other = Presentation.Create();
        _ = source.Slides.AddClone(other.Slides.Count > 0 ? other.Slides[0] : source.Slides[0]);
        _ = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Write(source, DocumentFormat.Pptx));
    }
}
