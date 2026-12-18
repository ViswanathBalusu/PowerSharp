// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Kdf;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Tests of <see cref="EncryptedPackageReader"/> (T23.20.02, FR-ODP-348): a package whose manifest lists one <c>encrypted-package</c> entry that
/// holds the inner ODP archive decrypts into a package that <see cref="OdfPackage"/> reads. The fixtures of <see cref="EncryptedPackageFixtures"/>
/// come from an independent script (AES-256-CBC with PBKDF2, and AES-256-GCM with Argon2id); the other archives are made here from framework
/// primitives (<see cref="SHA256"/>, <see cref="Rfc2898DeriveBytes"/>, <see cref="Aes"/>, <see cref="AesGcm"/>, <see cref="DeflateStream"/>) and
/// literal manifests, with the limits, the nesting and the damage that a hostile file would use.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-348")]
public sealed class EncryptedPackageReaderTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string LoextNs = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";
    private const string Sha256Name = "http://www.w3.org/2001/04/xmlenc#sha256";
    private const string CbcName = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";
    private const string GcmName = "http://www.w3.org/2009/xmlenc11#aes256-gcm";
    private const string Argon2Name = "urn:org:documentfoundation:names:experimental:office:manifest:argon2id";
    private const string ChecksumName = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k";
    private const string BuiltPassword = "Whole-Package pa\u00DFword";
    private const string ContentText = "Quarterly results grew by twelve percent.";

    // Small parameters keep the tests fast; the writer of T23.20.01 uses 64 MiB.
    private static readonly Argon2Parameters s_small = new(Iterations: 2, MemoryKiB: 64, Lanes: 2);
    private static readonly byte[] s_salt = [.. Enumerable.Range(0x20, 16).Select(static i => (byte)i)];
    private static readonly byte[] s_iv = [.. Enumerable.Range(0x70, 16).Select(static i => (byte)i)];
    private static readonly int[] s_threeAttempts = [1, 2, 3];
    private static readonly byte[] s_nonce = [.. Enumerable.Range(0xC0, 12).Select(static i => (byte)i)];

    // ---- recognizing a whole-package archive ----

    [TestMethod]
    public void TryOpen_AnArchiveWithAnEncryptedPackageEntry_IsRecognized()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);

        using var reader = EncryptedPackageReader.TryOpen(source, run.Scope);

        Assert.IsNotNull(reader);
        Assert.AreEqual("encrypted-package", reader.Entry.FullPath);
        Assert.AreEqual(EncryptedPackageFixtures.InnerLength, reader.Entry.Size);
        Assert.AreEqual(OdfEntryCipher.Aes256Cbc, reader.Entry.Encryption!.Cipher);
        Assert.IsTrue(reader.Manifest.IsEncrypted);
        Assert.AreEqual(1, reader.Manifest.Entries.Length, "Only the inner package is part of the encryption.");
        Assert.IsTrue(source.CanRead, "The source stays open.");
    }

    [TestMethod]
    public void TryOpen_AnOrdinaryPackage_IsNotAWholePackageArchiveAndStaysReadable()
    {
        using var run = new Run();
        using var source = new MemoryStream(InnerArchive(ContentText), writable: false);

        var reader = EncryptedPackageReader.TryOpen(source, run.Scope);

        Assert.IsNull(reader);
        using var package = OdfPackage.Open(source, run.Scope);
        Assert.AreEqual(DocumentFormat.Odp, package.Format);
    }

    [TestMethod]
    public void TryOpen_TheEntryWithoutEncryptionData_IsNotAWholePackageArchive()
    {
        using var run = new Run();
        string manifest = Manifest("<manifest:file-entry manifest:full-path=\"encrypted-package\" manifest:media-type=\"application/octet-stream\"/>");
        byte[] archive = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest))
            .Add("encrypted-package", [1, 2, 3, 4])
            .Build();

        Assert.IsNull(EncryptedPackageReader.TryOpen(new MemoryStream(archive, writable: false), run.Scope));
    }

    [TestMethod]
    public void TryOpen_TheEntryWithoutAManifestOrWithAMalformedOne_IsNotAWholePackageArchive()
    {
        using var run = new Run();
        byte[] noManifest = new ZipBuilder().Add("mimetype", Encoding.ASCII.GetBytes(Presentation)).Add("encrypted-package", [1, 2, 3, 4]).Build();
        byte[] malformed = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes("<manifest:manifest"))
            .Add("encrypted-package", [1, 2, 3, 4])
            .Build();

        Assert.IsNull(EncryptedPackageReader.TryOpen(new MemoryStream(noManifest, writable: false), run.Scope));
        Assert.IsNull(EncryptedPackageReader.TryOpen(new MemoryStream(malformed, writable: false), run.Scope));
    }

    [TestMethod]
    public void TryOpen_ABytesStreamThatIsNotAnArchive_IsCorruptWithTheFormat()
    {
        using var run = new Run();
        using var source = new MemoryStream(Encoding.ASCII.GetBytes("this is not a zip archive at all"), writable: false);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => EncryptedPackageReader.TryOpen(source, run.Scope));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
    }

    [TestMethod]
    public void TryOpen_RejectsNullsAndANegativeDepth()
    {
        using var run = new Run();
        using var source = new MemoryStream(InnerArchive(ContentText), writable: false);

        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedPackageReader.TryOpen(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedPackageReader.TryOpen(source, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => EncryptedPackageReader.TryOpen(source, run.Scope, -1));
    }

    // ---- decrypting the fixtures of the reference script ----

    [TestMethod]
    public void Decrypt_AesCbcWithPbkdf2_OpensTheInnerPackageThroughTheNormalReader()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs);

        Assert.AreEqual(DocumentFormat.Odp, decrypted.Package.Format);
        Assert.AreEqual((long)EncryptedPackageFixtures.InnerLength, decrypted.Length);
        Assert.AreEqual(1, decrypted.NestingDepth);
        Assert.AreEqual("content.xml", decrypted.Package.Content.Name);
        string content = ReadPart(decrypted.Package, decrypted.Package.Content);
        Assert.Contains("Slide 1: quarterly results grew by 11 percent.", content, StringComparison.Ordinal);
        Assert.Contains("Slide 20: quarterly results grew by 30 percent.", content, StringComparison.Ordinal);
        Assert.IsNotNull(decrypted.Package.Styles);
        Assert.AreEqual(0, run.Codes.Count(static c => c == "PS3208"));
    }

    [TestMethod]
    public void Decrypt_AesGcmWithArgon2id_OpensTheInnerPackageThroughTheNormalReader()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.GcmPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(EncryptedPackageFixtures.GcmPassword), run.Blobs);

        Assert.AreEqual(DocumentFormat.Odp, decrypted.Package.Format);
        Assert.AreEqual((long)EncryptedPackageFixtures.InnerLength, decrypted.Length);
        Assert.Contains("Slide 20: quarterly results grew by 30 percent.", ReadPart(decrypted.Package, decrypted.Package.Content), StringComparison.Ordinal);
        Assert.AreEqual(0L, run.Scope.Buffers.OutstandingBytes, "The Argon2id memory and the payload went back to the pool.");
    }

    [TestMethod]
    public void Decrypt_TheInnerArchiveEqualsTheOneTheScriptEncrypted()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);
        byte[] expected = Convert.FromBase64String(EncryptedPackageFixtures.InnerPackage);

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs);

        using Stream archive = decrypted.OpenArchive();
        using var copy = new MemoryStream();
        archive.CopyTo(copy);
        CollectionAssert.AreEqual(expected, copy.ToArray());
        Assert.AreEqual("DC8C607D9584388713EF4B3B7BCD50D915EE77A727DFC316994BDAA7F32AF5E6", Convert.ToHexString(SHA256.HashData(copy.ToArray())));
    }

    [TestMethod]
    public void Decrypt_AWrongPassword_IsInvalidPasswordExceptionAndDecryptsNothing()
    {
        foreach (string fixture in new[] { EncryptedPackageFixtures.CbcPackage, EncryptedPackageFixtures.GcmPackage })
        {
            using var run = new Run();
            using var source = new MemoryStream(Convert.FromBase64String(fixture), writable: false);
            using EncryptedPackageReader reader = Open(source, run);

            InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(
                () => reader.Decrypt(run.Options("not the password", attempts: 1), run.Blobs));

            Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
            Assert.AreEqual(0L, run.Blobs.MemoryBytes, "Nothing was decrypted into the store.");
            Assert.AreEqual(0L, run.Scope.Buffers.OutstandingBytes);
        }
    }

    [TestMethod]
    public void Decrypt_WithoutAnyPassword_IsEncryptedDocumentException()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        Assert.ThrowsExactly<EncryptedDocumentException>(() => reader.Decrypt(new LoadOptions(), run.Blobs));
    }

    [TestMethod]
    public void Decrypt_ThePasswordProviderIsAskedAgainUntilThePasswordIsRight()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.GcmPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);
        var asked = new List<int>();
        var options = new LoadOptions
        {
            PasswordProvider = request =>
            {
                asked.Add(request.Attempt);
                Assert.AreEqual(DocumentFormat.Odp, request.Format);
                return SecretValue.FromChars(request.Attempt == 3 ? EncryptedPackageFixtures.GcmPassword : "guess " + request.Attempt.ToString(CultureInfo.InvariantCulture));
            },
        };

        using OdfDecryptedPackage decrypted = reader.Decrypt(options, run.Blobs);

        CollectionAssert.AreEqual(s_threeAttempts, asked);
        Assert.AreEqual(DocumentFormat.Odp, decrypted.Package.Format);
    }

    [TestMethod]
    public void Decrypt_AMessageNeverCarriesThePassword()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(
            () => reader.Decrypt(run.Options("secret-text-that-must-not-leak", attempts: 1), run.Blobs));

        Assert.DoesNotContain("secret-text", exception.Message, StringComparison.Ordinal);
        Assert.IsFalse(run.Sink.Diagnostics.Any(static d => d.Message.Contains("secret-text", StringComparison.Ordinal)));
    }

    // ---- archives made here: both ciphers, the writer of the library, the inner package's own encryption ----

    [TestMethod]
    public void Decrypt_AnArchiveMadeWithFrameworkPrimitives_RoundTripsForBothCiphers()
    {
        foreach (bool gcm in new[] { false, true })
        {
            using var run = new Run();
            byte[] inner = InnerArchive(ContentText);
            using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm), writable: false);
            using EncryptedPackageReader reader = Open(source, run);

            using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(BuiltPassword), run.Blobs);

            Assert.AreEqual((long)inner.Length, decrypted.Length, gcm ? "gcm" : "cbc");
            Assert.Contains(ContentText, ReadPart(decrypted.Package, decrypted.Package.Content), StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Decrypt_AnArchiveMadeWithTheWriterOfTheLibrary_RoundTrips()
    {
        using var run = new Run();
        var writer = new OdfPackageWriter(OdfVersion.Odf13, template: false, run.Scope);
        SetCore(writer);
        using var innerOutput = new MemoryStream();
        writer.Write(innerOutput);
        byte[] inner = innerOutput.ToArray();

        // The encryptor of the library (T23.14.04) makes the entry; the outer manifest is the library's too.
        using var secret = SecretValue.FromChars(BuiltPassword);
        var options = new OdfEncryptionOptions { Pbkdf2Iterations = OdfEncryptionOptions.MinPbkdf2Iterations };
        using var encryptor = new OdfEntryEncryptor(secret, options, run.Blobs, run.Scope, RandomSource.CreateDeterministic(0x2320));
        OdfEncryptedEntry entry = encryptor.Encrypt("encrypted-package", run.Blobs.Get(run.Blobs.Add(inner)));
        using var manifest = new MemoryStream();
        ManifestWriter.Write(manifest, OdfVersion.Odf13, Presentation, [new ManifestEntry("encrypted-package", "application/octet-stream", Size: entry.Size, Encryption: entry.Data)]);
        using Stream ciphertext = entry.Ciphertext.OpenRead();
        using var copy = new MemoryStream();
        ciphertext.CopyTo(copy);
        byte[] archive = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", manifest.ToArray())
            .Add("encrypted-package", copy.ToArray())
            .Build();
        using var source = new MemoryStream(archive, writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(BuiltPassword), run.Blobs);

        Assert.AreEqual((long)inner.Length, decrypted.Length);
        using var content = XmlReaderScope.Open(decrypted.Package);
        Assert.IsTrue(content.ReadToText("Hello"));
    }

    [TestMethod]
    public void Decrypt_TheInnerManifestIsReadLikeThatOfAnyPackage()
    {
        using var run = new Run();
        byte[] inner = InnerArchive(ContentText);
        using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(BuiltPassword), run.Blobs);

        // The decrypted archive is read as any package, manifest and all; its entries could be encrypted in turn, which that reading handles.
        OdfManifest manifest = decrypted.Package.GetManifest();
        Assert.IsFalse(manifest.IsEncrypted);
        Assert.IsTrue(manifest.TryGetEntry("content.xml", out _));
    }

    // ---- bounds and hostile input (FR-ODP-344) ----

    [TestMethod]
    public void Decrypt_TooDeepANesting_FailsBeforeAnythingIsAskedOrRead()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEmbeddedPackageDepth = 1 });
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = EncryptedPackageReader.TryOpen(source, run.Scope, depth: 1)!;
        int asked = 0;
        var options = new LoadOptions { PasswordProvider = _ => { asked++; return SecretValue.FromChars(EncryptedPackageFixtures.CbcPassword); } };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => reader.Decrypt(options, run.Blobs));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0, asked);
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_TheDepthOfTheCallerCountsAndTheResultIsOneDeeper()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEmbeddedPackageDepth = 3 });
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = EncryptedPackageReader.TryOpen(source, run.Scope, depth: 2)!;

        using OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs);

        Assert.AreEqual(3, decrypted.NestingDepth);
        Assert.AreEqual(0, run.Scope.Budget.GetDepth(LimitIds.MaxEmbeddedPackageDepth), "The level was left again.");
    }

    [TestMethod]
    public void Decrypt_AnInnerArchiveThatIsAWholePackageArchiveItself_IsNotDecryptedAgain()
    {
        using var run = new Run();
        byte[] twice = Outer(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), BuiltPassword, gcm: false);
        using var source = new MemoryStream(twice, writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS0610", exception.Code.Value, "The inner archive has no content.xml: it is a package without a core part, not a package to decrypt again.");
        Assert.AreEqual(0L, run.Blobs.MemoryBytes, "The inner archive was released.");
    }

    [TestMethod]
    public void Decrypt_AnInnerPackageThatCarriesAnEncryptedPackageEntryItself_IsRefused()
    {
        using var run = new Run();
        byte[] inner = InnerArchive(ContentText, ("encrypted-package", [9, 9, 9, 9]));
        using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_AnInnerArchiveAboveTheEntryLimit_IsRefusedBeforeItIsDecrypted()
    {
        // The manifest of the outer archive and the stored entry stay under the limit; what the entry declares does not.
        using var run = new Run(ResourceLimits.Server with { MaxEntryUncompressedBytes = 8000 });
        byte[] inner = InnerArchive(ContentText, ("Pictures/zeros.bin", new byte[20_000]));
        using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_ABombThatDeflatesTooWell_StopsAtTheRatioLimit()
    {
        using var run = new Run(ResourceLimits.Server with { MaxCompressionRatio = 100 });
        byte[] inner = InnerArchive(ContentText, ("Pictures/zeros.bin", new byte[8 * 1024 * 1024]));
        using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.IsTrue(run.Blobs.MemoryBytes < 4 * 1024 * 1024, "The bomb was not expanded into the store.");
    }

    [TestMethod]
    public void Decrypt_AnEntryWithoutADeclaredSize_StopsAtTheEntryLimitWhileInflating()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEntryUncompressedBytes = 1024 * 1024, MaxCompressionRatio = 1_000_000 });
        byte[] inner = InnerArchive(ContentText, ("Pictures/zeros.bin", new byte[8 * 1024 * 1024]));
        using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false, omitSize: true), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.IsTrue(run.Blobs.MemoryBytes < 2 * 1024 * 1024);
    }

    [TestMethod]
    public void Decrypt_ADeclaredSizeThatIsTooSmallOrTooLarge_IsDamage()
    {
        foreach (long declared in new long[] { 500, 5000 })
        {
            using var run = new Run();
            byte[] inner = InnerArchive(ContentText);
            using var source = new MemoryStream(Outer(inner, BuiltPassword, gcm: false, declaredSize: declared), writable: false);
            using EncryptedPackageReader reader = Open(source, run);

            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

            Assert.AreEqual("PS3208", exception.Code.Value, "declared " + declared.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(0L, run.Blobs.MemoryBytes);
        }
    }

    [TestMethod]
    public void Decrypt_ADamagedLastBlockAfterTheChecksumMatched_IsDamageNotAWrongPassword()
    {
        using var run = new Run();
        byte[] noise = new byte[40_000];
        for (int i = 0; i < noise.Length; i += 32)
        {
            SHA256.HashData(BitConverter.GetBytes(i)).CopyTo(noise, i);
        }

        byte[] inner = InnerArchive(ContentText, ("Pictures/noise.bin", noise));
        byte[] archive = Outer(inner, BuiltPassword, gcm: false, tamper: static stored =>
        {
            stored[^1] ^= 0x5A;
            return stored;
        });
        using var source = new MemoryStream(archive, writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_ATamperedAesGcmPackage_IsRejectedByItsTag()
    {
        using var run = new Run();
        byte[] archive = Outer(InnerArchive(ContentText), BuiltPassword, gcm: true, tamper: static stored =>
        {
            stored[10] ^= 0x01;
            return stored;
        });
        using var source = new MemoryStream(archive, writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        // As for every AES-GCM entry, a tag that does not verify is a wrong password until a password was confirmed (FR-ODP-347).
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => reader.Decrypt(run.Options(BuiltPassword, attempts: 1), run.Blobs));
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_AnAlgorithmThatIsNotSupported_IsUnsupportedBeforeAnyPasswordIsAsked()
    {
        using var run = new Run();
        byte[] archive = Outer(
            InnerArchive(ContentText),
            BuiltPassword,
            gcm: false,
            editManifest: static manifest => manifest.Replace(CbcName, "http://www.w3.org/2001/04/xmlenc#aes128-cbc", StringComparison.Ordinal));
        using var source = new MemoryStream(archive, writable: false);
        using EncryptedPackageReader reader = Open(source, run);
        int asked = 0;
        var options = new LoadOptions { PasswordProvider = _ => { asked++; return SecretValue.FromChars(BuiltPassword); } };

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => reader.Decrypt(options, run.Blobs));

        Assert.AreEqual("PS2336", exception.Code.Value);
        Assert.AreEqual(0, asked);
    }

    [TestMethod]
    public void Decrypt_AnArgon2idMemoryBeyondWhatIsAccepted_IsDamageAndNothingIsDerived()
    {
        using var run = new Run();
        byte[] archive = Outer(
            InnerArchive(ContentText),
            BuiltPassword,
            gcm: true,
            editManifest: static manifest => manifest.Replace("loext:argon2-memory=\"64\"", "loext:argon2-memory=\"4194305\"", StringComparison.Ordinal));
        using var source = new MemoryStream(archive, writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => reader.Decrypt(run.Options(BuiltPassword), run.Blobs));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0L, run.Scope.Buffers.OutstandingBytes);
    }

    [TestMethod]
    public void Decrypt_WhenTheStoreCannotSpoolTheInnerArchive_FailsWithPs0552()
    {
        using var run = new Run(blobOptions: new BlobStoreOptions { AllowTemporaryFiles = false, MaxInMemoryBytes = 100 });
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs));

        Assert.AreEqual("PS0552", exception.Code.Value);
        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
    }

    [TestMethod]
    public void Decrypt_WithoutTemporaryFiles_HoldsTheInnerArchiveInMemoryUntilItIsDisposed()
    {
        using var run = new Run(blobOptions: new BlobStoreOptions { AllowTemporaryFiles = false });
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        OdfDecryptedPackage decrypted = reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs);

        Assert.IsTrue(run.Blobs.MemoryBytes >= EncryptedPackageFixtures.InnerLength);
        decrypted.Dispose();
        decrypted.Dispose();
        Assert.AreEqual(0L, run.Blobs.MemoryBytes, "Disposing releases the decrypted bytes.");
    }

    [TestMethod]
    public void Decrypt_TheScopeReleasesAnInnerPackageThatTheCallerForgot()
    {
        var run = new Run(blobOptions: new BlobStoreOptions { AllowTemporaryFiles = false });
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);
        _ = reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs);
        Assert.IsTrue(run.Blobs.MemoryBytes > 0);

        run.Scope.Dispose();

        Assert.AreEqual(0L, run.Blobs.MemoryBytes);
        run.Dispose();
    }

    [TestMethod]
    public void Decrypt_NullArgumentsAndADisposedReader_Throw()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        EncryptedPackageReader reader = Open(source, run);

        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Decrypt(null!, run.Blobs));
        Assert.ThrowsExactly<ArgumentNullException>(() => reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), null!));
        reader.Dispose();
        reader.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => reader.Decrypt(run.Options(EncryptedPackageFixtures.CbcPassword), run.Blobs));
    }

    [TestMethod]
    public void Decrypt_ARaisedFailureCarriesTheFormat()
    {
        using var run = new Run();
        using var source = new MemoryStream(Convert.FromBase64String(EncryptedPackageFixtures.CbcPackage), writable: false);
        using EncryptedPackageReader reader = Open(source, run);

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => reader.Decrypt(run.Options("wrong", attempts: 1), run.Blobs));

        Assert.AreEqual(DocumentFormat.Odp, OdfErrors.GetFormat(exception));
    }

    // ---- helpers ----

    private static EncryptedPackageReader Open(Stream source, Run run)
    {
        var reader = EncryptedPackageReader.TryOpen(source, run.Scope);
        Assert.IsNotNull(reader);
        return reader;
    }

    private static string ReadPart(OdfPackage package, OdfPart part)
    {
        using Stream stream = package.OpenPart(part);
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static string Manifest(string fileEntries)
    {
        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" xmlns:loext=\"" + LoextNs + "\" manifest:version=\"1.3\">\n"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>\n"
            + fileEntries
            + "</manifest:manifest>";
    }

    // A small ODP archive: stored entries, the media type first, the text in content.xml, and any extra files.
    private static byte[] InnerArchive(string text, params (string Name, byte[] Data)[] extra)
    {
        string content = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
            + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\"><office:body><office:presentation><text:p>" + text
            + "</text:p></office:presentation></office:body></office:document-content>";
        string styles = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-styles xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" office:version=\"1.3\"/>";
        string manifest = Manifest(
            "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\"/>\n"
            + "<manifest:file-entry manifest:full-path=\"styles.xml\" manifest:media-type=\"text/xml\"/>\n");
        ZipBuilder builder = new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest))
            .Add("content.xml", Encoding.UTF8.GetBytes(content))
            .Add("styles.xml", Encoding.UTF8.GetBytes(styles));
        foreach ((string name, byte[] data) in extra)
        {
            builder.Add(name, data);
        }

        return builder.Build();
    }

    // The outer archive of a whole-package encrypted package, made with framework primitives only (the layout of the reference script):
    // raw DEFLATE of the inner archive, then AES-256-CBC (PBKDF2, sha256-1k checksum, PKCS#7) or AES-256-GCM (Argon2id, ciphertext then tag).
    private static byte[] Outer(
        byte[] inner,
        string password,
        bool gcm,
        long? declaredSize = null,
        bool omitSize = false,
        Func<byte[], byte[]>? tamper = null,
        Func<string, string>? editManifest = null)
    {
        byte[] start = SHA256.HashData(Encoding.UTF8.GetBytes(password));
        byte[] compressed = Deflate(inner);
        byte[] stored;
        string encryption;
        if (gcm)
        {
            byte[] key = new byte[32];
            Argon2id.DeriveKey(start, s_salt, s_small, key);
            byte[] cipher = new byte[compressed.Length];
            byte[] tag = new byte[16];
            using (var aes = new AesGcm(key, 16))
            {
                aes.Encrypt(s_nonce, compressed, cipher, tag);
            }

            stored = [.. cipher, .. tag];
            encryption = "<manifest:encryption-data>"
                + "<manifest:algorithm manifest:algorithm-name=\"" + GcmName + "\" manifest:initialisation-vector=\"" + Convert.ToBase64String(s_nonce) + "\"/>"
                + "<manifest:key-derivation manifest:key-derivation-name=\"" + Argon2Name + "\" manifest:key-size=\"32\" manifest:salt=\"" + Convert.ToBase64String(s_salt)
                + "\" loext:argon2-iterations=\"" + s_small.Iterations.ToString(CultureInfo.InvariantCulture) + "\" loext:argon2-memory=\"" + s_small.MemoryKiB.ToString(CultureInfo.InvariantCulture)
                + "\" loext:argon2-lanes=\"" + s_small.Lanes.ToString(CultureInfo.InvariantCulture) + "\"/>"
                + "<manifest:start-key-generation manifest:start-key-generation-name=\"" + Sha256Name + "\" manifest:key-size=\"32\"/>"
                + "</manifest:encryption-data>";
        }
        else
        {
            byte[] key = Rfc2898DeriveBytes.Pbkdf2(start, s_salt, 1000, HashAlgorithmName.SHA1, 32);
            using var aes = Aes.Create();
            aes.Key = key;
            stored = aes.EncryptCbc(compressed, s_iv, PaddingMode.PKCS7);
            byte[] checksum = SHA256.HashData(compressed.AsSpan(0, Math.Min(1024, compressed.Length)));
            encryption = "<manifest:encryption-data manifest:checksum-type=\"" + ChecksumName + "\" manifest:checksum=\"" + Convert.ToBase64String(checksum) + "\">"
                + "<manifest:algorithm manifest:algorithm-name=\"" + CbcName + "\" manifest:initialisation-vector=\"" + Convert.ToBase64String(s_iv) + "\"/>"
                + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"1000\" manifest:salt=\"" + Convert.ToBase64String(s_salt) + "\"/>"
                + "<manifest:start-key-generation manifest:start-key-generation-name=\"" + Sha256Name + "\" manifest:key-size=\"32\"/>"
                + "</manifest:encryption-data>";
        }

        string size = omitSize ? string.Empty : " manifest:size=\"" + (declaredSize ?? inner.Length).ToString(CultureInfo.InvariantCulture) + "\"";
        string manifest = Manifest("<manifest:file-entry manifest:full-path=\"encrypted-package\" manifest:media-type=\"application/octet-stream\"" + size + ">" + encryption + "</manifest:file-entry>\n");
        if (editManifest is not null)
        {
            manifest = editManifest(manifest);
        }

        if (tamper is not null)
        {
            stored = tamper(stored);
        }

        return new ZipBuilder()
            .Add("mimetype", Encoding.ASCII.GetBytes(Presentation))
            .Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest))
            .Add("encrypted-package", stored)
            .Build();
    }

    private static byte[] Deflate(byte[] content)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, new ZLibCompressionOptions { CompressionLevel = 6, CompressionStrategy = ZLibCompressionStrategy.Default }, leaveOpen: true))
        {
            deflate.Write(content);
        }

        return output.ToArray();
    }

    private static void SetCore(OdfPackageWriter writer)
    {
        const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
        const string DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("office", "presentation", OfficeNs);
            xml.WriteStartElement("draw", "page", DrawNs);
            xml.WriteAttributeString("draw", "name", DrawNs, "page1");
            xml.WriteStartElement("text", "p", TextNs);
            xml.WriteString("Hello");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Styles, static xml =>
        {
            xml.WriteStartElement("office", "styles", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Meta, static xml =>
        {
            xml.WriteStartElement("office", "meta", OfficeNs);
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Settings, static xml =>
        {
            xml.WriteStartElement("office", "settings", OfficeNs);
            xml.WriteEndElement();
        });
    }

    // Reads content.xml through the XML reader of the package and finds an element text.
    private sealed class XmlReaderScope : IDisposable
    {
        private readonly System.Xml.XmlReader _reader;

        private XmlReaderScope(System.Xml.XmlReader reader)
        {
            _reader = reader;
        }

        public static XmlReaderScope Open(OdfPackage package)
        {
            return new XmlReaderScope(package.CreateXmlReader(package.Content));
        }

        public bool ReadToText(string expected)
        {
            while (_reader.Read())
            {
                if (_reader.NodeType == System.Xml.XmlNodeType.Text && string.Equals(_reader.Value, expected, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        public void Dispose()
        {
            _reader.Dispose();
        }
    }

    private sealed class Run : IDisposable
    {
        private readonly List<IDisposable> _secrets = [];

        public Run(ResourceLimits? limits = null, BlobStoreOptions? blobOptions = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore(blobOptions);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public LoadOptions Options(string password, int attempts = 3)
        {
            var secret = SecretValue.FromChars(password);
            _secrets.Add(secret);
            return new LoadOptions { Password = secret, MaxPasswordAttempts = attempts };
        }

        public void Dispose()
        {
            foreach (IDisposable secret in _secrets)
            {
                secret.Dispose();
            }

            Blobs.Dispose();
            Scope.Dispose();
        }
    }
}
