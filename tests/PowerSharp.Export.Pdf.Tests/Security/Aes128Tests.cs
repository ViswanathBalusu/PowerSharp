// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the AES-128 crypt filter of revision 4 (T27.18.02): the per-object keys with the <c>sAlT</c> suffix, AES-CBC with a random
/// initialization vector and PKCS#7 padding, and the revision 2 to 4 encryption dictionary with its <c>/CF</c> entry. Expected values come
/// from a separate implementation: Python <c>hashlib</c> MD5 for the object keys, the <c>cryptography</c> package's AES-CBC with its
/// PKCS#7 padder for the ciphertexts, and the published vector of NIST SP 800-38A section F.2.1 (CBC-AES128.Encrypt). The decrypt
/// checks use the platform's <see cref="Aes"/> directly, not the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class Aes128Tests
{
    private static readonly byte[] s_fileKey = Convert.FromHexString("00112233445566778899AABBCCDDEEFF");
    private static readonly byte[] s_iv = Convert.FromHexString("0F0E0D0C0B0A09080706050403020100");

    private static readonly byte[] s_quickFox = Encoding.ASCII.GetBytes("The quick brown fox jumps over the lazy dog");

    private static SecurityRandom FixedIv(byte[] iv)
    {
        return new SecurityRandom(destination => iv.AsSpan(0, destination.Length).CopyTo(destination));
    }

    private static byte[] ObjectKey(int objectNumber, int generation, bool aes)
    {
        using SecurityMd5 md5 = new();
        return StandardSecurityR2R4.DeriveObjectKey(md5, s_fileKey, objectNumber, generation, aes);
    }

    private static byte[] Decrypt(byte[] key, byte[] encrypted)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(encrypted.AsSpan(16), encrypted.AsSpan(0, 16), PaddingMode.PKCS7);
    }

    // ---- Per-object keys -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-370")]
    [DataRow(1, 0, "ADB9B933E5241E6FFF1977ED96CF36AD", "A627FD6005C994DA58066EA37C3494ED")]
    [DataRow(5, 0, "8A7C696AF163153648C9545B19345CFA", "B6EC88496C99D93AAD6680C89E3C7056")]
    [DataRow(12, 0, "3A72F5681631723C90F3383D21FA4583", "93AC623C0F57EADB34762188BE4C410F")]
    [DataRow(7, 0, "78A3A986FFCA4626242D45D28A9A02AD", "56C22E167858730FD8597F7D2EEEA5BD")]
    [DataRow(66051, 1029, "0B64F07A3F4004810CAC78B7AD577C96", "BB1D66C98CE8B41EE98AF284BC563DFE")]
    public void ObjectKey_with_AES_appends_sAlT_and_is_16_bytes(int objectNumber, int generation, string aesKey, string rc4Key)
    {
        Assert.AreEqual(aesKey, Convert.ToHexString(ObjectKey(objectNumber, generation, aes: true)));
        Assert.AreEqual(rc4Key, Convert.ToHexString(ObjectKey(objectNumber, generation, aes: false)));
    }

    // ---- AES-128-CBC -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_matches_the_nist_cbc_aes128_vector_followed_by_one_padding_block()
    {
        byte[] key = Convert.FromHexString("2B7E151628AED2A6ABF7158809CF4F3C");
        byte[] iv = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");
        byte[] plain = Convert.FromHexString(
            "6BC1BEE22E409F96E93D7E117393172AAE2D8A571E03AC9C9EB76FAC45AF8E5130C81C46A35CE411E5FBC1191A0A52EFF69F2445DF4F9B17AD2B417BE66C3710");
        using AesCbc cipher = new();
        byte[] encrypted = new byte[AesCbc.EncryptedLength(plain.Length)];

        int written = cipher.Encrypt(key, plain, FixedIv(iv), encrypted);

        Assert.AreEqual(encrypted.Length, written);
        Assert.AreEqual(
            "000102030405060708090A0B0C0D0E0F" +
            "7649ABAC8119B246CEE98E9B12E9197D5086CB9B507219EE95DB113A917678B273BED6B8E3C1743B7116E69E222295163FF1CAA1681FAC09120ECA307586E1A7" +
            "8CB82807230E1321D3FAE00D18CC2012",
            Convert.ToHexString(encrypted));
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_with_an_object_key_matches_the_independent_ciphertexts()
    {
        using AesCbc cipher = new();
        byte[] key = ObjectKey(7, 0, aes: true);

        byte[] text = new byte[AesCbc.EncryptedLength(s_quickFox.Length)];
        cipher.Encrypt(key, s_quickFox, FixedIv(s_iv), text);
        byte[] empty = new byte[AesCbc.EncryptedLength(0)];
        cipher.Encrypt(key, [], FixedIv(s_iv), empty);
        byte[] block = new byte[AesCbc.EncryptedLength(16)];
        cipher.Encrypt(key, Convert.FromHexString("000102030405060708090A0B0C0D0E0F"), FixedIv(s_iv), block);

        Assert.AreEqual("0F0E0D0C0B0A090807060504030201008756F883AA457A8FBB0671FBB3E881161271286A0A4978A57110296F4B583F55A707E1C5ECAC356CE014E97A972D89E7", Convert.ToHexString(text));
        Assert.AreEqual("0F0E0D0C0B0A09080706050403020100B66576E8AD84D46BD88342CF30DFE5E0", Convert.ToHexString(empty));
        Assert.AreEqual("0F0E0D0C0B0A090807060504030201005690628EE9745581D811C4A157BE49E2607C3F525FC37599550C8E1108DCD45F", Convert.ToHexString(block));
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_accepts_a_256_bit_key_for_the_revision_6_filter()
    {
        using AesCbc cipher = new();
        byte[] key = new byte[32];
        for (int index = 0; index < key.Length; index++)
        {
            key[index] = (byte)index;
        }

        byte[] encrypted = new byte[AesCbc.EncryptedLength(s_quickFox.Length)];
        cipher.Encrypt(key, s_quickFox, FixedIv(s_iv), encrypted);

        Assert.AreEqual("0F0E0D0C0B0A09080706050403020100925C81EE81FAE7D66040FADE898963245AFEAB7AF7697A0762FE3F72EBFE8A357F559F086177F447D1B11BD60D670C35", Convert.ToHexString(encrypted));
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void EncryptedLength_is_the_iv_plus_the_data_padded_by_one_to_sixteen_bytes()
    {
        Assert.AreEqual(32, AesCbc.EncryptedLength(0));
        Assert.AreEqual(32, AesCbc.EncryptedLength(1));
        Assert.AreEqual(32, AesCbc.EncryptedLength(15));
        Assert.AreEqual(48, AesCbc.EncryptedLength(16));
        Assert.AreEqual(48, AesCbc.EncryptedLength(31));
        Assert.AreEqual(64, AesCbc.EncryptedLength(32));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AesCbc.EncryptedLength(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AesCbc.EncryptedLength(int.MaxValue));
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_round_trips_every_length_and_uses_a_fresh_iv_from_the_platform_generator()
    {
        using AesCbc cipher = new();
        byte[] key = ObjectKey(3, 0, aes: true);
        for (int length = 0; length <= 70; length++)
        {
            byte[] plain = new byte[length];
            for (int index = 0; index < length; index++)
            {
                plain[index] = (byte)((index * 7) + 1);
            }

            byte[] first = new byte[AesCbc.EncryptedLength(length)];
            byte[] second = new byte[first.Length];
            cipher.Encrypt(key, plain, SecurityRandom.Default, first);
            cipher.Encrypt(key, plain, SecurityRandom.Default, second);

            Assert.AreEqual(0, first.Length % 16, $"length {length}");
            CollectionAssert.AreEqual(plain, Decrypt(key, first), $"length {length}");
            CollectionAssert.AreEqual(plain, Decrypt(key, second), $"length {length}");
            Assert.IsFalse(first.AsSpan(0, 16).SequenceEqual(second.AsSpan(0, 16)), $"length {length}: the vector repeated");
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-379")]
    public void Encrypt_with_a_deterministic_source_is_reproducible_and_the_iv_comes_from_it()
    {
        using AesCbc cipher = new();
        byte[] key = ObjectKey(9, 0, aes: true);
        int calls = 0;
        SecurityRandom random = new(destination =>
        {
            calls++;
            destination.Fill(0x5A);
        });

        byte[] first = new byte[AesCbc.EncryptedLength(5)];
        byte[] second = new byte[first.Length];
        cipher.Encrypt(key, [1, 2, 3, 4, 5], random, first);
        cipher.Encrypt(key, [1, 2, 3, 4, 5], random, second);

        Assert.AreEqual(2, calls);
        Assert.IsTrue(random.IsCallerSupplied);
        Assert.IsFalse(SecurityRandom.Default.IsCallerSupplied);
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual("5A5A5A5A5A5A5A5A5A5A5A5A5A5A5A5A", Convert.ToHexString(first.AsSpan(0, 16)));
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_to_a_buffer_writer_appends_the_same_bytes()
    {
        using AesCbc cipher = new();
        byte[] key = ObjectKey(7, 0, aes: true);
        byte[] direct = new byte[AesCbc.EncryptedLength(s_quickFox.Length)];
        cipher.Encrypt(key, s_quickFox, FixedIv(s_iv), direct);
        ArrayBufferWriter<byte> writer = new(initialCapacity: 1);
        writer.GetSpan(1)[0] = 0xEE;
        writer.Advance(1);

        cipher.Encrypt(key, s_quickFox, FixedIv(s_iv), writer);

        Assert.AreEqual(direct.Length + 1, writer.WrittenCount);
        Assert.AreEqual(0xEE, writer.WrittenSpan[0]);
        CollectionAssert.AreEqual(direct, writer.WrittenSpan[1..].ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void Encrypt_rejects_short_destinations_bad_keys_and_missing_arguments()
    {
        using AesCbc cipher = new();
        byte[] key = ObjectKey(7, 0, aes: true);

        Assert.ThrowsExactly<ArgumentException>(() => cipher.Encrypt(key, new byte[16], SecurityRandom.Default, new byte[32]));
        Assert.ThrowsExactly<ArgumentNullException>(() => cipher.Encrypt(key, new byte[1], null!, new byte[32]));
        Assert.ThrowsExactly<ArgumentNullException>(() => cipher.Encrypt(key, new byte[1], SecurityRandom.Default, (IBufferWriter<byte>)null!));
        Assert.ThrowsExactly<ArgumentException>(() => cipher.Encrypt(new byte[15], new byte[1], SecurityRandom.Default, new byte[32]));
    }

    // ---- Per-object encryption through the standard handler's keys -------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-370")]
    public void The_file_key_of_a_revision_4_document_encrypts_an_object_with_the_per_object_key()
    {
        byte[] fileId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");
        StandardSecurityR2R4.Entries entries = StandardSecurityR2R4.Compute(
            revision: 4,
            keyLength: 16,
            userPassword: [],
            ownerPassword: Encoding.ASCII.GetBytes("owner"),
            permissions: -3904,
            firstFileId: fileId);
        using SecurityMd5 md5 = new();
        using AesCbc cipher = new();

        byte[] key = StandardSecurityR2R4.DeriveObjectKey(md5, entries.FileKey, 42, 0, aes: true);
        byte[] encrypted = new byte[AesCbc.EncryptedLength(s_quickFox.Length)];
        cipher.Encrypt(key, s_quickFox, FixedIv(s_iv), encrypted);

        Assert.HasCount(16, entries.FileKey);
        Assert.HasCount(16, key);
        CollectionAssert.AreEqual(s_quickFox, Decrypt(key, encrypted));
        // A different object number gives a different key, so the same data does not decrypt under it.
        byte[] other = StandardSecurityR2R4.DeriveObjectKey(md5, entries.FileKey, 43, 0, aes: true);
        CollectionAssert.AreNotEqual(key, other);
    }

    // ---- The encryption dictionary ---------------------------------------------------------------------------------------------------

    private static string Dictionary(int revision, int keyLength, int permissions, bool encryptMetadata)
    {
        byte[] owner = new byte[32];
        byte[] user = new byte[32];
        for (int index = 0; index < 32; index++)
        {
            owner[index] = (byte)index;
            user[index] = (byte)(0xE0 + index);
        }

        using PooledBufferWriter output = new(initialCapacity: 1);
        StandardSecurityR2R4.WriteEncryptionDictionary(new PdfValueWriter(output), revision, keyLength, owner, user, permissions, encryptMetadata);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    private const string OwnerHex = "000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F";
    private const string UserHex = "E0E1E2E3E4E5E6E7E8E9EAEBECEDEEEFF0F1F2F3F4F5F6F7F8F9FAFBFCFDFEFF";

    [TestMethod]
    [Requirement("FR-PDF-360")]
    [Requirement("SR-PDF-009")]
    public void Revision_4_dictionary_declares_the_AESV2_crypt_filter_with_StmF_and_StrF()
    {
        Assert.AreEqual(
            "<</Filter/Standard/V 4/R 4/Length 128/CF<</StdCF<</CFM/AESV2/Length 16>>>>/StmF/StdCF/StrF/StdCF/O<" + OwnerHex + ">/U<" + UserHex + ">/P -3904>>",
            Dictionary(revision: 4, keyLength: 16, permissions: -3904, encryptMetadata: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    [Requirement("SR-PDF-009")]
    public void Revision_4_writes_EncryptMetadata_only_when_it_is_false()
    {
        Assert.AreEqual(
            "<</Filter/Standard/V 4/R 4/Length 128/CF<</StdCF<</CFM/AESV2/Length 16>>>>/StmF/StdCF/StrF/StdCF/O<" + OwnerHex + ">/U<" + UserHex + ">/P -4/EncryptMetadata false>>",
            Dictionary(revision: 4, keyLength: 16, permissions: -4, encryptMetadata: false));
    }

    [TestMethod]
    [Requirement("FR-PDF-360")]
    [Requirement("FR-PDF-372")]
    public void Revisions_2_and_3_have_no_crypt_filter_and_ignore_EncryptMetadata()
    {
        Assert.AreEqual(
            "<</Filter/Standard/V 2/R 3/Length 128/O<" + OwnerHex + ">/U<" + UserHex + ">/P -3904>>",
            Dictionary(revision: 3, keyLength: 16, permissions: -3904, encryptMetadata: false));
        Assert.AreEqual(
            "<</Filter/Standard/V 1/R 2/Length 40/O<" + OwnerHex + ">/U<" + UserHex + ">/P -64>>",
            Dictionary(revision: 2, keyLength: 5, permissions: -64, encryptMetadata: false));
    }

    [TestMethod]
    [Requirement("SR-PDF-009")]
    public void Dictionary_rejects_bad_arguments()
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        PdfValueWriter values = new(output);

        Assert.ThrowsExactly<ArgumentNullException>(() => StandardSecurityR2R4.WriteEncryptionDictionary(null!, 4, 16, new byte[32], new byte[32], 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.WriteEncryptionDictionary(values, 4, 5, new byte[32], new byte[32], 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.WriteEncryptionDictionary(values, 6, 32, new byte[32], new byte[32], 0));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR2R4.WriteEncryptionDictionary(values, 4, 16, new byte[31], new byte[32], 0));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR2R4.WriteEncryptionDictionary(values, 4, 16, new byte[32], new byte[33], 0));
        Assert.AreEqual(0, output.WrittenCount);
    }
}
