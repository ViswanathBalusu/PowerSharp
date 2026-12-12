// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the managed RC4 and of the revision 2 to 4 algorithms of the standard security handler (T27.18.01). The RC4 expectations are
/// the published vectors of RFC 6229 and the widely quoted key and plaintext pairs. The <c>/O</c>, <c>/U</c>, file-key and object-key
/// expectations were computed with a separate implementation of ISO 32000-2 section 7.6.4.3 (Python <c>hashlib</c> MD5 and a table-driven
/// RC4 cross-checked against the <c>cryptography</c> package's ARC4), for the fixed identifier 00 01 02 ... 0F.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StandardSecurityR2R4Tests
{
    private static readonly byte[] s_fileId = Convert.FromHexString("000102030405060708090A0B0C0D0E0F");

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    // ---- RC4 -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("0102030405", "B2396305F03DC027CCC3524A0A1118A8")] // RFC 6229, 40-bit key, stream offset 0.
    [DataRow("0102030405060708090A0B0C0D0E0F10", "9AC7CC9A609D1EF7B2932899CDE41B97")] // RFC 6229, 128-bit key, stream offset 0.
    public void Rc4_keystream_matches_rfc_6229(string key, string keystream)
    {
        byte[] output = new byte[16];

        Rc4.Transform(Hex(key), new byte[16], output);

        CollectionAssert.AreEqual(Hex(keystream), output);
    }

    [TestMethod]
    [DataRow("Key", "Plaintext", "BBF316E8D940AF0AD3")]
    [DataRow("Wiki", "pedia", "1021BF0420")]
    [DataRow("Secret", "Attack at dawn", "45A01F645FC35B383552544B9BF5")]
    public void Rc4_encrypts_the_quoted_test_pairs(string key, string plaintext, string ciphertext)
    {
        byte[] output = new byte[plaintext.Length];

        Rc4.Transform(Bytes(key), Bytes(plaintext), output);

        CollectionAssert.AreEqual(Hex(ciphertext), output);
    }

    [TestMethod]
    public void Rc4_decrypts_with_the_same_operation_and_in_place()
    {
        byte[] data = Bytes("Attack at dawn");

        Rc4.Transform(Bytes("Secret"), data, data);
        Assert.AreEqual("45A01F645FC35B383552544B9BF5", Convert.ToHexString(data));
        Rc4.Transform(Bytes("Secret"), data, data);

        Assert.AreEqual("Attack at dawn", Encoding.Latin1.GetString(data));
    }

    [TestMethod]
    public void Rc4_continues_the_keystream_across_calls_and_restarts_on_initialize()
    {
        byte[] key = Hex("0102030405");
        byte[] whole = new byte[40];
        Rc4.Transform(key, new byte[40], whole);
        Rc4 cipher = new(key);
        byte[] pieces = new byte[40];

        cipher.Process(new byte[7], pieces.AsSpan(0, 7));
        cipher.Process([], pieces.AsSpan(7, 0));
        cipher.Process(new byte[33], pieces.AsSpan(7, 33));
        CollectionAssert.AreEqual(whole, pieces);

        cipher.Initialize(key);
        byte[] again = new byte[40];
        cipher.Process(new byte[40], again);
        CollectionAssert.AreEqual(whole, again);
    }

    [TestMethod]
    public void Rc4_accepts_keys_of_1_to_256_bytes_and_rejects_the_rest()
    {
        byte[] output = new byte[4];

        Rc4.Transform(new byte[1], new byte[4], output);
        Rc4.Transform(new byte[256], new byte[4], output);

        Assert.ThrowsExactly<ArgumentException>(() => Rc4.Transform([], new byte[4], new byte[4]));
        Assert.ThrowsExactly<ArgumentException>(() => Rc4.Transform(new byte[257], new byte[4], new byte[4]));
        Assert.ThrowsExactly<ArgumentException>(() => Rc4.Transform(new byte[5], new byte[4], new byte[3]));
    }

    // ---- Password encoding and padding -----------------------------------------------------------------------------------------------

    [TestMethod]
    public void PasswordPadding_is_the_32_byte_string_of_the_standard()
    {
        Assert.AreEqual("28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A", Convert.ToHexString(StandardSecurityR2R4.PasswordPadding));
    }

    [TestMethod]
    public void PadPassword_appends_the_padding_from_its_start_and_truncates_at_32()
    {
        byte[] padded = new byte[32];

        StandardSecurityR2R4.PadPassword(Bytes("user"), padded);
        Assert.AreEqual("75736572" + "28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE", Convert.ToHexString(padded));

        StandardSecurityR2R4.PadPassword([], padded);
        CollectionAssert.AreEqual(StandardSecurityR2R4.PasswordPadding.ToArray(), padded);

        StandardSecurityR2R4.PadPassword(new byte[40], padded);
        CollectionAssert.AreEqual(new byte[32], padded);

        StandardSecurityR2R4.PadPassword(Bytes(new string('a', 32)), padded);
        CollectionAssert.AreEqual(Bytes(new string('a', 32)), padded);
    }

    [TestMethod]
    public void EncodePassword_uses_pdfdocencoding_and_truncates_to_32_bytes()
    {
        Assert.HasCount(0, StandardSecurityR2R4.EncodePassword(null));
        Assert.HasCount(0, StandardSecurityR2R4.EncodePassword(string.Empty));
        CollectionAssert.AreEqual(Bytes("user"), StandardSecurityR2R4.EncodePassword("user"));
        CollectionAssert.AreEqual(Hex("636166E9"), StandardSecurityR2R4.EncodePassword("caf\u00E9"));
        CollectionAssert.AreEqual(Hex("A080992E"), StandardSecurityR2R4.EncodePassword("\u20AC\u2022\u017D."));

        byte[] truncated = StandardSecurityR2R4.EncodePassword(new string('p', 33) + "tail");

        CollectionAssert.AreEqual(Bytes(new string('p', 32)), truncated);
    }

    [TestMethod]
    public void EncodePassword_rejects_characters_outside_pdfdocencoding_with_PS2731_and_never_shows_the_password()
    {
        const string Secret = "s3cret-\u65E5\u672C";
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => StandardSecurityR2R4.EncodePassword(Secret, reporter));

        Assert.AreEqual("PS2731", exception.Code.ToString());
        Assert.DoesNotContain("s3cret", exception.Message, StringComparison.Ordinal);
        Diagnostic reported = sink.Diagnostics.Single();
        Assert.AreEqual("PS2731", reported.Code.ToString());
        Assert.AreEqual(DiagnosticSeverity.Error, reported.Severity);
        Assert.DoesNotContain("s3cret", reported.Message, StringComparison.Ordinal);
    }

    [TestMethod]
    public void EncodePassword_rejects_without_a_reporter_too_and_also_rejects_what_truncation_would_drop()
    {
        PowerSharpException first = Assert.ThrowsExactly<PowerSharpException>(() => StandardSecurityR2R4.EncodePassword("\U0001F600"));
        PowerSharpException dropped = Assert.ThrowsExactly<PowerSharpException>(() => StandardSecurityR2R4.EncodePassword(new string('a', 40) + "\u65E5"));

        Assert.AreEqual("PS2731", first.Code.ToString());
        Assert.AreEqual("PS2731", dropped.Code.ToString());
    }

    // ---- Key length, revisions and argument checks -----------------------------------------------------------------------------------

    [TestMethod]
    public void KeyLengthOf_gives_the_writers_choice_per_revision()
    {
        Assert.AreEqual(5, StandardSecurityR2R4.KeyLengthOf(2));
        Assert.AreEqual(16, StandardSecurityR2R4.KeyLengthOf(3));
        Assert.AreEqual(16, StandardSecurityR2R4.KeyLengthOf(4));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.KeyLengthOf(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.KeyLengthOf(5));
    }

    [TestMethod]
    [DataRow(2, 16)]
    [DataRow(2, 4)]
    [DataRow(3, 4)]
    [DataRow(3, 17)]
    [DataRow(4, 5)]
    [DataRow(5, 16)]
    [DataRow(1, 5)]
    public void Algorithms_reject_a_key_length_that_does_not_fit_the_revision(int revision, int keyLength)
    {
        using SecurityMd5 md5 = new();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.ComputeOwnerEntry(md5, revision, keyLength, [], []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.ComputeFileKey(md5, revision, keyLength, [], new byte[32], 0, s_fileId));
    }

    [TestMethod]
    public void ComputeFileKey_requires_a_32_byte_owner_entry()
    {
        using SecurityMd5 md5 = new();

        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR2R4.ComputeFileKey(md5, 3, 16, [], new byte[31], 0, s_fileId));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR2R4.ComputeUserEntry(md5, 3, [], s_fileId));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR2R4.ComputeUserEntry(md5, 3, new byte[17], s_fileId));
    }

    // ---- Known answers ---------------------------------------------------------------------------------------------------------------

    // revision, key length, user, owner, /P, EncryptMetadata, /O, file key, /U
    [TestMethod]
    [DataRow(2, 5, "user", "owner", -44, true,
        "94E8094419662A774442FB072E3D9F19E9D130EC09A4D0061E78FE920F7AB62F", "12F4702081", "4A42BD4C10DCEDE0C89DDC347E317CAEDE858B3EB906273792FE7382AE8F1C3E")]
    [DataRow(2, 5, "", "owner", -64, true,
        "C92422687FACEE686E373F10B5C7D04738053152F7E2EE30E11C69EC442576AB", "783B0F84F1", "30F6F93E9884C3545C891D644CB3916C8C7E2C985378133DFC1E7B67C8A6787F")]
    [DataRow(3, 16, "user", "owner", -3904, true,
        "0BA3835F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671", "EBC53CF170C71152A5BA9925BD0FEFC3", "B8D04C0B647956D75DF3B1F5A437EF9700000000000000000000000000000000")]
    [DataRow(3, 16, "", "", -3904, true,
        "36451BD39D753B7C1D10922C28E6665AA4F3353FB0348B536893E3B1DB5C579B", "B452D605AFA4725E7FF5CEF2D62F9871", "09BE6CFECA2EF2692F8000D3CA083F2D00000000000000000000000000000000")]
    [DataRow(3, 7, "user", "owner", -3904, true,
        "076B43A9D42FFD78E9F5DFA66FEA6E7F892F77DA72BC0EEA8DEFC96551033DFF", "B1A808863CB9D4", "31031BD585C0EA7700E4DAC1FD04181500000000000000000000000000000000")]
    [DataRow(4, 16, "user", "owner", -3904, true,
        "0BA3835F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671", "EBC53CF170C71152A5BA9925BD0FEFC3", "B8D04C0B647956D75DF3B1F5A437EF9700000000000000000000000000000000")]
    [DataRow(4, 16, "user", "owner", -3904, false,
        "0BA3835F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671", "B7F28EE1B51D773508063D025D186024", "8CFE739C15D10ED11168124AF4CAC78E00000000000000000000000000000000")]
    public void Compute_matches_the_reference_for_fixed_ids_and_passwords(
        int revision, int keyLength, string user, string owner, int permissions, bool encryptMetadata, string expectedO, string expectedKey, string expectedU)
    {
        StandardSecurityR2R4.Entries entries = StandardSecurityR2R4.Compute(
            revision, keyLength, Bytes(user), Bytes(owner), permissions, s_fileId, encryptMetadata);

        Assert.AreEqual(expectedO, Convert.ToHexString(entries.OwnerEntry), "/O");
        Assert.AreEqual(expectedKey, Convert.ToHexString(entries.FileKey), "file key");
        Assert.AreEqual(expectedU, Convert.ToHexString(entries.UserEntry), "/U");
    }

    [TestMethod]
    public void Compute_with_long_passwords_uses_only_the_first_32_bytes()
    {
        StandardSecurityR2R4.Entries entries = StandardSecurityR2R4.Compute(
            3, 16, Bytes(new string('x', 40)), Bytes(new string('y', 33)), -1028, s_fileId);

        Assert.AreEqual("40E6914A0CD151DAE37E2A2EEF22204FE7A50FE24646D0A81C2FF3B957706DEA", Convert.ToHexString(entries.OwnerEntry));
        Assert.AreEqual("E9E34CEDE8C4596E1964E57E96E207AA", Convert.ToHexString(entries.FileKey));
        Assert.AreEqual("91319775F4DEA6252525E0F2485499DA00000000000000000000000000000000", Convert.ToHexString(entries.UserEntry));
    }

    [TestMethod]
    public void Compute_is_unchanged_by_the_managed_md5_fallback()
    {
        using SecurityMd5 managed = new(forceManaged: true);
        Assert.IsTrue(managed.UsesManagedMd5);

        byte[] owner = StandardSecurityR2R4.ComputeOwnerEntry(managed, 3, 16, Bytes("owner"), Bytes("user"));
        byte[] key = StandardSecurityR2R4.ComputeFileKey(managed, 3, 16, Bytes("user"), owner, -3904, s_fileId);
        byte[] user = StandardSecurityR2R4.ComputeUserEntry(managed, 3, key, s_fileId);

        Assert.AreEqual("0BA3835F88F90388E74E54584125CE142BE0DE24C6B0D37746E075B891756671", Convert.ToHexString(owner));
        Assert.AreEqual("EBC53CF170C71152A5BA9925BD0FEFC3", Convert.ToHexString(key));
        Assert.AreEqual("B8D04C0B647956D75DF3B1F5A437EF9700000000000000000000000000000000", Convert.ToHexString(user));
    }

    [TestMethod]
    public void Revisions_2_and_3_ignore_EncryptMetadata_and_only_revision_4_adds_the_suffix()
    {
        foreach (int revision in new[] { 2, 3 })
        {
            int length = StandardSecurityR2R4.KeyLengthOf(revision);
            StandardSecurityR2R4.Entries with = StandardSecurityR2R4.Compute(revision, length, Bytes("u"), Bytes("o"), -64, s_fileId, encryptMetadata: true);
            StandardSecurityR2R4.Entries without = StandardSecurityR2R4.Compute(revision, length, Bytes("u"), Bytes("o"), -64, s_fileId, encryptMetadata: false);

            CollectionAssert.AreEqual(with.FileKey, without.FileKey, "revision " + revision);
        }

        StandardSecurityR2R4.Entries meta = StandardSecurityR2R4.Compute(4, 16, Bytes("u"), Bytes("o"), -64, s_fileId, encryptMetadata: true);
        StandardSecurityR2R4.Entries noMeta = StandardSecurityR2R4.Compute(4, 16, Bytes("u"), Bytes("o"), -64, s_fileId, encryptMetadata: false);
        CollectionAssert.AreNotEqual(meta.FileKey, noMeta.FileKey);
    }

    [TestMethod]
    public void The_user_entry_can_be_verified_by_recomputing_it_from_the_password_alone()
    {
        // What a reader does (Algorithm 6): derive the file key from the candidate user password and the stored /O, and compare /U.
        StandardSecurityR2R4.Entries written = StandardSecurityR2R4.Compute(3, 16, Bytes("open sesame"), Bytes("owner"), -3904, s_fileId);
        using SecurityMd5 md5 = new();

        byte[] key = StandardSecurityR2R4.ComputeFileKey(md5, 3, 16, Bytes("open sesame"), written.OwnerEntry, -3904, s_fileId);
        byte[] wrong = StandardSecurityR2R4.ComputeFileKey(md5, 3, 16, Bytes("open sesamE"), written.OwnerEntry, -3904, s_fileId);

        CollectionAssert.AreEqual(written.FileKey, key);
        CollectionAssert.AreNotEqual(written.FileKey, wrong);
        CollectionAssert.AreEqual(written.UserEntry[..16], StandardSecurityR2R4.ComputeUserEntry(md5, 3, key, s_fileId)[..16]);
    }

    [TestMethod]
    public void The_permission_value_enters_the_digest_least_significant_byte_first()
    {
        StandardSecurityR2R4.Entries a = StandardSecurityR2R4.Compute(3, 16, [], [], -3904, s_fileId);
        StandardSecurityR2R4.Entries b = StandardSecurityR2R4.Compute(3, 16, [], [], -3904 + 0x100, s_fileId);

        // -3904 is 0xFFFFF0C0: the same file key as the reference, and a different one as soon as one bit differs.
        Assert.AreEqual("B452D605AFA4725E7FF5CEF2D62F9871", Convert.ToHexString(a.FileKey));
        CollectionAssert.AreNotEqual(a.FileKey, b.FileKey);
    }

    // ---- Per-object keys -------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void DeriveObjectKey_hashes_the_file_key_object_and_generation_numbers_little_endian()
    {
        using SecurityMd5 md5 = new();

        // 40-bit file key: 5 + 5 = 10 key bytes.
        Assert.AreEqual("744746AB61B8E4FB1056", Convert.ToHexString(StandardSecurityR2R4.DeriveObjectKey(md5, Hex("0102030405"), 0x010203, 0x0405)));

        // 128-bit file key: the digest is cut at 16 bytes, and the generation 0 case.
        Assert.AreEqual("8D0CA33B06A706A98DD4116373447883", Convert.ToHexString(StandardSecurityR2R4.DeriveObjectKey(md5, Hex("000102030405060708090A0B0C0D0E0F"), 7, 0)));

        // With sAlT (the AESV2 crypt filter of revision 4).
        Assert.AreEqual("5B6FC56BC928B9DFBA285FD82D371B17", Convert.ToHexString(StandardSecurityR2R4.DeriveObjectKey(md5, Hex("000102030405060708090A0B0C0D0E0F"), 7, 1, aes: true)));
    }

    [TestMethod]
    public void DeriveObjectKey_rejects_numbers_it_cannot_encode_and_leaves_the_digest_reusable()
    {
        using SecurityMd5 md5 = new();
        byte[] key = Hex("0102030405");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.DeriveObjectKey(md5, key, -1, 0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.DeriveObjectKey(md5, key, 1, -1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => StandardSecurityR2R4.DeriveObjectKey(md5, key, 1, 65_536));

        byte[] first = StandardSecurityR2R4.DeriveObjectKey(md5, key, 9, 0);
        byte[] second = StandardSecurityR2R4.DeriveObjectKey(md5, key, 9, 0);
        CollectionAssert.AreEqual(first, second);
    }

    // ---- Redaction -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Entries_ToString_does_not_show_the_key()
    {
        StandardSecurityR2R4.Entries entries = StandardSecurityR2R4.Compute(3, 16, Bytes("u"), Bytes("o"), -64, s_fileId);

        Assert.DoesNotContain(Convert.ToHexString(entries.FileKey), entries.ToString(), StringComparison.OrdinalIgnoreCase);
    }
}
