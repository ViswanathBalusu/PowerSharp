// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Odf.Crypto;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using Odp = PowerSharp.Formats.Odf;

namespace PowerSharp.Tests.Formats.Odf.Crypto;

/// <summary>
/// Tests of <see cref="BlowfishCfbDecryptor"/> (T23.14.02, FR-ODP-341, FR-ODP-342, FR-ODP-345): the CFB-64 vector that Eric Young published with Bruce
/// Schneier's description of Blowfish (https://www.schneier.com/wp-content/uploads/2015/12/vectors-2.txt), decryption across arbitrary chunk lengths and
/// in place, PS2335, and the decryption of a legacy entry (SHA-1 start key of the UTF-8 password, PBKDF2-HMAC-SHA1 key, CFB, inflate, checksum) through
/// <see cref="OdfEntryDecryptor"/> and <see cref="OdfEncryption.Unlock"/>.
/// </summary>
/// <remarks>
/// No corpus file from OpenOffice.org 3 or LibreOffice 3 is available, so the legacy entry is a fixture that an independent reference built: a Python
/// script with its own Blowfish (checked against all the vectors of the file above and against the Blowfish of the <c>cryptography</c> package, which
/// is OpenSSL's), its own CFB-64, <c>hashlib</c> for SHA-1 and PBKDF2, and <c>zlib</c> for raw DEFLATE. It does what those versions of the office suite
/// write: the start key is the SHA-1 hash of the UTF-8 password (start key 6ea47322...1fff, key fdb51dd6...d3a7 for the password and salt below), the key
/// is PBKDF2-HMAC-SHA1 with 1,024 iterations to 16 bytes, the entry is raw DEFLATE data (1,806 bytes, past the 1,024 bytes that the checksum covers)
/// encrypted with Blowfish CFB, and the manifest holds the SHA-1 checksum of the first 1,024 bytes of the compressed data. The password has characters
/// outside ASCII (UTF-8 lengths 2 and 3), so a wrong text encoding of the password fails the checksum.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-341")]
[Requirement("FR-ODP-345")]
public sealed class BlowfishCfbDecryptorTests
{
    private const string Password = "p\u00e4ssw\u00f6rd\u20ac1";
    private const string SaltBase64 = "oKGio6SlpqeoqaqrrK2urw==";
    private const string IvBase64 = "Dx4tPEtaaXg=";
    private const string ChecksumBase64 = "f+gpkSrMY4hNYPV1D+OetrOfbUY=";
    private const string PlainSha256Hex = "5f0aacf583e466c5a755f0c18809824a63ce12facdeef226de90d380e5708110";
    private const int PlainSize = 2923;
    private const int Iterations = 1024;
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string ManifestNs = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0";

    // The first characters of the entry before it was compressed.
    private const string PlainStart = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content><office:body><office:presentation>";

    private const string CipherBase64 =
        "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" +
        "rci/FkNS";

    // The CFB-64 vector of vectors-2.txt: key, IV, the 29 bytes of "7654321 Now is the time for " and its terminating zero, and the cipher text.
    private const string VectorKey = "0123456789ABCDEFF0E1D2C3B4A59687";
    private const string VectorIv = "FEDCBA9876543210";
    private const string VectorClear = "37363534333231204E6F77206973207468652074696D6520666F722000";
    private const string VectorCipher = "E73214A2822139CAF26ECF6D2EB9E76E3DA3DE04D1517200519D57A6C3";

    private static readonly string[] s_legacyInfoCodes = ["PS2335"];

    // ---- cipher feedback with the published vector ----

    [TestMethod]
    public void Decrypt_PublishedCfb64Vector_ProducesTheClearText()
    {
        using var decryptor = new BlowfishCfbDecryptor(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv));
        byte[] output = new byte[29];

        decryptor.Decrypt(Convert.FromHexString(VectorCipher), output);

        Assert.AreEqual(VectorClear, Convert.ToHexString(output));
        Assert.AreEqual(0, decryptor.PaddingBlockBytes, "Cipher feedback keeps the length of the data.");
    }

    [TestMethod]
    public void Decrypt_PublishedVectorInEveryTwoPartSplit_ContinuesTheFeedback()
    {
        byte[] cipher = Convert.FromHexString(VectorCipher);
        for (int split = 0; split <= cipher.Length; split++)
        {
            using var decryptor = new BlowfishCfbDecryptor(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv));
            byte[] output = new byte[cipher.Length];
            decryptor.Decrypt(cipher.AsSpan(0, split), output.AsSpan(0, split));
            decryptor.Decrypt(cipher.AsSpan(split), output.AsSpan(split));
            Assert.AreEqual(VectorClear, Convert.ToHexString(output), "split at " + split);
        }
    }

    [TestMethod]
    public void Decrypt_PublishedVectorOneByteAtATimeAndInPlace_ProducesTheClearText()
    {
        byte[] cipher = Convert.FromHexString(VectorCipher);
        using var bytewise = new BlowfishCfbDecryptor(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv));
        byte[] output = new byte[cipher.Length];
        for (int i = 0; i < cipher.Length; i++)
        {
            bytewise.Decrypt(cipher.AsSpan(i, 1), output.AsSpan(i, 1));
        }

        Assert.AreEqual(VectorClear, Convert.ToHexString(output));

        using var inPlace = new BlowfishCfbDecryptor(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv));
        byte[] buffer = [.. cipher];
        inPlace.Decrypt(buffer, buffer);
        Assert.AreEqual(VectorClear, Convert.ToHexString(buffer));
    }

    [TestMethod]
    public void Decrypt_EmptyCallsAndALongerDestination_ChangeNothingElse()
    {
        using var decryptor = new BlowfishCfbDecryptor(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv));
        decryptor.Decrypt([], []);
        byte[] output = new byte[40];
        Array.Fill(output, (byte)0xEE);

        decryptor.Decrypt(Convert.FromHexString(VectorCipher), output);

        Assert.AreEqual(VectorClear, Convert.ToHexString(output.AsSpan(0, 29)));
        Assert.IsTrue(output.AsSpan(29).ToArray().All(static b => b == 0xEE), "Bytes past the ciphertext are not touched.");
    }

    [TestMethod]
    public void Decrypt_BadArguments_Throw()
    {
        using var decryptor = new BlowfishCfbDecryptor(new byte[16], new byte[8]);
        Assert.ThrowsExactly<ArgumentException>(() => decryptor.Decrypt(new byte[8], new byte[7]));
        byte[] buffer = new byte[16];
        Assert.ThrowsExactly<ArgumentException>(() => decryptor.Decrypt(buffer.AsSpan(0, 8), buffer.AsSpan(1, 8)), "Partly overlapping spans are refused.");
        Assert.ThrowsExactly<ArgumentException>(() => new BlowfishCfbDecryptor(new byte[16], new byte[16]));
        Assert.ThrowsExactly<ArgumentException>(() => new BlowfishCfbDecryptor(new byte[16], new byte[7]));
        Assert.ThrowsExactly<ArgumentException>(() => new BlowfishCfbDecryptor([], new byte[8]));
    }

    [TestMethod]
    public void Decrypt_AfterDispose_Throws()
    {
        var decryptor = new BlowfishCfbDecryptor(new byte[16], new byte[8]);
        decryptor.Dispose();
        decryptor.Dispose();

        Assert.ThrowsExactly<ObjectDisposedException>(() => decryptor.Decrypt(new byte[8], new byte[8]));
    }

    // ---- PS2335 ----

    [TestMethod]
    public void CreateFactory_ReportsTheLegacyBlowfishReadOncePerOperationAndCreatesTheTransform()
    {
        using var run = new Run();
        OdfEntryCipherFactory factory = BlowfishCfbDecryptor.CreateFactory(run.Scope);
        byte[] output = new byte[29];

        using (IOdfEntryCipher first = factory(Convert.FromHexString(VectorKey), Convert.FromHexString(VectorIv)))
        {
            first.Decrypt(Convert.FromHexString(VectorCipher), output);
        }

        using (IOdfEntryCipher second = factory(new byte[16], new byte[8]))
        {
            Assert.IsInstanceOfType<BlowfishCfbDecryptor>(second);
        }

        Assert.AreEqual(VectorClear, Convert.ToHexString(output));
        CollectionAssert.AreEqual(s_legacyInfoCodes, run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);
        Assert.ThrowsExactly<ArgumentNullException>(() => BlowfishCfbDecryptor.CreateFactory(null!));
    }

    // ---- a legacy entry (FR-ODP-341, FR-ODP-342) ----

    [TestMethod]
    public void Open_LegacyEntryWithTheRightPassword_DecryptsInflatesAndMatchesTheChecksum()
    {
        using var run = new Run();
        byte[] package = LegacyPackage();
        ManifestEntry entry = LegacyEntry(run, package);
        using var password = SecretValue.FromChars(Password);
        using var decryptor = new OdfEntryDecryptor(password, run.Scope, BlowfishCfbDecryptor.CreateFactory(run.Scope));

        using Stream plain = decryptor.Open(entry, RawEntry(package));
        using var collected = new MemoryStream();
        plain.CopyTo(collected);

        byte[] bytes = collected.ToArray();
        Assert.AreEqual(PlainSize, bytes.Length);
        Assert.AreEqual(PlainSha256Hex, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        Assert.AreEqual(PlainStart, Encoding.UTF8.GetString(bytes, 0, PlainStart.Length));
        Assert.IsTrue(decryptor.IsPasswordConfirmed, "The SHA1/1K checksum over the first 1,024 bytes of the compressed data matched.");
        CollectionAssert.AreEqual(s_legacyInfoCodes, run.Codes);
    }

    [TestMethod]
    public void Open_LegacyEntryWithAWrongPassword_ThrowsInvalidPasswordException()
    {
        using var run = new Run();
        byte[] package = LegacyPackage();
        ManifestEntry entry = LegacyEntry(run, package);
        using var password = SecretValue.FromChars("p\u00e4ssw\u00f6rd\u20ac2");
        using var decryptor = new OdfEntryDecryptor(password, run.Scope, BlowfishCfbDecryptor.CreateFactory(run.Scope));

        using Stream plain = decryptor.Open(entry, RawEntry(package));

        Assert.ThrowsExactly<InvalidPasswordException>(() => plain.ReadByte());
        Assert.IsFalse(decryptor.IsPasswordConfirmed);
    }

    [TestMethod]
    public void Open_LegacyEntryWithThePasswordInAnotherEncoding_FailsTheChecksum()
    {
        using var run = new Run();
        byte[] package = LegacyPackage();
        ManifestEntry entry = LegacyEntry(run, package);

        // The right characters decrypt; the same password with a precomposed letter replaced by its decomposed form has other UTF-8 bytes (no normalization).
        using var decomposed = SecretValue.FromChars("pa\u0308ssw\u00f6rd\u20ac1");
        using var decryptor = new OdfEntryDecryptor(decomposed, run.Scope, BlowfishCfbDecryptor.CreateFactory(run.Scope));
        Assert.IsFalse(decryptor.CheckPassword(entry, RawEntry(package)));

        using var exact = SecretValue.FromChars(Password);
        using var right = new OdfEntryDecryptor(exact, run.Scope, BlowfishCfbDecryptor.CreateFactory(run.Scope));
        Assert.IsTrue(right.CheckPassword(entry, RawEntry(package)));
    }

    [TestMethod]
    public void Unlock_LegacyPackage_AcceptsTheRightPasswordAndRejectsTheWrongOne()
    {
        using var run = new Run();
        byte[] package = LegacyPackage();
        OdfManifest manifest = Manifest(run, package);
        Func<SecretValue, bool> verify = OdfEntryDecryptor.CreatePasswordVerifier(manifest, _ => RawEntry(package), run.Scope, BlowfishCfbDecryptor.CreateFactory(run.Scope));

        using var right = SecretValue.FromChars(Password);
        using SecretValue? accepted = OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions { Password = right }, run.Scope, verify);
        Assert.IsNotNull(accepted);

        using var wrong = SecretValue.FromChars("not the password");
        Assert.ThrowsExactly<InvalidPasswordException>(
            () => OdfEncryption.Unlock(manifest, DocumentFormat.Odp, new LoadOptions { Password = wrong, MaxPasswordAttempts = 1 }, run.Scope, verify));
        Assert.AreEqual(1, run.Codes.Count(static c => c == "PS2335"), "Two passwords were tried, the legacy read is reported once.");
    }

    // ---- helpers ----

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // The package that OpenOffice.org 3 writes for an encrypted presentation, reduced to the entries that matter: mimetype, the manifest with the
    // encryption data of content.xml, and content.xml itself, holding the cipher text of the reference script.
    private static byte[] LegacyPackage()
    {
        string manifest = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n"
            + "<manifest:manifest xmlns:manifest=\"" + ManifestNs + "\" manifest:version=\"1.2\">\n"
            + "<manifest:file-entry manifest:full-path=\"/\" manifest:media-type=\"" + Presentation + "\"/>\n"
            + "<manifest:file-entry manifest:full-path=\"content.xml\" manifest:media-type=\"text/xml\" manifest:size=\"" + PlainSize + "\">"
            + "<manifest:encryption-data manifest:checksum-type=\"SHA1/1K\" manifest:checksum=\"" + ChecksumBase64 + "\">"
            + "<manifest:algorithm manifest:algorithm-name=\"Blowfish CFB\" manifest:initialisation-vector=\"" + IvBase64 + "\"/>"
            + "<manifest:key-derivation manifest:key-derivation-name=\"PBKDF2\" manifest:key-size=\"16\" manifest:iteration-count=\"" + Iterations + "\" manifest:salt=\"" + SaltBase64 + "\"/>"
            + "</manifest:encryption-data></manifest:file-entry>\n"
            + "</manifest:manifest>";
        var builder = new ZipBuilder();
        builder.Add("mimetype", Encoding.ASCII.GetBytes(Presentation));
        builder.Add("META-INF/manifest.xml", Encoding.ASCII.GetBytes(manifest));
        builder.Add("content.xml", Convert.FromBase64String(CipherBase64));
        return builder.Build();
    }

    private static OdfManifest Manifest(Run run, byte[] package)
    {
        using var stream = new MemoryStream(package, writable: false);
        using var opened = Odp.OdfPackage.Open(stream, run.Scope);
        return opened.GetManifest();
    }

    private static ManifestEntry LegacyEntry(Run run, byte[] package)
    {
        return Manifest(run, package).Entries.Single(static e => e.FullPath == "content.xml");
    }

    // The stored bytes of content.xml: the cipher text, which the decryptor takes ownership of.
    private static MemoryStream RawEntry(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package, writable: false), ZipArchiveMode.Read);
        using Stream entry = archive.GetEntry("content.xml")!.Open();
        var copy = new MemoryStream();
        entry.CopyTo(copy);
        copy.Position = 0;
        return copy;
    }
}
