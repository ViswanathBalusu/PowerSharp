// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Tests.CustomData;

/// <summary>
/// Tests of the custom XML parts of a presentation: bytes kept as given in the blob store and read lazily, well-formedness checked with
/// the secure reader, unique deterministic item IDs, references counted and cleared on removal, limits, and parts read from a file
/// (T07.05.06, FR-DOM-200, FR-DOM-201, FR-DOM-202, FR-DOM-204, FR-DOM-206, FR-DOM-207, SR-DOM-070).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-200")]
[Requirement("FR-DOM-201")]
[Requirement("FR-DOM-202")]
[Requirement("FR-DOM-204")]
[Requirement("FR-DOM-206")]
[Requirement("FR-DOM-207")]
public sealed class CustomXmlPartTests
{
    // The seed and the first custom XML item GUID of DeterministicIdsTests, computed there independently with SHA-1.
    private static readonly Guid s_seed = new("00112233-4455-6677-8899-aabbccddeeff");
    private static readonly Guid s_first = new("ec07863d-1d55-5885-9040-2bfb6623b3cd");

    private const string Simple = "<root xmlns=\"urn:example:data\"><item>1</item></root>";

    private static Presentation NewPresentation()
    {
        return Presentation.Create(new CreateOptions { IdSeed = s_seed });
    }

    // UUID version 5 of RFC 9562 section 5.5 written out again, so that the second and later GUIDs do not depend on the allocator.
    private static Guid Uuid5(Guid seed, string name)
    {
#pragma warning disable CA5350 // SHA-1 is what UUID version 5 is defined with (RFC 9562); this is the independent check of the allocator.
        byte[] space = seed.ToByteArray(bigEndian: true);
        byte[] text = Encoding.UTF8.GetBytes(name);
        byte[] input = [.. space, .. text];
        byte[] hash = SHA1.HashData(input);
#pragma warning restore CA5350
        byte[] bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x50);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes, bigEndian: true);
    }

    private static byte[] Utf8(string text)
    {
        return Encoding.UTF8.GetBytes(text);
    }

    private static byte[] WithPreamble(byte[] preamble, byte[] body)
    {
        return [.. preamble, .. body];
    }

    private sealed class Referrer : ICustomXmlReferrer
    {
        public List<CustomXmlPart> Removed { get; } = [];

        public void OnCustomXmlPartRemoved(CustomXmlPart part)
        {
            Removed.Add(part);
        }
    }

    // ---- The golden GUID helper ----

    [TestMethod]
    public void Uuid5Helper_FirstName_MatchesTheGoldenValueOfTheIdTests()
    {
        Assert.AreEqual(s_first, Uuid5(s_seed, "customXmlItem:1"));
    }

    // ---- Adding text and bytes ----

    [TestMethod]
    public void CustomXmlParts_OfANewPresentation_IsEmptyAndTheSameInstanceEachTime()
    {
        Presentation presentation = NewPresentation();

        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
        CustomXmlPartCollection first = presentation.CustomXmlParts;
        Assert.AreSame(first, presentation.CustomXmlParts);
    }

    [TestMethod]
    public void Add_Text_StoresUtf8BytesWithoutAByteOrderMarkAndReadsThemBack()
    {
        Presentation presentation = NewPresentation();
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<r:root xmlns:r=\"urn:r\">h\u00E9llo \u20AC</r:root>";

        CustomXmlPart part = presentation.CustomXmlParts.Add(xml);

        CollectionAssert.AreEqual(Utf8(xml), part.Data.ToArray());
        Assert.AreEqual(xml, part.GetXml());
        Assert.AreEqual(new XmlQualifiedName("root", "urn:r"), part.RootElement);
        Assert.AreSame(part, presentation.CustomXmlParts[0]);
        Assert.AreSame(presentation, part.Presentation);
    }

    [TestMethod]
    public void Add_Utf8WithByteOrderMark_KeepsEveryByteAndGetXmlDropsTheMark()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = WithPreamble([0xEF, 0xBB, 0xBF], Utf8("<?xml version=\"1.0\"?><a>\u00E9</a>"));

        CustomXmlPart part = presentation.CustomXmlParts.Add(bytes);

        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual("<?xml version=\"1.0\"?><a>\u00E9</a>", part.GetXml());
        Assert.AreEqual(new XmlQualifiedName("a", string.Empty), part.RootElement);
    }

    [TestMethod]
    public void Add_Utf16LittleEndianWithMark_KeepsEveryByteAndDecodes()
    {
        Presentation presentation = NewPresentation();
        string xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?><a xmlns=\"urn:u\">\u00E9\u4E2D</a>";
        byte[] bytes = WithPreamble([0xFF, 0xFE], Encoding.Unicode.GetBytes(xml));

        CustomXmlPart part = presentation.CustomXmlParts.Add(bytes);

        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual(xml, part.GetXml());
        Assert.AreEqual(new XmlQualifiedName("a", "urn:u"), part.RootElement);
    }

    [TestMethod]
    public void Add_Utf16BigEndianWithMark_KeepsEveryByteAndDecodes()
    {
        Presentation presentation = NewPresentation();
        string xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?><b>\u00E9</b>";
        byte[] bytes = WithPreamble([0xFE, 0xFF], Encoding.BigEndianUnicode.GetBytes(xml));

        CustomXmlPart part = presentation.CustomXmlParts.Add(bytes);

        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual(xml, part.GetXml());
    }

    [TestMethod]
    public void Add_Utf16WithoutAMark_IsRecognizedFromTheFirstCharacters()
    {
        Presentation presentation = NewPresentation();
        string xml = "<?xml version=\"1.0\"?><c>\u00E9</c>";
        byte[] little = Encoding.Unicode.GetBytes(xml);
        byte[] big = Encoding.BigEndianUnicode.GetBytes(xml);

        CustomXmlPart a = presentation.CustomXmlParts.Add(little);
        CustomXmlPart b = presentation.CustomXmlParts.Add(big);

        CollectionAssert.AreEqual(little, a.Data.ToArray());
        CollectionAssert.AreEqual(big, b.Data.ToArray());
        Assert.AreEqual(xml, a.GetXml());
        Assert.AreEqual(xml, b.GetXml());
    }

    [TestMethod]
    public void Add_DeclaredLatin1_KeepsTheBytesAndDecodesWithTheDeclaredEncoding()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><d>"), 0xE9, .. Encoding.ASCII.GetBytes("</d>")];

        CustomXmlPart part = presentation.CustomXmlParts.Add(bytes);

        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual("<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><d>\u00E9</d>", part.GetXml());
    }

    [TestMethod]
    public void Add_Data_IsStoredInTheBlobStoreOfThePresentation()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = Utf8(Simple);

        CustomXmlPart part = presentation.CustomXmlParts.Add(bytes);

        var id = BlobId.Compute(bytes);
        Assert.AreEqual(id, part.Blob);
        Assert.IsTrue(presentation.Blobs.Contains(id));
        Assert.AreEqual(bytes.Length, part.Length);
    }

    [TestMethod]
    public void Add_TwoPartsWithEqualBytes_ShareOneBlobButStayTwoParts()
    {
        Presentation presentation = NewPresentation();

        CustomXmlPart a = presentation.CustomXmlParts.Add(Simple);
        CustomXmlPart b = presentation.CustomXmlParts.Add(Simple);

        Assert.AreNotSame(a, b);
        Assert.AreNotEqual(a.ItemId, b.ItemId);
        Assert.AreEqual(a.Blob, b.Blob);
        Assert.AreEqual(1, presentation.Blobs.Count);
    }

    // ---- Well-formedness ----

    [TestMethod]
    public void Add_NotWellFormed_ThrowsArgumentExceptionAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        long version = presentation.Version;
        string[] bad = ["<a><b></a>", "<a>", "no xml at all", string.Empty, "<a/><b/>", "<a b=\"1\" b=\"2\"/>", "<a>&undefined;</a>"];

        foreach (string xml in bad)
        {
            Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(xml), xml);
            Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(Utf8(xml)), xml);
        }

        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
        Assert.AreEqual(version, presentation.Version);
        Assert.AreEqual(0, presentation.Blobs.Count);
    }

    [TestMethod]
    public void Add_BadArgument_NamesTheParameter()
    {
        Presentation presentation = NewPresentation();

        ArgumentException textException = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add("<a>"));
        ArgumentException bytesException = Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(Utf8("<a>")));

        Assert.AreEqual("xml", textException.ParamName);
        Assert.AreEqual("data", bytesException.ParamName);
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomXmlParts.Add((string)null!));
    }

    [TestMethod]
    public void Add_DocumentTypeDeclaration_IsRejected()
    {
        Presentation presentation = NewPresentation();
        string[] documents =
        [
            "<!DOCTYPE a><a/>",
            "<!DOCTYPE a [<!ENTITY x \"y\">]><a>&x;</a>",
            "<!DOCTYPE a SYSTEM \"file:///etc/passwd\"><a/>",
            "<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lol\"><!ENTITY lol2 \"&lol;&lol;&lol;&lol;&lol;\">]><lolz>&lol2;</lolz>",
        ];

        foreach (string xml in documents)
        {
            Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(xml), xml);
        }

        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void Add_CharacterThatXmlForbids_IsRejectedRatherThanReplaced()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<a>"), 0x01, .. Encoding.ASCII.GetBytes("</a>")];

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(bytes));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add("<a>&#1;</a>"));
        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void Add_TooDeeplyNested_ThrowsTheLimitExceptionNotArgumentException()
    {
        Presentation presentation = NewPresentation();
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxXmlDepth = 4 };
        string deep = string.Concat(Enumerable.Repeat("<a>", 10)) + string.Concat(Enumerable.Repeat("</a>", 10));

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.CustomXmlParts.Add(deep));
        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
    }

    // ---- Item IDs ----

    [TestMethod]
    public void Add_WithoutAnId_TakesTheDeterministicGuidsInOrder()
    {
        Presentation presentation = NewPresentation();

        CustomXmlPart a = presentation.CustomXmlParts.Add(Simple);
        CustomXmlPart b = presentation.CustomXmlParts.Add(Simple);
        CustomXmlPart c = presentation.CustomXmlParts.Add(Simple);

        Assert.AreEqual(s_first, a.ItemId);
        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:2"), b.ItemId);
        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:3"), c.ItemId);
    }

    [TestMethod]
    public void Add_TwoPresentationsWithTheSameSeed_GetTheSameIds()
    {
        Presentation first = NewPresentation();
        Presentation second = NewPresentation();

        Guid a = first.CustomXmlParts.Add("<a/>").ItemId;
        Guid b = second.CustomXmlParts.Add("<b/>").ItemId;

        Assert.AreEqual(a, b);
    }

    [TestMethod]
    public void Add_RejectedContent_DoesNotUseUpAnId()
    {
        Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add("<a>"));
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);

        Assert.AreEqual(s_first, part.ItemId);
    }

    [TestMethod]
    public void Add_WithAnId_KeepsItAndFindByItemIdFindsIt()
    {
        Presentation presentation = NewPresentation();
        var id = new Guid("3f2504e0-4f89-41d3-9a0c-0305e82c3301");

        CustomXmlPart part = presentation.CustomXmlParts.Add(id, Simple);
        CustomXmlPart other = presentation.CustomXmlParts.Add(Simple);

        Assert.AreEqual(id, part.ItemId);
        Assert.AreSame(part, presentation.CustomXmlParts.FindByItemId(id));
        Assert.AreSame(other, presentation.CustomXmlParts.FindByItemId(other.ItemId));
        Assert.IsNull(presentation.CustomXmlParts.FindByItemId(Guid.NewGuid()));
    }

    [TestMethod]
    public void Add_WithAnIdAnotherPartHas_ThrowsAndChangesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart existing = presentation.CustomXmlParts.Add(Simple);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(existing.ItemId, "<other/>"));
        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.Add(existing.ItemId, Utf8("<other/>")));

        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Add_WithTheIdTheAllocatorWouldChooseNext_TheNextDeterministicPartSkipsIt()
    {
        Presentation presentation = NewPresentation();

        _ = presentation.CustomXmlParts.Add(s_first, "<a/>");
        CustomXmlPart next = presentation.CustomXmlParts.Add("<b/>");

        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:2"), next.ItemId);
    }

    [TestMethod]
    public void ItemId_SetToAnotherPartsId_ThrowsAndKeepsTheOldId()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add(Simple);
        CustomXmlPart b = presentation.CustomXmlParts.Add(Simple);
        Guid before = b.ItemId;
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => b.ItemId = a.ItemId);

        Assert.AreEqual(before, b.ItemId);
        Assert.AreSame(b, presentation.CustomXmlParts.FindByItemId(before));
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void ItemId_SetToAFreeId_MovesTheIndexAndRecordsOneChange()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        Guid old = part.ItemId;
        var id = new Guid("11111111-2222-4333-8444-555555555555");
        long version = presentation.Version;

        part.ItemId = id;
        part.ItemId = id;

        Assert.AreEqual(id, part.ItemId);
        Assert.IsNull(presentation.CustomXmlParts.FindByItemId(old));
        Assert.AreSame(part, presentation.CustomXmlParts.FindByItemId(id));
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreNotEqual(old, presentation.CustomXmlParts.Add("<x/>").ItemId);
    }

    [TestMethod]
    public void ItemId_OfARemovedPart_CanBeTakenByANewPart()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        Guid id = part.ItemId;
        part.Remove();

        CustomXmlPart again = presentation.CustomXmlParts.Add(id, "<again/>");

        Assert.AreEqual(id, again.ItemId);
        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
    }

    // ---- Replacing content ----

    [TestMethod]
    public void SetData_ValidBytes_ReplacesThemKeepsThemExactlyAndRecordsOneChange()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        byte[] replacement = WithPreamble([0xFF, 0xFE], Encoding.Unicode.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-16\"?><n:new xmlns:n=\"urn:n\"/>"));
        long version = presentation.Version;

        part.SetData(replacement);

        CollectionAssert.AreEqual(replacement, part.Data.ToArray());
        Assert.AreEqual(new XmlQualifiedName("new", "urn:n"), part.RootElement);
        Assert.AreEqual(version + 1, presentation.Version);
        Assert.AreEqual(s_first, part.ItemId);
    }

    [TestMethod]
    public void SetData_TheSameBytes_ChangesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        long version = presentation.Version;

        part.SetData(Utf8(Simple));

        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void SetData_Malformed_ThrowsAndKeepsTheOldContent()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        long version = presentation.Version;

        Assert.ThrowsExactly<ArgumentException>(() => part.SetData(Utf8("<a><b></a>")));
        Assert.ThrowsExactly<ArgumentException>(() => part.SetXml("<!DOCTYPE a><a/>"));

        CollectionAssert.AreEqual(Utf8(Simple), part.Data.ToArray());
        Assert.AreEqual(new XmlQualifiedName("root", "urn:example:data"), part.RootElement);
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void SetXml_DeclaringUtf16_StoresUtf16WithAByteOrderMark()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        string xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?><w>\u00E9</w>";

        part.SetXml(xml);

        CollectionAssert.AreEqual(WithPreamble([0xFF, 0xFE], Encoding.Unicode.GetBytes(xml)), part.Data.ToArray());
        Assert.AreEqual(xml, part.GetXml());
    }

    [TestMethod]
    public void SetXml_DeclaringUtf16BigEndian_StoresBigEndianWithAByteOrderMark()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-16BE\"?><w/>";

        part.SetXml(xml);

        CollectionAssert.AreEqual(WithPreamble([0xFE, 0xFF], Encoding.BigEndianUnicode.GetBytes(xml)), part.Data.ToArray());
    }

    [TestMethod]
    public void SetXml_DeclaringAnotherEncoding_IsRefusedBecauseTheBytesCouldNotAgreeWithIt()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);

        ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(
            () => part.SetXml("<?xml version=\"1.0\" encoding=\"iso-8859-1\"?><w/>"));

        StringAssert.Contains(exception.Message, "iso-8859-1", StringComparison.Ordinal);
        CollectionAssert.AreEqual(Utf8(Simple), part.Data.ToArray());
    }

    [TestMethod]
    public void SetXml_LoneSurrogate_ThrowsArgumentException()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);

        Assert.ThrowsExactly<ArgumentException>(() => part.SetXml("<a>\uD800</a>"));
        Assert.ThrowsExactly<ArgumentNullException>(() => part.SetXml(null!));
    }

    // ---- Schema references ----

    [TestMethod]
    public void SchemaReferences_OfANewPart_AreEmptyAndSetSchemaReferencesKeepsOrder()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        long version = presentation.Version;
        Assert.IsEmpty(part.SchemaReferences);

        part.SetSchemaReferences(["urn:b", "urn:a", "urn:b"]);
        long after = presentation.Version;
        part.SetSchemaReferences(["urn:b", "urn:a", "urn:b"]);

        string[] expected = ["urn:b", "urn:a", "urn:b"];
        CollectionAssert.AreEqual(expected, part.SchemaReferences.ToArray());
        Assert.AreEqual(version + 1, after);
        Assert.AreEqual(after, presentation.Version);

        part.SetSchemaReferences([]);
        Assert.IsEmpty(part.SchemaReferences);
    }

    [TestMethod]
    public void SetSchemaReferences_NullInput_Throws()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);

        Assert.ThrowsExactly<ArgumentNullException>(() => part.SetSchemaReferences(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => part.SetSchemaReferences(["urn:a", null!]));
        Assert.IsEmpty(part.SchemaReferences);
    }

    // ---- References and removal ----

    [TestMethod]
    public void AddReference_SeveralOwners_CountsEachOnceAndTheyShareOnePart()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        var first = new Referrer();
        var second = new Referrer();

        Assert.IsTrue(part.AddReference(first));
        Assert.IsFalse(part.AddReference(first));
        Assert.IsTrue(part.AddReference(second));

        Assert.AreEqual(2, part.ReferenceCount);
        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void ReleaseReference_OneOfSeveral_KeepsThePartAndTheOtherReference()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        var first = new Referrer();
        var second = new Referrer();
        _ = part.AddReference(first);
        _ = part.AddReference(second);

        Assert.IsTrue(part.ReleaseReference(first));
        Assert.IsFalse(part.ReleaseReference(first));

        Assert.AreEqual(1, part.ReferenceCount);
        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
        Assert.IsEmpty(first.Removed);
        Assert.IsEmpty(second.Removed);
    }

    [TestMethod]
    public void ReleaseReference_TheLastOne_LeavesThePartInThePresentation()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        var only = new Referrer();
        _ = part.AddReference(only);

        _ = part.ReleaseReference(only);

        Assert.AreEqual(0, part.ReferenceCount);
        Assert.AreSame(part, presentation.CustomXmlParts[0]);
    }

    [TestMethod]
    public void Remove_ReferencedByTwoLists_TellsBothAndClearsTheReferences()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart kept = presentation.CustomXmlParts.Add("<kept/>");
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        var first = new Referrer();
        var second = new Referrer();
        _ = part.AddReference(first);
        _ = part.AddReference(second);
        _ = kept.AddReference(first);
        long version = presentation.Version;

        part.Remove();

        CollectionAssert.AreEqual(new[] { part }, first.Removed);
        CollectionAssert.AreEqual(new[] { part }, second.Removed);
        Assert.AreEqual(0, part.ReferenceCount);
        Assert.AreEqual(1, kept.ReferenceCount);
        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
        Assert.IsNull(presentation.CustomXmlParts.FindByItemId(part.ItemId));
        Assert.IsNull(part.Presentation);
        Assert.IsGreaterThan(version, presentation.Version);
    }

    [TestMethod]
    public void Remove_APartAlreadyRemoved_DoesNothing()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        part.Remove();
        long version = presentation.Version;

        part.Remove();

        Assert.IsFalse(presentation.CustomXmlParts.Remove(part));
        Assert.AreEqual(version, presentation.Version);
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.CustomXmlParts.Remove(null!));
    }

    [TestMethod]
    public void Remove_ByTheCollection_IsTheSameAsRemoveOnThePart()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        var list = new Referrer();
        _ = part.AddReference(list);

        Assert.IsTrue(presentation.CustomXmlParts.Remove(part));

        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
        Assert.HasCount(1, list.Removed);
    }

    [TestMethod]
    public void Clear_NotifiesEveryReferrerOfEveryPartAndEmptiesTheCollection()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart a = presentation.CustomXmlParts.Add("<a/>");
        CustomXmlPart b = presentation.CustomXmlParts.Add("<b/>");
        var list = new Referrer();
        _ = a.AddReference(list);
        _ = b.AddReference(list);

        presentation.CustomXmlParts.Clear();

        CollectionAssert.AreEqual(new[] { a, b }, list.Removed);
        Assert.AreEqual(0, presentation.CustomXmlParts.Count);
        Assert.AreEqual(0, a.ReferenceCount);

        long version = presentation.Version;
        presentation.CustomXmlParts.Clear();
        Assert.AreEqual(version, presentation.Version);
    }

    [TestMethod]
    public void Remove_ThenAdd_NeverReusesTheDeterministicId()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        part.Remove();

        CustomXmlPart next = presentation.CustomXmlParts.Add(Simple);

        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:2"), next.ItemId);
    }

    // ---- Limits ----

    [TestMethod]
    public void Add_BeyondTheCountLimit_ThrowsAndReports()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        presentation.EditDiagnostics = new DiagnosticsReporter(sink);
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxCustomXmlParts = 2 };
        _ = presentation.CustomXmlParts.Add("<a/>");
        _ = presentation.CustomXmlParts.Add("<b/>");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => presentation.CustomXmlParts.Add("<c/>"));

        Assert.AreEqual(LimitIds.MaxCustomXmlParts, exception.LimitId);
        Assert.AreEqual(2, presentation.CustomXmlParts.Count);
        Assert.AreEqual("PS0511", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void Add_OnAPresentationWithoutAReporter_StillThrowsTheLimitException()
    {
        Presentation presentation = NewPresentation();
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxCustomXmlParts = 1 };
        _ = presentation.CustomXmlParts.Add("<a/>");

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.CustomXmlParts.Add("<b/>"));
    }

    [TestMethod]
    public void AddAndSetData_LongerThanTheByteLimit_ThrowTheLimitExceptionAndStoreNothing()
    {
        Presentation presentation = NewPresentation();
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxCustomXmlPartBytes = 20 };
        CustomXmlPart part = presentation.CustomXmlParts.Add("<a>0123456789</a>");
        int blobs = presentation.Blobs.Count;

        ResourceLimitExceededException add = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => presentation.CustomXmlParts.Add("<a>0123456789012345</a>"));
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => part.SetXml("<a>0123456789012345</a>"));

        Assert.AreEqual(LimitIds.MaxCustomXmlPartBytes, add.LimitId);
        Assert.AreEqual(blobs, presentation.Blobs.Count);
        Assert.AreEqual("<a>0123456789</a>", part.GetXml());
    }

    // ---- Parts read from a file ----

    [TestMethod]
    public void AddLoaded_KeepsTheIdAndSchemaReferencesAndReadsNothingUntilAskedFor()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = Utf8("<?xml version=\"1.0\"?><l:loaded xmlns:l=\"urn:l\"/>");
        byte[] file = [.. Utf8("PADDING"), .. bytes, .. Utf8("TRAILER")];
        int opens = 0;
        Func<Stream> open = () =>
        {
            opens++;
            return new MemoryStream(file, writable: false);
        };
        var id = BlobId.Compute(bytes);
        _ = presentation.Blobs.AddRange(id, open, 7, bytes.Length);
        var itemId = new Guid("a1b2c3d4-0000-4000-8000-0123456789ab");

        CustomXmlPart part = presentation.CustomXmlParts.AddLoaded(id, itemId, ["urn:s1", "urn:s2"], reporter: null);

        Assert.AreEqual(itemId, part.ItemId);
        string[] expectedReferences = ["urn:s1", "urn:s2"];
        CollectionAssert.AreEqual(expectedReferences, part.SchemaReferences.ToArray());
        Assert.AreEqual(bytes.Length, part.Length);
        Assert.AreEqual(0, opens);
        Assert.AreEqual(0, presentation.Blobs.Metrics.TotalBytesRead);

        Assert.AreEqual(new XmlQualifiedName("loaded", "urn:l"), part.RootElement);
        Assert.AreEqual(1, opens);
        CollectionAssert.AreEqual(bytes, part.Data.ToArray());
        Assert.AreEqual(2, opens);
        Assert.AreEqual(new XmlQualifiedName("loaded", "urn:l"), part.RootElement);
        Assert.AreEqual(2, opens);
        Assert.AreEqual(itemId, part.ItemId);
    }

    [TestMethod]
    public void AddLoaded_ReservesTheIdSoNewPartsNeverTakeIt()
    {
        Presentation presentation = NewPresentation();
        BlobId id = presentation.Blobs.Add(Utf8("<a/>"));

        _ = presentation.CustomXmlParts.AddLoaded(id, s_first, null, null);
        CustomXmlPart added = presentation.CustomXmlParts.Add("<b/>");

        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:2"), added.ItemId);
    }

    [TestMethod]
    public void AddLoaded_DuplicateId_GivesTheLaterPartANewDeterministicIdAndReportsOnce()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        var reporter = new DiagnosticsReporter(sink);
        BlobId blob = presentation.Blobs.Add(Utf8("<a/>"));
        var shared = new Guid("77777777-7777-4777-8777-777777777777");

        CustomXmlPart first = presentation.CustomXmlParts.AddLoaded(blob, shared, null, reporter);
        CustomXmlPart second = presentation.CustomXmlParts.AddLoaded(blob, shared, null, reporter);
        CustomXmlPart third = presentation.CustomXmlParts.AddLoaded(blob, shared, null, reporter);

        Assert.AreEqual(shared, first.ItemId);
        Assert.AreEqual(s_first, second.ItemId);
        Assert.AreEqual(Uuid5(s_seed, "customXmlItem:2"), third.ItemId);
        Assert.AreEqual(3, presentation.CustomXmlParts.Count);
        Assert.HasCount(1, sink.Diagnostics);
        Assert.AreEqual("PS0715", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void AddLoaded_WithoutAnId_GetsADeterministicIdWithoutADiagnostic()
    {
        Presentation presentation = NewPresentation();
        var sink = new CollectingDiagnosticsSink();
        BlobId blob = presentation.Blobs.Add(Utf8("<a/>"));

        CustomXmlPart part = presentation.CustomXmlParts.AddLoaded(blob, null, null, new DiagnosticsReporter(sink));

        Assert.AreEqual(s_first, part.ItemId);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    public void AddLoaded_DamagedBytes_AreKeptAndTheRootElementIsEmpty()
    {
        Presentation presentation = NewPresentation();
        byte[] damaged = [0x00, 0x01, 0x02, 0xFF, 0xFE, 0x3C];
        BlobId blob = presentation.Blobs.Add(damaged);

        CustomXmlPart part = presentation.CustomXmlParts.AddLoaded(blob, null, null, null);

        CollectionAssert.AreEqual(damaged, part.Data.ToArray());
        Assert.AreEqual(XmlQualifiedName.Empty, part.RootElement);
        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void AddLoaded_ABlobThatIsNotInTheStore_ThrowsArgumentException()
    {
        Presentation presentation = NewPresentation();

        Assert.ThrowsExactly<ArgumentException>(() => presentation.CustomXmlParts.AddLoaded(BlobId.Compute(Utf8("<a/>")), null, null, null));
    }

    [TestMethod]
    public void AddLoaded_OverTheLimits_ThrowsBeforeReadingAnything()
    {
        Presentation presentation = NewPresentation();
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxCustomXmlParts = 1, MaxCustomXmlPartBytes = 10 };
        BlobId big = presentation.Blobs.Add(Utf8("<a>0123456789</a>"));
        BlobId small = presentation.Blobs.Add(Utf8("<a/>"));

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.CustomXmlParts.AddLoaded(big, null, null, null));
        _ = presentation.CustomXmlParts.AddLoaded(small, null, null, null);
        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => presentation.CustomXmlParts.AddLoaded(small, null, null, null));

        Assert.AreEqual(1, presentation.CustomXmlParts.Count);
    }

    [TestMethod]
    public void Data_OfAPackageRangeBlobLongerThanTheLimit_ThrowsBeforeAllocating()
    {
        Presentation presentation = NewPresentation();
        byte[] bytes = Utf8("<a>0123456789</a>");
        var id = BlobId.Compute(bytes);
        _ = presentation.Blobs.AddRange(id, () => new MemoryStream(bytes, writable: false), 0, bytes.Length);
        CustomXmlPart part = presentation.CustomXmlParts.AddLoaded(id, null, null, null);
        presentation.CustomXmlParts.Limits = new ResourceLimits { MaxCustomXmlPartBytes = 10 };

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => part.Data);
        Assert.ThrowsExactly<ResourceLimitExceededException>(() => part.GetXml());
    }

    // ---- The blob store of the presentation ----

    [TestMethod]
    public void Dispose_ReleasesTheBlobStoreSoTheBytesCanNoLongerBeRead()
    {
        Presentation presentation = NewPresentation();
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);
        BlobStore store = presentation.Blobs;

        presentation.Dispose();

        Assert.IsTrue(store.IsDisposed);
        Assert.ThrowsExactly<ObjectDisposedException>(() => part.Data);
        Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Blobs);
    }

    [TestMethod]
    public void AdoptBlobStore_BeforeAnyUse_BecomesTheStoreAndIsDisposedWithThePresentation()
    {
        Presentation presentation = NewPresentation();
        var store = new BlobStore();

        presentation.AdoptBlobStore(store);
        CustomXmlPart part = presentation.CustomXmlParts.Add(Simple);

        Assert.AreSame(store, presentation.Blobs);
        Assert.IsTrue(store.Contains(part.Blob));
        Assert.ThrowsExactly<InvalidOperationException>(() => presentation.AdoptBlobStore(new BlobStore()));
        Assert.ThrowsExactly<ArgumentNullException>(() => presentation.AdoptBlobStore(null!));
        presentation.Dispose();
        Assert.IsTrue(store.IsDisposed);
    }
}
