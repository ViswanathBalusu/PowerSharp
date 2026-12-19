// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Interop;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests against the encrypted PPT files that PowerPoint wrote (T32.02.06, FR-SEC-070, FR-SEC-071, FR-SEC-072, FR-SEC-077, FR-SEC-078): the files of
/// <c>corpus/security/ppt-rc4</c> open with their recorded passwords, fail with another one, and load to the slides and notes of their unencrypted twin
/// (<c>plain-twin.ppt</c>, the same deck saved without a password by the same PowerPoint); the session that PowerPoint wrote is read field by field; and the
/// PPT that PowerSharp's own writers produce from the twin has the same session header and loads to the same model.
/// </summary>
/// <remarks>
/// <para>
/// PowerPoint 16.0 build 20625 (Office Home &amp; Business 2019 retail) writes RC4 CryptoAPI with a 128-bit key and plaintext document properties
/// (<c>fDocProps</c> set, no <c>EncryptedSummary</c> stream) whatever <c>SetPasswordEncryptionOptions</c> is given: the AES provider names are refused
/// and the RC4 options have no effect. So the corpus has no 40-bit to 112-bit file, no file with encrypted properties and no PowerPoint 2003 file; the
/// manifest lists them under <c>notProduced</c>, and <see cref="Manifest_StatesWhatCouldNotBeProduced"/> keeps that honest. The other key sizes and the
/// encrypted properties are covered with PowerSharp's own output in <c>PptPersistEncryptorTests</c> and <c>EncryptedSummaryStreamTests</c>.
/// </para>
/// <para>
/// The values expected here are facts of the fixtures (the parameters in the manifest, the structure that [MS-PPT] 2.3.1 and [MS-OFFCRYPTO] 2.3.5.1 define)
/// and the twin's own model, not output of the code under test.
/// </para>
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-070")]
[Requirement("FR-SEC-071")]
[Requirement("FR-SEC-072")]
[Requirement("FR-SEC-077")]
[Requirement("FR-SEC-078")]
public sealed class PptRc4FixtureTests
{
    private const string FixtureFolder = "ppt-rc4";
    private const string TwinFile = "plain-twin.ppt";

    public sealed record Fixture(string File, string CorpusId, string Sha256, long Size, string? Password, int KeyBits)
    {
        public byte[] Bytes => EncryptionCorpus.Read(EncryptionCorpus.Rc4Query, CorpusId, Sha256);

        public override string ToString()
        {
            return File;
        }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
            Blobs.Dispose();
        }
    }

    /// <summary>What a PPT loads to, as far as the persist objects, the slide lists and the pictures go.</summary>
    private sealed record Model(string[] Slides, string[] Notes, int MasterCount, int ObjectCount, string[] Kinds, byte[]? Pictures, string[] Codes);

    public static IEnumerable<object[]> EncryptedFixtures => Load().Where(static f => f.Password is not null).Select(static f => new object[] { f });

    // ------------------------------------------------------------------ helpers

    private static string RepositoryRoot()
    {
        return PowerPointInterop.RepositoryRoot();
    }

    private static string ManifestPath()
    {
        return Path.Combine(RepositoryRoot(), "corpus", "security", FixtureFolder, "manifest.json");
    }

    private static JsonDocument ReadManifest()
    {
        return JsonDocument.Parse(File.ReadAllBytes(ManifestPath()));
    }

    private static List<Fixture> Load()
    {
        using JsonDocument manifest = ReadManifest();
        var fixtures = new List<Fixture>();
        foreach (JsonElement file in manifest.RootElement.GetProperty("files").EnumerateArray())
        {
            JsonElement encryption = file.GetProperty("encryption");
            fixtures.Add(new Fixture(
                file.GetProperty("file").GetString()!,
                file.GetProperty("corpusId").GetString()!,
                file.GetProperty("sha256").GetString()!,
                file.GetProperty("size").GetInt64(),
                file.GetProperty("password").ValueKind == JsonValueKind.Null ? null : file.GetProperty("password").GetString(),
                encryption.TryGetProperty("keyBits", out JsonElement bits) ? bits.GetInt32() : 0));
        }

        return fixtures;
    }

    /// <summary>Gets the fixtures of the manifest, for the interop job.</summary>
    /// <returns>The fixtures, in the order of the manifest.</returns>
    internal static IReadOnlyList<Fixture> Manifested()
    {
        return Load();
    }

    private static byte[] Twin()
    {
        return Load().Single(static f => f.File == TwinFile).Bytes;
    }

    private static Model ReadModel(Run run, byte[] file, string? password, bool withPictures = true)
    {
        using var input = new MemoryStream(file, writable: false);
        using SecretValue? secret = password is null ? null : SecretValue.FromChars(password.AsSpan());
        var options = new LoadOptions { Password = secret };
        using var decryptor = new PptPersistDecryptor(options, run.Scope);
        var reader = PptReader.Open(input, "deck.ppt", new PptLoadOptions(), run.Scope, decryptor);
        PersistObjectStore store = reader.Store;
        Assert.IsTrue(SlideListReader.TryRead(store, run.Scope.Diagnostics, out SlideLists? lists));

        var kinds = new List<string>();
        uint[] ids = [.. reader.Directory.PersistIds];
        Array.Sort(ids);
        foreach (uint id in ids)
        {
            PersistLookupStatus status = store.TryClassify(id, out PersistObjectRecordKind kind);
            kinds.Add(status == PersistLookupStatus.Found ? kind.ToString() : status.ToString());
        }

        byte[]? pictures = null;
        if (withPictures && reader.Streams.Pictures is not null)
        {
            using Stream stream = reader.Streams.Pictures.OpenRead();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            pictures = store.IsEncrypted ? decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(copy.ToArray())) : copy.ToArray();
        }

        return new Model(
            [.. lists!.Slides.Select(static s => $"{s.Index}:{s.PersistIdRef}:{s.SlideId}:{s.MasterIdRef}:{s.NotesIdRef}:{s.TextCount}")],
            [.. lists.Notes.Select(static n => $"{n.PersistIdRef}:{n.SlideIdRef}")],
            lists.Masters.Count,
            ids.Length,
            [.. kinds],
            pictures,
            run.Codes);
    }

    // The CryptSession10Container of an encrypted file: the persist object that the user edit names, which is stored in plaintext.
    private static CryptSessionInfo ReadSession(Run run, byte[] file)
    {
        using var input = new MemoryStream(file, writable: false);
        var reader = PptReader.Open(input, "deck.ppt", new PptLoadOptions(), run.Scope);
        uint? sessionId = reader.Directory.CurrentEdit.EncryptSessionPersistIdRef;
        Assert.IsNotNull(sessionId, "The user edit names the encryption session.");
        Assert.IsTrue(reader.Directory.TryGetOffset(sessionId.Value, out long offset));
        ReadOnlySpan<byte> document = reader.Document.Span;
        Assert.AreEqual((ushort)0x2F14, BinaryPrimitives.ReadUInt16LittleEndian(document[((int)offset + 2)..]), "recType CryptSession10Container");
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(document[((int)offset + 4)..]);
        return CryptSessionReader.Read(document.Slice((int)offset + 8, length), run.Scope.Diagnostics);
    }

    private static string Latin1(byte[] bytes)
    {
        return Encoding.Latin1.GetString(bytes);
    }

    private static byte[] ReadStream(CompoundFile file, string name)
    {
        using Stream stream = file.Root.GetStream(name)!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    // ------------------------------------------------------------------ the manifest

    [TestMethod]
    public void Manifest_RecordsEveryFixtureWithItsHashSizePasswordAndProvenance()
    {
        using JsonDocument manifest = ReadManifest();
        JsonElement root = manifest.RootElement;
        Assert.AreEqual("PowerSharp team", root.GetProperty("author").GetString());
        Assert.AreEqual("MIT", root.GetProperty("license").GetString());
        JsonElement producer = root.GetProperty("producer");
        Assert.AreEqual("Microsoft PowerPoint", producer.GetProperty("application").GetString());
        Assert.AreEqual("16.0", producer.GetProperty("version").GetString());
        Assert.AreEqual("20625", producer.GetProperty("build").GetString());
        Assert.Contains("Home & Business 2019", producer.GetProperty("edition").GetString()!);
        Assert.IsFalse(string.IsNullOrWhiteSpace(root.GetProperty("purpose").GetString()));

        string folder = Path.GetDirectoryName(ManifestPath())!;
        Assert.AreEqual(0, Directory.GetFiles(folder).Count(static f => !f.EndsWith("manifest.json", StringComparison.Ordinal)), "Only the manifest is in git (FR-TST-040): the PowerPoint files are in the corpus store.");
        List<Fixture> fixtures = Load();
        Assert.IsGreaterThanOrEqualTo(2, fixtures.Count(static f => f.Password is not null));
        foreach (Fixture fixture in fixtures)
        {
            Assert.AreEqual("team-authored/" + Path.GetFileNameWithoutExtension(fixture.File), fixture.CorpusId);
            Assert.AreEqual(64, fixture.Sha256.Length, fixture.File);
        }

        foreach (JsonElement file in root.GetProperty("files").EnumerateArray())
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(file.GetProperty("purpose").GetString()), file.GetProperty("file").GetString());
        }
    }

    [TestMethod]
    public void Manifest_AgreesWithTheCorpusEntriesAndTheirContent()
    {
        foreach (Fixture fixture in Load())
        {
            Assert.AreEqual(fixture.Size, EncryptionCorpus.Require(EncryptionCorpus.Rc4Query, fixture.CorpusId, fixture.Sha256).Size, fixture.File);
            byte[] bytes = fixture.Bytes;
            Assert.AreEqual(fixture.Size, bytes.Length, fixture.File);
            Assert.AreEqual(fixture.Sha256, Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes)), fixture.File);
        }
    }

    [TestMethod]
    public void Manifest_StatesWhatCouldNotBeProduced()
    {
        using JsonDocument manifest = ReadManifest();
        string text = manifest.RootElement.GetProperty("notProduced").GetRawText();

        Assert.Contains("40-bit", text);
        Assert.Contains("EncryptedSummary", text);
        Assert.Contains("2003", text);
        Assert.IsTrue(Load().Where(static f => f.Password is not null).All(static f => f.KeyBits == 128), "Remove the notProduced entry for every key size that a fixture covers.");
    }

    // ------------------------------------------------------------------ the session that PowerPoint wrote

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Session_IsTheRc4CryptoApiHeaderOfPowerPoint(Fixture fixture)
    {
        using var run = new Run();

        CryptSessionInfo session = ReadSession(run, fixture.Bytes);

        // The version is 4.2 in PowerPoint's files; PowerSharp writes 3.2 (both are allowed by FR-SEC-070, see the transcoded test below).
        Assert.AreEqual(new EncryptionVersion(4, 2, 0xC), session.Version);
        Assert.AreEqual(0xCU, session.HeaderFlags, "fCryptoAPI and fDocProps (the properties are not encrypted).");
        Assert.AreEqual(0x6801U, session.AlgorithmId, "CALG_RC4");
        Assert.AreEqual(0x8004U, session.HashAlgorithmId, "CALG_SHA1");
        Assert.AreEqual(128, session.KeyBits);
        Assert.AreEqual(1U, session.ProviderType, "PROV_RSA_FULL");
        Assert.AreEqual("Microsoft Enhanced Cryptographic Provider v1.0", session.CspName);
        Assert.AreEqual(16, session.Salt.Length);
        Assert.AreEqual(16, session.EncryptedVerifier.Length);
        Assert.AreEqual(20, session.VerifierHashSize);
        Assert.AreEqual(20, session.EncryptedVerifierHash.Length);
        CollectionAssert.AreEqual(Array.Empty<string>(), run.Codes.Where(static c => c != "PS2206").ToArray());
    }

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void CurrentUser_HasTheEncryptedHeaderTokenAndNoUserName(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);

        byte[] currentUser = ReadStream(file, "Current User");

        Assert.AreEqual(0xF3D1C4DFU, BinaryPrimitives.ReadUInt32LittleEndian(currentUser.AsSpan(12)), "headerToken of an encrypted presentation");
        Assert.AreEqual((ushort)0, BinaryPrimitives.ReadUInt16LittleEndian(currentUser.AsSpan(20)), "lenUserName: PowerPoint wrote no name after RemovePersonalInformation.");
        Assert.AreEqual(8U, BinaryPrimitives.ReadUInt32LittleEndian(currentUser.AsSpan(28)), "relVersion (2.3.1 of [MS-PPT]: 8)");
        Assert.AreEqual(0, currentUser.Skip(32).Count(static b => b != 0), "Nothing but padding after the fixed part: PowerPoint pads the stream to 4,096 bytes.");
        Assert.AreEqual(0xE391C05FU, BinaryPrimitives.ReadUInt32LittleEndian(ReadCurrentUser(run, Twin()).AsSpan(12)), "The twin has the plain token.");
    }

    private static byte[] ReadCurrentUser(Run run, byte[] file)
    {
        using var input = new MemoryStream(file, writable: false);
        using var compound = CompoundFile.Open(input, run.Scope);
        return ReadStream(compound, "Current User");
    }

    // ------------------------------------------------------------------ the password

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Fixture_IsEncryptedAndOpensWithItsPasswordOnly(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);

        SecurityInspection inspection = SecurityInspector.Inspect(input, run.Scope, fixture.File);
        input.Position = 0;

        Assert.IsTrue(inspection.IsEncrypted);
        Assert.IsTrue(inspection.PropertiesReadable, "The properties are in plaintext (fDocProps).");
        Assert.IsTrue(SecurityInspector.CheckPassword(input, run.Scope, fixture.File, fixture.Password!));
        input.Position = 0;
        Assert.IsFalse(SecurityInspector.CheckPassword(input, run.Scope, fixture.File, fixture.Password + "x"));
        input.Position = 0;
        Assert.IsFalse(SecurityInspector.CheckPassword(input, run.Scope, fixture.File, "x"));
        input.Position = 0;
        Assert.IsFalse(
            fixture.Password!.Any(char.IsUpper) && SecurityInspector.CheckPassword(input, run.Scope, fixture.File, fixture.Password!.ToLowerInvariant()),
            "The password is case sensitive.");
    }

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Load_WithAWrongPassword_FailsBeforeAnyObjectIsRead(Fixture fixture)
    {
        using var run = new Run();

        byte[] bytes = fixture.Bytes; // Read first: without the corpus file the test is inconclusive, which the assertion would turn into a failure.
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadModel(run, bytes, fixture.Password + "x"));
    }

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Load_WithoutAPassword_ReportsAnEncryptedDocument(Fixture fixture)
    {
        using var run = new Run();

        byte[] bytes = fixture.Bytes; // Read first: without the corpus file the test is inconclusive, which the assertion would turn into a failure.
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => ReadModel(run, bytes, password: null));
    }

    // ------------------------------------------------------------------ the model of the twin

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Load_DecryptsToTheModelOfTheUnencryptedTwin(Fixture fixture)
    {
        using var plainRun = new Run();
        Model twin = ReadModel(plainRun, Twin(), password: null);
        using var run = new Run();

        Model decrypted = ReadModel(run, fixture.Bytes, fixture.Password);

        Assert.AreEqual(2, twin.Slides.Length, "The deck has two slides.");
        Assert.AreEqual(1, twin.Notes.Length, "The second slide has notes.");
        CollectionAssert.AreEqual(twin.Slides, decrypted.Slides);
        CollectionAssert.AreEqual(twin.Notes, decrypted.Notes);
        Assert.AreEqual(twin.MasterCount, decrypted.MasterCount);
        Assert.AreEqual(twin.ObjectCount + 1, decrypted.ObjectCount, "The encrypted file has the encryption session as one more persist object.");
        CollectionAssert.AreEqual(twin.Kinds, decrypted.Kinds.Take(twin.Kinds.Length).ToArray(), "Every persist object of the twin is classified the same after decryption.");
        CollectionAssert.AreEqual(
            twin.Codes.Distinct().Order(StringComparer.Ordinal).ToArray(),
            decrypted.Codes.Where(static c => c != "PS3201").Distinct().Order(StringComparer.Ordinal).ToArray(),
            "The only added diagnostic is the weak-encryption notice PS3201.");
        Assert.Contains("PS3201", decrypted.Codes);
    }

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Load_DecryptsThePicturesOfTheTwin(Fixture fixture)
    {
        using var plainRun = new Run();
        Model twin = ReadModel(plainRun, Twin(), password: null);
        using var run = new Run();

        Model decrypted = ReadModel(run, fixture.Bytes, fixture.Password);

        Assert.IsNotNull(twin.Pictures);
        Assert.IsNotNull(decrypted.Pictures);
        Assert.AreEqual(twin.Pictures.Length, decrypted.Pictures.Length);
        CollectionAssert.AreEqual(twin.Pictures, decrypted.Pictures, "The picture is the one PowerPoint stored in the twin.");
        Assert.AreEqual("89504e470d0a1a0a", Convert.ToHexStringLower(FirstPngSignature(decrypted.Pictures)), "The blip holds a PNG.");
    }

    private static byte[] FirstPngSignature(byte[] pictures)
    {
        int at = pictures.AsSpan().IndexOf(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
        Assert.IsGreaterThanOrEqualTo(0, at, "A PNG signature is in the decrypted Pictures stream.");
        return pictures[at..(at + 8)];
    }

    // ------------------------------------------------------------------ plaintext properties and privacy

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void Properties_AreReadableWithoutThePasswordAndHoldNoPersonalInformation(Fixture fixture)
    {
        using var run = new Run();
        using var input = new MemoryStream(fixture.Bytes, writable: false);
        using var file = CompoundFile.Open(input, run.Scope);
        var properties = new DocumentProperties();

        PptPlaintextProperties read = EncryptedSummaryStream.ReadPlaintextProperties(file, properties, run.Scope.Diagnostics);

        Assert.IsTrue(read.Readable);
        Assert.AreEqual("PowerSharp encryption fixture", properties.Core.Title);
        Assert.AreEqual("Encryption test", properties.Core.Subject);
        Assert.AreEqual("powersharp, encryption", properties.Core.Keywords);
        Assert.IsTrue(properties.Core.Creator is null or "" or "PowerSharp team", "creator: " + properties.Core.Creator);
        Assert.IsTrue(properties.Core.LastModifiedBy is null or "" or "PowerSharp team", "lastModifiedBy: " + properties.Core.LastModifiedBy);
        Assert.IsTrue(string.IsNullOrEmpty(properties.Extended.Company), "company");
        Assert.IsTrue(string.IsNullOrEmpty(properties.Extended.Manager), "manager");
    }

    [TestMethod]
    public void Fixtures_HoldNoPathOfAUserProfile()
    {
        foreach (Fixture fixture in Load())
        {
            byte[] bytes = fixture.Bytes;
            Assert.IsLessThan(0, bytes.AsSpan().IndexOf(Encoding.ASCII.GetBytes("C:\\Users")), fixture.File + " (ANSI)");
            Assert.IsLessThan(0, bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes("C:\\Users")), fixture.File + " (UTF-16)");
            Assert.IsLessThan(0, Latin1(bytes).IndexOf("C:/Users", StringComparison.OrdinalIgnoreCase), fixture.File + " (slashes)");
        }
    }

    // ------------------------------------------------------------------ what PowerSharp writes from the twin

    private static byte[] Transcode(Run run, string password, int bits, ulong seed)
    {
        return PptFixtureTranscoder.Encrypt(Twin(), password, bits, seed, run.Scope, run.Blobs);
    }

    [TestMethod]
    [DynamicData(nameof(EncryptedFixtures))]
    public void PowerSharpEncryption_OfTheTwin_LoadsToTheModelOfTheTwinAndHasTheSessionOfPowerPoint(Fixture fixture)
    {
        using var twinRun = new Run();
        Model twin = ReadModel(twinRun, Twin(), password: null);
        using var run = new Run();
        byte[] ours = Transcode(run, fixture.Password!, 128, 5);

        using var loadRun = new Run();
        Model loaded = ReadModel(loadRun, ours, fixture.Password);

        CollectionAssert.AreEqual(twin.Slides, loaded.Slides);
        CollectionAssert.AreEqual(twin.Notes, loaded.Notes);
        CollectionAssert.AreEqual(twin.Kinds, loaded.Kinds.Take(twin.Kinds.Length).ToArray());
        CollectionAssert.AreEqual(twin.Pictures, loaded.Pictures);
        Assert.IsTrue(SecurityInspector.CheckPassword(new MemoryStream(ours), run.Scope, "ours.ppt", fixture.Password!));
        using var wrongRun = new Run();
        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadModel(wrongRun, ours, fixture.Password + "x"));

        // The header against PowerPoint's: every field the same but the version (3.2 against 4.2), and the random salt, verifier and hash.
        CryptSessionInfo theirs = ReadSession(run, fixture.Bytes);
        CryptSessionInfo mine = ReadSession(run, ours);
        Assert.AreEqual(new EncryptionVersion(3, 2, 0xC), mine.Version, "PowerSharp writes session version 3.2; PowerPoint 2019 writes 4.2.");
        Assert.AreEqual(theirs.HeaderFlags, mine.HeaderFlags);
        Assert.AreEqual(theirs.AlgorithmId, mine.AlgorithmId);
        Assert.AreEqual(theirs.HashAlgorithmId, mine.HashAlgorithmId);
        Assert.AreEqual(theirs.KeySize, mine.KeySize);
        Assert.AreEqual(theirs.ProviderType, mine.ProviderType);
        Assert.AreEqual(theirs.CspName, mine.CspName);
        Assert.AreEqual(theirs.Salt.Length, mine.Salt.Length);
        Assert.AreEqual(theirs.EncryptedVerifier.Length, mine.EncryptedVerifier.Length);
        Assert.AreEqual(theirs.VerifierHashSize, mine.VerifierHashSize);
        Assert.AreEqual(theirs.EncryptedVerifierHash.Length, mine.EncryptedVerifierHash.Length);
    }

    [TestMethod]
    public void PowerSharpEncryption_OfTheTwin_With40BitKeysLoadsToTheModelOfTheTwin()
    {
        using var twinRun = new Run();
        Model twin = ReadModel(twinRun, Twin(), password: null);
        using var run = new Run();
        byte[] ours = Transcode(run, "PowerSharp-Test-Rc4-40", 40, 6);

        using var loadRun = new Run();
        Model loaded = ReadModel(loadRun, ours, "PowerSharp-Test-Rc4-40");

        CollectionAssert.AreEqual(twin.Slides, loaded.Slides);
        CollectionAssert.AreEqual(twin.Pictures, loaded.Pictures);
        Assert.AreEqual(40, ReadSession(run, ours).KeyBits);
    }
}
