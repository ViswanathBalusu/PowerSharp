// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests of <see cref="PptPersistDecryptor"/> (T32.02.03, FR-SEC-074, FR-SEC-075): persist objects are decrypted with the key of their persist identifier
/// from their first byte, the <c>Pictures</c> stream field by field with the key of block 0, and an encrypted PPT loads to the same model as its
/// unencrypted twin. The persist-object and picture vectors are literals computed by an independent Python program (hashlib and a separate RC4 that
/// reproduces RFC 6229) that follows [MS-OFFCRYPTO] 2.3.5.2 and [MS-PPT] CryptSession10Container; the encrypted twins of the model tests are made by
/// the written-out reference cipher of this file, which is itself checked against those literals. No PowerPoint-written encrypted file is in the repository,
/// so the picture layout (which the standard states in words only) is verified against the reference implementation and not against Office.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-074")]
[Requirement("FR-SEC-075")]
public sealed class PptPersistDecryptorTests
{
    private const string Password = "p\u00e4ssw\u00f6rd\u20ac";
    private const ushort SlideListType = 0x0FF0;
    private const ushort PersistDirectoryType = 0x1772;
    private const ushort UserEditType = 0x0FF5;
    private const ushort CryptSessionType = 0x2F14;

    private static readonly byte[] s_salt = [.. Enumerable.Range(0x10, 16).Select(static i => (byte)i)];
    private static readonly string[] s_ps3201 = ["PS3201"];

    private sealed record PersistVector(int Bits, uint PersistId, string Plain, string Cipher);

    private static readonly PersistVector[] s_persistVectors =
    [
        new(40, 2u, "0f00ee03250000003e454c535a61686f777e858c939aa1a8b0b7bec5ccd3dae1e9f0f7fe050c131a222930373e", "ada6a1e4d83e36b39ba0058d853bb525e1cd0b9db7b65d64e3ed48c4fc89dbbd03d1b33bbdd0bbc59bc8fa6614"),
        new(40, 7u, "0f00ee0325000000d9e0e7eef5fc030a121920272e353c434b525960676e757c848b9299a0a7aeb5bdc4cbd2d9", "6886affff6fe6891f2f86a2f8479453ea1697d988a71b71212ddb9900bc9887c2bb4b013a014f3cac6a09cc68f"),
        new(40, 66051u, "0f00ee03250000005d646b727980878e969da4abb2b9c0c7cfd6dde4ebf2f900080f161d242b323941484f565d", "9e06b2d9f23e337e8b057a7c6d50fa169a456321e5822b9ece01213c26b5abee93d5544626dfa5e645dd6f4bcf"),
        new(128, 2u, "0f00ee03250000003e454c535a61686f777e858c939aa1a8b0b7bec5ccd3dae1e9f0f7fe050c131a222930373e", "b9a6f76ab41ea05b12f2e98f9a4bf69506ce945ed2c745027e7a528d4a38041bab739d85cec5c626720d7be699"),
        new(128, 7u, "0f00ee0325000000d9e0e7eef5fc030a121920272e353c434b525960676e757c848b9299a0a7aeb5bdc4cbd2d9", "126a53536ab41ad6db974d2a9fb57a3a0fc5fe224c21e8352754902cfb792c18512f6cff563b271c332cc2f16c"),
        new(128, 66051u, "0f00ee03250000005d646b727980878e969da4abb2b9c0c7cfd6dde4ebf2f900080f161d242b323941484f565d", "e5173153b0b22f8e2b03d2a2e31c227db152aac12c6da436553dde7b9d3b323224fc2442c8f6b4502231a28d0e"),
    ];

    private static readonly int[] s_pictureLengths = [95, 74, 91, 148, 115, 108];

    private const string PicturesPlain =
        "006e1ef0570000001f262d343b424950585f666d747b8289ff3e454c535a61686f777e858c939aa1a8b0b7bec5ccd3dae1e9f0f7fe050c131a222930373e454c535b626970777e858c949ba2a9b0b7bec5cdd4dbe2e9f0f7fe060d141b2229106e1ef0420000005d646b727980878e969da4abb2b9c0c77c838a91989fa6adb5bcc3cad1d8dfe6ff9ba2a9b0b7bec5ccd4dbe2e9f0f7fe050d141b222930373e464d545b626970777fb0461df053000000bac1c8cfd6dde4ebf3fa01080f161d24d9e0e7eef5fc030a121920272e353c43fef8ff060d141b222931383f464d545b626a71787f868d949ba3aab1b8bfc6cdd4dce3eaf1f8ff060d151c232a31383f464e55403d1af08c000000363d444b525960676f767d848b9299a0555c636a71787f868e959ca3aab1b8bfc7ced5dce3eaf1f800070e151c232a313940747b828990979ea5adb4bbc2c9d0d7dee6edf4fb020910171f262d343b424950585f666d747b828991989fa6adb4bbc2cad1d8dfe6edf4fb030a11181f262d343c434a51585f666d757c838a91989fa6aeb5bcc3cad1d8dfe7ee70211bf06b000000939aa1a8afb6bdc4ccd3dae1e8eff6fdb2b9c0c7ced5dce3ebf2f900070e151cd1d8dfe6edf4fb020a11181f262d343b434a51585f666d747c838a91989fa6adb5bcf0f7fe050c131a212930373e454c535a626970777e858c939ba2a9b0b7bec5ccd4dbe2e9f0f7fe050d620007f0640000000606171e252c333a414850575e656c737a81ff00320000000100000000000000000e00007000690063002e0070006e006700006e1ef02a0000000f161d242b323940484f565d646b7279ff2e353c434a51585f676e757c838a9198a0a7aeb5bcc3cad1d9";

    private const string Pictures40Cipher =
        "9777b07a2c26b09e883f83be4064f9cec7f34b0415b773b268a95ce2d92147d8f1e8d2a8e5f25650939a8b3808fef738b7c40b4ca934fca9e3fe57cc271a7f6b38f53020021bf97c0a12f3d1dd173abf312ccef3c43953bc351dc5f4ec97c58777b07a3926b09eca7dc5f802a63710093189c2d37531fceb9a241be3b916332a10eea3b0142edd680cbb073acc9875524b77cf80913b0f3e27289def1b14d5686bb6ef0c5399ca8ea3275fb37a2826b09e2dd86645adfb54756c562c616edaec1f4ef949648edab3948db50d4e4ff9cd78696fe6a8876f3d92b7ae94122f2c98aa59404dfeb2b4a976cd8e510aef8e36772d009d16e1dcc52166bb4e6a585dbfc6c0c83dd724b47af726b09ea124eac1297fd0f9f0da50edea5e689bc245cde00a5ecf181139b1cacb7d4984edf25311d1ce13ae2dfcb5422dd390c8e53ee3622c03ebb12e3b321896aba81c26e5ccd17236302df24132dd96630ab2f3a984219a7d5041a5e23fcad6d4c13342444cb9abab4160f50fe210393ecf8566ff278baaa6edb3740fcab95259c6a281fff43cc22fb343f849a57ce738b57a1026b09e04830f22d4900d5a537ff788892307c625a06e4db5f36c7d745ed46966c2e42746c1716c96d24b9c95bd357647e1c5006976d7956d428f22517831c6a96f1c5469c267ee508f7735aabfb69c1a572480a2614855f6ba4ca16ec5b65912e7864e7f3508a51ef9d4cdd96ea3f519a97a1f26b09e919180078ba6481cf1d6cffb730c0dbf8bba6819a519ae8a9619ae8a9719ae8a97999797e719c78a18269e9eefac436906cc9777b07a5126b09e980fb3ae501489ded7e37b3405a7834268b92c92c93177e8c1f8c25815e24660a38a9b28788ee72887f4";

    private const string Pictures128Cipher =
        "ef8976a72d29b06ef0c14563416bf93ef7aa4c2c399f62e210d1a224042048d801d88bafcdde7e41c31423d9e3a39c529c66d5283a67d623a0c7ccb8f56ca434daec47c00f14886e7c49c736b7c0fd6627bdc0e3b5aa1549a5e9448a16b3a9ff8976a73829b06eb283032503a937e039688eeaff5d20ac9364e2c6e2b616c31a49e98b9c3c3f8d107445c1e7cd9775a27b2ec8a8bd131e6ea9807c04467fbf43c9688b9f00b340cd9a5fa175a72929b06e5526a098acf454855c0f2b4942f2fd4f36078fb98fd5b364bdec0a6663d1dc281117186e5a6e3292479ecd150700b0bb09cee51f59e9c21ce62c8f6e7cdd1cfd6e39066233aa1e7e84a2398a5552ced4b69309afda72a7f629b06ed9da2c1c2870d009c08357c5c67679cbbabb0b3d0b51cfe82160b6e2e75558d4635ab2fa8ca579858f22d1d17ef91a8bdca59b9ceadeeabe2ecb02419183843437b5427993dd6d46986a9003f2f0599879eabdbaeeaf269afa0026bd36d9ce425032178d4cc196a72c19731e294f5cc3936fd30ad45cc9dfcd93913d48d4563d3e2b868bf94b03f46d74429a9fc673a71129b06e7c7dc9ffd59f0daa6326f0a0a50b16965d5ea890b4fc6c8d4407d3414aeaf5773e3fb7b197dd4b6ca5e4325e6bc9d450e7de367e3029e509f3a65555fa45961750591f109652763aaa4f86c51d7f08a8b331c6fd175111ca04ee14877674d564f576313e6a2ba216868cba8de76fa71e29b06ee9e9f8f94d7b4913f126ffa2742421979aea10e7dde76857eee76857efe76857efe1efef9fe7015719299e6edff544412ae4ef8976a75029b06ee0f17573511b892ee7ba7c1c298f921210c1d254143078e831c89b5f3dce6e71f30433c993d38c42ac56";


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

    private static byte[] BlockKey(uint block, int bits)
    {
        byte[] h0 = Sha1([.. s_salt, .. Encoding.Unicode.GetBytes(Password)]);
        byte[] blockBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(blockBytes, block);
        byte[] digest = Sha1([.. h0, .. blockBytes]);
        byte[] key = digest[..(bits / 8)];
        return bits == 40 ? [.. key, .. new byte[11]] : key;
    }

    private static byte[] EncryptPersist(uint persistId, int bits, byte[] plain)
    {
        return Rc4Reference(BlockKey(persistId, bits), plain);
    }

    // EncryptionVersionInfo 3.2, flags fCryptoAPI, the header (RC4, SHA-1) and the verifier of the password; the key size of the file is as given (0 means 40).
    private static byte[] SessionBody(int keySizeInFile, int bits, uint algorithm = 0x6801)
    {
        byte[] verifier = [.. Enumerable.Range(0, 16).Select(static i => (byte)(i * 13 + 1))];
        byte[] encrypted = Rc4Reference(BlockKey(0, bits), [.. verifier, .. Sha1(verifier)]);
        byte[] csp = Encoding.Unicode.GetBytes("Microsoft Enhanced Cryptographic Provider v1.0\0");
        var body = new List<byte>();
        body.AddRange(PptRecords.U32(0x0002_0003, 0x04, (uint)(32 + csp.Length)));
        body.AddRange(PptRecords.U32(0x04, 0, algorithm, 0x8004, (uint)keySizeInFile, 1, 0, 0));
        body.AddRange(csp);
        body.AddRange(PptRecords.U32(16));
        body.AddRange(s_salt);
        body.AddRange(encrypted[..16]);
        body.AddRange(PptRecords.U32(20));
        body.AddRange(encrypted[16..]);
        return [.. body];
    }

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    private static PptEncryptionSession SessionOf(byte[] body)
    {
        EncryptedContainerInfo scheme = EncryptedContainerDetector.ClassifyCryptSession(3, 2, 0x04);
        return new PptEncryptionSession(3, 0, new ReadOnlySequence<byte>(body), scheme);
    }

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

        public PptPersistDecryptor Open(int keySizeInFile, int bits, string? password = Password)
        {
            using var holder = new LoadOptionsHolder(password);
            var decryptor = new PptPersistDecryptor(holder.Options, Scope);
            try
            {
                decryptor.OpenSession(SessionOf(SessionBody(keySizeInFile, bits)));
                return decryptor;
            }
            catch
            {
                decryptor.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ------------------------------------------------------------------ the reference itself

    [TestMethod]
    public void Reference_MatchesThePythonVectors()
    {
        foreach (PersistVector vector in s_persistVectors)
        {
            CollectionAssert.AreEqual(Hex(vector.Cipher), EncryptPersist(vector.PersistId, vector.Bits, Hex(vector.Plain)), $"{vector.Bits} bits, id {vector.PersistId}");
        }
    }

    // ------------------------------------------------------------------ persist objects (FR-SEC-074)

    [TestMethod]
    public void DecryptPersistObject_MatchesTheReferenceForEveryIdentifierAndKeySize()
    {
        foreach (int bits in new[] { 40, 128 })
        {
            using var run = new Run();
            using PptPersistDecryptor decryptor = run.Open(bits == 40 ? 0 : bits, bits);
            foreach (PersistVector vector in s_persistVectors.Where(v => v.Bits == bits))
            {
                ReadOnlyMemory<byte> plain = decryptor.DecryptPersistObject(vector.PersistId, new ReadOnlySequence<byte>(Hex(vector.Cipher)));

                CollectionAssert.AreEqual(Hex(vector.Plain), plain.ToArray(), $"{bits} bits, id {vector.PersistId}");
            }
        }
    }

    [TestMethod]
    public void DecryptPersistObject_TakesTheBlockNumberFromThePersistIdentifier()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        PersistVector vector = s_persistVectors.First(v => v.Bits == 128 && v.PersistId == 7);

        byte[] right = decryptor.DecryptPersistObject(7, new ReadOnlySequence<byte>(Hex(vector.Cipher))).ToArray();
        byte[] otherId = decryptor.DecryptPersistObject(8, new ReadOnlySequence<byte>(Hex(vector.Cipher))).ToArray();

        CollectionAssert.AreEqual(Hex(vector.Plain), right);
        Assert.AreNotEqual(Convert.ToHexString(right), Convert.ToHexString(otherId));
    }

    [TestMethod]
    public void DecryptPersistObject_ReturnsOnlyTheRecordAndNotTheBytesThatFollowIt()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        PersistVector vector = s_persistVectors.First(v => v.Bits == 128 && v.PersistId == 2);
        byte[] stream = [.. Hex(vector.Cipher), .. new byte[100]];

        ReadOnlyMemory<byte> plain = decryptor.DecryptPersistObject(2, new ReadOnlySequence<byte>(stream));

        CollectionAssert.AreEqual(Hex(vector.Plain), plain.ToArray());
    }

    [TestMethod]
    public void DecryptPersistObject_InSeveralSegments_GivesTheSamePlaintext()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        PersistVector vector = s_persistVectors.First(v => v.Bits == 128 && v.PersistId == 0x00010203);
        byte[] cipher = Hex(vector.Cipher);

        ReadOnlyMemory<byte> plain = decryptor.DecryptPersistObject(vector.PersistId, Segments(cipher, 3, 9));

        CollectionAssert.AreEqual(Hex(vector.Plain), plain.ToArray());
    }

    [TestMethod]
    public void DecryptPersistObject_HeaderThatStatesMoreThanTheStreamHolds_GivesTheBytesThatExist()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        byte[] plain = PptRecords.Record(0x03EE, 0xF, 0, new byte[10]);
        BinaryPrimitives.WriteUInt32LittleEndian(plain.AsSpan(4), 0xFFFF_FFF0);

        ReadOnlyMemory<byte> result = decryptor.DecryptPersistObject(5, new ReadOnlySequence<byte>(EncryptPersist(5, 128, plain)));

        CollectionAssert.AreEqual(plain, result.ToArray());
    }

    [TestMethod]
    public void DecryptPersistObject_FewerThanEightBytes_DecryptsWhatExists()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        byte[] plain = [1, 2, 3, 4, 5];

        ReadOnlyMemory<byte> result = decryptor.DecryptPersistObject(9, new ReadOnlySequence<byte>(EncryptPersist(9, 128, plain)));

        CollectionAssert.AreEqual(plain, result.ToArray());
        Assert.AreEqual(0, decryptor.DecryptPersistObject(9, ReadOnlySequence<byte>.Empty).Length);
    }

    // ------------------------------------------------------------------ pictures (FR-SEC-075)

    [TestMethod]
    public void DecryptPicturesStream_MatchesTheReferenceForBothKeySizes()
    {
        foreach (int bits in new[] { 40, 128 })
        {
            using var run = new Run();
            using PptPersistDecryptor decryptor = run.Open(bits == 40 ? 0 : bits, bits);
            string cipher = bits == 40 ? Pictures40Cipher : Pictures128Cipher;

            byte[] plain = decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(Hex(cipher)));

            CollectionAssert.AreEqual(Hex(PicturesPlain), plain, $"{bits} bits");
        }
    }

    [TestMethod]
    public void DecryptPictureRecord_AtEachOffset_GivesThatRecordAndNothingElse()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        byte[] cipher = Hex(Pictures128Cipher);
        byte[] plain = Hex(PicturesPlain);
        int offset = 0;
        foreach (int length in s_pictureLengths)
        {
            ReadOnlyMemory<byte> record = decryptor.DecryptPictureRecord(new ReadOnlySequence<byte>(cipher.AsMemory(offset)));

            CollectionAssert.AreEqual(plain[offset..(offset + length)], record.ToArray(), $"record at {offset}");
            offset += length;
        }

        Assert.AreEqual(plain.Length, offset);
    }

    [TestMethod]
    public void DecryptPicturesStream_InSeveralSegments_GivesTheSamePlaintext()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);

        byte[] plain = decryptor.DecryptPicturesStream(Segments(Hex(Pictures128Cipher), 7, 100, 300));

        CollectionAssert.AreEqual(Hex(PicturesPlain), plain);
    }

    [TestMethod]
    public void DecryptPicturesStream_AnUnrecognizedRecord_StopsTheWalkAndLeavesTheRestAsStored()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        byte[] first = Hex(PicturesPlain)[..s_pictureLengths[0]];
        byte[] firstCipher = Hex(Pictures128Cipher)[..s_pictureLengths[0]];
        byte[] stray = [0x00, 0x00, 0x34, 0x12, 0x04, 0x00, 0x00, 0x00, 1, 2, 3, 4];   // stored bytes that do not decrypt to an FBSE or a blip header
        byte[] tail = [.. firstCipher, .. stray, .. new byte[3]];

        byte[] result = decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(tail));

        CollectionAssert.AreEqual(first, result[..first.Length]);
        CollectionAssert.AreEqual(tail[firstCipher.Length..], result[firstCipher.Length..], "the unrecognized record and what follows are returned as stored");
        Assert.AreEqual(tail.Length, result.Length);
        Assert.AreEqual(0, decryptor.DecryptPictureRecord(new ReadOnlySequence<byte>(stray)).Length);
    }

    [TestMethod]
    public void DecryptPicturesStream_ARecordThatStatesMoreThanTheStreamHolds_IsDecryptedAsFarAsItGoes()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);
        byte[] cipher = Hex(Pictures128Cipher);
        byte[] plain = Hex(PicturesPlain);
        int cut = s_pictureLengths[0] - 20;

        byte[] result = decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(cipher.AsMemory(0, cut)));

        CollectionAssert.AreEqual(plain[..cut], result);
    }

    [TestMethod]
    public void DecryptPicturesStream_EmptyAndShortStreams_AreReturnedAsTheyAre()
    {
        using var run = new Run();
        using PptPersistDecryptor decryptor = run.Open(128, 128);

        Assert.AreEqual(0, decryptor.DecryptPicturesStream(ReadOnlySequence<byte>.Empty).Length);
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3 }, decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(new byte[] { 1, 2, 3 })));
        Assert.AreEqual(0, decryptor.DecryptPictureRecord(new ReadOnlySequence<byte>(new byte[] { 1, 2, 3 })).Length);
    }

    // ------------------------------------------------------------------ the session

    [TestMethod]
    public void OpenSession_RightPassword_OpensAndReportsPS3201()
    {
        using var run = new Run();

        using PptPersistDecryptor decryptor = run.Open(128, 128);

        Assert.IsTrue(decryptor.IsSessionOpen);
        CollectionAssert.AreEqual(s_ps3201, run.Codes);
    }

    [TestMethod]
    public void OpenSession_WrongPassword_ThrowsInvalidPasswordExceptionAndNothingIsDecrypted()
    {
        using var run = new Run();

        InvalidPasswordException exception = Assert.ThrowsExactly<InvalidPasswordException>(() => run.Open(128, 128, "not the password"));

        Assert.DoesNotContain("not the password", exception.Message, StringComparison.Ordinal);
        using var holder = new LoadOptionsHolder("x");
        using var decryptor = new PptPersistDecryptor(holder.Options, run.Scope);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => decryptor.DecryptPersistObject(2, new ReadOnlySequence<byte>(new byte[8])));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => decryptor.DecryptPicturesStream(new ReadOnlySequence<byte>(new byte[8])));
        Assert.IsFalse(decryptor.IsSessionOpen);
    }

    [TestMethod]
    public void OpenSession_NoPassword_ThrowsEncryptedDocumentException()
    {
        using var run = new Run();

        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => run.Open(128, 128, password: null));
    }

    [TestMethod]
    public void OpenSession_PasswordFromTheProvider_Opens()
    {
        using var run = new Run();
        var options = new LoadOptions { PasswordProvider = _ => SecretValue.FromChars(Password.AsSpan()) };
        using var decryptor = new PptPersistDecryptor(options, run.Scope);

        decryptor.OpenSession(SessionOf(SessionBody(128, 128)));

        Assert.IsTrue(decryptor.IsSessionOpen);
    }

    [TestMethod]
    public void OpenSession_AnAlgorithmThatIsNotRc4_IsRejectedWithPS3207_AndADamagedHeaderWithPS3208()
    {
        using var run = new Run();
        using var holder = new LoadOptionsHolder(Password);
        using var decryptor = new PptPersistDecryptor(holder.Options, run.Scope);

        UnsupportedFormatException unsupported = Assert.ThrowsExactly<UnsupportedFormatException>(() => decryptor.OpenSession(SessionOf(SessionBody(128, 128, algorithm: 0x660E))));
        CorruptDocumentException damaged = Assert.ThrowsExactly<CorruptDocumentException>(() => decryptor.OpenSession(SessionOf(SessionBody(128, 128)[..20])));

        Assert.AreEqual("PS3207", unsupported.Code.Value);
        Assert.AreEqual("PS3208", damaged.Code.Value);
    }

    [TestMethod]
    public void Dispose_ClearsTheSession_AndTheDecryptorRefusesToWork()
    {
        using var run = new Run();
        PptPersistDecryptor decryptor = run.Open(128, 128);

        decryptor.Dispose();
        decryptor.Dispose();

        Assert.IsFalse(decryptor.IsSessionOpen);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => decryptor.DecryptPersistObject(2, new ReadOnlySequence<byte>(new byte[8])));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => decryptor.OpenSession(SessionOf(SessionBody(128, 128))));
    }

    // ------------------------------------------------------------------ encrypted fixtures load to the model of their unencrypted twins

    private const ushort SlidesInstance = 0;
    private const ushort MastersInstance = 1;
    private const ushort NotesInstance = 2;

    private static byte[] PersistAtom(uint persistIdRef, uint id)
    {
        return PptRecords.Atom(PptRecords.SlidePersistAtomType, PptRecords.U32(persistIdRef, 0, 0, id, 0));
    }

    private static byte[] SlideObject(uint masterIdRef, uint notesIdRef)
    {
        return PptRecords.Container(PptRecords.SlideType, 0, PptRecords.Atom(PptRecords.SlideAtomType, PptRecords.U32(1, 0, 0, masterIdRef, notesIdRef, 0)));
    }

    private static byte[] NotesObject(uint slideIdRef)
    {
        return PptRecords.Container(PptRecords.NotesType, 0, PptRecords.Atom(PptRecords.NotesAtomType, PptRecords.U32(slideIdRef, 0)));
    }

    private static byte[] MasterObject(string name)
    {
        return PptRecords.Container(PptRecords.MainMasterType, 0, PptRecords.CString(0, name));
    }

    private static byte[] List(ushort instance, params byte[][] children)
    {
        return PptRecords.Container(SlideListType, instance, children);
    }

    // The objects of the deck: the document (1), two slides (3, 4), a master (10), the notes of the first slide (20) and, when encrypted, the session (30).
    private static byte[] DeckStream(int bits, bool encrypted, out int editOffset)
    {
        (uint Id, byte[] Record)[] objects =
        [
            (1, PptRecords.Container(
                PptRecords.DocumentType,
                0,
                List(MastersInstance, PersistAtom(10, 0x80000000)),
                List(SlidesInstance, PersistAtom(4, 257), PersistAtom(3, 256)),
                List(NotesInstance, PersistAtom(20, 0)))),
            (3, SlideObject(0x80000000, 20)),
            (4, SlideObject(0x80000000, 0)),
            (10, MasterObject("master of the deck")),
            (20, NotesObject(256)),
        ];
        var stream = new List<byte>();
        var entries = new List<byte>();
        foreach ((uint id, byte[] record) in objects)
        {
            entries.AddRange(PptRecords.U32(id | (1u << 20), (uint)stream.Count));
            stream.AddRange(encrypted ? EncryptPersist(id, bits, record) : record);
        }

        if (encrypted)
        {
            entries.AddRange(PptRecords.U32(30 | (1u << 20), (uint)stream.Count));
            stream.AddRange(PptRecords.Record(CryptSessionType, 0, 0, SessionBody(bits == 40 ? 0 : bits, bits)));
        }

        int directoryOffset = stream.Count;
        stream.AddRange(PptRecords.Record(PersistDirectoryType, 0, 0, [.. entries]));
        editOffset = stream.Count;
        byte[] edit = new byte[encrypted ? 0x20 : 0x1C];
        edit[7] = 3;
        BinaryPrimitives.WriteUInt32LittleEndian(edit.AsSpan(12), (uint)directoryOffset);
        BinaryPrimitives.WriteUInt32LittleEndian(edit.AsSpan(16), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(edit.AsSpan(20), 31);
        if (encrypted)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(edit.AsSpan(28), 30);
        }

        stream.AddRange(PptRecords.Record(UserEditType, 0, 0, edit));
        return [.. stream];
    }

    private sealed record Deck(
        string[] Slides,
        string[] Notes,
        string MasterName,
        string[] Codes);

    private static Deck ReadDeck(byte[] stream, int editOffset, bool encrypted, Run run, IPptPersistDecryptor? decryptor)
    {
        var reader = new RecordReader(new ReadOnlySequence<byte>(stream), run.Scope.Diagnostics, PptStreamSet.PowerPointDocumentName);
        Assert.IsTrue(
            PersistDirectory.TryBuild(reader, editOffset, encrypted, run.Scope.Diagnostics, null, CancellationToken.None, out PersistDirectory? directory, out PersistDirectoryError error),
            error.ToString());
        var store = new PersistObjectStore(reader, directory!, run.Scope.Diagnostics, decryptor);
        Assert.AreEqual(encrypted, store.IsEncrypted);
        Assert.IsTrue(SlideListReader.TryRead(store, run.Scope.Diagnostics, out SlideLists? lists));
        string[] slides =
        [
            .. lists!.Slides.Select(static s => $"{s.Index}:{s.PersistIdRef}:{s.SlideId}:{s.MasterIdRef}:{s.NotesIdRef}:{s.TextCount}"),
        ];
        string[] notes = [.. lists.Notes.Select(static n => $"{n.PersistIdRef}:{n.SlideIdRef}")];
        Assert.AreEqual(PersistLookupStatus.Found, store.TryGet(10, PersistObjectRecordKind.MainMaster, out PersistObject master));
        RecordReader.RecordWalk children = master.Reader.Children(master.Record);
        Assert.IsTrue(children.MoveNext());
        string masterName = Encoding.Unicode.GetString(master.Reader.Body(children.Current).ToArray());
        return new Deck(slides, notes, masterName, run.Codes);
    }

    [TestMethod]
    public void Load_EncryptedFixtures_GiveTheModelOfTheirUnencryptedTwins()
    {
        foreach (int bits in new[] { 40, 56, 128 })
        {
            using var plainRun = new Run();
            byte[] plainStream = DeckStream(bits, encrypted: false, out int plainEdit);
            Deck plain = ReadDeck(plainStream, plainEdit, encrypted: false, plainRun, decryptor: null);

            using var encryptedRun = new Run();
            byte[] encryptedStream = DeckStream(bits, encrypted: true, out int encryptedEdit);
            using var options = new LoadOptionsHolder(Password);
            using var decryptor = new PptPersistDecryptor(options.Options, encryptedRun.Scope);
            Deck decrypted = ReadDeck(encryptedStream, encryptedEdit, encrypted: true, encryptedRun, decryptor);

            Assert.AreEqual(2, plain.Slides.Length, $"{bits} bits");
            CollectionAssert.AreEqual(plain.Slides, decrypted.Slides, $"{bits} bits slides");
            CollectionAssert.AreEqual(plain.Notes, decrypted.Notes, $"{bits} bits notes");
            Assert.AreEqual("master of the deck", plain.MasterName);
            Assert.AreEqual(plain.MasterName, decrypted.MasterName, $"{bits} bits master");
            CollectionAssert.AreEqual(Array.Empty<string>(), plain.Codes, $"{bits} bits plain");
            CollectionAssert.AreEqual(s_ps3201, decrypted.Codes, $"{bits} bits encrypted");
            Assert.IsTrue(decryptor.IsSessionOpen);
        }
    }

    [TestMethod]
    public void Load_EncryptedFixtureWithAWrongPassword_FailsBeforeAnyObjectIsRead()
    {
        using var run = new Run();
        byte[] stream = DeckStream(128, encrypted: true, out int edit);
        using var options = new LoadOptionsHolder("not the password");
        using var decryptor = new PptPersistDecryptor(options.Options, run.Scope);

        _ = Assert.ThrowsExactly<InvalidPasswordException>(() => ReadDeck(stream, edit, encrypted: true, run, decryptor));

        Assert.IsFalse(decryptor.IsSessionOpen);
    }

    private sealed class LoadOptionsHolder : IDisposable
    {
        private readonly SecretValue? _secret;

        public LoadOptionsHolder(string? password)
        {
            _secret = password is null ? null : SecretValue.FromChars(password.AsSpan());
            Options = new LoadOptions { Password = _secret };
        }

        public LoadOptions Options { get; }

        public void Dispose()
        {
            _secret?.Dispose();
        }
    }

    // ------------------------------------------------------------------ the verifier in EncryptionServices.BuiltIn

    private static byte[] PptFile(int bits, bool withSession)
    {
        byte[] document = DeckStream(bits, withSession, out int editOffset);
        byte[] currentUser = new byte[32];
        BinaryPrimitives.WriteUInt16LittleEndian(currentUser.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(4), 24);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(12), 0xF3D1C4DF);
        BinaryPrimitives.WriteUInt32LittleEndian(currentUser.AsSpan(16), (uint)editOffset);
        BinaryPrimitives.WriteUInt16LittleEndian(currentUser.AsSpan(22), 0x03F4);
        currentUser[24] = 3;
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", document);
        builder.Root.AddStream("Current User", currentUser);
        return builder.Build();
    }

    [TestMethod]
    public void CheckPassword_BuiltInServices_VerifyTheSessionOfAnEncryptedPpt()
    {
        foreach (int bits in new[] { 40, 128 })
        {
            using var run = new Run();
            using var stream = new MemoryStream(PptFile(bits, withSession: true));

            Assert.IsTrue(SecurityInspector.CheckPassword(stream, run.Scope, "deck.ppt", Password), $"{bits} right");
            Assert.IsFalse(SecurityInspector.CheckPassword(stream, run.Scope, "deck.ppt", "not the password"), $"{bits} wrong");
            Assert.AreEqual(0L, stream.Position);
            Assert.Contains("PS3201", run.Codes, $"{bits} codes");
        }
    }

    [TestMethod]
    public void CheckPassword_BuiltInServices_AnEncryptedPptWithoutASessionIsCorrupt()
    {
        using var run = new Run();
        using var stream = new MemoryStream(PptFile(128, withSession: false));

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => SecurityInspector.CheckPassword(stream, run.Scope, "deck.ppt", Password));

        Assert.AreEqual("PS3208", exception.Code.Value);
    }
    private static ReadOnlySequence<byte> Segments(byte[] data, params int[] cuts)
    {
        var parts = new ReadOnlyMemory<byte>[cuts.Length + 1];
        int start = 0;
        for (int i = 0; i < cuts.Length; i++)
        {
            parts[i] = data.AsMemory(start, cuts[i]);
            start += cuts[i];
        }

        parts[^1] = data.AsMemory(start);
        var first = new SegmentNode(parts[0]);
        SegmentNode last = first;
        for (int i = 1; i < parts.Length; i++)
        {
            last = last.Append(parts[i]);
        }

        return new ReadOnlySequence<byte>(first, 0, last, last.Memory.Length);
    }

    private sealed class SegmentNode : ReadOnlySequenceSegment<byte>
    {
        public SegmentNode(ReadOnlyMemory<byte> memory)
        {
            Memory = memory;
        }

        public SegmentNode Append(ReadOnlyMemory<byte> memory)
        {
            var next = new SegmentNode(memory) { RunningIndex = RunningIndex + Memory.Length };
            Next = next;
            return next;
        }
    }
}
