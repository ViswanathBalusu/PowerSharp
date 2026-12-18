// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the relationships of an XPS package (T28.01.02, FR-XPS-011, FR-XPS-012, FR-XPS-016, FR-XPS-070, SR-XPS-002): the type URIs of both
/// variants, the identifiers <c>R1</c>, <c>R2</c>, … in fixed order, and the required resources of a page.
/// </summary>
/// <remarks>
/// The expected URIs and targets are the literal text of the spec (section 6.1 and SR-XPS-002) and of ECMA-376-2; the written part is read back
/// with <see cref="XDocument"/>, not with the reader of the packaging layer that shares the writer's assumptions.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsRelationshipsTests
{
    private const string RelationshipsNamespace = "http://schemas.openxmlformats.org/package/2006/relationships";

    private const string MsBase = "http://schemas.microsoft.com/xps/2005/06";

    private const string OpenBase = "http://schemas.openxps.org/oxps/v1.0";

    private const string CoreType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties";

    private const string ThumbnailType = "http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail";

    private const string Fonts = "/Documents/1/Resources/Fonts/";

    private const string Images = "/Documents/1/Resources/Images/";

    private const string Dictionaries = "/Documents/1/Resources/Dictionaries/";

    private sealed record Rel(string Id, string Type, string Target, string? Mode);

    private static Rel[] Parse(RelationshipCollection relationships, out bool written)
    {
        using var stream = new MemoryStream();
        written = XpsRelationships.Write(relationships, stream);
        if (!written)
        {
            Assert.AreEqual(0L, stream.Length, "Nothing is written for an empty collection.");
            return [];
        }

        var document = XDocument.Parse(new UTF8Encoding(false).GetString(stream.ToArray()));
        XNamespace ns = RelationshipsNamespace;
        Assert.AreEqual(ns + "Relationships", document.Root!.Name);
        return [.. document.Root.Elements().Select(e =>
        {
            Assert.AreEqual(ns + "Relationship", e.Name);
            return new Rel(
                (string)e.Attribute("Id")!,
                (string)e.Attribute("Type")!,
                (string)e.Attribute("Target")!,
                (string?)e.Attribute("TargetMode"));
        })];
    }

    private static byte[] Bytes(RelationshipCollection relationships)
    {
        using var stream = new MemoryStream();
        _ = XpsRelationships.Write(relationships, stream);
        return stream.ToArray();
    }

    [TestMethod]
    [Requirement("FR-XPS-012")]
    public void TypeBase_BothVariants_AreTheNamespacesOfTheSpec()
    {
        Assert.AreEqual(MsBase, XpsRelationships.TypeBase(XpsVariant.MsXps));
        Assert.AreEqual(OpenBase, XpsRelationships.TypeBase(XpsVariant.OpenXps));
    }

    [TestMethod]
    [Requirement("SR-XPS-002")]
    public void Types_BothVariants_AreTheBaseAndTheNameOfTheRelationship()
    {
        Assert.AreEqual(MsBase + "/fixedrepresentation", XpsRelationships.FixedRepresentation(XpsVariant.MsXps));
        Assert.AreEqual(MsBase + "/required-resource", XpsRelationships.RequiredResource(XpsVariant.MsXps));
        Assert.AreEqual(MsBase + "/restricted-font", XpsRelationships.RestrictedFont(XpsVariant.MsXps));
        Assert.AreEqual(MsBase + "/documentstructure", XpsRelationships.DocumentStructure(XpsVariant.MsXps));

        Assert.AreEqual(OpenBase + "/fixedrepresentation", XpsRelationships.FixedRepresentation(XpsVariant.OpenXps));
        Assert.AreEqual(OpenBase + "/required-resource", XpsRelationships.RequiredResource(XpsVariant.OpenXps));
        Assert.AreEqual(OpenBase + "/restricted-font", XpsRelationships.RestrictedFont(XpsVariant.OpenXps));
        Assert.AreEqual(OpenBase + "/documentstructure", XpsRelationships.DocumentStructure(XpsVariant.OpenXps));

    }

    [TestMethod]
    [Requirement("FR-XPS-012")]
    public void Types_UndefinedVariant_Throws()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsRelationships.TypeBase((XpsVariant)7));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsRelationships.ForPackage((XpsVariant)7, true, null));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsRelationships.ForPage((XpsVariant)7, 1, []));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsRelationships.ForDocument((XpsVariant)7, true, []));
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void ForPackage_MsXpsWithEverything_NumbersSequenceCorePropertiesThumbnail()
    {
        Rel[] parsed = Parse(XpsRelationships.ForPackage(XpsVariant.MsXps, coreProperties: true, XpsImageFormat.Png), out bool written);

        Assert.IsTrue(written);
        CollectionAssert.AreEqual(
            new Rel[]
            {
                new("R1", MsBase + "/fixedrepresentation", "/FixedDocumentSequence.fdseq", null),
                new("R2", CoreType, "/docProps/core.xml", null),
                new("R3", ThumbnailType, "/Metadata/thumbnail.png", null),
            },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    [Requirement("FR-XPS-012")]
    public void ForPackage_OpenXpsWithJpegThumbnail_UsesTheOpenXpsBaseAndTheJpegPart()
    {
        Rel[] parsed = Parse(XpsRelationships.ForPackage(XpsVariant.OpenXps, coreProperties: true, XpsImageFormat.Jpeg), out _);

        CollectionAssert.AreEqual(
            new Rel[]
            {
                new("R1", OpenBase + "/fixedrepresentation", "/FixedDocumentSequence.fdseq", null),
                new("R2", CoreType, "/docProps/core.xml", null),
                new("R3", ThumbnailType, "/Metadata/thumbnail.jpeg", null),
            },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void ForPackage_WithoutCoreProperties_ThumbnailTakesTheNextNumber()
    {
        Rel[] parsed = Parse(XpsRelationships.ForPackage(XpsVariant.MsXps, coreProperties: false, XpsImageFormat.Png), out _);

        CollectionAssert.AreEqual(
            new Rel[]
            {
                new("R1", MsBase + "/fixedrepresentation", "/FixedDocumentSequence.fdseq", null),
                new("R2", ThumbnailType, "/Metadata/thumbnail.png", null),
            },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void ForPackage_Minimal_HasOnlyTheFixedRepresentation()
    {
        Rel[] parsed = Parse(XpsRelationships.ForPackage(XpsVariant.OpenXps, coreProperties: false, thumbnail: null), out _);

        CollectionAssert.AreEqual(
            new Rel[] { new("R1", OpenBase + "/fixedrepresentation", "/FixedDocumentSequence.fdseq", null) },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void ForPackage_Golden_BytesOfTheMsXpsPart()
    {
        const string Expected =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"R1\" Type=\"http://schemas.microsoft.com/xps/2005/06/fixedrepresentation\" Target=\"/FixedDocumentSequence.fdseq\" />"
            + "<Relationship Id=\"R2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"/docProps/core.xml\" />"
            + "</Relationships>";

        string actual = new UTF8Encoding(false).GetString(Bytes(XpsRelationships.ForPackage(XpsVariant.MsXps, true, null)));

        Assert.AreEqual(Expected, actual);
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_ListsEachResourceOnceInPartNameOrder()
    {
        string font = Fonts + "0A1B2C3D-4E5F-5A6B-8C7D-8E9FA0B1C2D3.odttf";
        string image = Images + "00112233445566778899aabbccddeeff.png";
        string dictionary = Dictionaries + "shared.dict";

        // Used in a different order than the part names sort in, two of them twice.
        RelationshipCollection relationships = XpsRelationships.ForPage(XpsVariant.MsXps, 3, [dictionary, image, font, image, font]);
        Rel[] parsed = Parse(relationships, out bool written);

        Assert.IsTrue(written);
        Assert.AreEqual("/Documents/1/Pages/3.fpage", relationships.Source!.Value.Value);
        string type = MsBase + "/required-resource";
        CollectionAssert.AreEqual(
            new Rel[]
            {
                new("R1", type, dictionary, null),
                new("R2", type, font, null),
                new("R3", type, image, null),
            },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_NoResources_HasNoRelationshipsAndWritesNoPart()
    {
        RelationshipCollection relationships = XpsRelationships.ForPage(XpsVariant.OpenXps, 1, []);

        Assert.AreEqual(0, relationships.Count);
        Rel[] parsed = Parse(relationships, out bool written);
        Assert.IsFalse(written);
        Assert.AreEqual(0, parsed.Length);
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_OpenXps_UsesTheOpenXpsRequiredResourceType()
    {
        Rel[] parsed = Parse(XpsRelationships.ForPage(XpsVariant.OpenXps, 1, [Images + "a.png"]), out _);

        CollectionAssert.AreEqual(
            new Rel[] { new("R1", OpenBase + "/required-resource", Images + "a.png", null) },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_InputOrderAndRepeats_DoNotChangeTheBytes()
    {
        string[] resources = [Fonts + "AAAAAAAA-0000-5000-8000-000000000001.odttf", Images + "bb.png", Images + "aa.jpg", Dictionaries + "d.dict"];

        byte[] first = Bytes(XpsRelationships.ForPage(XpsVariant.MsXps, 2, resources));
        byte[] reversed = Bytes(XpsRelationships.ForPage(XpsVariant.MsXps, 2, [.. Enumerable.Reverse(resources), .. resources]));
        byte[] again = Bytes(XpsRelationships.ForPage(XpsVariant.MsXps, 2, resources));

        CollectionAssert.AreEqual(first, reversed);
        CollectionAssert.AreEqual(first, again);
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_NamesThatDifferOnlyInCase_AreOnePartWhicheverComesFirst()
    {
        string lower = Images + "abc.png";
        string upper = Images + "ABC.png";

        byte[] forward = Bytes(XpsRelationships.ForPage(XpsVariant.MsXps, 1, [lower, upper]));
        byte[] backward = Bytes(XpsRelationships.ForPage(XpsVariant.MsXps, 1, [upper, lower]));
        Rel[] parsed = Parse(XpsRelationships.ForPage(XpsVariant.MsXps, 1, [lower, upper]), out _);

        CollectionAssert.AreEqual(forward, backward);
        Assert.AreEqual(1, parsed.Length);
        Assert.AreEqual(upper, parsed[0].Target, "The name that sorts first ordinally ('A' before 'a') is kept.");
    }
    [TestMethod]
    [Requirement("FR-XPS-016")]
    public void ForPage_PartsThatAreNotResources_AreRefused()
    {
        string[] refused =
        [
            "/Documents/1/Pages/2.fpage",
            "/Documents/1/FixedDocument.fdoc",
            "/Documents/1/Resources/Fonts/",
            "/Documents/1/Resources/Fonts",
            "/Documents/1/Resources/Fonts/sub/a.ttf",
            "/Documents/1/Resources/Other/a.png",
            "Documents/1/Resources/Images/a.png",
            string.Empty,
        ];

        foreach (string name in refused)
        {
            Assert.ThrowsExactly<ArgumentException>(() => XpsRelationships.ForPage(XpsVariant.MsXps, 1, [name]), name);
        }

        Assert.ThrowsExactly<ArgumentNullException>(() => XpsRelationships.ForPage(XpsVariant.MsXps, 1, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => XpsRelationships.ForPage(XpsVariant.MsXps, 1, [null!]));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsRelationships.ForPage(XpsVariant.MsXps, 0, []));
    }

    [TestMethod]
    [Requirement("FR-XPS-016")]
    [Requirement("FR-XPS-010")]
    public void ForPage_NamesFromXpsPartNames_AreAccepted()
    {
        var names = new XpsPartNames();
        byte[] programHash = SHA256.HashData("a font program"u8);
        var identity = FontFaceIdentity.Create("Synth", 400, FontFaceStretch.Normal, FontFaceStyle.Normal, 0, programHash);
        string font = names.Font(identity, VariationCoordinates.Default, [3, 1, 2], obfuscated: true, out _);
        string ttf = names.Font(identity, VariationCoordinates.Default, [9], obfuscated: false, out _);
        string png = names.Image(XpsPartNames.ContentDigest("pixels"u8), XpsImageFormat.Png);
        string jpg = names.Image(XpsPartNames.ContentDigest("jpeg"u8), XpsImageFormat.Jpeg);
        string dictionary = names.ResourceDictionary("shared");

        Rel[] parsed = Parse(XpsRelationships.ForPage(XpsVariant.MsXps, 1, [png, jpg, dictionary, ttf, font]), out _);

        string[] used = [png, jpg, dictionary, ttf, font];
        string[] ids = ["R1", "R2", "R3", "R4", "R5"];
        CollectionAssert.AreEquivalent(used, parsed.Select(r => r.Target).ToArray());
        CollectionAssert.AreEqual(ids, parsed.Select(r => r.Id).ToArray());
        CollectionAssert.AreEqual(parsed.Select(r => r.Target).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToArray(), parsed.Select(r => r.Target).ToArray());
    }

    [TestMethod]
    [Requirement("FR-XPS-070")]
    [Requirement("SR-XPS-002")]
    public void ForDocument_StructureThenRestrictedFonts()
    {
        string first = Fonts + "11111111-1111-5111-8111-111111111111.odttf";
        string second = Fonts + "22222222-2222-5222-8222-222222222222.odttf";

        Rel[] parsed = Parse(XpsRelationships.ForDocument(XpsVariant.MsXps, documentStructure: true, [second, first, second]), out _);

        CollectionAssert.AreEqual(
            new Rel[]
            {
                new("R1", MsBase + "/documentstructure", "/Documents/1/Structure/DocStructure.struct", null),
                new("R2", MsBase + "/restricted-font", first, null),
                new("R3", MsBase + "/restricted-font", second, null),
            },
            parsed);
    }

    [TestMethod]
    [Requirement("FR-XPS-070")]
    public void ForDocument_OpenXpsWithoutStructure_NumbersTheFontsFromR1()
    {
        string font = Fonts + "11111111-1111-5111-8111-111111111111.ttf";

        RelationshipCollection relationships = XpsRelationships.ForDocument(XpsVariant.OpenXps, documentStructure: false, [font]);
        Rel[] parsed = Parse(relationships, out _);

        Assert.AreEqual("/Documents/1/FixedDocument.fdoc", relationships.Source!.Value.Value);
        CollectionAssert.AreEqual(new Rel[] { new("R1", OpenBase + "/restricted-font", font, null) }, parsed);
    }

    [TestMethod]
    [Requirement("SR-XPS-002")]
    public void ForDocument_NothingToRelate_WritesNoPart()
    {
        RelationshipCollection relationships = XpsRelationships.ForDocument(XpsVariant.MsXps, documentStructure: false, []);

        Assert.AreEqual(0, relationships.Count);
        _ = Parse(relationships, out bool written);
        Assert.IsFalse(written);
    }

    [TestMethod]
    [Requirement("FR-XPS-070")]
    public void ForDocument_RestrictedFontOutsideTheFontsFolder_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => XpsRelationships.ForDocument(XpsVariant.MsXps, false, [Images + "a.png"]));
        Assert.ThrowsExactly<ArgumentNullException>(() => XpsRelationships.ForDocument(XpsVariant.MsXps, false, null!));
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void RelationshipsPartNames_AreTheOnesOfXpsPartNames()
    {
        Assert.AreEqual("/_rels/.rels", XpsPartNames.PackageRelationships);
        Assert.AreEqual("/Documents/1/_rels/FixedDocument.fdoc.rels", XpsPartNames.RelationshipsOf(XpsPartNames.FixedDocument));
        Assert.AreEqual("/Documents/1/Pages/_rels/4.fpage.rels", XpsPartNames.RelationshipsOf(XpsPartNames.Page(4)));
    }

    [TestMethod]
    [Requirement("FR-XPS-011")]
    public void Write_NullArguments_Throw()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => XpsRelationships.Write(null!, new MemoryStream()));
        Assert.ThrowsExactly<ArgumentNullException>(() => XpsRelationships.Write(new RelationshipCollection(), null!));
    }
}
