// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Packaging.Zip;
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
/// Tests of AES-256-GCM with Argon2id for ODF entries (T23.20.01, FR-ODP-347): <see cref="OdfGcmCipher"/>, the AES-GCM path of
/// <see cref="OdfEntryDecryptor"/> and <see cref="OdfEntryEncryptor"/>, the checks of <see cref="OdfEncryptionData"/> for Argon2id parameters of a
/// hostile manifest, and the Argon2id attributes of the manifest writer and reader. A tag that does not verify is a wrong password
/// (<see cref="InvalidPasswordException"/>) until a password was confirmed, and damage afterwards.
/// </summary>
/// <remarks>
/// The entries that the reader is given are made here from framework primitives (<see cref="SHA256"/> for the start key, <see cref="DeflateStream"/>,
/// <see cref="AesGcm"/>) and the Argon2id of <see cref="Argon2id"/>, which <see cref="Argon2idTests"/> checks against the vectors of RFC 9106; the
/// entries that the writer makes are decrypted the same way. The layout is the one the reader expects: the 12-byte nonce in the manifest, the
/// stored bytes the ciphertext followed by the 16-byte tag.
/// </remarks>
[TestClass]
[DoNotParallelize] // Each derivation fills 64 MiB in four lanes, which need processors that the tests of other classes would take.
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-347")]
public sealed class OdfGcmCipherTests
{
    private const string Password = "Pa\u00dfwort f\u00fcr GCM";
    private const string GcmName = "http://www.w3.org/2009/xmlenc11#aes256-gcm";
    private const string Sha256Name = "http://www.w3.org/2000/09/xmldsig#sha256";
    private const string LibreOfficeArgon2 = "urn:org:documentfoundation:names:experimental:office:manifest:argon2id";
    private const ulong Seed = 0x6C3_2026;

    // Small parameters keep the reader tests fast; the writer uses those of OdfGcmCipher.DefaultArgon2.
    private static readonly Argon2Parameters s_small = new(Iterations: 2, MemoryKiB: 64, Lanes: 2);
    private static readonly byte[] s_salt = [.. Enumerable.Range(0x10, 16).Select(static i => (byte)i)];
    private static readonly byte[] s_nonce = [.. Enumerable.Range(0x40, 12).Select(static i => (byte)i)];

    private static readonly byte[] s_content = Encoding.UTF8.GetBytes(
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\">"
        + string.Concat(Enumerable.Repeat("<office:body>Revenue grew by twelve percent.</office:body>", 40))
        + "</office:document-content>");

    // ---- the cipher ----

    [TestMethod]
    public void Seal_IsCiphertextFollowedByTheTagOfAesGcm()
    {
        byte[] key = [.. Enumerable.Range(0, 32).Select(static i => (byte)(i * 3))];
        byte[] plaintext = Encoding.ASCII.GetBytes("compressed bytes of an entry");
        byte[] expectedCipher = new byte[plaintext.Length];
        byte[] expectedTag = new byte[16];
        using (var aes = new AesGcm(key, 16))
        {
            aes.Encrypt(s_nonce, plaintext, expectedCipher, expectedTag);
        }

        byte[] sealedBytes = new byte[plaintext.Length + 16];
        OdfGcmCipher.Seal(key, s_nonce, plaintext, sealedBytes);

        CollectionAssert.AreEqual(expectedCipher.Concat(expectedTag).ToArray(), sealedBytes);
    }

    [TestMethod]
    public void TryOpen_VerifiesTheTagAndClearsThePlaintextWhenItFails()
    {
        byte[] key = [.. Enumerable.Range(0, 32).Select(static i => (byte)i)];
        byte[] plaintext = Encoding.ASCII.GetBytes("0123456789abcdef0123");
        byte[] sealedBytes = new byte[plaintext.Length + 16];
        OdfGcmCipher.Seal(key, s_nonce, plaintext, sealedBytes);
        byte[] opened = new byte[plaintext.Length];

        Assert.IsTrue(OdfGcmCipher.TryOpen(key, s_nonce, sealedBytes, opened));
        CollectionAssert.AreEqual(plaintext, opened);

        sealedBytes[3] ^= 0x01;
        Assert.IsFalse(OdfGcmCipher.TryOpen(key, s_nonce, sealedBytes, opened));
        Assert.IsTrue(opened.All(static b => b == 0));
        Assert.ThrowsExactly<ArgumentException>(() => OdfGcmCipher.TryOpen(key, s_nonce, new byte[15], []));
        Assert.ThrowsExactly<ArgumentException>(() => OdfGcmCipher.Seal(key, s_nonce.AsSpan(0, 8), plaintext, sealedBytes));
        Assert.ThrowsExactly<ArgumentException>(() => OdfGcmCipher.Seal(key.AsSpan(0, 16), s_nonce, plaintext, sealedBytes));
    }

    // ---- reading (FR-ODP-347, FR-ODP-343) ----

    [TestMethod]
    public void Open_AnEntryMadeWithFrameworkPrimitives_DecryptsAndInflates()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);

        byte[] plain = ReadAll(decryptor.Open(Entry(), new MemoryStream(Payload(Password, s_content), writable: false)));

        CollectionAssert.AreEqual(s_content, plain);
        Assert.IsTrue(decryptor.IsPasswordConfirmed);
        Assert.AreEqual(0, run.Codes.Length);
        Assert.AreEqual(0L, run.Scope.Buffers.OutstandingBytes, "The Argon2id memory, the payload and the plaintext went back to the pool.");
    }

    [TestMethod]
    public void Open_TheOdf15NameAndTheManifestNamespaceForms_AreReadToo()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);
        ManifestEntry entry = Entry() with { Encryption = Data() with { KeyDerivationName = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.5#argon2id" } };

        CollectionAssert.AreEqual(s_content, ReadAll(decryptor.Open(entry, new MemoryStream(Payload(Password, s_content)))));
    }

    [TestMethod]
    public void Open_AWrongPassword_IsInvalidPasswordException()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor("not the password");
        var source = new MemoryStream(Payload(Password, s_content));

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => decryptor.Open(Entry(), source));

        Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
        Assert.IsFalse(decryptor.IsPasswordConfirmed);
        Assert.IsFalse(source.CanRead, "The stored bytes are disposed when opening fails.");
        Assert.AreEqual(0L, run.Scope.Buffers.OutstandingBytes);
    }

    [TestMethod]
    public void Open_ATamperedEntryAfterTheRightPasswordWasConfirmed_IsDamage()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);
        _ = ReadAll(decryptor.Open(Entry(), new MemoryStream(Payload(Password, s_content))));
        byte[] tampered = Payload(Password, s_content);
        tampered[^1] ^= 0x80;

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => decryptor.Open(Entry("styles.xml"), new MemoryStream(tampered)));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Open_AnEntryShorterThanItsTag_IsDamage()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => decryptor.Open(Entry(), new MemoryStream(new byte[15])));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Open_AWrongManifestSize_IsDamage()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);
        ManifestEntry entry = Entry() with { Size = s_content.Length + 1 };

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => ReadAll(decryptor.Open(entry, new MemoryStream(Payload(Password, s_content)))));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void CheckPassword_TheTagTellsTheRightPasswordFromAWrongOne()
    {
        using var run = new Run();
        byte[] payload = Payload(Password, s_content);
        using OdfEntryDecryptor wrong = run.Decryptor("wrong");
        using OdfEntryDecryptor right = run.Decryptor(Password);

        Assert.IsFalse(wrong.CheckPassword(Entry(), new MemoryStream(payload)));
        Assert.IsTrue(right.CheckPassword(Entry(), new MemoryStream(payload)));
        Assert.IsTrue(right.IsPasswordConfirmed);
        Assert.AreEqual(0, run.Codes.Length, "A rejected candidate is not an error of the operation.");
    }

    [TestMethod]
    public void CreatePasswordVerifier_AManifestOfGcmEntriesOnly_ChecksTheTag()
    {
        using var run = new Run();
        byte[] payload = Payload(Password, s_content);
        var manifest = new OdfManifest(null, false, [Entry()], []);

        Assert.AreSame(manifest.Entries[0], OdfEntryDecryptor.FindVerifiableEntry(manifest), "A GCM entry has no checksum, but its tag verifies the password.");
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, _ => new MemoryStream(payload), run.Scope);

        Assert.IsFalse(verify(run.Secret("wrong")));
        Assert.IsTrue(verify(run.Secret(Password)));
    }

    // ---- limits of a hostile manifest ----

    [TestMethod]
    public void Check_Argon2ParametersOfAHostileManifest_AreDamage()
    {
        AssertDamaged(Data() with { Argon2Lanes = null });
        AssertDamaged(Data() with { Argon2MemoryKiB = 15, Argon2Lanes = 2 });
        AssertDamaged(Data() with { Argon2Lanes = Argon2Parameters.MaxLanes + 1, Argon2MemoryKiB = int.MaxValue });
        AssertDamaged(Data() with { Argon2Iterations = 1, Argon2MemoryKiB = (4 * 1024 * 1024) + 4, Argon2Lanes = 4 });
        AssertDamaged(Data() with { Argon2Iterations = 5, Argon2MemoryKiB = 4 * 1024 * 1024, Argon2Lanes = 4 });
        AssertDamaged(Data() with { Argon2Iterations = (1 << 24) / 8 + 1, Argon2MemoryKiB = 8, Argon2Lanes = 1 });
        Assert.IsNull((Data() with { Argon2Iterations = 4, Argon2MemoryKiB = 4 * 1024 * 1024, Argon2Lanes = 4 }).Check("content.xml"), "4 GiB in four passes is 2^24 blocks, the most accepted.");
        Assert.IsNull((Data() with { IterationCount = null }).Check("content.xml"), "Argon2id needs no PBKDF2 iteration count.");
    }

    [TestMethod]
    public void Open_Argon2MemoryAboveTheMemoryBudget_IsAResourceLimit()
    {
        using var run = new Run(ResourceLimits.Server with { MemoryBudgetBytes = 32 * 1024 });
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => decryptor.Open(Entry(), new MemoryStream(Payload(Password, s_content))));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Open_Argon2PassesAboveTheSpinCountLimit_IsAResourceLimit()
    {
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = 1 });
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => decryptor.Open(Entry(), new MemoryStream(Payload(Password, s_content))));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Open_AStoredEntryAboveTheEntryLimit_IsAResourceLimit()
    {
        byte[] payload = Payload(Password, s_content);
        using var run = new Run(ResourceLimits.Server with { MaxEntryUncompressedBytes = payload.Length - 1 });
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);
        ManifestEntry entry = Entry() with { Size = null };

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => decryptor.Open(entry, new NonSeekableStream(payload)));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Open_ANonSeekableSource_IsReadWhole()
    {
        byte[] content = [.. Enumerable.Range(0, 100_000).Select(static i => (byte)((i * 31) ^ (i >> 7)))];
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(Password);
        ManifestEntry entry = Entry() with { Size = content.Length };

        CollectionAssert.AreEqual(content, ReadAll(decryptor.Open(entry, new NonSeekableStream(Payload(Password, content)))));
    }

    // ---- writing (FR-ODP-347, FR-ODP-350) ----

    [TestMethod]
    [Requirement("FR-ODP-350")]
    public void EncryptAll_Gcm_OneSaltPerSaveANoncePerEntryAndTheLibreOfficeManifestForm()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor(RandomSource.CreateDeterministic(Seed));
        byte[] styles = Encoding.UTF8.GetBytes("<office:document-styles/>");

        IReadOnlyList<OdfEncryptedEntry> entries = encryptor.EncryptAll([new("content.xml", run.Blob(s_content)), new("styles.xml", run.Blob(styles))]);

        IRandomSource reference = RandomSource.CreateDeterministic(Seed);
        byte[] salt = RandomSource.GetBytes(reference, 16);
        for (int index = 0; index < entries.Count; index++)
        {
            OdfEncryptionData data = entries[index].Data;
            CollectionAssert.AreEqual(salt, data.Salt.ToArray(), "salt of entry " + index);
            CollectionAssert.AreEqual(RandomSource.GetBytes(reference, 12), data.InitialisationVector.ToArray(), "nonce of entry " + index);
            Assert.AreEqual(GcmName, data.AlgorithmName);
            Assert.AreEqual(LibreOfficeArgon2, data.KeyDerivationName);
            Assert.AreEqual(32, data.KeySize);
            Assert.IsNull(data.IterationCount);
            Assert.IsNull(data.ChecksumType, "The tag authenticates the entry; no checksum is written.");
            Assert.IsTrue(data.Checksum.IsDefaultOrEmpty);
            Assert.AreEqual(3, data.Argon2Iterations);
            Assert.AreEqual(65536, data.Argon2MemoryKiB);
            Assert.AreEqual(4, data.Argon2Lanes);
            Assert.IsNull(data.Check(entries[index].Path));
        }

        Assert.AreEqual((long)s_content.Length, entries[0].Size);
        Assert.AreEqual((long)styles.Length, entries[1].Size);

        // Decrypted with framework primitives and the RFC-checked Argon2id: the start key is SHA-256 of the UTF-8 password.
        byte[] key = new byte[32];
        Argon2id.DeriveKey(SHA256.HashData(Encoding.UTF8.GetBytes(Password)), salt, new Argon2Parameters(3, 65536, 4), key);
        CollectionAssert.AreEqual(s_content, IndependentDecrypt(key, entries[0]));
        CollectionAssert.AreEqual(styles, IndependentDecrypt(key, entries[1]));
        Assert.HasCount(12 + Deflate(s_content).Length + 16, ReadAll(entries[0].Ciphertext.OpenRead()));
    }

    [TestMethod]
    public void EncryptAll_Gcm_TheLibraryReaderReadsItBackAndRejectsAWrongPassword()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor();
        OdfEncryptedEntry entry = encryptor.Encrypt("content.xml", run.Blob(s_content));
        var manifestEntry = new ManifestEntry(entry.Path, "text/xml", Size: entry.Size, Encryption: entry.Data);

        using (OdfEntryDecryptor right = run.Decryptor(Password))
        {
            CollectionAssert.AreEqual(s_content, ReadAll(right.Open(manifestEntry, entry.Ciphertext.OpenRead())));
        }

        using OdfEntryDecryptor wrong = run.Decryptor(Password + "!");
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => wrong.Open(manifestEntry, entry.Ciphertext.OpenRead()));
    }

    [TestMethod]
    public void EncryptAll_Gcm_TheKeyOfTheSaveIsDerivedOnceAndClearedOnDispose()
    {
        using var run = new Run();
        OdfEntryEncryptor encryptor = run.Encryptor();

        OdfEncryptedEntry first = encryptor.Encrypt("content.xml", run.Blob(s_content));
        OdfEncryptedEntry second = encryptor.Encrypt("styles.xml", run.Blob(s_content));
        encryptor.Dispose();

        CollectionAssert.AreEqual(first.Data.Salt.ToArray(), second.Data.Salt.ToArray(), "One salt for the package.");
        CollectionAssert.AreNotEqual(first.Data.InitialisationVector.ToArray(), second.Data.InitialisationVector.ToArray(), "A fresh nonce per entry.");
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.Encrypt("meta.xml", run.Blob(s_content)));
    }

    [TestMethod]
    public void PackageWriter_Odf14WithGcm_IsUnlockedAndReadBackByTheReadingSide()
    {
        byte[] zip;
        using (var run = new Run())
        {
            var writer = new OdfPackageWriter(OdfVersion.Odf14, template: false, run.Scope);
            writer.SetPart(OdfRootKind.Content, static xml =>
            {
                xml.WriteStartElement("office", "body", "urn:oasis:names:tc:opendocument:xmlns:office:1.0");
                xml.WriteString("Confidential figures");
                xml.WriteEndElement();
            });
            writer.SetPart(OdfRootKind.Styles, static xml => xml.WriteElementString("office", "styles", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", string.Empty));
            writer.SetPart(OdfRootKind.Meta, static xml => xml.WriteElementString("office", "meta", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", string.Empty));
            writer.SetPart(OdfRootKind.Settings, static xml => xml.WriteElementString("office", "settings", "urn:oasis:names:tc:opendocument:xmlns:office:1.0", string.Empty));
            writer.AddFile("Pictures/a.png", "image/png", run.Blob([0x89, 0x50, 0x4E, 0x47, 1, 2, 3]));
            writer.SetEncryption(run.Encryptor());
            using var output = new MemoryStream();
            writer.Write(output);
            zip = output.ToArray();
        }

        using var reading = new Run();
        using var stream = new MemoryStream(zip, writable: false);
        using var package = OdfPackage.Open(stream, reading.Scope);
        OdfManifest manifest = package.GetManifest();
        Assert.AreEqual("1.4", manifest.Version);
        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? content));
        Assert.AreEqual(OdfEntryCipher.Aes256Gcm, content.Encryption!.Cipher);
        Assert.AreEqual(OdfKeyDerivation.Argon2id, content.Encryption.KeyDerivation);
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenStored(package, entry), reading.Scope);
        Assert.IsFalse(verify(reading.Secret("wrong")));
        Assert.IsTrue(verify(reading.Secret(Password)));
        using OdfEntryDecryptor decryptor = reading.Decryptor(Password);
        string xml = Encoding.UTF8.GetString(ReadAll(decryptor.Open(content, OpenStored(package, content))));
        StringAssert.Contains(xml, "Confidential figures");
        Assert.IsTrue(manifest.TryGetEntry("Pictures/a.png", out ManifestEntry? picture));
        CollectionAssert.AreEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 }, ReadAll(decryptor.Open(picture, OpenStored(package, picture))));
    }
    // ---- the manifest (FR-ODP-011, FR-ODP-347) ----

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void ManifestWriter_WritesTheArgon2ParametersInTheLoextNamespaceAndTheReaderReadsThemBack()
    {
        using var output = new MemoryStream();
        ManifestWriter.Write(output, OdfVersion.Odf14, "application/vnd.oasis.opendocument.presentation", [Entry()]);
        string text = Encoding.UTF8.GetString(output.ToArray());

        StringAssert.Contains(text, "xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\"");
        StringAssert.Contains(
            text,
            "<manifest:key-derivation manifest:key-derivation-name=\"" + LibreOfficeArgon2 + "\" manifest:key-size=\"32\" manifest:salt=\""
            + Convert.ToBase64String(s_salt) + "\" loext:argon2-iterations=\"2\" loext:argon2-memory=\"64\" loext:argon2-lanes=\"2\" />");
        Assert.DoesNotContain("manifest:checksum", text);

        using var run = new Run();
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes("application/vnd.oasis.opendocument.presentation"));
        builder.Add("META-INF/manifest.xml", output.ToArray());
        builder.Add("content.xml", Payload(Password, s_content));
        using var package = new MemoryStream(builder.Build(), writable: false);
        using var opened = OdfPackage.Open(package, run.Scope);
        Assert.IsTrue(opened.GetManifest().TryGetEntry("content.xml", out ManifestEntry? entry));
        OdfEncryptionData read = entry.Encryption!;
        Assert.AreEqual(s_small, read.Argon2Parameters);
        Assert.AreEqual(OdfKeyDerivation.Argon2id, read.KeyDerivation);
        Assert.AreEqual(OdfEntryCipher.Aes256Gcm, read.Cipher);
        CollectionAssert.AreEqual(s_nonce, read.InitialisationVector.ToArray());
        Assert.IsNull(read.Check("content.xml"));
    }

    [TestMethod]
    [Requirement("FR-ODP-011")]
    public void ManifestWriter_WithoutArgon2_DeclaresNoLoextNamespace()
    {
        using var output = new MemoryStream();
        ManifestWriter.Write(output, OdfVersion.Odf13, "application/vnd.oasis.opendocument.presentation", [new ManifestEntry("content.xml", "text/xml")]);

        Assert.DoesNotContain("loext", Encoding.UTF8.GetString(output.ToArray()));
    }

    // ---- helpers ----

    private static OdfEncryptionData Data()
    {
        return new OdfEncryptionData(
            ChecksumType: null,
            Checksum: [],
            AlgorithmName: GcmName,
            InitialisationVector: [.. s_nonce],
            StartKeyGenerationName: Sha256Name,
            StartKeySize: 32,
            KeyDerivationName: LibreOfficeArgon2,
            KeySize: 32,
            IterationCount: null,
            Salt: [.. s_salt],
            HasKeyInfo: false,
            Argon2Iterations: s_small.Iterations,
            Argon2MemoryKiB: s_small.MemoryKiB,
            Argon2Lanes: s_small.Lanes);
    }

    private static ManifestEntry Entry(string path = "content.xml")
    {
        return new ManifestEntry(path, "text/xml", Size: s_content.Length, Encryption: Data());
    }

    // The stored bytes of an entry, made independently of the code under test except for Argon2id (checked against RFC 9106).
    private static byte[] Payload(string password, byte[] content)
    {
        byte[] key = new byte[32];
        Argon2id.DeriveKey(SHA256.HashData(Encoding.UTF8.GetBytes(password)), s_salt, s_small, key);
        byte[] compressed = Deflate(content);
        byte[] cipher = new byte[compressed.Length];
        byte[] tag = new byte[16];
        using var aes = new AesGcm(key, 16);
        aes.Encrypt(s_nonce, compressed, cipher, tag);
        return [.. cipher, .. tag];
    }

    private static byte[] IndependentDecrypt(byte[] key, OdfEncryptedEntry entry)
    {
        byte[] stored = ReadAll(entry.Ciphertext.OpenRead());
        byte[] compressed = new byte[stored.Length - 12 - 16];
        CollectionAssert.AreEqual(entry.Data.InitialisationVector.ToArray(), stored[..12], "The nonce comes first (XML Encryption 1.1 section 5.2.4).");
        using (var aes = new AesGcm(key, 16))
        {
            aes.Decrypt(entry.Data.InitialisationVector.AsSpan(), stored.AsSpan(12, compressed.Length), stored.AsSpan(12 + compressed.Length), compressed);
        }

        using var source = new MemoryStream(compressed);
        using var inflate = new DeflateStream(source, CompressionMode.Decompress);
        return ReadAll(inflate, dispose: false);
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

    private static byte[] ReadAll(Stream stream, bool dispose = true)
    {
        try
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
        finally
        {
            if (dispose)
            {
                stream.Dispose();
            }
        }
    }

    private static Stream OpenStored(OdfPackage package, ManifestEntry entry)
    {
        Assert.IsTrue(package.TryGetEntry(entry.FullPath, out ZipPackageEntry? zipEntry));
        return package.Zip.OpenEntry(zipEntry);
    }
    private static void AssertDamaged(OdfEncryptionData data)
    {
        EncryptionRejection rejection = data.Check("content.xml")!;
        Assert.IsNotNull(rejection);
        Assert.AreEqual("PS3208", rejection.Descriptor.Code.Value);
        Assert.IsTrue(rejection.IsStructural);
    }

    private sealed class Run : IDisposable
    {
        private readonly List<IDisposable> _disposables = [];

        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public IBlobSource Blob(byte[] content)
        {
            return Blobs.Get(Blobs.Add(content));
        }

        public SecretValue Secret(string password)
        {
            var secret = SecretValue.FromChars(password);
            _disposables.Add(secret);
            return secret;
        }

        public OdfEntryDecryptor Decryptor(string password)
        {
            return new OdfEntryDecryptor(Secret(password), Scope);
        }

        public OdfEntryEncryptor Encryptor(IRandomSource? random = null)
        {
            var options = new OdfEncryptionOptions { Cipher = OdfCipher.Aes256Gcm };
            var encryptor = new OdfEntryEncryptor(Secret(Password), options, Blobs, Scope, random);
            _disposables.Add(encryptor);
            return encryptor;
        }

        public void Dispose()
        {
            foreach (IDisposable disposable in _disposables)
            {
                disposable.Dispose();
            }

            Blobs.Dispose();
            Scope.Dispose();
        }
    }

    // A stream without a length, so that the reader grows its buffer.
    private sealed class NonSeekableStream(byte[] data) : MemoryStream(data, writable: false)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();
    }
}
