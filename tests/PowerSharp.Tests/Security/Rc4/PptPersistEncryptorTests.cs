// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests of <see cref="PptPersistEncryptor"/> (T32.02.04, FR-SEC-077, FR-SEC-079): the <c>CryptSession10Container</c> body, the in-place encryption of persist
/// objects with the key of their persist identifier and of the <c>Pictures</c> stream field by field, the plaintext of the directory and the user edit, the
/// encrypted header token, PS3201 and the refusal of <c>RequireStrongEncryption</c>. The session bodies, two encrypted persist objects and the encrypted
/// <c>Pictures</c> stream are literals computed by an independent Python program (hashlib and its own RC4, which reproduces RFC 6229 and the vectors of the decryptor
/// tests) from the salt 00..0f and the verifier 10..1f that the test random source gives; every other check is a round trip through the decryptor of T32.02.03 or
/// is compared with the written-out reference cipher of this file. No PowerPoint-written encrypted file is in the repository (T32.02.06 adds fixtures), so the
/// <c>Pictures</c> layout is verified against the reference implementation and not against Office.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-077")]
[Requirement("FR-SEC-079")]
public sealed class PptPersistEncryptorTests
{
    private const string Password = "p\u00e4ssw\u00f6rd\u20ac";
    private const ushort SlideListType = 0x0FF0;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort UserEditType = 0x0FF5;
    private const ushort CryptSessionType = 0x2F14;
    private const uint EncryptedHeaderToken = 0xF3D1C4DF;
    private const uint NoMaster = 0x80000000;
    private const string MasterName = "master of the deck";

    private static readonly string[] s_ps3201 = ["PS3201"];

    private const string Session40 = "03000200040000007600000004000000000000000168000004800000280000000100000000000000000000004d006900630072006f0073006f0066007400200042006100730065002000430072007900700074006f0067007200610070006800690063002000500072006f00760069006400650072002000760031002e003000000010000000000102030405060708090a0b0c0d0e0fb7aa1d4acfb75fb7047c722075efa85d14000000f08d58884c5580e7be7377999f0084f47662b951";
    private const string Session128 = "03000200040000007e00000004000000000000000168000004800000800000000100000000000000000000004d006900630072006f0073006f0066007400200045006e00680061006e006300650064002000430072007900700074006f0067007200610070006800690063002000500072006f00760069006400650072002000760031002e003000000010000000000102030405060708090a0b0c0d0e0f924488e0e5b31123d6e294e4fc0441e51400000059b7cd9887337aa4f537219c67a2576a136ad825";
    private const string Session128PlainProperties = "030002000c0000007e0000000c000000000000000168000004800000800000000100000000000000000000004d006900630072006f0073006f0066007400200045006e00680061006e006300650064002000430072007900700074006f0067007200610070006800690063002000500072006f00760069006400650072002000760031002e003000000010000000000102030405060708090a0b0c0d0e0f924488e0e5b31123d6e294e4fc0441e51400000059b7cd9887337aa4f537219c67a2576a136ad825";
    private const string Session56 = "03000200040000007e00000004000000000000000168000004800000380000000100000000000000000000004d006900630072006f0073006f0066007400200045006e00680061006e006300650064002000430072007900700074006f0067007200610070006800690063002000500072006f00760069006400650072002000760031002e003000000010000000000102030405060708090a0b0c0d0e0f5c354e56975dbc0bd4cd3f52ded902c214000000e630f257ed80cf6a755b5cf8214149d8d51c9e45";
    private const string MasterPlain = "0f00f8032c0000000000ba0f240000006d006100730074006500720020006f006600200074006800650020006400650063006b00";
    private const string Master40Id2 = "c32cfb2e6501cb2bab65ca14f3e8e7e8f0af7792960507a94e8fdb036aa4e6227fa5f39f81784914420181a10ce69f807d905569";
    private const string Master128Id2 = "044039e27f4d659e134b54f26b84d02a5818c9a5f36fa0daecfb65a7102970259eeb7f61552b5169d0ce7835e18bd4dceb5bf264";
    private const string NotesPlain = "0f00f003100000000000f103080000000001000000000000";
    private const string Notes40Id5 = "76f37846bb7faab7fe343625db357bbee8aaa9b98f9a8c9b";
    private const string Notes128Id5 = "cb89004da4f27519dfda66673258d0325a9e04d3ad5ddb56";
    private const string PicturesPlain = "006e1ef0570000001f262d343b424950585f666d747b8289ff3e454c535a61686f777e858c939aa1a8b0b7bec5ccd3dae1e9f0f7fe050c131a222930373e454c535b626970777e858c949ba2a9b0b7bec5cdd4dbe2e9f0f7fe060d141b2229106e1ef0420000005d646b727980878e969da4abb2b9c0c77c838a91989fa6adb5bcc3cad1d8dfe6ff9ba2a9b0b7bec5ccd4dbe2e9f0f7fe050d141b222930373e464d545b626970777fb0461df053000000bac1c8cfd6dde4ebf3fa01080f161d24d9e0e7eef5fc030a121920272e353c43fef8ff060d141b222931383f464d545b626a71787f868d949ba3aab1b8bfc6cdd4dce3eaf1f8ff060d151c232a31383f464e55403d1af08c000000363d444b525960676f767d848b9299a0555c636a71787f868e959ca3aab1b8bfc7ced5dce3eaf1f800070e151c232a313940747b828990979ea5adb4bbc2c9d0d7dee6edf4fb020910171f262d343b424950585f666d747b828991989fa6adb4bbc2cad1d8dfe6edf4fb030a11181f262d343c434a51585f666d757c838a91989fa6aeb5bcc3cad1d8dfe7ee70211bf06b000000939aa1a8afb6bdc4ccd3dae1e8eff6fdb2b9c0c7ced5dce3ebf2f900070e151cd1d8dfe6edf4fb020a11181f262d343b434a51585f666d747c838a91989fa6adb5bcf0f7fe050c131a212930373e454c535a626970777e858c939ba2a9b0b7bec5ccd4dbe2e9f0f7fe050d620007f0640000000606171e252c333a414850575e656c737a81ff00320000000100000000000000000e00007000690063002e0070006e006700006e1ef02a0000000f161d242b323940484f565d646b7279ff2e353c434a51585f676e757c838a9198a0a7aeb5bcc3cad1d9";
    private const string Pictures40Cipher = "a7d511a98ca249a0b89d226de0e000f0443a0e561d8934cb5899fe430a81c321cf6b1bedb7fa6817ea8a2e6b4868f3e6be9b677d4bb67e9c137a2ffc5d258d6c24b318bd6f2a97c35cd7926c47454cd2acbd3433cd75f25d4193c05b1ec963b7d511a999a249a0fadf642ba222ce2e8af8cc90db4b7685db3885c8433def0da9d9abf1b82a69a4583c19a6e96c1c8c6cc8be8ad299054847378dceaf8d100b6134dadeeed11bff7e2717fd12a988a249a01d7ac7960d7fad4bef9f693366e4ab667e5be8b72e5e4aaa0e7c481c47c78a01595f440954cfb96b892d5d577d24a6ed2050e8adf222ada8c4d13d3b0d0cb442dd84e5269be337267afd66f7356cd179960d5ce78615a957a249a091864b1289fb29c7731315bfe2602fe2f2e76c33aada362692f0f498c3430efdfd57005147cacda7729084a0af51a5386146d3c08dd04b35d705b1d1d3f9a022619cdc742176a6292c486db1a7818830c6590059aa076fb3a2fe79e24bb9f05dfd1289d816311316989273eaf9378324878ba98e0554b3155eb35bdcd4e8179a5ccab9e07ac1032beef6a3f9d79a14a9b0a249a03421aef17414f464d0b6b2da811d40bf1502cf9e15779543f797913b6efca35e7663d0bf3656b2a2167470244fdf827979d384d5fb46512b0e1400242bed29a4edba574cf15cd7b1538135555f052cbee51858f0a5fadaa5b0cce935230504cc4ac58cdd2e83eb3fde72e5c5bb08a9bfa249a0a1a1b0a52a75e89808e84c32365e0581ccc358bb95bb0f59a6bb0f59a7bb0f59a7a9a7a7d7bb6659b8a267a06c65063b0ef2a7d511a9f1a249a0a8ad127df09070e0542a3e660d99c43b58898e331a91f311ff7b0b1d47ea7827da9a3e7b3818e3f68eab";
    private const string Pictures128Cipher = "823b8403a6a607349d73b7c7cae44e6496a4e8929462dd737dbc10d6a0abc76f5bb9850b737383fe522314fe58a3951cfdd0232b4e4edc4f8d1f279d29919e5a47819f189680e2e5c53d214feaf15549728d8b51fcc804e0eab54496d388d1923b8403b3a60734df31f181882680ba58662a5452a09f3dfed610626939a1997b474d3531c1801c7d19f733434618c2f81a206c1610eea1ff9eb75bbf4676f1227f9e88eb29b92ce04232138703a2a607343894523c277be3df3d018ff7ef0f42de5bb57d1d045a043edce2aed8ce2c63b97c7aaa9cfee5bd251dffc3b1b9ad4d0498f9d238e2e9cb52879a796d08f4169143e1ed47ef57241019cfe152ccc6a45f0fe7efc26880037da60734b468deb8a3ff6753a18df37b6b8bc65ad709f99980de78b2406e125c4aa8e745546d95418cac37e439d4d2a557f376a6044ef62e187a61319991634f353d29c98824754eb4666d4fd60b26f5f184709215c76551cb73dba0949d4b65ee405a28db8b636b359ca70f034c43559b063ed23a208f0ac899f2a7c07e74daa91a2521c7f6e2ed83ca1f221adf5787f27481039aa6073411cf3b5b5e10baf00228541e08f6a90730ec5a343f73dbd7250977ffe7174ae6538d45151c52fc36c4ea96e0c6346bc1d0e911c53020ab6845505621d34ffa3a88b272a264f6fdb51d15e7cbb9c1a5550ca0f1ca30ea11c34a8fa2717500fc6e995be9d54ff75f2ce811d7e0559d0395a607348484954bbfdfc29c467c9eacd09a8c6a257b7d55b0559af383559af382559af3828c8282f255f3f392a62934befbe0ff8719823b8403dba607348d4387d7da943e7486b4d8a284722d837dac60a6b0bbf75f6ba995fb836393ce623304ee28d3850ccde0";

    // ------------------------------------------------------------------ helpers

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    // The test random source: 0, 1, 2 and so on. The salt is the first 16 bytes and the verifier the next 16.
    private sealed class SequenceRandom : IRandomSource
    {
        public int Drawn { get; private set; }

        public void Fill(Span<byte> destination)
        {
            for (int i = 0; i < destination.Length; i++)
            {
                destination[i] = (byte)Drawn++;
            }
        }
    }

    private sealed class Run : IDisposable
    {
        public Run(CancellationToken cancellation = default)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink), cancellation: cancellation);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private sealed class SecretHolder : IDisposable
    {
        public SecretHolder(string password = Password)
        {
            Secret = SecretValue.FromChars(password.AsSpan());
        }

        public SecretValue Secret { get; }

        public void Dispose()
        {
            Secret.Dispose();
        }
    }

    private static PptPersistEncryptor Create(Run run, int bits = 128, bool encryptDocumentProperties = true, IRandomSource? random = null)
    {
        using var holder = new SecretHolder();
        return PptPersistEncryptor.Create(
            holder.Secret,
            new EncryptionSettings { Rc4KeyBits = bits },
            random ?? new SequenceRandom(),
            run.Scope,
            encryptDocumentProperties: encryptDocumentProperties);
    }

    private static PptPersistDecryptor OpenDecryptor(Run run, byte[] sessionBody, string password = Password)
    {
        var secret = SecretValue.FromChars(password.AsSpan());
        var decryptor = new PptPersistDecryptor(new LoadOptions { Password = secret }, run.Scope);
        try
        {
            EncryptedContainerInfo scheme = EncryptedContainerDetector.ClassifyCryptSession(3, 2, 0x04);
            decryptor.OpenSession(new PptEncryptionSession(6, 0, new ReadOnlySequence<byte>(sessionBody), scheme));
            return decryptor;
        }
        catch
        {
            decryptor.Dispose();
            throw;
        }
        finally
        {
            secret.Dispose();
        }
    }

    // ------------------------------------------------------------------ the written-out reference cipher

    private static byte[] Rc4Reference(byte[] key, byte[] data)
    {
        byte[] s = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            s[i] = (byte)i;
        }

        int j = 0;
        for (int i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] result = new byte[data.Length];
        int a = 0;
        int b = 0;
        for (int n = 0; n < data.Length; n++)
        {
            a = (a + 1) & 0xFF;
            b = (b + s[a]) & 0xFF;
            (s[a], s[b]) = (s[b], s[a]);
            result[n] = (byte)(data[n] ^ s[(s[a] + s[b]) & 0xFF]);
        }

        return result;
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.5.2 fixes RC4 CryptoAPI to SHA-1; the reference reproduces it.
    private static byte[] Sha1(byte[] data)
    {
        return SHA1.HashData(data);
    }
#pragma warning restore CA5350

    // The key of a block for the salt 00..0f of the test random source.
    private static byte[] BlockKey(uint block, int bits)
    {
        byte[] salt = [.. Enumerable.Range(0, 16).Select(static i => (byte)i)];
        byte[] h0 = Sha1([.. salt, .. Encoding.Unicode.GetBytes(Password)]);
        byte[] blockBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(blockBytes, block);
        byte[] key = Sha1([.. h0, .. blockBytes])[..(bits / 8)];
        return bits == 40 ? [.. key, .. new byte[11]] : key;
    }

    // ------------------------------------------------------------------ the session

    [TestMethod]
    public void SessionBody_MatchesThePythonReference_ForKeySizesAndDocumentPropertySettings()
    {
        (int Bits, bool Encrypted, string Expected)[] cases =
        [
            (40, true, Session40),
            (128, true, Session128),
            (128, false, Session128PlainProperties),
            (56, true, Session56),
        ];
        foreach ((int bits, bool encrypted, string expected) in cases)
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits, encrypted);

            CollectionAssert.AreEqual(Hex(expected), encryptor.SessionBody.ToArray(), $"{bits} bits, properties encrypted: {encrypted}");
            Assert.AreEqual(bits, encryptor.KeyBits);
        }
    }

    [TestMethod]
    public void SessionBody_IsReadByTheSessionReader_AndTheDecryptorOpensItWithThePassword()
    {
        foreach (int bits in new[] { 40, 56, 128 })
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits);
            byte[] body = encryptor.SessionBody.ToArray();

            CryptSessionInfo info = CryptSessionReader.Read(body, run.Scope.Diagnostics);
            Assert.AreEqual(bits, info.KeyBits, $"{bits} key bits");
            Assert.AreEqual(bits, info.KeySize);
            CollectionAssert.AreEqual(Enumerable.Range(0, 16).Select(static i => (byte)i).ToArray(), info.Salt.ToArray());
            Assert.AreEqual(bits == 40 ? PptPersistEncryptor.BaseProviderName : PptPersistEncryptor.EnhancedProviderName, info.CspName);

            using PptPersistDecryptor decryptor = OpenDecryptor(run, body);
            Assert.IsTrue(decryptor.IsSessionOpen, $"{bits} bits");
            _ = Assert.ThrowsExactly<InvalidPasswordException>(() => OpenDecryptor(run, body, "not the password").Dispose());
        }
    }

    [TestMethod]
    public void Create_ReportsPS3201Once_AndTheDocumentContainerIsNotAskedToBeStrong()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);

        CollectionAssert.AreEqual(s_ps3201, run.Codes);
        Assert.AreEqual(PptStreamSet.PowerPointDocumentName, run.Sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual(16, encryptor.KeyLength);
    }

    [TestMethod]
    public void Create_RequireStrongEncryption_RefusesWithFeatureNotSupportedAndReportsPS3201()
    {
        using var run = new Run();
        using var holder = new SecretHolder();
        var random = new SequenceRandom();

        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => PptPersistEncryptor.Create(holder.Secret, new EncryptionSettings(), random, run.Scope, requireStrongEncryption: true));

        Assert.AreEqual("PS3201", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3201, run.Codes);
        Assert.AreEqual(0, random.Drawn, "nothing is drawn or derived for a refused save");
        Assert.DoesNotContain(Password, exception.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Create_UsesRc4KeyBits_AndIgnoresTheKindOfTheSettings()
    {
        using var run = new Run();
        using var holder = new SecretHolder();
        var settings = new EncryptionSettings { Kind = EncryptionKind.Agile, Rc4KeyBits = 72 };

        using var encryptor = PptPersistEncryptor.Create(holder.Secret, settings, new SequenceRandom(), run.Scope);

        Assert.AreEqual(72, encryptor.KeyBits);
        Assert.AreEqual(9, encryptor.KeyLength);
        Assert.AreEqual(72, CryptSessionReader.Read(encryptor.SessionBody.Span, run.Scope.Diagnostics).KeyBits);
    }

    [TestMethod]
    public void Create_DrawsAFreshSaltAndVerifierFromTheSource_AndTheTestSourceMakesItDeterministic()
    {
        using var run = new Run();
        using var holder = new SecretHolder();
        var settings = new EncryptionSettings();

        using var first = PptPersistEncryptor.Create(holder.Secret, settings, RandomSource.System, run.Scope);
        using var second = PptPersistEncryptor.Create(holder.Secret, settings, RandomSource.System, run.Scope);
        using var seededA = PptPersistEncryptor.Create(holder.Secret, settings, RandomSource.CreateDeterministic(7), run.Scope);
        using var seededB = PptPersistEncryptor.Create(holder.Secret, settings, RandomSource.CreateDeterministic(7), run.Scope);

        byte[] salt1 = CryptSessionReader.Read(first.SessionBody.Span, run.Scope.Diagnostics).Salt.ToArray();
        byte[] salt2 = CryptSessionReader.Read(second.SessionBody.Span, run.Scope.Diagnostics).Salt.ToArray();
        CollectionAssert.AreNotEqual(salt1, salt2);
        CollectionAssert.AreNotEqual(first.SessionBody.ToArray(), second.SessionBody.ToArray());
        CollectionAssert.AreEqual(seededA.SessionBody.ToArray(), seededB.SessionBody.ToArray());
    }

    [TestMethod]
    public void Create_InvalidArguments_AreRejected()
    {
        using var run = new Run();
        using var holder = new SecretHolder();
        using var empty = new SecretHolder(string.Empty);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptPersistEncryptor.Create(null!, new EncryptionSettings(), new SequenceRandom(), run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptPersistEncryptor.Create(holder.Secret, null!, new SequenceRandom(), run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptPersistEncryptor.Create(holder.Secret, new EncryptionSettings(), null!, run.Scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PptPersistEncryptor.Create(holder.Secret, new EncryptionSettings(), new SequenceRandom(), null!));
        _ = Assert.ThrowsExactly<ArgumentException>(() => PptPersistEncryptor.Create(empty.Secret, new EncryptionSettings(), new SequenceRandom(), run.Scope));
    }

    [TestMethod]
    public void Dispose_RefusesFurtherWork_AndMayBeRepeated()
    {
        using var run = new Run();
        PptPersistEncryptor encryptor = Create(run);

        encryptor.Dispose();
        encryptor.Dispose();

        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.EncryptPicturesStream(new MemoryStream()));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.EncryptPersistObjects(new MemoryStream(), default));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => encryptor.DeriveBlockKey(0, new byte[16]));
    }

    [TestMethod]
    public void DeriveBlockKey_GivesTheKeyOfTheBlock()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run, 40);
        byte[] key = new byte[encryptor.KeyLength];

        encryptor.DeriveBlockKey(1234, key);

        CollectionAssert.AreEqual(BlockKey(1234, 40), key);
    }

    // ------------------------------------------------------------------ a deck written by the real writers

    private sealed record Saved(byte[] Plain, byte[] Document, byte[] CurrentUser, PersistWriteResult Result, uint? SessionId);

    // The notesId of the notes in their list, which the slide names; not their persist identifier.
    private const uint NotesId = 9;

    // The objects: the document (1), a master (2), two slides (3, 4), the notes of the first (5) and, when encrypted, the session (6).
    private static Saved SaveDeck(Run run, PptPersistEncryptor? encryptor, bool encrypt = true)
    {
        var destination = new MemoryStream();
        DiagnosticsReporter reporter = run.Scope.Diagnostics;
        var records = new RecordWriter(destination, reporter);
        var persist = new PersistWriter(records, reporter);
        uint master = persist.Allocate(PersistObjectKind.Master);
        uint slideA = persist.Allocate(PersistObjectKind.Slide);
        uint slideB = persist.Allocate(PersistObjectKind.Slide);
        uint notes = persist.Allocate(PersistObjectKind.Notes);
        uint? session = encryptor is null ? null : persist.Allocate(PersistObjectKind.EncryptionSession);

        _ = persist.BeginObject(PersistWriter.DocumentPersistId);
        records.BeginContainer(PptRecords.DocumentType);
        records.BeginContainer(SlideListType, 1);
        records.WriteAtom(PptRecords.SlidePersistAtomType, PptRecords.U32(master, 0, 0, NoMaster, 0));
        records.EndContainer();
        records.BeginContainer(SlideListType, 0);
        records.WriteAtom(PptRecords.SlidePersistAtomType, PptRecords.U32(slideA, 0, 0, 256, 0));
        records.WriteAtom(PptRecords.SlidePersistAtomType, PptRecords.U32(slideB, 0, 0, 257, 0));
        records.EndContainer();
        records.BeginContainer(SlideListType, 2);
        records.WriteAtom(PptRecords.SlidePersistAtomType, PptRecords.U32(notes, 0, 0, NotesId, 0));
        records.EndContainer();
        records.EndContainer();

        _ = persist.BeginObject(master);
        records.BeginContainer(PptRecords.MainMasterType);
        records.WriteAtom(PptRecords.CStringType, Encoding.Unicode.GetBytes(MasterName));
        records.EndContainer();

        foreach ((uint id, uint notesRef) in new[] { (slideA, NotesId), (slideB, 0u) })
        {
            _ = persist.BeginObject(id);
            records.BeginContainer(PptRecords.SlideType);
            records.WriteAtom(PptRecords.SlideAtomType, PptRecords.U32(1, 0, 0, NoMaster, notesRef, 0));
            records.EndContainer();
        }

        _ = persist.BeginObject(notes);
        records.BeginContainer(PptRecords.NotesType);
        records.WriteAtom(PptRecords.NotesAtomType, PptRecords.U32(256, 0));
        records.EndContainer();

        if (encryptor is not null)
        {
            _ = persist.BeginObject(session!.Value);
            encryptor.WriteSession(records);
        }

        PersistWriteResult result = persist.Complete(257, 1);
        byte[] plain = destination.ToArray();
        if (encryptor is not null && encrypt)
        {
            encryptor.EncryptPersistObjects(destination, result);
        }

        byte[] currentUser = encryptor is null
            ? PersistWriter.BuildCurrentUser(null, result.UserEditOffset)
            : PptPersistEncryptor.BuildCurrentUser(null, result.UserEditOffset);
        return new Saved(plain, destination.ToArray(), currentUser, result, session);
    }

    // The persist directory of a stream, decoded here from its runs: (persistId, offset, length).
    private static (uint Id, int Offset, int Length)[] Objects(byte[] stream, PersistWriteResult result)
    {
        int atom = (int)result.PersistDirectoryOffset;
        int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(atom + 4));
        var entries = new List<(uint Id, int Offset)>();
        int position = atom + 8;
        while (position < atom + 8 + length)
        {
            uint packed = BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(position));
            position += 4;
            for (uint i = 0; i < packed >> 20; i++)
            {
                entries.Add(((packed & 0xFFFFF) + i, (int)BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(position))));
                position += 4;
            }
        }

        return
        [
            .. entries.Select(
                (e, index) => (
                    e.Id,
                    e.Offset,
                    8 + (int)BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(e.Offset + 4)))),
        ];
    }

    private sealed record Deck(string[] Slides, string[] Notes, string MasterName, string[] Codes);

    private static Deck ReadDeck(byte[] stream, PersistWriteResult result, bool encrypted, Run run, IPptPersistDecryptor? decryptor)
    {
        var reader = new RecordReader(new ReadOnlySequence<byte>(stream), run.Scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(
            PersistDirectory.TryBuild(reader, result.UserEditOffset, encrypted, run.Scope.Diagnostics, null, CancellationToken.None, out PersistDirectory? directory, out PersistDirectoryError error),
            error.ToString());
        var store = new PersistObjectStore(reader, directory!, run.Scope.Diagnostics, decryptor);
        Assert.AreEqual(encrypted, store.IsEncrypted);
        Assert.IsTrue(SlideListReader.TryRead(store, run.Scope.Diagnostics, out SlideLists? lists));
        string[] slides =
        [
            .. lists!.Slides.Select(static s => $"{s.Index}:{s.PersistIdRef}:{s.SlideId}:{s.MasterIdRef}:{s.NotesIdRef}:{s.TextCount}"),
        ];
        string[] notes = [.. lists.Notes.Select(static n => $"{n.PersistIdRef}:{n.SlideIdRef}")];
        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(2, PersistObjectRecordKind.MainMaster, out PersistObject master));
        RecordReader.RecordWalk children = master.Reader.Children(master.Record);
        Assert.IsTrue(children.MoveNext());
        string masterName = Encoding.Unicode.GetString(master.Reader.Body(children.Current).ToArray());
        return new Deck(slides, notes, masterName, run.Codes);
    }

    [TestMethod]
    public void EncryptPersistObjects_EveryObjectButTheSessionIsEncryptedWithTheKeyOfItsPersistIdentifier()
    {
        foreach (int bits in new[] { 40, 56, 128 })
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits);

            Saved saved = SaveDeck(run, encryptor);

            Assert.AreEqual(6u, saved.SessionId);
            (uint Id, int Offset, int Length)[] objects = Objects(saved.Plain, saved.Result);
            CollectionAssert.AreEqual(new uint[] { 1, 2, 3, 4, 5, 6 }, objects.Select(static o => o.Id).ToArray());
            foreach ((uint id, int offset, int length) in objects)
            {
                byte[] plain = saved.Plain[offset..(offset + length)];
                byte[] stored = saved.Document[offset..(offset + length)];
                byte[] expected = id == 6 ? plain : Rc4Reference(BlockKey(id, bits), plain);

                CollectionAssert.AreEqual(expected, stored, $"{bits} bits, object {id}");
                if (id != 6)
                {
                    CollectionAssert.AreNotEqual(plain, stored, $"{bits} bits, object {id} is not plaintext");
                }
            }

            // Everything after the last persist object, the directory and the user edit, is as the writer made it.
            int directory = (int)saved.Result.PersistDirectoryOffset;
            CollectionAssert.AreEqual(saved.Plain[directory..], saved.Document[directory..], $"{bits} bits, the directory and the user edit stay plaintext");
            Assert.AreEqual(saved.Plain.Length, saved.Document.Length);
        }
    }

    [TestMethod]
    public void EncryptPersistObjects_TheSessionIsPlaintextAndTheUserEditNamesIt()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);

        Saved saved = SaveDeck(run, encryptor);

        (uint Id, int Offset, int Length)[] objects = Objects(saved.Document, saved.Result);
        (uint _, int sessionOffset, int sessionLength) = objects[^1];
        CollectionAssert.AreEqual(PptRecords.Record(CryptSessionType, 0, 0, encryptor.SessionBody.ToArray()), saved.Document[sessionOffset..(sessionOffset + sessionLength)]);

        int edit = (int)saved.Result.UserEditOffset;
        Assert.AreEqual(UserEditType, BinaryPrimitives.ReadUInt16LittleEndian(saved.Document.AsSpan(edit + 2)));
        Assert.AreEqual(0x20u, BinaryPrimitives.ReadUInt32LittleEndian(saved.Document.AsSpan(edit + 4)));
        Assert.AreEqual(6u, BinaryPrimitives.ReadUInt32LittleEndian(saved.Document.AsSpan(edit + 8 + 28)), "encryptSessionPersistIdRef");
        Assert.AreEqual(PersistDirectoryType, BinaryPrimitives.ReadUInt16LittleEndian(saved.Document.AsSpan((int)saved.Result.PersistDirectoryOffset + 2)));
    }

    [TestMethod]
    public void EncryptPersistObjects_MatchesThePythonVectors_ForTheMasterAndTheNotes()
    {
        (int Bits, string MasterCipher, string NotesCipher)[] cases = [(40, Master40Id2, Notes40Id5), (128, Master128Id2, Notes128Id5)];
        foreach ((int bits, string masterCipher, string notesCipher) in cases)
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits);

            Saved saved = SaveDeck(run, encryptor);

            (uint Id, int Offset, int Length)[] objects = Objects(saved.Plain, saved.Result);
            (_, int masterOffset, int masterLength) = objects[1];
            (_, int notesOffset, int notesLength) = objects[4];
            CollectionAssert.AreEqual(Hex(MasterPlain), saved.Plain[masterOffset..(masterOffset + masterLength)], $"{bits} bits, the plain master is what the reference encrypted");
            CollectionAssert.AreEqual(Hex(NotesPlain), saved.Plain[notesOffset..(notesOffset + notesLength)], $"{bits} bits, the plain notes");
            CollectionAssert.AreEqual(Hex(masterCipher), saved.Document[masterOffset..(masterOffset + masterLength)], $"{bits} bits master");
            CollectionAssert.AreEqual(Hex(notesCipher), saved.Document[notesOffset..(notesOffset + notesLength)], $"{bits} bits notes");
        }
    }

    [TestMethod]
    public void RoundTrip_TheEncryptedDeckLoadsToTheModelOfItsPlainTwin()
    {
        foreach (int bits in new[] { 40, 56, 128 })
        {
            using var plainRun = new Run();
            Saved plainTwin = SaveDeck(plainRun, encryptor: null);
            Deck plain = ReadDeck(plainTwin.Document, plainTwin.Result, encrypted: false, plainRun, decryptor: null);

            using var saveRun = new Run();
            using PptPersistEncryptor encryptor = Create(saveRun, bits);
            Saved saved = SaveDeck(saveRun, encryptor);
            CollectionAssert.AreEqual(s_ps3201, saveRun.Codes, $"{bits} bits, the save reports PS3201");

            using var loadRun = new Run();
            using var secret = new SecretHolder();
            using var decryptor = new PptPersistDecryptor(new LoadOptions { Password = secret.Secret }, loadRun.Scope);
            Deck decrypted = ReadDeck(saved.Document, saved.Result, encrypted: true, loadRun, decryptor);

            Assert.AreEqual(2, plain.Slides.Length, $"{bits} bits");
            CollectionAssert.AreEqual(plain.Slides, decrypted.Slides, $"{bits} bits slides");
            CollectionAssert.AreEqual(plain.Notes, decrypted.Notes, $"{bits} bits notes");
            Assert.AreEqual(MasterName, plain.MasterName);
            Assert.AreEqual(plain.MasterName, decrypted.MasterName, $"{bits} bits master");
            CollectionAssert.AreEqual(s_ps3201, decrypted.Codes, $"{bits} bits, the load reports PS3201");
            Assert.IsTrue(decryptor.IsSessionOpen);
        }
    }

    [TestMethod]
    public void RoundTrip_ALoadWithAWrongPassword_FailsBeforeAnyObjectIsRead()
    {
        using var saveRun = new Run();
        using PptPersistEncryptor encryptor = Create(saveRun);
        Saved saved = SaveDeck(saveRun, encryptor);
        using var loadRun = new Run();
        using var wrong = new SecretHolder("not the password");
        using var decryptor = new PptPersistDecryptor(new LoadOptions { Password = wrong.Secret }, loadRun.Scope);

        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadDeck(saved.Document, saved.Result, encrypted: true, loadRun, decryptor));

        Assert.IsFalse(decryptor.IsSessionOpen);
    }

    [TestMethod]
    public void Determinism_TheSameSeedGivesTheSameEncryptedBytes()
    {
        byte[][] outputs = new byte[2][];
        for (int i = 0; i < 2; i++)
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, 128, random: RandomSource.CreateDeterministic(99));
            outputs[i] = SaveDeck(run, encryptor).Document;
        }

        CollectionAssert.AreEqual(outputs[0], outputs[1]);
    }

    [TestMethod]
    public void BuildCurrentUser_WritesTheEncryptedHeaderToken()
    {
        byte[] bytes = PptPersistEncryptor.BuildCurrentUser("Ann", 0x1234);

        Assert.AreEqual(EncryptedHeaderToken, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(12)));
        Assert.AreEqual(0x1234u, BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)));
        Assert.AreEqual(0xE391C05Fu, BinaryPrimitives.ReadUInt32LittleEndian(PersistWriter.BuildCurrentUser("Ann", 0x1234).AsSpan(12)), "the plain token differs");
    }

    // ------------------------------------------------------------------ misuse of the persist step

    [TestMethod]
    public void EncryptPersistObjects_AUserEditWithoutTheSessionReference_IsRefused()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        var destination = new MemoryStream();
        var records = new RecordWriter(destination, run.Scope.Diagnostics);
        var persist = new PersistWriter(records, run.Scope.Diagnostics);
        _ = persist.BeginObject(PersistWriter.DocumentPersistId);
        records.BeginContainer(PptRecords.DocumentType);
        records.EndContainer();
        PersistWriteResult result = persist.Complete(0, 1);
        byte[] before = destination.ToArray();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPersistObjects(destination, result));

        CollectionAssert.AreEqual(before, destination.ToArray(), "nothing was encrypted");
    }

    [TestMethod]
    public void EncryptPersistObjects_ADirectoryThatDoesNotMatchTheResult_IsRefused()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        Saved saved = SaveDeck(run, encryptor, encrypt: false);
        var stream = new MemoryStream(saved.Document);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPersistObjects(stream, saved.Result with { PersistObjectCount = 99 }));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPersistObjects(stream, saved.Result with { UserEditOffset = saved.Result.PersistDirectoryOffset }));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPersistObjects(stream, saved.Result with { PersistDirectoryOffset = 0 }));

        CollectionAssert.AreEqual(saved.Document, stream.ToArray(), "nothing was encrypted");
    }

    [TestMethod]
    public void EncryptPersistObjects_ASessionThatIsNotACryptSession_IsRefused()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        Saved saved = SaveDeck(run, encryptor, encrypt: false);
        (uint Id, int Offset, int Length)[] objects = Objects(saved.Document, saved.Result);
        byte[] damaged = [.. saved.Document];
        damaged[objects[^1].Offset + 2] ^= 0xFF;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPersistObjects(new MemoryStream(damaged), saved.Result));
    }

    [TestMethod]
    public void EncryptPersistObjects_AStreamThatCannotBeReadWrittenAndSought_IsRefused()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => encryptor.EncryptPersistObjects(null!, default));
        _ = Assert.ThrowsExactly<ArgumentException>(() => encryptor.EncryptPersistObjects(new MemoryStream([1, 2, 3], writable: false), default));
        _ = Assert.ThrowsExactly<ArgumentException>(() => encryptor.EncryptPicturesStream(new MemoryStream([1, 2, 3], writable: false)));
    }

    [TestMethod]
    public void EncryptPersistObjects_ACancelledSave_StopsWithOperationCanceled()
    {
        using var cancellation = new CancellationTokenSource();
        using var run = new Run(cancellation.Token);
        using PptPersistEncryptor encryptor = Create(run);
        Saved saved = SaveDeck(run, encryptor, encrypt: false);
        cancellation.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => encryptor.EncryptPersistObjects(new MemoryStream(saved.Document), saved.Result));
    }

    // ------------------------------------------------------------------ pictures (FR-SEC-075, FR-SEC-077)

    [TestMethod]
    public void EncryptPicturesStream_MatchesThePythonReference_ForBothKeySizes()
    {
        foreach (int bits in new[] { 40, 128 })
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits);
            var pictures = new MemoryStream(Hex(PicturesPlain));

            encryptor.EncryptPicturesStream(pictures);

            CollectionAssert.AreEqual(Hex(bits == 40 ? Pictures40Cipher : Pictures128Cipher), pictures.ToArray(), $"{bits} bits");
        }
    }

    [TestMethod]
    public void EncryptPicturesStream_RoundTripsThroughTheDecryptor()
    {
        foreach (int bits in new[] { 40, 56, 128 })
        {
            using var run = new Run();
            using PptPersistEncryptor encryptor = Create(run, bits);
            using PptPersistDecryptor decryptor = OpenDecryptor(run, encryptor.SessionBody.ToArray());
            var pictures = new MemoryStream(Hex(PicturesPlain));

            encryptor.EncryptPicturesStream(pictures);
            byte[] plain = decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(pictures.ToArray()));

            CollectionAssert.AreEqual(Hex(PicturesPlain), plain, $"{bits} bits");
            CollectionAssert.AreNotEqual(Hex(PicturesPlain), pictures.ToArray());
        }
    }

    [TestMethod]
    public void EncryptPicturesStream_ARecordLargerThanTheBuffer_ContinuesTheKeystreamOfItsField()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run, 128);
        byte[] rest = [.. Enumerable.Range(0, 150_000).Select(static i => (byte)((i * 7) + (i >> 8)))];
        byte[] uid = [.. Enumerable.Range(1, 16).Select(static i => (byte)(i * 3))];
        byte[] body = [.. uid, 0xFF, .. rest];
        byte[] record = PptRecords.Record(0xF01E, 0, 0x6E0, body);
        var pictures = new MemoryStream([.. record]);

        encryptor.EncryptPicturesStream(pictures);

        // The header, the UID, the tag and the rest are four fields, each with a fresh stream of the key of block 0.
        byte[] key = BlockKey(0, 128);
        byte[] expected =
        [
            .. Rc4Reference(key, record[..8]),
            .. Rc4Reference(key, uid),
            .. Rc4Reference(key, [0xFF]),
            .. Rc4Reference(key, rest),
        ];
        CollectionAssert.AreEqual(expected, pictures.ToArray());
        using PptPersistDecryptor decryptor = OpenDecryptor(run, encryptor.SessionBody.ToArray());
        CollectionAssert.AreEqual(record, decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(pictures.ToArray())));
    }

    [TestMethod]
    public void EncryptPicturesStream_ARecordThatStatesMoreThanTheStreamHolds_IsEncryptedAsFarAsItGoes()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        using PptPersistDecryptor decryptor = OpenDecryptor(run, encryptor.SessionBody.ToArray());
        byte[] plain = Hex(PicturesPlain)[..75];
        var pictures = new MemoryStream([.. plain]);

        encryptor.EncryptPicturesStream(pictures);

        CollectionAssert.AreNotEqual(plain, pictures.ToArray());
        CollectionAssert.AreEqual(plain, decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(pictures.ToArray())));
    }

    [TestMethod]
    public void EncryptPicturesStream_EmptyStream_IsLeftAlone()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        var pictures = new MemoryStream();

        encryptor.EncryptPicturesStream(pictures);

        Assert.AreEqual(0, pictures.Length);
    }

    [TestMethod]
    public void EncryptPicturesStream_ARecordThatIsNotAPictureRecord_IsRefused()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        byte[] stray = PptRecords.Record(0x1234, 0, 0, [1, 2, 3, 4]);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPicturesStream(new MemoryStream(stray)));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => encryptor.EncryptPicturesStream(new MemoryStream([.. Hex(PicturesPlain)[..95], 1, 2, 3])));
    }

    // ------------------------------------------------------------------ the whole file

    private sealed class MemoryBlob : IBlobSource
    {
        private readonly byte[] _bytes;

        public MemoryBlob(byte[] bytes)
        {
            _bytes = bytes;
        }

        public long Length => _bytes.Length;

        public Stream OpenRead()
        {
            return new MemoryStream(_bytes, writable: false);
        }
    }

    [TestMethod]
    public void WholeFile_TheStreamsOfTheEncryptorAssembleToAFileWhosePasswordTheInspectorChecks()
    {
        using var run = new Run();
        using PptPersistEncryptor encryptor = Create(run);
        Saved saved = SaveDeck(run, encryptor);
        var pictures = new MemoryStream(Hex(PicturesPlain));
        encryptor.EncryptPicturesStream(pictures);
        var parts = new PptPackageParts(new MemoryBlob(saved.Document), saved.CurrentUser, new MemoryBlob(pictures.ToArray()));
        using var file = new MemoryStream();
        PptPackageWriter.Write(parts, DocumentFormat.Ppt, Guid.Empty, file, run.Scope);

        using var checkRun = new Run();
        Assert.IsTrue(SecurityInspector.CheckPassword(file, checkRun.Scope, "deck.ppt", Password));
        Assert.IsFalse(SecurityInspector.CheckPassword(file, checkRun.Scope, "deck.ppt", "not the password"));
        Assert.Contains("PS3201", checkRun.Codes);
    }
}
