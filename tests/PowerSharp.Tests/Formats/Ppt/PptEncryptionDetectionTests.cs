// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt;

/// <summary>
/// Tests of the encryption detection and the decryptor hand-off of <see cref="PersistObjectStore"/> (T22.02.05, FR-PPT-027, FR-PPT-028):
/// an encrypted file is recognized from the header token or from <c>encryptSessionPersistIdRef</c>, the session object is read and handed
/// over before any other persist object, every other object is decrypted on its first access only, and a load without a password fails with
/// <see cref="EncryptedDocumentException"/>. The decryptor is a fake whose cipher is a keystream written out in this file (not RC4): the
/// bytes of the encrypted stream are produced here from the plain records with the same written-out rule, so the expectations do not come
/// from the code under test. The fake finds its password with <see cref="PasswordResolution.Unlock"/>, as the RC4 decryptor of story S32.02
/// will.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-027")]
[Requirement("FR-PPT-028")]
public sealed class PptEncryptionDetectionTests
{
    private const ushort DocumentType = 0x03E8;
    private const ushort SlideType = 0x03EE;
    private const ushort NotesType = 0x03F0;
    private const ushort UserEditType = 0x0FF5;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort CryptSessionType = 0x2F14;
    private const string Password = "PSMARK-ppt-pässwörd-7Kd2";

    private static readonly string[] s_ps2203 = ["PS2203"];
    private static readonly string[] s_ps2204 = ["PS2204"];
    private static readonly string[] s_ps2203Ps3208 = ["PS2203", "PS3208"];
    private static readonly string[] s_open = ["open:3"];
    private static readonly string[] s_openDecrypt1 = ["open:3", "decrypt:1"];
    private static readonly string[] s_openDecrypt2 = ["open:3", "decrypt:2"];
    private static readonly string[] s_openDecrypt4 = ["open:3", "decrypt:4"];
    private static readonly string[] s_openDecrypt2Decrypt1 = ["open:3", "decrypt:2", "decrypt:1"];

    // The written-out cipher of the fake: the key byte of byte i of persist object p, the same rule on both sides.
    private static byte KeyByte(uint persistId, int index)
    {
        return (byte)((persistId * 37) + (index * 11) + 5);
    }

    private static byte[] Crypt(uint persistId, byte[] bytes)
    {
        byte[] result = new byte[bytes.Length];
        for (int i = 0; i < bytes.Length; i++)
        {
            result[i] = (byte)(bytes[i] ^ KeyByte(persistId, i));
        }

        return result;
    }

    private static byte[] RecordBytes(ushort type, byte version, byte[] body, uint? statedLength = null)
    {
        byte[] bytes = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, version);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), statedLength ?? (uint)body.Length);
        body.CopyTo(bytes, 8);
        return bytes;
    }

    // EncryptionVersionInfo (major, minor), the flags, the header size and 8 bytes of whatever the decryptor would parse.
    private static byte[] SessionBody(ushort major, ushort minor, uint flags)
    {
        byte[] body = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(body, major);
        BinaryPrimitives.WriteUInt16LittleEndian(body.AsSpan(2), minor);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(body.AsSpan(8), 4);
        return body;
    }

    private static byte[] RightSessionBody => SessionBody(3, 2, 0x04);

    private sealed class StreamBuilder
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public int Plain(byte[] record)
        {
            int at = Position;
            _bytes.AddRange(record);
            return at;
        }

        public int Encrypted(uint persistId, byte[] record)
        {
            return Plain(Crypt(persistId, record));
        }

        public int Directory(params (uint PersistId, int Offset)[] entries)
        {
            var body = new List<byte>();
            foreach ((uint persistId, int offset) in entries)
            {
                byte[] entry = new byte[8];
                BinaryPrimitives.WriteUInt32LittleEndian(entry, persistId | (1u << 20));
                BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), (uint)offset);
                body.AddRange(entry);
            }

            return Plain(RecordBytes(PersistDirectoryType, 0, [.. body]));
        }

        public int UserEdit(int offsetPersistDirectory, int offsetLastEdit, uint? encryptSession)
        {
            byte[] body = new byte[encryptSession is null ? 0x1C : 0x20];
            Span<byte> span = body;
            span[7] = 3;
            BinaryPrimitives.WriteUInt32LittleEndian(span[8..], (uint)offsetLastEdit);
            BinaryPrimitives.WriteUInt32LittleEndian(span[12..], (uint)offsetPersistDirectory);
            BinaryPrimitives.WriteUInt32LittleEndian(span[16..], 1);
            BinaryPrimitives.WriteUInt32LittleEndian(span[20..], 9);
            if (encryptSession is uint session)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(span[28..], session);
            }

            return Plain(RecordBytes(UserEditType, 0, body));
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }
    }

    /// <summary>The fake decryptor: logs every call, finds the password through <see cref="PasswordResolution"/>, applies the written-out cipher.</summary>
    private sealed class FakeDecryptor : IPptPersistDecryptor
    {
        private readonly LoadOptions _options;
        private readonly OperationScope _scope;

        public FakeDecryptor(LoadOptions options, OperationScope scope)
        {
            _options = options;
            _scope = scope;
        }

        public List<string> Calls { get; } = [];

        public PptEncryptionSession? Session { get; private set; }

        public byte[] SessionBody { get; private set; } = [];

        public void OpenSession(in PptEncryptionSession session)
        {
            Calls.Add("open:" + session.PersistId);
            Session = session;
            SessionBody = session.Body.ToArray();
            using SecretValue accepted = PasswordResolution.Unlock(
                _options,
                DocumentFormat.Ppt,
                _scope,
                candidate => string.Equals(new string(candidate.AsSpan()), Password, StringComparison.Ordinal));
        }

        public ReadOnlyMemory<byte> DecryptPersistObject(uint persistId, ReadOnlySequence<byte> encrypted)
        {
            Calls.Add("decrypt:" + persistId);
            byte[] head = new byte[8];
            encrypted.Slice(0, 8).CopyTo(head);
            byte[] plainHead = Crypt(persistId, head);
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(plainHead.AsSpan(4));
            long total = Math.Min(8L + length, encrypted.Length);
            byte[] all = new byte[total];
            encrypted.Slice(0, total).CopyTo(all);
            return Crypt(persistId, all);
        }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
            Scope = new OperationScope(ResourceLimits.Server, Reporter);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public FakeDecryptor Decryptor(LoadOptions options)
        {
            return new FakeDecryptor(options, Scope);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    /// <summary>
    /// An encrypted file: document (1), slide (2) and notes (4) objects encrypted with their identifiers, the session (3) in plain text, a
    /// directory and one user edit that names the session. The slide has the body {10, 20, 30, 40, 50, 60}.
    /// </summary>
    private sealed class EncryptedFile
    {
        public static readonly byte[] DocumentBody = [1, 2, 3, 4];
        public static readonly byte[] SlideBody = [10, 20, 30, 40, 50, 60];
        public static readonly byte[] NotesBody = [7, 7];

        public EncryptedFile(Run run, byte[]? sessionBody = null, uint? sessionRef = 3, bool headerToken = true, int extraEdits = 0)
        {
            var b = new StreamBuilder();
            Document = b.Encrypted(1, RecordBytes(DocumentType, 0xF, DocumentBody));
            Slide = b.Encrypted(2, RecordBytes(SlideType, 0xF, SlideBody));
            Session = b.Plain(RecordBytes(CryptSessionType, 0, sessionBody ?? RightSessionBody));
            Notes = b.Encrypted(4, RecordBytes(NotesType, 0xF, NotesBody));
            int directory = b.Directory((1, Document), (2, Slide), (3, Session), (4, Notes));
            int edit = b.UserEdit(directory, 0, sessionRef);
            for (int i = 0; i < extraEdits; i++)
            {
                // A newer edit on top of the older one, with an empty directory: it only adds to the chain.
                int emptyDirectory = b.Plain(RecordBytes(PersistDirectoryType, 0, []));
                edit = b.UserEdit(emptyDirectory, edit, sessionRef);
            }

            Edit = edit;
            Bytes = b.ToArray();
            Reader = new RecordReader(new ReadOnlySequence<byte>(Bytes), run.Reporter, PptStreamSet.PowerPointDocumentName);
            Assert.IsTrue(
                PersistDirectory.TryBuild(Reader, edit, headerToken, run.Reporter, null, CancellationToken.None, out PersistDirectory? built, out PersistDirectoryError error),
                error.ToString());
            Directory = built!;
        }

        public int Document { get; }

        public int Slide { get; }

        public int Session { get; }

        public int Notes { get; }

        public int Edit { get; }

        public byte[] Bytes { get; }

        public RecordReader Reader { get; }

        public PersistDirectory Directory { get; }

        public PersistObjectStore Store(Run run, IPptPersistDecryptor? decryptor)
        {
            return new PersistObjectStore(Reader, Directory, run.Reporter, decryptor);
        }
    }

    private static LoadOptions WithPassword(SecretValue password)
    {
        return new LoadOptions { Password = password };
    }

    private static byte[] BodyOf(PersistObject persistObject)
    {
        return persistObject.Reader.Body(persistObject.Record).ToArray();
    }

    // ------------------------------------------------------------------ detection

    [TestMethod]
    public void Detection_HeaderTokenAlone_MarksTheFileEncryptedBeforeAnyObjectIsRead()
    {
        using var run = new Run();
        var file = new EncryptedFile(run, sessionRef: null, headerToken: true);

        PersistObjectStore store = file.Store(run, decryptor: null);

        Assert.IsTrue(file.Directory.IsEncrypted);
        Assert.IsTrue(store.IsEncrypted);
        Assert.AreEqual(0, store.ClassifiedCount);
        Assert.AreEqual(0, store.ParsedCount);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Detection_SessionReferenceAlone_MarksTheFileEncrypted()
    {
        using var run = new Run();
        var file = new EncryptedFile(run, sessionRef: 3, headerToken: false);

        Assert.IsTrue(file.Store(run, decryptor: null).IsEncrypted);
        Assert.AreEqual(3u, file.Directory.CurrentEdit.EncryptSessionPersistIdRef);
    }

    [TestMethod]
    public void Detection_NeitherSign_LeavesTheFileUnencryptedAndTheDecryptorUntouched()
    {
        using var run = new Run();
        var b = new StreamBuilder();
        int document = b.Plain(RecordBytes(DocumentType, 0xF, []));
        int directory = b.Directory((1, document));
        int edit = b.UserEdit(directory, 0, encryptSession: null);
        var reader = new RecordReader(new ReadOnlySequence<byte>(b.ToArray()), run.Reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, edit, false, run.Reporter, null, CancellationToken.None, out PersistDirectory? directoryBuilt, out _));
        using var password = SecretValue.FromChars(Password.AsSpan());
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        var store = new PersistObjectStore(reader, directoryBuilt!, run.Reporter, decryptor);

        store.OpenEncryptionSession();
        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(1, PersistObjectRecordKind.Document, out PersistObject found));

        Assert.IsFalse(store.IsEncrypted);
        Assert.IsFalse(store.IsSessionOpen);
        Assert.AreEqual(document, found.Offset);
        Assert.AreEqual(0, decryptor.Calls.Count);
        Assert.AreEqual(0, store.DecryptedCount);
    }

    // ------------------------------------------------------------------ the hand-off and its order

    [TestMethod]
    public void TryGet_FirstAccessToAnObject_OpensTheSessionFirstThenDecryptsThatObjectOnly()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        PersistObjectStore store = file.Store(run, decryptor);

        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject slide));
        CollectionAssert.AreEqual(s_openDecrypt2, decryptor.Calls);
        Assert.AreEqual(PersistObjectRecordKind.Slide, slide.Kind);
        Assert.AreEqual(file.Slide, slide.Offset, "the offset stays the one of the stream");
        Assert.AreEqual(0L, slide.Record.Offset, "the record offsets are relative to the plaintext of the object");
        CollectionAssert.AreEqual(EncryptedFile.SlideBody, BodyOf(slide));
        Assert.IsTrue(slide.Record.Header.IsContainer);
        Assert.AreNotSame(file.Reader, slide.Reader);

        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(1, PersistObjectRecordKind.Document, out PersistObject document));
        CollectionAssert.AreEqual(s_openDecrypt2Decrypt1, decryptor.Calls);
        CollectionAssert.AreEqual(EncryptedFile.DocumentBody, BodyOf(document));

        // The session object is not encrypted: it is read from the stream and never decrypted.
        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(3, PersistObjectRecordKind.CryptSession, out PersistObject session));
        Assert.AreSame(file.Reader, session.Reader);
        Assert.AreEqual(file.Session, session.Record.Offset);
        Assert.AreEqual(2, store.DecryptedCount);
        Assert.IsTrue(store.IsSessionOpen);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void TryGet_TheSessionObjectGoesToTheDecryptorWithItsVersionAndBodyAsTheFileHasThem()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));

        _ = file.Store(run, decryptor).TryGet(4, PersistObjectRecordKind.Notes, out _);

        Assert.AreEqual(3u, decryptor.Session!.Value.PersistId);
        Assert.AreEqual((long)file.Session, decryptor.Session.Value.Offset);
        CollectionAssert.AreEqual(RightSessionBody, decryptor.SessionBody);
        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, decryptor.Session.Value.Scheme.Scheme);
        Assert.AreEqual(new EncryptionVersion(3, 2, 0x04), decryptor.Session.Value.Scheme.Version);
    }

    [TestMethod]
    public void TryGet_AnObjectAgain_IsNotDecryptedTwice()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        PersistObjectStore store = file.Store(run, decryptor);

        _ = store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject first);
        _ = store.TryClassify(2, out PersistObjectRecordKind kind);
        _ = store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject again);

        Assert.AreEqual(PersistObjectRecordKind.Slide, kind);
        Assert.AreEqual(first, again);
        CollectionAssert.AreEqual(s_openDecrypt2, decryptor.Calls);
        Assert.AreEqual(1, store.DecryptedCount);
        Assert.AreEqual(2, store.ParsedCount, "the session was read once to open it, and the plaintext of the slide was walked once");
    }

    [TestMethod]
    public void TryClassify_AnEncryptedObject_DecryptsItButWalksNoRecord()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        PersistObjectStore store = file.Store(run, decryptor);

        Assert.AreEqual(PersistLookupStatus.Found, store.TryClassify(4, out PersistObjectRecordKind kind));

        Assert.AreEqual(PersistObjectRecordKind.Notes, kind);
        Assert.AreEqual(1, store.ParsedCount, "only the session was read; the notes were classified from their decrypted header");
        CollectionAssert.AreEqual(s_openDecrypt4, decryptor.Calls);
    }

    [TestMethod]
    public void OpenEncryptionSession_Explicit_OpensOnlyTheSessionAndOnlyOnce()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        PersistObjectStore store = file.Store(run, decryptor);

        store.OpenEncryptionSession();
        store.OpenEncryptionSession();
        _ = store.TryGet(1, PersistObjectRecordKind.Document, out _);

        CollectionAssert.AreEqual(s_openDecrypt1, decryptor.Calls);
        Assert.IsTrue(store.IsSessionOpen);
    }

    [TestMethod]
    public void TryGet_DecryptedObjectOfAnotherKind_IsAMismatchWithPS2203()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run);
        PersistObjectStore store = file.Store(run, run.Decryptor(WithPassword(password)));

        Assert.AreEqual(PersistLookupStatus.KindMismatch, store.TryGet(2, PersistObjectRecordKind.Notes, out PersistObject dropped));

        Assert.AreEqual(default, dropped);
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
        Assert.AreEqual((long?)file.Slide, run.Sink.Diagnostics[0].Location?.ByteOffset);
        Assert.AreEqual(1, store.ParsedCount, "only the session was read");
    }

    [TestMethod]
    public void TryGet_DecryptionThatYieldsNoRecordType_ClassifiesAsNoKindWithoutThrowing()
    {
        // A persist object that does not decrypt to a record of a persist kind (a damaged object, or one that another key encrypted).
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var b = new StreamBuilder();
        int garbage = b.Plain([0xAB, 0xCD, 0xEF, 0x01, 0x02, 0x03, 0x04, 0x05, 0x06]);
        int session = b.Plain(RecordBytes(CryptSessionType, 0, RightSessionBody));
        int directory = b.Directory((1, garbage), (3, session));
        int edit = b.UserEdit(directory, 0, 3);
        var reader = new RecordReader(new ReadOnlySequence<byte>(b.ToArray()), run.Reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, edit, true, run.Reporter, null, CancellationToken.None, out PersistDirectory? built, out _));
        var store = new PersistObjectStore(reader, built!, run.Reporter, run.Decryptor(WithPassword(password)));

        Assert.AreEqual(PersistLookupStatus.Found, store.TryClassify(1, out PersistObjectRecordKind kind));
        Assert.AreEqual(PersistObjectRecordKind.None, kind);
        Assert.AreEqual(PersistLookupStatus.KindMismatch, store.TryGet(1, PersistObjectRecordKind.Any, out _));
        CollectionAssert.AreEqual(s_ps2203, run.Codes);
    }

    [TestMethod]
    public void TryGet_EncryptedObjectWhoseLengthOverrunsTheStream_IsClampedAndReported()
    {
        // The header of the slide claims 100 body bytes. The bytes after it are 4 of its own, a persist directory of 32 bytes and a user edit
        // of 40, so 76 exist: the decryptor returns what exists and the record reader clamps the record with PS2204.
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var b = new StreamBuilder();
        int sessionAt = b.Plain(RecordBytes(CryptSessionType, 0, RightSessionBody));
        int slideAt = b.Encrypted(2, RecordBytes(SlideType, 0, [1, 2, 3, 4], statedLength: 100));
        int directory = b.Directory((1, sessionAt), (2, slideAt), (3, sessionAt));
        int editAt = b.UserEdit(directory, 0, 3);
        byte[] bytes = b.ToArray();
        var reader = new RecordReader(new ReadOnlySequence<byte>(bytes), run.Reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, editAt, true, run.Reporter, null, CancellationToken.None, out PersistDirectory? built, out _));
        var store = new PersistObjectStore(reader, built!, run.Reporter, run.Decryptor(WithPassword(password)));

        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(2, PersistObjectRecordKind.Slide, out PersistObject found));

        Assert.AreEqual(100L, found.Record.Header.Length);
        Assert.AreEqual(4L + 32 + 40, found.Record.BodyLength);
        Assert.IsTrue(found.Record.IsClamped);
        CollectionAssert.AreEqual(s_ps2204, run.Codes);
    }

    // ------------------------------------------------------------------ no password and other failures

    [TestMethod]
    public void OpenEncryptionSession_NoPasswordGiven_ThrowsEncryptedDocumentExceptionBeforeAnyObjectIsDecrypted()
    {
        using var run = new Run();
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(new LoadOptions());
        PersistObjectStore store = file.Store(run, decryptor);

        EncryptedDocumentException exception = Assert.ThrowsExactly<EncryptedDocumentException>(store.OpenEncryptionSession);

        Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
        CollectionAssert.AreEqual(s_open, decryptor.Calls);
        Assert.IsFalse(store.IsSessionOpen);
        Assert.AreEqual(0, store.DecryptedCount);
    }

    [TestMethod]
    public void TryGet_NoPasswordGiven_ThrowsInsteadOfReturningAnObject()
    {
        using var run = new Run();
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(new LoadOptions());
        PersistObjectStore store = file.Store(run, decryptor);

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => store.TryGet(2, PersistObjectRecordKind.Slide, out _));

        CollectionAssert.AreEqual(s_open, decryptor.Calls);
        Assert.AreEqual(1, store.ClassifiedCount, "the session was classified to open it; no other object was");
    }

    [TestMethod]
    public void OpenEncryptionSession_NoDecryptorAtAll_ThrowsEncryptedDocumentExceptionAndTryGetStaysEncrypted()
    {
        using var run = new Run();
        var file = new EncryptedFile(run);
        PersistObjectStore store = file.Store(run, decryptor: null);

        EncryptedDocumentException exception = Assert.ThrowsExactly<EncryptedDocumentException>(store.OpenEncryptionSession);

        Assert.AreEqual(PasswordResolution.FailureCode, exception.Code);
        Assert.AreEqual(1, run.Sink.Count);
        Assert.AreEqual(PersistLookupStatus.Encrypted, store.TryGet(2, PersistObjectRecordKind.Slide, out _));
    }

    [TestMethod]
    public void OpenEncryptionSession_WrongPassword_ThrowsInvalidPasswordException()
    {
        using var run = new Run();
        using var wrong = SecretValue.FromChars("not the password".AsSpan());
        var file = new EncryptedFile(run);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(wrong));
        PersistObjectStore store = file.Store(run, decryptor);

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(store.OpenEncryptionSession);

        Assert.DoesNotContain("not the password", exception.Message, StringComparison.Ordinal);
        Assert.AreEqual(0, store.DecryptedCount);
    }

    [TestMethod]
    public void OpenEncryptionSession_PasswordFromTheProvider_OpensTheSession()
    {
        using var run = new Run();
        var file = new EncryptedFile(run);
        var options = new LoadOptions { PasswordProvider = _ => SecretValue.FromChars(Password.AsSpan()) };
        FakeDecryptor decryptor = run.Decryptor(options);
        PersistObjectStore store = file.Store(run, decryptor);

        store.OpenEncryptionSession();

        Assert.IsTrue(store.IsSessionOpen);
        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(1, PersistObjectRecordKind.Document, out PersistObject document));
        CollectionAssert.AreEqual(EncryptedFile.DocumentBody, BodyOf(document));
    }

    [TestMethod]
    public void OpenEncryptionSession_SchemesOtherThanRc4CryptoApi_AreRejectedWithPS3207BeforeTheDecryptor()
    {
        (ushort Major, ushort Minor, uint Flags)[] schemes =
        [
            (1, 1, 0),          // binary RC4 without CryptoAPI
            (4, 2, 0x24),       // CryptoAPI with AES
            (4, 4, 0x40),       // agile, an OOXML scheme
            (9, 9, 0x04),       // a version nobody defines
        ];
        foreach ((ushort major, ushort minor, uint flags) in schemes)
        {
            using var run = new Run();
            using var password = SecretValue.FromChars(Password.AsSpan());
            var file = new EncryptedFile(run, SessionBody(major, minor, flags));
            FakeDecryptor decryptor = run.Decryptor(WithPassword(password));

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(file.Store(run, decryptor).OpenEncryptionSession, $"{major}.{minor}");

            Assert.AreEqual("PS3207", exception.Code.Value, $"{major}.{minor}");
            Assert.AreEqual(0, decryptor.Calls.Count, $"{major}.{minor}");
        }
    }

    [TestMethod]
    public void OpenEncryptionSession_SessionTooShortForItsVersion_IsDamagedWithPS3208()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run, [3, 0, 2, 0, 4, 0, 0]);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(file.Store(run, decryptor).OpenEncryptionSession);

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0, decryptor.Calls.Count);
    }

    [TestMethod]
    public void OpenEncryptionSession_EncryptedByTheTokenButNoSessionReference_IsDamagedWithPS3208()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var file = new EncryptedFile(run, sessionRef: null, headerToken: true);
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        PersistObjectStore store = file.Store(run, decryptor);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(store.OpenEncryptionSession);

        Assert.AreEqual("PS3208", exception.Code.Value);
        Assert.AreEqual(0, decryptor.Calls.Count);
        _ = Assert.ThrowsExactly<CorruptDocumentException>(() => store.TryGet(2, PersistObjectRecordKind.Slide, out _));
    }

    [TestMethod]
    public void OpenEncryptionSession_SessionReferenceToAnotherKind_IsDamagedWithPS3208AndPS2203()
    {
        using var run = new Run();
        using var password = SecretValue.FromChars(Password.AsSpan());
        var b = new StreamBuilder();
        int document = b.Encrypted(1, RecordBytes(DocumentType, 0xF, []));
        int notSession = b.Plain(RecordBytes(NotesType, 0xF, []));
        int directory = b.Directory((1, document), (3, notSession));
        int edit = b.UserEdit(directory, 0, 3);
        var reader = new RecordReader(new ReadOnlySequence<byte>(b.ToArray()), run.Reporter, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(PersistDirectory.TryBuild(reader, edit, true, run.Reporter, null, CancellationToken.None, out PersistDirectory? built, out _));
        FakeDecryptor decryptor = run.Decryptor(WithPassword(password));
        var store = new PersistObjectStore(reader, built!, run.Reporter, decryptor);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(store.OpenEncryptionSession);

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps2203Ps3208, run.Codes);
        Assert.AreEqual(0, decryptor.Calls.Count);
    }

    // ------------------------------------------------------------------ the number of user edits

    [TestMethod]
    public void UserEditCount_IsTheNumberOfEditsTheChainHolds()
    {
        using var run = new Run();
        Assert.AreEqual(1, new EncryptedFile(run).Store(run, decryptor: null).UserEditCount);
        Assert.AreEqual(3, new EncryptedFile(run, extraEdits: 2).Store(run, decryptor: null).UserEditCount);
    }

    [TestMethod]
    public void Constructor_InvalidLimits_Throw()
    {
        using var run = new Run();
        var file = new EncryptedFile(run);

        _ = Assert.ThrowsExactly<ArgumentException>(() => new PersistObjectStore(file.Reader, file.Directory, run.Reporter, null, new PptLimits { MaxRecordCount = 0 }));
    }
}
