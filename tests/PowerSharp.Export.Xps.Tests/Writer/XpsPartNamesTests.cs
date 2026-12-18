// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the part names of an XPS package (T28.01.01, FR-XPS-010, FR-XPS-072, spec 28 section 6.4): the fixed names, the numbering of
/// pages, the name-based UUIDs of fonts, the digests of images, and how a name that is taken is replaced.
/// </summary>
/// <remarks>
/// The expected names are worked out in the tests, or pinned from values computed with a separate SHA-1 and SHA-256 implementation
/// (RFC 9562 version 5 over the namespace bytes and the bytes of section 6.4 of the spec), not taken from the code under test.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsPartNamesTests
{
    private const string FontsFolder = "/Documents/1/Resources/Fonts/";

    private static readonly byte[] s_programHash = SHA256.HashData("a font program"u8);

    private static FontFaceIdentity Identity(int faceIndex = 0, byte[]? hash = null)
    {
        return FontFaceIdentity.Create("Synth", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, faceIndex, hash ?? s_programHash);
    }

    // RFC 9562 version 5 computed here: SHA-1 of the 16 namespace bytes (network order) and the name, version and variant bits set.
    private static string Uuid5(string namespaceText, byte[] name)
    {
        byte[] ns = Convert.FromHexString(namespaceText.Replace("-", string.Empty, StringComparison.Ordinal));
#pragma warning disable CA5350 // RFC 9562 defines UUID version 5 as SHA-1 based; this is an identifier, not a security control.
        byte[] hash = SHA1.HashData([.. ns, .. name]);
#pragma warning restore CA5350
        hash[6] = (byte)((hash[6] & 0x0F) | 0x50);
        hash[8] = (byte)((hash[8] & 0x3F) | 0x80);
        string hex = Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
        return string.Join('-', hex[..8], hex[8..12], hex[12..16], hex[16..20], hex[20..32]);
    }

    private static string FontPartName(XpsPartNames names, int faceIndex, ushort[] glyphs, bool obfuscated = true)
    {
        return names.Font(Identity(faceIndex), default, glyphs, obfuscated, out _);
    }

    // ------------------------------------------------------------------ fixed names

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void FixedParts_HaveTheNamesOfTheSpec()
    {
        Assert.AreEqual("/[Content_Types].xml", XpsPartNames.ContentTypes);
        Assert.AreEqual("/_rels/.rels", XpsPartNames.PackageRelationships);
        Assert.AreEqual("/FixedDocumentSequence.fdseq", XpsPartNames.FixedDocumentSequence);
        Assert.AreEqual("/Documents/1/FixedDocument.fdoc", XpsPartNames.FixedDocument);
        Assert.AreEqual("/Documents/1/Structure/DocStructure.struct", XpsPartNames.DocumentStructure);
        Assert.AreEqual("/docProps/core.xml", XpsPartNames.CoreProperties);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Thumbnail_PngAndJpeg_HaveTheirOwnExtensions()
    {
        Assert.AreEqual("/Metadata/thumbnail.png", XpsPartNames.Thumbnail(XpsImageFormat.Png));
        Assert.AreEqual("/Metadata/thumbnail.jpeg", XpsPartNames.Thumbnail(XpsImageFormat.Jpeg));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsPartNames.Thumbnail((XpsImageFormat)7));
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [DataRow(1, "/Documents/1/Pages/1.fpage")]
    [DataRow(9, "/Documents/1/Pages/9.fpage")]
    [DataRow(10, "/Documents/1/Pages/10.fpage")]
    [DataRow(2025, "/Documents/1/Pages/2025.fpage")]
    [DataRow(int.MaxValue, "/Documents/1/Pages/2147483647.fpage")]
    public void Page_IsNumberedFromOneWithoutPadding(int number, string expected)
    {
        Assert.AreEqual(expected, XpsPartNames.Page(number));
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [DataRow(0)]
    [DataRow(-1)]
    public void Page_BelowOne_IsRejected(int number)
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsPartNames.Page(number));
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [DataRow("/Documents/1/Pages/1.fpage", "/Documents/1/Pages/_rels/1.fpage.rels")]
    [DataRow("/Documents/1/FixedDocument.fdoc", "/Documents/1/_rels/FixedDocument.fdoc.rels")]
    [DataRow("/FixedDocumentSequence.fdseq", "/_rels/FixedDocumentSequence.fdseq.rels")]
    public void RelationshipsOf_PutsTheRelsPartInTheRelsFolderNextToThePart(string part, string expected)
    {
        Assert.AreEqual(expected, XpsPartNames.RelationshipsOf(part));
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [DataRow("")]
    [DataRow("/")]
    [DataRow("Documents/1/Pages/1.fpage")]
    [DataRow("/Documents/1/Pages/")]
    [DataRow("/_rels/.rels")]
    [DataRow("/Documents/1/Pages/_rels/1.fpage.rels")]
    public void RelationshipsOf_ForAnythingButAPart_IsRejected(string part)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => XpsPartNames.RelationshipsOf(part));
    }

    // ------------------------------------------------------------------ name-based UUIDs

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void CreateNameBased_OfTheDnsNamespaceAndAWellKnownName_GivesTheKnownVersion5Uuid()
    {
        Guid dns = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        Guid uuid = XpsPartNames.CreateNameBased(dns, "www.example.com"u8);

        // The widely published example of RFC 9562 version 5.
        Assert.AreEqual("2ed6657d-e927-568b-95e1-2665a8aea6a2", uuid.ToString("D"));
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Namespace_IsTheVersion5UuidOfTheDnsNameInTheDnsNamespace()
    {
        Assert.AreEqual("9a19ee8e-2b8e-57ba-b071-3345bbb650ed", XpsPartNames.Namespace.ToString("D"));
        Assert.AreEqual(Uuid5("6ba7b810-9dad-11d1-80b4-00c04fd430c8", "xps.powersharp.dev"u8.ToArray()), XpsPartNames.Namespace.ToString("D"));
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_Name_IsTheUpperCaseVersion5UuidOfTheFaceAndTheGlyphSet()
    {
        var names = new XpsPartNames();

        // content hash, face index 0, no coordinates, 3 glyphs (1, 5, 258), attempt 0; all numbers big-endian.
        byte[] input = [.. s_programHash, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 1, 0, 5, 1, 2, 0, 0, 0, 0];
        string expected = Uuid5("9a19ee8e-2b8e-57ba-b071-3345bbb650ed", input).ToUpperInvariant();

        string part = names.Font(Identity(), default, [1, 5, 258], obfuscated: true, out Guid guid);

        Assert.AreEqual("339C0E65-52B3-589F-9033-E249209B0F39", expected, "The pinned value and the independent computation agree.");
        Assert.AreEqual(FontsFolder + expected + ".odttf", part);
        Assert.AreEqual(expected.ToLowerInvariant(), guid.ToString("D"));
        Assert.AreEqual('5', expected[14], "Version 5.");
        Assert.IsTrue(expected[19] is '8' or '9' or 'A' or 'B', "Variant 10.");
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_Name_HoldsTheNormalizedCoordinatesOfAnInstance()
    {
        var names = new XpsPartNames();
        var instance = VariationCoordinates.FromNormalized([8192, -16384]);

        // face 1, 2 coordinates (0x00002000 and 0xFFFFC000), glyph IDs 7 and 9.
        byte[] input = [.. s_programHash, 0, 0, 0, 1, 0, 2, 0x00, 0x00, 0x20, 0x00, 0xFF, 0xFF, 0xC0, 0x00, 0, 0, 0, 2, 0, 7, 0, 9, 0, 0, 0, 0];

        string part = names.Font(Identity(1), instance, [7, 9], obfuscated: true, out _);

        Assert.AreEqual(FontsFolder + Uuid5("9a19ee8e-2b8e-57ba-b071-3345bbb650ed", input).ToUpperInvariant() + ".odttf", part);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_Name_DoesNotDependOnTheOrderOrRepeatsOfTheGlyphIds()
    {
        string sorted = FontPartName(new XpsPartNames(), 0, [1, 5, 258]);

        Assert.AreEqual(sorted, FontPartName(new XpsPartNames(), 0, [258, 1, 5]));
        Assert.AreEqual(sorted, FontPartName(new XpsPartNames(), 0, [5, 5, 1, 258, 1]));
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_Name_ChangesWithTheFaceTheInstanceTheProgramAndTheGlyphs()
    {
        var names = new XpsPartNames();
        string[] all =
        [
            names.Font(Identity(), default, [1, 2], true, out _),
            names.Font(Identity(1), default, [1, 2], true, out _),
            names.Font(Identity(), VariationCoordinates.FromNormalized([8192]), [1, 2], true, out _),
            names.Font(Identity(hash: SHA256.HashData("another program"u8)), default, [1, 2], true, out _),
            names.Font(Identity(), default, [1, 2, 3], true, out _),
            names.Font(Identity(), default, [1], true, out _),
        ];

        Assert.HasCount(6, all.Distinct(StringComparer.OrdinalIgnoreCase).ToList());
        Assert.AreEqual(6, names.Count);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_AskedForAgain_ReturnsTheSamePartAndGuid()
    {
        var names = new XpsPartNames();
        string first = names.Font(Identity(), default, [3, 4], true, out Guid firstGuid);

        string second = names.Font(Identity(), default, [4, 3], true, out Guid secondGuid);

        Assert.AreEqual(first, second);
        Assert.AreEqual(firstGuid, secondGuid);
        Assert.AreEqual(1, names.Count);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Font_Plain_UsesTtfAndTheSameGuid()
    {
        var names = new XpsPartNames();

        string obfuscated = names.Font(Identity(), default, [1], obfuscated: true, out Guid obfuscatedGuid);
        string plain = names.Font(Identity(), default, [1], obfuscated: false, out Guid plainGuid);

        Assert.EndsWith(".odttf", obfuscated);
        Assert.EndsWith(".ttf", plain);
        Assert.AreEqual(obfuscatedGuid, plainGuid);
        Assert.AreEqual(obfuscated[..^".odttf".Length], plain[..^".ttf".Length]);
    }

    [TestMethod]
    [Requirement("FR-XPS-072")]
    public void Font_WhoseNameIsTaken_IsDerivedAgainWithTheNextAttempt()
    {
        var names = new XpsPartNames();
        string first = FontPartName(new XpsPartNames(), 0, [1, 5, 258]);
        Assert.IsTrue(names.Reserve(first.ToLowerInvariant()), "A name is taken whatever its case.");

        string part = names.Font(Identity(), default, [1, 5, 258], true, out Guid guid);

        // The same bytes as the first attempt, with the attempt number 1 at the end.
        byte[] input = [.. s_programHash, 0, 0, 0, 0, 0, 0, 0, 0, 0, 3, 0, 1, 0, 5, 1, 2, 0, 0, 0, 1];
        string expected = Uuid5("9a19ee8e-2b8e-57ba-b071-3345bbb650ed", input);
        Assert.AreEqual("b94845bd-418e-519e-8cd6-2c4062c33958", expected);
        Assert.AreEqual(FontsFolder + expected.ToUpperInvariant() + ".odttf", part);
        Assert.AreEqual(expected, guid.ToString("D"));
    }

    // ------------------------------------------------------------------ images

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Image_IsNamedByTheFirst16BytesOfTheDigestInLowerCaseHexadecimal()
    {
        var names = new XpsPartNames();
        byte[] digest = XpsPartNames.ContentDigest("png bytes"u8);

        string png = names.Image(digest, XpsImageFormat.Png);
        string jpeg = names.Image(digest, XpsImageFormat.Jpeg);

        CollectionAssert.AreEqual(SHA256.HashData("png bytes"u8), digest);
        Assert.AreEqual("/Documents/1/Resources/Images/d013614dc14a37ee20fe92005737ab7d.png", png);
        Assert.AreEqual("/Documents/1/Resources/Images/d013614dc14a37ee20fe92005737ab7d.jpg", jpeg);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Image_OfTheSameContent_IsOnePart()
    {
        var names = new XpsPartNames();

        string first = names.Image(XpsPartNames.ContentDigest("one"u8), XpsImageFormat.Png);
        string again = names.Image(XpsPartNames.ContentDigest("one"u8), XpsImageFormat.Png);
        string other = names.Image(XpsPartNames.ContentDigest("two"u8), XpsImageFormat.Png);

        Assert.AreEqual(first, again);
        Assert.AreNotEqual(first, other);
        Assert.AreEqual(2, names.Count);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Image_WhoseFirst16BytesCollideWithAnotherContent_GetsASuffixInRequestOrder()
    {
        var names = new XpsPartNames();
        byte[] first = new byte[32];
        byte[] second = new byte[32];
        second[31] = 1; // equal in the 16 bytes that the name holds, different as digests.
        byte[] third = new byte[32];
        third[20] = 9;

        string a = names.Image(first, XpsImageFormat.Png);
        string b = names.Image(second, XpsImageFormat.Png);
        string c = names.Image(third, XpsImageFormat.Png);
        string aAgain = names.Image(first, XpsImageFormat.Png);

        string stem = "/Documents/1/Resources/Images/00000000000000000000000000000000";
        Assert.AreEqual(stem + ".png", a);
        Assert.AreEqual(stem + "-2.png", b);
        Assert.AreEqual(stem + "-3.png", c);
        Assert.AreEqual(a, aAgain);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Image_WrongDigestLengthOrFormat_IsRejected()
    {
        var names = new XpsPartNames();

        _ = Assert.ThrowsExactly<ArgumentException>(() => names.Image(new byte[16], XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentException>(() => names.Image(new byte[33], XpsImageFormat.Png));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => names.Image(new byte[32], (XpsImageFormat)5));
    }

    // ------------------------------------------------------------------ dictionaries

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void ResourceDictionary_IsNamedByTheCaller()
    {
        var names = new XpsPartNames();

        Assert.AreEqual("/Documents/1/Resources/Dictionaries/Shared.dict", names.ResourceDictionary("Shared"));
        Assert.AreEqual("/Documents/1/Resources/Dictionaries/a-b_1.dict", names.ResourceDictionary("a-b_1"));
        Assert.AreEqual("/Documents/1/Resources/Dictionaries/Shared.dict", names.ResourceDictionary("Shared"), "The same name is the same part.");
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void ResourceDictionary_NamesThatDifferOnlyInCase_AreDifferentPartsWithASuffix()
    {
        var names = new XpsPartNames();

        string lower = names.ResourceDictionary("shared");
        string upper = names.ResourceDictionary("SHARED");
        string mixed = names.ResourceDictionary("Shared");

        Assert.AreEqual("/Documents/1/Resources/Dictionaries/shared.dict", lower);
        Assert.AreEqual("/Documents/1/Resources/Dictionaries/SHARED-2.dict", upper);
        Assert.AreEqual("/Documents/1/Resources/Dictionaries/Shared-3.dict", mixed);
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [DataRow("")]
    [DataRow("-a")]
    [DataRow("_a")]
    [DataRow("a b")]
    [DataRow("a/b")]
    [DataRow("a.b")]
    [DataRow("caf\u00E9")]
    public void ResourceDictionary_WithAnInvalidName_IsRejected(string name)
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new XpsPartNames().ResourceDictionary(name));
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void ResourceDictionary_NameLength_IsLimitedTo64()
    {
        var names = new XpsPartNames();

        Assert.EndsWith(".dict", names.ResourceDictionary(new string('d', XpsPartNames.MaxDictionaryNameLength)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => names.ResourceDictionary(new string('d', XpsPartNames.MaxDictionaryNameLength + 1)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => names.ResourceDictionary(null!));
    }

    // ------------------------------------------------------------------ determinism

    [TestMethod]
    [Requirement("FR-XPS-010")]
    [Requirement("FR-XPS-072")]
    public void SameRequestsInTheSameOrder_GiveTheSameNamesOnEveryInstance()
    {
        static string[] Run()
        {
            var names = new XpsPartNames();
            byte[] digest = XpsPartNames.ContentDigest("pixels"u8);
            return
            [
                names.Font(Identity(), default, [1, 2, 3], true, out _),
                names.Image(digest, XpsImageFormat.Png),
                names.ResourceDictionary("Shared"),
                names.Font(Identity(2), default, [9], true, out _),
                names.Image(digest, XpsImageFormat.Jpeg),
                XpsPartNames.Page(4),
            ];
        }

        CollectionAssert.AreEqual(Run(), Run());
    }

    [TestMethod]
    [Requirement("FR-XPS-010")]
    public void Reserve_ASecondTimeOrNull_IsHandledAndTheCountIgnoresReservations()
    {
        var names = new XpsPartNames();

        Assert.IsTrue(names.Reserve("/Documents/1/Pages/1.fpage"));
        Assert.IsFalse(names.Reserve("/DOCUMENTS/1/pages/1.FPAGE"));
        Assert.AreEqual(0, names.Count);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => names.Reserve(null!));
    }
}
