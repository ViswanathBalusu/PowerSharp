// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the revision 6 (AES-256) algorithms and of SASLprep (T27.18.03). Every expected value was computed with a separate
/// implementation of ISO 32000-2 sections 7.6.4.3.3 and 7.6.4.4 (Python <c>hashlib</c> for SHA-2, the <c>cryptography</c> package for
/// AES, <c>stringprep</c> and <c>unicodedata</c> for SASLprep), not with the code under test. The random source is the byte sequence
/// 01 02 03 ... (one more than the position), consumed in the order file key, user salts, owner salts, <c>/Perms</c> bytes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class StandardSecurityR6Tests
{
    private const string FileKeyHex = "0102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F20";

    private sealed class Sequence
    {
        public int Consumed { get; private set; }

        public SecurityRandom Source => new(destination =>
        {
            for (int index = 0; index < destination.Length; index++)
            {
                destination[index] = (byte)(Consumed + 1);
                Consumed++;
            }
        });
    }

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    private static string ToHex(byte[] bytes)
    {
        return Convert.ToHexString(bytes);
    }

    private static byte[] Range(int start, int count)
    {
        byte[] bytes = new byte[count];
        for (int index = 0; index < count; index++)
        {
            bytes[index] = (byte)(start + index);
        }

        return bytes;
    }

    // ---- Algorithm 2.B ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Hash_2B_matches_the_reference_for_the_user_branch()
    {
        Assert.AreEqual(
            "960AAA52DF10DF3B9B4571213288BFBCCDAC0C5D73A480C765D467026B303FB0",
            ToHex(StandardSecurityR6.ComputeHash([], Hex("0101010101010101"), [])));
        Assert.AreEqual(
            "17424B40EAD366F7DDEF0FF073608AA68BA701714B5CEF3409B94C4FFA763726",
            ToHex(StandardSecurityR6.ComputeHash("user"u8, Range(1, 8), [])));
    }

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Hash_2B_matches_the_reference_for_the_owner_branch_and_the_longest_password()
    {
        Assert.AreEqual(
            "4EB75F38767DC103B18E488E95B0B0580F96497D839FF3095E34EE8CB5A4F346",
            ToHex(StandardSecurityR6.ComputeHash("owner"u8, Range(9, 8), Range(0, 48))));
        Assert.AreEqual(
            "5016520196BBCD0958CBAFD8928A6BA5EABB862A3C59FDCEFE85951C5DF9BB5D",
            ToHex(StandardSecurityR6.ComputeHash(new byte[127].Select(_ => (byte)'x').ToArray(), Range(0, 8), Range(0, 48))));
    }

    [TestMethod]
    public void Hash_2B_rejects_wrong_input_lengths()
    {
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.ComputeHash(new byte[128], new byte[8], []));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.ComputeHash([], new byte[7], []));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.ComputeHash([], new byte[8], new byte[47]));
    }

    // ---- Algorithms 8, 9 and 10 ------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Compute_matches_the_reference_for_user_and_owner_passwords_with_metadata_encrypted()
    {
        Sequence random = new();

        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute("user"u8, "owner"u8, -3904, encryptMetadata: true, random.Source);

        Assert.AreEqual(FileKeyHex, ToHex(entries.FileKey));
        Assert.AreEqual("B3A3E0AFD55F4B2C32CB24E7BF95C24CF6B58AEFED9F3027368D2AE2D32DB63B2122232425262728292A2B2C2D2E2F30", ToHex(entries.UserEntry));
        Assert.AreEqual("353C25FEF00DCA59765D8F57F21AF6AA7EF53F4CA98DDC3903BD0B711B94F33C", ToHex(entries.UserKeyEntry));
        Assert.AreEqual("EDEB1111CB8A5B819C700669EE052232C221EECFDABF49C742490C93BF6570C23132333435363738393A3B3C3D3E3F40", ToHex(entries.OwnerEntry));
        Assert.AreEqual("94187885AC172423FD061B4FED348B0A874E1F62CD7B21F10EBFE54857B16681", ToHex(entries.OwnerKeyEntry));
        Assert.AreEqual("44157B3501E30019B4179A873809CCD2", ToHex(entries.Perms));
        Assert.AreEqual(68, random.Consumed);
    }

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Compute_matches_the_reference_for_an_empty_user_password_and_unencrypted_metadata()
    {
        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute([], "owner"u8, -4, encryptMetadata: false, new Sequence().Source);

        Assert.AreEqual("27E0617C17F18C8ADE16292BA46ECD6AB958613A17C3929A68E71E828055AD652122232425262728292A2B2C2D2E2F30", ToHex(entries.UserEntry));
        Assert.AreEqual("1163AE76C3EA6424434271CA7688CE02518DC251253795C452DD927B92FAB1BC", ToHex(entries.UserKeyEntry));
        Assert.AreEqual("401244D1E5C464C9EF17C5EC6EF17CE99A45ADBC9C3A870C6F4B0197D808D8A53132333435363738393A3B3C3D3E3F40", ToHex(entries.OwnerEntry));
        Assert.AreEqual("F386DECB118969A74F35C07DB392285B980051C7900E3BF992FD41B434E63C02", ToHex(entries.OwnerKeyEntry));
        Assert.AreEqual("15D947927D4CD2877BC55E3779948B03", ToHex(entries.Perms));
    }

    [TestMethod]
    [Requirement("FR-PDF-364")]
    [Requirement("FR-PDF-365")]
    public void Compute_matches_the_reference_for_passwords_that_SASLprep_changes()
    {
        byte[] user = SaslPrep.PrepareToUtf8("p\u00e4ssw\u00f6rd\u00ad\u2168");
        byte[] owner = SaslPrep.PrepareToUtf8("\u00a0own\u00e9r");

        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute(user, owner, -1852, encryptMetadata: true, new Sequence().Source);

        Assert.AreEqual("A2BB6E777C7B97E5CAE3301D849AF78AE4BE35D1A452BC111ADFAC9F078DFBF22122232425262728292A2B2C2D2E2F30", ToHex(entries.UserEntry));
        Assert.AreEqual("C5E8AB677D2E5247EA47162D18E55F5ABC058A3329AA082B5DA1BE9E9D9CA680", ToHex(entries.UserKeyEntry));
        Assert.AreEqual("149FFD39C81BF93999925CB04CFE533E1E8B437EE0A81E7C1F3E8C6E261227723132333435363738393A3B3C3D3E3F40", ToHex(entries.OwnerEntry));
        Assert.AreEqual("3D71595870D638E56BBC3A2F3795965618814895F54CE87DD64E15B2A2B3C19D", ToHex(entries.OwnerKeyEntry));
        Assert.AreEqual("A800B19BD5DD8E41E9B1C5326DD323C6", ToHex(entries.Perms));
    }

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Perms_decrypts_to_the_permission_bits_the_metadata_flag_and_the_letters_adb()
    {
        StandardSecurityR6.Entries encrypted = StandardSecurityR6.Compute("u"u8, "o"u8, -3904, encryptMetadata: true, new Sequence().Source);
        StandardSecurityR6.Entries plain = StandardSecurityR6.Compute("u"u8, "o"u8, -1, encryptMetadata: false, new Sequence().Source);

        byte[] first = DecryptPerms(encrypted.FileKey, encrypted.Perms);
        byte[] second = DecryptPerms(plain.FileKey, plain.Perms);

        Assert.AreEqual("C0F0FFFF" + "FFFFFFFF" + "54" + "616462" + "41424344", ToHex(first));
        Assert.AreEqual("FFFFFFFF" + "FFFFFFFF" + "46" + "616462" + "41424344", ToHex(second));
    }

    private static byte[] DecryptPerms(byte[] fileKey, byte[] perms)
    {
        using var aes = Aes.Create();
        aes.Key = fileKey;
        return aes.DecryptEcb(perms, PaddingMode.None);
    }

    [TestMethod]
    [Requirement("FR-PDF-379")]
    public void Compute_is_deterministic_with_a_deterministic_source_and_random_without_one()
    {
        StandardSecurityR6.Entries first = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, new Sequence().Source);
        StandardSecurityR6.Entries second = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, new Sequence().Source);
        StandardSecurityR6.Entries third = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, SecurityRandom.Default);
        StandardSecurityR6.Entries fourth = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, SecurityRandom.Default);

        CollectionAssert.AreEqual(first.UserEntry, second.UserEntry);
        CollectionAssert.AreEqual(first.OwnerKeyEntry, second.OwnerKeyEntry);
        CollectionAssert.AreEqual(first.Perms, second.Perms);
        CollectionAssert.AreNotEqual(third.FileKey, fourth.FileKey);
        CollectionAssert.AreNotEqual(third.UserEntry, fourth.UserEntry);
        Assert.HasCount(32, third.FileKey);
    }

    // ---- Algorithm 2.A ---------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-364")]
    public void Both_passwords_recover_the_file_key_and_a_wrong_password_does_not()
    {
        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute("user"u8, "owner"u8, -3904, encryptMetadata: true, new Sequence().Source);

        byte[]? withUser = StandardSecurityR6.TryRecoverFileKeyWithUserPassword("user"u8, entries.UserEntry, entries.UserKeyEntry);
        byte[]? withOwner = StandardSecurityR6.TryRecoverFileKeyWithOwnerPassword("owner"u8, entries.OwnerEntry, entries.OwnerKeyEntry, entries.UserEntry);

        CollectionAssert.AreEqual(entries.FileKey, withUser);
        CollectionAssert.AreEqual(entries.FileKey, withOwner);
        Assert.IsNull(StandardSecurityR6.TryRecoverFileKeyWithUserPassword("owner"u8, entries.UserEntry, entries.UserKeyEntry));
        Assert.IsNull(StandardSecurityR6.TryRecoverFileKeyWithUserPassword([], entries.UserEntry, entries.UserKeyEntry));
        Assert.IsNull(StandardSecurityR6.TryRecoverFileKeyWithOwnerPassword("user"u8, entries.OwnerEntry, entries.OwnerKeyEntry, entries.UserEntry));
        // The owner entry is bound to /U: the user password hashed without it does not open the owner branch.
        Assert.IsNull(StandardSecurityR6.TryRecoverFileKeyWithUserPassword("user"u8, entries.OwnerEntry, entries.OwnerKeyEntry));
    }

    [TestMethod]
    public void Recovery_of_the_documented_vectors_gives_the_documented_file_key()
    {
        byte[]? key = StandardSecurityR6.TryRecoverFileKeyWithUserPassword(
            "user"u8,
            Hex("B3A3E0AFD55F4B2C32CB24E7BF95C24CF6B58AEFED9F3027368D2AE2D32DB63B2122232425262728292A2B2C2D2E2F30"),
            Hex("353C25FEF00DCA59765D8F57F21AF6AA7EF53F4CA98DDC3903BD0B711B94F33C"));

        Assert.AreEqual(FileKeyHex, ToHex(key!));
    }

    [TestMethod]
    public void The_file_key_encrypts_objects_through_the_shared_AES_cipher()
    {
        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, new Sequence().Source);
        byte[] plain = Encoding.ASCII.GetBytes("The quick brown fox jumps over the lazy dog");
        byte[] encrypted = new byte[AesCbc.EncryptedLength(plain.Length)];

        using AesCbc cipher = new();
        cipher.Encrypt(entries.FileKey, plain, new Sequence().Source, encrypted);

        using var aes = Aes.Create();
        aes.Key = entries.FileKey;
        CollectionAssert.AreEqual(plain, aes.DecryptCbc(encrypted.AsSpan(16), encrypted.AsSpan(0, 16), PaddingMode.PKCS7));
    }

    [TestMethod]
    public void Argument_checks_name_the_wrong_value()
    {
        SecurityRandom random = SecurityRandom.Default;
        Assert.ThrowsExactly<ArgumentNullException>(() => StandardSecurityR6.Compute([], [], 0, true, null!));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.Compute(new byte[128], [], 0, true, random));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.Compute([], new byte[128], 0, true, random));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.ComputePermsEntry(new byte[16], 0, true, random));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.TryRecoverFileKeyWithUserPassword([], new byte[47], new byte[32]));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.TryRecoverFileKeyWithUserPassword([], new byte[48], new byte[31]));
        Assert.ThrowsExactly<ArgumentException>(() => StandardSecurityR6.TryRecoverFileKeyWithOwnerPassword([], new byte[48], new byte[32], []));
        Assert.ThrowsExactly<ArgumentNullException>(() => StandardSecurityR6.WriteEncryptionDictionary(null!, StandardSecurityR6.Compute([], [], 0, true, random), 0));
    }

    [TestMethod]
    [Requirement("FR-PDF-377")]
    public void The_entries_do_not_show_the_file_key()
    {
        StandardSecurityR6.Entries entries = StandardSecurityR6.Compute("u"u8, "o"u8, -4, encryptMetadata: true, new Sequence().Source);

        Assert.DoesNotContain("0102", entries.ToString(), StringComparison.Ordinal);
        Assert.AreEqual("StandardSecurityR6.Entries", entries.ToString());
    }

    // ---- The encryption dictionary ---------------------------------------------------------------------------------------------------

    private static string Dictionary(bool encryptMetadata)
    {
        StandardSecurityR6.Entries entries = new(
            Range(0, 32),
            Range(0x10, 48),
            Range(0x20, 32),
            Range(0x30, 48),
            Range(0x40, 32),
            Range(0x50, 16));
        using PooledBufferWriter output = new(initialCapacity: 1);
        StandardSecurityR6.WriteEncryptionDictionary(new PdfValueWriter(output), entries, -3904, encryptMetadata);
        return Encoding.Latin1.GetString(output.WrittenSpan);
    }

    [TestMethod]
    [Requirement("FR-PDF-360")]
    [Requirement("SR-PDF-009")]
    public void Dictionary_declares_V5_R6_with_the_AESV3_crypt_filter_and_all_six_entries()
    {
        Assert.AreEqual(
            "<</Filter/Standard/V 5/R 6/Length 256/CF<</StdCF<</CFM/AESV3/Length 32>>>>/StmF/StdCF/StrF/StdCF"
            + "/O<" + ToHex(Range(0x30, 48)) + ">/OE<" + ToHex(Range(0x40, 32)) + ">"
            + "/U<" + ToHex(Range(0x10, 48)) + ">/UE<" + ToHex(Range(0x20, 32)) + ">"
            + "/P -3904/Perms<" + ToHex(Range(0x50, 16)) + ">>>",
            Dictionary(encryptMetadata: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    [Requirement("SR-PDF-009")]
    public void Dictionary_writes_EncryptMetadata_only_when_it_is_false()
    {
        Assert.EndsWith("/Perms<" + ToHex(Range(0x50, 16)) + ">/EncryptMetadata false>>", Dictionary(encryptMetadata: false), StringComparison.Ordinal);
        Assert.DoesNotContain("EncryptMetadata", Dictionary(encryptMetadata: true), StringComparison.Ordinal);
    }

    // ---- SASLprep --------------------------------------------------------------------------------------------------------------------

    // The tables of RFC 3454 as Python's stringprep module lists them (Unicode 3.2), merged into ranges.
    private static readonly int[] s_prohibited =
    [
        0x0000, 0x001F, 0x007F, 0x00A0, 0x0340, 0x0341, 0x06DD, 0x06DD, 0x070F, 0x070F, 0x1680, 0x1680, 0x180E, 0x180E, 0x2000, 0x200F,
        0x2028, 0x202F, 0x205F, 0x2063, 0x206A, 0x206F, 0x2FF0, 0x2FFB, 0x3000, 0x3000, 0xD800, 0xF8FF, 0xFDD0, 0xFDEF, 0xFEFF, 0xFEFF,
        0xFFF9, 0xFFFF, 0x1D173, 0x1D17A, 0x1FFFE, 0x1FFFF, 0x2FFFE, 0x2FFFF, 0x3FFFE, 0x3FFFF, 0x4FFFE, 0x4FFFF, 0x5FFFE, 0x5FFFF,
        0x6FFFE, 0x6FFFF, 0x7FFFE, 0x7FFFF, 0x8FFFE, 0x8FFFF, 0x9FFFE, 0x9FFFF, 0xAFFFE, 0xAFFFF, 0xBFFFE, 0xBFFFF, 0xCFFFE, 0xCFFFF,
        0xDFFFE, 0xDFFFF, 0xE0001, 0xE0001, 0xE0020, 0xE007F, 0xEFFFE, 0x10FFFF,
    ];

    private static readonly int[] s_mappedToNothing =
    [
        0x00AD, 0x00AD, 0x034F, 0x034F, 0x1806, 0x1806, 0x180B, 0x180D, 0x200B, 0x200D, 0x2060, 0x2060, 0xFE00, 0xFE0F, 0xFEFF, 0xFEFF,
    ];

    private static readonly int[] s_spaces =
    [
        0x00A0, 0x00A0, 0x1680, 0x1680, 0x2000, 0x200B, 0x202F, 0x202F, 0x205F, 0x205F, 0x3000, 0x3000,
    ];

    private static readonly int[] s_tableD1 =
    [
        0x05BE, 0x05BE, 0x05C0, 0x05C0, 0x05C3, 0x05C3, 0x05D0, 0x05EA, 0x05F0, 0x05F4, 0x061B, 0x061B, 0x061F, 0x061F, 0x0621, 0x063A,
        0x0640, 0x064A, 0x066D, 0x066F, 0x0671, 0x06D5, 0x06DD, 0x06DD, 0x06E5, 0x06E6, 0x06FA, 0x06FE, 0x0700, 0x070D, 0x0710, 0x0710,
        0x0712, 0x072C, 0x0780, 0x07A5, 0x07B1, 0x07B1, 0x200F, 0x200F, 0xFB1D, 0xFB1D, 0xFB1F, 0xFB28, 0xFB2A, 0xFB36, 0xFB38, 0xFB3C,
        0xFB3E, 0xFB3E, 0xFB40, 0xFB41, 0xFB43, 0xFB44, 0xFB46, 0xFBB1, 0xFBD3, 0xFD3D, 0xFD50, 0xFD8F, 0xFD92, 0xFDC7, 0xFDF0, 0xFDFC,
        0xFE70, 0xFE74, 0xFE76, 0xFEFC,
    ];

    private static bool In(int[] ranges, int value)
    {
        for (int index = 0; index < ranges.Length; index += 2)
        {
            if (value >= ranges[index] && value <= ranges[index + 1])
            {
                return true;
            }
        }

        return false;
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    public void The_tables_agree_with_RFC_3454_for_every_code_point()
    {
        for (int codePoint = 0; codePoint <= 0x10FFFF; codePoint++)
        {
            if (SaslPrep.IsProhibitedByTables(codePoint) != In(s_prohibited, codePoint))
            {
                Assert.Fail("Prohibited differs at U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            }

            if (SaslPrep.IsMappedToNothing(codePoint) != In(s_mappedToNothing, codePoint))
            {
                Assert.Fail("B.1 differs at U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            }

            if (SaslPrep.IsNonAsciiSpace(codePoint) != In(s_spaces, codePoint))
            {
                Assert.Fail("C.1.2 differs at U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            }

            if (SaslPrep.IsInTableD1(codePoint) != In(s_tableD1, codePoint))
            {
                Assert.Fail("D.1 differs at U+" + codePoint.ToString("X4", System.Globalization.CultureInfo.InvariantCulture));
            }
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    [DataRow("\u2168", "4958")] // NFKC: ROMAN NUMERAL NINE becomes "IX".
    [DataRow("user\u00adname", "757365726E616D65")] // B.1: SOFT HYPHEN is removed.
    [DataRow("x\u200by", "7879")] // B.1 wins over C.1.2 for ZERO WIDTH SPACE.
    [DataRow("a\u00a0b", "612062")] // C.1.2: NO-BREAK SPACE becomes a space.
    [DataRow("\u3000x\u3000", "207820")]
    [DataRow("\u00aa\u00ba", "616F")] // NFKC of the ordinal indicators.
    [DataRow("\ufb01x", "666978")] // NFKC of the "fi" ligature.
    [DataRow("p\u00e4ssword", "70C3A47373776F7264")]
    [DataRow("A\u030a", "C385")] // NFKC composes A + ring above.
    [DataRow("\u05d0\u05d1", "D790D791")] // Right-to-left only, starting and ending right-to-left.
    [DataRow("\U0001d7ce", "30")] // MATHEMATICAL BOLD DIGIT ZERO.
    [DataRow("\u2460", "31")] // CIRCLED DIGIT ONE.
    public void Passwords_are_mapped_normalized_and_encoded_as_the_reference_does(string password, string expected)
    {
        CollectionAssert.AreEqual(Hex(expected), SaslPrep.PrepareToUtf8(password));
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    public void The_prepared_password_keeps_127_bytes_even_inside_a_character()
    {
        byte[] prepared = SaslPrep.PrepareToUtf8(new string('\u00e9', 130));
        byte[] ascii = SaslPrep.PrepareToUtf8(new string('a', 200));

        Assert.HasCount(127, prepared);
        Assert.AreEqual(0xC3, prepared[126]);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(new string('\u00e9', 63)), prepared.AsSpan(0, 126).ToArray());
        Assert.HasCount(127, ascii);
        Assert.AreEqual(127, SaslPrep.MaxPasswordBytes);
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    public void Null_and_empty_passwords_prepare_to_nothing()
    {
        Assert.IsEmpty(SaslPrep.PrepareToUtf8(null));
        Assert.IsEmpty(SaslPrep.PrepareToUtf8(string.Empty));
        Assert.IsEmpty(SaslPrep.PrepareToUtf8("\u00ad\u200b"));
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    [DataRow("a\u0007b")] // C.2.1 ASCII control.
    [DataRow("a\u007fb")] // C.2.1 DELETE.
    [DataRow("a\u0085b")] // C.2.2 non-ASCII control.
    [DataRow("a\u2028b")] // C.2.2 LINE SEPARATOR.
    [DataRow("a\ue000b")] // C.3 private use.
    [DataRow("a\U000F0000b")] // C.3 private use plane.
    [DataRow("a\ufdd0b")] // C.4 non-character.
    [DataRow("a\U0001fffeb")] // C.4 non-character.
    [DataRow("a\ud800b")] // C.5 lone high surrogate.
    [DataRow("a\udc00b")] // C.5 lone low surrogate.
    [DataRow("a\ufff9b")] // C.6 interlinear annotation anchor.
    [DataRow("a\u2ff0b")] // C.7 ideographic description character.
    [DataRow("a\u202ab")] // C.8 left-to-right embedding.
    [DataRow("a\U000e0001b")] // C.9 language tag.
    [DataRow("a\u0378b")] // Unassigned code point.
    [DataRow("\u0627\u0031")] // Bidi: right-to-left text must end right-to-left.
    [DataRow("1\u0627")] // Bidi: and start right-to-left.
    [DataRow("\u0627a\u0627")] // Bidi: and contain no left-to-right character.
    [DataRow("\u05d0b\u05d1")]
    public void Prohibited_input_is_rejected_with_PS2731_and_never_shows_the_password(string password)
    {
        CollectingDiagnosticsSink sink = new();

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => SaslPrep.PrepareToUtf8(password, new DiagnosticsReporter(sink)));

        Assert.AreEqual("PS2731", exception.Code.ToString());
        Assert.AreEqual("PS2731", sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    [Requirement("FR-PDF-377")]
    public void The_rejection_message_does_not_contain_the_password()
    {
        CollectingDiagnosticsSink sink = new();

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(() => SaslPrep.PrepareToUtf8("s3cret\u0007", new DiagnosticsReporter(sink)));

        Assert.DoesNotContain("s3cret", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("s3cret", sink.Diagnostics.Single().Message, StringComparison.Ordinal);
    }

    [TestMethod]
    [Requirement("FR-PDF-365")]
    public void Passwords_in_right_to_left_scripts_and_astral_letters_are_accepted()
    {
        CollectionAssert.AreEqual(Hex("D8A7D8A8"), SaslPrep.PrepareToUtf8("\u0627\u0628"));
        // An Arabic-Indic digit between two Arabic letters is neither a left-to-right nor a strong character: accepted.
        CollectionAssert.AreEqual(Hex("D8A7D9A1D8A8"), SaslPrep.PrepareToUtf8("\u0627\u0661\u0628"));
        // A supplementary-plane letter and a character assigned after Unicode 3.2 (a grinning face) are accepted.
        CollectionAssert.AreEqual(Hex("F09F9880"), SaslPrep.PrepareToUtf8("\U0001F600"));
        CollectionAssert.AreEqual(Hex("F09090B7"), SaslPrep.PrepareToUtf8("\U00010437"));
    }

    [TestMethod]
    public void TryPrepare_rejects_null_and_reports_the_prepared_text()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => SaslPrep.TryPrepare(null!, out _));

        Assert.IsTrue(SaslPrep.TryPrepare("I\u00adX\u2168", out string? prepared));
        Assert.AreEqual("IXIX", prepared);
        Assert.IsFalse(SaslPrep.TryPrepare("\u0007", out string? none));
        Assert.IsNull(none);
    }
}
