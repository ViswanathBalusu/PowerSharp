// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Tests.Embedding;

/// <summary>
/// The ODTTF helper (T12.06.06, FR-LYT-357, SR-LYT-015). Expected values are written out by the test from the text of the GUID, read
/// pair by pair from the end as ECMA-388 describes it, so they do not depend on how <see cref="Guid"/> orders its own bytes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class OdttfTests
{
    // The first three groups are chosen so that a mixed-endian reading of the GUID gives a different key than the text order.
    private const string KeyText = "01234567-89AB-CDEF-FEDC-BA9876543210";

    [TestMethod]
    [Requirement("FR-LYT-357")]
    [Requirement("SR-LYT-015")]
    public void Apply_KeyIsTheGuidTextReadFromTheEnd()
    {
        // The digits 0123456789ABCDEFFEDCBA9876543210 as bytes, last byte first.
        byte[] key = [0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE, 0xEF, 0xCD, 0xAB, 0x89, 0x67, 0x45, 0x23, 0x01];
        byte[] data = new byte[40];
        for (int i = 0; i < data.Length; i++)
        {
            data[i] = (byte)(i * 3);
        }

        byte[] expected = (byte[])data.Clone();
        for (int i = 0; i < 32; i++)
        {
            expected[i] = (byte)(data[i] ^ key[i % 16]);
        }

        OdttfObfuscation.Apply(data, new Guid(KeyText));

        CollectionAssert.AreEqual(expected, data);
    }

    [TestMethod]
    [Requirement("FR-LYT-357")]
    public void Apply_OfZeros_ShowsTheKeyTwice()
    {
        byte[] data = new byte[34];

        OdttfObfuscation.Apply(data, new Guid("{A1B2C3D4-E5F6-0718-292A-3B4C5D6E7F80}"));

        byte[] key = [0x80, 0x7F, 0x6E, 0x5D, 0x4C, 0x3B, 0x2A, 0x29, 0x18, 0x07, 0xF6, 0xE5, 0xD4, 0xC3, 0xB2, 0xA1];
        CollectionAssert.AreEqual(key, data[..16]);
        CollectionAssert.AreEqual(key, data[16..32]);
        Assert.AreEqual((byte)0, data[32], "Only the first 32 bytes change.");
        Assert.AreEqual((byte)0, data[33]);
    }

    [TestMethod]
    [Requirement("FR-LYT-357")]
    public void Apply_IsItsOwnInverse_OnARealFont()
    {
        byte[] original = TestFontFiles.Get("Noto Sans").ReadAllBytes();
        byte[] data = (byte[])original.Clone();
        var key = new Guid(KeyText);

        OdttfObfuscation.Apply(data, key);

        CollectionAssert.AreNotEqual(original[..32], data[..32]);
        CollectionAssert.AreEqual(original[32..], data[32..], "The rest of the font is stored as it is.");
        Assert.IsEmpty(FontFace.Load(data), "The obfuscated font has no valid signature.");

        OdttfObfuscation.Apply(data, key);

        CollectionAssert.AreEqual(original, data);
        Assert.HasCount(1, FontFace.Load(data));
    }

    [TestMethod]
    [Requirement("FR-LYT-357")]
    public void Apply_WithAnotherKey_DoesNotRestoreTheData()
    {
        byte[] original = TestFontFiles.Get("Noto Sans").ReadAllBytes();
        byte[] data = (byte[])original.Clone();

        OdttfObfuscation.Apply(data, new Guid(KeyText));
        OdttfObfuscation.Apply(data, new Guid("01234567-89AB-CDEF-FEDC-BA9876543211"));

        CollectionAssert.AreNotEqual(original[..32], data[..32]);
    }

    [TestMethod]
    [Requirement("FR-LYT-357")]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(16)]
    [DataRow(31)]
    [DataRow(32)]
    public void Apply_ShortData_ChangesOnlyWhatIsThere(int length)
    {
        byte[] data = new byte[length];
        Array.Fill(data, (byte)0xFF);

        OdttfObfuscation.Apply(data, new Guid(KeyText));

        byte[] key = [0x10, 0x32, 0x54, 0x76, 0x98, 0xBA, 0xDC, 0xFE, 0xEF, 0xCD, 0xAB, 0x89, 0x67, 0x45, 0x23, 0x01];
        for (int i = 0; i < length; i++)
        {
            Assert.AreEqual((byte)(0xFF ^ key[i % 16]), data[i], "byte " + i);
        }
    }

    [TestMethod]
    [Requirement("SR-LYT-015")]
    [DataRow("/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA9876543210.odttf")]
    [DataRow("/Resources/Fonts/01234567-89ab-cdef-fedc-ba9876543210.ODTTF")]
    [DataRow("/Resources/Fonts/{01234567-89AB-CDEF-FEDC-BA9876543210}.odttf")]
    [DataRow("Resources\\Fonts\\01234567-89AB-CDEF-FEDC-BA9876543210.odttf")]
    [DataRow("01234567-89AB-CDEF-FEDC-BA9876543210")]
    [DataRow("/x.y/01234567-89AB-CDEF-FEDC-BA9876543210.odttf")]
    public void TryGetKey_ReadsTheGuidOfThePartName(string partName)
    {
        Assert.IsTrue(OdttfObfuscation.TryGetKey(partName, out Guid key));

        Assert.AreEqual(new Guid(KeyText), key);
    }

    [TestMethod]
    [Requirement("SR-LYT-015")]
    [DataRow("")]
    [DataRow("/")]
    [DataRow("/ppt/fonts/font1.fntdata")]
    [DataRow("/word/fonts/font1.odttf")]
    [DataRow("/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA987654321.odttf")]
    [DataRow("/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA98765432100.odttf")]
    [DataRow("/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA987654321G.odttf")]
    [DataRow("/Resources/Fonts/0123456789ABCDEFFEDCBA9876543210.odttf")]
    [DataRow("/Resources/Fonts/{01234567-89AB-CDEF-FEDC-BA9876543210.odttf")]
    [DataRow("/01234567-89AB-CDEF-FEDC-BA9876543210/font.odttf")]
    [DataRow("/Resources/Fonts/01234567-89AB-CDEF-FEDC-BA9876543210/")]
    public void TryGetKey_RejectsNamesWithoutAGuid(string partName)
    {
        Assert.IsFalse(OdttfObfuscation.TryGetKey(partName, out Guid key));

        Assert.AreEqual(Guid.Empty, key);
    }
}
