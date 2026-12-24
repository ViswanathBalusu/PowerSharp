// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Tests of <see cref="OdfEntryDecryptor"/> (T23.14.03, FR-ODP-341, FR-ODP-342, FR-ODP-343, FR-ODP-344, FR-ODP-350): AES-256-CBC entries with SHA-1
/// and SHA-256 start keys and the two checksum families, streaming decryption with the padding judged by its count byte, raw DEFLATE under the
/// limits, size and checksum verification, a wrong password, a truncated entry, and the seam where the Blowfish transform plugs in.
/// </summary>
/// <remarks>
/// The ciphertexts are made by an independent reference script written for the task (Python 3: <c>hashlib</c> for the start keys, PBKDF2 and the
/// checksums, <c>zlib</c> for raw DEFLATE, and AES-256-CBC of the <c>cryptography</c> package, which is OpenSSL; nothing of PowerSharp), see
/// <see cref="OdfEntryDecryptorFixtures"/>. The expected plaintexts are literals or fixed formulas written here, not read back from the code under test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-343")]
public sealed class OdfEntryDecryptorTests
{
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";
    private const string Aes256CbcName = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";
    private const string Sha256Name = "http://www.w3.org/2000/09/xmldsig#sha256";
    private const string Sha1Name = "http://www.w3.org/2000/09/xmldsig#sha1";

    private const string Xml1 =
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
        + "<office:document-content xmlns:office=\"urn:oasis:names:tc:opendocument:xmlns:office:1.0\" "
        + "xmlns:draw=\"urn:oasis:names:tc:opendocument:xmlns:drawing:1.0\" "
        + "xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\">"
        + "<office:body><office:presentation><draw:page draw:name=\"page1\">"
        + "<draw:frame draw:name=\"Title\"><draw:text-box><text:p>Quarterly results</text:p></draw:text-box></draw:frame>"
        + "<draw:frame draw:name=\"Body\"><draw:text-box><text:p>Revenue grew by twelve percent.</text:p>"
        + "<text:p>Margins held steady across every region we operate in.</text:p></draw:text-box></draw:frame>"
        + "</draw:page></office:presentation></office:body></office:document-content>";

    private static readonly string s_xml2 = Xml1
        .Replace("Quarterly results", "Zusammenfassung f\u00fcr das Gesch\u00e4ftsjahr \u2713", StringComparison.Ordinal)
        .Replace("page1", "Seite1", StringComparison.Ordinal);

    private static readonly int[] s_secondAndThirdAttempt = [2, 3];

    private static readonly Dictionary<string, EntryFixture> s_fixtures = new[]
    {
        OdfEntryDecryptorFixtures.Sha256Start,
        OdfEntryDecryptorFixtures.Sha1Start,
        OdfEntryDecryptorFixtures.LegacyLabel,
        OdfEntryDecryptorFixtures.Large,
        OdfEntryDecryptorFixtures.Window1023,
        OdfEntryDecryptorFixtures.Window1024,
        OdfEntryDecryptorFixtures.Window1025,
        OdfEntryDecryptorFixtures.Zeros,
        OdfEntryDecryptorFixtures.ArbitraryPadding,
        OdfEntryDecryptorFixtures.NotDeflate,
        OdfEntryDecryptorFixtures.NoChecksum,
    }.ToDictionary(static f => f.Name, StringComparer.Ordinal);

    // ---- helpers ----

    private static EntryFixture Fixture(string name)
    {
        return s_fixtures[name];
    }

    private static byte[] Raw(string base64)
    {
        return Convert.FromBase64String(base64);
    }

    private static ImmutableArray<byte> Bytes(string base64)
    {
        return [.. Convert.FromBase64String(base64)];
    }

    private static OdfEncryptionData AesData(EntryFixture f)
    {
        bool sha256 = f.StartKeyHash == "sha256";
        return new OdfEncryptionData(
            f.ChecksumType,
            f.ChecksumType is null ? default : Bytes(f.Checksum),
            Aes256CbcName,
            Bytes(f.Iv),
            sha256 ? Sha256Name : Sha1Name,
            sha256 ? 32 : 20,
            "PBKDF2",
            32,
            f.Iterations,
            Bytes(f.Salt),
            HasKeyInfo: false);
    }

    private static ManifestEntry Entry(EntryFixture f, long? size, string path = "content.xml")
    {
        return new ManifestEntry(path, "text/xml", Size: size, Encryption: AesData(f));
    }

    private static ManifestEntry Entry(EntryFixture f)
    {
        return Entry(f, f.PlainSize);
    }

    private static byte[] Expected(EntryFixture f)
    {
        switch (f.Name)
        {
            case "Sha1Start":
                return Encoding.UTF8.GetBytes(s_xml2);
            case "Large":
                // x(i+1) = (1103515245 x(i) + 12345) mod 2^31 from 42, bits 16 to 23, as the reference script makes it.
                byte[] large = new byte[f.PlainSize];
                long x = 42;
                for (int i = 0; i < large.Length; i++)
                {
                    x = ((1103515245L * x) + 12345L) & 0x7FFFFFFFL;
                    large[i] = (byte)((x >> 16) & 0xFF);
                }

                return large;
            case "Window1023":
            case "Window1024":
            case "Window1025":
                return [.. Enumerable.Range(0, (int)f.PlainSize).Select(static i => (byte)((i * 7) + 3))];
            case "Zeros":
                return new byte[f.PlainSize];
            default:
                return Encoding.UTF8.GetBytes(Xml1);
        }
    }

    private static byte[] ReadAll(Stream stream)
    {
        using (stream)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return copy.ToArray();
        }
    }

    private static MemoryStream Source(EntryFixture f)
    {
        return new MemoryStream(Raw(f.Ciphertext), writable: false);
    }

    private sealed class Run : IDisposable
    {
        private readonly List<SecretValue> _secrets = [];

        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public SecretValue Secret(string password)
        {
            var secret = SecretValue.FromChars(password);
            _secrets.Add(secret);
            return secret;
        }

        public OdfEntryDecryptor Decryptor(string password, int chunk = OdfEntryDecryptor.DefaultChunkBytes, OdfEntryCipherFactory? blowfish = null)
        {
            return new OdfEntryDecryptor(Secret(password), Scope, blowfish, chunk);
        }

        public void Dispose()
        {
            foreach (SecretValue secret in _secrets)
            {
                secret.Dispose();
            }

            Scope.Dispose();
        }
    }

    // A source that remembers how much was read from it and whether it was disposed.
    private sealed class WatchedStream : MemoryStream
    {
        public WatchedStream(byte[] data)
            : base(data, writable: false)
        {
        }

        public bool Closed { get; private set; }

        public long ReadTotal { get; private set; }

        // MemoryStream hands a span read of a derived type to this override, so counting here counts every read once.
        public override int Read(byte[] buffer, int offset, int count)
        {
            int read = base.Read(buffer, offset, count);
            ReadTotal += read;
            return read;
        }

        protected override void Dispose(bool disposing)
        {
            Closed = true;
            base.Dispose(disposing);
        }
    }

    // ---- both start keys, both checksum families (FR-ODP-341, FR-ODP-342, FR-ODP-343) ----

    [TestMethod]
    [DataRow("Sha256Start")]
    [DataRow("Sha1Start")]
    [DataRow("LegacyLabel")]
    [DataRow("Large")]
    [DataRow("Window1023")]
    [DataRow("Window1024")]
    [DataRow("Window1025")]
    [DataRow("ArbitraryPadding")]
    [DataRow("NoChecksum")]
    public void Open_Fixture_DecryptsInflatesAndChecks(string name)
    {
        EntryFixture f = Fixture(name);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        byte[] plain = ReadAll(decryptor.Open(Entry(f), Source(f)));

        CollectionAssert.AreEqual(Expected(f), plain);
        Assert.AreEqual(0, run.Codes.Length);
        Assert.AreEqual(f.ChecksumType is not null, decryptor.IsPasswordConfirmed);
    }

    [TestMethod]
    public void Open_Sha256StartKeyWithSha256Checksum_Decrypts()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        Assert.AreEqual("sha256", f.StartKeyHash);
        Assert.EndsWith("#sha256-1k", f.ChecksumType!, StringComparison.Ordinal);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    public void Open_Sha1StartKeyWithSha1UrnChecksumAndNonAsciiPassword_UsesTheUtf8OfThePassword()
    {
        // The password has Latin-1 letters, a check mark and an emoji (a surrogate pair); the start key is SHA-1 of its UTF-8 bytes.
        EntryFixture f = OdfEntryDecryptorFixtures.Sha1Start;
        Assert.AreEqual("sha1", f.StartKeyHash);
        Assert.EndsWith("#sha1-1k", f.ChecksumType!, StringComparison.Ordinal);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(s_xml2), ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    public void Open_LegacySha1LabelChecksum_Verifies()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.LegacyLabel;
        Assert.AreEqual("SHA1/1K", f.ChecksumType);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    [DataRow("Sha256Start", 16)]
    [DataRow("Sha256Start", 48)]
    [DataRow("Large", 16)]
    [DataRow("Large", 64)]
    [DataRow("Large", 1024)]
    [DataRow("Large", 3008)]
    [DataRow("Large", 4096)]
    [DataRow("Window1023", 32)]
    [DataRow("Window1024", 32)]
    [DataRow("Window1025", 48)]
    [DataRow("Window1024", 1040)]
    [DataRow("ArbitraryPadding", 64)]
    public void Open_AnyChunkSize_GivesTheSamePlaintext(string name, int chunk)
    {
        EntryFixture f = Fixture(name);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, chunk);

        CollectionAssert.AreEqual(Expected(f), ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    public void Open_ReadInSmallPieces_GivesTheSamePlaintext()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        using Stream stream = decryptor.Open(Entry(f), Source(f));
        var plain = new List<byte>();
        byte[] piece = new byte[7];

        int read;
        while ((read = stream.Read(piece, 0, piece.Length)) > 0)
        {
            plain.AddRange(piece.AsSpan(0, read).ToArray());
        }

        CollectionAssert.AreEqual(Expected(f), plain);
    }

    [TestMethod]
    public void Open_PaddingIsJudgedByItsCountByteOnly()
    {
        // XML Encryption pads with arbitrary bytes and a count in the last byte; the other padding bytes of this entry are 0xAB.
        EntryFixture f = OdfEntryDecryptorFixtures.ArbitraryPadding;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    public void Open_ShortReadsFromTheSource_AreHandled()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);

        byte[] plain = ReadAll(decryptor.Open(Entry(f), new OneByteStream(Raw(f.Ciphertext))));

        CollectionAssert.AreEqual(Expected(f), plain);
    }

    private sealed class OneByteStream : MemoryStream
    {
        public OneByteStream(byte[] data)
            : base(data, writable: false)
        {
        }

        public override int Read(Span<byte> buffer)
        {
            return base.Read(buffer[..Math.Min(1, buffer.Length)]);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return base.Read(buffer, offset, Math.Min(1, count));
        }
    }

    // ---- streaming (FR-ODP-344) ----

    [TestMethod]
    public void Open_ReadsTheSourceAsTheOutputIsConsumed()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        var source = new WatchedStream(Raw(f.Ciphertext));
        using Stream stream = decryptor.Open(Entry(f), source);

        Assert.AreEqual(0L, source.ReadTotal, "Opening reads nothing.");
        Assert.AreNotEqual(-1, stream.ReadByte());

        // The first 1,024 bytes and the held block are needed to judge the checksum (1,088 bytes in chunks of 64); one more fill follows for the
        // inflater, and most of the 3,008 bytes of the entry are not read yet.
        Assert.IsGreaterThanOrEqualTo(1040L, source.ReadTotal);
        Assert.IsLessThanOrEqualTo(2176L, source.ReadTotal);
    }

    [TestMethod]
    public void Open_DisposingTheResult_DisposesTheSource()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        var source = new WatchedStream(Raw(f.Ciphertext));

        Stream stream = decryptor.Open(Entry(f), source);
        Assert.IsFalse(source.Closed);
        stream.Dispose();

        Assert.IsTrue(source.Closed);
    }

    [TestMethod]
    public void Open_Stream_IsForwardOnlyAndReadOnly()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        using Stream stream = decryptor.Open(Entry(f), Source(f));

        Assert.IsTrue(stream.CanRead);
        Assert.IsFalse(stream.CanSeek);
        Assert.IsFalse(stream.CanWrite);
        Assert.ThrowsExactly<NotSupportedException>(() => _ = stream.Length);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Position = 0);
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => stream.Write([1], 0, 1));
    }

    // ---- a wrong password (FR-ODP-343) ----

    [TestMethod]
    [DataRow("Sha256Start")]
    [DataRow("Sha1Start")]
    [DataRow("LegacyLabel")]
    [DataRow("Large")]
    [DataRow("Window1023")]
    [DataRow("Window1024")]
    [DataRow("Window1025")]
    public void Open_WrongPassword_ThrowsInvalidPasswordException(string name)
    {
        EntryFixture f = Fixture(name);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            using var run = new Run();
            using OdfEntryDecryptor decryptor = run.Decryptor("not-the-password-" + attempt);
            Stream stream = decryptor.Open(Entry(f), Source(f));

            // Most wrong keys leave an impossible padding count, a few leave a possible one: both are a wrong password until a checksum matched.
            InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(stream));

            Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
            CollectionAssert.Contains(run.Codes, "PSA3103");
            Assert.IsFalse(decryptor.IsPasswordConfirmed);
        }
    }

    [TestMethod]
    public void Open_WrongPasswordWithPossiblePadding_ThrowsInvalidPasswordException()
    {
        // The reference script found a wrong password whose key decrypts the last block of this entry to a count from 1 to 16.
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(OdfEntryDecryptorFixtures.WrongPasswordWithValidPadding);

        Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(decryptor.Open(Entry(f), Source(f))));
    }

    [TestMethod]
    [DataRow("Sha256Start")]
    [DataRow("Sha1Start")]
    [DataRow("LegacyLabel")]
    [DataRow("Large")]
    [DataRow("Window1023")]
    [DataRow("Window1024")]
    [DataRow("Window1025")]
    [DataRow("ArbitraryPadding")]
    public void CheckPassword_RightPassword_IsTrue(string name)
    {
        EntryFixture f = Fixture(name);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);

        Assert.IsTrue(decryptor.CheckPassword(Entry(f), Source(f)));
        Assert.IsTrue(decryptor.IsPasswordConfirmed);
    }

    [TestMethod]
    [DataRow("Sha256Start")]
    [DataRow("Sha1Start")]
    [DataRow("Large")]
    [DataRow("Window1024")]
    public void CheckPassword_WrongPassword_IsFalseAndThrowsNothing(string name)
    {
        EntryFixture f = Fixture(name);
        using var run = new Run();
        foreach (string password in new[] { "x", "Tr0ub4dor&3 ", "tr0ub4dor&3", f.Password + "!", OdfEntryDecryptorFixtures.WrongPasswordWithValidPadding })
        {
            using OdfEntryDecryptor decryptor = run.Decryptor(password);

            Assert.IsFalse(decryptor.CheckPassword(Entry(f), Source(f)));
            Assert.IsFalse(decryptor.IsPasswordConfirmed);
        }

        Assert.AreEqual(0, run.Codes.Length);
    }

    [TestMethod]
    public void CheckPassword_ReadsNoMoreThanTheChecksumNeeds()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        var source = new WatchedStream(Raw(f.Ciphertext));

        Assert.IsTrue(decryptor.CheckPassword(Entry(f), source));

        Assert.AreEqual(1088L, source.ReadTotal, "1,024 bytes and the held block, rounded up to chunks of 64.");
        Assert.IsTrue(source.Closed);
    }

    [TestMethod]
    public void CheckPassword_EntryWithoutChecksum_AcceptsAnyPassword()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.NoChecksum;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor("no-checksum-no-check");

        Assert.IsTrue(decryptor.CheckPassword(Entry(f), Source(f)));
        Assert.IsFalse(decryptor.IsPasswordConfirmed, "Nothing was compared.");
    }

    [TestMethod]
    public void Open_WrongPasswordOnAnEntryWithoutChecksum_FailsAsDamageNotAsAPassword()
    {
        // Without a checksum nothing tells a wrong password from damage: the garbage fails in the padding or the inflater.
        EntryFixture f = OdfEntryDecryptorFixtures.NoChecksum;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor("a-wrong-password");
        Stream stream = decryptor.Open(Entry(f), Source(f));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    // ---- damage after the password was confirmed (FR-ODP-343) ----

    [TestMethod]
    public void Open_ChecksumMismatchAfterAMatch_IsDamageNotAWrongPassword()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        _ = ReadAll(decryptor.Open(Entry(f), Source(f)));
        Assert.IsTrue(decryptor.IsPasswordConfirmed);

        byte[] tampered = Raw(f.Ciphertext);
        tampered[40] ^= 0x01;
        Stream stream = decryptor.Open(Entry(f), new MemoryStream(tampered, writable: false));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.Contains(run.Codes, "PS3208");
    }

    [TestMethod]
    public void Open_ChecksumMismatchOnTheFirstEntry_IsAWrongPassword()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        byte[] tampered = Raw(f.Ciphertext);
        tampered[40] ^= 0x01;

        Stream stream = decryptor.Open(Entry(f), new MemoryStream(tampered, writable: false));

        Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(stream));
    }

    // ---- truncated and damaged entries ----

    [TestMethod]
    [DataRow("Sha256Start", 5)]
    [DataRow("Sha256Start", 1)]
    [DataRow("Sha256Start", 15)]
    [DataRow("Large", 9)]
    [DataRow("Window1024", 3)]
    public void Open_CiphertextEndingInsideABlock_IsCorrupt(string name, int cut)
    {
        EntryFixture f = Fixture(name);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        byte[] ciphertext = Raw(f.Ciphertext);
        Stream stream = decryptor.Open(Entry(f), new MemoryStream(ciphertext[..^cut], writable: false));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.Contains(run.Codes, "PS3208");
    }

    [TestMethod]
    public void CheckPassword_CiphertextEndingInsideABlock_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        byte[] ciphertext = Raw(f.Ciphertext);

        Assert.Throws<CorruptDocumentException>(() => decryptor.CheckPassword(Entry(f), new MemoryStream(ciphertext[..^7], writable: false)));
    }

    [TestMethod]
    public void Open_EmptyCiphertext_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f), new MemoryStream([], writable: false));

        Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));
    }

    [TestMethod]
    public void Open_CiphertextMissingItsLastBlocks_IsCorrupt()
    {
        // A cut at a block boundary: the last block that is left is data, not padding, and the entry is shorter than the manifest says.
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password, 64);
        byte[] ciphertext = Raw(f.Ciphertext);
        Stream stream = decryptor.Open(Entry(f), new MemoryStream(ciphertext[..^64], writable: false));

        Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));
    }

    [TestMethod]
    public void Open_ChecksummedDataThatIsNoDeflateStream_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.NotDeflate;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f), Source(f));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.IsTrue(decryptor.IsPasswordConfirmed, "The checksum matched; the data is damaged, the password is right.");
    }

    // ---- manifest:size (FR-ODP-343) ----

    [TestMethod]
    public void Open_SizeThatTheManifestDeclares_IsChecked()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        byte[] plain = ReadAll(decryptor.Open(Entry(f, f.PlainSize), Source(f)));

        Assert.HasCount((int)f.PlainSize, plain);
    }

    [TestMethod]
    public void Open_SizeLargerThanTheData_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f, f.PlainSize + 1), Source(f));

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Open_SizeSmallerThanTheData_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f, f.PlainSize - 1), Source(f));

        Assert.Throws<CorruptDocumentException>(() => ReadAll(stream));
    }

    [TestMethod]
    public void Open_NoSizeInTheManifest_IsNotChecked()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), ReadAll(decryptor.Open(Entry(f, size: null), Source(f))));
    }

    // ---- limits (FR-ODP-344) ----

    [TestMethod]
    public void Open_DeclaredSizeAboveTheEntryLimit_ThrowsBeforeAnythingIsRead()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run(ResourceLimits.Server with { MaxEntryUncompressedBytes = 2000, MaxXmlPartBytes = 2000 });
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        var source = new WatchedStream(Raw(f.Ciphertext));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => decryptor.Open(Entry(f), source));

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual(0L, source.ReadTotal);
        Assert.IsTrue(source.Closed, "A failed open does not leak the source.");
    }

    [TestMethod]
    [Requirement("FR-SEC-230")]
    public void Open_IterationsAboveTheSpinCountLimit_AreAResourceLimit()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run(ResourceLimits.Server with { MaxEncryptionSpinCount = AesData(f).IterationCount!.Value - 1 });
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => decryptor.Open(Entry(f), Source(f)));

        Assert.AreEqual("PS0511", exception.Code.Value);
    }

    [TestMethod]
    public void Open_InflatedDataAboveTheEntryLimit_ThrowsWhileReading()
    {
        // The manifest declares no size, so only the monitor can stop the inflater: 3,000 bytes against a limit of 2,000.
        EntryFixture f = OdfEntryDecryptorFixtures.Large;
        using var run = new Run(ResourceLimits.Server with { MaxEntryUncompressedBytes = 2000, MaxXmlPartBytes = 2000 });
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f, size: null), Source(f));

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadAll(stream));

        Assert.AreEqual("PS0511", exception.Code.Value);
        CollectionAssert.Contains(run.Codes, "PS0511");
    }

    [TestMethod]
    public void Open_DecompressionBomb_StopsAtTheRatioLimit()
    {
        // 4 MiB of zeros in about 4 KB of compressed data, which is a ratio of about 1,000 to 1 against a limit of 100 to 1.
        EntryFixture f = OdfEntryDecryptorFixtures.Zeros;
        using var run = new Run(ResourceLimits.Server with { MaxCompressionRatio = 100 });
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f, size: null), Source(f));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadAll(stream));
    }

    [TestMethod]
    public void Open_LargeButWithinLimits_Decrypts()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Zeros;
        using var run = new Run(ResourceLimits.Server with { MaxCompressionRatio = 10_000 });
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        byte[] plain = ReadAll(decryptor.Open(Entry(f), Source(f)));

        Assert.HasCount((int)f.PlainSize, plain);
        Assert.IsTrue(plain.All(static b => b == 0));
    }

    // ---- what the decryptor does not read (FR-ODP-341, FR-ODP-347, FR-ODP-349) ----

    [TestMethod]
    public void Open_Aes128Gcm_IsUnsupported()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        OdfEncryptionData data = AesData(f) with { AlgorithmName = "http://www.w3.org/2009/xmlenc11#aes128-gcm", InitialisationVector = Bytes("AAECAwQFBgcICQoL") };
        var entry = new ManifestEntry("content.xml", "text/xml", Size: f.PlainSize, Encryption: data);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        var source = new WatchedStream(Raw(f.Ciphertext));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => decryptor.Open(entry, source));

        Assert.AreEqual("PS2336", exception.Code.Value);
        Assert.IsTrue(source.Closed);
    }

    [TestMethod]
    public void Open_DamagedEncryptionData_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        OdfEncryptionData data = AesData(f) with { InitialisationVector = Bytes("AAECAwQF") };
        var entry = new ManifestEntry("content.xml", "text/xml", Size: f.PlainSize, Encryption: data);
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        CorruptDocumentException exception = Assert.Throws<CorruptDocumentException>(() => decryptor.Open(entry, Source(f)));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }

    [TestMethod]
    public void Open_IterationCountBelowOne_IsCorrupt()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        foreach (int iterations in new[] { 0, -1 })
        {
            var entry = new ManifestEntry("content.xml", "text/xml", Size: f.PlainSize, Encryption: AesData(f) with { IterationCount = iterations });

            Assert.Throws<CorruptDocumentException>(() => decryptor.Open(entry, Source(f)));
        }
    }

    // ---- the cipher seam (FR-ODP-341, FR-ODP-345) ----

    // A length-preserving stand-in for Blowfish CFB whose mask depends on the key: the mask is 0x5A (what the reference script used) exactly when
    // the first byte of the key is the one that the script derived, so a wrong password decrypts to garbage.
    private static XorCipher CreateSeamCipher(ReadOnlySpan<byte> key)
    {
        return new XorCipher((byte)(key[0] ^ Raw(OdfEntryDecryptorFixtures.SeamKey)[0] ^ 0x5A));
    }

    private sealed class XorCipher : IOdfEntryCipher
    {
        private readonly byte _mask;

        public XorCipher(byte mask)
        {
            _mask = mask;
        }

        public int PaddingBlockBytes => 0;

        public void Decrypt(ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
        {
            for (int i = 0; i < ciphertext.Length; i++)
            {
                plaintext[i] = (byte)(ciphertext[i] ^ _mask);
            }
        }

        public void Dispose()
        {
        }
    }

    private static ManifestEntry BlowfishEntry()
    {
        var data = new OdfEncryptionData(
            "SHA1/1K",
            Bytes(OdfEntryDecryptorFixtures.SeamChecksum),
            "Blowfish CFB",
            Bytes(OdfEntryDecryptorFixtures.SeamIv),
            null,
            null,
            "PBKDF2",
            16,
            OdfEntryDecryptorFixtures.SeamIterations,
            Bytes(OdfEntryDecryptorFixtures.SeamSalt),
            HasKeyInfo: false);
        return new ManifestEntry("content.xml", "text/xml", Size: Encoding.UTF8.GetByteCount(Xml1), Encryption: data);
    }

    [TestMethod]
    public void Open_BlowfishEntry_GivesTheDerivedKeyAndTheVectorToTheFactory()
    {
        // The key is PBKDF2-HMAC-SHA1 of the SHA-1 start key (16 bytes, 1,024 iterations) as the reference script computed it; the cipher is a stand-in (XOR),
        // length-preserving as CFB is, behind the real derivation, the real checksum and the real inflater.
        using var run = new Run();
        byte[]? key = null;
        byte[]? iv = null;
        OdfEntryCipherFactory factory = (k, v) =>
        {
            key = k.ToArray();
            iv = v.ToArray();
            return CreateSeamCipher(k);
        };
        using OdfEntryDecryptor decryptor = run.Decryptor(OdfEntryDecryptorFixtures.SeamPassword, 64, factory);

        byte[] plain = ReadAll(decryptor.Open(BlowfishEntry(), new MemoryStream(Raw(OdfEntryDecryptorFixtures.SeamCiphertext), writable: false)));

        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), plain);
        CollectionAssert.AreEqual(Raw(OdfEntryDecryptorFixtures.SeamKey), key);
        CollectionAssert.AreEqual(Raw(OdfEntryDecryptorFixtures.SeamIv), iv);
        Assert.IsTrue(decryptor.IsPasswordConfirmed);
    }

    [TestMethod]
    public void Open_BlowfishEntryWithAWrongPassword_ThrowsInvalidPasswordException()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor("wrong", 64, static (k, _) => CreateSeamCipher(k));
        Stream stream = decryptor.Open(BlowfishEntry(), new MemoryStream(Raw(OdfEntryDecryptorFixtures.SeamCiphertext), writable: false));

        Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(stream));
    }

    [TestMethod]
    public void Open_BlowfishEntryWithoutAFactory_IsUnsupported()
    {
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(OdfEntryDecryptorFixtures.SeamPassword);
        var source = new WatchedStream(Raw(OdfEntryDecryptorFixtures.SeamCiphertext));

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => decryptor.Open(BlowfishEntry(), source));

        Assert.AreEqual("PS2336", exception.Code.Value);
        Assert.IsTrue(source.Closed);
    }

    [TestMethod]
    public void Open_TheFactoryTransformIsDisposedWithTheStream()
    {
        using var run = new Run();
        DisposeProbe? cipher = null;
        using OdfEntryDecryptor decryptor = run.Decryptor(OdfEntryDecryptorFixtures.SeamPassword, 64, (k, _) => cipher = new DisposeProbe(CreateSeamCipher(k)));

        ReadAll(decryptor.Open(BlowfishEntry(), new MemoryStream(Raw(OdfEntryDecryptorFixtures.SeamCiphertext), writable: false)));

        Assert.IsTrue(cipher!.Disposed);
    }

    private sealed class DisposeProbe : IOdfEntryCipher
    {
        private readonly XorCipher _inner;

        public DisposeProbe(XorCipher inner)
        {
            _inner = inner;
        }

        public bool Disposed { get; private set; }

        public int PaddingBlockBytes => 0;

        public void Decrypt(ReadOnlySpan<byte> ciphertext, Span<byte> plaintext)
        {
            _inner.Decrypt(ciphertext, plaintext);
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    // ---- arguments and lifetime ----

    [TestMethod]
    public void Constructor_RejectsNullsAndBadChunkSizes()
    {
        using var run = new Run();
        using var secret = SecretValue.FromChars("x");

        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfEntryDecryptor(null!, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new OdfEntryDecryptor(secret, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OdfEntryDecryptor(secret, run.Scope, null, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OdfEntryDecryptor(secret, run.Scope, null, 24));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new OdfEntryDecryptor(secret, run.Scope, null, -16));
    }

    [TestMethod]
    public void Open_NullArgumentsAndAnEntryThatIsNotEncrypted_Throw()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);

        Assert.ThrowsExactly<ArgumentNullException>(() => decryptor.Open(null!, Source(f)));
        Assert.ThrowsExactly<ArgumentNullException>(() => decryptor.Open(Entry(f), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => decryptor.CheckPassword(null!, Source(f)));
        Assert.ThrowsExactly<ArgumentNullException>(() => decryptor.CheckPassword(Entry(f), null!));
        var plain = new ManifestEntry("content.xml", "text/xml");
        Assert.ThrowsExactly<ArgumentException>(() => decryptor.Open(plain, Source(f)));
    }

    [TestMethod]
    public void Open_AfterDispose_Throws()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        decryptor.Dispose();
        decryptor.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => decryptor.Open(Entry(f), Source(f)));
    }

    [TestMethod]
    public void Open_ReadAfterDisposingTheStream_Throws()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor(f.Password);
        Stream stream = decryptor.Open(Entry(f), Source(f));
        stream.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => stream.ReadByte());
    }

    [TestMethod]
    public void Open_PasswordIsNotKeptInTheDiagnostics()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using OdfEntryDecryptor decryptor = run.Decryptor("secret-text-that-must-not-leak");
        Stream stream = decryptor.Open(Entry(f), Source(f));

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadAll(stream));

        Assert.DoesNotContain("secret-text-that-must-not-leak", exception.Message, StringComparison.Ordinal);
        Assert.IsFalse(run.Sink.Diagnostics.Any(static d => d.Message.Contains("secret-text", StringComparison.Ordinal)));
    }

    // ---- the verify seam of OdfEncryption.Unlock, on a package (FR-ODP-343) ----

    private static byte[] Package(EntryFixture first, EntryFixture? second = null)
    {
        string Encrypted(EntryFixture f, string path)
        {
            bool sha256 = f.StartKeyHash == "sha256";
            return "<manifest:file-entry manifest:full-path=\"" + path + "\" manifest:media-type=\"text/xml\" manifest:size=\"" + f.PlainSize + "\">"
                + "<manifest:encryption-data manifest:checksum-type=\"" + f.ChecksumType + "\" manifest:checksum=\"" + f.Checksum + "\">"
                + "<manifest:algorithm manifest:algorithm-name=\"" + Aes256CbcName + "\" manifest:initialisation-vector=\"" + f.Iv + "\"/>"
                + "<manifest:start-key-generation manifest:start-key-generation-name=\"" + (sha256 ? Sha256Name : Sha1Name) + "\" manifest:key-size=\"" + (sha256 ? 32 : 20) + "\"/>"
                + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"32\" manifest:iteration-count=\"" + f.Iterations + "\" manifest:salt=\"" + f.Salt + "\"/>"
                + "</manifest:encryption-data></manifest:file-entry>\n";
        }

        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" manifest:version=\"1.3\">\n"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>\n"
            + Encrypted(first, "content.xml")
            + (second is null ? string.Empty : Encrypted(second, "styles.xml"))
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(Presentation));
        builder.Add("META-INF/manifest.xml", Encoding.UTF8.GetBytes(manifest));
        builder.Add("content.xml", Raw(first.Ciphertext));
        if (second is not null)
        {
            builder.Add("styles.xml", Raw(second.Ciphertext));
        }

        return builder.Build();
    }

    [TestMethod]
    public void Unlock_WithTheVerifier_AcceptsTheRightPasswordAndTheEntryDecrypts()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using var stream = new MemoryStream(Package(f), writable: false);
        using var package = OdfPackage.Open(stream, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenStored(package, entry), run.Scope);
        var options = new LoadOptions { Password = run.Secret(f.Password) };

        using SecretValue? accepted = OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, verify);

        Assert.IsNotNull(accepted);
        using var decryptor = new OdfEntryDecryptor(accepted, run.Scope);
        Assert.IsTrue(manifest.TryGetEntry("content.xml", out ManifestEntry? entry));
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Xml1), ReadAll(decryptor.Open(entry, OpenStored(package, entry))));
    }

    [TestMethod]
    public void Unlock_WithTheVerifier_RejectsAWrongPasswordWithInvalidPasswordException()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha256Start;
        using var run = new Run();
        using var stream = new MemoryStream(Package(f), writable: false);
        using var package = OdfPackage.Open(stream, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenStored(package, entry), run.Scope);
        var options = new LoadOptions { Password = run.Secret("not it"), MaxPasswordAttempts = 1 };

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, verify));

        Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
    }

    [TestMethod]
    public void Unlock_WithTheVerifier_RetriesThroughTheProviderUntilTheRightPassword()
    {
        EntryFixture f = OdfEntryDecryptorFixtures.Sha1Start;
        using var run = new Run();
        using var stream = new MemoryStream(Package(f), writable: false);
        using var package = OdfPackage.Open(stream, run.Scope);
        OdfManifest manifest = package.GetManifest();
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenStored(package, entry), run.Scope);
        var asked = new List<int>();
        var options = new LoadOptions
        {
            Password = run.Secret("first guess"),
            PasswordProvider = request =>
            {
                asked.Add(request.Attempt);
                return SecretValue.FromChars(request.Attempt == 2 ? "second guess" : f.Password);
            },
        };

        using SecretValue? accepted = OdfEncryption.Unlock(manifest, DocumentFormat.Odp, options, run.Scope, verify);

        Assert.IsNotNull(accepted);
        CollectionAssert.AreEqual(s_secondAndThirdAttempt, asked);
    }

    [TestMethod]
    public void Verifier_UsesTheFirstEntryThatHasAChecksum()
    {
        // content.xml (Sha256Start) comes first in the manifest: the password of the second entry (Large, a different password) is wrong for it.
        EntryFixture first = OdfEntryDecryptorFixtures.Sha256Start;
        EntryFixture second = OdfEntryDecryptorFixtures.Large;
        using var run = new Run();
        using var stream = new MemoryStream(Package(first, second), writable: false);
        using var package = OdfPackage.Open(stream, run.Scope);
        OdfManifest manifest = package.GetManifest();
        ManifestEntry? chosen = OdfEntryDecryptor.FindVerifiableEntry(manifest);
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, entry => OpenStored(package, entry), run.Scope);

        Assert.AreEqual("content.xml", chosen?.FullPath);
        Assert.IsTrue(verify(run.Secret(first.Password)));
        Assert.IsFalse(verify(run.Secret(second.Password)));
    }

    [TestMethod]
    public void Verifier_PackageWithoutAChecksum_AcceptsAnything()
    {
        using var run = new Run();
        var manifest = new OdfManifest(
            "1.3",
            isReconstructed: false,
            [new ManifestEntry("content.xml", "text/xml", Encryption: AesData(OdfEntryDecryptorFixtures.NoChecksum))],
            []);
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, static _ => throw new InvalidOperationException("not opened"), run.Scope);

        Assert.IsNull(OdfEntryDecryptor.FindVerifiableEntry(manifest));
        Assert.IsTrue(verify(run.Secret("anything")));
    }

    [TestMethod]
    public void Verifier_NullArguments_Throw()
    {
        using var run = new Run();

        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEntryDecryptor.CreatePasswordVerifier(null!, static _ => Stream.Null, run.Scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => OdfEntryDecryptor.FindVerifiableEntry(null!));
    }

    private static Stream OpenStored(OdfPackage package, ManifestEntry entry)
    {
        Assert.IsTrue(package.TryGetEntry(entry.FullPath, out ZipPackageEntry? zipEntry));
        return package.Zip.OpenEntry(zipEntry);
    }
}
