// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Packaging.Tests.Opc;

/// <summary>
/// The mapping between ZIP item names and part names and the names of relationships parts (T06.02.02, FR-PKG-034, FR-PKG-035,
/// FR-PKG-104 to FR-PKG-107, FR-PKG-110). The expected names are written out from ECMA-376-2:2021 clause 9.3.4 (the relationships part of
/// <c>/a/b.xml</c> is <c>/a/_rels/b.xml.rels</c>) and from the rules of the requirements, not computed by the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-034")]
[Requirement("FR-PKG-035")]
[Requirement("FR-PKG-104")]
[Requirement("FR-PKG-105")]
[Requirement("FR-PKG-106")]
[Requirement("FR-PKG-107")]
public sealed class PartNameMappingTests
{
    private sealed record Mapped(ImmutableArray<ZipItemMapping> Items, CollectingDiagnosticsSink Sink)
    {
        public ZipItemKind[] Kinds => [.. Items.Select(static item => item.Kind)];

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static ZipEntryInfo Entry(int index, string name)
    {
        // The central header offsets are 100 apart so that the diagnostics can be told to belong to their entries.
        return new ZipEntryInfo(index, name, ZipNameSource.Ascii, index * 100L, 20, 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false);
    }

    private static Mapped Map(params string[] names)
    {
        ImmutableArray<ZipEntryInfo> entries = [.. names.Select(static (name, index) => Entry(index, name))];
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        return new Mapped(ZipPartMapper.Map(entries, scope), sink);
    }

    private static void AssertKinds(Mapped actual, params ZipItemKind[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.Kinds);
    }

    private static void AssertCodes(Mapped actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.Codes);
    }

    // ----- item names to part names -----

    [TestMethod]
    [DataRow("ppt/slides/slide1.xml", "/ppt/slides/slide1.xml")]
    [DataRow("a", "/a")]
    [DataRow("_rels/.rels", "/_rels/.rels")]
    [DataRow("ppt/slides/_rels/slide1.xml.rels", "/ppt/slides/_rels/slide1.xml.rels")]
    [DataRow("docProps/core.xml", "/docProps/core.xml")]
    [DataRow("ppt/slides/slide%201.xml", "/ppt/slides/slide%201.xml")]
    [DataRow("ppt/Media/Image-1_a~b.PNG", "/ppt/Media/Image-1_a~b.PNG")]
    [DataRow("docProps/caf\u00E9.xml", "/docProps/caf%C3%A9.xml")]
    [DataRow("docProps/caf%c3%a9.xml", "/docProps/caf%C3%A9.xml")]
    [DataRow("\u65E5\u672C/\u8A9E.xml", "/%E6%97%A5%E6%9C%AC/%E8%AA%9E.xml")]
    [DataRow("a/\U0001F600.xml", "/a/%F0%9F%98%80.xml")]
    [DataRow("x/a:b/c@d", "/x/a:b/c@d")]
    [DataRow("1:/a", "/1:/a")]
    [DataRow("ab:/a", "/ab:/a")]
    public void TryFromZipItemName_ValidItemName_GivesCanonicalPartName(string itemName, string expected)
    {
        Assert.IsTrue(PartName.TryFromZipItemName(itemName, out PartName name, out PartNameError error));

        Assert.AreEqual(PartNameError.None, error);
        Assert.AreEqual(expected, name.Value);
    }

    [TestMethod]
    [DataRow(null, PartNameError.Empty)]
    [DataRow("", PartNameError.Empty)]
    [DataRow("a\\b.xml", PartNameError.InvalidCharacter)]
    [DataRow("\\a.xml", PartNameError.InvalidCharacter)]
    [DataRow("ppt\\slides\\slide1.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\0b.xml", PartNameError.InvalidCharacter)]
    [DataRow("\0", PartNameError.InvalidCharacter)]
    [DataRow("a\u0001b.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\tb.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\nb.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\u001Fb.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\u007Fb.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\u0085b.xml", PartNameError.InvalidCharacter)]
    [DataRow("a\u009Fb.xml", PartNameError.InvalidCharacter)]
    [DataRow("C:/a.xml", PartNameError.InvalidCharacter)]
    [DataRow("c:/a.xml", PartNameError.InvalidCharacter)]
    [DataRow("Z:a.xml", PartNameError.InvalidCharacter)]
    [DataRow("C:", PartNameError.InvalidCharacter)]
    [DataRow("a:b/c@d", PartNameError.InvalidCharacter)]
    [DataRow("../a.xml", PartNameError.SegmentEndsWithDot)]
    [DataRow("a/../b.xml", PartNameError.SegmentEndsWithDot)]
    [DataRow("a/..", PartNameError.SegmentEndsWithDot)]
    [DataRow("./a.xml", PartNameError.SegmentEndsWithDot)]
    [DataRow("a/./b.xml", PartNameError.SegmentEndsWithDot)]
    [DataRow(".", PartNameError.SegmentEndsWithDot)]
    [DataRow("..", PartNameError.SegmentEndsWithDot)]
    [DataRow("a.", PartNameError.SegmentEndsWithDot)]
    [DataRow("a./b", PartNameError.SegmentEndsWithDot)]
    [DataRow("/a.xml", PartNameError.EmptySegment)]
    [DataRow("a//b.xml", PartNameError.EmptySegment)]
    [DataRow("//", PartNameError.EmptySegment)]
    [DataRow("a/", PartNameError.TrailingSlash)]
    [DataRow("ppt/slides/", PartNameError.TrailingSlash)]
    [DataRow("[Content_Types].xml", PartNameError.InvalidCharacter)]
    [DataRow("a b.xml", PartNameError.InvalidCharacter)]
    [DataRow("a?b", PartNameError.InvalidCharacter)]
    [DataRow("a#b", PartNameError.InvalidCharacter)]
    [DataRow("a\uD800b", PartNameError.InvalidCharacter)]
    [DataRow("a\uE000b", PartNameError.InvalidCharacter)]
    [DataRow("a%2Fb", PartNameError.EncodedSeparator)]
    [DataRow("a%5cb", PartNameError.EncodedSeparator)]
    [DataRow("a%41b", PartNameError.EncodedUnreservedCharacter)]
    [DataRow("a%zzb", PartNameError.InvalidPercentEncoding)]
    [DataRow("a%2", PartNameError.InvalidPercentEncoding)]
    public void TryFromZipItemName_ForbiddenItemName_IsRejectedWithTheReason(string? itemName, PartNameError expected)
    {
        Assert.IsFalse(PartName.TryFromZipItemName(itemName, out PartName name, out PartNameError error));

        Assert.AreEqual(expected, error);
        Assert.AreEqual(default, name);
    }

    [TestMethod]
    public void TryFromZipItemName_LengthLimit_AppliesToTheCanonicalPartName()
    {
        // The part name is the item name with a slash in front: 1,023 characters give the longest valid name of 1,024 (FR-PKG-110).
        string longest = new('a', 1023);
        string tooLong = new('a', 1024);
        // 170 two-byte characters are 1,020 characters in canonical form; 171 are 1,026.
        string encodedFits = new('\u00E9', 170);
        string encodedExceeds = new('\u00E9', 171);

        Assert.IsTrue(PartName.TryFromZipItemName(longest, out PartName name, out _));
        Assert.AreEqual(1024, name.Value.Length);
        Assert.IsFalse(PartName.TryFromZipItemName(tooLong, out _, out PartNameError error));
        Assert.AreEqual(PartNameError.TooLong, error);
        Assert.IsTrue(PartName.TryFromZipItemName(encodedFits, out name, out _));
        Assert.AreEqual(1 + 170 * 6, name.Value.Length);
        Assert.IsFalse(PartName.TryFromZipItemName(encodedExceeds, out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);
        Assert.IsFalse(PartName.TryFromZipItemName(new string('a', 100_000), out _, out error));
        Assert.AreEqual(PartNameError.TooLong, error);
    }

    [TestMethod]
    [DataRow("ppt/slides/slide1.xml")]
    [DataRow("a")]
    [DataRow("_rels/.rels")]
    [DataRow("docProps/caf%C3%A9.xml")]
    [DataRow("a/B/c.XML")]
    public void ToZipItemName_OfAMappedItemName_GivesTheCanonicalItemName(string itemName)
    {
        Assert.IsTrue(PartName.TryFromZipItemName(itemName, out PartName name, out _));

        Assert.AreEqual(itemName, name.ToZipItemName());
        Assert.AreEqual("/" + itemName, name.Value);
        Assert.IsTrue(PartName.TryFromZipItemName(name.ToZipItemName(), out PartName again, out _));
        Assert.AreEqual(name, again);
    }

    [TestMethod]
    public void ToZipItemName_OfNonAsciiAndMixedCaseNames_IsTheCanonicalForm()
    {
        Assert.IsTrue(PartName.TryFromZipItemName("Docs/Caf\u00E9.xml", out PartName name, out _));

        Assert.AreEqual("Docs/Caf%C3%A9.xml", name.ToZipItemName());
        Assert.AreEqual(string.Empty, default(PartName).ToZipItemName());
        Assert.AreEqual("_rels/.rels", PartName.PackageRelationships.ToZipItemName());
    }

    // ----- relationships part names -----

    [TestMethod]
    [DataRow("/ppt/presentation.xml", "/ppt/_rels/presentation.xml.rels")]
    [DataRow("/ppt/slides/slide1.xml", "/ppt/slides/_rels/slide1.xml.rels")]
    [DataRow("/a", "/_rels/a.rels")]
    [DataRow("/presentation.xml", "/_rels/presentation.xml.rels")]
    [DataRow("/.rels", "/_rels/.rels.rels")]
    [DataRow("/a/.rels", "/a/_rels/.rels.rels")]
    [DataRow("/docProps/caf%C3%A9.xml", "/docProps/_rels/caf%C3%A9.xml.rels")]
    [DataRow("/PPT/Slides/Slide1.XML", "/PPT/Slides/_rels/Slide1.XML.rels")]
    [DataRow("/_rels/.rels", "/_rels/_rels/.rels.rels")]
    [DataRow("/a/_rels/x.rels", "/a/_rels/_rels/x.rels.rels")]
    [DataRow("/_rels/a.xml", "/_rels/_rels/a.xml.rels")]
    [DataRow("/a/b/c/d/e.bin", "/a/b/c/d/_rels/e.bin.rels")]
    public void GetRelationshipsPartName_GivesFolderRelsFileDotRels(string source, string expected)
    {
        var part = PartName.Parse(source);

        PartName rels = part.GetRelationshipsPartName();

        Assert.AreEqual(expected, rels.Value);
        Assert.IsTrue(part.TryGetRelationshipsPartName(out PartName tried));
        Assert.AreEqual(rels, tried);
        Assert.IsTrue(rels.IsRelationshipsPart, "The relationships part name must be recognized as one.");
        Assert.AreEqual(part, rels.GetSourcePartName());
    }

    [TestMethod]
    [DataRow("/ppt/_rels/presentation.xml.rels", "/ppt/presentation.xml")]
    [DataRow("/ppt/slides/_rels/slide1.xml.rels", "/ppt/slides/slide1.xml")]
    [DataRow("/_rels/a.rels", "/a")]
    [DataRow("/_rels/presentation.xml.rels", "/presentation.xml")]
    [DataRow("/_rels/.rels.rels", "/.rels")]
    [DataRow("/ppt/_rels/a..xml.rels", "/ppt/a..xml")]
    [DataRow("/docProps/_rels/caf%C3%A9.xml.rels", "/docProps/caf%C3%A9.xml")]
    [DataRow("/ppt/_RELS/Slide1.XML.RELS", "/ppt/Slide1.XML")]
    [DataRow("/ppt/_Rels/Slide1.xml.Rels", "/ppt/Slide1.xml")]
    [DataRow("/_rels/_rels/.rels.rels", "/_rels/.rels")]
    [DataRow("/_rels/a.rels.rels", "/a.rels")]
    public void GetSourcePartName_OfARelationshipsPart_GivesTheSourcePart(string relationshipsPart, string expected)
    {
        var rels = PartName.Parse(relationshipsPart);

        Assert.IsTrue(rels.IsRelationshipsPart);
        Assert.AreEqual(expected, rels.GetSourcePartName()?.Value);
    }

    [TestMethod]
    public void PackageRelationships_IsTheRelationshipsPartOfThePackage()
    {
        PartName package = PartName.PackageRelationships;

        Assert.AreEqual("/_rels/.rels", package.Value);
        Assert.AreEqual(PartName.Parse("/_rels/.rels"), package);
        Assert.AreEqual(PartName.Parse("/_RELS/.RELS"), package);
        Assert.IsTrue(package.IsRelationshipsPart);
        Assert.IsTrue(PartName.Parse("/_RELS/.RELS").IsRelationshipsPart);
        Assert.IsNull(package.GetSourcePartName(), "The source of the package relationships is the package, which is not a part.");
        Assert.AreEqual("rels", package.Extension);
    }

    [TestMethod]
    [DataRow("/_rels/a.xml")]
    [DataRow("/_rels/a.rels.xml")]
    [DataRow("/a/_rels/.rels")]
    [DataRow("/_rels/sub/a.rels")]
    [DataRow("/_rels/_rels/.rels")]
    [DataRow("/_rels/a/.rels")]
    [DataRow("/_rels/x..rels")]
    [DataRow("/a/_rels/x..rels")]
    [DataRow("/x.rels")]
    [DataRow("/a/b.rels")]
    [DataRow("/a/_relsx/b.rels")]
    [DataRow("/a/x_rels/b.rels")]
    [DataRow("/a/rels/b.rels")]
    [DataRow("/_rels.rels")]
    [DataRow("/_rels")]
    [DataRow("/_rels/rels")]
    [DataRow("/a")]
    [DataRow("/ppt/slides/slide1.xml")]
    public void IsRelationshipsPart_OfAPartThatIsNotOne_IsFalseAndHasNoSource(string name)
    {
        var part = PartName.Parse(name);

        Assert.IsFalse(part.IsRelationshipsPart);
        Assert.IsNull(part.GetSourcePartName());
    }

    [TestMethod]
    public void RelationshipsPartNames_OfTheDefaultValue_AreNotAvailable()
    {
        PartName none = default;

        Assert.IsFalse(none.IsRelationshipsPart);
        Assert.IsNull(none.GetSourcePartName());
        Assert.IsFalse(none.TryGetRelationshipsPartName(out PartName rels));
        Assert.AreEqual(default, rels);
        Assert.ThrowsExactly<InvalidOperationException>(() => none.GetRelationshipsPartName());
    }

    [TestMethod]
    public void GetRelationshipsPartName_AtTheLengthLimit_FitsUpToTheFolderAndSuffix()
    {
        // The relationships part name is 11 characters longer ("/_rels" and ".rels"), so 1,013 characters are the longest source.
        var fits = PartName.Parse("/" + new string('a', 1012));
        var tooLong = PartName.Parse("/" + new string('a', 1013));

        Assert.IsTrue(fits.TryGetRelationshipsPartName(out PartName rels));
        Assert.AreEqual(1024, rels.Value.Length);
        Assert.AreEqual(fits, rels.GetSourcePartName());
        Assert.IsFalse(tooLong.TryGetRelationshipsPartName(out PartName none));
        Assert.AreEqual(default, none);
        Assert.ThrowsExactly<InvalidOperationException>(() => tooLong.GetRelationshipsPartName());
    }

    [TestMethod]
    public void RelationshipsPartNames_RoundTripForGeneratedNames()
    {
        var random = new Random(20261211);
        const string Alphabet = "abcXYZ019-._~%C3%A9!$&'()*+,;=:@";
        for (int i = 0; i < 2000; i++)
        {
            int segments = random.Next(1, 6);
            var text = new System.Text.StringBuilder();
            for (int s = 0; s < segments; s++)
            {
                text.Append('/');
                int length = random.Next(1, 8);
                for (int k = 0; k < length; k++)
                {
                    char c = Alphabet[random.Next(Alphabet.Length)];
                    // The percent sign is only used as part of a valid escape, and the last character of a segment is not a dot.
                    text.Append(c == '%' ? "%C3%A9" : c.ToString());
                }

                if (text[^1] == '.')
                {
                    text.Append('x');
                }
            }

            if (!PartName.TryParse(text.ToString(), out PartName part, out _))
            {
                // A generated name that breaks a rule (such as an encoded unreserved character) is skipped; most names are valid.
                continue;
            }

            Assert.IsTrue(part.TryGetRelationshipsPartName(out PartName rels), text.ToString());
            Assert.IsTrue(rels.IsRelationshipsPart, text.ToString());
            Assert.AreEqual(part, rels.GetSourcePartName(), text.ToString());
            Assert.AreEqual(part.Value.Length + 11, rels.Value.Length);
        }
    }

    // ----- folder items, the content-types stream, invalid names -----

    [TestMethod]
    public void Map_FolderItems_AreIgnoredWithoutADiagnostic()
    {
        Mapped result = Map("ppt/", "ppt/slides/", "ppt/slides/slide1.xml", "/", "a//", "../", "C:/");

        AssertKinds(result, ZipItemKind.Folder, ZipItemKind.Folder, ZipItemKind.Part, ZipItemKind.Folder, ZipItemKind.Folder, ZipItemKind.Folder, ZipItemKind.Folder);
        Assert.IsEmpty(result.Sink.Diagnostics);
        Assert.AreEqual("/ppt/slides/slide1.xml", result.Items[2].Name.Value);
    }

    [TestMethod]
    public void Map_ContentTypesItem_IsTheStreamAndNotAPart()
    {
        Mapped result = Map("[Content_Types].xml", "_rels/.rels", "ppt/presentation.xml");

        AssertKinds(result, ZipItemKind.ContentTypes, ZipItemKind.Part, ZipItemKind.Part);
        Assert.IsEmpty(result.Sink.Diagnostics);
        Assert.AreEqual(default, result.Items[0].Name);
        Assert.IsFalse(result.Items[0].IsPart);
        Assert.IsTrue(result.Items[1].IsPart);
    }

    [TestMethod]
    public void Map_ContentTypesItem_IsRecognizedWithoutRegardToAsciiCaseAndNotElsewhere()
    {
        Mapped result = Map("[content_types].XML", "ppt/[Content_Types].xml", "[Content_Types].xml.bak", "[Content_Types]xml", "[Content_Type].xml");

        Assert.AreEqual(ZipItemKind.ContentTypes, result.Items[0].Kind);
        Assert.IsTrue(result.Items.Skip(1).All(static item => item.Kind == ZipItemKind.InvalidName));
        AssertCodes(result, "PS0613", "PS0613", "PS0613", "PS0613");
    }

    [TestMethod]
    public void Map_SecondContentTypesItem_IsADuplicateAndTheFirstIsUsed()
    {
        Mapped result = Map("[Content_Types].xml", "a.xml", "[CONTENT_TYPES].XML");

        AssertKinds(result, ZipItemKind.ContentTypes, ZipItemKind.Part, ZipItemKind.DuplicateName);
        AssertCodes(result, "PS0612");
        Assert.AreEqual(200L, result.Sink.Diagnostics.Single().Location?.ByteOffset);
    }

    [TestMethod]
    public void Map_InvalidNames_AreIgnoredWithPs0613AndTheReason()
    {
        Mapped result = Map("ok.xml", "a\\b.xml", "a/../b.xml", "C:/x.xml", "a//b", "a\0b", "", "a%2Fb", "a b.xml", new string('a', 1024));

        Assert.AreEqual(ZipItemKind.Part, result.Items[0].Kind);
        Assert.IsTrue(result.Items.Skip(1).All(static item => item.Kind == ZipItemKind.InvalidName));
        PartNameError[] errors = [.. result.Items.Skip(1).Select(static item => item.Error)];
        Assert.AreEqual(9, errors.Length);
        Assert.AreEqual(PartNameError.InvalidCharacter, errors[0], "backslash");
        Assert.AreEqual(PartNameError.SegmentEndsWithDot, errors[1], "dot dot segment");
        Assert.AreEqual(PartNameError.InvalidCharacter, errors[2], "drive letter");
        Assert.AreEqual(PartNameError.EmptySegment, errors[3], "empty segment");
        Assert.AreEqual(PartNameError.InvalidCharacter, errors[4], "NUL");
        Assert.AreEqual(PartNameError.Empty, errors[5], "empty name");
        Assert.AreEqual(PartNameError.EncodedSeparator, errors[6], "encoded slash");
        Assert.AreEqual(PartNameError.InvalidCharacter, errors[7], "space");
        Assert.AreEqual(PartNameError.TooLong, errors[8], "too long");
        Assert.IsTrue(result.Items.Skip(1).All(static item => item.Name == default));
        AssertCodes(result, "PS0613", "PS0613", "PS0613", "PS0613", "PS0613", "PS0613", "PS0613", "PS0613", "PS0613");
    }

    [TestMethod]
    public void Map_InvalidName_ReportsTheSanitizedNameAndTheHeaderOffset()
    {
        Mapped result = Map("ok.xml", "bad\u0001name\\x.xml");

        Diagnostic diagnostic = result.Sink.Diagnostics.Single();
        Assert.AreEqual("PS0613", diagnostic.Code.Value);
        Assert.AreEqual(100L, diagnostic.Location?.ByteOffset);
        Assert.IsNotNull(diagnostic.Location?.PartName);
        Assert.IsFalse(diagnostic.Location.PartName.Contains('\u0001', StringComparison.Ordinal));
    }

    [TestMethod]
    public void Map_IgnoredInvalidItem_DoesNotTakePartInConflicts()
    {
        Mapped result = Map("a\\b", "a", "a/b");

        AssertKinds(result, ZipItemKind.InvalidName, ZipItemKind.Part, ZipItemKind.PrefixConflict);
    }

    // ----- duplicates -----

    [TestMethod]
    public void Map_EquivalentPartNames_KeepTheFirstAndReportPs0612()
    {
        Mapped result = Map("ppt/Slides/Slide1.xml", "PPT/slides/slide1.XML", "ppt/slides/slide1.xml", "ppt/slides/slide2.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.DuplicateName, ZipItemKind.DuplicateName, ZipItemKind.Part);
        AssertCodes(result, "PS0612", "PS0612");
        Assert.AreEqual(100L, result.Sink.Diagnostics[0].Location?.ByteOffset);
        Assert.AreEqual(200L, result.Sink.Diagnostics[1].Location?.ByteOffset);
        Assert.AreEqual("/ppt/Slides/Slide1.xml", result.Items[0].Name.Value);
    }

    [TestMethod]
    public void Map_NamesThatAreEquivalentAfterEncoding_AreDuplicates()
    {
        // The same part by FR-PKG-102 and FR-PKG-103: non-ASCII or percent-encoded, escapes in either hexadecimal case, letters in either case.
        Mapped result = Map("docProps/caf\u00E9.xml", "docProps/caf%c3%a9.xml", "DOCPROPS/CAF%C3%A9.XML", "docProps/cafe.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.DuplicateName, ZipItemKind.DuplicateName, ZipItemKind.Part);
        Assert.AreEqual("/docProps/caf%C3%A9.xml", result.Items[1].Name.Value);
    }

    [TestMethod]
    public void Map_CaseDifferencesOutsideAscii_AreDifferentParts()
    {
        Mapped result = Map("\u00E9.xml", "\u00C9.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.Part);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    // ----- prefix conflicts -----

    [TestMethod]
    public void Map_PartThatIsAlsoAFolder_LaterItemIsIgnoredWithPs0621()
    {
        Mapped result = Map("a.xml", "a.xml/b.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.PrefixConflict);
        AssertCodes(result, "PS0621");
        Assert.AreEqual(100L, result.Sink.Diagnostics.Single().Location?.ByteOffset);
        Assert.AreEqual("/a.xml/b.xml", result.Items[1].Name.Value);
    }

    [TestMethod]
    public void Map_FolderOfAnEarlierPart_LaterItemIsIgnoredWithPs0621()
    {
        Mapped result = Map("a.xml/b.xml", "a.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.PrefixConflict);
        AssertCodes(result, "PS0621");
    }

    [TestMethod]
    public void Map_PrefixConflict_UsesPartNameEquivalenceAndAnyDepth()
    {
        Mapped result = Map("X/Y.xml", "x/y.XML/z/w.xml", "p/q/r/s.xml", "P/q", "p/q/r/s.xml/t", "p/q/other.xml");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.PrefixConflict, ZipItemKind.Part, ZipItemKind.PrefixConflict, ZipItemKind.PrefixConflict, ZipItemKind.Part);
        AssertCodes(result, "PS0621", "PS0621", "PS0621");
    }

    [TestMethod]
    public void Map_SiblingsAndNamesThatOnlyShareACharacterPrefix_DoNotConflict()
    {
        Mapped result = Map("a.xml", "a.xml2", "a.xml-b/c", "a", "ab/c", "a/b");

        // "a.xml", "a.xml2", "a.xml-b/c", "a" and "ab/c" share characters but no whole segments; "a/b" lies in the folder of the used part "a".
        AssertKinds(result, ZipItemKind.Part, ZipItemKind.Part, ZipItemKind.Part, ZipItemKind.Part, ZipItemKind.Part, ZipItemKind.PrefixConflict);
        AssertCodes(result, "PS0621");
    }

    [TestMethod]
    public void Map_IgnoredItem_NeverCausesAConflictForLaterItems()
    {
        // "x" is ignored (the folder of the used "x/a"), so "x/b" conflicts with nothing that is used.
        Mapped result = Map("x/a", "x", "x/b", "x");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.PrefixConflict, ZipItemKind.Part, ZipItemKind.PrefixConflict);
    }

    [TestMethod]
    public void Map_DuplicateOfAUsedPartInsideAFolder_IsADuplicateNotAConflict()
    {
        Mapped result = Map("a/b/c.xml", "a/b/c.xml", "a/b", "A/B/C.XML");

        AssertKinds(result, ZipItemKind.Part, ZipItemKind.DuplicateName, ZipItemKind.PrefixConflict, ZipItemKind.DuplicateName);
        AssertCodes(result, "PS0612", "PS0621", "PS0612");
    }

    [TestMethod]
    public void Map_RelationshipsPartsAndPartsUnderRels_AreOrdinaryParts()
    {
        Mapped result = Map("_rels/.rels", "ppt/_rels/presentation.xml.rels", "_rels/notrels.xml", "ppt/slides/_rels/slide1.xml.rels", "a/_rels/.rels");

        Assert.IsTrue(result.Items.All(static item => item.IsPart));
        Assert.IsEmpty(result.Sink.Diagnostics);
        Assert.IsTrue(result.Items[0].Name.IsRelationshipsPart);
        Assert.IsTrue(result.Items[1].Name.IsRelationshipsPart);
        Assert.IsFalse(result.Items[2].Name.IsRelationshipsPart);
        Assert.IsTrue(result.Items[3].Name.IsRelationshipsPart);
        Assert.IsFalse(result.Items[4].Name.IsRelationshipsPart);
    }

    [TestMethod]
    public void Map_DeepChainOfPrefixes_IsLinearAndKeepsTheFirst()
    {
        // 500 names that each extend the previous one by a segment: 1,022 characters at most. Only the first is used.
        string[] names = new string[500];
        for (int depth = 1; depth <= names.Length; depth++)
        {
            names[depth - 1] = string.Join('/', Enumerable.Repeat("a", depth));
        }

        Mapped result = Map(names);

        Assert.AreEqual(ZipItemKind.Part, result.Items[0].Kind);
        Assert.IsTrue(result.Items.Skip(1).All(static item => item.Kind == ZipItemKind.PrefixConflict));
        // The reporter caps the diagnostics that one operation collects, so only a bounded, non-empty number arrives.
        int reported = result.Sink.Diagnostics.Count(static d => d.Code.Value == "PS0621");
        Assert.IsTrue(reported is > 0 and <= 499, reported.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [TestMethod]
    public void Map_NoEntries_GivesNoItems()
    {
        Mapped result = Map();

        Assert.IsEmpty(result.Items);
        Assert.IsEmpty(result.Sink.Diagnostics);
    }

    [TestMethod]
    public void Map_NullScope_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => ZipPartMapper.Map([], null!));
    }

    [TestMethod]
    public void Map_ARealArchive_MapsItsCentralDirectory()
    {
        byte[] payload = [1, 2, 3];
        byte[] archive = new ZipBuilder()
            .Add("[Content_Types].xml", payload)
            .Add("_rels/.rels", payload)
            .Add("ppt/", [])
            .Add("ppt/presentation.xml", payload)
            .Add("ppt/_rels/presentation.xml.rels", payload)
            .Add("PPT/Presentation.XML", payload)
            .Add("ppt/presentation.xml/extra", payload)
            .Add("..\\evil.xml", payload)
            .Build();
        var sink = new CollectingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream(archive, writable: false);
        var directory = ZipDirectory.Read(stream, scope);

        ImmutableArray<ZipItemMapping> items = ZipPartMapper.Map(directory.Entries, scope);

        AssertKinds(
            new Mapped(items, sink),
            ZipItemKind.ContentTypes,
            ZipItemKind.Part,
            ZipItemKind.Folder,
            ZipItemKind.Part,
            ZipItemKind.Part,
            ZipItemKind.DuplicateName,
            ZipItemKind.PrefixConflict,
            ZipItemKind.InvalidName);
        AssertCodes(new Mapped(items, sink), "PS0612", "PS0621", "PS0613");
        Assert.AreEqual(
            directory.Entries[5].CentralHeaderOffset,
            sink.Diagnostics[0].Location?.ByteOffset);
        Assert.AreEqual("/ppt/presentation.xml", items[3].Name.Value);
    }
}
